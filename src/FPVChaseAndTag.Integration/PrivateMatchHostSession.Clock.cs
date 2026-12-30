using System.Security.Cryptography;
using System.Diagnostics;
using System.Threading.Channels;
using FPVChaseAndTag.Core.Gameplay;
using FPVChaseAndTag.Networking.Protocol;
using FPVChaseAndTag.Networking.Timing;
using FPVChaseAndTag.Networking.Transport;
using FPVChaseAndTag.Telemetry;

namespace FPVChaseAndTag.Integration;

public sealed partial class PrivateMatchHostSession
{
    internal static bool HasElapsed(long nowMicroseconds, long startedAtMicroseconds, long durationMicroseconds) =>
        startedAtMicroseconds >= 0 && nowMicroseconds >= startedAtMicroseconds &&
        (ulong)nowMicroseconds - (ulong)startedAtMicroseconds > (ulong)durationMicroseconds;

    internal static bool ShouldFailForMissingLocalTelemetry(
        int acceptedSamples,
        MatchPhase? phase,
        long nowMicroseconds,
        long telemetryStartedAtMicroseconds) =>
        acceptedSamples == 0 &&
        phase is MatchPhase.Countdown or MatchPhase.Running or MatchPhase.Paused &&
        HasElapsed(
            nowMicroseconds,
            telemetryStartedAtMicroseconds,
            ConnectionStageTimeoutMicroseconds);

    internal static bool ShouldReportConnectionDiagnostics(
        long nowMicroseconds,
        long lastReportedAtMicroseconds) =>
        lastReportedAtMicroseconds >= 0 && nowMicroseconds >= lastReportedAtMicroseconds &&
        (ulong)nowMicroseconds - (ulong)lastReportedAtMicroseconds >=
        ConnectionDiagnosticsIntervalMicroseconds;

    internal static PrivateMatchStartPresentation CreateStartPresentation(
        StartScheduleMessage schedule,
        long estimatedHostNowMicroseconds)
    {
        ArgumentNullException.ThrowIfNull(schedule);
        ArgumentOutOfRangeException.ThrowIfNegative(estimatedHostNowMicroseconds);
        var capturedAt = Stopwatch.GetTimestamp();
        return new PrivateMatchStartPresentation(
            AddStopwatchMicroseconds(
                capturedAt,
                Math.Max(0, schedule.CountdownStartHostMicroseconds - estimatedHostNowMicroseconds)),
            AddStopwatchMicroseconds(
                capturedAt,
                Math.Max(0, schedule.RunningStartHostMicroseconds - estimatedHostNowMicroseconds)));
    }

    private static long AddStopwatchMicroseconds(long timestamp, long microseconds)
    {
        var stopwatchTicks = decimal.Round(
            (decimal)microseconds * Stopwatch.Frequency / 1_000_000m,
            0,
            MidpointRounding.ToEven);
        return checked(timestamp + (long)stopwatchTicks);
    }

    internal static long MapBufferedTimestamp(long networkNowMicroseconds, TimeSpan bufferedAge)
    {
        if (networkNowMicroseconds < 0 || bufferedAge < TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(networkNowMicroseconds));
        }

        var ageMicroseconds = bufferedAge.Ticks / 10;
        return ageMicroseconds >= networkNowMicroseconds ? 0 : networkNowMicroseconds - ageMicroseconds;
    }


}
