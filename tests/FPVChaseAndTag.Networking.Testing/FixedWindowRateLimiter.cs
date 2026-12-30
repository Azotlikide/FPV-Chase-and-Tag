namespace FPVChaseAndTag.Networking.Transport;

/// <summary>
/// Deterministic limiter fixture retained exclusively for boundary tests. The
/// product uses its protocol- and service-specific production limiters.
/// </summary>
public sealed class FixedWindowRateLimiter(int limit, TimeSpan window)
{
    private int _count;
    private long _windowStartedMicroseconds = long.MinValue;

    public bool TryAcquire(long nowMicroseconds)
    {
        if (limit <= 0 || window <= TimeSpan.Zero || nowMicroseconds < 0)
        {
            return false;
        }

        var windowMicroseconds = checked(window.Ticks / 10);
        if (_windowStartedMicroseconds != long.MinValue && nowMicroseconds < _windowStartedMicroseconds)
        {
            return false;
        }

        if (_windowStartedMicroseconds == long.MinValue ||
            nowMicroseconds - _windowStartedMicroseconds >= windowMicroseconds)
        {
            _windowStartedMicroseconds = nowMicroseconds;
            _count = 0;
        }

        if (_count >= limit)
        {
            return false;
        }

        _count++;
        return true;
    }
}
