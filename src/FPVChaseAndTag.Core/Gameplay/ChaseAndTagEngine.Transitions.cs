namespace FPVChaseAndTag.Core.Gameplay;

public sealed partial class ChaseAndTagEngine
{
    /// <summary>
    /// Updates lobby rules without rebuilding the match. Once countdown has
    /// started, the authoritative rules are immutable for the rest of the run.
    /// </summary>
    public bool UpdateRules(ChaseAndTagRules rules)
    {
        ArgumentNullException.ThrowIfNull(rules);
        EnsurePhase(MatchPhase.Lobby, MatchPhase.Ready);
        rules.Validate();
        if (rules.MaximumPlayers < _players.Count)
        {
            throw new InvalidOperationException("The configured player limit is below the current participant count.");
        }
        if (_rules == rules)
        {
            return false;
        }

        rules.ValidateParticipantOverrides(_players.Keys);
        _rules = NormalizeRules(rules);
        _countdownRemaining = rules.InitialCountdown;
        _stateVersion++;
        return true;
    }

    public void AddPlayer(PlayerId playerId, string displayName)
    {
        EnsurePhase(MatchPhase.Lobby, MatchPhase.Ready);
        ArgumentException.ThrowIfNullOrWhiteSpace(displayName);
        if (displayName.Length > 64 || displayName.Any(char.IsControl))
        {
            throw new ArgumentOutOfRangeException(nameof(displayName));
        }

        if (_players.Count >= _rules.MaximumPlayers)
        {
            throw new InvalidOperationException("The configured player limit has been reached.");
        }

        if (!_players.TryAdd(playerId, new ParticipantState(playerId, displayName)))
        {
            throw new InvalidOperationException($"Player '{playerId}' already exists.");
        }

        Phase = MatchPhase.Lobby;
        Emit(GameEventKind.PlayerJoined, _clock.GetTimestamp(), playerId, null, "player joined");
    }

    public void SetReady(PlayerId playerId, bool ready)
    {
        EnsurePhase(MatchPhase.Lobby, MatchPhase.Ready);
        var player = GetPlayer(playerId);
        if (player.IsReady == ready)
        {
            return;
        }

        player.IsReady = ready;
        Phase = _players.Count >= 2 && _players.Values.All(value => value.IsReady)
            ? MatchPhase.Ready
            : MatchPhase.Lobby;
        Emit(GameEventKind.ReadyChanged, _clock.GetTimestamp(), playerId, null, ready ? "ready" : "not ready");
    }

    public void Start(PlayerId initialHunter)
    {
        EnsurePhase(MatchPhase.Ready);
        if (_players.Count < 2)
        {
            throw new InvalidOperationException("At least two players are required.");
        }

        if (_players.Values.Any(player => !player.IsReady))
        {
            throw new InvalidOperationException("Every player must be ready.");
        }

        _ = GetPlayer(initialHunter);
        _rules.ValidateParticipantOverrides(_players.Keys);
        if (_latestPositions is null)
        {
            throw new InvalidOperationException("A complete valid telemetry frame is required: no frame received");
        }

        if (!TryValidateFrame(_latestPositions, out _, out var error))
        {
            throw new InvalidOperationException($"A complete valid telemetry frame is required: {error}");
        }

        foreach (var player in _players.Values)
        {
            player.Role = player.PlayerId == initialHunter ? PlayerRole.Hunter : PlayerRole.Evader;
            player.CurrentHunterTenure = TimeSpan.Zero;
        }

        var now = _clock.GetTimestamp();
        _lastPositions = CloneFrame(_latestPositions);
        InitializeCaptureGates(_lastPositions);
        _lastFrameTimestamp = now;
        _hasFrameTimestamp = true;
        _countdownRemaining = _rules.InitialCountdown;
        if (_countdownRemaining > TimeSpan.Zero)
        {
            Phase = MatchPhase.Countdown;
            Emit(GameEventKind.CountdownStarted, now, initialHunter, null, "countdown started");
        }
        else
        {
            BeginRunning(now);
        }
    }

    public void Pause()
    {
        if (Phase is not (MatchPhase.Countdown or MatchPhase.Running))
        {
            throw new InvalidOperationException("Only an active match can be paused.");
        }

        PauseInternal(PauseReason.Manual, _clock.GetTimestamp(), "manual pause");
    }

    public void Resume()
    {
        EnsurePhase(MatchPhase.Paused);
        if (_latestPositions is null)
        {
            throw new InvalidOperationException("Cannot resume without a complete valid frame: no frame received");
        }

        if (!TryValidateFrame(_latestPositions, out _, out var error))
        {
            throw new InvalidOperationException($"Cannot resume without a complete valid frame: {error}");
        }

        Phase = _phaseBeforePause;
        _pauseReason = PauseReason.None;
        var now = _clock.GetTimestamp();
        _lastPositions = CloneFrame(_latestPositions);
        _lastFrameTimestamp = now;
        _hasFrameTimestamp = true;
        if (Phase == MatchPhase.Running)
        {
            foreach (var player in _players.Values.Where(player => player.Role == PlayerRole.Evader && !player.HasActiveAttempt))
            {
                player.BeginAttempt();
            }
        }

        Emit(GameEventKind.Resumed, now, null, null, "telemetry baseline re-established");
    }

    public void HostLeft()
    {
        if (Phase == MatchPhase.Finished)
        {
            return;
        }

        FinishInternal(MatchFinishReason.HostLeft, _clock.GetTimestamp(), $"host {_hostPlayerId} left");
    }

    public void ParticipantAbandoned(PlayerId playerId)
    {
        var participant = GetPlayer(playerId);
        if (Phase == MatchPhase.Finished)
        {
            return;
        }

        if (playerId == _hostPlayerId)
        {
            HostLeft();
            return;
        }

        var now = _clock.GetTimestamp();
        if (participant.Role == PlayerRole.Evader && participant.HasActiveAttempt)
        {
            InterruptAttempt(participant, now, "participant abandoned");
        }

        Emit(GameEventKind.ParticipantAbandoned, now, playerId, null, "participant abandoned");
        FinishInternal(MatchFinishReason.ParticipantAbandoned, now, $"participant {playerId} abandoned");
    }

    public void Finish()
    {
        if (Phase == MatchPhase.Finished)
        {
            return;
        }

        FinishInternal(MatchFinishReason.Manual, _clock.GetTimestamp(), "manual finish");
    }

    private void ProcessCountdownFrame(
        Dictionary<PlayerId, PlayerPositionUpdate> frame,
        long now,
        TimeSpan elapsed)
    {
        if (elapsed < _countdownRemaining)
        {
            _countdownRemaining -= elapsed;
            UpdateProtections(now, frame);
            return;
        }

        var countdownDuration = _countdownRemaining;
        var fraction = elapsed == TimeSpan.Zero ? 1d : countdownDuration / elapsed;
        var runningStartTimestamp = InterpolateTimestamp(_lastFrameTimestamp, now, fraction);
        var runningStartPositions = InterpolateFrame(_lastPositions!, frame, (float)fraction);
        UpdateProtections(runningStartTimestamp, runningStartPositions);
        _countdownRemaining = TimeSpan.Zero;
        BeginRunning(runningStartTimestamp);

        var runningDuration = elapsed - countdownDuration;
        if (runningDuration > TimeSpan.Zero)
        {
            ProcessRunningInterval(runningStartTimestamp, runningStartPositions, now, frame, runningDuration);
        }
    }

    private void HandleInvalidFrame(
        Dictionary<PlayerId, PlayerPositionUpdate> frame,
        PauseReason reason,
        long timestamp)
    {
        DisarmCapturePairs();
        var detail = reason == PauseReason.TelemetryBoundary
            ? string.Join(",", frame.Values
                .Where(update => update.Boundary != PositionBoundary.None)
                .OrderBy(update => update.PlayerId.Value, StringComparer.Ordinal)
                .Select(update => $"{update.PlayerId}:{update.Boundary}"))
            : reason.ToString();
        // A reliable outage can pause play before its trajectory boundary
        // arrives. Interrupt each still-active attempt once, even then.
        var activePhase = Phase == MatchPhase.Paused ? _phaseBeforePause : Phase;
        if (activePhase == MatchPhase.Running && reason is PauseReason.TelemetryBoundary or PauseReason.MapMismatch)
        {
            var affected = frame.Values.Where(update => update.Boundary != PositionBoundary.None).ToArray();
            var hunterAffected = affected.Any(update => GetPlayer(update.PlayerId).Role == PlayerRole.Hunter);
            var playersToInterrupt = reason == PauseReason.MapMismatch || hunterAffected
                ? _players.Values.Where(player => player.Role == PlayerRole.Evader)
                : affected.Select(update => GetPlayer(update.PlayerId)).Where(player => player.Role == PlayerRole.Evader);
            foreach (var player in playersToInterrupt.DistinctBy(player => player.PlayerId))
            {
                InterruptAttempt(player, timestamp, detail);
            }
        }

        PauseInternal(reason, timestamp, detail);
    }

    private void PauseInternal(PauseReason reason, long timestamp, string detail)
    {
        if (Phase == MatchPhase.Paused)
        {
            return;
        }

        _phaseBeforePause = Phase;
        Phase = MatchPhase.Paused;
        _pauseReason = reason;
        Emit(GameEventKind.Paused, timestamp, null, null, detail);
    }

    private void BeginRunning(long timestamp)
    {
        Phase = MatchPhase.Running;
        foreach (var player in _players.Values.Where(player => player.Role == PlayerRole.Evader))
        {
            player.BeginAttempt();
        }

        Emit(GameEventKind.MatchStarted, timestamp, null, null, "running");
    }

    private void FinishInternal(
        MatchFinishReason reason,
        long timestamp,
        string detail,
        bool emitEvent = true)
    {
        foreach (var player in _players.Values)
        {
            player.CloseAttemptAtFinish();
        }

        Phase = MatchPhase.Finished;
        _finishReason = reason;
        _pauseReason = PauseReason.None;
        if (emitEvent)
        {
            Emit(GameEventKind.Finished, timestamp, null, null, detail);
        }
    }
}
