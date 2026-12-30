using System.Numerics;

namespace FPVChaseAndTag.Core.Gameplay;

public sealed partial class ChaseAndTagEngine
{
    /// <summary>
    /// A reliable outage can advance the pause timestamp beyond a still
    /// buffered discontinuity. Use only its negative evidence at the current
    /// pause instant. Stale positions can never become a resume baseline.
    /// </summary>
    public void ObservePausedDiscontinuity(IEnumerable<PlayerPositionUpdate> updates)
    {
        ArgumentNullException.ThrowIfNull(updates);
        EnsurePhase(MatchPhase.Paused);
        var frame = BuildFrame(updates);
        if (TryValidateFrame(frame, out var reason, out _))
        {
            return;
        }

        _lastPositions = null;
        _latestPositions = null;
        HandleInvalidFrame(frame, reason, _clock.GetTimestamp());
    }

    public void SubmitFrame(IEnumerable<PlayerPositionUpdate> updates)
    {
        ArgumentNullException.ThrowIfNull(updates);
        if (Phase == MatchPhase.Finished)
        {
            throw new InvalidOperationException("A finished match cannot accept telemetry.");
        }

        var frame = BuildFrame(updates);
        var now = _clock.GetTimestamp();
        if (_hasFrameTimestamp && now <= _lastFrameTimestamp)
        {
            throw new InvalidOperationException("Telemetry frames must advance the host monotonic clock.");
        }

        var versionBefore = _stateVersion;
        _latestPositions = CloneFrame(frame);
        var valid = TryValidateFrame(frame, out var reason, out _);
        if (!valid)
        {
            if (Phase is MatchPhase.Countdown or MatchPhase.Running or MatchPhase.Paused)
            {
                HandleInvalidFrame(frame, reason, now);
            }

            _lastPositions = null;
            StoreFrameTimestamp(now);
            TouchIfUnchanged(versionBefore);
            return;
        }

        _mapId = frame.Values.First().MapId;
        if (Phase == MatchPhase.Paused)
        {
            _lastPositions = CloneFrame(frame);
            StoreFrameTimestamp(now);
            TouchIfUnchanged(versionBefore);
            return;
        }

        if (Phase is MatchPhase.Lobby or MatchPhase.Ready || _lastPositions is null || !_hasFrameTimestamp)
        {
            _lastPositions = CloneFrame(frame);
            StoreFrameTimestamp(now);
            TouchIfUnchanged(versionBefore);
            return;
        }

        var elapsed = _clock.GetElapsedTime(_lastFrameTimestamp, now);
        if (elapsed <= TimeSpan.Zero)
        {
            throw new InvalidOperationException("Host monotonic elapsed time must be positive.");
        }

        if (Phase == MatchPhase.Countdown)
        {
            ProcessCountdownFrame(frame, now, elapsed);
        }
        else if (Phase == MatchPhase.Running)
        {
            ProcessRunningInterval(_lastFrameTimestamp, _lastPositions, now, frame, elapsed);
        }

        _lastPositions = CloneFrame(frame);
        StoreFrameTimestamp(now);
        TouchIfUnchanged(versionBefore);
    }

    private bool TryValidateFrame(
        Dictionary<PlayerId, PlayerPositionUpdate> frame,
        out PauseReason reason,
        out string error)
    {
        if (frame.Count != _players.Count || _players.Keys.Any(playerId => !frame.ContainsKey(playerId)))
        {
            reason = PauseReason.TelemetryUnavailable;
            error = "one position per participant is required";
            return false;
        }

        if (frame.Values.Any(update => update.Boundary != PositionBoundary.None))
        {
            reason = PauseReason.TelemetryBoundary;
            error = "a trajectory boundary was reported";
            return false;
        }

        if (frame.Values.Any(update =>
                !update.IsValid ||
                !update.HasFinitePosition ||
                MathF.Abs(update.PositionMeters.X) > MaximumCoordinateMagnitudeMeters ||
                MathF.Abs(update.PositionMeters.Y) > MaximumCoordinateMagnitudeMeters ||
                MathF.Abs(update.PositionMeters.Z) > MaximumCoordinateMagnitudeMeters ||
                string.IsNullOrWhiteSpace(update.MapId)))
        {
            reason = PauseReason.TelemetryUnavailable;
            error = "positions must be valid, finite, bounded and carry a map id";
            return false;
        }

        var maps = frame.Values.Select(update => update.MapId).Distinct(StringComparer.Ordinal).ToArray();
        if (maps.Length != 1)
        {
            reason = PauseReason.MapMismatch;
            error = "all players must be on the same map";
            return false;
        }

        reason = PauseReason.None;
        error = string.Empty;
        return true;
    }

    private Dictionary<PlayerId, PlayerPositionUpdate> BuildFrame(IEnumerable<PlayerPositionUpdate> updates)
    {
        var frame = new Dictionary<PlayerId, PlayerPositionUpdate>();
        foreach (var update in updates)
        {
            ArgumentNullException.ThrowIfNull(update);
            if (!_players.ContainsKey(update.PlayerId))
            {
                throw new InvalidOperationException($"Unknown player '{update.PlayerId}'.");
            }

            if (!frame.TryAdd(update.PlayerId, update))
            {
                throw new InvalidOperationException($"Duplicate position for '{update.PlayerId}'.");
            }
        }

        return frame;
    }

    private void StoreFrameTimestamp(long timestamp)
    {
        _lastFrameTimestamp = timestamp;
        _hasFrameTimestamp = true;
    }

    private static Dictionary<PlayerId, PlayerPositionUpdate> CloneFrame(
        Dictionary<PlayerId, PlayerPositionUpdate> frame) => new(frame);

    private static Dictionary<PlayerId, PlayerPositionUpdate> InterpolateFrame(
        Dictionary<PlayerId, PlayerPositionUpdate> start,
        Dictionary<PlayerId, PlayerPositionUpdate> end,
        float fraction) => start.ToDictionary(
        pair => pair.Key,
        pair => end[pair.Key] with
        {
            PositionMeters = Vector3.Lerp(pair.Value.PositionMeters, end[pair.Key].PositionMeters, fraction),
        });

    private static long InterpolateTimestamp(long start, long end, double fraction)
    {
        if (start < 0 || end < start || !double.IsFinite(fraction) || fraction is < 0d or > 1d)
        {
            throw new ArgumentOutOfRangeException(nameof(fraction));
        }
        var offset = decimal.Round(
            ((decimal)end - start) * (decimal)fraction,
            0,
            MidpointRounding.ToEven);
        return checked(start + (long)offset);
    }

    private static TimeSpan Scale(TimeSpan duration, double fraction) =>
        TimeSpan.FromTicks((long)Math.Round(duration.Ticks * fraction, MidpointRounding.ToEven));
}
