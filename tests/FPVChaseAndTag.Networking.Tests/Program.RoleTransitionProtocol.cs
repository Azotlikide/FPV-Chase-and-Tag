using System.Text.Json;
using FPVChaseAndTag.Core.Gameplay;
using FPVChaseAndTag.Networking.Protocol;

partial class Program
{
    static void ProtocolRoundTripsSynchronizedRoleTransition()
    {
        var state = CapturedState();
        IProtocolMessage[] messages =
        [
            new RoleTransitionScheduleMessage(
                state.MatchId,
                TransitionId: 17,
                CaptureStateVersion: state.StateVersion,
                CaptureEventId: state.LastEvent!.EventId,
                PostCaptureState: state,
                RevealHostMicroseconds: 1_500_000,
                ResumeHostMicroseconds: 2_000_000),
            new RoleTransitionScheduleAcknowledgementMessage(
                state.MatchId,
                TransitionId: 17,
                CaptureStateVersion: state.StateVersion,
                CaptureEventId: state.LastEvent.EventId,
                RevealHostMicroseconds: 1_500_000,
                ResumeHostMicroseconds: 2_000_000),
            new RoleTransitionCommitMessage(
                state.MatchId,
                TransitionId: 17,
                CaptureStateVersion: state.StateVersion,
                CaptureEventId: state.LastEvent.EventId,
                RevealHostMicroseconds: 1_500_000,
                ResumeHostMicroseconds: 2_000_000),
            new RoleTransitionCommitAcknowledgementMessage(
                state.MatchId,
                TransitionId: 17,
                CaptureStateVersion: state.StateVersion,
                CaptureEventId: state.LastEvent.EventId,
                RevealHostMicroseconds: 1_500_000,
                ResumeHostMicroseconds: 2_000_000),
            new RoleTransitionCancellationMessage(
                state.MatchId,
                TransitionId: 17,
                CaptureStateVersion: state.StateVersion,
                Reason: "acknowledgement-late"),
        ];

        ulong sequence = 200;
        foreach (var message in messages)
        {
            var encoded = message switch
            {
                RoleTransitionScheduleMessage item => ProtocolCodec.Encode(
                    item,
                    ++sequence,
                    ProtocolChannel.ReliableControl),
                RoleTransitionScheduleAcknowledgementMessage item => ProtocolCodec.Encode(
                    item,
                    ++sequence,
                    ProtocolChannel.ReliableControl),
                RoleTransitionCommitMessage item => ProtocolCodec.Encode(
                    item,
                    ++sequence,
                    ProtocolChannel.ReliableControl),
                RoleTransitionCommitAcknowledgementMessage item => ProtocolCodec.Encode(
                    item,
                    ++sequence,
                    ProtocolChannel.ReliableControl),
                RoleTransitionCancellationMessage item => ProtocolCodec.Encode(
                    item,
                    ++sequence,
                    ProtocolChannel.ReliableControl),
                _ => throw new InvalidOperationException(),
            };
            Assert.True(ProtocolCodec.TryDecode(encoded, out var envelope, out var error), error);
            Assert.Equal(message.GetType(), envelope.Message.GetType());
            switch (message)
            {
                case RoleTransitionScheduleMessage expected:
                    Assert.Equal(
                        JsonSerializer.Serialize(expected),
                        JsonSerializer.Serialize((RoleTransitionScheduleMessage)envelope.Message));
                    break;
                case RoleTransitionScheduleAcknowledgementMessage expected:
                    Assert.Equal(expected, (RoleTransitionScheduleAcknowledgementMessage)envelope.Message);
                    break;
                case RoleTransitionCommitMessage expected:
                    Assert.Equal(expected, (RoleTransitionCommitMessage)envelope.Message);
                    break;
                case RoleTransitionCommitAcknowledgementMessage expected:
                    Assert.Equal(expected, (RoleTransitionCommitAcknowledgementMessage)envelope.Message);
                    break;
                case RoleTransitionCancellationMessage expected:
                    Assert.Equal(expected, (RoleTransitionCancellationMessage)envelope.Message);
                    break;
                default:
                    throw new InvalidOperationException("Unexpected role transition message type.");
            }
        }

        Assert.True(ProtocolCodec.IsAllowedFromHost(ProtocolMessageType.RoleTransitionSchedule));
        Assert.True(ProtocolCodec.IsAllowedFromHost(ProtocolMessageType.RoleTransitionCommit));
        Assert.True(ProtocolCodec.IsAllowedFromHost(ProtocolMessageType.RoleTransitionCancellation));
        Assert.False(ProtocolCodec.IsAllowedFromHost(ProtocolMessageType.RoleTransitionScheduleAcknowledgement));
        Assert.False(ProtocolCodec.IsAllowedFromHost(ProtocolMessageType.RoleTransitionCommitAcknowledgement));
        Assert.True(ProtocolCodec.IsAllowedFromClient(ProtocolMessageType.RoleTransitionScheduleAcknowledgement));
        Assert.True(ProtocolCodec.IsAllowedFromClient(ProtocolMessageType.RoleTransitionCommitAcknowledgement));
        Assert.False(ProtocolCodec.IsAllowedFromClient(ProtocolMessageType.RoleTransitionSchedule));
        Assert.False(ProtocolCodec.IsAllowedFromClient(ProtocolMessageType.RoleTransitionCommit));
        Assert.False(ProtocolCodec.IsAllowedFromClient(ProtocolMessageType.RoleTransitionCancellation));
        Assert.False(
            typeof(RoleTransitionScheduleAcknowledgementMessage) ==
            typeof(RoleTransitionCommitAcknowledgementMessage));
    }

    static void ProtocolRejectsIncoherentRoleTransitionSchedule()
    {
        var state = CapturedState();
        var valid = new RoleTransitionScheduleMessage(
            state.MatchId,
            TransitionId: 17,
            CaptureStateVersion: state.StateVersion,
            CaptureEventId: state.LastEvent!.EventId,
            PostCaptureState: state,
            RevealHostMicroseconds: 1_500_000,
            ResumeHostMicroseconds: 2_000_000);

        AssertRoleTransitionRejected(valid with
        {
            ResumeHostMicroseconds = valid.RevealHostMicroseconds,
        });
        AssertRoleTransitionRejected(valid with
        {
            RevealHostMicroseconds = state.HostTimelineTimestampMicroseconds - 1,
        });
        AssertRoleTransitionRejected(valid with
        {
            CaptureStateVersion = state.StateVersion + 1,
        });
        AssertRoleTransitionRejected(valid with
        {
            CaptureEventId = "different-event",
        });
        AssertRoleTransitionRejected(valid with
        {
            PostCaptureState = state with
            {
                LastEvent = state.LastEvent with { Kind = GameEventKind.MatchStarted },
            },
        });
        var invalidCommit = new RoleTransitionCommitMessage(
            valid.MatchId,
            valid.TransitionId,
            valid.CaptureStateVersion,
            valid.CaptureEventId,
            valid.RevealHostMicroseconds,
            valid.RevealHostMicroseconds);
        var invalidCommitBytes = ProtocolCodec.Encode(
            invalidCommit,
            302,
            ProtocolChannel.ReliableControl);
        Assert.False(ProtocolCodec.TryDecode(invalidCommitBytes, out _, out _));
        var invalidCommitAcknowledgement = new RoleTransitionCommitAcknowledgementMessage(
            valid.MatchId,
            valid.TransitionId,
            valid.CaptureStateVersion,
            valid.CaptureEventId,
            valid.RevealHostMicroseconds,
            valid.RevealHostMicroseconds);
        var invalidCommitAcknowledgementBytes = ProtocolCodec.Encode(
            invalidCommitAcknowledgement,
            303,
            ProtocolChannel.ReliableControl);
        Assert.False(ProtocolCodec.TryDecode(invalidCommitAcknowledgementBytes, out _, out _));

        Assert.Throws<InvalidOperationException>(() => ProtocolCodec.Encode(
            valid,
            300,
            ProtocolChannel.ExpiringState));
    }

    private static AuthoritativeState CapturedState()
    {
        var original = NewState(9);
        return original with
        {
            Hunter = "CLIENT",
            HostTimelineTimestampMicroseconds = 1_000_000,
            Players =
            [
                original.Players[0] with { Role = PlayerRole.Evader },
                original.Players[1] with { Role = PlayerRole.Hunter },
            ],
            LastEvent = new AuthoritativeEvent(
                "capture-9",
                original.StateVersion,
                GameEventKind.Capture,
                "HOST",
                "CLIENT"),
        };
    }

    private static void AssertRoleTransitionRejected(RoleTransitionScheduleMessage message)
    {
        var bytes = ProtocolCodec.Encode(message, 301, ProtocolChannel.ReliableControl);
        Assert.False(ProtocolCodec.TryDecode(bytes, out _, out _));
    }
}
