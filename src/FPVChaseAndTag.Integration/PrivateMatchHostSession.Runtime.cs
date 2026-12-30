using System.Diagnostics;
using System.Threading.Channels;
using FPVChaseAndTag.Core.Gameplay;
using FPVChaseAndTag.Networking.Protocol;
using FPVChaseAndTag.Networking.Timing;
using FPVChaseAndTag.Networking.Transport;
using FPVChaseAndTag.Telemetry;

namespace FPVChaseAndTag.Integration;

public sealed partial class PrivateMatchHostSession
{
    public async Task<PrivateMatchReport> RunAsync(
        ITelemetryProvider telemetryProvider,
        PrivateMatchSessionControl? control,
        CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ValidateRealProvider(telemetryProvider);
        var measurements = new PrivateMatchMeasurements("host", DateTimeOffset.UtcNow);
        using var telemetryCancellation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var receiveSequences = new ProtocolSequenceGuard();
        var clockSync = new ClockSyncEstimator();
        var startSynchronizer = new HostStartSynchronizer();
        var roleTransitionSynchronizer = new HostRoleTransitionSynchronizer();
        var pendingClock = new Dictionary<long, TimeSyncResponseMessage>();
        var secureJoinGate = new SecureJoinGate(_sessionId, _matchId);
        PrivateMatchHostRuntime? runtime = null;
        Channel<BufferedTelemetrySample>? telemetryChannel = null;
        Task? telemetryPump = null;
        var sessionStartedAt = _peer.NowMicroseconds;
        var secureConnectedAt = -1L;
        var lastAcceptedPacketAt = sessionStartedAt;
        var telemetryStartedAt = -1L;
        var protocolViolations = 0;
        var pendingStateDeliveries = new SortedDictionary<ulong, PendingStateDelivery>();
        ulong lastSentStateVersion = 0;
        long lastStateSentAt = 0;
        var runningReported = false;
        var sessionControl = control ?? PrivateMatchSessionControl.CreateAutomaticHost(_rules, _initialHunterId);
        ulong lastProgressVersion = ulong.MaxValue;
        long lastProgressAt = 0;
        long lastDiagnosticsProgressAt = -1;
        MatchPhase? lastProgressPhase = null;
        ulong lastProgressEventVersion = 0;
        var retainedConnectionReported = false;
        var terminalConnectionReported = false;
        var remoteGoodbyeReceived = false;
        long lastLocalDroneProfileRevision = -1;
        long nextDroneProfileSendAt = 0;
        DroneProfileUpdateMessage? lastRemoteDroneProfile = null;
        AuthoritativeState? scheduledRoleState = null;
        var roleStateRevealed = false;
        _diagnostics?.RecordConnection(PrivateMatchConnectionState.Starting, _peer.NowMicroseconds);
        try
        {
            _progress?.Report(new PrivateMatchProgress("connection", "waiting-for-authenticated-peer"));
            _diagnostics?.RecordConnection(PrivateMatchConnectionState.WaitingForPeer, _peer.NowMicroseconds);
            while (!cancellationToken.IsCancellationRequested)
            {
                _peer.Poll();
                if (_peer.FailureCode is not null)
                {
                    throw new InvalidOperationException(_peer.FailureCode);
                }
                if (_peer.SecurityVerified && telemetryChannel is null)
                {
                    (telemetryChannel, telemetryPump) = StartTelemetryPump(
                        telemetryProvider,
                        sessionControl.NotifyActivity,
                        telemetryCancellation.Token);
                    secureConnectedAt = _peer.NowMicroseconds;
                    lastDiagnosticsProgressAt = secureConnectedAt;
                    lastAcceptedPacketAt = secureConnectedAt;
                    telemetryStartedAt = secureConnectedAt;
                    _diagnostics?.RecordConnection(PrivateMatchConnectionState.SecureConnected, _peer.NowMicroseconds);
                    _progress?.Report(new PrivateMatchProgress("connection", "secure-peer-connected", _peer.GetDiagnostics()));
                }

                while (_peer.TryReceive(out var packet))
                {
                    if (!ProtocolCodec.TryDecode(packet.Data, out var envelope, out _) ||
                        !ProtocolCodec.IsAllowedFromClient(envelope.MessageType))
                    {
                        RegisterProtocolViolation(ref protocolViolations);
                        continue;
                    }
                    if (!IsAllowedForHostSession(envelope.MessageType, runtime is not null))
                    {
                        RegisterProtocolViolation(ref protocolViolations);
                        continue;
                    }
                    if (!receiveSequences.TryAccept(envelope.Channel, envelope.Sequence))
                    {
                        continue;
                    }
                    lastAcceptedPacketAt = _peer.NowMicroseconds;
                    _diagnostics?.RecordTransport(
                        PrivateMatchDiagnosticDirection.Received,
                        envelope.MessageType,
                        envelope.Sequence,
                        _peer.NowMicroseconds,
                        accepted: true);

                    switch (envelope.Message)
                    {
                        case SecureJoinRequestMessage join when runtime is null:
                            secureJoinGate.Queue(join);
                            break;

                        case TimeSyncRequestMessage request when runtime is not null:
                            var hostReceive = packet.ReceivedAtMicroseconds;
                            var response = new TimeSyncResponseMessage(
                                request.ClientSendMicroseconds,
                                hostReceive,
                                _peer.NowMicroseconds);
                            pendingClock[request.ClientSendMicroseconds] = response;
                            while (pendingClock.Count > RequiredClockSamples * 2)
                            {
                                pendingClock.Remove(pendingClock.Keys.Min());
                            }
                            Send(response, true);
                            break;

                        case TimeSyncResultMessage result when runtime is not null:
                            if (!pendingClock.Remove(result.ClientSendMicroseconds, out var expected) ||
                                expected.HostReceiveMicroseconds != result.HostReceiveMicroseconds ||
                                expected.HostSendMicroseconds != result.HostSendMicroseconds ||
                                !clockSync.TryAddSample(
                                    result.ClientSendMicroseconds,
                                    result.HostReceiveMicroseconds,
                                    result.HostSendMicroseconds,
                                    result.ClientReceiveMicroseconds,
                                out var clockSample))
                            {
                                throw new InvalidOperationException("clock-sync-rejected");
                            }
                            _diagnostics?.RecordClockMapping(_peer.NowMicroseconds, clockSample, clockSync);
                            measurements.ClockSamples = clockSync.SampleCount;
                            if (clockSync.SampleCount == RequiredClockSamples)
                            {
                                _progress?.Report(new PrivateMatchProgress("clock", "clock-synchronized", _peer.GetDiagnostics()));
                            }
                            break;

                        case ReadyUpdateMessage ready when runtime is not null:
                            runtime.ReportClientReady(ready, packet.ReceivedAtMicroseconds);
                            break;

                        case StartReadinessAcknowledgementMessage acknowledgement when runtime is not null:
                            var connection = _peer.GetDiagnostics();
                            if (startSynchronizer.TryCommit(
                                    acknowledgement,
                                    runtime.Configuration.MatchId,
                                    _peer.NowMicroseconds,
                                    runtime.ReadyToStart,
                                    TimeSpan.FromMilliseconds(runtime.Configuration.InitialCountdownMilliseconds),
                                    connection.RoundTripMilliseconds,
                                    connection.MaximumJitterMicroseconds,
                                    out var schedule))
                            {
                                Send(schedule, true);
                            }
                            break;

                        case StartScheduleAcknowledgementMessage scheduleAcknowledgement when runtime is not null:
                            if (startSynchronizer.TryConfirmSchedule(
                                    scheduleAcknowledgement,
                                    runtime.Configuration.MatchId,
                                    _peer.NowMicroseconds,
                                    runtime.ReadyToStart,
                                    out var countdownStartHostMicroseconds))
                            {
                                if (!runtime.ScheduleStart(countdownStartHostMicroseconds))
                                {
                                    throw new InvalidOperationException("start-schedule-rejected");
                                }
                                var committedSchedule = startSynchronizer.CommittedSchedule ??
                                    throw new InvalidOperationException("start-schedule-missing");
                                _progress?.Report(new PrivateMatchProgress(
                                    "start",
                                    "start-scheduled",
                                    _peer.GetDiagnostics(),
                                    StartPresentation: CreateStartPresentation(
                                        committedSchedule,
                                        _peer.NowMicroseconds)));
                            }
                            break;

                        case RoleTransitionScheduleAcknowledgementMessage roleAcknowledgement when runtime is not null:
                            if (roleTransitionSynchronizer.TryConfirmSchedule(
                                    roleAcknowledgement,
                                    runtime.Configuration.MatchId,
                                    packet.ReceivedAtMicroseconds,
                                    _peer.NowMicroseconds,
                                    runtime.RoleTransitionFairnessReady,
                                    out var roleScheduleToCommit))
                            {
                                Send(new RoleTransitionCommitMessage(
                                    roleScheduleToCommit.MatchId,
                                    roleScheduleToCommit.TransitionId,
                                    roleScheduleToCommit.CaptureStateVersion,
                                    roleScheduleToCommit.CaptureEventId,
                                    roleScheduleToCommit.RevealHostMicroseconds,
                                    roleScheduleToCommit.ResumeHostMicroseconds), true);
                            }
                            break;

                        case RoleTransitionCommitAcknowledgementMessage roleCommitAcknowledgement when runtime is not null:
                            _ = roleTransitionSynchronizer.TryConfirmCommit(
                                roleCommitAcknowledgement,
                                runtime.Configuration.MatchId,
                                packet.ReceivedAtMicroseconds,
                                _peer.NowMicroseconds,
                                runtime.RoleTransitionFairnessReady,
                                out _);
                            break;

                        case TelemetryMessage telemetry when runtime is not null:
                            if (runtime.SubmitClientTelemetry(telemetry, packet.ReceivedAtMicroseconds, out _))
                            {
                                measurements.RemoteTelemetrySamples++;
                                measurements.RealTelemetryObserved = true;
                            }
                            break;

                        case StateAcknowledgementMessage acknowledgement when runtime is not null:
                            if (!string.Equals(acknowledgement.MatchId, _matchId, StringComparison.Ordinal) ||
                                acknowledgement.StateVersion > runtime.Snapshot.StateVersion)
                            {
                                throw new InvalidOperationException("state-acknowledgement-invalid");
                            }
                            _ = roleTransitionSynchronizer.TryConfirmReveal(
                                acknowledgement,
                                runtime.Configuration.MatchId,
                                packet.ReceivedAtMicroseconds,
                                _peer.NowMicroseconds);
                            foreach (var version in pendingStateDeliveries.Keys
                                .Where(version => version <= acknowledgement.StateVersion)
                                .ToArray())
                            {
                                pendingStateDeliveries.Remove(version);
                            }
                            break;

                        case DroneProfileUpdateMessage profile when runtime is not null:
                            if (!string.Equals(profile.SessionId, _sessionId, StringComparison.Ordinal) ||
                                !string.Equals(
                                    profile.ParticipantId,
                                    PrivateMatchOptions.ClientParticipantId,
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
                            _progress?.Report(new PrivateMatchProgress(
                                "profile",
                                "drone-profile-updated",
                                _peer.GetDiagnostics(),
                                DroneProfile: lastRemoteDroneProfile));
                            break;

                        case GoodbyeMessage when runtime is not null:
                            _diagnostics?.RecordConnection(
                                PrivateMatchConnectionState.RemoteGoodbye,
                                _peer.NowMicroseconds,
                                "peer-goodbye");
                            sessionControl.IsReady = false;
                            runtime.ClientDisconnected();
                            remoteGoodbyeReceived = true;
                            break;
                    }
                }

                if (runtime is null && secureJoinGate.TryTake(_peer.SecurityVerified, out var acceptedJoin))
                {
                    var configured = sessionControl.GetHostConfiguration(_rules, _initialHunterId);
                    var options = new PrivateMatchOptions
                    {
                        SessionId = _sessionId,
                        MatchId = _matchId,
                        HostDisplayName = _hostDisplayName,
                        ClientDisplayName = acceptedJoin.DisplayName,
                        HostAvatarBase64 = _hostAvatarBase64,
                        ClientAvatarBase64 = acceptedJoin.AvatarBase64,
                        Rules = configured.Rules,
                        InitialHunterId = configured.InitialHunterId,
                        RematchAutoReturnSeconds = configured.RematchAutoReturnSeconds,
                    };
                    runtime = new PrivateMatchHostRuntime(options, clockSync, _diagnostics);
                    Send(new JoinAcceptedMessage(_sessionId, PrivateMatchOptions.ClientParticipantId), true);
                    Send(options.ToConfiguration(), true);
                    _progress?.Report(new PrivateMatchProgress(
                        "lobby",
                        "participant-joined",
                        _peer.GetDiagnostics(),
                        Configuration: options.ToConfiguration()));
                }

                if (telemetryChannel is not null)
                {
                    while (telemetryChannel.Reader.TryRead(out var buffered))
                    {
                        var sampleTimestamp = MapBufferedTimestamp(
                            _peer.NowMicroseconds,
                            Stopwatch.GetElapsedTime(buffered.BufferedAtStopwatchTimestamp));
                        if (runtime is not null && runtime.SubmitLocalTelemetry(buffered.Sample, sampleTimestamp, out _))
                        {
                            measurements.LocalTelemetrySamples++;
                            measurements.RealTelemetryObserved = true;
                        }
                    }
                    ThrowIfPumpFailed(telemetryPump!);
                    if (ShouldFailForMissingLocalTelemetry(
                            measurements.LocalTelemetrySamples,
                            runtime?.Snapshot.Phase,
                            _peer.NowMicroseconds,
                            telemetryStartedAt))
                    {
                        throw new InvalidOperationException("local-telemetry-timeout");
                    }
                }

                if (runtime is not null)
                {
                    if (_peer.SecurityVerified && _peer.NowMicroseconds >= nextDroneProfileSendAt &&
                        sessionControl.TryGetLocalDroneProfileUpdate(
                            lastLocalDroneProfileRevision,
                            _sessionId,
                            PrivateMatchOptions.HostParticipantId,
                            out var profileRevision,
                            out var localProfileUpdate))
                    {
                        if (Send(localProfileUpdate, reliable: true))
                        {
                            lastLocalDroneProfileRevision = profileRevision;
                        }
                        else
                        {
                            nextDroneProfileSendAt = _peer.NowMicroseconds + DroneProfileUpdatePolicy.SendRetryMicroseconds;
                        }
                    }

                    var snapshot = runtime.Snapshot;
                    var rematchPrepared = false;
                    if (snapshot.Phase == MatchPhase.Finished && !runtime.IsInfectionSeriesIntermission &&
                        sessionControl.TryConsumeRematchRequest())
                    {
                        if (!runtime.ResetForRematch())
                        {
                            throw new InvalidOperationException("rematch-reset-rejected");
                        }
                        sessionControl.PrepareForRematch();
                        snapshot = runtime.Snapshot;
                        measurements.Outcome = "incomplete";
                        measurements.FailureCode = null;
                        runningReported = false;
                        retainedConnectionReported = false;
                        startSynchronizer.Reset();
                        roleTransitionSynchronizer.Reset();
                        scheduledRoleState = null;
                        roleStateRevealed = false;
                        rematchPrepared = true;
                    }
                    if (snapshot.Phase != MatchPhase.Finished && !rematchPrepared)
                    {
                        var configured = sessionControl.GetHostConfiguration(_rules, _initialHunterId);
                        if (runtime.UpdateConfiguration(
                                configured.Rules,
                                configured.InitialHunterId,
                                configured.RematchAutoReturnSeconds))
                        {
                            var configuration = runtime.Configuration;
                            Send(configuration, true);
                            _progress?.Report(new PrivateMatchProgress(
                                "lobby",
                                "configuration-updated",
                                _peer.GetDiagnostics(),
                                Configuration: configuration));
                        }
                        runtime.ReportHostReady(sessionControl.IsReady);
                        _ = runtime.Advance(_peer.NowMicroseconds);
                        snapshot = runtime.Snapshot;
                        if (sessionControl.FinishRequested && snapshot.Phase != MatchPhase.Finished)
                        {
                            runtime.Finish();
                            snapshot = runtime.Snapshot;
                        }
                    }
                    UpdateMeasurements(measurements, runtime);
                    var now = _peer.NowMicroseconds;
                    snapshot = ProcessRoleTransition(
                        runtime,
                        roleTransitionSynchronizer,
                        snapshot,
                        ref scheduledRoleState,
                        ref roleStateRevealed,
                        ref lastProgressVersion,
                        ref lastProgressAt,
                        ref lastProgressPhase,
                        ref lastProgressEventVersion,
                        ref lastSentStateVersion);

                    foreach (var delivery in scheduledRoleState is null
                                 ? pendingStateDeliveries.Values.ToArray()
                                 : [])
                    {
                        if (now < delivery.RetryAtMicroseconds)
                        {
                            continue;
                        }
                        if (delivery.Attempts >= MaximumStateDeliveryAttempts)
                        {
                            throw new InvalidOperationException("state-acknowledgement-timeout");
                        }
                        Send(delivery.Message, true, ProtocolChannel.ReliableControl);
                        delivery.Attempts++;
                        delivery.RetryAtMicroseconds = checked(now + StateAcknowledgementRetryMicroseconds);
                    }
                    var events = runtime.Events;
                    var hasNewEvent = events.Count > 0 && events[^1].StateVersion > lastSentStateVersion;
                    if (scheduledRoleState is null && !remoteGoodbyeReceived &&
                        snapshot.StateVersion > lastSentStateVersion &&
                        (hasNewEvent || now - lastStateSentAt >= StateBroadcastIntervalMicroseconds))
                    {
                        var channel = hasNewEvent
                            ? ProtocolChannel.ReliableControl
                            : ProtocolChannel.ExpiringState;
                        var stateMessage = new StateUpdateMessage(
                            runtime.CreateAuthoritativeState(),
                            RequiresAcknowledgement: hasNewEvent);
                        Send(
                            stateMessage,
                            reliable: hasNewEvent,
                            channel: channel);
                        if (hasNewEvent)
                        {
                            pendingStateDeliveries[stateMessage.State.StateVersion] = new PendingStateDelivery(
                                stateMessage,
                                checked(now + StateAcknowledgementRetryMicroseconds));
                        }
                        lastSentStateVersion = snapshot.StateVersion;
                        lastStateSentAt = now;
                        measurements.AuthoritativeStates++;
                    }
                    var latestEventVersion = events.Count == 0 ? 0 : events[^1].StateVersion;
                    var criticalProgress = snapshot.Phase != lastProgressPhase ||
                        latestEventVersion > lastProgressEventVersion;
                    if (scheduledRoleState is null && snapshot.StateVersion != lastProgressVersion &&
                        (criticalProgress || now - lastProgressAt >= StateBroadcastIntervalMicroseconds))
                    {
                        _progress?.Report(new PrivateMatchProgress(
                            "state",
                            "authoritative-state",
                            _peer.GetDiagnostics(),
                            PrivateMatchStateSnapshot.FromHost(snapshot, runtime.ReadyToStart,
                                events.Count == 0 ? null : events[^1],
                                runtime.CurrentInfectionSeries)));
                        lastDiagnosticsProgressAt = now;
                        lastProgressVersion = snapshot.StateVersion;
                        lastProgressAt = now;
                        lastProgressPhase = snapshot.Phase;
                        lastProgressEventVersion = latestEventVersion;
                    }
                    if (snapshot.Phase is MatchPhase.Countdown or MatchPhase.Running)
                    {
                        startSynchronizer.Complete();
                    }
                    else if (!runtime.ReadyToStart && startSynchronizer.TryCreateCancellation(
                                 runtime.Configuration.MatchId,
                                 "readiness-lost",
                                 out var startCancellation))
                    {
                        Send(startCancellation, true);
                        _progress?.Report(new PrivateMatchProgress(
                            "start",
                            "start-cancelled",
                            _peer.GetDiagnostics(),
                            CancelStartPresentation: true));
                    }
                    if (!runtime.ReadyToStart && !runtime.AutomaticSeriesStartRequested)
                    {
                        // A Start click belongs to the ready group that made
                        // it. If that group or its telemetry gate disappears,
                        // require a new explicit click after readiness returns.
                        sessionControl.CancelStartRequest();
                    }
                    var startProbe = startSynchronizer.Tick(
                        runtime.Configuration.MatchId,
                        _peer.NowMicroseconds,
                        sessionControl.StartRequested || runtime.AutomaticSeriesStartRequested,
                        runtime.ReadyToStart);
                    if (startProbe is not null)
                    {
                        Send(startProbe, true);
                    }
                    if (snapshot.Phase == MatchPhase.Running && measurements.SameMapObserved && !runningReported)
                    {
                        runningReported = true;
                        _progress?.Report(new PrivateMatchProgress("match", "real-match-running", _peer.GetDiagnostics()));
                    }
                    if (snapshot.Phase == MatchPhase.Finished && runtime.IsSeriesTerminal)
                    {
                        measurements.Outcome = HasPassed(measurements) ? "passed" : "failed";
                        measurements.FailureCode = measurements.Outcome == "passed" ? null : "real-match-evidence-incomplete";
                        if (ShouldCloseAfterCompletedMatch(sessionControl))
                        {
                            break;
                        }
                        if (!remoteGoodbyeReceived && !retainedConnectionReported)
                        {
                            _diagnostics?.RecordConnection(
                                PrivateMatchConnectionState.MatchFinishedConnectionRetained,
                                _peer.NowMicroseconds,
                                "match-finished");
                            retainedConnectionReported = true;
                        }
                    }
                }

                if (remoteGoodbyeReceived)
                {
                    break;
                }

                var loopNow = _peer.NowMicroseconds;
                if (_peer.Connected &&
                    ShouldReportConnectionDiagnostics(loopNow, lastDiagnosticsProgressAt))
                {
                    _progress?.Report(new PrivateMatchProgress(
                        "connection",
                        "connection-diagnostics",
                        _peer.GetDiagnostics()));
                    lastDiagnosticsProgressAt = loopNow;
                }
                ThrowIfConnectionTimedOut(
                    _peer.SecurityVerified,
                    runtime is not null,
                    loopNow,
                    sessionStartedAt,
                    secureConnectedAt,
                    lastAcceptedPacketAt);
                await sessionControl.WaitForActivityAsync(
                    MaximumNetworkPollInterval,
                    cancellationToken).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException)
        {
            MarkCancelledIfIncomplete(measurements);
            _diagnostics?.RecordConnection(
                PrivateMatchConnectionState.Closed,
                _peer.NowMicroseconds,
                "cancelled",
                _peer.LastEndReason);
            terminalConnectionReported = true;
        }
        catch (Exception exception)
        {
            measurements.Outcome = "failed";
            measurements.FailureCode = SafeFailure(exception, _peer);
            _diagnostics?.RecordConnection(
                PrivateMatchConnectionState.Failed,
                _peer.NowMicroseconds,
                measurements.FailureCode,
                _peer.LastEndReason);
            terminalConnectionReported = true;
        }
        finally
        {
            sessionControl.IsReady = false;
            telemetryCancellation.Cancel();
            if (runtime is not null)
            {
                FinalizeRuntimeForSessionEnd(measurements, runtime);
            }
            if (telemetryPump is not null)
            {
                try { await telemetryPump.ConfigureAwait(false); } catch (OperationCanceledException) { } catch { }
            }
            if (!terminalConnectionReported)
            {
                _diagnostics?.RecordConnection(
                    PrivateMatchConnectionState.Closed,
                    _peer.NowMicroseconds,
                    measurements.Outcome == "passed" ? "match-complete" : "session-stopped",
                    _peer.LastEndReason);
            }
        }
        return measurements.Build(_peer);
    }

}
