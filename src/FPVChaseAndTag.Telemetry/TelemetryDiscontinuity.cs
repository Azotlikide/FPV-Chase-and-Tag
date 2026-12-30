namespace FPVChaseAndTag.Telemetry;

public enum TelemetryDiscontinuity
{
    None = 0,
    Started,
    SessionChanged,
    Respawn,
    MapChanged,
    Gap,
    SpatialJump,
}
