namespace FPVChaseAndTag.Telemetry;

public interface ITelemetryProvider
{
    string Name { get; }

    bool IsSimulation { get; }

    IAsyncEnumerable<TelemetrySample> ReadAllAsync(CancellationToken cancellationToken = default);
}
