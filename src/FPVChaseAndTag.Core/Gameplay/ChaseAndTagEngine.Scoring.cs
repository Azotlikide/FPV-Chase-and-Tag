namespace FPVChaseAndTag.Core.Gameplay;

public sealed partial class ChaseAndTagEngine
{
    // The public rules cap a lobby at eight participants. A squared bound is
    // deliberately generous enough for same-timestamp chains across distinct
    // pairs while preventing hostile or incoherent geometry from spinning a
    // telemetry submission forever.
    private const int MaximumCaptureBatchesPerInterval = 8 * 8;

    private void ProcessRunningInterval(
        long startTimestamp,
        Dictionary<PlayerId, PlayerPositionUpdate> start,
        long endTimestamp,
        Dictionary<PlayerId, PlayerPositionUpdate> end,
        TimeSpan elapsed)
    {
        var allowed = elapsed;
        if (_rules.MatchDuration is { } duration)
        {
            var durationRemaining = duration - _runningElapsed;
            if (durationRemaining <= TimeSpan.Zero)
            {
                FinishInternal(MatchFinishReason.TimeLimit, startTimestamp, "time limit reached");
                return;
            }

            if (allowed > durationRemaining)
            {
                allowed = durationRemaining;
            }
        }

        var processingEndTimestamp = endTimestamp;
        var processingEnd = end;
        if (allowed < elapsed)
        {
            var allowedFraction = allowed / elapsed;
            processingEndTimestamp = InterpolateTimestamp(
                startTimestamp,
                endTimestamp,
                allowedFraction);
            processingEnd = InterpolateFrame(start, end, (float)allowedFraction);
        }

        var segmentStartTimestamp = startTimestamp;
        var segmentStart = start;
        var remaining = allowed;
        var appliedCaptureBatches = 0;
        while (remaining > TimeSpan.Zero && Phase == MatchPhase.Running)
        {
            // A protection may have completed its cooldown and separation at
            // an earlier exact contact boundary in this same host interval.
            UpdateProtections(segmentStartTimestamp, segmentStart);

            var captures = FindCaptures(
                segmentStartTimestamp,
                segmentStart,
                processingEndTimestamp,
                processingEnd,
                remaining,
                out var timingAmbiguous);
            if (timingAmbiguous)
            {
                // The already-closed segments are authoritative. The complete
                // unresolved remainder is excluded so neither role receives a
                // score advantage from unproved contact ordering.
                PauseInternal(
                    PauseReason.TelemetryUnavailable,
                    processingEndTimestamp,
                    "capture timing uncertainty");
                return;
            }
            if (captures.Length == 0)
            {
                Accrue(remaining);
                remaining = TimeSpan.Zero;
                break;
            }
            if (appliedCaptureBatches >= MaximumCaptureBatchesPerInterval)
            {
                PauseInternal(
                    PauseReason.TelemetryUnavailable,
                    captures[0].Timestamp,
                    "capture transition limit reached");
                return;
            }

            var candidate = captures[0];
            var beforeCapture = Scale(remaining, candidate.Fraction);
            var contactPositions = InterpolateFrame(
                segmentStart,
                processingEnd,
                (float)candidate.Fraction);
            Accrue(beforeCapture);
            remaining -= beforeCapture;
            ApplyCaptures(captures, contactPositions);
            appliedCaptureBatches++;
            if (Phase == MatchPhase.Finished)
            {
                return;
            }
            if (_synchronizeRoleTransitions)
            {
                BeginRoleTransition();
                return;
            }

            // A zero-duration batch still makes bounded state progress: every
            // accepted pair is protected and every captured evader changes
            // role. The batch limit above is the final safety net.
            segmentStartTimestamp = candidate.Timestamp;
            segmentStart = contactPositions;
        }

        if (allowed < elapsed ||
            (_rules.MatchDuration is { } limit && _runningElapsed >= limit))
        {
            FinishInternal(
                MatchFinishReason.TimeLimit,
                processingEndTimestamp,
                "time limit reached");
            return;
        }

        UpdateProtections(processingEndTimestamp, processingEnd);
    }

    private void BeginRoleTransition()
    {
        _phaseBeforePause = MatchPhase.Running;
        Phase = MatchPhase.Paused;
        _pauseReason = PauseReason.RoleTransition;

        // Capture and the post-capture roles form one authoritative state.
        // Deliberately do not emit a Paused event: the capture must remain the
        // state's final event so protocol V5 can bind its exact schedule to it.
    }

    private void Accrue(TimeSpan elapsed)
    {
        if (elapsed <= TimeSpan.Zero || Phase != MatchPhase.Running)
        {
            return;
        }

        _runningElapsed += elapsed;
        foreach (var hunter in _players.Values.Where(player => player.Role == PlayerRole.Hunter))
        {
            hunter.HunterTime += elapsed;
            hunter.CurrentHunterTenure += elapsed;
        }
        foreach (var evader in _players.Values.Where(player => player.Role == PlayerRole.Evader))
        {
            if (evader.HasActiveAttempt)
            {
                evader.CurrentEscape += elapsed;
                evader.TotalActiveEscape += elapsed;
            }
        }
    }

    private void InterruptAttempt(ParticipantState player, long timestamp, string detail)
    {
        if (!player.HasActiveAttempt)
        {
            return;
        }

        player.InterruptedAttempts++;
        player.HasActiveAttempt = false;
        player.CurrentEscape = TimeSpan.Zero;
        Emit(GameEventKind.AttemptInterrupted, timestamp, player.PlayerId, null, detail);
    }
}
