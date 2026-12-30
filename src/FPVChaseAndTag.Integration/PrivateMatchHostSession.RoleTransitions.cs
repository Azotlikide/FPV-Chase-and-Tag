using FPVChaseAndTag.Core.Gameplay;
using FPVChaseAndTag.Networking.Protocol;

namespace FPVChaseAndTag.Integration;

public sealed partial class PrivateMatchHostSession
{
    private MatchSnapshot ProcessRoleTransition(
        PrivateMatchHostRuntime runtime,
        HostRoleTransitionSynchronizer synchronizer,
        MatchSnapshot snapshot,
        ref AuthoritativeState? scheduledState,
        ref bool stateRevealed,
        ref ulong lastProgressVersion,
        ref long lastProgressAt,
        ref MatchPhase? lastProgressPhase,
        ref ulong lastProgressEventVersion,
        ref ulong lastSentStateVersion)
    {
        if (!runtime.IsRoleTransitionPending)
        {
            if (scheduledState is not null)
            {
                if (synchronizer.TryCreateCancellation(
                        runtime.Configuration.MatchId,
                        "transition-no-longer-active",
                        out var cancellation))
                {
                    Send(cancellation, true);
                }
                synchronizer.Reset();
                scheduledState = null;
                stateRevealed = false;
            }
            return snapshot;
        }

        scheduledState ??= runtime.CreateAuthoritativeState();
        if (scheduledState.LastEvent is not { Kind: GameEventKind.Capture } capture)
        {
            throw new InvalidOperationException("role-transition-capture-missing");
        }

        var now = _peer.NowMicroseconds;
        var activeSchedule = synchronizer.ActiveSchedule;
        // Once ACK2 has committed the schedule, reveal is irrevocable. If a
        // fairness prerequisite later disappears, both peers still reveal at
        // the agreed instant and remain frozen until safe resume proof exists.
        var cancelReason = !stateRevealed && synchronizer.CommittedSchedule is null
            ? !runtime.RoleTransitionFairnessReady
                ? "fairness-gate-closed"
                : synchronizer.NeedsReschedule(now)
                    ? "acknowledgement-timeout"
                    : activeSchedule is { } active && now >= active.ResumeHostMicroseconds
                        ? "reveal-deadline-missed"
                        : null
            : null;
        if (cancelReason is not null && synchronizer.TryCreateCancellation(
                runtime.Configuration.MatchId,
                cancelReason,
                out var roleCancellation))
        {
            Send(roleCancellation, true);
        }

        if (synchronizer.ActiveSchedule is null && runtime.RoleTransitionFairnessReady)
        {
            var connection = _peer.GetDiagnostics();
            if (synchronizer.TrySchedule(
                    scheduledState,
                    now,
                    connection.RoundTripMilliseconds,
                    connection.MaximumJitterMicroseconds,
                    out var schedule))
            {
                Send(schedule, true);
            }
        }

        if (!stateRevealed && synchronizer.ShouldReveal(now))
        {
            _progress?.Report(new PrivateMatchProgress(
                "state",
                "authoritative-state",
                _peer.GetDiagnostics(),
                PrivateMatchStateSnapshot.FromClient(scheduledState, now)));
            stateRevealed = true;
            lastProgressVersion = scheduledState.StateVersion;
            lastProgressAt = now;
            lastProgressPhase = scheduledState.Phase;
            lastProgressEventVersion = capture.StateVersion;
            lastSentStateVersion = Math.Max(lastSentStateVersion, scheduledState.StateVersion);
        }

        if (stateRevealed &&
            synchronizer.CommittedSchedule is { } committed &&
            synchronizer.ShouldResume(now) &&
            synchronizer.ClientRevealConfirmed &&
            runtime.TryResumeRoleTransition(committed.ResumeHostMicroseconds))
        {
            synchronizer.Complete();
            scheduledState = null;
            stateRevealed = false;
            snapshot = runtime.Snapshot;
        }

        return snapshot;
    }
}
