namespace FPVChaseAndTag.Core.Timing;

/// <summary>
/// Supplies process-local monotonic timestamps. Values from different processes or PCs
/// must never be compared directly.
/// </summary>
public interface IMonotonicClock
{
    long GetTimestamp();

    TimeSpan GetElapsedTime(long startingTimestamp, long endingTimestamp);
}
