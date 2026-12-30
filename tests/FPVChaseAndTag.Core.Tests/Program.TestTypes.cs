using System.Numerics;
using FPVChaseAndTag.Core.Gameplay;
using FPVChaseAndTag.Core.Timing;
using FPVChaseAndTag.Telemetry;

internal sealed class ManualClock : IMonotonicClock
{
    public long Timestamp { get; private set; }

    public long GetTimestamp() => Timestamp;

    public TimeSpan GetElapsedTime(long startingTimestamp, long endingTimestamp) =>
        TimeSpan.FromMilliseconds(endingTimestamp - startingTimestamp);

    public void AdvanceMilliseconds(int milliseconds)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(milliseconds);
        Timestamp += milliseconds;
    }
}

internal static class Assert
{
    public static void True(bool condition, string? message = null)
    {
        if (!condition)
        {
            throw new InvalidOperationException(message ?? "Expected true.");
        }
    }

    public static void False(bool condition, string? message = null) => True(!condition, message ?? "Expected false.");

    public static void Equal<T>(T expected, T actual)
    {
        if (!EqualityComparer<T>.Default.Equals(expected, actual))
        {
            throw new InvalidOperationException($"Expected '{expected}', got '{actual}'.");
        }
    }

    public static void Near(TimeSpan expected, TimeSpan actual, TimeSpan tolerance)
    {
        if ((expected - actual).Duration() > tolerance)
        {
            throw new InvalidOperationException($"Expected '{expected}' ± '{tolerance}', got '{actual}'.");
        }
    }

    public static void Near(float expected, float actual, float tolerance)
    {
        if (MathF.Abs(expected - actual) > tolerance)
        {
            throw new InvalidOperationException($"Expected '{expected}' ± '{tolerance}', got '{actual}'.");
        }
    }

    public static void Throws<TException>(Action action)
        where TException : Exception
    {
        try
        {
            action();
        }
        catch (TException)
        {
            return;
        }

        throw new InvalidOperationException($"Expected {typeof(TException).Name}.");
    }
}
