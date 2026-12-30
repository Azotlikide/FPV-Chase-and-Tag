using FPVChaseAndTag.Core.Timing;

namespace FPVChaseAndTag.Integration;

/// <summary>
/// Host-only monotonic timeline expressed in microseconds. Remote timestamps
/// may enter this timeline only after clock synchronization and validation.
/// </summary>
public sealed class NetworkTimelineClock : IMonotonicClock
{
    private long _timestampMicroseconds;

    public long GetTimestamp() => _timestampMicroseconds;

    public TimeSpan GetElapsedTime(long startingTimestamp, long endingTimestamp)
    {
        if (startingTimestamp < 0 || endingTimestamp < startingTimestamp)
        {
            throw new ArgumentOutOfRangeException(nameof(endingTimestamp));
        }
        return TimeSpan.FromTicks(checked((endingTimestamp - startingTimestamp) * 10));
    }

    public void AdvanceTo(long timestampMicroseconds)
    {
        if (timestampMicroseconds <= _timestampMicroseconds)
        {
            throw new InvalidOperationException("The match timeline must advance monotonically.");
        }
        _timestampMicroseconds = timestampMicroseconds;
    }
}
