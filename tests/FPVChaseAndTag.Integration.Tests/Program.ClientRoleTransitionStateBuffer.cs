using FPVChaseAndTag.Core.Gameplay;
using FPVChaseAndTag.Integration;
using FPVChaseAndTag.Networking.Protocol;

partial class Program
{
    static void ClientBuffersEarlyResumeStateUntilLocalDeadline()
    {
        var (client, schedule, captureState) = RevealedClientRoleTransition();
        var runtime = new PrivateMatchClientRuntime(Options());
        True(runtime.TryApply(
            new StateUpdateMessage(captureState, RequiresAcknowledgement: false),
            out var captureError), captureError);
        var buffer = new ClientRoleTransitionStateBuffer();
        buffer.BeginTransition(schedule);
        var resume = ResumeStateUpdate(schedule, captureState.StateVersion + 1, MatchPhase.Running);

        var biasedHostNow = schedule.ResumeHostMicroseconds - 100_000;
        var early = buffer.Offer(resume, client, biasedHostNow);
        Equal(ClientRoleTransitionStateDisposition.Buffered, early.Disposition);
        Equal(null, early.Message);
        True(buffer.HasPending);
        Equal(captureState.StateVersion, runtime.CurrentState!.StateVersion);

        var retransmittedSchedule = schedule with
        {
            PostCaptureState = schedule.PostCaptureState with
            {
                Players = schedule.PostCaptureState.Players.ToArray(),
            },
        };
        True(client.TryAcceptSchedule(
            retransmittedSchedule,
            captureState.MatchId,
            estimatedHostNowMicroseconds: 1_121_000,
            clockFresh: true,
            out _,
            out var retransmitError), retransmitError);
        buffer.BeginTransition(retransmittedSchedule);
        True(buffer.HasPending);

        var strictDuplicate = resume with
        {
            State = resume.State with { Players = resume.State.Players.ToArray() },
        };
        var duplicate = buffer.Offer(strictDuplicate, client, biasedHostNow + 50_000);
        Equal(ClientRoleTransitionStateDisposition.Coalesced, duplicate.Disposition);
        Equal(null, duplicate.Message);
        True(buffer.HasPending);

        var conflictingSecondState = resume with
        {
            State = resume.State with
            {
                HostTimelineTimestampMicroseconds = resume.State.HostTimelineTimestampMicroseconds + 1,
            },
        };
        var conflict = buffer.Offer(conflictingSecondState, client, biasedHostNow + 75_000);
        Equal(ClientRoleTransitionStateDisposition.Rejected, conflict.Disposition);
        True(buffer.HasPending);

        False(buffer.TryTakeDue(client, schedule.ResumeHostMicroseconds - 1, out _));
        Equal(captureState.StateVersion, runtime.CurrentState!.StateVersion);

        True(buffer.TryTakeDue(client, schedule.ResumeHostMicroseconds, out var due));
        var application = buffer.Apply(runtime, client, due);
        True(application.Accepted, application.Error);
        True(application.Applied);
        True(application.CompletedRoleTransition);
        Equal(resume.State.StateVersion, runtime.CurrentState!.StateVersion);
        Equal(resume.State.StateVersion, application.Acknowledgement!.StateVersion);
        Equal(null, client.ActiveSchedule);
        False(buffer.HasPending);
        False(buffer.TryTakeDue(client, schedule.ResumeHostMicroseconds, out _));
    }

    static void ClientAppliesDueReliableResumeBeforeNewerState()
    {
        var (client, schedule, captureState) = RevealedClientRoleTransition();
        var runtime = new PrivateMatchClientRuntime(Options());
        True(runtime.TryApply(
            new StateUpdateMessage(captureState, RequiresAcknowledgement: false),
            out var captureError), captureError);
        var buffer = new ClientRoleTransitionStateBuffer();
        buffer.BeginTransition(schedule);
        var reliableResume = ResumeStateUpdate(
            schedule,
            captureState.StateVersion + 1,
            MatchPhase.Running);
        Equal(
            ClientRoleTransitionStateDisposition.Buffered,
            buffer.Offer(
                reliableResume,
                client,
                schedule.ResumeHostMicroseconds - 100_000).Disposition);

        var newerRoutine = ResumeStateUpdate(
            schedule,
            captureState.StateVersion + 2,
            MatchPhase.Running) with
        {
            RequiresAcknowledgement = false,
        };
        False(buffer.TryTakeDueBeforeNewer(
            newerRoutine,
            client,
            schedule.ResumeHostMicroseconds - 1,
            out _));
        Equal(
            ClientRoleTransitionStateDisposition.Coalesced,
            buffer.Offer(
                newerRoutine,
                client,
                schedule.ResumeHostMicroseconds - 1).Disposition);

        True(buffer.TryTakeDueBeforeNewer(
            newerRoutine,
            client,
            schedule.ResumeHostMicroseconds,
            out var dueReliable));
        Equal(reliableResume.State.StateVersion, dueReliable.State.StateVersion);
        var reliableApplication = buffer.Apply(runtime, client, dueReliable);
        True(reliableApplication.Accepted, reliableApplication.Error);
        True(reliableApplication.Applied);
        True(reliableApplication.CompletedRoleTransition);
        Equal(
            reliableResume.State.StateVersion,
            reliableApplication.Acknowledgement!.StateVersion);
        Equal(null, client.ActiveSchedule);
        False(buffer.HasPending);

        var newerOffer = buffer.Offer(
            newerRoutine,
            client,
            schedule.ResumeHostMicroseconds);
        Equal(ClientRoleTransitionStateDisposition.ApplyNow, newerOffer.Disposition);
        var newerApplication = buffer.Apply(runtime, client, newerOffer.Message!);
        True(newerApplication.Accepted, newerApplication.Error);
        True(newerApplication.Applied);
        False(newerApplication.CompletedRoleTransition);
        Equal(null, newerApplication.Acknowledgement);
        Equal(newerRoutine.State.StateVersion, runtime.CurrentState!.StateVersion);

        var (routineClient, routineSchedule, routineCapture) = RevealedClientRoleTransition();
        var routineBuffer = new ClientRoleTransitionStateBuffer();
        routineBuffer.BeginTransition(routineSchedule);
        var olderRoutine = ResumeStateUpdate(
            routineSchedule,
            routineCapture.StateVersion + 1,
            MatchPhase.Running) with
        {
            RequiresAcknowledgement = false,
        };
        var latestRoutine = ResumeStateUpdate(
            routineSchedule,
            routineCapture.StateVersion + 2,
            MatchPhase.Running) with
        {
            RequiresAcknowledgement = false,
        };
        Equal(
            ClientRoleTransitionStateDisposition.Buffered,
            routineBuffer.Offer(
                olderRoutine,
                routineClient,
                routineSchedule.ResumeHostMicroseconds - 2).Disposition);
        Equal(
            ClientRoleTransitionStateDisposition.Buffered,
            routineBuffer.Offer(
                latestRoutine,
                routineClient,
                routineSchedule.ResumeHostMicroseconds - 1).Disposition);
        var requiredOlder = ResumeStateUpdate(
            routineSchedule,
            routineCapture.StateVersion + 1,
            MatchPhase.Running);
        Equal(
            ClientRoleTransitionStateDisposition.Buffered,
            routineBuffer.Offer(
                requiredOlder,
                routineClient,
                routineSchedule.ResumeHostMicroseconds - 1).Disposition);
        True(routineBuffer.TryTakeDue(
            routineClient,
            routineSchedule.ResumeHostMicroseconds,
            out var latestDue));
        Equal(requiredOlder.State.StateVersion, latestDue.State.StateVersion);
        True(latestDue.RequiresAcknowledgement);
    }

    static void ClientFinishedStateInterruptsBufferedRoleTransition()
    {
        var (client, schedule, captureState) = RevealedClientRoleTransition();
        var runtime = new PrivateMatchClientRuntime(Options());
        True(runtime.TryApply(
            new StateUpdateMessage(captureState, RequiresAcknowledgement: false),
            out var captureError), captureError);
        var buffer = new ClientRoleTransitionStateBuffer();
        buffer.BeginTransition(schedule);
        var resume = ResumeStateUpdate(schedule, captureState.StateVersion + 1, MatchPhase.Running);
        Equal(
            ClientRoleTransitionStateDisposition.Buffered,
            buffer.Offer(
                resume,
                client,
                schedule.ResumeHostMicroseconds - 100_000).Disposition);

        var finished = ResumeStateUpdate(
            schedule,
            captureState.StateVersion + 2,
            MatchPhase.Finished) with
        {
            State = resume.State with
            {
                StateVersion = captureState.StateVersion + 2,
                Phase = MatchPhase.Finished,
                MapId = "/Game/LEVELS/FinishedAfterMapChange",
                LastEvent = new AuthoritativeEvent(
                    "finished-buffered-transition",
                    captureState.StateVersion + 2,
                    GameEventKind.Finished,
                    null,
                    null),
                HostTimelineTimestampMicroseconds = schedule.ResumeHostMicroseconds - 50_000,
            },
        };
        var terminal = buffer.Offer(
            finished,
            client,
            schedule.ResumeHostMicroseconds - 50_000);
        Equal(ClientRoleTransitionStateDisposition.ApplyNow, terminal.Disposition);
        False(buffer.HasPending);

        var application = buffer.Apply(runtime, client, terminal.Message!);
        True(application.Accepted, application.Error);
        True(application.Applied);
        True(application.CompletedRoleTransition);
        Equal(MatchPhase.Finished, runtime.CurrentState!.Phase);
        Equal("/Game/LEVELS/FinishedAfterMapChange", runtime.CurrentState.MapId);
        Equal(finished.State.StateVersion, application.Acknowledgement!.StateVersion);
        Equal(null, client.ActiveSchedule);
        False(buffer.TryTakeDue(client, schedule.ResumeHostMicroseconds, out _));
    }

    private static (
        ClientRoleTransitionSynchronizer Client,
        RoleTransitionScheduleMessage Schedule,
        AuthoritativeState CaptureState) RevealedClientRoleTransition()
    {
        var captureState = CapturedTransitionState();
        var host = new HostRoleTransitionSynchronizer();
        var client = new ClientRoleTransitionSynchronizer();
        True(host.TrySchedule(captureState, 1_100_000, 20, 2_000, out var schedule));
        True(client.TryAcceptSchedule(
            schedule,
            captureState.MatchId,
            estimatedHostNowMicroseconds: 1_120_000,
            clockFresh: true,
            out _,
            out var scheduleError), scheduleError);
        True(client.TryCommit(
            CreateRoleTransitionCommit(schedule),
            captureState.MatchId,
            estimatedHostNowMicroseconds: 1_140_000,
            clockFresh: true,
            out _,
            out var commitError), commitError);
        True(client.TryReveal(schedule.RevealHostMicroseconds, out var revealed));
        Equal(schedule.PostCaptureState, revealed);
        return (client, schedule, captureState);
    }

    private static StateUpdateMessage ResumeStateUpdate(
        RoleTransitionScheduleMessage schedule,
        ulong stateVersion,
        MatchPhase phase) => new(
        schedule.PostCaptureState with
        {
            StateVersion = stateVersion,
            Phase = phase,
            Players = schedule.PostCaptureState.Players.ToArray(),
            HostTimelineTimestampMicroseconds = schedule.ResumeHostMicroseconds,
        },
        RequiresAcknowledgement: true);
}
