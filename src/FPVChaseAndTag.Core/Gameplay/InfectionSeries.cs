namespace FPVChaseAndTag.Core.Gameplay;

public enum InfectionSeriesStatus
{
    InProgress = 0,
    Complete,
    Aborted,
}

public sealed record InfectionSeriesPlayerSnapshot(
    PlayerId PlayerId,
    TimeSpan RoundEscape,
    TimeSpan SeriesTotalEscape);

public sealed record InfectionSeriesSnapshot(
    IReadOnlyList<PlayerId> HunterOrder,
    int CurrentRound,
    int CompletedRounds,
    int TotalRounds,
    InfectionSeriesStatus Status,
    TimeSpan IntermissionRemaining,
    bool PreparingNextRound,
    IReadOnlyList<InfectionSeriesPlayerSnapshot> Players)
{
    public bool IsBetweenRounds =>
        Status == InfectionSeriesStatus.InProgress && CompletedRounds == CurrentRound;

    public PlayerId InitialHunter => HunterOrder[(CurrentRound - 1) % HunterOrder.Count];
}

/// <summary>
/// Bounded, history-free score accumulator for an Infection series. The host
/// owns all mutations; callers provide one immutable hunter permutation and
/// reuse it for every rotation.
/// </summary>
public sealed class InfectionSeries
{
    private readonly PlayerId[] _hunterOrder;
    private readonly Dictionary<PlayerId, TimeSpan> _committedTotals;
    private readonly Dictionary<PlayerId, TimeSpan> _roundScores;
    private bool _roundCommitted;

    public InfectionSeries(IReadOnlyList<PlayerId> hunterOrder, int rotationCount)
    {
        ArgumentNullException.ThrowIfNull(hunterOrder);
        if (hunterOrder.Count is < 2 or > 8 ||
            hunterOrder.Distinct().Count() != hunterOrder.Count)
        {
            throw new ArgumentException(
                "The Infection hunter order must contain two to eight unique players.",
                nameof(hunterOrder));
        }
        if (rotationCount is < 1 or > 3)
        {
            throw new ArgumentOutOfRangeException(nameof(rotationCount));
        }

        _hunterOrder = hunterOrder.ToArray();
        _committedTotals = _hunterOrder.ToDictionary(player => player, _ => TimeSpan.Zero);
        _roundScores = _hunterOrder.ToDictionary(player => player, _ => TimeSpan.Zero);
        TotalRounds = checked(_hunterOrder.Length * rotationCount);
    }

    public int CurrentRound { get; private set; } = 1;

    public int CompletedRounds { get; private set; }

    public int TotalRounds { get; }

    public InfectionSeriesStatus Status { get; private set; } = InfectionSeriesStatus.InProgress;

    public bool IsBetweenRounds =>
        Status == InfectionSeriesStatus.InProgress && _roundCommitted;

    public PlayerId CurrentInitialHunter =>
        _hunterOrder[(CurrentRound - 1) % _hunterOrder.Length];

    public PlayerId NextInitialHunter
    {
        get
        {
            if (!IsBetweenRounds || CompletedRounds >= TotalRounds)
            {
                throw new InvalidOperationException("The series has no pending Infection round.");
            }
            return _hunterOrder[CurrentRound % _hunterOrder.Length];
        }
    }

    public void ObserveRound(MatchSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        EnsureActiveRound(snapshot);
        if (_roundCommitted)
        {
            return;
        }

        var maximum = snapshot.Rules.MatchDuration ??
            throw new InvalidOperationException("Infection rounds require a finite duration.");
        foreach (var player in snapshot.Players)
        {
            var score = player.TotalActiveEscape;
            if (score < _roundScores[player.PlayerId] || score < TimeSpan.Zero || score > maximum)
            {
                throw new InvalidOperationException("The Infection round score is incoherent.");
            }
            _roundScores[player.PlayerId] = score;
        }

        if (_roundScores[CurrentInitialHunter] != TimeSpan.Zero)
        {
            throw new InvalidOperationException("The initial hunter cannot earn escape time in its round.");
        }
    }

    public void CompleteRound(MatchSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        if (_roundCommitted)
        {
            return;
        }
        if (snapshot.Phase != MatchPhase.Finished ||
            snapshot.FinishReason is not (MatchFinishReason.AllPlayersInfected or MatchFinishReason.TimeLimit))
        {
            throw new InvalidOperationException("Only a normally completed Infection round can be committed.");
        }

        ObserveRound(snapshot);
        foreach (var player in _hunterOrder)
        {
            _committedTotals[player] = Add(_committedTotals[player], _roundScores[player]);
        }
        _roundCommitted = true;
        CompletedRounds = checked(CompletedRounds + 1);
        if (CompletedRounds == TotalRounds)
        {
            Status = InfectionSeriesStatus.Complete;
        }
    }

    public void BeginNextRound()
    {
        if (!IsBetweenRounds || CompletedRounds >= TotalRounds)
        {
            throw new InvalidOperationException("The Infection series cannot advance to another round.");
        }

        CurrentRound = checked(CurrentRound + 1);
        foreach (var player in _hunterOrder)
        {
            _roundScores[player] = TimeSpan.Zero;
        }
        _roundCommitted = false;
    }

    public void Abort()
    {
        if (Status == InfectionSeriesStatus.Complete)
        {
            return;
        }
        Status = InfectionSeriesStatus.Aborted;
        _roundCommitted = false;
    }

    public InfectionSeriesSnapshot GetSnapshot(
        TimeSpan intermissionRemaining = default,
        bool preparingNextRound = false)
    {
        if (intermissionRemaining < TimeSpan.Zero || intermissionRemaining > TimeSpan.FromSeconds(30))
        {
            throw new ArgumentOutOfRangeException(nameof(intermissionRemaining));
        }
        if (preparingNextRound && !IsBetweenRounds)
        {
            throw new InvalidOperationException("Only an intermission can prepare another Infection round.");
        }

        var includeActiveRound = Status == InfectionSeriesStatus.InProgress && !_roundCommitted;
        // The engine has already reset its per-round statistics while the
        // authoritative session prepares the next round. Project the same
        // zeroed round here without committing or discarding the completed
        // score: the committed series total remains the source of truth.
        var projectedRoundScores = preparingNextRound
            ? _hunterOrder.ToDictionary(player => player, _ => TimeSpan.Zero)
            : _roundScores;
        var players = _hunterOrder.Select(player => new InfectionSeriesPlayerSnapshot(
            player,
            projectedRoundScores[player],
            includeActiveRound
                ? Add(_committedTotals[player], _roundScores[player])
                : _committedTotals[player])).ToArray();
        return new InfectionSeriesSnapshot(
            Array.AsReadOnly(_hunterOrder.ToArray()),
            CurrentRound,
            CompletedRounds,
            TotalRounds,
            Status,
            intermissionRemaining,
            preparingNextRound,
            players);
    }

    private void EnsureActiveRound(MatchSnapshot snapshot)
    {
        if (Status != InfectionSeriesStatus.InProgress ||
            snapshot.Rules.GameMode != ChaseAndTagGameMode.Infection ||
            snapshot.Players.Count != _hunterOrder.Length ||
            !snapshot.Players.Select(player => player.PlayerId).ToHashSet().SetEquals(_hunterOrder))
        {
            throw new InvalidOperationException("The snapshot does not belong to the active Infection series.");
        }
    }

    private static TimeSpan Add(TimeSpan left, TimeSpan right) =>
        TimeSpan.FromTicks(checked(left.Ticks + right.Ticks));
}
