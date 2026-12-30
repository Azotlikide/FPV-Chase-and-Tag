namespace FPVChaseAndTag.Signaling;

public sealed record RoomCreationRateLimits(
    int MaximumCreationsPerWindow = 6,
    TimeSpan? Window = null,
    int MaximumRequesterBuckets = 2_048)
{
    public TimeSpan EffectiveWindow => Window ?? TimeSpan.FromMinutes(1);
}

public sealed class RoomCreationRateLimiter
{
    private readonly object _gate = new();
    private readonly Dictionary<string, WindowState> _windows = new(StringComparer.Ordinal);
    private readonly RoomCreationRateLimits _limits;
    private readonly TimeProvider _timeProvider;

    public RoomCreationRateLimiter(
        RoomCreationRateLimits? limits = null,
        TimeProvider? timeProvider = null)
    {
        _limits = limits ?? new RoomCreationRateLimits();
        _timeProvider = timeProvider ?? TimeProvider.System;
        if (_limits.MaximumCreationsPerWindow is < 1 or > 1_000 ||
            _limits.MaximumRequesterBuckets is < 16 or > 100_000 ||
            _limits.EffectiveWindow < TimeSpan.FromSeconds(1) ||
            _limits.EffectiveWindow > TimeSpan.FromHours(1))
        {
            throw new ArgumentOutOfRangeException(nameof(limits));
        }
    }

    public bool TryAcquire(string requesterFingerprint, out int retryAfterSeconds)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(requesterFingerprint);
        retryAfterSeconds = 0;
        var now = _timeProvider.GetTimestamp();
        lock (_gate)
        {
            PruneExpired(now);
            if (!_windows.TryGetValue(requesterFingerprint, out var window))
            {
                if (_windows.Count >= _limits.MaximumRequesterBuckets)
                {
                    retryAfterSeconds = (int)Math.Ceiling(_limits.EffectiveWindow.TotalSeconds);
                    return false;
                }

                _windows.Add(requesterFingerprint, new WindowState(now, 1));
                return true;
            }

            if (now < window.StartTimestamp)
            {
                retryAfterSeconds = (int)Math.Ceiling(_limits.EffectiveWindow.TotalSeconds);
                return false;
            }
            var elapsed = _timeProvider.GetElapsedTime(window.StartTimestamp, now);
            if (elapsed >= _limits.EffectiveWindow)
            {
                _windows[requesterFingerprint] = new WindowState(now, 1);
                return true;
            }
            if (window.Count >= _limits.MaximumCreationsPerWindow)
            {
                retryAfterSeconds = Math.Max(1, (int)Math.Ceiling((_limits.EffectiveWindow - elapsed).TotalSeconds));
                return false;
            }

            _windows[requesterFingerprint] = window with { Count = window.Count + 1 };
            return true;
        }
    }

    private void PruneExpired(long now)
    {
        foreach (var pair in _windows.ToArray())
        {
            if (now >= pair.Value.StartTimestamp &&
                _timeProvider.GetElapsedTime(pair.Value.StartTimestamp, now) >= _limits.EffectiveWindow)
            {
                _windows.Remove(pair.Key);
            }
        }
    }

    private sealed record WindowState(long StartTimestamp, int Count);
}
