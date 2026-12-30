using FPVChaseAndTag.Core.Gameplay;
using FPVChaseAndTag.Integration;
using FPVChaseAndTag.Networking.Protocol;

partial class Program
{
    static void ClientPreservesUnsafeScheduleIdentityUntilCancellation()
    {
        var state = CapturedTransitionState();
        var host = new HostRoleTransitionSynchronizer();
        True(host.TrySchedule(state, 1_100_000, 20, 2_000, out var schedule));

        var staleClockClient = new ClientRoleTransitionSynchronizer();
        False(staleClockClient.TryAcceptSchedule(
            schedule,
            state.MatchId,
            estimatedHostNowMicroseconds: 1_120_000,
            clockFresh: false,
            out _,
            out _));
        True(staleClockClient.CanAwaitCancellationFor(schedule, state.MatchId));
        True(staleClockClient.ActiveSchedule is null);
        False(staleClockClient.IsCommitted);
        False(staleClockClient.TryReveal(schedule.RevealHostMicroseconds, out _));

        var altered = schedule with { TransitionId = schedule.TransitionId + 1 };
        False(staleClockClient.TryAcceptSchedule(
            altered,
            state.MatchId,
            estimatedHostNowMicroseconds: 1_120_000,
            clockFresh: true,
            out _,
            out _));
        False(staleClockClient.CanAwaitCancellationFor(altered, state.MatchId));

        var cancellation = new RoleTransitionCancellationMessage(
            schedule.MatchId,
            schedule.TransitionId,
            schedule.CaptureStateVersion,
            "clock-fairness-closed");
        True(staleClockClient.TryCancel(
            cancellation,
            state.MatchId,
            out var staleCancellationError), staleCancellationError);
        False(staleClockClient.CanAwaitCancellationFor(schedule, state.MatchId));

        var lateClient = new ClientRoleTransitionSynchronizer();
        False(lateClient.TryAcceptSchedule(
            schedule,
            state.MatchId,
            estimatedHostNowMicroseconds: schedule.RevealHostMicroseconds + 100_001,
            clockFresh: true,
            out _,
            out _));
        True(lateClient.CanAwaitCancellationFor(schedule, state.MatchId));
        True(lateClient.TryCancel(
            cancellation,
            state.MatchId,
            out var lateCancellationError), lateCancellationError);

        var recoveredClient = new ClientRoleTransitionSynchronizer();
        False(recoveredClient.TryAcceptSchedule(
            schedule,
            state.MatchId,
            estimatedHostNowMicroseconds: 1_120_000,
            clockFresh: false,
            out _,
            out _));
        True(recoveredClient.TryAcceptSchedule(
            schedule,
            state.MatchId,
            estimatedHostNowMicroseconds: 1_120_000,
            clockFresh: true,
            out _,
            out var recoveredError), recoveredError);
        Equal(schedule, recoveredClient.ActiveSchedule);

        var excessiveFutureClient = new ClientRoleTransitionSynchronizer();
        var excessiveFuture = schedule with
        {
            RevealHostMicroseconds = 1_120_000 +
                HostRoleTransitionSynchronizer.MaximumRevealLeadMicroseconds + 1,
            ResumeHostMicroseconds = 1_120_000 +
                HostRoleTransitionSynchronizer.MaximumRevealLeadMicroseconds + 1 +
                HostRoleTransitionSynchronizer.RevealToResumeMicroseconds,
        };
        False(excessiveFutureClient.TryAcceptSchedule(
            excessiveFuture,
            state.MatchId,
            estimatedHostNowMicroseconds: 1_120_000,
            clockFresh: true,
            out _,
            out _));
        False(excessiveFutureClient.CanAwaitCancellationFor(excessiveFuture, state.MatchId));
    }

    static void ClientWaitsForCancellationAfterUnsafeCommit()
    {
        var state = CapturedTransitionState();
        var host = new HostRoleTransitionSynchronizer();
        var client = new ClientRoleTransitionSynchronizer();
        True(host.TrySchedule(state, 1_100_000, 20, 2_000, out var schedule));
        True(client.TryAcceptSchedule(
            schedule,
            state.MatchId,
            estimatedHostNowMicroseconds: 1_120_000,
            clockFresh: true,
            out _,
            out var scheduleError), scheduleError);

        var commit = CreateRoleTransitionCommit(schedule);
        var cutoff = schedule.RevealHostMicroseconds -
            HostRoleTransitionSynchronizer.MinimumAcknowledgementLeadMicroseconds;
        False(client.TryCommit(
            commit,
            state.MatchId,
            cutoff,
            clockFresh: true,
            out _,
            out _));
        True(client.CanAwaitCancellationFor(commit, state.MatchId));
        False(client.IsCommitted);
        False(client.TryReveal(schedule.RevealHostMicroseconds, out _));

        var alteredCommit = commit with { TransitionId = commit.TransitionId + 1 };
        False(client.TryCommit(
            alteredCommit,
            state.MatchId,
            estimatedHostNowMicroseconds: 1_130_000,
            clockFresh: true,
            out _,
            out _));
        False(client.CanAwaitCancellationFor(alteredCommit, state.MatchId));

        var cancellation = new RoleTransitionCancellationMessage(
            schedule.MatchId,
            schedule.TransitionId,
            schedule.CaptureStateVersion,
            "commit-arrived-too-late");
        True(client.TryCancel(cancellation, state.MatchId, out var cancellationError), cancellationError);
        True(client.ActiveSchedule is null);

        var staleClockClient = new ClientRoleTransitionSynchronizer();
        True(staleClockClient.TryAcceptSchedule(
            schedule,
            state.MatchId,
            estimatedHostNowMicroseconds: 1_120_000,
            clockFresh: true,
            out _,
            out var staleScheduleError), staleScheduleError);
        False(staleClockClient.TryCommit(
            commit,
            state.MatchId,
            estimatedHostNowMicroseconds: 1_130_000,
            clockFresh: false,
            out _,
            out _));
        True(staleClockClient.CanAwaitCancellationFor(commit, state.MatchId));
        False(staleClockClient.IsCommitted);

        var committedClient = new ClientRoleTransitionSynchronizer();
        True(committedClient.TryAcceptSchedule(
            schedule,
            state.MatchId,
            estimatedHostNowMicroseconds: 1_120_000,
            clockFresh: true,
            out _,
            out var committedScheduleError), committedScheduleError);
        True(committedClient.TryCommit(
            commit,
            state.MatchId,
            estimatedHostNowMicroseconds: 1_130_000,
            clockFresh: true,
            out var firstAcknowledgement,
            out var firstCommitError), firstCommitError);
        True(committedClient.TryCommit(
            commit,
            state.MatchId,
            estimatedHostNowMicroseconds: schedule.ResumeHostMicroseconds + 1,
            clockFresh: false,
            out var repeatedAcknowledgement,
            out var repeatedCommitError), repeatedCommitError);
        Equal(firstAcknowledgement, repeatedAcknowledgement);
        True(committedClient.IsCommitted);
    }

    static void RoleTransitionRescheduleRefreshesTimelineAnchor()
    {
        var state = CapturedTransitionState();
        var host = new HostRoleTransitionSynchronizer();
        True(host.TrySchedule(state, 1_100_000, 20, 2_000, out var first));
        True(host.TryCreateCancellation(
            state.MatchId,
            "fairness-gate-closed",
            out _));

        const long delayedNow = 70_000_000;
        True(host.TrySchedule(state, delayedNow, 20, 2_000, out var replacement));
        True(replacement.TransitionId > first.TransitionId);
        Equal(state.StateVersion, replacement.PostCaptureState.StateVersion);
        Equal(state.LastEvent, replacement.PostCaptureState.LastEvent);
        Equal(first.CaptureStateVersion, replacement.CaptureStateVersion);
        Equal(first.CaptureEventId, replacement.CaptureEventId);
        Equal(delayedNow, replacement.PostCaptureState.HostTimelineTimestampMicroseconds);
        True(replacement.RevealHostMicroseconds - delayedNow >=
            HostRoleTransitionSynchronizer.MinimumRevealLeadMicroseconds);
        True(replacement.RevealHostMicroseconds - delayedNow <=
            HostRoleTransitionSynchronizer.MaximumRevealLeadMicroseconds);

        var encoded = ProtocolCodec.Encode(
            replacement,
            sequence: 1,
            ProtocolChannel.ReliableControl);
        True(ProtocolCodec.TryDecode(encoded, out var envelope, out var decodeError), decodeError);
        True(envelope.Message is RoleTransitionScheduleMessage);
        var decoded = (RoleTransitionScheduleMessage)envelope.Message;
        Equal(replacement.MatchId, decoded.MatchId);
        Equal(replacement.TransitionId, decoded.TransitionId);
        Equal(replacement.CaptureStateVersion, decoded.CaptureStateVersion);
        Equal(replacement.CaptureEventId, decoded.CaptureEventId);
        Equal(replacement.RevealHostMicroseconds, decoded.RevealHostMicroseconds);
        Equal(replacement.ResumeHostMicroseconds, decoded.ResumeHostMicroseconds);
        Equal(replacement.PostCaptureState.StateVersion, decoded.PostCaptureState.StateVersion);
        Equal(replacement.PostCaptureState.LastEvent, decoded.PostCaptureState.LastEvent);
        Equal(
            replacement.PostCaptureState.HostTimelineTimestampMicroseconds,
            decoded.PostCaptureState.HostTimelineTimestampMicroseconds);
        True(replacement.PostCaptureState.Players.SequenceEqual(decoded.PostCaptureState.Players));

        var futureStateHost = new HostRoleTransitionSynchronizer();
        False(futureStateHost.TrySchedule(
            state with { HostTimelineTimestampMicroseconds = delayedNow + 1 },
            delayedNow,
            20,
            2_000,
            out _));
    }

    static void ClientAcceptsMapChangeAfterRoleTransitionBaseline()
    {
        var (client, schedule, captureState) = RevealedClientRoleTransition();
        var runtime = new PrivateMatchClientRuntime(Options());
        True(runtime.TryApply(
            new StateUpdateMessage(schedule.PostCaptureState, RequiresAcknowledgement: false),
            out var captureError), captureError);
        var buffer = new ClientRoleTransitionStateBuffer();
        buffer.BeginTransition(schedule);
        const string nextMap = "/Game/LEVELS/TransitionRecovery";
        var changedMap = ResumeStateUpdate(
            schedule,
            captureState.StateVersion + 1,
            MatchPhase.Running) with
        {
            State = ResumeStateUpdate(
                schedule,
                captureState.StateVersion + 1,
                MatchPhase.Running).State with
            {
                MapId = nextMap,
            },
        };

        var missingMap = changedMap with
        {
            State = changedMap.State with { MapId = string.Empty },
        };
        Equal(
            ClientRoleTransitionStateDisposition.Rejected,
            buffer.Offer(
                missingMap,
                client,
                schedule.ResumeHostMicroseconds - 100_000).Disposition);
        False(buffer.HasPending);

        var alteredHunter = changedMap with
        {
            State = changedMap.State with
            {
                Hunter = string.Equals(
                    changedMap.State.Hunter,
                    PrivateMatchOptions.HostParticipantId,
                    StringComparison.Ordinal)
                    ? PrivateMatchOptions.ClientParticipantId
                    : PrivateMatchOptions.HostParticipantId,
            },
        };
        Equal(
            ClientRoleTransitionStateDisposition.Rejected,
            buffer.Offer(
                alteredHunter,
                client,
                schedule.ResumeHostMicroseconds - 100_000).Disposition);
        False(buffer.HasPending);

        Equal(
            ClientRoleTransitionStateDisposition.Buffered,
            buffer.Offer(
                changedMap,
                client,
                schedule.ResumeHostMicroseconds - 100_000).Disposition);
        True(buffer.TryTakeDue(client, schedule.ResumeHostMicroseconds, out var due));
        var application = buffer.Apply(runtime, client, due);
        True(application.Accepted, application.Error);
        True(application.Applied);
        True(application.CompletedRoleTransition);
        Equal(nextMap, runtime.CurrentState!.MapId);
        Equal(schedule.PostCaptureState.Hunter, runtime.CurrentState.Hunter);
        True(schedule.PostCaptureState.Players
            .Select(player => (player.PlayerId, player.Role))
            .SequenceEqual(runtime.CurrentState.Players.Select(player => (player.PlayerId, player.Role))));
    }
}
