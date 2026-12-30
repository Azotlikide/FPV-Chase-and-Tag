using FPVChaseAndTag.App.ViewModels;
using FPVChaseAndTag.Core.Gameplay;
using FPVChaseAndTag.Networking.Protocol;

partial class Program
{
    static void GroupDirectionIndicatorUsesOnlyFreshCoherentTelemetry()
    {
        const long now = 1_000_000;
        var local = GroupTelemetry(
            participantId: "HOST",
            timestampMicroseconds: now - 20_000,
            x: 0f,
            y: 0f,
            yawDegrees: 90f);
        var front = GroupTelemetry(
            participantId: "CLIENT-1",
            timestampMicroseconds: now - 10_000,
            x: -10f,
            y: 0f) with
        {
            // Every PC owns an independent telemetry producer. Cross-PC
            // session epochs are expected to differ and must still project.
            SessionEpoch = 2,
        };

        Equal(true, GroupDirectionIndicatorProjector.TryProjectAuthenticatedDirect(
            local,
            front,
            PlayerRole.Hunter,
            now,
            out var hunter));
        Equal("CLIENT-1", hunter.ParticipantId);
        // Actor yaw 90 maps the FPV forward axis to world -X.
        Equal(0d, hunter.RelativeBearingDegrees);
        Equal(OverlayViewModel.DirectionBarCanvasWidthDip / 2d,
            OverlayViewModel.CalculateDirectionIndicatorLeft(hunter.RelativeBearingDegrees, hunter.DiameterDip) +
            hunter.DiameterDip / 2d);
        Equal(10d, hunter.DistanceMeters);
        Equal(GroupDirectionIndicatorProjection.HunterAccentHex, hunter.AccentHex);
        Equal(true, hunter.DiameterDip >= GroupDirectionIndicatorProjector.MinimumDiameterDip);
        Equal(true, hunter.DiameterDip <= GroupDirectionIndicatorProjector.MaximumDiameterDip);

        Equal(true, GroupDirectionIndicatorProjector.TryProjectAuthenticatedDirect(
            local,
            front with { ParticipantId = "CLIENT-2", X = -1f },
            PlayerRole.Evader,
            now,
            out var nearEvader));
        Equal(GroupDirectionIndicatorProjection.EvaderAccentHex, nearEvader.AccentHex);

        Equal(true, GroupDirectionIndicatorProjector.TryProjectAuthenticatedDirect(
            local,
            front with { ParticipantId = "CLIENT-3", X = -1_000f },
            PlayerRole.Evader,
            now,
            out var farEvader));
        Equal(GroupDirectionIndicatorProjector.MaximumDiameterDip, nearEvader.DiameterDip);
        Equal(GroupDirectionIndicatorProjector.MinimumDiameterDip, farEvader.DiameterDip);

        // An aligned group keeps the nearest contact's size, bearing and role.
        var markers = OverlayDirectionIndicatorViewModel.Arrange([
            farEvader with { RelativeBearingDegrees = 90 },
            hunter,
            nearEvader,
        ]);
        Equal(3, markers.Count);
        Equal(2, markers[0].ClusterSize);
        Equal("2", markers[0].ClusterText);
        Equal(false, markers[0].IsHunter);
        Equal(34d, markers[0].DiameterDip);
        Equal(200d, markers[0].OffsetDip + markers[0].DiameterDip / 2);
        Equal(false, markers[1].ShowMarker || markers[1].ShowLabel);
        Equal(true, markers[2].IsSingle && markers[2].ShowMarker);
        Equal(18d, markers[2].DiameterDip);
        Equal(300d, markers[2].OffsetDip + markers[2].DiameterDip / 2);
        Equal(33d, hunter.DiameterDip);
        Equal(21.12d, markers[1].GlyphSizeDip);
        Equal(11.52d, markers[2].GlyphSizeDip);

        Equal(-90d, ProjectBearing(local, front with
        {
            ParticipantId = "CLIENT-NORTH",
            X = 0f,
            Y = 10f,
        }, now));
        Equal(90d, ProjectBearing(local, front with
        {
            ParticipantId = "CLIENT-SOUTH",
            X = 0f,
            Y = -10f,
        }, now));
        var rear = front with { ParticipantId = "CLIENT-REAR", X = 10f };
        Equal(-180d, ProjectBearing(local, rear, now));
        Equal(0d, OverlayViewModel.CalculateDirectionIndicatorLeft(
            ProjectBearing(local, rear, now), hunter.DiameterDip));

        var rearLeft = ProjectBearing(local, rear with { Y = 0.01f }, now);
        var rearRight = ProjectBearing(local, rear with { Y = -0.01f }, now);
        Equal(true, rearLeft is > -180d and < -179d);
        Equal(true, rearRight is > 179d and < 180d);
        Equal(0d, OverlayViewModel.CalculateDirectionIndicatorLeft(rearLeft, hunter.DiameterDip));
        Equal(OverlayViewModel.DirectionBarCanvasWidthDip - hunter.DiameterDip,
            OverlayViewModel.CalculateDirectionIndicatorLeft(rearRight, hunter.DiameterDip));

        Equal(0d, ProjectBearing(local with { YawDegrees = 0f }, front with
        {
            ParticipantId = "CLIENT-BODY-FORWARD",
            X = 0f,
            Y = 10f,
        }, now));
        var south = front with { X = 0f, Y = -10f };
        Equal(0d, ProjectBearing(local with { YawDegrees = -180f }, south, now));
        Equal(0d, ProjectBearing(local with { YawDegrees = 180f }, south, now));

        Equal(false, TryProject(local, front with
        {
            HostTimestampMicroseconds = now -
                GroupDirectionIndicatorProjector.MaximumTelemetryAgeMicroseconds - 1,
        }, now));
        Equal(false, TryProject(local, front with { HostTimestampMicroseconds = now + 1 }, now));
        Equal(false, TryProject(local, front with { IsValid = false }, now));
        Equal(false, TryProject(local, front with { Boundary = PositionBoundary.Gap }, now));
        Equal(false, TryProject(local, front with { MapId = "other-map" }, now));
        Equal(false, TryProject(local, front with { SessionEpoch = 0 }, now));
        Equal(false, TryProject(local with { SessionEpoch = 0 }, front, now));
        Equal(false, TryProject(local, front with { ParticipantId = local.ParticipantId }, now));
        Equal(false, TryProject(local, front with { X = 0f, Y = 0f }, now));
        Equal(false, TryProject(local with { OrientationValid = false, YawDegrees = 0f }, front, now));
        Equal(false, TryProject(local with { YawDegrees = float.NaN }, front, now));
    }

    private static bool TryProject(
        GroupTelemetryUpdateMessage local,
        GroupTelemetryUpdateMessage remote,
        long now) =>
        GroupDirectionIndicatorProjector.TryProjectAuthenticatedDirect(
            local,
            remote,
            PlayerRole.Evader,
            now,
            out _);

    private static double ProjectBearing(
        GroupTelemetryUpdateMessage local,
        GroupTelemetryUpdateMessage remote,
        long now)
    {
        Equal(true, GroupDirectionIndicatorProjector.TryProjectAuthenticatedDirect(
            local,
            remote,
            PlayerRole.Evader,
            now,
            out var projection));
        return projection.RelativeBearingDegrees;
    }

    private static GroupTelemetryUpdateMessage GroupTelemetry(
        string participantId,
        long timestampMicroseconds,
        float x,
        float y,
        float yawDegrees = 0f) =>
        new(
            SessionId: "group-session",
            ParticipantId: participantId,
            Sequence: 1,
            HostTimestampMicroseconds: timestampMicroseconds,
            X: x,
            Y: y,
            Z: 0f,
            IsValid: true,
            MapId: "test-map",
            SessionEpoch: 1,
            Boundary: PositionBoundary.None,
            OrientationValid: true,
            PitchDegrees: 0f,
            YawDegrees: yawDegrees,
            RollDegrees: 0f);
}
