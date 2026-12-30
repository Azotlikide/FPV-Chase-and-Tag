using FPVChaseAndTag.Core.Gameplay;
using FPVChaseAndTag.Networking.Protocol;
using FPVChaseAndTag.Networking.Timing;
using FPVChaseAndTag.Networking.Transport;

namespace FPVChaseAndTag.Integration;

public static partial class PrivateMatchClientSession
{
    private static void HandleRoleTransitionSchedule(
        GnsAssistedPeer peer,
        PrivateMatchClientRuntime runtime,
        ClockSyncEstimator clockSync,
        ClientRoleTransitionSynchronizer synchronizer,
        ClientRoleTransitionStateBuffer stateBuffer,
        RoleTransitionScheduleMessage schedule,
        ref ulong sendSequence,
        PrivateMatchDiagnosticTrace? diagnostics)
    {
        var clockMapped = clockSync.TryToHostMicroseconds(peer.NowMicroseconds, out var hostNow);
        if (!synchronizer.TryAcceptSchedule(
                schedule,
                runtime.Configuration.MatchId,
                hostNow,
                clockMapped && IsRoleTransitionClockFresh(clockSync, hostNow),
                out var acknowledgement,
                out _))
        {
            if (synchronizer.CanAwaitCancellationFor(
                    schedule,
                    runtime.Configuration.MatchId))
            {
                return;
            }
            throw new InvalidOperationException("role-transition-schedule-rejected");
        }

        stateBuffer.BeginTransition(schedule);
        Send(peer, acknowledgement, ref sendSequence, true, diagnostics);
    }

    private static void HandleRoleTransitionCommit(
        GnsAssistedPeer peer,
        PrivateMatchClientRuntime runtime,
        ClockSyncEstimator clockSync,
        ClientRoleTransitionSynchronizer synchronizer,
        RoleTransitionCommitMessage commit,
        ref ulong sendSequence,
        PrivateMatchDiagnosticTrace? diagnostics)
    {
        var clockMapped = clockSync.TryToHostMicroseconds(peer.NowMicroseconds, out var hostNow);
        if (!synchronizer.TryCommit(
                commit,
                runtime.Configuration.MatchId,
                hostNow,
                clockMapped && IsRoleTransitionClockFresh(clockSync, hostNow),
                out var acknowledgement,
                out _))
        {
            // An exact proposal can become unsafe solely because the reliable
            // Commit arrived late or local clock evidence went stale. Do not
            // arm or acknowledge it; keep the frozen proposal until the host's
            // reliable cancellation arrives and permits a fresh schedule.
            if (synchronizer.CanAwaitCancellationFor(
                    commit,
                    runtime.Configuration.MatchId))
            {
                return;
            }
            throw new InvalidOperationException("role-transition-commit-rejected");
        }

        Send(peer, acknowledgement, ref sendSequence, true, diagnostics);
    }

    private static void ProcessPendingRoleReveal(
        GnsAssistedPeer peer,
        PrivateMatchClientRuntime runtime,
        ClockSyncEstimator clockSync,
        ClientRoleTransitionSynchronizer synchronizer,
        PrivateMatchMeasurements measurements,
        IProgress<PrivateMatchProgress>? progress,
        PrivateMatchDiagnosticTrace? diagnostics,
        ref ulong sendSequence,
        ref AuthoritativeState? revealedStateForAcknowledgement,
        ref long nextAcknowledgementAt,
        ref long lastDiagnosticsProgressAt)
    {
        if (synchronizer.ActiveSchedule is not null &&
            clockSync.TryToHostMicroseconds(peer.NowMicroseconds, out var revealHostNow))
        {
            if (IsRoleTransitionClockFresh(clockSync, revealHostNow) &&
                synchronizer.TryReveal(revealHostNow, out var revealedState))
            {
                var revealed = runtime.TryApply(
                    new StateUpdateMessage(revealedState, RequiresAcknowledgement: false),
                    out var revealError);
                if (!revealed && !string.Equals(
                        revealError,
                        "state version is duplicate or out of order",
                        StringComparison.Ordinal))
                {
                    throw new InvalidOperationException("role-transition-state-rejected");
                }

                SendRevealAcknowledgement(
                    peer,
                    revealedState,
                    ref sendSequence,
                    diagnostics);
                revealedStateForAcknowledgement = revealedState;
                nextAcknowledgementAt = SaturatingAdd(
                    peer.NowMicroseconds,
                    RoleRevealAcknowledgementIntervalMicroseconds);
                if (revealed)
                {
                    measurements.AuthoritativeStates++;
                    measurements.FinalStateVersion = revealedState.StateVersion;
                    measurements.FinalPhase = revealedState.Phase.ToString();
                    measurements.MapId = revealedState.MapId;
                    measurements.SameMapObserved |= !string.IsNullOrWhiteSpace(revealedState.MapId);
                    measurements.Captures = runtime.CaptureCount;
                    measurements.Pauses = runtime.PauseCount;
                    progress?.Report(new PrivateMatchProgress(
                        "state",
                        "authoritative-state",
                        peer.GetDiagnostics(),
                        PrivateMatchStateSnapshot.FromClient(revealedState, revealHostNow)));
                    lastDiagnosticsProgressAt = peer.NowMicroseconds;
                }
            }
        }

        if (synchronizer.ActiveSchedule is not null &&
            revealedStateForAcknowledgement is { } revealedForRetry &&
            peer.NowMicroseconds >= nextAcknowledgementAt)
        {
            SendRevealAcknowledgement(
                peer,
                revealedForRetry,
                ref sendSequence,
                diagnostics);
            nextAcknowledgementAt = SaturatingAdd(
                peer.NowMicroseconds,
                RoleRevealAcknowledgementIntervalMicroseconds);
        }
    }

    private static void SendRevealAcknowledgement(
        GnsAssistedPeer peer,
        AuthoritativeState state,
        ref ulong sendSequence,
        PrivateMatchDiagnosticTrace? diagnostics) =>
        Send(
            peer,
            new StateAcknowledgementMessage(state.MatchId, state.StateVersion),
            ref sendSequence,
            true,
            diagnostics);

    private static void HandleStateUpdate(
        GnsAssistedPeer peer,
        PrivateMatchClientRuntime runtime,
        ClockSyncEstimator clockSync,
        ClientRoleTransitionSynchronizer synchronizer,
        ClientRoleTransitionStateBuffer stateBuffer,
        ClientStartSynchronizer startSynchronizer,
        PrivateMatchSessionControl sessionControl,
        PrivateMatchMeasurements measurements,
        IProgress<PrivateMatchProgress>? progress,
        PrivateMatchDiagnosticTrace? diagnostics,
        StateUpdateMessage state,
        ref ulong sendSequence,
        ref AuthoritativeState? revealedStateForAcknowledgement,
        ref long nextAcknowledgementAt,
        ref bool? lastReadySent,
        ref (bool Valid, string? MapId, uint SessionEpoch)? lastTelemetryStatusSent,
        ref bool runningReported,
        ref bool retainedConnectionReported,
        ref long lastDiagnosticsProgressAt)
    {
        _ = clockSync.TryToHostMicroseconds(peer.NowMicroseconds, out var hostNow);
        if (stateBuffer.TryTakeDueBeforeNewer(
                state,
                synchronizer,
                hostNow,
                out var dueState))
        {
            ApplyStateUpdate(
                peer,
                runtime,
                clockSync,
                synchronizer,
                stateBuffer,
                startSynchronizer,
                sessionControl,
                measurements,
                progress,
                diagnostics,
                dueState,
                ref sendSequence,
                ref revealedStateForAcknowledgement,
                ref nextAcknowledgementAt,
                ref lastReadySent,
                ref lastTelemetryStatusSent,
                ref runningReported,
                ref retainedConnectionReported,
                ref lastDiagnosticsProgressAt);
        }

        var offer = stateBuffer.Offer(state, synchronizer, hostNow);
        if (offer.Disposition == ClientRoleTransitionStateDisposition.Rejected)
        {
            throw new InvalidOperationException(offer.Error ?? "role-transition-state-rejected");
        }
        if (offer.Disposition is ClientRoleTransitionStateDisposition.Buffered or
            ClientRoleTransitionStateDisposition.Coalesced)
        {
            return;
        }

        ApplyStateUpdate(
            peer,
            runtime,
            clockSync,
            synchronizer,
            stateBuffer,
            startSynchronizer,
            sessionControl,
            measurements,
            progress,
            diagnostics,
            offer.Message!,
            ref sendSequence,
            ref revealedStateForAcknowledgement,
            ref nextAcknowledgementAt,
            ref lastReadySent,
            ref lastTelemetryStatusSent,
            ref runningReported,
            ref retainedConnectionReported,
            ref lastDiagnosticsProgressAt);
    }

    private static void ProcessBufferedRoleTransitionState(
        GnsAssistedPeer peer,
        PrivateMatchClientRuntime runtime,
        ClockSyncEstimator clockSync,
        ClientRoleTransitionSynchronizer synchronizer,
        ClientRoleTransitionStateBuffer stateBuffer,
        ClientStartSynchronizer startSynchronizer,
        PrivateMatchSessionControl sessionControl,
        PrivateMatchMeasurements measurements,
        IProgress<PrivateMatchProgress>? progress,
        PrivateMatchDiagnosticTrace? diagnostics,
        ref ulong sendSequence,
        ref AuthoritativeState? revealedStateForAcknowledgement,
        ref long nextAcknowledgementAt,
        ref bool? lastReadySent,
        ref (bool Valid, string? MapId, uint SessionEpoch)? lastTelemetryStatusSent,
        ref bool runningReported,
        ref bool retainedConnectionReported,
        ref long lastDiagnosticsProgressAt)
    {
        if (!stateBuffer.HasPending ||
            !clockSync.TryToHostMicroseconds(peer.NowMicroseconds, out var hostNow) ||
            !stateBuffer.TryTakeDue(synchronizer, hostNow, out var state))
        {
            return;
        }

        ApplyStateUpdate(
            peer,
            runtime,
            clockSync,
            synchronizer,
            stateBuffer,
            startSynchronizer,
            sessionControl,
            measurements,
            progress,
            diagnostics,
            state,
            ref sendSequence,
            ref revealedStateForAcknowledgement,
            ref nextAcknowledgementAt,
            ref lastReadySent,
            ref lastTelemetryStatusSent,
            ref runningReported,
            ref retainedConnectionReported,
            ref lastDiagnosticsProgressAt);
    }

    private static void ApplyStateUpdate(
        GnsAssistedPeer peer,
        PrivateMatchClientRuntime runtime,
        ClockSyncEstimator clockSync,
        ClientRoleTransitionSynchronizer synchronizer,
        ClientRoleTransitionStateBuffer stateBuffer,
        ClientStartSynchronizer startSynchronizer,
        PrivateMatchSessionControl sessionControl,
        PrivateMatchMeasurements measurements,
        IProgress<PrivateMatchProgress>? progress,
        PrivateMatchDiagnosticTrace? diagnostics,
        StateUpdateMessage state,
        ref ulong sendSequence,
        ref AuthoritativeState? revealedStateForAcknowledgement,
        ref long nextAcknowledgementAt,
        ref bool? lastReadySent,
        ref (bool Valid, string? MapId, uint SessionEpoch)? lastTelemetryStatusSent,
        ref bool runningReported,
        ref bool retainedConnectionReported,
        ref long lastDiagnosticsProgressAt)
    {
        var application = stateBuffer.Apply(runtime, synchronizer, state);
        if (!application.Accepted)
        {
            throw new InvalidOperationException("state-rejected");
        }
        diagnostics?.RecordAuthoritativeState(
            PrivateMatchDiagnosticDirection.Received,
            peer.NowMicroseconds,
            state.State);
        if (application.Acknowledgement is { } acknowledgement)
        {
            Send(peer, acknowledgement, ref sendSequence, true, diagnostics);
        }
        if (application.CompletedRoleTransition)
        {
            revealedStateForAcknowledgement = null;
            nextAcknowledgementAt = -1;
        }
        if (!application.Applied)
        {
            return;
        }

        if (application.PreviousPhase == MatchPhase.Finished &&
            state.State.Phase is MatchPhase.Lobby or MatchPhase.Ready)
        {
            var continuesSeries = state.State.InfectionSeries?.Status == InfectionSeriesStatus.InProgress;
            if (!continuesSeries)
            {
                sessionControl.PrepareForRematch();
            }
            startSynchronizer.Reset();
            lastReadySent = null;
            lastTelemetryStatusSent = null;
            measurements.Outcome = "incomplete";
            measurements.FailureCode = null;
            runningReported = false;
            retainedConnectionReported = false;
        }
        measurements.AuthoritativeStates++;
        measurements.FinalStateVersion = state.State.StateVersion;
        measurements.FinalPhase = state.State.Phase.ToString();
        measurements.MapId = state.State.MapId;
        measurements.SameMapObserved |= !string.IsNullOrWhiteSpace(state.State.MapId);
        measurements.Captures = runtime.CaptureCount;
        measurements.Pauses = runtime.PauseCount;
        var presentation = clockSync.TryToHostMicroseconds(peer.NowMicroseconds, out var estimatedHostNow)
            ? PrivateMatchStateSnapshot.FromClient(state.State, estimatedHostNow)
            : PrivateMatchStateSnapshot.FromClient(state.State);
        progress?.Report(new PrivateMatchProgress(
            "state",
            "authoritative-state",
            peer.GetDiagnostics(),
            presentation));
        lastDiagnosticsProgressAt = peer.NowMicroseconds;
        if (state.State.Phase == MatchPhase.Running && !runningReported)
        {
            runningReported = true;
            progress?.Report(new PrivateMatchProgress("match", "real-match-running", peer.GetDiagnostics()));
        }
        if (state.State.Phase == MatchPhase.Finished &&
            state.State.InfectionSeries?.Status is not InfectionSeriesStatus.InProgress)
        {
            measurements.Outcome = HasPassed(measurements) ? "passed" : "failed";
            measurements.FailureCode = measurements.Outcome == "passed" ? null : "real-match-evidence-incomplete";
            if (sessionControl.KeepConnectionOpenAfterMatch && !retainedConnectionReported)
            {
                diagnostics?.RecordConnection(
                    PrivateMatchConnectionState.MatchFinishedConnectionRetained,
                    peer.NowMicroseconds,
                    "match-finished");
                retainedConnectionReported = true;
            }
        }
    }

    private static bool IsRoleTransitionClockFresh(
        ClockSyncEstimator clockSync,
        long estimatedHostNowMicroseconds) =>
        clockSync.SampleCount >= RequiredClockSamples &&
        clockSync.LatestRoundTripMicroseconds < PrivateMatchHostRuntime.MaximumFairRoundTripMicroseconds &&
        clockSync.OffsetUncertaintyAtHostTime(estimatedHostNowMicroseconds) <=
            PrivateMatchHostRuntime.MaximumFairOffsetUncertaintyMicroseconds &&
        clockSync.IsFreshAtHostTime(
            estimatedHostNowMicroseconds,
            PrivateMatchHostRuntime.MaximumClockMappingAgeMicroseconds);

    private static long SaturatingAdd(long value, long increment) =>
        increment > 0 && value > long.MaxValue - increment ? long.MaxValue : value + increment;
}

internal enum ClientRoleTransitionStateDisposition
{
    ApplyNow,
    Buffered,
    Coalesced,
    Rejected,
}

internal readonly record struct ClientRoleTransitionStateOffer(
    ClientRoleTransitionStateDisposition Disposition,
    StateUpdateMessage? Message = null,
    string? Error = null);

internal readonly record struct ClientRoleTransitionStateApplication(
    bool Accepted,
    bool Applied,
    bool CompletedRoleTransition,
    MatchPhase? PreviousPhase,
    StateAcknowledgementMessage? Acknowledgement,
    string? Error);

internal sealed partial class ClientRoleTransitionStateBuffer
{
    private StateUpdateMessage? _pending;
    private string? _matchId;
    private ulong _transitionId;
    private ulong _captureStateVersion;

    public bool HasPending => _pending is not null;

    public void BeginTransition(RoleTransitionScheduleMessage schedule)
    {
        ArgumentNullException.ThrowIfNull(schedule);
        var sameTransition = string.Equals(_matchId, schedule.MatchId, StringComparison.Ordinal) &&
            _transitionId == schedule.TransitionId &&
            _captureStateVersion == schedule.CaptureStateVersion;
        if (!sameTransition)
        {
            _pending = null;
        }
        _matchId = schedule.MatchId;
        _transitionId = schedule.TransitionId;
        _captureStateVersion = schedule.CaptureStateVersion;
    }

    public bool TryTakeDue(
        ClientRoleTransitionSynchronizer synchronizer,
        long estimatedHostNowMicroseconds,
        out StateUpdateMessage message)
    {
        ArgumentNullException.ThrowIfNull(synchronizer);
        message = null!;
        if (_pending is not { } pending ||
            !synchronizer.IsResumeDue(estimatedHostNowMicroseconds))
        {
            return false;
        }

        _pending = null;
        message = pending;
        return true;
    }

    public ClientRoleTransitionStateApplication Apply(
        PrivateMatchClientRuntime runtime,
        ClientRoleTransitionSynchronizer synchronizer,
        StateUpdateMessage message)
    {
        ArgumentNullException.ThrowIfNull(runtime);
        ArgumentNullException.ThrowIfNull(synchronizer);
        ArgumentNullException.ThrowIfNull(message);
        var previousPhase = runtime.CurrentState?.Phase;
        var completesTransition = synchronizer.ActiveSchedule is { } active &&
            message.State.StateVersion > active.PostCaptureState.StateVersion;
        var applied = runtime.TryApply(message, out var error);
        var duplicate = !applied && string.Equals(
            error,
            "state version is duplicate or out of order",
            StringComparison.Ordinal);
        if (!applied && !duplicate)
        {
            return new(false, false, false, previousPhase, null, error);
        }

        var acknowledgement = message.RequiresAcknowledgement
            ? new StateAcknowledgementMessage(message.State.MatchId, message.State.StateVersion)
            : null;
        if (completesTransition)
        {
            synchronizer.Reset();
            Clear();
        }
        return new(true, applied, completesTransition, previousPhase, acknowledgement, null);
    }

    public void Clear()
    {
        _pending = null;
        _matchId = null;
        _transitionId = 0;
        _captureStateVersion = 0;
    }

    private static bool IsCoherentCompletion(
        AuthoritativeState state,
        RoleTransitionScheduleMessage schedule)
    {
        // A map/session boundary closes the host fairness gate until both
        // participants provide a fresh common same-map frame. The resulting
        // authoritative completion may therefore name a new map while the
        // committed capture identity, hunter and roles remain unchanged.
        if (state.Phase is not (MatchPhase.Running or MatchPhase.Finished) ||
            !string.Equals(state.MatchId, schedule.MatchId, StringComparison.Ordinal) ||
            string.IsNullOrWhiteSpace(state.MapId) ||
            !string.Equals(state.Hunter, schedule.PostCaptureState.Hunter, StringComparison.Ordinal) ||
            state.Players.Count != schedule.PostCaptureState.Players.Count)
        {
            return false;
        }

        return schedule.PostCaptureState.Players.All(expected =>
            state.Players.Any(actual =>
                string.Equals(actual.PlayerId, expected.PlayerId, StringComparison.Ordinal) &&
                actual.Role == expected.Role));
    }

    private static bool StrictlyEquals(StateUpdateMessage left, StateUpdateMessage right) =>
        left.RequiresAcknowledgement == right.RequiresAcknowledgement &&
        string.Equals(left.State.MatchId, right.State.MatchId, StringComparison.Ordinal) &&
        left.State.StateVersion == right.State.StateVersion &&
        left.State.Phase == right.State.Phase &&
        left.State.GameMode == right.State.GameMode &&
        string.Equals(left.State.Hunter, right.State.Hunter, StringComparison.Ordinal) &&
        left.State.Hunters.SequenceEqual(right.State.Hunters, StringComparer.Ordinal) &&
        left.State.CountdownRemainingTicks == right.State.CountdownRemainingTicks &&
        left.State.RunningElapsedTicks == right.State.RunningElapsedTicks &&
        left.State.MatchRemainingTicks == right.State.MatchRemainingTicks &&
        string.Equals(left.State.MapId, right.State.MapId, StringComparison.Ordinal) &&
        EqualityComparer<AuthoritativeEvent?>.Default.Equals(
            left.State.LastEvent,
            right.State.LastEvent) &&
        left.State.HostTimelineTimestampMicroseconds == right.State.HostTimelineTimestampMicroseconds &&
        InfectionSeriesStatesMatch(left.State.InfectionSeries, right.State.InfectionSeries) &&
        left.State.Players.SequenceEqual(right.State.Players);

    private static bool InfectionSeriesStatesMatch(
        AuthoritativeInfectionSeriesState? left,
        AuthoritativeInfectionSeriesState? right) =>
        left is null && right is null ||
        left is not null && right is not null &&
        left.CurrentRound == right.CurrentRound &&
        left.CompletedRounds == right.CompletedRounds &&
        left.TotalRounds == right.TotalRounds &&
        left.Status == right.Status &&
        left.IntermissionRemainingTicks == right.IntermissionRemainingTicks &&
        left.PreparingNextRound == right.PreparingNextRound &&
        left.HunterOrder.SequenceEqual(right.HunterOrder, StringComparer.Ordinal);
}
