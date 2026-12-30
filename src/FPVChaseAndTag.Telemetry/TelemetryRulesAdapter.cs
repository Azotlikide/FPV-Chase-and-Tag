using FPVChaseAndTag.Core.Gameplay;

namespace FPVChaseAndTag.Telemetry;

public static class TelemetryRulesAdapter
{
    public static PlayerPositionUpdate ToRulesPosition(this TelemetrySample sample, PlayerId playerId)
    {
        ArgumentNullException.ThrowIfNull(sample);
        return new PlayerPositionUpdate(
            playerId,
            sample.PositionMeters,
            sample.PositionValid,
            sample.MapId,
            sample.SessionEpoch,
            sample.Discontinuity.ToPositionBoundary());
    }

    public static PositionBoundary ToPositionBoundary(this TelemetryDiscontinuity discontinuity) => discontinuity switch
    {
        TelemetryDiscontinuity.None or TelemetryDiscontinuity.Started => PositionBoundary.None,
        TelemetryDiscontinuity.SessionChanged => PositionBoundary.SessionChanged,
        TelemetryDiscontinuity.Respawn => PositionBoundary.Respawn,
        TelemetryDiscontinuity.MapChanged => PositionBoundary.MapChanged,
        TelemetryDiscontinuity.Gap => PositionBoundary.Gap,
        TelemetryDiscontinuity.SpatialJump => PositionBoundary.SpatialJump,
        _ => throw new ArgumentOutOfRangeException(nameof(discontinuity), discontinuity, "Unknown telemetry discontinuity."),
    };
}
