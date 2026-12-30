using FPVChaseAndTag.Core.Gameplay;
using FPVChaseAndTag.Networking.Protocol;

partial class Program
{
    static void ProtocolBoundsGroupRosterAndTelemetry()
    {
        var avatar = Convert.ToBase64String([0xFF, 0xD8, 0xFF, 0xD9]);
        var configuration = new GroupMatchConfigurationMessage(
            TestData.SessionId,
            "GROUP-MATCH",
            "HOST",
            "P1",
            [new("HOST", "Host", avatar), new("P1", "One"), new("P2", "Two")],
            CaptureRadiusMeters: 0.5f,
            RecaptureProtectionMilliseconds: 0,
            RearmDistanceMeters: 5,
            InitialCountdownMilliseconds: 0,
            MatchDurationSeconds: 300,
            InitialHunterId: "HOST",
            RequiresRealTelemetry: true,
            GameMode: ChaseAndTagGameMode.Infection,
            PlayerCaptureRadii: [new("P2", 0.75f)])
        {
            ScoreGapEasyHunterEnabled = true,
            ScoreGapEasyHunterMaximumRadiusMeters = 4f,
            ScoreGapEasyHunterFullAssistGapMilliseconds = 120_000,
        };
        var encoded = ProtocolCodec.Encode(configuration, 1, ProtocolChannel.ReliableControl);
        Assert.True(ProtocolCodec.TryDecode(encoded, out var envelope, out var error), error);
        var decoded = (GroupMatchConfigurationMessage)envelope.Message;
        Assert.Equal(3, decoded.Participants.Count);
        Assert.Equal("P1", decoded.RecipientParticipantId);
        Assert.Equal(avatar, decoded.Participants[0].AvatarBase64);
        Assert.True(decoded.ScoreGapEasyHunterEnabled);
        Assert.Equal(4f, decoded.ScoreGapEasyHunterMaximumRadiusMeters);
        Assert.Equal(120_000, decoded.ScoreGapEasyHunterFullAssistGapMilliseconds);
        Assert.True(ProtocolCodec.IsAllowedFromHost(ProtocolMessageType.GroupMatchConfiguration));
        Assert.False(ProtocolCodec.IsAllowedFromClient(ProtocolMessageType.GroupMatchConfiguration));

        Reject(configuration with { InfectionRotationCount = 0 }, 16);
        Reject(configuration with { InfectionRotationCount = 4 }, 17);
        Reject(configuration with { ScoreGapEasyHunterMaximumRadiusMeters = 0f }, 18);
        Reject(configuration with { ScoreGapEasyHunterFullAssistGapMilliseconds = 0 }, 19);
        Reject(configuration with { RearmDistanceMeters = 3.5f }, 20);

        Reject(configuration with
        {
            Participants = [new("HOST", "Host"), new("P1", "One"), new("P1", "Duplicate")],
        }, 2);
        Reject(configuration with { RecipientParticipantId = "P9" }, 3);
        Reject(configuration with { PlayerCaptureRadii = [new("P9", 1f)] }, 4);
        Reject(configuration with { InitialHunterId = "P9" }, 5);
        Reject(configuration with
        {
            Participants = [new("HOST", "Host", "not-an-image"), new("P1", "One"), new("P2", "Two")],
        }, 6);

        var maximumAvatarBytes = new byte[AvatarPayload.MaximumDecodedBytes];
        maximumAvatarBytes[0] = 0xFF;
        maximumAvatarBytes[1] = 0xD8;
        maximumAvatarBytes[^2] = 0xFF;
        maximumAvatarBytes[^1] = 0xD9;
        var maximumAvatar = Convert.ToBase64String(maximumAvatarBytes);
        var maximumRoster = configuration with
        {
            Participants = Enumerable.Range(0, 8)
                .Select(index => new MatchParticipantConfiguration(
                    index == 0 ? "HOST" : $"P{index}",
                    $"Pilot {index}",
                    maximumAvatar))
                .ToArray(),
            RecipientParticipantId = "P1",
            PlayerCaptureRadii = null,
        };
        var maximumRosterBytes = ProtocolCodec.Encode(
            maximumRoster,
            7,
            ProtocolChannel.ReliableControl);
        Assert.True(maximumRosterBytes.Length > ProtocolCodec.MaximumControlPayloadBytes);
        Assert.True(maximumRosterBytes.Length <= ProtocolCodec.MaximumGroupConfigurationPayloadBytes +
            ProtocolCodec.HeaderLength);
        Assert.True(ProtocolCodec.TryDecode(maximumRosterBytes, out _, out error), error);

        var telemetry = new GroupTelemetryUpdateMessage(
            TestData.SessionId,
            "P2",
            9,
            1_000,
            1,
            2,
            3,
            IsValid: true,
            "/Game/Map",
            SessionEpoch: 1,
            PositionBoundary.None,
            OrientationValid: true,
            PitchDegrees: -10,
            YawDegrees: 120,
            RollDegrees: 4);
        var telemetryBytes = ProtocolCodec.Encode(telemetry, 8, ProtocolChannel.ExpiringTelemetry);
        Assert.True(ProtocolCodec.TryDecode(telemetryBytes, out var telemetryEnvelope, out error), error);
        Assert.Equal(telemetry, (GroupTelemetryUpdateMessage)telemetryEnvelope.Message);
        Assert.True(ProtocolCodec.IsAllowedFromHost(ProtocolMessageType.GroupTelemetryUpdate));
        Assert.False(ProtocolCodec.IsAllowedFromClient(ProtocolMessageType.GroupTelemetryUpdate));
        Assert.Throws<InvalidOperationException>(() => ProtocolCodec.Encode(
            telemetry,
            9,
            ProtocolChannel.ReliableControl));
        var invalidOrientation = telemetry with { OrientationValid = false, YawDegrees = 1 };
        var hostile = ProtocolCodec.Encode(invalidOrientation, 10, ProtocolChannel.ExpiringTelemetry);
        Assert.False(ProtocolCodec.TryDecode(hostile, out _, out _));

        var latency = new GroupLatencyUpdateMessage(
            TestData.SessionId,
            2_000,
            [new("HOST", 30), new("P1", 20), new("P2", 40)]);
        var latencyBytes = ProtocolCodec.Encode(latency, 11, ProtocolChannel.ExpiringState);
        Assert.True(ProtocolCodec.TryDecode(latencyBytes, out var latencyEnvelope, out error), error);
        var decodedLatency = (GroupLatencyUpdateMessage)latencyEnvelope.Message;
        Assert.Equal(latency.SessionId, decodedLatency.SessionId);
        Assert.Equal(3, decodedLatency.Participants.Count);
        Assert.Equal(40, decodedLatency.Participants[2].RoundTripToHostMilliseconds);
        Assert.True(ProtocolCodec.IsAllowedFromHost(ProtocolMessageType.GroupLatencyUpdate));
        Assert.False(ProtocolCodec.IsAllowedFromClient(ProtocolMessageType.GroupLatencyUpdate));
        Assert.Throws<InvalidOperationException>(() => ProtocolCodec.Encode(
            latency,
            12,
            ProtocolChannel.ReliableControl));
        RejectLatency(latency with
        {
            Participants = [new("HOST", 30), new("P1", 20), new("P1", 40)],
        }, 13);
        RejectLatency(latency with
        {
            Participants = [new("HOST", 30), new("P1", 5_001), new("P2", 40)],
        }, 14);
        RejectLatency(latency with
        {
            Participants = [new("HOST", null), new("P1", null), new("P2", null)],
        }, 15);

        static void Reject(GroupMatchConfigurationMessage value, ulong sequence)
        {
            var bytes = ProtocolCodec.Encode(value, sequence, ProtocolChannel.ReliableControl);
            Assert.False(ProtocolCodec.TryDecode(bytes, out _, out _));
        }

        static void RejectLatency(GroupLatencyUpdateMessage value, ulong sequence)
        {
            var bytes = ProtocolCodec.Encode(value, sequence, ProtocolChannel.ExpiringState);
            Assert.False(ProtocolCodec.TryDecode(bytes, out _, out _));
        }
    }
}
