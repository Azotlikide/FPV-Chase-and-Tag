using System.Numerics;

namespace FPVChaseAndTag.Telemetry;

/// <summary>
/// Validated wire data. Unreal coordinates use centimetres: X forward, Y right, Z up.
/// The source timestamp is diagnostic and process-local; scoring uses the receiver clock.
/// </summary>
public sealed record TelemetryFrame(
    ushort ProtocolVersion,
    uint Sequence,
    TelemetryState State,
    uint SessionEpoch,
    uint SpawnGeneration,
    ulong SourceTimestampMicroseconds,
    Vector3 PositionCentimeters,
    Vector3 VelocityCentimetersPerSecond,
    string? MapId,
    Vector3 RotationDegrees = default,
    string? DroneId = null,
    string? DroneDisplayName = null,
    uint DroneProfileGeneration = 0,
    TelemetryActorSet? RemoteActors = null);

/// <summary>
/// One non-local drone observed by the local game process. The token is
/// process-local and intentionally has no relationship to a native address,
/// Steam identity, lobby participant, or another PC's clock.
/// </summary>
public sealed record TelemetryActorObservation(
    uint Token,
    TelemetryActorState State,
    Vector3 PositionCentimeters,
    Vector3 RotationDegrees);

[Flags]
public enum TelemetryActorState : uint
{
    None = 0,
    PositionValid = 1 << 0,
    OrientationValid = 1 << 1,
    PlayerControlled = 1 << 2,
}

/// <summary>
/// Fixed-capacity representation used so frame equality remains structural
/// without accepting an attacker-controlled collection implementation.
/// </summary>
public sealed record TelemetryActorSet(
    TelemetryActorObservation? Actor0 = null,
    TelemetryActorObservation? Actor1 = null,
    TelemetryActorObservation? Actor2 = null,
    TelemetryActorObservation? Actor3 = null,
    TelemetryActorObservation? Actor4 = null,
    TelemetryActorObservation? Actor5 = null,
    TelemetryActorObservation? Actor6 = null)
{
    public const int MaximumActors = 7;

    public int Count
    {
        get
        {
            var values = ToArray();
            var count = 0;
            while (count < values.Length && values[count] is not null)
            {
                count++;
            }

            return count;
        }
    }

    public TelemetryActorObservation? this[int index] => index switch
    {
        0 => Actor0,
        1 => Actor1,
        2 => Actor2,
        3 => Actor3,
        4 => Actor4,
        5 => Actor5,
        6 => Actor6,
        _ => throw new ArgumentOutOfRangeException(nameof(index)),
    };

    public TelemetryActorObservation?[] ToArray() =>
        [Actor0, Actor1, Actor2, Actor3, Actor4, Actor5, Actor6];
}
