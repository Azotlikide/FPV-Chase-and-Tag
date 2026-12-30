using FPVChaseAndTag.Core.Gameplay;
using FPVChaseAndTag.Networking.Protocol;

namespace FPVChaseAndTag.Integration;

/// <summary>
/// Legacy protocol-V5 delayed-reveal state machine. The current production
/// host runtime commits captures immediately and uses ordinary reliable state
/// acknowledgements; this remains bounded for compatibility and hostile-input
/// regression tests only.
/// </summary>
internal sealed class HostRoleTransitionSynchronizer
{
    internal const long MinimumAcknowledgementLeadMicroseconds = 250_000;
    internal const long MinimumHandshakeProcessingReserveMicroseconds = 250_000;
    internal const long MinimumRevealLeadMicroseconds =
        MinimumAcknowledgementLeadMicroseconds + MinimumHandshakeProcessingReserveMicroseconds;
    internal const long MaximumRevealLeadMicroseconds = 5_000_000;
    internal const long RevealToResumeMicroseconds = 1_000_000;

    private ulong _lastTransitionId;
    private RoleTransitionScheduleMessage? _pendingSchedule;
    private RoleTransitionScheduleMessage? _commitPendingSchedule;
    private RoleTransitionScheduleMessage? _committedSchedule;
    private bool _clientRevealConfirmed;

    public RoleTransitionScheduleMessage? ActiveSchedule =>
        _committedSchedule ?? _commitPendingSchedule ?? _pendingSchedule;

    public RoleTransitionScheduleMessage? CommittedSchedule => _committedSchedule;

    public bool ClientRevealConfirmed => _clientRevealConfirmed;

    public bool TrySchedule(
        AuthoritativeState postCaptureState,
        long hostNowMicroseconds,
        int roundTripMilliseconds,
        int maximumJitterMicroseconds,
        out RoleTransitionScheduleMessage schedule)
    {
        ArgumentNullException.ThrowIfNull(postCaptureState);
        schedule = null!;
        if (ActiveSchedule is not null || hostNowMicroseconds < 0 ||
            roundTripMilliseconds < 0 || maximumJitterMicroseconds < 0 ||
            postCaptureState.HostTimelineTimestampMicroseconds > hostNowMicroseconds ||
            postCaptureState.Phase != MatchPhase.Paused ||
            postCaptureState.LastEvent is not { Kind: GameEventKind.Capture } capture)
        {
            return false;
        }

        var lead = CalculateRevealLeadMicroseconds(
            roundTripMilliseconds,
            maximumJitterMicroseconds);
        var reveal = SaturatingAdd(hostNowMicroseconds, lead);
        var resume = SaturatingAdd(reveal, RevealToResumeMicroseconds);
        if (resume == long.MaxValue)
        {
            return false;
        }

        var scheduledState = postCaptureState with
        {
            HostTimelineTimestampMicroseconds = hostNowMicroseconds,
        };
        _lastTransitionId = checked(_lastTransitionId + 1);
        schedule = new RoleTransitionScheduleMessage(
            postCaptureState.MatchId,
            _lastTransitionId,
            capture.StateVersion,
            capture.EventId,
            scheduledState,
            reveal,
            resume);
        _pendingSchedule = schedule;
        return true;
    }

    public bool TryConfirmSchedule(
        RoleTransitionScheduleAcknowledgementMessage acknowledgement,
        string expectedMatchId,
        long receivedAtMicroseconds,
        long processedAtMicroseconds,
        bool fairnessReady,
        out RoleTransitionScheduleMessage committedSchedule)
    {
        ArgumentNullException.ThrowIfNull(acknowledgement);
        committedSchedule = null!;
        if (_pendingSchedule is not { } pending || receivedAtMicroseconds < 0 ||
            processedAtMicroseconds < receivedAtMicroseconds || !fairnessReady ||
            !string.Equals(expectedMatchId, pending.MatchId, StringComparison.Ordinal) ||
            !AcknowledgesExactly(acknowledgement, pending))
        {
            return false;
        }

        var acknowledgementDeadline = pending.RevealHostMicroseconds -
            MinimumAcknowledgementLeadMicroseconds;
        if (receivedAtMicroseconds >= acknowledgementDeadline ||
            processedAtMicroseconds >= acknowledgementDeadline)
        {
            return false;
        }

        _pendingSchedule = null;
        _commitPendingSchedule = pending;
        committedSchedule = pending;
        return true;
    }

    public bool TryConfirmCommit(
        RoleTransitionCommitAcknowledgementMessage acknowledgement,
        string expectedMatchId,
        long receivedAtMicroseconds,
        long processedAtMicroseconds,
        bool fairnessReady,
        out RoleTransitionScheduleMessage committedSchedule)
    {
        ArgumentNullException.ThrowIfNull(acknowledgement);
        committedSchedule = null!;
        if (_commitPendingSchedule is not { } pending || receivedAtMicroseconds < 0 ||
            processedAtMicroseconds < receivedAtMicroseconds ||
            !fairnessReady || !AcknowledgesCommitExactly(acknowledgement, pending) ||
            !string.Equals(expectedMatchId, pending.MatchId, StringComparison.Ordinal))
        {
            return false;
        }

        var acknowledgementDeadline = pending.RevealHostMicroseconds -
            MinimumAcknowledgementLeadMicroseconds;
        if (receivedAtMicroseconds >= acknowledgementDeadline ||
            processedAtMicroseconds >= acknowledgementDeadline)
        {
            return false;
        }

        _commitPendingSchedule = null;
        _committedSchedule = pending;
        committedSchedule = pending;
        return true;
    }

    public bool NeedsReschedule(long hostNowMicroseconds) =>
        (_commitPendingSchedule ?? _pendingSchedule) is { } pending &&
        hostNowMicroseconds >= pending.RevealHostMicroseconds -
            MinimumAcknowledgementLeadMicroseconds;

    public bool ShouldReveal(long hostNowMicroseconds) =>
        _committedSchedule is { } committed &&
        hostNowMicroseconds >= committed.RevealHostMicroseconds;

    public bool ShouldResume(long hostNowMicroseconds) =>
        _committedSchedule is { } committed && _clientRevealConfirmed &&
        hostNowMicroseconds >= committed.ResumeHostMicroseconds;

    public bool TryConfirmReveal(
        StateAcknowledgementMessage acknowledgement,
        string expectedMatchId,
        long receivedAtMicroseconds,
        long processedAtMicroseconds)
    {
        ArgumentNullException.ThrowIfNull(acknowledgement);
        if (_committedSchedule is not { } committed ||
            receivedAtMicroseconds < 0 || processedAtMicroseconds < receivedAtMicroseconds ||
            !string.Equals(acknowledgement.MatchId, expectedMatchId, StringComparison.Ordinal) ||
            acknowledgement.StateVersion != committed.PostCaptureState.StateVersion ||
            receivedAtMicroseconds < committed.RevealHostMicroseconds ||
            processedAtMicroseconds >= committed.ResumeHostMicroseconds)
        {
            return false;
        }

        _clientRevealConfirmed = true;
        return true;
    }

    public bool TryCreateCancellation(
        string expectedMatchId,
        string reason,
        out RoleTransitionCancellationMessage cancellation)
    {
        cancellation = null!;
        // ACK2 is the point of no return. Once both peers have committed to
        // the shared reveal instant, cancelling could reach the client after
        // it has already revealed and would recreate a unilateral advantage.
        if (_committedSchedule is not null || ActiveSchedule is not { } active)
        {
            return false;
        }
        if (!string.Equals(expectedMatchId, active.MatchId, StringComparison.Ordinal) ||
            string.IsNullOrWhiteSpace(reason) || reason.Length > 64)
        {
            throw new ArgumentException("The role-transition cancellation is invalid.");
        }

        cancellation = new RoleTransitionCancellationMessage(
            active.MatchId,
            active.TransitionId,
            active.CaptureStateVersion,
            reason);
        Reset();
        return true;
    }

    public void Complete() => Reset();

    public void Reset()
    {
        _pendingSchedule = null;
        _commitPendingSchedule = null;
        _committedSchedule = null;
        _clientRevealConfirmed = false;
    }

    internal static long CalculateRevealLeadMicroseconds(
        int roundTripMilliseconds,
        int maximumJitterMicroseconds)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(roundTripMilliseconds);
        ArgumentOutOfRangeException.ThrowIfNegative(maximumJitterMicroseconds);
        var roundTrip = Math.Clamp((long)roundTripMilliseconds * 1_000L, 0, 120_000_000);
        var jitter = Math.Clamp((long)maximumJitterMicroseconds, 0, 120_000_000);
        // Schedule, ACK1, Commit and ACK2 cross four one-way network legs,
        // which is conservatively two complete RTTs. The acknowledgement
        // cutoff reserves a fixed pre-reveal preparation window; the second
        // fixed reserve absorbs bounded application/dispatcher processing.
        // Healthy peers therefore avoid the former arbitrary one-second
        // floor while higher measured latency and jitter still move reveal
        // farther into the future and ultimately retain the five-second cap.
        var margin = Math.Min(
            MaximumRevealLeadMicroseconds - MinimumRevealLeadMicroseconds,
            SaturatingAdd(roundTrip * 2, jitter * 2));
        return MinimumRevealLeadMicroseconds + margin;
    }

    private static bool AcknowledgesExactly(
        RoleTransitionScheduleAcknowledgementMessage acknowledgement,
        RoleTransitionScheduleMessage schedule) =>
        string.Equals(acknowledgement.MatchId, schedule.MatchId, StringComparison.Ordinal) &&
        acknowledgement.TransitionId == schedule.TransitionId &&
        acknowledgement.CaptureStateVersion == schedule.CaptureStateVersion &&
        string.Equals(acknowledgement.CaptureEventId, schedule.CaptureEventId, StringComparison.Ordinal) &&
        acknowledgement.RevealHostMicroseconds == schedule.RevealHostMicroseconds &&
        acknowledgement.ResumeHostMicroseconds == schedule.ResumeHostMicroseconds;

    private static bool AcknowledgesCommitExactly(
        RoleTransitionCommitAcknowledgementMessage acknowledgement,
        RoleTransitionScheduleMessage schedule) =>
        string.Equals(acknowledgement.MatchId, schedule.MatchId, StringComparison.Ordinal) &&
        acknowledgement.TransitionId == schedule.TransitionId &&
        acknowledgement.CaptureStateVersion == schedule.CaptureStateVersion &&
        string.Equals(acknowledgement.CaptureEventId, schedule.CaptureEventId, StringComparison.Ordinal) &&
        acknowledgement.RevealHostMicroseconds == schedule.RevealHostMicroseconds &&
        acknowledgement.ResumeHostMicroseconds == schedule.ResumeHostMicroseconds;

    private static long SaturatingAdd(long value, long increment) =>
        increment > 0 && value > long.MaxValue - increment ? long.MaxValue : value + increment;
}

/// <summary>
/// Caches post-capture state until the common reveal deadline. Receiving a
/// schedule never changes the visible replica on its own.
/// </summary>
internal sealed class ClientRoleTransitionSynchronizer
{
    private RoleTransitionScheduleMessage? _activeSchedule;
    private RoleTransitionScheduleMessage? _awaitingCancellationSchedule;
    private bool _committed;
    private bool _revealed;

    public RoleTransitionScheduleMessage? ActiveSchedule => _activeSchedule;

    public bool IsCommitted => _committed;

    public bool IsRevealed => _revealed;

    public bool TryAcceptSchedule(
        RoleTransitionScheduleMessage schedule,
        string expectedMatchId,
        long estimatedHostNowMicroseconds,
        bool clockFresh,
        out RoleTransitionScheduleAcknowledgementMessage acknowledgement,
        out string error)
    {
        ArgumentNullException.ThrowIfNull(schedule);
        acknowledgement = null!;
        error = string.Empty;
        if (!string.Equals(schedule.MatchId, expectedMatchId, StringComparison.Ordinal) ||
            schedule.PostCaptureState.Phase != MatchPhase.Paused ||
            schedule.PostCaptureState.LastEvent is not { Kind: GameEventKind.Capture } capture ||
            capture.StateVersion != schedule.CaptureStateVersion ||
            !string.Equals(capture.EventId, schedule.CaptureEventId, StringComparison.Ordinal) ||
            schedule.ResumeHostMicroseconds - schedule.RevealHostMicroseconds !=
                HostRoleTransitionSynchronizer.RevealToResumeMicroseconds)
        {
            error = "role transition schedule is invalid";
            return false;
        }

        if (_activeSchedule is { } active && !SchedulesMatch(active, schedule) ||
            _awaitingCancellationSchedule is { } awaiting && !SchedulesMatch(awaiting, schedule))
        {
            error = "another role transition is already active";
            return false;
        }

        // A temporarily untrustworthy clock cannot safely arm or acknowledge
        // the proposal. Keep only its bounded identity so the reliable host
        // cancellation can be accepted instead of terminating the session.
        if (!clockFresh || estimatedHostNowMicroseconds < 0)
        {
            _awaitingCancellationSchedule ??= schedule;
            error = "role transition schedule is awaiting cancellation";
            return false;
        }

        var earliestReveal = Math.Max(0, estimatedHostNowMicroseconds - 100_000);
        var latestReveal = SaturatingAdd(
            estimatedHostNowMicroseconds,
            HostRoleTransitionSynchronizer.MaximumRevealLeadMicroseconds);
        if (schedule.RevealHostMicroseconds > latestReveal)
        {
            error = "role transition reveal is outside the accepted clock window";
            return false;
        }
        if (schedule.RevealHostMicroseconds < earliestReveal)
        {
            _awaitingCancellationSchedule ??= schedule;
            error = "role transition schedule arrived after its safe reveal window";
            return false;
        }

        _activeSchedule = schedule;
        _awaitingCancellationSchedule = null;
        acknowledgement = new RoleTransitionScheduleAcknowledgementMessage(
            schedule.MatchId,
            schedule.TransitionId,
            schedule.CaptureStateVersion,
            schedule.CaptureEventId,
            schedule.RevealHostMicroseconds,
            schedule.ResumeHostMicroseconds);
        return true;
    }

    public bool CanAwaitCancellationFor(
        RoleTransitionScheduleMessage schedule,
        string expectedMatchId) =>
        !_committed &&
        string.Equals(schedule.MatchId, expectedMatchId, StringComparison.Ordinal) &&
        (_activeSchedule is { } active && SchedulesMatch(active, schedule) ||
         _awaitingCancellationSchedule is { } awaiting && SchedulesMatch(awaiting, schedule));

    public bool TryCommit(
        RoleTransitionCommitMessage commit,
        string expectedMatchId,
        long estimatedHostNowMicroseconds,
        bool clockFresh,
        out RoleTransitionCommitAcknowledgementMessage acknowledgement,
        out string error)
    {
        ArgumentNullException.ThrowIfNull(commit);
        acknowledgement = null!;
        error = string.Empty;
        if (_activeSchedule is not { } active ||
            !CommitMatchesActiveSchedule(commit, expectedMatchId, active))
        {
            error = "role transition commit does not match the active schedule";
            return false;
        }

        // Reliable delivery may repeat Commit after ACK2 was lost. Once armed,
        // returning the same acknowledgement is idempotent and cannot expose a
        // role any earlier than the already committed shared deadline.
        if (_committed)
        {
            acknowledgement = CreateCommitAcknowledgement(active);
            return true;
        }

        if (!clockFresh || estimatedHostNowMicroseconds < 0 ||
            estimatedHostNowMicroseconds >= active.RevealHostMicroseconds -
                HostRoleTransitionSynchronizer.MinimumAcknowledgementLeadMicroseconds)
        {
            error = "role transition commit is no longer safely actionable";
            return false;
        }

        _committed = true;
        acknowledgement = CreateCommitAcknowledgement(active);
        return true;
    }

    public bool CanAwaitCancellationFor(
        RoleTransitionCommitMessage commit,
        string expectedMatchId) =>
        !_committed &&
        _activeSchedule is { } active &&
        CommitMatchesActiveSchedule(commit, expectedMatchId, active);

    public bool TryReveal(long estimatedHostNowMicroseconds, out AuthoritativeState state)
    {
        state = null!;
        if (_activeSchedule is not { } active || !_committed || _revealed ||
            estimatedHostNowMicroseconds < active.RevealHostMicroseconds)
        {
            return false;
        }

        _revealed = true;
        state = active.PostCaptureState;
        return true;
    }

    public bool IsResumeDue(long estimatedHostNowMicroseconds) =>
        _activeSchedule is { } active && _revealed &&
        estimatedHostNowMicroseconds >= active.ResumeHostMicroseconds;

    public bool TryCancel(
        RoleTransitionCancellationMessage cancellation,
        string expectedMatchId,
        out string error)
    {
        ArgumentNullException.ThrowIfNull(cancellation);
        error = string.Empty;
        // A received Commit arms the shared reveal. A delayed cancellation
        // must never roll that decision back, whether it arrives just before
        // or after the local reveal.
        if (_committed || _revealed)
        {
            // Preserve the armed/revealed schedule rather than rolling it
            // back. If ACK2 itself was lost, simultaneous knowledge is
            // impossible (the two-generals limit); the authoritative host
            // remains frozen and the session treats this rejection as fatal.
            error = "a committed role transition cannot be cancelled";
            return false;
        }

        var cancellationTarget = _activeSchedule ?? _awaitingCancellationSchedule;
        if (cancellationTarget is not { } active ||
            !string.Equals(cancellation.MatchId, expectedMatchId, StringComparison.Ordinal) ||
            cancellation.TransitionId != active.TransitionId ||
            cancellation.CaptureStateVersion != active.CaptureStateVersion)
        {
            error = "role transition cancellation does not match the active schedule";
            return false;
        }

        Reset();
        return true;
    }

    public void Reset()
    {
        _activeSchedule = null;
        _awaitingCancellationSchedule = null;
        _committed = false;
        _revealed = false;
    }

    private static bool SchedulesMatch(
        RoleTransitionScheduleMessage left,
        RoleTransitionScheduleMessage right) =>
        left.MatchId == right.MatchId &&
        left.TransitionId == right.TransitionId &&
        left.CaptureStateVersion == right.CaptureStateVersion &&
        left.CaptureEventId == right.CaptureEventId &&
        left.RevealHostMicroseconds == right.RevealHostMicroseconds &&
        left.ResumeHostMicroseconds == right.ResumeHostMicroseconds &&
        StatesMatch(left.PostCaptureState, right.PostCaptureState);

    private static bool CommitMatchesActiveSchedule(
        RoleTransitionCommitMessage commit,
        string expectedMatchId,
        RoleTransitionScheduleMessage active) =>
        string.Equals(commit.MatchId, expectedMatchId, StringComparison.Ordinal) &&
        commit.TransitionId == active.TransitionId &&
        commit.CaptureStateVersion == active.CaptureStateVersion &&
        string.Equals(commit.CaptureEventId, active.CaptureEventId, StringComparison.Ordinal) &&
        commit.RevealHostMicroseconds == active.RevealHostMicroseconds &&
        commit.ResumeHostMicroseconds == active.ResumeHostMicroseconds;

    private static RoleTransitionCommitAcknowledgementMessage CreateCommitAcknowledgement(
        RoleTransitionScheduleMessage active) => new(
        active.MatchId,
        active.TransitionId,
        active.CaptureStateVersion,
        active.CaptureEventId,
        active.RevealHostMicroseconds,
        active.ResumeHostMicroseconds);

    private static bool StatesMatch(AuthoritativeState left, AuthoritativeState right) =>
        left.MatchId == right.MatchId &&
        left.StateVersion == right.StateVersion &&
        left.Phase == right.Phase &&
        left.GameMode == right.GameMode &&
        left.Hunter == right.Hunter &&
        left.Hunters.SequenceEqual(right.Hunters) &&
        left.CountdownRemainingTicks == right.CountdownRemainingTicks &&
        left.RunningElapsedTicks == right.RunningElapsedTicks &&
        left.MatchRemainingTicks == right.MatchRemainingTicks &&
        left.MapId == right.MapId &&
        Equals(left.LastEvent, right.LastEvent) &&
        left.HostTimelineTimestampMicroseconds == right.HostTimelineTimestampMicroseconds &&
        InfectionSeriesStatesMatch(left.InfectionSeries, right.InfectionSeries) &&
        left.Players.SequenceEqual(right.Players);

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

    private static long SaturatingAdd(long value, long increment) =>
        increment > 0 && value > long.MaxValue - increment ? long.MaxValue : value + increment;
}
