using System.Text.Json.Serialization;
using FPVChaseAndTag.Core.Gameplay;

namespace FPVChaseAndTag.Networking.Protocol;

public static class MatchConfigurationSelections
{
    public const string RandomInitialHunter = "RANDOM";
}

public enum ProtocolMessageType : byte
{
    Challenge = 1,
    JoinRequest = 2,
    JoinAccepted = 3,
    TimeSyncRequest = 4,
    TimeSyncResponse = 5,
    Telemetry = 6,
    StateUpdate = 7,
    StateAcknowledgement = 8,
    Error = 9,
    Goodbye = 10,
    TimeSyncResult = 11,
    SecureJoinRequest = 12,
    MatchConfiguration = 13,
    ReadyUpdate = 14,
    StartReadinessProbe = 15,
    StartReadinessAcknowledgement = 16,
    StartSchedule = 17,
    StartScheduleAcknowledgement = 18,
    StartScheduleCancellation = 19,
    RoleTransitionSchedule = 20,
    RoleTransitionScheduleAcknowledgement = 21,
    RoleTransitionCancellation = 22,
    RoleTransitionCommit = 23,
    RoleTransitionCommitAcknowledgement = 24,
    DroneProfileUpdate = 25,
    GroupMatchConfiguration = 26,
    GroupTelemetryUpdate = 27,
    GroupLatencyUpdate = 28,
}

public enum ProtocolChannel : byte
{
    ReliableControl = 1,
    ExpiringTelemetry = 2,
    ExpiringState = 3,
}

public interface IProtocolMessage
{
    static abstract ProtocolMessageType MessageType { get; }
}

public sealed record ChallengeMessage(string SessionId, string ServerNonce) : IProtocolMessage
{
    public static ProtocolMessageType MessageType => ProtocolMessageType.Challenge;
}

public sealed record JoinRequestMessage(
    string SessionId,
    string ParticipantId,
    string DisplayName,
    string ClientNonce,
    string Proof) : IProtocolMessage
{
    public static ProtocolMessageType MessageType => ProtocolMessageType.JoinRequest;
}

public sealed record JoinAcceptedMessage(string SessionId, string ParticipantId) : IProtocolMessage
{
    public static ProtocolMessageType MessageType => ProtocolMessageType.JoinAccepted;
}

public sealed record TimeSyncRequestMessage(long ClientSendMicroseconds) : IProtocolMessage
{
    public static ProtocolMessageType MessageType => ProtocolMessageType.TimeSyncRequest;
}

public sealed record TimeSyncResponseMessage(
    long ClientSendMicroseconds,
    long HostReceiveMicroseconds,
    long HostSendMicroseconds) : IProtocolMessage
{
    public static ProtocolMessageType MessageType => ProtocolMessageType.TimeSyncResponse;
}

public sealed record TimeSyncResultMessage(
    long ClientSendMicroseconds,
    long HostReceiveMicroseconds,
    long HostSendMicroseconds,
    long ClientReceiveMicroseconds) : IProtocolMessage
{
    public static ProtocolMessageType MessageType => ProtocolMessageType.TimeSyncResult;
}

/// <summary>
/// Application-level join carried only after GameNetworkingSockets has
/// authenticated the exact certificate identity from the invitation.
/// </summary>
public sealed record SecureJoinRequestMessage(
    string SessionId,
    string MatchId,
    string ParticipantId,
    string DisplayName,
    string? AvatarBase64 = null) : IProtocolMessage
{
    public static ProtocolMessageType MessageType => ProtocolMessageType.SecureJoinRequest;
}

public sealed record PlayerCaptureRadiusConfiguration(
    string ParticipantId,
    float CaptureRadiusMeters);

public sealed record MatchConfigurationMessage(
    string SessionId,
    string MatchId,
    string HostParticipantId,
    string ClientParticipantId,
    string HostDisplayName,
    string ClientDisplayName,
    float CaptureRadiusMeters,
    int RecaptureProtectionMilliseconds,
    float RearmDistanceMeters,
    int InitialCountdownMilliseconds,
    int? MatchDurationSeconds,
    string InitialHunterId,
    bool RequiresRealTelemetry,
    string? HostAvatarBase64 = null,
    string? ClientAvatarBase64 = null,
    int RematchAutoReturnSeconds = 10,
    ChaseAndTagGameMode GameMode = ChaseAndTagGameMode.Classic,
    bool EasyHunterEnabled = false,
    float EasyHunterMaximumRadiusMeters = 1.5f,
    int EasyHunterRampMilliseconds = 30_000,
    IReadOnlyList<PlayerCaptureRadiusConfiguration>? PlayerCaptureRadii = null) : IProtocolMessage
{
    public static ProtocolMessageType MessageType => ProtocolMessageType.MatchConfiguration;

    public int InfectionRotationCount { get; init; } = 1;

    public bool ScoreGapEasyHunterEnabled { get; init; }

    public float ScoreGapEasyHunterMaximumRadiusMeters { get; init; } = 4f;

    public int ScoreGapEasyHunterFullAssistGapMilliseconds { get; init; } = 120_000;
}

public sealed record MatchParticipantConfiguration(
    string ParticipantId,
    string DisplayName,
    string? AvatarBase64 = null);

/// <summary>
/// Personalized, immutable roster and rules for a two-to-eight-player room.
/// Each optional avatar is independently bounded image-only data. Drone
/// thumbnails travel as separately bounded reliable updates.
/// </summary>
public sealed record GroupMatchConfigurationMessage(
    string SessionId,
    string MatchId,
    string HostParticipantId,
    string RecipientParticipantId,
    IReadOnlyList<MatchParticipantConfiguration> Participants,
    float CaptureRadiusMeters,
    int RecaptureProtectionMilliseconds,
    float RearmDistanceMeters,
    int InitialCountdownMilliseconds,
    int? MatchDurationSeconds,
    string InitialHunterId,
    bool RequiresRealTelemetry,
    int RematchAutoReturnSeconds = 10,
    ChaseAndTagGameMode GameMode = ChaseAndTagGameMode.Classic,
    bool EasyHunterEnabled = false,
    float EasyHunterMaximumRadiusMeters = 1.5f,
    int EasyHunterRampMilliseconds = 30_000,
    IReadOnlyList<PlayerCaptureRadiusConfiguration>? PlayerCaptureRadii = null) : IProtocolMessage
{
    public static ProtocolMessageType MessageType => ProtocolMessageType.GroupMatchConfiguration;

    public int InfectionRotationCount { get; init; } = 1;

    public bool ScoreGapEasyHunterEnabled { get; init; }

    public float ScoreGapEasyHunterMaximumRadiusMeters { get; init; } = 4f;

    public int ScoreGapEasyHunterFullAssistGapMilliseconds { get; init; } = 120_000;
}

public sealed record ReadyUpdateMessage(
    string SessionId,
    string ParticipantId,
    bool IsReady,
    bool TelemetryValid,
    string? MapId,
    uint SessionEpoch) : IProtocolMessage
{
    public static ProtocolMessageType MessageType => ProtocolMessageType.ReadyUpdate;
}

/// <summary>
/// First half of the synchronized-start handshake. The host asks the client to
/// confirm that it has observed the ready lobby before committing a future
/// countdown instant.
/// </summary>
public sealed record StartReadinessProbeMessage(string MatchId, ulong RequestId) : IProtocolMessage
{
    public static ProtocolMessageType MessageType => ProtocolMessageType.StartReadinessProbe;
}

public sealed record StartReadinessAcknowledgementMessage(string MatchId, ulong RequestId) : IProtocolMessage
{
    public static ProtocolMessageType MessageType => ProtocolMessageType.StartReadinessAcknowledgement;
}

/// <summary>
/// A host-clock schedule sent only after the readiness probe round trip. The
/// client converts these values with its accepted monotonic clock mapping; it
/// must never compare them directly with its own clock.
/// </summary>
public sealed record StartScheduleMessage(
    string MatchId,
    ulong RequestId,
    long CountdownStartHostMicroseconds,
    long RunningStartHostMicroseconds) : IProtocolMessage
{
    public static ProtocolMessageType MessageType => ProtocolMessageType.StartSchedule;
}

public sealed record StartScheduleAcknowledgementMessage(
    string MatchId,
    ulong RequestId,
    long CountdownStartHostMicroseconds) : IProtocolMessage
{
    public static ProtocolMessageType MessageType => ProtocolMessageType.StartScheduleAcknowledgement;
}

/// <summary>
/// Reliably cancels a previously proposed or committed presentation schedule.
/// The host remains authoritative and never carries a trajectory or score in
/// this control message.
/// </summary>
public sealed record StartScheduleCancellationMessage(
    string MatchId,
    ulong RequestId,
    string Reason) : IProtocolMessage
{
    public static ProtocolMessageType MessageType => ProtocolMessageType.StartScheduleCancellation;
}

/// <summary>
/// Reliably proposes a capture-bound role transition on the host monotonic
/// timeline. The embedded state is held by the client until the common reveal
/// deadline; scoring remains frozen until the later resume deadline has been
/// acknowledged and a fresh telemetry baseline is available.
/// </summary>
public sealed record RoleTransitionScheduleMessage(
    string MatchId,
    ulong TransitionId,
    ulong CaptureStateVersion,
    string CaptureEventId,
    AuthoritativeState PostCaptureState,
    long RevealHostMicroseconds,
    long ResumeHostMicroseconds) : IProtocolMessage
{
    public static ProtocolMessageType MessageType => ProtocolMessageType.RoleTransitionSchedule;
}

/// <summary>
/// Echoes every immutable schedule discriminator and deadline. The host must
/// reject an acknowledgement that does not match its pending proposal exactly.
/// </summary>
public sealed record RoleTransitionScheduleAcknowledgementMessage(
    string MatchId,
    ulong TransitionId,
    ulong CaptureStateVersion,
    string CaptureEventId,
    long RevealHostMicroseconds,
    long ResumeHostMicroseconds) : IProtocolMessage
{
    public static ProtocolMessageType MessageType => ProtocolMessageType.RoleTransitionScheduleAcknowledgement;
}

/// <summary>
/// Arms a schedule only after the host has received its exact acknowledgement.
/// A client must cache a proposal without revealing it until this exact commit
/// arrives, leaving cancellation safe when acknowledgement delivery is late.
/// </summary>
public sealed record RoleTransitionCommitMessage(
    string MatchId,
    ulong TransitionId,
    ulong CaptureStateVersion,
    string CaptureEventId,
    long RevealHostMicroseconds,
    long ResumeHostMicroseconds) : IProtocolMessage
{
    public static ProtocolMessageType MessageType => ProtocolMessageType.RoleTransitionCommit;
}

/// <summary>
/// Confirms receipt of the host's commit with a message type distinct from the
/// proposal acknowledgement. This prevents a duplicated proposal ACK from
/// being mistaken for proof that the client received and armed the commit.
/// </summary>
public sealed record RoleTransitionCommitAcknowledgementMessage(
    string MatchId,
    ulong TransitionId,
    ulong CaptureStateVersion,
    string CaptureEventId,
    long RevealHostMicroseconds,
    long ResumeHostMicroseconds) : IProtocolMessage
{
    public static ProtocolMessageType MessageType => ProtocolMessageType.RoleTransitionCommitAcknowledgement;
}

/// <summary>
/// Reliably invalidates a pending capture-bound transition. A cancelled
/// transition identifier can never be reused within the match.
/// </summary>
public sealed record RoleTransitionCancellationMessage(
    string MatchId,
    ulong TransitionId,
    ulong CaptureStateVersion,
    string Reason) : IProtocolMessage
{
    public static ProtocolMessageType MessageType => ProtocolMessageType.RoleTransitionCancellation;
}

public sealed record TelemetryMessage(
    string SessionId,
    string ParticipantId,
    ulong Sequence,
    long ClientTimestampMicroseconds,
    float X,
    float Y,
    float Z,
    bool IsValid,
    string MapId,
    uint SessionEpoch,
    ulong TrajectoryGeneration,
    PositionBoundary Boundary,
    bool OrientationValid = false,
    float PitchDegrees = 0,
    float YawDegrees = 0,
    float RollDegrees = 0) : IProtocolMessage
{
    public static ProtocolMessageType MessageType => ProtocolMessageType.Telemetry;
}

/// <summary>
/// Slow, reliable drone-profile metadata. A thumbnail is a bounded crop that
/// the automatic selected-drone coordinator captured from the already-visible
/// approved Current settings card. It is
/// never part of the 30 Hz telemetry IPC or the signaling rendezvous channel.
/// </summary>
public sealed record DroneProfileUpdateMessage(
    string SessionId,
    string ParticipantId,
    string DroneId,
    string DisplayName,
    uint ProfileGeneration,
    byte[]? ThumbnailPng = null,
    string? ThumbnailSha256 = null) : IProtocolMessage
{
    public static ProtocolMessageType MessageType => ProtocolMessageType.DroneProfileUpdate;

    [JsonIgnore]
    public bool HasIdentity => !string.IsNullOrEmpty(DroneId);
}

/// <summary>
/// Host-normalized, expiring presentation telemetry for the other room
/// participants. Scoring consumes each authenticated source only inside the
/// authoritative host runtime; receivers must not feed this relay back into
/// rules or compare a source PC's monotonic clock directly. SessionEpoch and
/// Sequence describe continuity for one participant's telemetry producer;
/// neither value is comparable between different PCs.
/// </summary>
public sealed record GroupTelemetryUpdateMessage(
    string SessionId,
    string ParticipantId,
    ulong Sequence,
    long HostTimestampMicroseconds,
    float X,
    float Y,
    float Z,
    bool IsValid,
    string MapId,
    uint SessionEpoch,
    PositionBoundary Boundary,
    bool OrientationValid = false,
    float PitchDegrees = 0,
    float YawDegrees = 0,
    float RollDegrees = 0) : IProtocolMessage
{
    public static ProtocolMessageType MessageType => ProtocolMessageType.GroupTelemetryUpdate;
}

/// <summary>
/// Bounded presentation-only latency measured independently on each direct
/// host connection. Values are round-trip time to the host, never inferred
/// peer-to-peer latency, and cannot participate in rules or scoring.
/// </summary>
public sealed record GroupParticipantLatency(
    string ParticipantId,
    int? RoundTripToHostMilliseconds);

public sealed record GroupLatencyUpdateMessage(
    string SessionId,
    long HostTimestampMicroseconds,
    IReadOnlyList<GroupParticipantLatency> Participants) : IProtocolMessage
{
    public static ProtocolMessageType MessageType => ProtocolMessageType.GroupLatencyUpdate;
}

public static class DroneProfilePayload
{
    public const int MaximumThumbnailBytes = 11 * 1024;
    public const int MinimumThumbnailPixels = 32;
    public const int MaximumThumbnailPixels = 128;
}

public sealed record StateUpdateMessage(
    AuthoritativeState State,
    bool RequiresAcknowledgement = true) : IProtocolMessage
{
    public static ProtocolMessageType MessageType => ProtocolMessageType.StateUpdate;
}

public sealed record StateAcknowledgementMessage(string MatchId, ulong StateVersion) : IProtocolMessage
{
    public static ProtocolMessageType MessageType => ProtocolMessageType.StateAcknowledgement;
}

public sealed record ErrorMessage(string Code) : IProtocolMessage
{
    public static ProtocolMessageType MessageType => ProtocolMessageType.Error;
}

public sealed record GoodbyeMessage(string Reason) : IProtocolMessage
{
    public static ProtocolMessageType MessageType => ProtocolMessageType.Goodbye;
}

public sealed record AuthoritativePlayerState(
    string PlayerId,
    string DisplayName,
    PlayerRole Role,
    long CurrentEscapeTicks,
    long BestValidEscapeTicks,
    long HunterTimeTicks,
    int CapturesMade,
    int CapturesSuffered,
    bool IsReady = false)
{
    public long TotalActiveEscapeTicks { get; init; }

    public long LastCompletedEscapeTicks { get; init; }

    public int CompletedAttempts { get; init; }

    public int InterruptedAttempts { get; init; }

    public bool HasActiveAttempt { get; init; }

    public bool ActiveAttemptAtFinish { get; init; }

    public long RoundEscapeTicks { get; init; }

    public long SeriesTotalEscapeTicks { get; init; }
}

public sealed record AuthoritativeInfectionSeriesState(
    IReadOnlyList<string> HunterOrder,
    int CurrentRound,
    int CompletedRounds,
    int TotalRounds,
    InfectionSeriesStatus Status,
    long IntermissionRemainingTicks,
    bool PreparingNextRound);

public sealed record AuthoritativeEvent(
    string EventId,
    ulong StateVersion,
    GameEventKind Kind,
    string? Actor,
    string? Target)
{
    public int CaptureCountDelta { get; init; }
}

public sealed record AuthoritativeState(
    string MatchId,
    ulong StateVersion,
    MatchPhase Phase,
    string? Hunter,
    long CountdownRemainingTicks,
    long RunningElapsedTicks,
    long? MatchRemainingTicks,
    string? MapId,
    IReadOnlyList<AuthoritativePlayerState> Players,
    AuthoritativeEvent? LastEvent,
    long HostTimelineTimestampMicroseconds = 0)
{
    public ChaseAndTagGameMode GameMode { get; init; } = ChaseAndTagGameMode.Classic;

    public IReadOnlyList<string> Hunters { get; init; } = Array.Empty<string>();

    public AuthoritativeInfectionSeriesState? InfectionSeries { get; init; }

    public static AuthoritativeState FromSnapshot(
        MatchSnapshot snapshot,
        GameEvent? lastEvent,
        long hostTimelineTimestampMicroseconds = 0,
        InfectionSeriesSnapshot? infectionSeries = null)
    {
        var seriesPlayers = infectionSeries?.Players.ToDictionary(player => player.PlayerId);
        return new AuthoritativeState(
            snapshot.MatchId,
            snapshot.StateVersion,
            snapshot.Phase,
            snapshot.Hunter?.Value,
            snapshot.CountdownRemaining.Ticks,
            snapshot.RunningElapsed.Ticks,
            snapshot.MatchRemaining?.Ticks,
            snapshot.MapId,
            snapshot.Players.Select(player => new AuthoritativePlayerState(
                player.PlayerId.Value,
                player.DisplayName,
                player.Role,
                player.CurrentEscape.Ticks,
                player.BestValidEscape.Ticks,
                player.HunterTime.Ticks,
                player.CapturesMade,
                player.CapturesSuffered,
                player.IsReady)
            {
                TotalActiveEscapeTicks = player.TotalActiveEscape.Ticks,
                LastCompletedEscapeTicks = player.LastCompletedEscape.Ticks,
                CompletedAttempts = player.CompletedAttempts,
                InterruptedAttempts = player.InterruptedAttempts,
                HasActiveAttempt = player.HasActiveAttempt,
                ActiveAttemptAtFinish = player.ActiveAttemptAtFinish,
                RoundEscapeTicks = seriesPlayers?.GetValueOrDefault(player.PlayerId)?.RoundEscape.Ticks ??
                    player.TotalActiveEscape.Ticks,
                SeriesTotalEscapeTicks = seriesPlayers?.GetValueOrDefault(player.PlayerId)?.SeriesTotalEscape.Ticks ??
                    player.TotalActiveEscape.Ticks,
            }).ToArray(),
            lastEvent is null ? null : new AuthoritativeEvent(
                lastEvent.EventId,
                lastEvent.StateVersion,
                lastEvent.Kind,
                lastEvent.Actor?.Value,
                lastEvent.Target?.Value)
            {
                CaptureCountDelta = lastEvent.CaptureCountDelta,
            },
            hostTimelineTimestampMicroseconds)
        {
            GameMode = snapshot.Rules.GameMode,
            Hunters = snapshot.Hunters.Select(player => player.Value).ToArray(),
            InfectionSeries = infectionSeries is null
                ? null
                : new AuthoritativeInfectionSeriesState(
                    infectionSeries.HunterOrder.Select(player => player.Value).ToArray(),
                    infectionSeries.CurrentRound,
                    infectionSeries.CompletedRounds,
                    infectionSeries.TotalRounds,
                    infectionSeries.Status,
                    infectionSeries.IntermissionRemaining.Ticks,
                    infectionSeries.PreparingNextRound),
        };
    }
}
