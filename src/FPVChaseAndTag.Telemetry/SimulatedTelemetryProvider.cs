using System.Numerics;
using FPVChaseAndTag.Core.Timing;

namespace FPVChaseAndTag.Telemetry;

public sealed record SimulatedTelemetryFrame(
    Vector3 PositionMeters,
    TelemetryDiscontinuity Discontinuity = TelemetryDiscontinuity.None,
    bool PositionValid = true);

public sealed class SimulatedTelemetryProvider : ITelemetryProvider
{
    private const int MaximumFrames = 100_000;
    private readonly SimulatedTelemetryFrame[] _frames;
    private readonly TimeSpan _interval;
    private readonly IMonotonicClock _clock;
    private readonly string _mapId;
    private readonly uint _sessionEpoch;

    public SimulatedTelemetryProvider(
        IEnumerable<SimulatedTelemetryFrame> frames,
        TimeSpan? interval = null,
        string mapId = "SIMULATION / DEMO MAP",
        uint sessionEpoch = 1,
        IMonotonicClock? clock = null)
    {
        ArgumentNullException.ThrowIfNull(frames);
        ArgumentException.ThrowIfNullOrWhiteSpace(mapId);
        _frames = frames.Take(MaximumFrames + 1).ToArray();
        if (_frames.Length > MaximumFrames)
        {
            throw new ArgumentOutOfRangeException(nameof(frames), $"Simulation is limited to {MaximumFrames} frames.");
        }

        _interval = interval ?? TimeSpan.FromMilliseconds(33);
        if (_interval < TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(interval));
        }
        _clock = clock ?? StopwatchClock.Instance;
        _mapId = mapId;
        _sessionEpoch = sessionEpoch;
    }

    public string Name => "SIMULATION / DEMO";

    public bool IsSimulation => true;

    public async IAsyncEnumerable<TelemetrySample> ReadAllAsync(
        [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        uint sequence = 0;
        foreach (var frame in _frames)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (_interval > TimeSpan.Zero)
            {
                await Task.Delay(_interval, cancellationToken).ConfigureAwait(false);
            }

            sequence++;
            yield return new TelemetrySample(
                _sessionEpoch,
                sequence,
                1,
                _clock.GetTimestamp(),
                frame.PositionMeters,
                Vector3.Zero,
                _mapId,
                frame.PositionValid,
                true,
                frame.Discontinuity);
        }
    }
}
