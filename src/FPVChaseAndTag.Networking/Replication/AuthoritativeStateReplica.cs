using FPVChaseAndTag.Core.Gameplay;
using FPVChaseAndTag.Networking.Protocol;

namespace FPVChaseAndTag.Networking.Replication;

public sealed class AuthoritativeStateReplica
{
    [Flags]
    private enum PauseResumePhase
    {
        None = 0,
        Countdown = 1,
        Running = 2,
    }

    private const int MaximumEventHistory = 256;
    private readonly HashSet<string> _eventIds = new(StringComparer.Ordinal);
    private readonly Queue<AuthoritativeEvent> _events = [];
    private readonly string _expectedMatchId;
    private readonly HashSet<string>? _expectedParticipants;
    private PauseResumePhase _pauseResumePhases;

    public AuthoritativeStateReplica(string expectedMatchId, IEnumerable<string>? expectedParticipants = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(expectedMatchId);
        _expectedMatchId = expectedMatchId;
        if (expectedParticipants is not null)
        {
            _expectedParticipants = expectedParticipants.ToHashSet(StringComparer.Ordinal);
            if (_expectedParticipants.Count is < 2 or > 8)
            {
                throw new ArgumentOutOfRangeException(nameof(expectedParticipants));
            }
        }
    }

    public AuthoritativeState? Current { get; private set; }

    public IReadOnlyList<AuthoritativeEvent> Events => _events.ToArray();

    public int CaptureCount { get; private set; }

    public int PauseCount { get; private set; }

    public bool TryApply(AuthoritativeState state, out string error)
    {
        ArgumentNullException.ThrowIfNull(state);
        error = string.Empty;
        if (!string.Equals(state.MatchId, _expectedMatchId, StringComparison.Ordinal))
        {
            error = "match identity mismatch";
            return false;
        }

        if (state.StateVersion == 0 || Current is not null && state.StateVersion <= Current.StateVersion)
        {
            error = "state version is duplicate or out of order";
            return false;
        }

        if (state.Players.Count is < 2 or > 8 ||
            !Enum.IsDefined(state.GameMode) ||
            state.Hunters is null || state.Hunters.Count > 8 ||
            state.Players.Select(player => player.PlayerId).Distinct(StringComparer.Ordinal).Count() != state.Players.Count ||
            state.Hunter is not null && state.Players.All(player => !string.Equals(player.PlayerId, state.Hunter, StringComparison.Ordinal)) ||
            !HasCoherentHunter(state) || !HasCoherentInfectionSeries(state))
        {
            error = "authoritative state is incoherent";
            return false;
        }

        if (_expectedParticipants is not null &&
            !_expectedParticipants.SetEquals(state.Players.Select(player => player.PlayerId)))
        {
            error = "authoritative participants do not match the private session";
            return false;
        }

        if (Current is { } current &&
            (!IsAllowedTransition(current.Phase, state.Phase, _pauseResumePhases) ||
             state.HostTimelineTimestampMicroseconds < current.HostTimelineTimestampMicroseconds ||
             !HasMonotonicRoundStatistics(current, state)))
        {
            error = "authoritative state transition is incoherent";
            return false;
        }

        if (state.LastEvent is { } receivedEvent &&
            (receivedEvent.Actor is not null && state.Players.All(player => player.PlayerId != receivedEvent.Actor) ||
             receivedEvent.Target is not null && state.Players.All(player => player.PlayerId != receivedEvent.Target)))
        {
            error = "authoritative event references an unknown participant";
            return false;
        }

        var beginsRematch = Current?.Phase == MatchPhase.Finished &&
            state.Phase is MatchPhase.Lobby or MatchPhase.Ready &&
            Current.InfectionSeries?.Status is not InfectionSeriesStatus.InProgress;
        if (beginsRematch)
        {
            _events.Clear();
            _eventIds.Clear();
            CaptureCount = 0;
            PauseCount = 0;
        }

        UpdatePauseResumePhases(Current?.Phase, state.Phase);
        Current = state;
        if (state.LastEvent is { } gameEvent && _eventIds.Add(gameEvent.EventId))
        {
            if (gameEvent.Kind == GameEventKind.Capture)
            {
                CaptureCount = checked(CaptureCount + Math.Max(1, gameEvent.CaptureCountDelta));
            }
            else if (gameEvent.Kind == GameEventKind.Paused)
            {
                PauseCount = checked(PauseCount + 1);
            }
            _events.Enqueue(gameEvent);
            while (_events.Count > MaximumEventHistory)
            {
                _eventIds.Remove(_events.Dequeue().EventId);
            }
        }

        return true;
    }

    private static bool HasCoherentHunter(AuthoritativeState state)
    {
        var hunters = state.Players
            .Where(player => player.Role == PlayerRole.Hunter)
            .Select(player => player.PlayerId)
            .OrderBy(player => player, StringComparer.Ordinal)
            .ToArray();
        var declared = state.Hunters.Count > 0
            ? state.Hunters.OrderBy(player => player, StringComparer.Ordinal).ToArray()
            : state.Hunter is null
                ? Array.Empty<string>()
                : [state.Hunter];
        return declared.Length == declared.Distinct(StringComparer.Ordinal).Count() &&
            declared.SequenceEqual(hunters) &&
            (state.GameMode != ChaseAndTagGameMode.Classic || hunters.Length <= 1) &&
            (hunters.Length == 0
                ? state.Hunter is null
                : string.Equals(hunters[0], state.Hunter, StringComparison.Ordinal));
    }

    private static bool HasCoherentInfectionSeries(AuthoritativeState state)
    {
        if (state.GameMode == ChaseAndTagGameMode.Classic)
        {
            return state.InfectionSeries is null;
        }
        if (state.InfectionSeries is not { } series)
        {
            return state.Phase is MatchPhase.Lobby or MatchPhase.Ready;
        }

        var playerIds = state.Players.Select(player => player.PlayerId).ToHashSet(StringComparer.Ordinal);
        if (!Enum.IsDefined(series.Status) ||
            series.HunterOrder is not { Count: >= 2 and <= 8 } order ||
            order.Count != playerIds.Count ||
            order.Distinct(StringComparer.Ordinal).Count() != order.Count ||
            order.Any(player => !playerIds.Contains(player)) ||
            series.TotalRounds < order.Count || series.TotalRounds > order.Count * 3 ||
            series.TotalRounds % order.Count != 0 ||
            series.CurrentRound is < 1 || series.CurrentRound > series.TotalRounds ||
            series.CompletedRounds is < 0 || series.CompletedRounds > series.TotalRounds ||
            series.IntermissionRemainingTicks is < 0 or > TimeSpan.TicksPerSecond * 30)
        {
            return false;
        }

        var initialHunter = order[(series.CurrentRound - 1) % order.Count];
        if (state.Players.Single(player => player.PlayerId == initialHunter).RoundEscapeTicks != 0 ||
            state.Players.Any(player => player.RoundEscapeTicks < 0 ||
                player.SeriesTotalEscapeTicks < player.RoundEscapeTicks))
        {
            return false;
        }

        return series.Status switch
        {
            InfectionSeriesStatus.Complete => state.Phase == MatchPhase.Finished &&
                series.CurrentRound == series.TotalRounds &&
                series.CompletedRounds == series.TotalRounds &&
                series.IntermissionRemainingTicks == 0 && !series.PreparingNextRound,
            InfectionSeriesStatus.Aborted => state.Phase == MatchPhase.Finished &&
                series.CompletedRounds < series.TotalRounds &&
                series.IntermissionRemainingTicks == 0 && !series.PreparingNextRound,
            InfectionSeriesStatus.InProgress when series.CompletedRounds == series.CurrentRound =>
                series.CurrentRound < series.TotalRounds &&
                state.Phase is MatchPhase.Finished or MatchPhase.Lobby or MatchPhase.Ready &&
                (!series.PreparingNextRound || series.IntermissionRemainingTicks == 0),
            InfectionSeriesStatus.InProgress when series.CompletedRounds == series.CurrentRound - 1 =>
                state.Phase != MatchPhase.Finished &&
                series.IntermissionRemainingTicks == 0 && !series.PreparingNextRound,
            _ => false,
        };
    }

    private static bool IsAllowedTransition(
        MatchPhase current,
        MatchPhase next,
        PauseResumePhase pauseResumePhases) => (current, next) switch
        {
            _ when current == next || next == MatchPhase.Finished => true,
            (MatchPhase.Paused, MatchPhase.Countdown) =>
                pauseResumePhases.HasFlag(PauseResumePhase.Countdown),
            (MatchPhase.Paused, MatchPhase.Running) =>
                pauseResumePhases.HasFlag(PauseResumePhase.Running),
            _ => (current, next) is
                (MatchPhase.Lobby, MatchPhase.Ready) or
                (MatchPhase.Ready, MatchPhase.Lobby) or
                (MatchPhase.Ready, MatchPhase.Countdown) or
                // A zero-duration authoritative countdown enters Running in
                // the same engine mutation, so no Countdown state exists to
                // replicate between these two phases.
                (MatchPhase.Ready, MatchPhase.Running) or
                // The host can consume enough synchronized telemetry to enter
                // Running and pause again between two replicated snapshots. It
                // can also pause directly during Countdown when telemetry becomes
                // unavailable. Both cases are observable as Countdown -> Paused.
                (MatchPhase.Countdown, MatchPhase.Paused) or
                (MatchPhase.Countdown, MatchPhase.Running) or
                (MatchPhase.Running, MatchPhase.Paused) or
                (MatchPhase.Finished, MatchPhase.Lobby) or
                (MatchPhase.Finished, MatchPhase.Ready),
        };

    private void UpdatePauseResumePhases(MatchPhase? current, MatchPhase next)
    {
        if (next != MatchPhase.Paused)
        {
            _pauseResumePhases = PauseResumePhase.None;
            return;
        }
        if (current == MatchPhase.Paused)
        {
            return;
        }

        _pauseResumePhases = current switch
        {
            // A Countdown snapshot followed by Paused may represent a direct
            // countdown pause or a coalesced Countdown -> Running -> Paused.
            MatchPhase.Countdown or null => PauseResumePhase.Countdown | PauseResumePhase.Running,
            MatchPhase.Running => PauseResumePhase.Running,
            _ => PauseResumePhase.None,
        };
    }

    private static bool HasMonotonicRoundStatistics(AuthoritativeState current, AuthoritativeState next)
    {
        if (current.Phase == MatchPhase.Finished && next.Phase is MatchPhase.Lobby or MatchPhase.Ready &&
            current.InfectionSeries?.Status is not InfectionSeriesStatus.InProgress)
        {
            return true;
        }

        if (!HasMonotonicInfectionSeries(current, next))
        {
            return false;
        }

        var preparesNextInfectionRound = current.InfectionSeries is { Status: InfectionSeriesStatus.InProgress } currentSeries &&
            currentSeries.CompletedRounds == currentSeries.CurrentRound &&
            current.Phase == MatchPhase.Finished && next.Phase is MatchPhase.Lobby or MatchPhase.Ready;
        if (preparesNextInfectionRound)
        {
            return true;
        }

        var previousPlayers = current.Players.ToDictionary(player => player.PlayerId, StringComparer.Ordinal);
        foreach (var player in next.Players)
        {
            if (!previousPlayers.TryGetValue(player.PlayerId, out var previous) ||
                player.BestValidEscapeTicks < previous.BestValidEscapeTicks ||
                player.HunterTimeTicks < previous.HunterTimeTicks ||
                player.TotalActiveEscapeTicks < previous.TotalActiveEscapeTicks ||
                player.CapturesMade < previous.CapturesMade ||
                player.CapturesSuffered < previous.CapturesSuffered ||
                player.CompletedAttempts < previous.CompletedAttempts ||
                player.InterruptedAttempts < previous.InterruptedAttempts)
            {
                return false;
            }
        }

        return current.Phase != MatchPhase.Countdown || next.Phase != MatchPhase.Countdown ||
            next.CountdownRemainingTicks <= current.CountdownRemainingTicks;
    }

    private static bool HasMonotonicInfectionSeries(AuthoritativeState current, AuthoritativeState next)
    {
        if (current.InfectionSeries is null)
        {
            return next.InfectionSeries is null ||
                next.InfectionSeries is
                {
                    Status: InfectionSeriesStatus.InProgress,
                    CurrentRound: 1,
                    CompletedRounds: 0,
                };
        }
        if (next.InfectionSeries is not { } nextSeries || current.InfectionSeries is not { } currentSeries)
        {
            return false;
        }
        if (!currentSeries.HunterOrder.SequenceEqual(nextSeries.HunterOrder, StringComparer.Ordinal) ||
            currentSeries.TotalRounds != nextSeries.TotalRounds ||
            nextSeries.CurrentRound < currentSeries.CurrentRound ||
            nextSeries.CurrentRound > currentSeries.CurrentRound + 1 ||
            nextSeries.CompletedRounds < currentSeries.CompletedRounds ||
            nextSeries.CompletedRounds > currentSeries.CompletedRounds + 1 ||
            currentSeries.Status != InfectionSeriesStatus.InProgress &&
                nextSeries.Status != currentSeries.Status)
        {
            return false;
        }

        var preparesSameRound = currentSeries.Status == InfectionSeriesStatus.InProgress &&
            currentSeries.CompletedRounds == currentSeries.CurrentRound &&
            current.Phase == MatchPhase.Finished &&
            next.Phase is MatchPhase.Lobby or MatchPhase.Ready &&
            nextSeries.CurrentRound == currentSeries.CurrentRound &&
            nextSeries.CompletedRounds == currentSeries.CompletedRounds &&
            nextSeries.PreparingNextRound &&
            nextSeries.IntermissionRemainingTicks == 0;
        var advancesRound = nextSeries.CurrentRound == currentSeries.CurrentRound + 1 &&
            nextSeries.CompletedRounds == currentSeries.CompletedRounds;
        var remainsInIntermission = currentSeries.CompletedRounds == currentSeries.CurrentRound &&
            nextSeries.CurrentRound == currentSeries.CurrentRound &&
            nextSeries.CompletedRounds == currentSeries.CompletedRounds;
        if (currentSeries.PreparingNextRound && remainsInIntermission && !nextSeries.PreparingNextRound ||
            remainsInIntermission && !nextSeries.PreparingNextRound &&
                nextSeries.IntermissionRemainingTicks > currentSeries.IntermissionRemainingTicks)
        {
            return false;
        }

        var previousPlayers = current.Players.ToDictionary(player => player.PlayerId, StringComparer.Ordinal);
        foreach (var player in next.Players)
        {
            if (!previousPlayers.TryGetValue(player.PlayerId, out var previous) ||
                player.SeriesTotalEscapeTicks < previous.SeriesTotalEscapeTicks ||
                (nextSeries.CurrentRound == currentSeries.CurrentRound && !preparesSameRound &&
                    player.RoundEscapeTicks < previous.RoundEscapeTicks) ||
                (preparesSameRound && player.RoundEscapeTicks != 0) ||
                ((preparesSameRound || remainsInIntermission) &&
                    player.SeriesTotalEscapeTicks != previous.SeriesTotalEscapeTicks) ||
                (advancesRound && player.SeriesTotalEscapeTicks - player.RoundEscapeTicks !=
                    previous.SeriesTotalEscapeTicks))
            {
                return false;
            }
        }

        return true;
    }
}
