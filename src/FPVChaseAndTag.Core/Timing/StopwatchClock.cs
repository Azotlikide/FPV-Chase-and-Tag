using System.Diagnostics;

namespace FPVChaseAndTag.Core.Timing;

public sealed class StopwatchClock : IMonotonicClock
{
    public static StopwatchClock Instance { get; } = new();

    private StopwatchClock()
    {
    }

    public long GetTimestamp() => Stopwatch.GetTimestamp();

    public TimeSpan GetElapsedTime(long startingTimestamp, long endingTimestamp) =>
        Stopwatch.GetElapsedTime(startingTimestamp, endingTimestamp);
}
