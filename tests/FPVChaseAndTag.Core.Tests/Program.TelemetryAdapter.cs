using System.Numerics;
using FPVChaseAndTag.Core.Gameplay;
using FPVChaseAndTag.Core.Timing;
using FPVChaseAndTag.Telemetry;

partial class Program
{
    static void TelemetryAdapterPreservesBoundaries()
    {
        var expectedBoundaries = new[]
        {
            (TelemetryDiscontinuity.None, PositionBoundary.None),
            (TelemetryDiscontinuity.Started, PositionBoundary.None),
            (TelemetryDiscontinuity.SessionChanged, PositionBoundary.SessionChanged),
            (TelemetryDiscontinuity.Respawn, PositionBoundary.Respawn),
            (TelemetryDiscontinuity.MapChanged, PositionBoundary.MapChanged),
            (TelemetryDiscontinuity.Gap, PositionBoundary.Gap),
            (TelemetryDiscontinuity.SpatialJump, PositionBoundary.SpatialJump),
        };
        foreach (var (discontinuity, boundary) in expectedBoundaries)
        {
            Assert.Equal(boundary, discontinuity.ToPositionBoundary());
        }

        var sample = new TelemetrySample(
            1,
            2,
            3,
            4,
            new Vector3(1, 2, 3),
            Vector3.Zero,
            "Map",
            true,
            false,
            TelemetryDiscontinuity.SpatialJump);
        var update = sample.ToRulesPosition(Ids.A);
        Assert.Equal(PositionBoundary.SpatialJump, update.Boundary);
        Assert.Equal(sample.PositionMeters, update.PositionMeters);
    }

    static async Task SimulatedProviderIsLabelled()
    {
        var provider = new SimulatedTelemetryProvider(
            [new SimulatedTelemetryFrame(new Vector3(1, 2, 3))],
            TimeSpan.Zero,
            clock: new ManualClock());
        Assert.True(provider.IsSimulation);
        Assert.Equal("SIMULATION / DEMO", provider.Name);
        await foreach (var sample in provider.ReadAllAsync())
        {
            Assert.True(sample.IsSimulation);
            Assert.Equal("SIMULATION / DEMO MAP", sample.MapId);
        }
    }

}
