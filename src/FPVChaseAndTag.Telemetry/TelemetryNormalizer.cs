namespace FPVChaseAndTag.Telemetry;

public static class TelemetryNormalizer
{
    private const float CentimetersPerMeter = 100f;

    public static TelemetrySample Normalize(
        TelemetryFrame frame,
        long receivedTimestamp,
        bool isSimulation,
        TelemetryDiscontinuity discontinuity) => new(
            frame.SessionEpoch,
            frame.Sequence,
            frame.SpawnGeneration,
            receivedTimestamp,
            frame.PositionCentimeters / CentimetersPerMeter,
            frame.VelocityCentimetersPerSecond / CentimetersPerMeter,
            frame.State.HasFlag(TelemetryState.MapKnown) ? frame.MapId : null,
            frame.State.HasFlag(TelemetryState.PositionValid),
            isSimulation,
            discontinuity,
            frame.RotationDegrees,
            frame.State.HasFlag(TelemetryState.OrientationValid),
            frame.State.HasFlag(TelemetryState.DroneIdentityKnown) ? frame.DroneId : null,
            frame.State.HasFlag(TelemetryState.DroneIdentityKnown) ? frame.DroneDisplayName : null,
            frame.State.HasFlag(TelemetryState.DroneIdentityKnown) ? frame.DroneProfileGeneration : 0,
            frame.State.HasFlag(TelemetryState.RemoteActorsObserved) ? frame.RemoteActors : null);
}
