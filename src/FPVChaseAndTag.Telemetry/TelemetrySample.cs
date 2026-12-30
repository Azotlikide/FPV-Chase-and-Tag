using System.Numerics;

namespace FPVChaseAndTag.Telemetry;

public sealed record TelemetrySample(
    uint SessionEpoch,
    uint Sequence,
    uint SpawnGeneration,
    long ReceivedTimestamp,
    Vector3 PositionMeters,
    Vector3 VelocityMetersPerSecond,
    string? MapId,
    bool PositionValid,
    bool IsSimulation,
    TelemetryDiscontinuity Discontinuity,
    Vector3 RotationDegrees = default,
    bool OrientationValid = false,
    string? DroneId = null,
    string? DroneDisplayName = null,
    uint DroneProfileGeneration = 0,
    TelemetryActorSet? RemoteActors = null);
