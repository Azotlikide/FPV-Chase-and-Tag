using System.Security.Cryptography;
using System.Diagnostics;
using System.Threading.Channels;
using FPVChaseAndTag.Core.Gameplay;
using FPVChaseAndTag.Networking.Protocol;
using FPVChaseAndTag.Networking.Timing;
using FPVChaseAndTag.Networking.Transport;
using FPVChaseAndTag.Telemetry;

namespace FPVChaseAndTag.Integration;

public static partial class PrivateMatchClientSession
{
    private const int RequiredClockSamples = ClockSyncRefreshScheduler.RequiredInitialSamples;
    private const long RoleRevealAcknowledgementIntervalMicroseconds = 250_000;

    public static async Task<PrivateMatchReport> RunAsync(
        string invitationText,
        string displayName,
        ITelemetryProvider telemetryProvider,
        bool allowInsecureLoopback = false,
        IProgress<PrivateMatchProgress>? progress = null,
        PrivateMatchSessionControl? control = null,
        PrivateMatchDiagnosticTrace? diagnostics = null,
        string? avatarBase64 = null,
        CancellationToken cancellationToken = default)
    {
        PrivateMatchHostSession.ValidateRealProvider(telemetryProvider);
        if (!AvatarPayload.IsValidOptional(avatarBase64))
        {
            throw new ArgumentException("The client avatar payload is invalid.", nameof(avatarBase64));
        }
        using var invitation = PrivateMatchInvitationCode.Parse(invitationText, allowInsecureLoopback);
        diagnostics?.SetSessionContext("client", invitation.SessionId, invitation.MatchId);
        diagnostics?.RecordConnection(PrivateMatchConnectionState.Starting, 0);
        await using var peer = await GnsAssistedPeer.ConnectClientAsync(
            invitation.TransportInvitation,
            invitation.TransportOptions,
            cancellationToken).ConfigureAwait(false);
        var measurements = new PrivateMatchMeasurements("client", DateTimeOffset.UtcNow);
        using var telemetryCancellation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var receiveSequences = new ProtocolSequenceGuard();
        var clockSync = new ClockSyncEstimator();
        var clockRefresh = new ClockSyncRefreshScheduler();
        var startSynchronizer = new ClientStartSynchronizer();
        var roleTransitionSynchronizer = new ClientRoleTransitionSynchronizer();
        var roleTransitionStateBuffer = new ClientRoleTransitionStateBuffer();
        PrivateMatchClientRuntime? runtime = null;
        Channel<BufferedTelemetrySample>? telemetryChannel = null;
        Task? telemetryPump = null;
        var sessionStartedAt = peer.NowMicroseconds;
        var secureConnectedAt = -1L;
        var lastAcceptedPacketAt = sessionStartedAt;
        var telemetryStartedAt = -1L;
        var protocolViolations = 0;
        ulong sendSequence = 0;
        bool joinSent = false;
        bool joinAccepted = false;
        bool runningReported = false;
        bool clockSynchronizedReported = false;
        var sessionControl = control ?? PrivateMatchSessionControl.CreateAutomaticClient();
        bool? lastReadySent = null;
        (bool Valid, string? MapId, uint SessionEpoch)? lastTelemetryStatusSent = null;
        var retainedConnectionReported = false;
        var terminalConnectionReported = false;
        var remoteGoodbyeReceived = false;
        long lastLocalDroneProfileRevision = -1;
        long nextDroneProfileSendAt = 0;
        DroneProfileUpdateMessage? lastRemoteDroneProfile = null;
        long lastDiagnosticsProgressAt = -1;
        AuthoritativeState? revealedRoleStateForAcknowledgement = null;
        long nextRoleRevealAcknowledgementAt = -1;
        try
        {
            progress?.Report(new PrivateMatchProgress("connection", "connecting-ice"));
            diagnostics?.RecordConnection(PrivateMatchConnectionState.WaitingForPeer, peer.NowMicroseconds);
            while (!cancellationToken.IsCancellationRequested)
            {
                peer.Poll();
                if (peer.FailureCode is not null)
                {
                    throw new InvalidOperationException(peer.FailureCode);
                }
                if (peer.SecurityVerified && !joinSent)
                {
                    Send(peer, new SecureJoinRequestMessage(
                        invitation.SessionId,
                        invitation.MatchId,
                        invitation.ParticipantId,
                        displayName,
                        avatarBase64), ref sendSequence, true, diagnostics);
                    joinSent = true;
                    (telemetryChannel, telemetryPump) = PrivateMatchHostSession.StartTelemetryPump(
                        telemetryProvider,
                        sessionControl.NotifyActivity,
                        telemetryCancellation.Token);
                    secureConnectedAt = peer.NowMicroseconds;
                    lastDiagnosticsProgressAt = secureConnectedAt;
                    lastAcceptedPacketAt = secureConnectedAt;
                    telemetryStartedAt = secureConnectedAt;
                    diagnostics?.RecordConnection(PrivateMatchConnectionState.SecureConnected, peer.NowMicroseconds);
                    progress?.Report(new PrivateMatchProgress("connection", "secure-peer-connected", peer.GetDiagnostics()));
                }

                while (peer.TryReceive(out var packet))
                {
                    if (!ProtocolCodec.TryDecode(packet.Data, out var envelope, out _) ||
                        !ProtocolCodec.IsAllowedFromHost(envelope.MessageType))
                    {
                        PrivateMatchHostSession.RegisterProtocolViolation(ref protocolViolations);
                        continue;
                    }
                    if (!PrivateMatchHostSession.IsAllowedForClientSession(
                            envelope.MessageType,
                            joinAccepted,
                            runtime is not null))
                    {
                        PrivateMatchHostSession.RegisterProtocolViolation(ref protocolViolations);
                        continue;
                    }
                    if (!receiveSequences.TryAccept(envelope.Channel, envelope.Sequence))
                    {
                        continue;
                    }
                    lastAcceptedPacketAt = peer.NowMicroseconds;
                    diagnostics?.RecordTransport(
                        PrivateMatchDiagnosticDirection.Received,
                        envelope.MessageType,
                        envelope.Sequence,
                        peer.NowMicroseconds,
                        accepted: true);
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

                        case MatchConfigurationMessage configuration:
                            if (!string.Equals(configuration.SessionId, invitation.SessionId, StringComparison.Ordinal) ||
                                !string.Equals(configuration.MatchId, invitation.MatchId, StringComparison.Ordinal) ||
                                !string.Equals(configuration.ClientDisplayName, displayName, StringComparison.Ordinal) ||
                                !string.Equals(configuration.ClientAvatarBase64, avatarBase64, StringComparison.Ordinal))
                            {
                                throw new InvalidOperationException("configuration-rejected");
                            }
                            if (runtime is null)
                            {
                                runtime = new PrivateMatchClientRuntime(
                                    PrivateMatchOptions.FromConfiguration(configuration),
                                    diagnostics);
                            }
                            else
                            {
                                runtime.UpdateConfiguration(configuration);
                            }
                            progress?.Report(new PrivateMatchProgress(
                                "lobby",
                                "configuration-updated",
                                peer.GetDiagnostics(),
                                Configuration: configuration));
                            break;

                        case TimeSyncResponseMessage response when runtime is not null &&
                            clockRefresh.IsPending(response.ClientSendMicroseconds):
                            var receivedAt = packet.ReceivedAtMicroseconds;
                            // GNS timestamps the packet when it enters the native queue. That
                            // timestamp is exact for the RTT calculation, but it can be older
                            // than the managed loop's last scheduler tick. Drive the scheduler
                            // with a fresh processing timestamp from the same monotonic clock.
                            var clockRefreshNow = peer.NowMicroseconds;
                            if (!clockSync.TryAddSample(
                                    response.ClientSendMicroseconds,
                                    response.HostReceiveMicroseconds,
                                    response.HostSendMicroseconds,
                                    receivedAt,
                                    out var clockSample))
                            {
                                _ = clockRefresh.TryReject(
                                    response.ClientSendMicroseconds,
                                    clockRefreshNow,
                                    clockSync.SampleCount);
                                break;
                            }
                            diagnostics?.RecordClockMapping(receivedAt, clockSample, clockSync);
                            Send(peer, new TimeSyncResultMessage(
                                response.ClientSendMicroseconds,
                                response.HostReceiveMicroseconds,
                                response.HostSendMicroseconds,
                                receivedAt), ref sendSequence, true, diagnostics);
                            measurements.ClockSamples = clockSync.SampleCount;
                            if (!clockRefresh.TryComplete(
                                    response.ClientSendMicroseconds,
                                    clockRefreshNow,
                                    clockSync.SampleCount))
                            {
                                throw new InvalidOperationException("clock-sync-rejected");
                            }
                            if (!clockSynchronizedReported && clockSync.SampleCount >= RequiredClockSamples)
                            {
                                clockSynchronizedReported = true;
                                progress?.Report(new PrivateMatchProgress("clock", "clock-synchronized", peer.GetDiagnostics()));
                            }
                            break;

                        case StartReadinessProbeMessage probe when runtime is not null:
                            var locallyReadyForStart = sessionControl.IsReady &&
                                runtime.CurrentState?.Phase == MatchPhase.Ready &&
                                clockSync.SampleCount >= RequiredClockSamples;
                            if (startSynchronizer.TryAcknowledge(
                                    probe,
                                    runtime.Configuration.MatchId,
                                    locallyReadyForStart,
                                    out var startAcknowledgement))
                            {
                                Send(
                                    peer,
                                    startAcknowledgement,
                                    ref sendSequence,
                                    true,
                                    diagnostics);
                            }
                            break;

                        case StartScheduleMessage schedule when runtime is not null:
                            if (!clockSync.TryToHostMicroseconds(
                                    peer.NowMicroseconds,
                                    out var estimatedHostNow) ||
                                !startSynchronizer.TryAcceptSchedule(
                                    schedule,
                                    runtime.Configuration.MatchId,
                                    estimatedHostNow,
                                    TimeSpan.FromMilliseconds(runtime.Configuration.InitialCountdownMilliseconds),
                                    sessionControl.IsReady &&
                                        runtime.CurrentState?.Phase == MatchPhase.Ready &&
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
                                true,
                                diagnostics);
                            progress?.Report(new PrivateMatchProgress(
                                "start",
                                "start-scheduled",
                                peer.GetDiagnostics(),
                                StartPresentation: PrivateMatchHostSession.CreateStartPresentation(
                                    schedule,
                                    estimatedHostNow)));
                            break;

                        case StartScheduleCancellationMessage cancellation when runtime is not null:
                            if (!startSynchronizer.TryCancel(
                                    cancellation,
                                    runtime.Configuration.MatchId,
                                    out _))
                            {
                                throw new InvalidOperationException("start-cancellation-rejected");
                            }
                            progress?.Report(new PrivateMatchProgress(
                                "start",
                                "start-cancelled",
                                peer.GetDiagnostics(),
                                CancelStartPresentation: true));
                            break;

                        case RoleTransitionScheduleMessage roleSchedule when runtime is not null:
                            HandleRoleTransitionSchedule(
                                peer,
                                runtime,
                                clockSync,
                                roleTransitionSynchronizer,
                                roleTransitionStateBuffer,
                                roleSchedule,
                                ref sendSequence,
                                diagnostics);
                            break;

                        case RoleTransitionCommitMessage roleCommit when runtime is not null:
                            HandleRoleTransitionCommit(
                                peer,
                                runtime,
                                clockSync,
                                roleTransitionSynchronizer,
                                roleCommit,
                                ref sendSequence,
                                diagnostics);
                            break;

                        case RoleTransitionCancellationMessage roleCancellation when runtime is not null:
                            if (!roleTransitionSynchronizer.TryCancel(
                                    roleCancellation,
                                    runtime.Configuration.MatchId,
                                    out _))
                            {
                                throw new InvalidOperationException("role-transition-cancellation-rejected");
                            }
                            revealedRoleStateForAcknowledgement = null;
                            nextRoleRevealAcknowledgementAt = -1;
                            roleTransitionStateBuffer.Clear();
                            break;

                        case StateUpdateMessage state when runtime is not null:
                            HandleStateUpdate(
                                peer,
                                runtime,
                                clockSync,
                                roleTransitionSynchronizer,
                                roleTransitionStateBuffer,
                                startSynchronizer,
                                sessionControl,
                                measurements,
                                progress,
                                diagnostics,
                                state,
                                ref sendSequence,
                                ref revealedRoleStateForAcknowledgement,
                                ref nextRoleRevealAcknowledgementAt,
                                ref lastReadySent,
                                ref lastTelemetryStatusSent,
                                ref runningReported,
                                ref retainedConnectionReported,
                                ref lastDiagnosticsProgressAt);
                            break;

                        case DroneProfileUpdateMessage profile when runtime is not null:
                            if (!string.Equals(profile.SessionId, invitation.SessionId, StringComparison.Ordinal) ||
                                !string.Equals(
                                    profile.ParticipantId,
                                    PrivateMatchOptions.HostParticipantId,
                                    StringComparison.Ordinal))
                            {
                                throw new InvalidOperationException("drone-profile-identity-mismatch");
                            }
                            if (!DroneProfileUpdatePolicy.ShouldAccept(lastRemoteDroneProfile, profile))
                            {
                                break;
                            }
                            lastRemoteDroneProfile = profile with
                            {
                                ThumbnailPng = profile.ThumbnailPng?.ToArray(),
                            };
                            progress?.Report(new PrivateMatchProgress(
                                "profile",
                                "drone-profile-updated",
                                peer.GetDiagnostics(),
                                DroneProfile: lastRemoteDroneProfile));
                            break;

                        case GoodbyeMessage:
                            diagnostics?.RecordConnection(
                                PrivateMatchConnectionState.RemoteGoodbye,
                                peer.NowMicroseconds,
                                "peer-goodbye");
                            sessionControl.IsReady = false;
                            measurements.Outcome = measurements.Outcome == "incomplete" ? "failed" : measurements.Outcome;
                            measurements.FailureCode ??= "host-disconnected";
                            remoteGoodbyeReceived = true;
                            break;

                        case ErrorMessage protocolError:
                            throw new InvalidOperationException(protocolError.Code);
                    }
                }

                if (remoteGoodbyeReceived)
                {
                    break;
                }

                if (runtime is not null)
                {
                    ProcessPendingRoleReveal(
                        peer,
                        runtime,
                        clockSync,
                        roleTransitionSynchronizer,
                        measurements,
                        progress,
                        diagnostics,
                        ref sendSequence,
                        ref revealedRoleStateForAcknowledgement,
                        ref nextRoleRevealAcknowledgementAt,
                        ref lastDiagnosticsProgressAt);
                    ProcessBufferedRoleTransitionState(
                        peer,
                        runtime,
                        clockSync,
                        roleTransitionSynchronizer,
                        roleTransitionStateBuffer,
                        startSynchronizer,
                        sessionControl,
                        measurements,
                        progress,
                        diagnostics,
                        ref sendSequence,
                        ref revealedRoleStateForAcknowledgement,
                        ref nextRoleRevealAcknowledgementAt,
                        ref lastReadySent,
                        ref lastTelemetryStatusSent,
                        ref runningReported,
                        ref retainedConnectionReported,
                        ref lastDiagnosticsProgressAt);
                }

                if (runtime is not null && lastReadySent != sessionControl.IsReady)
                {
                    Send(peer, runtime.CreateReadyUpdate(sessionControl.IsReady), ref sendSequence, true, diagnostics);
                    lastReadySent = sessionControl.IsReady;
                }

                if (runtime is not null && peer.SecurityVerified && peer.NowMicroseconds >= nextDroneProfileSendAt &&
                    sessionControl.TryGetLocalDroneProfileUpdate(
                        lastLocalDroneProfileRevision,
                        invitation.SessionId,
                        invitation.ParticipantId,
                        out var profileRevision,
                        out var localProfileUpdate))
                {
                    if (Send(peer, localProfileUpdate, ref sendSequence, reliable: true, diagnostics))
                    {
                        lastLocalDroneProfileRevision = profileRevision;
                    }
                    else
                    {
                        nextDroneProfileSendAt = peer.NowMicroseconds + DroneProfileUpdatePolicy.SendRetryMicroseconds;
                    }
                }

                if (runtime is not null)
                {
                    var clockDecision = clockRefresh.Tick(peer.NowMicroseconds, clockSync.SampleCount);
                    if (clockDecision.Action == ClockSyncRefreshAction.InitialSynchronizationFailed)
                    {
                        throw new InvalidOperationException("clock-sync-timeout");
                    }
                    if (clockDecision.Action == ClockSyncRefreshAction.SendRequest)
                    {
                        Send(
                            peer,
                            new TimeSyncRequestMessage(clockDecision.ClientSendMicroseconds),
                            ref sendSequence,
                            true,
                            diagnostics);
                    }
                }

                if (telemetryChannel is not null)
                {
                    while (telemetryChannel.Reader.TryRead(out var buffered))
                    {
                        measurements.LocalTelemetrySamples++;
                        measurements.RealTelemetryObserved = true;
                        var sample = buffered.Sample;
                        if (runtime is not null)
                        {
                            var availability = runtime.CreateReadyUpdate(sample, sessionControl.IsReady);
                            var availabilityKey = (
                                availability.TelemetryValid,
                                availability.MapId,
                                availability.SessionEpoch);
                            if (lastTelemetryStatusSent != availabilityKey)
                            {
                                Send(peer, availability, ref sendSequence, true, diagnostics);
                                lastReadySent = sessionControl.IsReady;
                                lastTelemetryStatusSent = availabilityKey;
                            }
                            if (clockSync.SampleCount >= RequiredClockSamples &&
                                sample.PositionValid && !string.IsNullOrWhiteSpace(sample.MapId))
                            {
                                var sampleTimestamp = PrivateMatchHostSession.MapBufferedTimestamp(
                                    peer.NowMicroseconds,
                                    Stopwatch.GetElapsedTime(buffered.BufferedAtStopwatchTimestamp));
                                Send(peer, runtime.CreateTelemetry(sample, sampleTimestamp), ref sendSequence, false, diagnostics);
                            }
                        }
                    }
                    PrivateMatchHostSession.ThrowIfPumpFailed(telemetryPump!);
                    if (PrivateMatchHostSession.ShouldFailForMissingLocalTelemetry(
                            measurements.LocalTelemetrySamples,
                            runtime?.CurrentState?.Phase,
                            peer.NowMicroseconds,
                            telemetryStartedAt))
                    {
                        throw new InvalidOperationException("local-telemetry-timeout");
                    }
                }

                if (measurements.Outcome != "incomplete" &&
                    PrivateMatchHostSession.ShouldCloseAfterCompletedMatch(sessionControl))
                {
                    break;
                }
                if (sessionControl.FinishRequested)
                {
                    PrivateMatchHostSession.MarkCancelledIfIncomplete(measurements);
                    break;
                }
                var loopNow = peer.NowMicroseconds;
                if (peer.Connected && PrivateMatchHostSession.ShouldReportConnectionDiagnostics(
                        loopNow,
                        lastDiagnosticsProgressAt))
                {
                    progress?.Report(new PrivateMatchProgress(
                        "connection",
                        "connection-diagnostics",
                        peer.GetDiagnostics()));
                    lastDiagnosticsProgressAt = loopNow;
                }
                if (!peer.SecurityVerified && PrivateMatchHostSession.HasElapsed(
                        loopNow,
                        sessionStartedAt,
                        PrivateMatchHostSession.ConnectionStageTimeoutMicroseconds))
                {
                    throw new InvalidOperationException("secure-connection-timeout");
                }
                if (peer.SecurityVerified && runtime is null && PrivateMatchHostSession.HasElapsed(
                        loopNow,
                        secureConnectedAt,
                        PrivateMatchHostSession.ConnectionStageTimeoutMicroseconds))
                {
                    throw new InvalidOperationException("configuration-timeout");
                }
                if (runtime is not null && PrivateMatchHostSession.HasElapsed(
                        loopNow,
                        lastAcceptedPacketAt,
                        PrivateMatchHostSession.PeerIdleTimeoutMicroseconds))
                {
                    throw new InvalidOperationException("peer-idle-timeout");
                }
                await sessionControl.WaitForActivityAsync(
                    PrivateMatchHostSession.MaximumNetworkPollInterval,
                    cancellationToken).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException)
        {
            PrivateMatchHostSession.MarkCancelledIfIncomplete(measurements);
            diagnostics?.RecordConnection(
                PrivateMatchConnectionState.Closed,
                peer.NowMicroseconds,
                "cancelled",
                peer.LastEndReason);
            terminalConnectionReported = true;
        }
        catch (Exception exception)
        {
            measurements.Outcome = "failed";
            measurements.FailureCode = PrivateMatchHostSession.SafeFailure(exception, peer);
            diagnostics?.RecordConnection(
                PrivateMatchConnectionState.Failed,
                peer.NowMicroseconds,
                measurements.FailureCode,
                peer.LastEndReason);
            terminalConnectionReported = true;
        }
        finally
        {
            sessionControl.IsReady = false;
            telemetryCancellation.Cancel();
            if (peer.Connected && !remoteGoodbyeReceived)
            {
                try { Send(peer, new GoodbyeMessage("private-match-complete"), ref sendSequence, true, diagnostics); } catch { }
            }
            if (telemetryPump is not null)
            {
                try { await telemetryPump.ConfigureAwait(false); } catch (OperationCanceledException) { } catch { }
            }
            if (!terminalConnectionReported)
            {
                diagnostics?.RecordConnection(
                    PrivateMatchConnectionState.Closed,
                    peer.NowMicroseconds,
                    measurements.Outcome == "passed" ? "match-complete" : "session-stopped",
                    peer.LastEndReason);
            }
        }
        return measurements.Build(peer);
    }

}
