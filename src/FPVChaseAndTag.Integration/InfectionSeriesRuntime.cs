using System.Security.Cryptography;
using FPVChaseAndTag.Core.Gameplay;

namespace FPVChaseAndTag.Integration;

public interface IInfectionHunterOrderSelector
{
    IReadOnlyList<string> SelectOrder(IReadOnlyList<string> participantIds);
}

public sealed class CryptographicInfectionHunterOrderSelector : IInfectionHunterOrderSelector
{
    public IReadOnlyList<string> SelectOrder(IReadOnlyList<string> participantIds)
    {
        ValidateRoster(participantIds);
        var order = participantIds.ToArray();
        for (var index = order.Length - 1; index > 0; index--)
        {
            var selected = RandomNumberGenerator.GetInt32(index + 1);
            (order[index], order[selected]) = (order[selected], order[index]);
        }
        return order;
    }

    internal static void ValidateRoster(IReadOnlyList<string> participantIds)
    {
        ArgumentNullException.ThrowIfNull(participantIds);
        if (participantIds.Count is < 2 or > 8 ||
            participantIds.Any(string.IsNullOrWhiteSpace) ||
            participantIds.Distinct(StringComparer.Ordinal).Count() != participantIds.Count)
        {
            throw new ArgumentException("The Infection hunter-order candidates are invalid.", nameof(participantIds));
        }
    }
}

internal sealed class InfectionSeriesRuntime
{
    private readonly TimeSpan _intermissionDuration;
    private readonly InfectionSeries _series;
    private long? _intermissionDeadlineMicroseconds;
    private bool _preparingNextRound;

    public InfectionSeriesRuntime(
        ChaseAndTagRules rules,
        IReadOnlyList<string> stableRoster,
        string initialHunterId,
        int intermissionSeconds,
        IInfectionHunterOrderSelector orderSelector)
    {
        ArgumentNullException.ThrowIfNull(rules);
        ArgumentNullException.ThrowIfNull(orderSelector);
        rules.Validate();
        if (rules.GameMode != ChaseAndTagGameMode.Infection)
        {
            throw new ArgumentException("An Infection series requires Infection rules.", nameof(rules));
        }
        if (intermissionSeconds is < 5 or > 30)
        {
            throw new ArgumentOutOfRangeException(nameof(intermissionSeconds));
        }

        CryptographicInfectionHunterOrderSelector.ValidateRoster(stableRoster);
        var order = BuildOrder(stableRoster, initialHunterId, orderSelector);
        _series = new InfectionSeries(order, rules.InfectionRotationCount);
        _intermissionDuration = TimeSpan.FromSeconds(intermissionSeconds);
    }

    public bool IsBetweenRounds => _series.IsBetweenRounds;

    public bool IsTerminal => _series.Status is InfectionSeriesStatus.Complete or InfectionSeriesStatus.Aborted;

    public bool AutomaticStartRequested => _preparingNextRound;

    public PlayerId CurrentInitialHunter => _series.CurrentInitialHunter;

    public void Observe(MatchSnapshot snapshot, long hostNowMicroseconds)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        ArgumentOutOfRangeException.ThrowIfNegative(hostNowMicroseconds);
        if (_series.Status != InfectionSeriesStatus.InProgress || _series.IsBetweenRounds)
        {
            return;
        }
        if (snapshot.Phase != MatchPhase.Finished)
        {
            _series.ObserveRound(snapshot);
            return;
        }

        if (snapshot.FinishReason is MatchFinishReason.AllPlayersInfected or MatchFinishReason.TimeLimit)
        {
            _series.CompleteRound(snapshot);
            if (_series.Status == InfectionSeriesStatus.InProgress)
            {
                _intermissionDeadlineMicroseconds = SaturatingAdd(
                    hostNowMicroseconds,
                    checked(_intermissionDuration.Ticks / 10));
            }
        }
        else
        {
            _series.Abort();
            _intermissionDeadlineMicroseconds = null;
            _preparingNextRound = false;
        }
    }

    public bool ShouldPrepareNextRound(long hostNowMicroseconds)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(hostNowMicroseconds);
        return _series.IsBetweenRounds && !_preparingNextRound &&
            _intermissionDeadlineMicroseconds is { } deadline && hostNowMicroseconds >= deadline;
    }

    public void MarkPreparingNextRound()
    {
        if (!_series.IsBetweenRounds)
        {
            throw new InvalidOperationException("The Infection series is not between rounds.");
        }
        _preparingNextRound = true;
    }

    public PlayerId BeginNextRound()
    {
        if (!_preparingNextRound)
        {
            throw new InvalidOperationException("The next Infection round is not prepared.");
        }
        _series.BeginNextRound();
        _intermissionDeadlineMicroseconds = null;
        _preparingNextRound = false;
        return _series.CurrentInitialHunter;
    }

    public void Abort()
    {
        _series.Abort();
        _intermissionDeadlineMicroseconds = null;
        _preparingNextRound = false;
    }

    public InfectionSeriesSnapshot GetSnapshot(long hostNowMicroseconds)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(hostNowMicroseconds);
        var remaining = _intermissionDeadlineMicroseconds is { } deadline && !_preparingNextRound
            ? TimeSpan.FromTicks(Math.Max(0, deadline - hostNowMicroseconds) * 10)
            : TimeSpan.Zero;
        return _series.GetSnapshot(remaining, _preparingNextRound);
    }

    private static PlayerId[] BuildOrder(
        IReadOnlyList<string> stableRoster,
        string initialHunterId,
        IInfectionHunterOrderSelector orderSelector)
    {
        if (string.Equals(initialHunterId, PrivateMatchOptions.RandomHunterId, StringComparison.Ordinal))
        {
            var random = orderSelector.SelectOrder(stableRoster);
            CryptographicInfectionHunterOrderSelector.ValidateRoster(random);
            if (!random.ToHashSet(StringComparer.Ordinal).SetEquals(stableRoster))
            {
                throw new InvalidOperationException("The random Infection hunter order is not a roster permutation.");
            }
            return random.Select(id => new PlayerId(id)).ToArray();
        }

        var first = stableRoster.IndexOf(initialHunterId);
        if (first < 0)
        {
            throw new InvalidOperationException("The first Infection hunter is not in the roster.");
        }
        return Enumerable.Range(0, stableRoster.Count)
            .Select(offset => new PlayerId(stableRoster[(first + offset) % stableRoster.Count]))
            .ToArray();
    }

    private static long SaturatingAdd(long value, long increment) =>
        increment > 0 && value > long.MaxValue - increment ? long.MaxValue : value + increment;
}

internal static class InfectionSeriesRosterExtensions
{
    public static int IndexOf(this IReadOnlyList<string> values, string value)
    {
        for (var index = 0; index < values.Count; index++)
        {
            if (string.Equals(values[index], value, StringComparison.Ordinal))
            {
                return index;
            }
        }
        return -1;
    }
}
