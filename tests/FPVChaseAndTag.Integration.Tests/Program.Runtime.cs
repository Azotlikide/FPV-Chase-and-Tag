using System.Numerics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using FPVChaseAndTag.Core.Gameplay;
using FPVChaseAndTag.Integration;
using FPVChaseAndTag.Networking.Protocol;
using FPVChaseAndTag.Networking.Security;
using FPVChaseAndTag.Networking.Timing;
using FPVChaseAndTag.Networking.Transport;
using FPVChaseAndTag.Telemetry;
using Valve.Sockets;

partial class Program
{
    static void ClientProjectsAuthoritativeTimeline()
    {
        var state = new AuthoritativeState(
            "MATCH",
            10,
            MatchPhase.Running,
            "HOST",
            0,
            TimeSpan.FromSeconds(1).Ticks,
            TimeSpan.FromSeconds(9).Ticks,
            MapId,
            [
                new AuthoritativePlayerState("HOST", "Host", PlayerRole.Hunter, 0, 0, 0, 0, 0),
                new AuthoritativePlayerState(
                    "CLIENT",
                    "Friend",
                    PlayerRole.Evader,
                    TimeSpan.FromSeconds(1).Ticks,
                    0,
                    0,
                    0,
                    0)
                {
                    TotalActiveEscapeTicks = TimeSpan.FromSeconds(1).Ticks,
                    HasActiveAttempt = true,
                },
            ],
            null,
            HostTimelineTimestampMicroseconds: 1_000_000);

        var projected = PrivateMatchStateSnapshot.FromClient(state, 1_250_000);
        Equal(TimeSpan.FromMilliseconds(1_250), projected.RunningElapsed);
        Equal(TimeSpan.FromMilliseconds(8_750), projected.MatchRemaining);
        var client = projected.Players.Single(player => player.ParticipantId == "CLIENT");
        Equal(TimeSpan.FromMilliseconds(1_250), client.CurrentEscape);
        Equal(TimeSpan.FromMilliseconds(1_250), client.TotalEscape);
    }

    static void RuntimeDetectsHighSpeedCapture()
    {
        var runtime = Runtime(out _);
        runtime.ReportClientReady(new ReadyUpdateMessage(SessionId, "CLIENT", true, true, MapId, 1));
        runtime.RequestStart();
        SubmitPair(runtime, 1, 1_000, -5, 5);
        Equal(MatchPhase.Running, runtime.Snapshot.Phase);
        SubmitPair(runtime, 2, 101_000, 5, -5);
        Equal(new PlayerId("CLIENT"), runtime.Snapshot.Hunter);
        Equal(1, runtime.Events.Count(item => item.Kind == GameEventKind.Capture));
    }

    static void RuntimeRejectsCaptureAcrossSpatialJump()
    {
        var runtime = Runtime(out _);
        runtime.ReportClientReady(new ReadyUpdateMessage(SessionId, "CLIENT", true, true, MapId, 1));
        runtime.RequestStart();
        SubmitPair(runtime, 1, 1_000, -10, 10);
        Equal(MatchPhase.Running, runtime.Snapshot.Phase);

        True(runtime.SubmitLocalTelemetry(Sample(2, -9), 2_000, out var localError), localError);
        True(runtime.SubmitClientTelemetry(
            Remote(2, 1_500, 0, MapId) with
            {
                TrajectoryGeneration = 2,
                Boundary = PositionBoundary.SpatialJump,
            },
            2_000,
            out var boundaryError), boundaryError);
        True(runtime.SubmitClientTelemetry(Remote(3, 2_500, -9, MapId) with
        {
            TrajectoryGeneration = 2,
            Boundary = PositionBoundary.SpatialJump,
        }, 2_500, out var remoteError), remoteError);
        Equal(SynchronizedFrameStatus.Ready, runtime.Advance(2_000));
        Equal(MatchPhase.Paused, runtime.Snapshot.Phase);
        Equal(0, runtime.Events.Count(item => item.Kind == GameEventKind.Capture));

        True(runtime.SubmitLocalTelemetry(Sample(3, -8), 3_000, out localError), localError);
        Equal(SynchronizedFrameStatus.Ready, runtime.Advance(3_000));
        Equal(MatchPhase.Running, runtime.Snapshot.Phase);
        Equal(0, runtime.Events.Count(item => item.Kind == GameEventKind.Capture));
    }

    static void RuntimeRebasesAcrossInvalidSameMapTelemetry()
    {
        var runtime = Runtime(out _);
        runtime.ReportClientReady(new ReadyUpdateMessage(SessionId, "CLIENT", true, true, MapId, 1));
        runtime.RequestStart();
        SubmitPair(runtime, 1, 1_000, -10, 10);

        var invalid = Sample(2, 0) with
        {
            PositionValid = false,
            Discontinuity = TelemetryDiscontinuity.None,
        };
        True(runtime.SubmitLocalTelemetry(invalid, 2_000, out var localError), localError);
        True(runtime.SubmitClientTelemetry(Remote(2, 2_000, -9, MapId), 2_000, out var remoteError), remoteError);
        Equal(SynchronizedFrameStatus.Ready, runtime.Advance(2_000));
        Equal(MatchPhase.Paused, runtime.Snapshot.Phase);

        var recovered = Sample(3, 9) with { Discontinuity = TelemetryDiscontinuity.Gap };
        True(runtime.SubmitLocalTelemetry(recovered, 3_000, out localError), localError);
        True(runtime.SubmitClientTelemetry(Remote(3, 3_000, -8, MapId), 3_000, out remoteError), remoteError);
        Equal(SynchronizedFrameStatus.Ready, runtime.Advance(3_000));
        Equal(MatchPhase.Paused, runtime.Snapshot.Phase);

        True(runtime.SubmitLocalTelemetry(Sample(4, 8), 4_000, out localError), localError);
        True(runtime.SubmitClientTelemetry(Remote(4, 4_000, -7, MapId), 4_000, out remoteError), remoteError);
        Equal(SynchronizedFrameStatus.Ready, runtime.Advance(4_000));
        Equal(MatchPhase.Running, runtime.Snapshot.Phase);
        Equal(0, runtime.Events.Count(item => item.Kind == GameEventKind.Capture));
    }

    static void RuntimeRebasesAcrossClockMappingChange()
    {
        var runtime = Runtime(out var clock);
        runtime.ReportClientReady(new ReadyUpdateMessage(SessionId, "CLIENT", true, true, MapId, 1));
        runtime.RequestStart();
        SubmitPair(runtime, 1, 100_000, -5, 5);
        Equal(MatchPhase.Running, runtime.Snapshot.Phase);

        // Periodic refreshes move the estimated client-to-host mapping backwards.
        // The next otherwise-valid sample must become a Gap marker rather than
        // being joined to the old segment or silently discarded as non-monotonic.
        for (var index = 0; index < 5; index++)
        {
            True(clock.TryAddSample(20_000 + index, 10_000 + index, 10_000 + index, 20_000 + index, out _));
        }
        Equal(-10_000L, clock.EstimatedHostMinusClientMicroseconds);

        True(runtime.SubmitLocalTelemetry(Sample(2, -4), 105_000, out var localError), localError);
        True(runtime.SubmitClientTelemetry(Remote(2, 105_000, 4, MapId), 105_000, out var remoteError), remoteError);
        Equal(SynchronizedFrameStatus.Ready, runtime.Advance(105_000));
        Equal(MatchPhase.Paused, runtime.Snapshot.Phase);
        Equal(0, runtime.Events.Count(item => item.Kind == GameEventKind.Capture));

        True(runtime.SubmitLocalTelemetry(Sample(3, -3), 115_000, out localError), localError);
        True(runtime.SubmitClientTelemetry(Remote(3, 125_000, 3, MapId), 115_000, out remoteError), remoteError);
        Equal(SynchronizedFrameStatus.Ready, runtime.Advance(115_000));
        Equal(MatchPhase.Running, runtime.Snapshot.Phase);
        Equal(0, runtime.Events.Count(item => item.Kind == GameEventKind.Capture));
    }

    static void RuntimeRefusesMapMismatch()
    {
        var runtime = Runtime(out _);
        runtime.ReportClientReady(new ReadyUpdateMessage(SessionId, "CLIENT", true, true, "/Game/Other", 1));
        runtime.RequestStart();
        True(runtime.SubmitLocalTelemetry(Sample(1, 0, map: MapId), 1_000, out _));
        True(runtime.SubmitClientTelemetry(Remote(1, 1_000, 0, "/Game/Other"), 1_000, out _));
        Equal(SynchronizedFrameStatus.Ready, runtime.Advance(1_000));
        True(runtime.Snapshot.Phase is MatchPhase.Lobby or MatchPhase.Ready);
    }

    static void RuntimePausesOnStaleTelemetry()
    {
        var runtime = Runtime(out _);
        runtime.ReportClientReady(new ReadyUpdateMessage(SessionId, "CLIENT", true, true, MapId, 1));
        runtime.RequestStart();
        SubmitPair(runtime, 1, 1_000, -5, 5);
        Equal(MatchPhase.Running, runtime.Snapshot.Phase);
        Equal(SynchronizedFrameStatus.Stale, runtime.Advance(700_000));
        Equal(MatchPhase.Paused, runtime.Snapshot.Phase);
    }

    static void AuthoritativeStateCarriesCompleteStatistics()
    {
        var runtime = Runtime(out _);
        runtime.ReportClientReady(new ReadyUpdateMessage(SessionId, "CLIENT", true, true, MapId, 1));
        runtime.RequestStart();
        SubmitPair(runtime, 1, 1_000, -5, 5);
        SubmitPair(runtime, 2, 101_000, 5, -5);
        var state = runtime.CreateAuthoritativeState();
        var encoded = ProtocolCodec.Encode(new StateUpdateMessage(state), 1, ProtocolChannel.ReliableControl);
        True(ProtocolCodec.TryDecode(encoded, out var decoded, out var error), error);
        var decodedState = ((StateUpdateMessage)decoded.Message).State;
        var player = decodedState.Players.Single(item => item.PlayerId == "CLIENT");
        Equal(1, player.CapturesSuffered);
        Equal(1, player.CompletedAttempts);
        True(player.TotalActiveEscapeTicks > 0);
        var projected = PrivateMatchStateSnapshot.FromClient(decodedState).Players
            .Single(item => item.ParticipantId == "CLIENT");
        Equal(TimeSpan.FromTicks(player.TotalActiveEscapeTicks), projected.TotalEscape);
    }

}
