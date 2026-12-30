namespace FPVChaseAndTag.Core.Gameplay;

public sealed partial class ChaseAndTagEngine
{
    /// <summary>
    /// Returns a completed match to a clean lobby while preserving the match
    /// identity and the monotonic state/event sequences used by replicas.
    /// Participants must explicitly ready again before another round starts.
    /// </summary>
    public void ResetForRematch()
    {
        EnsurePhase(MatchPhase.Finished);

        foreach (var player in _players.Values)
        {
            player.ResetForRematch();
        }

        _protections.Clear();
        _events.Clear();
        _lastPositions = null;
        _latestPositions = null;
        _phaseBeforePause = MatchPhase.Lobby;
        _lastFrameTimestamp = 0;
        _hasFrameTimestamp = false;
        _countdownRemaining = _rules.InitialCountdown;
        _runningElapsed = TimeSpan.Zero;
        _pauseReason = PauseReason.None;
        _finishReason = MatchFinishReason.None;
        _mapId = null;
        _captureEventCount = 0;
        _pauseEventCount = 0;
        _spatialJumpInterruptionCount = 0;
        Phase = MatchPhase.Lobby;
        _stateVersion++;
    }
}
