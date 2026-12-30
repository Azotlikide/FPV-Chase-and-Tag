using System.Numerics;

namespace FPVChaseAndTag.Telemetry;

public enum TelemetryDiagnosticKind
{
    ReadRejected = 0,
    RawFrameAccepted,
    NormalizedSampleProduced,
}

/// <summary>
/// Opt-in, structured telemetry evidence. Map names and filesystem paths are
/// deliberately excluded so exported diagnostics remain directly identifying-data redacted.
/// Exact trajectory coordinates are still sensitive and are not safe for public sharing.
/// </summary>
public readonly record struct TelemetryDiagnosticEvent(
    TelemetryDiagnosticKind Kind,
    long LocalMonotonicTimestamp,
    uint? SourceSequence,
    uint? SessionEpoch,
    uint? SpawnGeneration,
    Vector3? Position,
    bool PositionIsCentimeters,
    bool PositionValid,
    TelemetryDiscontinuity Discontinuity,
    TelemetryReadError ReadError);

public interface ITelemetryDiagnosticSink
{
    void Record(TelemetryDiagnosticEvent diagnosticEvent);
}
