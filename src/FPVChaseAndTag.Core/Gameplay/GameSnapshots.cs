namespace FPVChaseAndTag.Core.Gameplay;

public sealed record PlayerStatisticsSnapshot(
    PlayerId PlayerId,
    string DisplayName,
    PlayerRole Role,
    bool IsReady,
    TimeSpan CurrentEscape,
    TimeSpan BestValidEscape,
    TimeSpan TotalActiveEscape,
    TimeSpan HunterTime,
    int CapturesMade,
    int CapturesSuffered,
    int CompletedAttempts,
    int InterruptedAttempts,
    bool HasActiveAttempt,
    bool ActiveAttemptAtFinish)
{
    public TimeSpan LastCompletedEscape { get; init; }

    public int AttemptCount => CompletedAttempts + InterruptedAttempts + (HasActiveAttempt || ActiveAttemptAtFinish ? 1 : 0);
}

public sealed record MatchSnapshot(
    string MatchId,
    ChaseAndTagRules Rules,
    MatchPhase Phase,
    ulong StateVersion,
    PlayerId? Hunter,
    TimeSpan CountdownRemaining,
    TimeSpan RunningElapsed,
    TimeSpan? MatchRemaining,
    PauseReason PauseReason,
    MatchFinishReason FinishReason,
    string? MapId,
    IReadOnlyList<PlayerStatisticsSnapshot> Players,
    IReadOnlyList<PlayerStatisticsSnapshot> Ranking)
{
    public IReadOnlyList<PlayerId> Hunters { get; init; } = Array.Empty<PlayerId>();
}
