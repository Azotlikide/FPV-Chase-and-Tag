using System.Numerics;

namespace FPVChaseAndTag.Core.Gameplay;

public sealed record PlayerPositionUpdate(
    PlayerId PlayerId,
    Vector3 PositionMeters,
    bool IsValid,
    string? MapId,
    uint SessionEpoch,
    PositionBoundary Boundary = PositionBoundary.None,
    long TimingUncertaintyMicroseconds = 0)
{
    public bool HasFinitePosition =>
        float.IsFinite(PositionMeters.X) &&
        float.IsFinite(PositionMeters.Y) &&
        float.IsFinite(PositionMeters.Z);
}
