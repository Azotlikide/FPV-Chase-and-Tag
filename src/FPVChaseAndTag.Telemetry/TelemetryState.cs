namespace FPVChaseAndTag.Telemetry;

[Flags]
public enum TelemetryState : uint
{
    None = 0,
    PositionValid = 1 << 0,
    VelocityValid = 1 << 1,
    MapKnown = 1 << 2,
    InFlightWorld = 1 << 3,
    OrientationValid = 1 << 4,
    DroneIdentityKnown = 1 << 5,
    RemoteActorsObserved = 1 << 6,
}
