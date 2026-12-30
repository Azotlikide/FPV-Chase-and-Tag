using FPVChaseAndTag.Core.Gameplay;
using FPVChaseAndTag.Networking.Protocol;

namespace FPVChaseAndTag.App.ViewModels;

/// <summary>
/// Presentation-only direction data derived from expiring, host-normalized
/// group telemetry. This projection must never be fed back into match rules.
/// </summary>
internal readonly record struct GroupDirectionIndicatorProjection(
    string ParticipantId,
    double RelativeBearingDegrees,
    double DistanceMeters,
    double DiameterDip,
    string AccentHex)
{
    public const string HunterAccentHex = "#FF5263";
    public const string EvaderAccentHex = "#087FF5";
}

/// <summary>
/// Projects telemetry that has already been accepted from an authenticated,
/// direct GNS peer. Signaling payloads are not a valid input to this boundary.
/// </summary>
internal static class GroupDirectionIndicatorProjector
{
    internal const long MaximumTelemetryAgeMicroseconds = 750_000;
    internal const double MinimumDiameterDip = 18d;
    internal const double MaximumDiameterDip = 34d;
    // Project the bearing using actor yaw plus 90 degrees as HUD forward.
    internal const double UncrashedBodyForwardYawOffsetDegrees = 90d;
    private const double FullSizeDistanceMeters = 4d;
    private const double MinimumSizeDistanceMeters = 100d;
    private const double MinimumDirectionalDistanceMeters = 0.01d;
    private const float MaximumCoordinateMagnitudeMeters = 100_000f;

    /// <summary>
    /// Attempts to build one indicator. Both samples must be direct,
    /// authenticated <see cref="GroupTelemetryUpdateMessage"/> values from the
    /// the same map, expressed on the host-normalized timeline. Session epochs
    /// are process-local and are therefore validated independently rather than
    /// compared between participants.
    /// </summary>
    public static bool TryProjectAuthenticatedDirect(
        GroupTelemetryUpdateMessage local,
        GroupTelemetryUpdateMessage remote,
        PlayerRole remoteRole,
        long currentHostTimestampMicroseconds,
        out GroupDirectionIndicatorProjection projection)
    {
        projection = default;
        if (!IsUsable(local, currentHostTimestampMicroseconds, requireOrientation: true) ||
            !IsUsable(remote, currentHostTimestampMicroseconds, requireOrientation: false) ||
            !Enum.IsDefined(remoteRole) ||
            string.Equals(local.ParticipantId, remote.ParticipantId, StringComparison.Ordinal) ||
            !string.Equals(local.SessionId, remote.SessionId, StringComparison.Ordinal) ||
            !string.Equals(local.MapId, remote.MapId, StringComparison.Ordinal))
        {
            return false;
        }

        var deltaX = (double)remote.X - local.X;
        var deltaY = (double)remote.Y - local.Y;
        var distance = Math.Sqrt((deltaX * deltaX) + (deltaY * deltaY));
        if (!double.IsFinite(distance) || distance < MinimumDirectionalDistanceMeters)
        {
            return false;
        }

        var worldBearingDegrees = Math.Atan2(deltaY, deltaX) * (180d / Math.PI);
        var bodyForwardWorldDegrees = NormalizeSignedDegrees(
            local.YawDegrees + UncrashedBodyForwardYawOffsetDegrees);
        var relativeBearingDegrees = NormalizeSignedDegrees(
            worldBearingDegrees - bodyForwardWorldDegrees);
        var distanceFraction = Math.Clamp(
            (distance - FullSizeDistanceMeters) /
            (MinimumSizeDistanceMeters - FullSizeDistanceMeters),
            0d,
            1d);
        var diameterDip = MaximumDiameterDip -
            ((MaximumDiameterDip - MinimumDiameterDip) * distanceFraction);

        projection = new GroupDirectionIndicatorProjection(
            remote.ParticipantId,
            relativeBearingDegrees,
            distance,
            Math.Clamp(diameterDip, MinimumDiameterDip, MaximumDiameterDip),
            remoteRole == PlayerRole.Hunter
                ? GroupDirectionIndicatorProjection.HunterAccentHex
                : GroupDirectionIndicatorProjection.EvaderAccentHex);
        return true;
    }

    private static bool IsUsable(
        GroupTelemetryUpdateMessage telemetry,
        long currentHostTimestampMicroseconds,
        bool requireOrientation)
    {
        if (!telemetry.IsValid || telemetry.Boundary != PositionBoundary.None ||
            telemetry.HostTimestampMicroseconds < 0 || currentHostTimestampMicroseconds < 0 ||
            telemetry.HostTimestampMicroseconds > currentHostTimestampMicroseconds ||
            currentHostTimestampMicroseconds - telemetry.HostTimestampMicroseconds >
                MaximumTelemetryAgeMicroseconds ||
            telemetry.SessionEpoch == 0 || telemetry.Sequence == 0 ||
            string.IsNullOrWhiteSpace(telemetry.SessionId) ||
            string.IsNullOrWhiteSpace(telemetry.ParticipantId) ||
            string.IsNullOrWhiteSpace(telemetry.MapId) ||
            !IsBoundedCoordinate(telemetry.X) ||
            !IsBoundedCoordinate(telemetry.Y) ||
            !IsBoundedCoordinate(telemetry.Z))
        {
            return false;
        }

        if (requireOrientation && !telemetry.OrientationValid)
        {
            return false;
        }

        if (!telemetry.OrientationValid)
        {
            return telemetry.PitchDegrees == 0f &&
                telemetry.YawDegrees == 0f &&
                telemetry.RollDegrees == 0f;
        }

        return IsBoundedAngle(telemetry.PitchDegrees) &&
            IsBoundedAngle(telemetry.YawDegrees) &&
            IsBoundedAngle(telemetry.RollDegrees);
    }

    private static bool IsBoundedCoordinate(float coordinate) =>
        float.IsFinite(coordinate) &&
        MathF.Abs(coordinate) <= MaximumCoordinateMagnitudeMeters;

    private static bool IsBoundedAngle(float angle) =>
        float.IsFinite(angle) && MathF.Abs(angle) <= 180.001f;

    private static double NormalizeSignedDegrees(double degrees)
    {
        var normalized = (degrees + 180d) % 360d;
        if (normalized < 0d)
        {
            normalized += 360d;
        }

        return normalized - 180d;
    }
}
