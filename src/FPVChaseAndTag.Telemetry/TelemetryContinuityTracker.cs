using System.Numerics;
using FPVChaseAndTag.Core.Timing;

namespace FPVChaseAndTag.Telemetry;

public sealed class TelemetryContinuityTracker
{
    private readonly IMonotonicClock _clock;
    private readonly TimeSpan _maximumGap;
    private readonly float _minimumJumpDistanceMeters;
    private readonly float _maximumPlausibleSpeedMetersPerSecond;
    private TelemetryFrame? _previous;
    private long _previousReceivedTimestamp;

    public TelemetryContinuityTracker(
        IMonotonicClock clock,
        TimeSpan maximumGap,
        float minimumJumpDistanceMeters = 5f,
        float maximumPlausibleSpeedMetersPerSecond = 250f)
    {
        ArgumentNullException.ThrowIfNull(clock);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(maximumGap, TimeSpan.Zero);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(minimumJumpDistanceMeters, 0);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(maximumPlausibleSpeedMetersPerSecond, 0);

        _clock = clock;
        _maximumGap = maximumGap;
        _minimumJumpDistanceMeters = minimumJumpDistanceMeters;
        _maximumPlausibleSpeedMetersPerSecond = maximumPlausibleSpeedMetersPerSecond;
    }

    public TelemetryDiscontinuity Observe(TelemetryFrame frame, long receivedTimestamp)
    {
        ArgumentNullException.ThrowIfNull(frame);
        ArgumentOutOfRangeException.ThrowIfNegative(receivedTimestamp);
        var result = TelemetryDiscontinuity.None;

        if (_previous is null)
        {
            result = TelemetryDiscontinuity.Started;
        }
        else if (_previous.SessionEpoch != frame.SessionEpoch)
        {
            result = TelemetryDiscontinuity.SessionChanged;
        }
        else if (!StringComparer.Ordinal.Equals(_previous.MapId, frame.MapId))
        {
            result = TelemetryDiscontinuity.MapChanged;
        }
        else if (_previous.SpawnGeneration != frame.SpawnGeneration)
        {
            result = TelemetryDiscontinuity.Respawn;
        }
        else if (receivedTimestamp <= _previousReceivedTimestamp ||
                 frame.Sequence != unchecked(_previous.Sequence + 1))
        {
            // A receiver-clock rollback or an overwritten producer frame must
            // never be bridged by interpolation. Sequence wrap from uint.MaxValue
            // to zero remains the expected next value.
            result = TelemetryDiscontinuity.Gap;
        }
        else if (_previous.State.HasFlag(TelemetryState.PositionValid) !=
                 frame.State.HasFlag(TelemetryState.PositionValid))
        {
            // A missing sample cannot be silently bridged to a later valid
            // position. Treat both loss and recovery as a trajectory gap so a
            // short-lived invalid/zero frame cannot manufacture a capture.
            result = TelemetryDiscontinuity.Gap;
        }
        else if (_clock.GetElapsedTime(_previousReceivedTimestamp, receivedTimestamp) > _maximumGap)
        {
            result = TelemetryDiscontinuity.Gap;
        }
        else if (IsSpatialJump(_previous, frame, receivedTimestamp))
        {
            result = TelemetryDiscontinuity.SpatialJump;
        }

        _previous = frame;
        _previousReceivedTimestamp = receivedTimestamp;
        return result;
    }

    public void Reset()
    {
        _previous = null;
        _previousReceivedTimestamp = 0;
    }

    private bool IsSpatialJump(TelemetryFrame previous, TelemetryFrame current, long receivedTimestamp)
    {
        if (!previous.State.HasFlag(TelemetryState.PositionValid) ||
            !current.State.HasFlag(TelemetryState.PositionValid))
        {
            return false;
        }

        var elapsed = _clock.GetElapsedTime(_previousReceivedTimestamp, receivedTimestamp);
        if (elapsed <= TimeSpan.Zero)
        {
            return false;
        }

        var distanceMeters = Vector3.Distance(previous.PositionCentimeters, current.PositionCentimeters) / 100f;
        var apparentSpeed = distanceMeters / elapsed.TotalSeconds;
        return distanceMeters >= _minimumJumpDistanceMeters &&
            apparentSpeed > _maximumPlausibleSpeedMetersPerSecond;
    }
}
