using FPVChaseAndTag.Core.Timing;

namespace FPVChaseAndTag.Core.Gameplay;

public sealed partial class ChaseAndTagEngine
{
    private const int MaximumEventHistory = 2_048;
    private const float MaximumCoordinateMagnitudeMeters = 100_000f;

    private readonly string _matchId;
    private readonly PlayerId _hostPlayerId;
    private ChaseAndTagRules _rules;
    private readonly IMonotonicClock _clock;
    private readonly ICaptureDecisionSink? _captureDecisions;
    private readonly bool _synchronizeRoleTransitions;
    private readonly Dictionary<PlayerId, ParticipantState> _players = [];
    private readonly Dictionary<PlayerPair, PairProtection> _protections = [];
    private readonly Queue<GameEvent> _events = [];
    private Dictionary<PlayerId, PlayerPositionUpdate>? _lastPositions;
    private Dictionary<PlayerId, PlayerPositionUpdate>? _latestPositions;
    private MatchPhase _phaseBeforePause;
    private long _lastFrameTimestamp;
    private bool _hasFrameTimestamp;
    private ulong _eventSequence;
    private ulong _stateVersion;
    private TimeSpan _countdownRemaining;
    private TimeSpan _runningElapsed;
    private PauseReason _pauseReason;
    private MatchFinishReason _finishReason;
    private string? _mapId;
    private int _captureEventCount;
    private int _pauseEventCount;
    private int _spatialJumpInterruptionCount;

    public ChaseAndTagEngine(
        string matchId,
        PlayerId hostPlayerId,
        ChaseAndTagRules rules,
        IMonotonicClock clock,
        ICaptureDecisionSink? captureDecisions = null,
        bool synchronizeRoleTransitions = false)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(matchId);
        if (matchId.Length > 64)
        {
            throw new ArgumentOutOfRangeException(nameof(matchId));
        }

        ArgumentNullException.ThrowIfNull(rules);
        ArgumentNullException.ThrowIfNull(clock);
        rules.Validate();

        _matchId = matchId;
        _hostPlayerId = hostPlayerId;
        _rules = NormalizeRules(rules);
        _clock = clock;
        _captureDecisions = captureDecisions;
        _synchronizeRoleTransitions = synchronizeRoleTransitions;
        _countdownRemaining = rules.InitialCountdown;
    }

    public MatchPhase Phase { get; private set; } = MatchPhase.Lobby;

    public IReadOnlyList<GameEvent> Events => _events.ToArray();

    public int CaptureEventCount => _captureEventCount;

    public int PauseEventCount => _pauseEventCount;

    public int SpatialJumpInterruptionCount => _spatialJumpInterruptionCount;

    private void Emit(
        GameEventKind kind,
        long timestamp,
        PlayerId? actor,
        PlayerId? target,
        string detail,
        int captureCountDelta = 0)
    {
        if (kind == GameEventKind.Capture)
        {
            if (captureCountDelta is < 1 or > 8)
            {
                throw new ArgumentOutOfRangeException(nameof(captureCountDelta));
            }
            _captureEventCount = checked(_captureEventCount + captureCountDelta);
        }
        else if (kind == GameEventKind.Paused)
        {
            _pauseEventCount = checked(_pauseEventCount + 1);
            if (detail.Contains(nameof(PositionBoundary.SpatialJump), StringComparison.Ordinal))
            {
                _spatialJumpInterruptionCount = checked(_spatialJumpInterruptionCount + 1);
            }
        }
        _eventSequence++;
        _stateVersion++;
        var gameEvent = new GameEvent(
            $"{_matchId}:{_eventSequence:D8}",
            _stateVersion,
            kind,
            timestamp,
            actor,
            target,
            detail)
        {
            CaptureCountDelta = captureCountDelta,
        };
        _events.Enqueue(gameEvent);
        while (_events.Count > MaximumEventHistory)
        {
            _events.Dequeue();
        }
    }

    private void TouchIfUnchanged(ulong versionBefore)
    {
        if (_stateVersion == versionBefore)
        {
            _stateVersion++;
        }
    }

    private static ChaseAndTagRules NormalizeRules(ChaseAndTagRules rules) => rules with
    {
        PlayerCaptureRadii = Array.AsReadOnly(rules.PlayerCaptureRadii.ToArray()),
    };

    private ParticipantState GetPlayer(PlayerId playerId) =>
        _players.TryGetValue(playerId, out var player)
            ? player
            : throw new InvalidOperationException($"Unknown player '{playerId}'.");

    private void EnsurePhase(params MatchPhase[] allowed)
    {
        if (!allowed.Contains(Phase))
        {
            throw new InvalidOperationException($"Operation is not valid in phase {Phase}.");
        }
    }

    private readonly record struct PlayerPair(PlayerId First, PlayerId Second)
    {
        public static PlayerPair Create(PlayerId first, PlayerId second) =>
            StringComparer.Ordinal.Compare(first.Value, second.Value) <= 0
                ? new PlayerPair(first, second)
                : new PlayerPair(second, first);
    }

    private sealed class PairProtection(TimeSpan? capturedAtRunningElapsed = null)
    {
        public TimeSpan? CapturedAtRunningElapsed { get; } = capturedAtRunningElapsed;

        public bool CaptureBased => CapturedAtRunningElapsed.HasValue;

        public bool HasSeparated { get; set; }

        public bool Rearmed { get; set; }
    }

    private sealed class ParticipantState(PlayerId playerId, string displayName)
    {
        public PlayerId PlayerId { get; } = playerId;

        public string DisplayName { get; } = displayName;

        public PlayerRole Role { get; set; } = PlayerRole.Evader;

        public bool IsReady { get; set; }

        public TimeSpan CurrentEscape { get; set; }

        public TimeSpan BestValidEscape { get; set; }

        public TimeSpan LastCompletedEscape { get; set; }

        public TimeSpan TotalActiveEscape { get; set; }

        public TimeSpan HunterTime { get; set; }

        public TimeSpan CurrentHunterTenure { get; set; }

        public int CapturesMade { get; set; }

        public int CapturesSuffered { get; set; }

        public int CompletedAttempts { get; set; }

        public int InterruptedAttempts { get; set; }

        public bool HasActiveAttempt { get; set; }

        public bool ActiveAttemptAtFinish { get; set; }

        public void BeginAttempt()
        {
            CurrentEscape = TimeSpan.Zero;
            HasActiveAttempt = true;
            ActiveAttemptAtFinish = false;
        }

        public void CompleteAttempt()
        {
            if (!HasActiveAttempt)
            {
                return;
            }

            CompletedAttempts++;
            LastCompletedEscape = CurrentEscape;
            if (CurrentEscape > BestValidEscape)
            {
                BestValidEscape = CurrentEscape;
            }

            CurrentEscape = TimeSpan.Zero;
            HasActiveAttempt = false;
        }

        public void CloseAttemptAtFinish()
        {
            ActiveAttemptAtFinish = HasActiveAttempt;
            if (HasActiveAttempt && CurrentEscape > BestValidEscape)
            {
                BestValidEscape = CurrentEscape;
            }
            HasActiveAttempt = false;
        }

        public void ResetForRematch()
        {
            Role = PlayerRole.Evader;
            IsReady = false;
            CurrentEscape = TimeSpan.Zero;
            BestValidEscape = TimeSpan.Zero;
            LastCompletedEscape = TimeSpan.Zero;
            TotalActiveEscape = TimeSpan.Zero;
            HunterTime = TimeSpan.Zero;
            CurrentHunterTenure = TimeSpan.Zero;
            CapturesMade = 0;
            CapturesSuffered = 0;
            CompletedAttempts = 0;
            InterruptedAttempts = 0;
            HasActiveAttempt = false;
            ActiveAttemptAtFinish = false;
        }

        public PlayerStatisticsSnapshot ToSnapshot() => new(
            PlayerId,
            DisplayName,
            Role,
            IsReady,
            CurrentEscape,
            BestValidEscape,
            TotalActiveEscape,
            HunterTime,
            CapturesMade,
            CapturesSuffered,
            CompletedAttempts,
            InterruptedAttempts,
            HasActiveAttempt,
            ActiveAttemptAtFinish)
        {
            LastCompletedEscape = LastCompletedEscape,
        };
    }
}
