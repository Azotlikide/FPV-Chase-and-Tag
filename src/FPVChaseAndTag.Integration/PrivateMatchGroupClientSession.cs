using System.Diagnostics;
using System.Threading.Channels;
using FPVChaseAndTag.Core.Gameplay;
using FPVChaseAndTag.Networking.Protocol;
using FPVChaseAndTag.Networking.Timing;
using FPVChaseAndTag.Networking.Transport;
using FPVChaseAndTag.Telemetry;

namespace FPVChaseAndTag.Integration;

/// <summary>
/// Client loop for a personalized group invitation. The client has one
/// authenticated host connection; only the host coordinator owns the roster,
/// contact decisions and direct-GNS fanout.
/// </summary>
public static class PrivateMatchGroupClientSession
{
    private const int RequiredClockSamples = ClockSyncRefreshScheduler.RequiredInitialSamples;
    private const int MaximumProtocolViolations = 16;

    public static async Task<PrivateMatchGroupReport> RunAsync(
        string invitationText,
        string displayName,
        ITelemetryProvider telemetryProvider,
        PrivateMatchSessionControl control,
        bool allowInsecureLoopback = false,
        IProgress<PrivateMatchGroupProgress>? progress = null,
        string? avatarBase64 = null,
        PrivateMatchDiagnosticTrace? diagnostics = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(displayName);
        if (displayName.Length > 64 || displayName.Any(char.IsControl))
        {
            throw new ArgumentOutOfRangeException(nameof(displayName));
        }
        ArgumentNullException.ThrowIfNull(telemetryProvider);
        ArgumentNullException.ThrowIfNull(control);
        PrivateMatchHostSession.ValidateRealProvider(telemetryProvider);
        if (!AvatarPayload.IsValidOptional(avatarBase64))
        {
            throw new ArgumentException("The client avatar payload is invalid.", nameof(avatarBase64));
        }

        using var invitation = PrivateMatchInvitationCode.Parse(invitationText, allowInsecureLoopback);
        if (!IsGroupParticipantId(invitation.ParticipantId))
        {
            throw new ArgumentException("The invitation is not a group participant slot.", nameof(invitationText));
        }
        diagnostics?.SetSessionContext("client", invitation.SessionId, invitation.MatchId);
        await using var peer = await GnsAssistedPeer.ConnectClientAsync(
            invitation.TransportInvitation,
            invitation.TransportOptions,
            cancellationToken).ConfigureAwait(false);

        var startedAt = DateTimeOffset.UtcNow;
        var startedAtMicroseconds = peer.NowMicroseconds;
        var lastAcceptedPacketAt = startedAtMicroseconds;
        var secureConnectedAt = -1L;
        var telemetryStartedAt = -1L;
        var receiveSequences = new ProtocolSequenceGuard();
        var clockSync = new ClockSyncEstimator();
        var clockRefresh = new ClockSyncRefreshScheduler();
        var startSynchronizer = new ClientStartSynchronizer();
        PrivateMatchGroupClientRuntime? runtime = null;
        Channel<BufferedTelemetrySample>? telemetryChannel = null;
        Task? telemetryPump = null;
        using var telemetryCancellation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        ulong sendSequence = 0;
        var protocolViolations = 0;
        var joinSent = false;
        var joinAccepted = false;
        var localTelemetrySamples = 0;
        var remoteProfileUpdates = 0;
        var lastProfileRevision = -1L;
        long nextDroneProfileSendAt = 0;
        bool? lastReadySent = null;
        (bool Valid, string? MapId, uint Epoch)? lastTelemetryStatus = null;
        var outcome = "incomplete";
        string? failure = null;
        var remoteGoodbye = false;
        var retainedConnectionReported = false;
        var lastDiagnosticsAt = -1L;
        diagnostics?.RecordConnection(PrivateMatchConnectionState.Starting, startedAtMicroseconds);
        diagnostics?.RecordConnection(PrivateMatchConnectionState.WaitingForPeer, startedAtMicroseconds);
        progress?.Report(new PrivateMatchGroupProgress("connection", "connecting-group-host"));
        try
        {
            while (!cancellationToken.IsCancellationRequested)
            {
                peer.Poll();
                if (peer.FailureCode is { } transportFailure)
                {
                    throw new InvalidOperationException(transportFailure);
                }
                if (peer.SecurityVerified && !joinSent)
                {
                    Send(
                        peer,
                        new SecureJoinRequestMessage(
                            invitation.SessionId,
                            invitation.MatchId,
                            invitation.ParticipantId,
                            displayName,
                            avatarBase64),
                        ref sendSequence,
                        reliable: true,
                        ProtocolChannel.ReliableControl,
                        diagnostics);
                    joinSent = true;
                    (telemetryChannel, telemetryPump) = PrivateMatchHostSession.StartTelemetryPump(
                        telemetryProvider,
                        control.NotifyActivity,
                        telemetryCancellation.Token);
                    secureConnectedAt = peer.NowMicroseconds;
                    lastAcceptedPacketAt = secureConnectedAt;
                    telemetryStartedAt = secureConnectedAt;
                    diagnostics?.RecordConnection(
                        PrivateMatchConnectionState.SecureConnected,
                        secureConnectedAt);
                    progress?.Report(new PrivateMatchGroupProgress(
                        "connection",
                        "secure-group-host-connected",
                        peer.GetDiagnostics(),
                        SourceParticipantId: PrivateMatchOptions.HostParticipantId));
                    lastDiagnosticsAt = secureConnectedAt;
                }

                while (peer.TryReceive(out var packet))
                {
                    if (!ProtocolCodec.TryDecode(packet.Data, out var envelope, out _))
                    {
                        RegisterViolation(ref protocolViolations);
                        continue;
                    }
                    var allowedEnvelope = ProtocolCodec.IsAllowedFromHost(envelope.MessageType) &&
                        IsAllowedAtStage(envelope.MessageType, joinAccepted, runtime is not null);
                    var sequenceAccepted = allowedEnvelope &&
                        receiveSequences.TryAccept(envelope.Channel, envelope.Sequence);
                    diagnostics?.RecordTransport(
                        PrivateMatchDiagnosticDirection.Received,
                        envelope.MessageType,
                        envelope.Sequence,
                        packet.ReceivedAtMicroseconds,
                        sequenceAccepted);
                    if (!allowedEnvelope)
                    {
                        RegisterViolation(ref protocolViolations);
                        continue;
                    }
                    if (!sequenceAccepted)
                    {
                        continue;
                    }
                    lastAcceptedPacketAt = peer.NowMicroseconds;
                    switch (envelope.Message)
                    {
                        case JoinAcceptedMessage accepted:
                            if (!string.Equals(accepted.SessionId, invitation.SessionId, StringComparison.Ordinal) ||
                                !string.Equals(
                                    accepted.ParticipantId,
                                    invitation.ParticipantId,
                                    StringComparison.Ordinal))
                            {
                                throw new InvalidOperationException("join-acceptance-rejected");
                            }
                            joinAccepted = true;
                            break;

                        case GroupMatchConfigurationMessage configuration:
                            if (!IsAcceptedConfiguration(
                                    configuration,
                                    invitation.SessionId,
                                    invitation.MatchId,
                                    invitation.ParticipantId,
                                    displayName))
                            {
                                throw new InvalidOperationException("group-configuration-rejected");
                            }
                            if (runtime is null)
                            {
                                runtime = new PrivateMatchGroupClientRuntime(configuration, diagnostics);
                            }
                            else
                            {
                                if (!runtime.TryApplyConfiguration(configuration, out _))
                                {
                                    throw new InvalidOperationException("group-configuration-rejected");
                                }
                                control.PrepareForRematch();
                                startSynchronizer.Reset();
                                lastReadySent = null;
                                lastTelemetryStatus = null;
                                outcome = "incomplete";
                                retainedConnectionReported = false;
                                if (telemetryChannel is not null)
                                {
                                    while (telemetryChannel.Reader.TryRead(out _))
                                    {
                                        // Buffered samples predate the newly
                                        // accepted authoritative configuration.
                                    }
                                }
                            }
                            progress?.Report(new PrivateMatchGroupProgress(
                                "lobby",
                                "group-configuration-accepted",
                                Configuration: configuration));
                            break;

                        case TimeSyncResponseMessage response when runtime is not null &&
                            clockRefresh.IsPending(response.ClientSendMicroseconds):
                            ProcessClockResponse(
                                peer,
                                packet,
                                response,
                                clockSync,
                                clockRefresh,
                                ref sendSequence,
                                diagnostics);
                            break;

                        case StartReadinessProbeMessage probe when runtime is not null:
                            if (startSynchronizer.TryAcknowledge(
                                    probe,
                                    invitation.MatchId,
                                    control.IsReady && runtime.CurrentState?.Phase == MatchPhase.Ready &&
                                        clockSync.SampleCount >= RequiredClockSamples,
                                    out var acknowledgement))
                            {
                                Send(
                                    peer,
                                    acknowledgement,
                                    ref sendSequence,
                                    reliable: true,
                                    ProtocolChannel.ReliableControl,
                                    diagnostics);
                            }
                            break;

                        case StartScheduleMessage schedule when runtime is not null:
                            if (!clockSync.TryToHostMicroseconds(peer.NowMicroseconds, out var estimatedHostNow) ||
                                !startSynchronizer.TryAcceptSchedule(
                                    schedule,
                                    invitation.MatchId,
                                    estimatedHostNow,
                                    runtime.Configuration.Rules.InitialCountdown,
                                    control.IsReady && runtime.CurrentState?.Phase == MatchPhase.Ready &&
                                        clockSync.SampleCount >= RequiredClockSamples,
                                    out var scheduleAcknowledgement,
                                    out _))
                            {
                                throw new InvalidOperationException("start-schedule-rejected");
                            }
                            Send(
                                peer,
                                scheduleAcknowledgement,
                                ref sendSequence,
                                reliable: true,
                                ProtocolChannel.ReliableControl,
                                diagnostics);
                            progress?.Report(new PrivateMatchGroupProgress(
                                "start",
                                "group-start-scheduled"));
                            break;

                        case StartScheduleCancellationMessage cancellation when runtime is not null:
                            if (!startSynchronizer.TryCancel(cancellation, invitation.MatchId, out _))
                            {
                                throw new InvalidOperationException("start-cancellation-rejected");
                            }
                            progress?.Report(new PrivateMatchGroupProgress(
                                "start",
                                "group-start-cancelled"));
                            break;

                        case StateUpdateMessage update when runtime is not null:
                            var previousPhase = runtime.CurrentState?.Phase;
                            if (previousPhase == MatchPhase.Finished &&
                                update.State.Phase is MatchPhase.Lobby or MatchPhase.Ready &&
                                !update.RequiresAcknowledgement)
                            {
                                // Reliable configuration and state are ordered;
                                // an expiring state may overtake that pair.
                                break;
                            }
                            if (!runtime.TryApply(update, out var stateError))
                            {
                                if (string.Equals(
                                        stateError,
                                        "state version is duplicate or out of order",
                                        StringComparison.Ordinal) ||
                                    update.State.GameMode != runtime.Configuration.Rules.GameMode)
                                {
                                    // Periodic/expiring replication can race a
                                    // reliable update or its new configuration.
                                    break;
                                }
                                throw new InvalidOperationException("state-rejected");
                            }
                            if (previousPhase == MatchPhase.Finished &&
                                update.State.Phase is MatchPhase.Lobby or MatchPhase.Ready)
                            {
                                if (update.State.InfectionSeries?.Status is not InfectionSeriesStatus.InProgress)
                                {
                                    control.PrepareForRematch();
                                }
                                startSynchronizer.Reset();
                                lastReadySent = null;
                                lastTelemetryStatus = null;
                                outcome = "incomplete";
                                retainedConnectionReported = false;
                                if (telemetryChannel is not null)
                                {
                                    while (telemetryChannel.Reader.TryRead(out _))
                                    {
                                    }
                                }
                            }
                            if (update.RequiresAcknowledgement)
                            {
                                Send(
                                    peer,
                                    new StateAcknowledgementMessage(
                                        update.State.MatchId,
                                        update.State.StateVersion),
                                    ref sendSequence,
                                    reliable: true,
                                    ProtocolChannel.ReliableControl,
                                    diagnostics);
                            }
                            diagnostics?.RecordAuthoritativeState(
                                PrivateMatchDiagnosticDirection.Received,
                                packet.ReceivedAtMicroseconds,
                                update.State);
                            var projectedHostNow = clockSync.TryToHostMicroseconds(
                                peer.NowMicroseconds,
                                out var mappedHostNow)
                                ? mappedHostNow
                                : update.State.HostTimelineTimestampMicroseconds;
                            progress?.Report(new PrivateMatchGroupProgress(
                                "match",
                                "group-state-updated",
                                State: PrivateMatchStateSnapshot.FromClient(
                                    update.State,
                                    Math.Max(0, projectedHostNow))));
                            if (update.State.Phase == MatchPhase.Finished &&
                                update.State.InfectionSeries?.Status is not InfectionSeriesStatus.InProgress)
                            {
                                outcome = "completed";
                                if (control.KeepConnectionOpenAfterMatch && !retainedConnectionReported)
                                {
                                    diagnostics?.RecordConnection(
                                        PrivateMatchConnectionState.MatchFinishedConnectionRetained,
                                        peer.NowMicroseconds,
                                        "match-finished");
                                    retainedConnectionReported = true;
                                }
                            }
                            break;

                        case DroneProfileUpdateMessage profile when runtime is not null:
                            if (runtime.TryApplyDroneProfile(profile))
                            {
                                remoteProfileUpdates++;
                                progress?.Report(new PrivateMatchGroupProgress(
                                    "profile",
                                    "drone-profile-updated",
                                    DroneProfile: profile));
                            }
                            break;

                        case GroupTelemetryUpdateMessage telemetry when runtime is not null:
                            if (runtime.TryApplyRemoteTelemetry(telemetry))
                            {
                                progress?.Report(new PrivateMatchGroupProgress(
                                    "telemetry",
                                    "remote-telemetry-updated",
                                    RemoteTelemetry: telemetry));
                            }
                            break;

                        case GroupLatencyUpdateMessage latency when runtime is not null:
                            if (runtime.TryApplyLatency(latency))
                            {
                                progress?.Report(new PrivateMatchGroupProgress(
                                    "connection",
                                    "group-latency-updated",
                                    Latency: latency));
                            }
                            else
                            {
                                RegisterViolation(ref protocolViolations);
                            }
                            break;

                        case GoodbyeMessage:
                            remoteGoodbye = true;
                            failure ??= "host-disconnected";
                            break;

                        case ErrorMessage protocolError:
                            throw new InvalidOperationException(protocolError.Code);
                    }
                }

                if (remoteGoodbye)
                {
                    break;
                }
                if (runtime is not null)
                {
                    ProcessClockRefresh(
                        peer,
                        clockSync,
                        clockRefresh,
                        ref sendSequence,
                        diagnostics);
                    if (lastReadySent != control.IsReady)
                    {
                        Send(
                            peer,
                            runtime.CreateReadyUpdate(control.IsReady),
                            ref sendSequence,
                            reliable: true,
                            ProtocolChannel.ReliableControl,
                            diagnostics);
                        lastReadySent = control.IsReady;
                    }
                    if (peer.SecurityVerified && peer.NowMicroseconds >= nextDroneProfileSendAt &&
                        control.TryGetLocalDroneProfileUpdate(
                            lastProfileRevision,
                            invitation.SessionId,
                            invitation.ParticipantId,
                            out var profileRevision,
                            out var localProfileUpdate))
                    {
                        if (Send(peer, localProfileUpdate, ref sendSequence, reliable: true,
                                ProtocolChannel.ReliableControl, diagnostics))
                        {
                            lastProfileRevision = profileRevision;
                        }
                        else
                        {
                            nextDroneProfileSendAt = peer.NowMicroseconds + DroneProfileUpdatePolicy.SendRetryMicroseconds;
                        }
                    }
                }
                if (peer.SecurityVerified &&
                    (lastDiagnosticsAt < 0 ||
                     peer.NowMicroseconds - lastDiagnosticsAt >=
                        PrivateMatchGroupHostCoordinator.GroupDiagnosticsIntervalMicroseconds))
                {
                    lastDiagnosticsAt = peer.NowMicroseconds;
                    progress?.Report(new PrivateMatchGroupProgress(
                        "connection",
                        "connection-diagnostics",
                        peer.GetDiagnostics(),
                        SourceParticipantId: PrivateMatchOptions.HostParticipantId));
                }

                if (telemetryChannel is not null)
                {
                    DrainTelemetry(
                        peer,
                        runtime,
                        telemetryChannel,
                        control,
                        clockSync,
                        ref sendSequence,
                        ref localTelemetrySamples,
                        ref lastReadySent,
                        ref lastTelemetryStatus,
                        diagnostics);
                    PrivateMatchHostSession.ThrowIfPumpFailed(telemetryPump!);
                    if (PrivateMatchHostSession.ShouldFailForMissingLocalTelemetry(
                            localTelemetrySamples,
                            runtime?.CurrentState?.Phase,
                            peer.NowMicroseconds,
                            telemetryStartedAt))
                    {
                        throw new InvalidOperationException("local-telemetry-timeout");
                    }
                }

                if (control.FinishRequested ||
                    outcome == "completed" && !control.KeepConnectionOpenAfterMatch)
                {
                    break;
                }
                ValidateTimeouts(
                    peer,
                    runtime,
                    startedAtMicroseconds,
                    secureConnectedAt,
                    lastAcceptedPacketAt);
                await control.WaitForActivityAsync(
                    PrivateMatchHostSession.MaximumNetworkPollInterval,
                    cancellationToken).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException)
        {
            outcome = outcome == "incomplete" ? "cancelled" : outcome;
            failure = outcome == "cancelled" ? "cancelled" : failure;
        }
        catch (Exception exception)
        {
            outcome = "failed";
            failure = PrivateMatchHostSession.SafeFailure(exception, peer);
            diagnostics?.RecordConnection(
                PrivateMatchConnectionState.Failed,
                peer.NowMicroseconds,
                failure);
        }
        finally
        {
            if (outcome != "failed")
            {
                diagnostics?.RecordConnection(
                    remoteGoodbye
                        ? PrivateMatchConnectionState.RemoteGoodbye
                        : PrivateMatchConnectionState.Closed,
                    peer.NowMicroseconds,
                    failure);
            }
            telemetryCancellation.Cancel();
            if (telemetryPump is not null)
            {
                try
                {
                    await telemetryPump.ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                }
            }
        }

        var final = runtime?.CurrentState;
        return new PrivateMatchGroupReport(
            outcome,
            failure,
            startedAt,
            DateTimeOffset.UtcNow,
            runtime?.Configuration.Participants.Count ?? 0,
            runtime?.Configuration.Participants.Count ?? (peer.SecurityVerified ? 2 : 1),
            localTelemetrySamples,
            remoteProfileUpdates,
            final?.StateVersion ?? 0,
            final?.Phase.ToString() ?? "Lobby");
    }

    public static bool IsGroupParticipantId(string participantId)
    {
        const string prefix = "CLIENT-";
        return participantId.StartsWith(prefix, StringComparison.Ordinal) &&
            int.TryParse(
                participantId.AsSpan(prefix.Length),
                System.Globalization.NumberStyles.None,
                System.Globalization.CultureInfo.InvariantCulture,
                out var slot) && slot is >= 1 and <= 7;
    }

    internal static bool IsAcceptedConfiguration(
        GroupMatchConfigurationMessage configuration,
        string expectedSessionId,
        string expectedMatchId,
        string expectedParticipantId,
        string expectedDisplayName) =>
        string.Equals(configuration.SessionId, expectedSessionId, StringComparison.Ordinal) &&
        string.Equals(configuration.MatchId, expectedMatchId, StringComparison.Ordinal) &&
        string.Equals(
            configuration.RecipientParticipantId,
            expectedParticipantId,
            StringComparison.Ordinal) &&
        configuration.Participants.Any(participant =>
            string.Equals(participant.ParticipantId, expectedParticipantId, StringComparison.Ordinal) &&
            string.Equals(participant.DisplayName, expectedDisplayName, StringComparison.Ordinal));

    private static bool IsAllowedAtStage(
        ProtocolMessageType type,
        bool joinAccepted,
        bool established) => established
            ? type is ProtocolMessageType.TimeSyncResponse or
                ProtocolMessageType.GroupMatchConfiguration or
                ProtocolMessageType.StateUpdate or
                ProtocolMessageType.StartReadinessProbe or
                ProtocolMessageType.StartSchedule or
                ProtocolMessageType.StartScheduleCancellation or
                ProtocolMessageType.DroneProfileUpdate or
                ProtocolMessageType.GroupTelemetryUpdate or
                ProtocolMessageType.GroupLatencyUpdate or
                ProtocolMessageType.Error or ProtocolMessageType.Goodbye
            : joinAccepted
                ? type is ProtocolMessageType.GroupMatchConfiguration or
                    ProtocolMessageType.GroupLatencyUpdate or
                    ProtocolMessageType.Error or ProtocolMessageType.Goodbye
                : type is ProtocolMessageType.JoinAccepted or
                    ProtocolMessageType.Error or ProtocolMessageType.Goodbye;

    private static void ProcessClockResponse(
        GnsAssistedPeer peer,
        ReceivedPacket packet,
        TimeSyncResponseMessage response,
        ClockSyncEstimator clockSync,
        ClockSyncRefreshScheduler clockRefresh,
        ref ulong sendSequence,
        PrivateMatchDiagnosticTrace? diagnostics)
    {
        var processingNow = peer.NowMicroseconds;
        if (!clockSync.TryAddSample(
                response.ClientSendMicroseconds,
                response.HostReceiveMicroseconds,
                response.HostSendMicroseconds,
                packet.ReceivedAtMicroseconds,
                out var clockSample))
        {
            _ = clockRefresh.TryReject(
                response.ClientSendMicroseconds,
                processingNow,
                clockSync.SampleCount);
            return;
        }
        diagnostics?.RecordClockMapping(processingNow, clockSample, clockSync);
        Send(
            peer,
            new TimeSyncResultMessage(
                response.ClientSendMicroseconds,
                response.HostReceiveMicroseconds,
                response.HostSendMicroseconds,
                packet.ReceivedAtMicroseconds),
            ref sendSequence,
            reliable: true,
            ProtocolChannel.ReliableControl,
            diagnostics);
        if (!clockRefresh.TryComplete(
                response.ClientSendMicroseconds,
                processingNow,
                clockSync.SampleCount))
        {
            throw new InvalidOperationException("clock-sync-rejected");
        }
    }

    private static void ProcessClockRefresh(
        GnsAssistedPeer peer,
        ClockSyncEstimator clockSync,
        ClockSyncRefreshScheduler clockRefresh,
        ref ulong sendSequence,
        PrivateMatchDiagnosticTrace? diagnostics)
    {
        var decision = clockRefresh.Tick(peer.NowMicroseconds, clockSync.SampleCount);
        if (decision.Action == ClockSyncRefreshAction.InitialSynchronizationFailed)
        {
            throw new InvalidOperationException("clock-sync-timeout");
        }
        if (decision.Action == ClockSyncRefreshAction.SendRequest)
        {
            Send(
                peer,
                new TimeSyncRequestMessage(decision.ClientSendMicroseconds),
                ref sendSequence,
                reliable: true,
                ProtocolChannel.ReliableControl,
                diagnostics);
        }
    }

    private static void DrainTelemetry(
        GnsAssistedPeer peer,
        PrivateMatchGroupClientRuntime? runtime,
        Channel<BufferedTelemetrySample> telemetryChannel,
        PrivateMatchSessionControl control,
        ClockSyncEstimator clockSync,
        ref ulong sendSequence,
        ref int localTelemetrySamples,
        ref bool? lastReadySent,
        ref (bool Valid, string? MapId, uint Epoch)? lastTelemetryStatus,
        PrivateMatchDiagnosticTrace? diagnostics)
    {
        while (telemetryChannel.Reader.TryRead(out var buffered))
        {
            localTelemetrySamples++;
            if (runtime is null)
            {
                continue;
            }
            var availability = runtime.CreateReadyUpdate(buffered.Sample, control.IsReady);
            var key = (availability.TelemetryValid, availability.MapId, availability.SessionEpoch);
            if (lastTelemetryStatus != key)
            {
                Send(
                    peer,
                    availability,
                    ref sendSequence,
                    reliable: true,
                    ProtocolChannel.ReliableControl,
                    diagnostics);
                lastTelemetryStatus = key;
                lastReadySent = control.IsReady;
            }
            if (clockSync.SampleCount < RequiredClockSamples || !buffered.Sample.PositionValid ||
                string.IsNullOrWhiteSpace(buffered.Sample.MapId))
            {
                continue;
            }
            var sampleTimestamp = PrivateMatchHostSession.MapBufferedTimestamp(
                peer.NowMicroseconds,
                Stopwatch.GetElapsedTime(buffered.BufferedAtStopwatchTimestamp));
            Send(
                peer,
                runtime.CreateTelemetry(buffered.Sample, sampleTimestamp),
                ref sendSequence,
                reliable: false,
                ProtocolChannel.ExpiringTelemetry,
                diagnostics);
        }
    }

    private static void ValidateTimeouts(
        GnsAssistedPeer peer,
        PrivateMatchGroupClientRuntime? runtime,
        long startedAtMicroseconds,
        long secureConnectedAt,
        long lastAcceptedPacketAt)
    {
        var now = peer.NowMicroseconds;
        if (!peer.SecurityVerified &&
            now - startedAtMicroseconds > PrivateMatchHostSession.ConnectionStageTimeoutMicroseconds)
        {
            throw new InvalidOperationException("secure-connection-timeout");
        }
        if (peer.SecurityVerified && runtime is null && secureConnectedAt >= 0 &&
            now - secureConnectedAt >
                PrivateMatchGroupHostCoordinator.GroupRosterAssemblyTimeoutMicroseconds)
        {
            throw new InvalidOperationException("configuration-timeout");
        }
        if (runtime is not null &&
            now - lastAcceptedPacketAt > PrivateMatchHostSession.PeerIdleTimeoutMicroseconds)
        {
            throw new InvalidOperationException("peer-idle-timeout");
        }
    }

    private static void RegisterViolation(ref int violations)
    {
        violations = checked(violations + 1);
        if (violations >= MaximumProtocolViolations)
        {
            throw new InvalidOperationException("protocol-violation-budget-exceeded");
        }
    }

    private static bool Send<T>(
        GnsAssistedPeer peer,
        T message,
        ref ulong sequence,
        bool reliable,
        ProtocolChannel channel,
        PrivateMatchDiagnosticTrace? diagnostics = null)
        where T : IProtocolMessage
    {
        var outboundSequence = ++sequence;
        var sent = peer.TrySend(ProtocolCodec.Encode(message, outboundSequence, channel), reliable);
        diagnostics?.RecordTransport(
            PrivateMatchDiagnosticDirection.Sent,
            T.MessageType,
            outboundSequence,
            peer.NowMicroseconds,
            sent);
        if (!sent && T.MessageType != ProtocolMessageType.DroneProfileUpdate)
        {
            throw new InvalidOperationException("transport-send-failed");
        }
        return sent;
    }
}
