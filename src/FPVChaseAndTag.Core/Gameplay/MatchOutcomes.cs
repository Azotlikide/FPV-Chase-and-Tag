namespace FPVChaseAndTag.Core.Gameplay;

public enum PauseReason
{
    None = 0,
    Manual,
    TelemetryUnavailable,
    TelemetryBoundary,
    MapMismatch,
    RoleTransition,
}

public enum MatchFinishReason
{
    None = 0,
    TimeLimit,
    HostLeft,
    Manual,
    ParticipantAbandoned,
    AllPlayersInfected,
}
