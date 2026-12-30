using System.Runtime.CompilerServices;
using FPVChaseAndTag.Core.Timing;

namespace FPVChaseAndTag.Telemetry;

public sealed class UncrashedTelemetryProvider : ITelemetryProvider
{
    private readonly string _path;
    private readonly TimeSpan _pollInterval;
    private readonly IMonotonicClock _clock;
    private readonly TimeSpan _maximumGap;
    private readonly ITelemetryDiagnosticSink? _diagnostics;

    public UncrashedTelemetryProvider(
        string? path = null,
        TimeSpan? pollInterval = null,
        TimeSpan? maximumGap = null,
        IMonotonicClock? clock = null,
        ITelemetryDiagnosticSink? diagnostics = null)
    {
        _path = path ?? TelemetryPaths.GetUncrashedTelemetryFile();
        _pollInterval = pollInterval ?? TimeSpan.FromMilliseconds(16);
        if (_pollInterval <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(pollInterval));
        }

        _clock = clock ?? StopwatchClock.Instance;
        _maximumGap = maximumGap ?? TimeSpan.FromMilliseconds(250);
        if (_maximumGap <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(maximumGap));
        }
        _diagnostics = diagnostics;
    }

    public string Name => "Uncrashed";

    public bool IsSimulation => false;

    public async IAsyncEnumerable<TelemetrySample> ReadAllAsync(
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        using var timer = new PeriodicTimer(_pollInterval);
        var continuity = new TelemetryContinuityTracker(_clock, _maximumGap);
        uint? lastEpoch = null;
        uint? lastSequence = null;
        TelemetryReadError? lastReadError = null;

        while (await timer.WaitForNextTickAsync(cancellationToken).ConfigureAwait(false))
        {
            if (!UncrashedTelemetryFileReader.TryReadLatest(_path, out var frame, out var readError))
            {
                if (_diagnostics is not null && lastReadError != readError)
                {
                    _diagnostics.Record(new TelemetryDiagnosticEvent(
                        TelemetryDiagnosticKind.ReadRejected,
                        _clock.GetTimestamp(),
                        null,
                        null,
                        null,
                        null,
                        false,
                        false,
                        TelemetryDiscontinuity.None,
                        readError));
                }
                lastReadError = readError;
                continue;
            }
            if (lastEpoch == frame!.SessionEpoch && lastSequence is { } baseline &&
                !UncrashedTelemetryFileReader.IsSequenceNewer(frame.Sequence, baseline))
            {
                continue;
            }

            // A valid file can outlive its producer. Require progress within
            // this epoch on startup, after a restart and after any failed read.
            var needsBaseline = lastReadError is not null || lastEpoch != frame.SessionEpoch;
            lastReadError = null;
            lastEpoch = frame.SessionEpoch;
            lastSequence = frame.Sequence;
            var receivedTimestamp = _clock.GetTimestamp();
            _diagnostics?.Record(new TelemetryDiagnosticEvent(
                TelemetryDiagnosticKind.RawFrameAccepted,
                receivedTimestamp,
                frame.Sequence,
                frame.SessionEpoch,
                frame.SpawnGeneration,
                frame.PositionCentimeters,
                true,
                frame.State.HasFlag(TelemetryState.PositionValid),
                TelemetryDiscontinuity.None,
                TelemetryReadError.None));

            if (needsBaseline)
            {
                continue;
            }

            var discontinuity = continuity.Observe(frame, receivedTimestamp);
            var sample = TelemetryNormalizer.Normalize(frame, receivedTimestamp, false, discontinuity);
            _diagnostics?.Record(new TelemetryDiagnosticEvent(
                TelemetryDiagnosticKind.NormalizedSampleProduced,
                receivedTimestamp,
                sample.Sequence,
                sample.SessionEpoch,
                sample.SpawnGeneration,
                sample.PositionMeters,
                false,
                sample.PositionValid,
                sample.Discontinuity,
                TelemetryReadError.None));
            yield return sample;
        }
    }
}
