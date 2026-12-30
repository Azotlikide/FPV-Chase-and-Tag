namespace FPVChaseAndTag.Telemetry;

public enum TelemetryReadError
{
    None = 0,
    FileMissing,
    AccessDenied,
    IoFailure,
    TruncatedFile,
    NoValidFrame,
}
