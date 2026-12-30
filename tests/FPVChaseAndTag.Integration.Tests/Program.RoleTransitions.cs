using FPVChaseAndTag.Core.Gameplay;
using FPVChaseAndTag.Integration;
using FPVChaseAndTag.Networking.Protocol;

partial class Program
{
    static void RoleTransitionRequiresExactTimelyAcknowledgement()
    {
        Equal(
            HostRoleTransitionSynchronizer.MinimumAcknowledgementLeadMicroseconds +
                HostRoleTransitionSynchronizer.MinimumHandshakeProcessingReserveMicroseconds,
            HostRoleTransitionSynchronizer.MinimumRevealLeadMicroseconds);
        Equal(
            HostRoleTransitionSynchronizer.MinimumRevealLeadMicroseconds,
            HostRoleTransitionSynchronizer.CalculateRevealLeadMicroseconds(0, 0));
        Equal(
            544_000L,
            HostRoleTransitionSynchronizer.CalculateRevealLeadMicroseconds(20, 2_000));
        Equal(
            1_018_000L,
            HostRoleTransitionSynchronizer.CalculateRevealLeadMicroseconds(249, 10_000));
        Equal(
            HostRoleTransitionSynchronizer.MaximumRevealLeadMicroseconds,
            HostRoleTransitionSynchronizer.CalculateRevealLeadMicroseconds(int.MaxValue, int.MaxValue));

        var state = CapturedTransitionState();
        var synchronizer = new HostRoleTransitionSynchronizer();
        True(synchronizer.TrySchedule(
            state,
            hostNowMicroseconds: 1_100_000,
            roundTripMilliseconds: 20,
            maximumJitterMicroseconds: 2_000,
            out var schedule));
        True(schedule.RevealHostMicroseconds > 1_100_000);
        True(schedule.ResumeHostMicroseconds > schedule.RevealHostMicroseconds);
        Equal(544_000L, schedule.RevealHostMicroseconds - 1_100_000);
        Equal(
            HostRoleTransitionSynchronizer.MinimumHandshakeProcessingReserveMicroseconds +
                (2 * 20_000L) + (2 * 2_000L),
            schedule.RevealHostMicroseconds - 1_100_000 -
                HostRoleTransitionSynchronizer.MinimumAcknowledgementLeadMicroseconds);

        var wrong = new RoleTransitionScheduleAcknowledgementMessage(
            schedule.MatchId,
            schedule.TransitionId + 1,
            schedule.CaptureStateVersion,
            schedule.CaptureEventId,
            schedule.RevealHostMicroseconds,
            schedule.ResumeHostMicroseconds);
        False(synchronizer.TryConfirmSchedule(
            wrong,
            state.MatchId,
            receivedAtMicroseconds: 1_120_000,
            processedAtMicroseconds: 1_120_000,
            fairnessReady: true,
            out _));

        var exact = new RoleTransitionScheduleAcknowledgementMessage(
            schedule.MatchId,
            schedule.TransitionId,
            schedule.CaptureStateVersion,
            schedule.CaptureEventId,
            schedule.RevealHostMicroseconds,
            schedule.ResumeHostMicroseconds);
        False(synchronizer.TryConfirmSchedule(
            exact,
            state.MatchId,
            receivedAtMicroseconds: 1_125_000,
            processedAtMicroseconds: 1_125_000,
            fairnessReady: false,
            out _));
        True(synchronizer.TryConfirmSchedule(
            exact,
            state.MatchId,
            receivedAtMicroseconds: 1_130_000,
            processedAtMicroseconds: 1_130_000,
            fairnessReady: true,
            out var commitPending));
        Equal(schedule, commitPending);
        False(synchronizer.TryConfirmSchedule(
            exact,
            state.MatchId,
            receivedAtMicroseconds: 1_131_000,
            processedAtMicroseconds: 1_131_000,
            fairnessReady: true,
            out _));
        False(synchronizer.ShouldReveal(schedule.RevealHostMicroseconds));
        var commitAcknowledgement = new RoleTransitionCommitAcknowledgementMessage(
            schedule.MatchId,
            schedule.TransitionId,
            schedule.CaptureStateVersion,
            schedule.CaptureEventId,
            schedule.RevealHostMicroseconds,
            schedule.ResumeHostMicroseconds);
        True(synchronizer.TryConfirmCommit(
            commitAcknowledgement,
            state.MatchId,
            receivedAtMicroseconds: 1_140_000,
            processedAtMicroseconds: 1_140_000,
            fairnessReady: true,
            out var committed));
        Equal(schedule, committed);
        False(synchronizer.TryConfirmCommit(
            commitAcknowledgement,
            state.MatchId,
            receivedAtMicroseconds: 1_141_000,
            processedAtMicroseconds: 1_141_000,
            fairnessReady: true,
            out _));
        False(synchronizer.TryConfirmSchedule(
            exact,
            state.MatchId,
            receivedAtMicroseconds: 1_141_000,
            processedAtMicroseconds: 1_141_000,
            fairnessReady: true,
            out _));
        False(synchronizer.TryConfirmReveal(
            new StateAcknowledgementMessage(state.MatchId, state.StateVersion + 1),
            state.MatchId,
            schedule.RevealHostMicroseconds,
            schedule.RevealHostMicroseconds));
        False(synchronizer.ClientRevealConfirmed);
        False(synchronizer.TryConfirmReveal(
            new StateAcknowledgementMessage(state.MatchId, state.StateVersion),
            state.MatchId,
            schedule.RevealHostMicroseconds - 1,
            schedule.RevealHostMicroseconds - 1));
        False(synchronizer.ClientRevealConfirmed);
        True(synchronizer.TryConfirmReveal(
            new StateAcknowledgementMessage(state.MatchId, state.StateVersion),
            state.MatchId,
            schedule.RevealHostMicroseconds,
            schedule.RevealHostMicroseconds));
        True(synchronizer.ClientRevealConfirmed);
        False(synchronizer.ShouldReveal(schedule.RevealHostMicroseconds - 1));
        True(synchronizer.ShouldReveal(schedule.RevealHostMicroseconds));
        False(synchronizer.ShouldResume(schedule.ResumeHostMicroseconds - 1));
        True(synchronizer.ShouldResume(schedule.ResumeHostMicroseconds));

        synchronizer.Complete();
        True(synchronizer.TrySchedule(
            state,
            schedule.ResumeHostMicroseconds + 1,
            roundTripMilliseconds: 20,
            maximumJitterMicroseconds: 2_000,
            out var replacement));
        False(synchronizer.TryConfirmSchedule(
            exact,
            state.MatchId,
            schedule.ResumeHostMicroseconds + 2,
            schedule.ResumeHostMicroseconds + 2,
            fairnessReady: true,
            out _));
        False(synchronizer.TryConfirmCommit(
            commitAcknowledgement,
            state.MatchId,
            schedule.ResumeHostMicroseconds + 2,
            schedule.ResumeHostMicroseconds + 2,
            fairnessReady: true,
            out _));
        Equal(replacement, synchronizer.ActiveSchedule);
    }

    static void RoleTransitionRejectsAcknowledgementsProcessedAfterDeadline()
    {
        var state = CapturedTransitionState();
        var delayedCommitHost = new HostRoleTransitionSynchronizer();
        var delayedCommitClient = new ClientRoleTransitionSynchronizer();
        True(delayedCommitHost.TrySchedule(state, 1_100_000, 20, 2_000, out var delayedCommitSchedule));
        True(delayedCommitClient.TryAcceptSchedule(
            delayedCommitSchedule,
            state.MatchId,
            1_120_000,
            clockFresh: true,
            out var delayedScheduleAcknowledgement,
            out var delayedScheduleError), delayedScheduleError);
        True(delayedCommitHost.TryConfirmSchedule(
            delayedScheduleAcknowledgement,
            state.MatchId,
            receivedAtMicroseconds: 1_130_000,
            processedAtMicroseconds: 1_130_000,
            fairnessReady: true,
            out _));
        True(delayedCommitClient.TryCommit(
            CreateRoleTransitionCommit(delayedCommitSchedule),
            state.MatchId,
            1_140_000,
            clockFresh: true,
            out var delayedCommitAcknowledgement,
            out var delayedCommitError), delayedCommitError);
        var timelyCommitArrival = delayedCommitSchedule.RevealHostMicroseconds -
            HostRoleTransitionSynchronizer.MinimumAcknowledgementLeadMicroseconds - 1;
        False(delayedCommitHost.TryConfirmCommit(
            delayedCommitAcknowledgement,
            state.MatchId,
            receivedAtMicroseconds: timelyCommitArrival,
            processedAtMicroseconds: delayedCommitSchedule.RevealHostMicroseconds + 1,
            fairnessReady: true,
            out _));
        True(delayedCommitHost.CommittedSchedule is null);
        False(delayedCommitHost.ShouldReveal(delayedCommitSchedule.RevealHostMicroseconds + 1));

        var delayedRevealHost = new HostRoleTransitionSynchronizer();
        var delayedRevealClient = new ClientRoleTransitionSynchronizer();
        True(delayedRevealHost.TrySchedule(state, 2_100_000, 20, 2_000, out var delayedRevealSchedule));
        True(delayedRevealClient.TryAcceptSchedule(
            delayedRevealSchedule,
            state.MatchId,
            2_120_000,
            clockFresh: true,
            out var revealScheduleAcknowledgement,
            out var revealScheduleError), revealScheduleError);
        True(delayedRevealHost.TryConfirmSchedule(
            revealScheduleAcknowledgement,
            state.MatchId,
            receivedAtMicroseconds: 2_130_000,
            processedAtMicroseconds: 2_130_000,
            fairnessReady: true,
            out _));
        True(delayedRevealClient.TryCommit(
            CreateRoleTransitionCommit(delayedRevealSchedule),
            state.MatchId,
            2_140_000,
            clockFresh: true,
            out var revealCommitAcknowledgement,
            out var revealCommitError), revealCommitError);
        True(delayedRevealHost.TryConfirmCommit(
            revealCommitAcknowledgement,
            state.MatchId,
            receivedAtMicroseconds: 2_150_000,
            processedAtMicroseconds: 2_150_000,
            fairnessReady: true,
            out _));
        True(delayedRevealClient.TryReveal(delayedRevealSchedule.RevealHostMicroseconds, out _));
        False(delayedRevealHost.TryConfirmReveal(
            new StateAcknowledgementMessage(state.MatchId, state.StateVersion),
            state.MatchId,
            receivedAtMicroseconds: delayedRevealSchedule.RevealHostMicroseconds,
            processedAtMicroseconds: delayedRevealSchedule.ResumeHostMicroseconds + 1));
        False(delayedRevealHost.ClientRevealConfirmed);
        False(delayedRevealHost.ShouldResume(delayedRevealSchedule.ResumeHostMicroseconds + 1));
        Equal(delayedRevealSchedule, delayedRevealHost.CommittedSchedule);
    }

    static void RoleTransitionCancellationForcesNewIdentity()
    {
        var state = CapturedTransitionState();
        var host = new HostRoleTransitionSynchronizer();
        var client = new ClientRoleTransitionSynchronizer();
        True(host.TrySchedule(state, 1_100_000, 20, 2_000, out var first));
        True(client.TryAcceptSchedule(
            first,
            state.MatchId,
            estimatedHostNowMicroseconds: 1_120_000,
            clockFresh: true,
            out _,
            out var acceptError), acceptError);

        True(host.NeedsReschedule(
            first.RevealHostMicroseconds -
            HostRoleTransitionSynchronizer.MinimumAcknowledgementLeadMicroseconds));
        var lateAcknowledgement = new RoleTransitionScheduleAcknowledgementMessage(
            first.MatchId,
            first.TransitionId,
            first.CaptureStateVersion,
            first.CaptureEventId,
            first.RevealHostMicroseconds,
            first.ResumeHostMicroseconds);
        False(host.TryConfirmSchedule(
            lateAcknowledgement,
            state.MatchId,
            first.RevealHostMicroseconds -
                HostRoleTransitionSynchronizer.MinimumAcknowledgementLeadMicroseconds,
            first.RevealHostMicroseconds -
                HostRoleTransitionSynchronizer.MinimumAcknowledgementLeadMicroseconds,
            fairnessReady: true,
            out _));
        True(host.TryCreateCancellation(
            state.MatchId,
            "acknowledgement-late",
            out var cancellation));
        True(client.TryCancel(cancellation, state.MatchId, out var cancelError), cancelError);
        False(client.TryReveal(first.RevealHostMicroseconds, out _));
        False(client.IsResumeDue(first.ResumeHostMicroseconds));

        True(host.TrySchedule(state, first.RevealHostMicroseconds, 20, 2_000, out var replacement));
        True(replacement.TransitionId > first.TransitionId);
        False(client.TryCancel(cancellation, state.MatchId, out _));
    }

    static void RoleTransitionCommitIsIrrevocable()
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
            out var scheduleAcknowledgement,
            out var scheduleError), scheduleError);
        True(host.TryConfirmSchedule(
            scheduleAcknowledgement,
            state.MatchId,
            receivedAtMicroseconds: 1_130_000,
            processedAtMicroseconds: 1_130_000,
            fairnessReady: true,
            out _));

        var commit = CreateRoleTransitionCommit(schedule);
        True(client.TryCommit(
            commit,
            state.MatchId,
            estimatedHostNowMicroseconds: 1_140_000,
            clockFresh: true,
            out var commitAcknowledgement,
            out var commitError), commitError);
        True(host.TryConfirmCommit(
            commitAcknowledgement,
            state.MatchId,
            receivedAtMicroseconds: 1_150_000,
            processedAtMicroseconds: 1_150_000,
            fairnessReady: true,
            out _));

        var delayedCancellation = new RoleTransitionCancellationMessage(
            schedule.MatchId,
            schedule.TransitionId,
            schedule.CaptureStateVersion,
            "delayed-before-reveal");
        False(host.TryCreateCancellation(
            state.MatchId,
            "fairness-gate-closed",
            out _));
        False(host.TrySchedule(
            state,
            hostNowMicroseconds: 1_160_000,
            roundTripMilliseconds: 20,
            maximumJitterMicroseconds: 2_000,
            out _));
        True(client.IsCommitted);
        Equal(schedule, host.CommittedSchedule);

        True(client.TryReveal(schedule.RevealHostMicroseconds, out var revealed));
        Equal(schedule.PostCaptureState, revealed);
        False(client.TryCancel(delayedCancellation, state.MatchId, out _));
        True(client.IsRevealed);
        True(client.IsResumeDue(schedule.ResumeHostMicroseconds));
        Equal(schedule, client.ActiveSchedule);

        False(host.ClientRevealConfirmed);
        False(host.ShouldResume(schedule.ResumeHostMicroseconds));
        Equal(schedule, host.CommittedSchedule);
        False(host.TryCreateCancellation(
            state.MatchId,
            "reveal-proof-missing",
            out _));
    }

    static void ClientHoldsRoleStateUntilSharedDeadlines()
    {
        var state = CapturedTransitionState();
        var host = new HostRoleTransitionSynchronizer();
        var client = new ClientRoleTransitionSynchronizer();
        True(host.TrySchedule(state, 1_100_000, 20, 2_000, out var schedule));

        False(client.TryAcceptSchedule(
            schedule,
            state.MatchId,
            estimatedHostNowMicroseconds: 1_120_000,
            clockFresh: false,
            out _,
            out _));
        True(client.TryAcceptSchedule(
            schedule,
            state.MatchId,
            estimatedHostNowMicroseconds: 1_120_000,
            clockFresh: true,
            out var acknowledgement,
            out var error), error);
        Equal(schedule.TransitionId, acknowledgement.TransitionId);
        var semanticDuplicate = schedule with
        {
            PostCaptureState = schedule.PostCaptureState with
            {
                Players = schedule.PostCaptureState.Players.ToArray(),
            },
        };
        True(client.TryAcceptSchedule(
            semanticDuplicate,
            state.MatchId,
            estimatedHostNowMicroseconds: 1_121_000,
            clockFresh: true,
            out var duplicateAcknowledgement,
            out var duplicateError), duplicateError);
        Equal(acknowledgement, duplicateAcknowledgement);

        False(client.TryReveal(schedule.RevealHostMicroseconds - 1, out _));
        False(client.TryReveal(schedule.RevealHostMicroseconds, out _));
        var commit = CreateRoleTransitionCommit(schedule);
        True(client.TryCommit(
            commit,
            state.MatchId,
            estimatedHostNowMicroseconds: 1_130_000,
            clockFresh: true,
            out var acceptedCommitAcknowledgement,
            out var commitError), commitError);
        Equal(acknowledgement.MatchId, acceptedCommitAcknowledgement.MatchId);
        Equal(acknowledgement.TransitionId, acceptedCommitAcknowledgement.TransitionId);
        Equal(acknowledgement.CaptureStateVersion, acceptedCommitAcknowledgement.CaptureStateVersion);
        Equal(acknowledgement.CaptureEventId, acceptedCommitAcknowledgement.CaptureEventId);
        Equal(acknowledgement.RevealHostMicroseconds, acceptedCommitAcknowledgement.RevealHostMicroseconds);
        Equal(acknowledgement.ResumeHostMicroseconds, acceptedCommitAcknowledgement.ResumeHostMicroseconds);
        True(client.TryReveal(schedule.RevealHostMicroseconds, out var revealed));
        Equal(state.MatchId, revealed.MatchId);
        Equal(state.StateVersion, revealed.StateVersion);
        Equal(state.Phase, revealed.Phase);
        Equal(state.Hunter, revealed.Hunter);
        Equal(state.LastEvent, revealed.LastEvent);
        True(state.Players.SequenceEqual(revealed.Players));
        False(client.TryReveal(schedule.RevealHostMicroseconds + 1, out _));
        False(client.IsResumeDue(schedule.ResumeHostMicroseconds - 1));
        True(client.IsResumeDue(schedule.ResumeHostMicroseconds));
    }

    static void LostRoleTransitionStagesNeverAuthorizeHostResume()
    {
        var state = CapturedTransitionState();

        // Lost ACK1: the client has only a proposal and neither side arms.
        var ackOneLostHost = new HostRoleTransitionSynchronizer();
        var ackOneLostClient = new ClientRoleTransitionSynchronizer();
        True(ackOneLostHost.TrySchedule(state, 1_100_000, 20, 2_000, out var first));
        True(ackOneLostClient.TryAcceptSchedule(
            first,
            state.MatchId,
            1_120_000,
            clockFresh: true,
            out _,
            out var firstError), firstError);
        False(ackOneLostHost.ShouldReveal(first.RevealHostMicroseconds));
        False(ackOneLostClient.TryReveal(first.RevealHostMicroseconds, out _));

        // Lost Commit: ACK1 moves only to commit-pending; host still cannot reveal.
        var commitLostHost = new HostRoleTransitionSynchronizer();
        var commitLostClient = new ClientRoleTransitionSynchronizer();
        True(commitLostHost.TrySchedule(state, 1_100_000, 20, 2_000, out var second));
        True(commitLostClient.TryAcceptSchedule(
            second,
            state.MatchId,
            1_120_000,
            clockFresh: true,
            out var ackOne,
            out var secondError), secondError);
        True(commitLostHost.TryConfirmSchedule(
            ackOne,
            state.MatchId,
            1_130_000,
            1_130_000,
            fairnessReady: true,
            out _));
        False(commitLostHost.ShouldReveal(second.RevealHostMicroseconds));
        False(commitLostClient.TryReveal(second.RevealHostMicroseconds, out _));

        // Lost ACK2 is the unavoidable two-generals boundary: the client has
        // armed and can reach its agreed reveal, while the host has no proof
        // and therefore cannot reveal or authorize authoritative score resume.
        var ackTwoLostHost = new HostRoleTransitionSynchronizer();
        var ackTwoLostClient = new ClientRoleTransitionSynchronizer();
        True(ackTwoLostHost.TrySchedule(state, 1_100_000, 20, 2_000, out var third));
        True(ackTwoLostClient.TryAcceptSchedule(
            third,
            state.MatchId,
            1_120_000,
            clockFresh: true,
            out var thirdAckOne,
            out var thirdError), thirdError);
        True(ackTwoLostHost.TryConfirmSchedule(
            thirdAckOne,
            state.MatchId,
            1_130_000,
            1_130_000,
            fairnessReady: true,
            out _));
        True(ackTwoLostClient.TryCommit(
            CreateRoleTransitionCommit(third),
            state.MatchId,
            1_140_000,
            clockFresh: true,
            out _,
            out var thirdCommitError), thirdCommitError);
        False(ackTwoLostHost.ShouldReveal(third.RevealHostMicroseconds));
        True(ackTwoLostHost.TryCreateCancellation(
            state.MatchId,
            "commit-acknowledgement-late",
            out var cancellation));
        False(ackTwoLostClient.TryCancel(cancellation, state.MatchId, out _));
        True(ackTwoLostClient.TryReveal(third.RevealHostMicroseconds, out _));
        True(ackTwoLostClient.IsResumeDue(third.ResumeHostMicroseconds));
        Equal(third, ackTwoLostClient.ActiveSchedule);
        False(ackTwoLostHost.ShouldReveal(third.RevealHostMicroseconds));
        False(ackTwoLostHost.ShouldResume(third.ResumeHostMicroseconds));

        // A Commit that arrives too close to reveal is rejected rather than
        // giving the client less preparation time than the host.
        var lateClient = new ClientRoleTransitionSynchronizer();
        True(lateClient.TryAcceptSchedule(
            third,
            state.MatchId,
            1_120_000,
            clockFresh: true,
            out _,
            out var lateError), lateError);
        False(lateClient.TryCommit(
            CreateRoleTransitionCommit(third),
            state.MatchId,
            third.RevealHostMicroseconds -
                HostRoleTransitionSynchronizer.MinimumAcknowledgementLeadMicroseconds,
            clockFresh: true,
            out _,
            out _));
        False(lateClient.TryReveal(third.RevealHostMicroseconds, out _));
    }

    static void RuntimeAppliesRoleTransitionWithoutArtificialDelay()
    {
        var runtime = Runtime(out _);
        runtime.ReportClientReady(new ReadyUpdateMessage(
            SessionId,
            "CLIENT",
            true,
            true,
            MapId,
            1));
        runtime.RequestStart();
        SubmitPair(runtime, 1, 1_000, -5, 5);
        Equal(MatchPhase.Running, runtime.Snapshot.Phase);
        var beforeCapture = runtime.Snapshot.RunningElapsed;

        SubmitPair(runtime, 2, 101_000, 5, -5);
        Equal(MatchPhase.Running, runtime.Snapshot.Phase);
        Equal(PauseReason.None, runtime.Snapshot.PauseReason);
        False(runtime.IsRoleTransitionPending);
        Equal(new PlayerId(PrivateMatchOptions.ClientParticipantId), runtime.Snapshot.Hunter);
        True(runtime.Snapshot.RunningElapsed > beforeCapture);
        Equal(1, runtime.CaptureCount);

        var immediatelyAfterCapture = runtime.Snapshot.RunningElapsed;
        SubmitPair(runtime, 3, 201_000, 10, -10);
        Equal(immediatelyAfterCapture + TimeSpan.FromMilliseconds(100), runtime.Snapshot.RunningElapsed);
        False(runtime.TryResumeRoleTransition(201_000));
    }

    static void ImmediateRoleTransitionStillFailsClosedOnBoundary()
    {
        var boundaryRuntime = Runtime(out _);
        boundaryRuntime.ReportClientReady(new ReadyUpdateMessage(
            SessionId,
            "CLIENT",
            true,
            true,
            MapId,
            1));
        boundaryRuntime.RequestStart();
        SubmitPair(boundaryRuntime, 1, 1_000, -5, 5);
        SubmitPair(boundaryRuntime, 2, 101_000, 5, -5);
        False(boundaryRuntime.IsRoleTransitionPending);
        Equal(MatchPhase.Running, boundaryRuntime.Snapshot.Phase);
        var elapsedBeforeBoundary = boundaryRuntime.Snapshot.RunningElapsed;

        True(boundaryRuntime.SubmitLocalTelemetry(
            Sample(3, 10, map: "/Game/LEVELS/Other"),
            201_000,
            out var localError), localError);
        True(boundaryRuntime.SubmitClientTelemetry(
            Remote(3, 201_000, -10, MapId),
            201_000,
            out var remoteError), remoteError);
        Equal(SynchronizedFrameStatus.Ready, boundaryRuntime.Advance(201_000));
        Equal(MatchPhase.Paused, boundaryRuntime.Snapshot.Phase);
        Equal(PauseReason.MapMismatch, boundaryRuntime.Snapshot.PauseReason);
        Equal(elapsedBeforeBoundary, boundaryRuntime.Snapshot.RunningElapsed);
        False(boundaryRuntime.TryResumeRoleTransition(201_000));
        False(boundaryRuntime.ResetForRematch());
    }

    private static AuthoritativeState CapturedTransitionState()
    {
        const ulong stateVersion = 9;
        return new AuthoritativeState(
            "MATCH",
            stateVersion,
            MatchPhase.Paused,
            "CLIENT",
            CountdownRemainingTicks: 0,
            RunningElapsedTicks: TimeSpan.FromSeconds(1).Ticks,
            MatchRemainingTicks: TimeSpan.FromSeconds(59).Ticks,
            MapId,
            [
                new AuthoritativePlayerState(
                    "HOST",
                    "Host",
                    PlayerRole.Evader,
                    CurrentEscapeTicks: 0,
                    BestValidEscapeTicks: 0,
                    HunterTimeTicks: TimeSpan.FromSeconds(1).Ticks,
                    CapturesMade: 1,
                    CapturesSuffered: 0),
                new AuthoritativePlayerState(
                    "CLIENT",
                    "Friend",
                    PlayerRole.Hunter,
                    CurrentEscapeTicks: 0,
                    BestValidEscapeTicks: TimeSpan.FromSeconds(1).Ticks,
                    HunterTimeTicks: 0,
                    CapturesMade: 0,
                    CapturesSuffered: 1),
            ],
            new AuthoritativeEvent(
                "capture-9",
                stateVersion,
                GameEventKind.Capture,
                "HOST",
                "CLIENT"),
            HostTimelineTimestampMicroseconds: 1_000_000);
    }

    private static RoleTransitionCommitMessage CreateRoleTransitionCommit(
        RoleTransitionScheduleMessage schedule) => new(
        schedule.MatchId,
        schedule.TransitionId,
        schedule.CaptureStateVersion,
        schedule.CaptureEventId,
        schedule.RevealHostMicroseconds,
        schedule.ResumeHostMicroseconds);
}
