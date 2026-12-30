namespace FPVChaseAndTag.Core.Gameplay;

public sealed partial class ChaseAndTagEngine
{
    public MatchSnapshot GetSnapshot()
    {
        var players = _players.Values
            .OrderBy(player => player.PlayerId.Value, StringComparer.Ordinal)
            .Select(player => player.ToSnapshot())
            .ToArray();
        var ranking = players
            .OrderByDescending(player => player.TotalActiveEscape)
            .ThenBy(player => player.PlayerId.Value, StringComparer.Ordinal)
            .ToArray();
        var hunters = _players.Values
            .Where(player => player.Role == PlayerRole.Hunter)
            .Select(player => player.PlayerId)
            .OrderBy(player => player.Value, StringComparer.Ordinal)
            .ToArray();
        PlayerId? hunter = hunters.Length == 0 ? null : hunters[0];
        TimeSpan? remaining = _rules.MatchDuration is { } duration
            ? TimeSpan.FromTicks(Math.Max(0, (duration - _runningElapsed).Ticks))
            : null;

        return new MatchSnapshot(
            _matchId,
            _rules,
            Phase,
            _stateVersion,
            hunter,
            _countdownRemaining,
            _runningElapsed,
            remaining,
            _pauseReason,
            _finishReason,
            _mapId,
            players,
            ranking)
        {
            Hunters = hunters,
        };
    }
}
