namespace FPVChaseAndTag.Core.Gameplay;

public enum GameEventKind
{
    PlayerJoined = 0,
    ReadyChanged,
    CountdownStarted,
    MatchStarted,
    Capture,
    ProtectionRearmed,
    AttemptInterrupted,
    Paused,
    Resumed,
    Finished,
    ParticipantAbandoned,
}

public sealed record GameEvent(
    string EventId,
    ulong StateVersion,
    GameEventKind Kind,
    long HostTimestamp,
    PlayerId? Actor,
    PlayerId? Target,
    string Detail)
{
    public int CaptureCountDelta { get; init; }
}
