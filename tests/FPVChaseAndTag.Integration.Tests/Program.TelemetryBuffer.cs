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
    static void ProtocolRoundTrips()
    {
        IProtocolMessage[] messages =
        [
            new SecureJoinRequestMessage(SessionId, "MATCH", "CLIENT", "Friend", ValidAvatar()),
            Options().ToConfiguration(),
            (Options() with { InitialHunterId = PrivateMatchOptions.RandomHunterId }).ToConfiguration(),
            new ReadyUpdateMessage(SessionId, "CLIENT", true, true, "/Game/LEVELS/Test", 1),
        ];
        ulong sequence = 0;
        foreach (var message in messages)
        {
            var encoded = message switch
            {
                SecureJoinRequestMessage item => ProtocolCodec.Encode(item, ++sequence, ProtocolChannel.ReliableControl),
                MatchConfigurationMessage item => ProtocolCodec.Encode(item, ++sequence, ProtocolChannel.ReliableControl),
                ReadyUpdateMessage item => ProtocolCodec.Encode(item, ++sequence, ProtocolChannel.ReliableControl),
                _ => throw new InvalidOperationException(),
            };
            True(ProtocolCodec.TryDecode(encoded, out var envelope, out var error), error);
            Equal(message.GetType(), envelope.Message.GetType());
        }
    }

    static void BufferInterpolatesCommonTime()
    {
        var buffer = Buffer();
        Add(buffer, "HOST", 1, 1_000, -2);
        Add(buffer, "HOST", 2, 2_000, 2);
        Add(buffer, "CLIENT", 1, 500, 4);
        Add(buffer, "CLIENT", 2, 2_500, 0);
        Equal(SynchronizedFrameStatus.Ready, buffer.TryBuildFrame(2_100, out var frame));
        Equal(2_000L, frame.HostTimestampMicroseconds);
        Equal(2f, frame.Positions.Single(item => item.PlayerId.Value == "HOST").PositionMeters.X);
        Equal(1f, frame.Positions.Single(item => item.PlayerId.Value == "CLIENT").PositionMeters.X);
    }

    static void BufferRejectsBoundaryBridge()
    {
        var buffer = Buffer();
        Add(buffer, "HOST", 1, 1_000, 0);
        Add(buffer, "HOST", 2, 2_000, 1);
        Add(buffer, "CLIENT", 1, 500, 0, PositionBoundary.SpatialJump);
        Add(buffer, "CLIENT", 2, 2_500, 1);
        Equal(SynchronizedFrameStatus.Ready, buffer.TryBuildFrame(2_100, out var frame));
        Equal(PositionBoundary.SpatialJump, frame.Positions
            .Single(item => item.PlayerId.Value == "CLIENT").Boundary);
    }

    static void BufferSurfacesAsynchronousBoundary()
    {
        var buffer = Buffer();
        Add(buffer, "HOST", 1, 1_000, -10);
        Add(buffer, "CLIENT", 1, 1_000, 10);
        Equal(SynchronizedFrameStatus.Ready, buffer.TryBuildFrame(1_000, out _));

        Add(buffer, "HOST", 2, 2_000, -9);
        Add(buffer, "CLIENT", 2, 1_500, 0, PositionBoundary.SpatialJump);
        Add(buffer, "CLIENT", 3, 2_500, -9);

        Equal(SynchronizedFrameStatus.Ready, buffer.TryBuildFrame(2_000, out var boundaryFrame));
        Equal(PositionBoundary.SpatialJump, boundaryFrame.Positions
            .Single(item => item.PlayerId.Value == "CLIENT").Boundary);

        Add(buffer, "HOST", 3, 3_000, -8);
        Equal(SynchronizedFrameStatus.Ready, buffer.TryBuildFrame(3_000, out var recoveredFrame));
        Equal(true, recoveredFrame.Positions.All(item => item.Boundary == PositionBoundary.None));
    }

    static void BufferSurfacesTransientInvalidTelemetry()
    {
        var buffer = Buffer();
        Add(buffer, "HOST", 1, 1_000, -10);
        Add(buffer, "CLIENT", 1, 1_000, 10);
        Equal(SynchronizedFrameStatus.Ready, buffer.TryBuildFrame(1_000, out _));

        Add(buffer, "HOST", 2, 2_000, -9);
        True(buffer.TryAdd(Point("CLIENT", 2, 1_500, 0) with
        {
            Update = Point("CLIENT", 2, 1_500, 0).Update with { IsValid = false, MapId = null },
        }, out var invalidError), invalidError);
        Add(buffer, "CLIENT", 3, 2_500, -9, PositionBoundary.Gap);

        Equal(SynchronizedFrameStatus.Ready, buffer.TryBuildFrame(2_000, out var invalidFrame));
        Equal(false, invalidFrame.Positions.Single(item => item.PlayerId.Value == "CLIENT").IsValid);

        Add(buffer, "HOST", 3, 3_000, -8);
        Equal(SynchronizedFrameStatus.Ready, buffer.TryBuildFrame(3_000, out var recoveryFrame));
        Equal(PositionBoundary.Gap, recoveryFrame.Positions
            .Single(item => item.PlayerId.Value == "CLIENT").Boundary);
    }

    static void BufferRejectsReplayAndStale()
    {
        var buffer = Buffer();
        Add(buffer, "HOST", 1, 1_000, 0);
        False(buffer.TryAdd(Point("HOST", 1, 1_001, 0), out _));
        Add(buffer, "CLIENT", 1, 1_000, 0);
        Equal(SynchronizedFrameStatus.Stale, buffer.TryBuildFrame(600_001, out _));
    }

    static void BufferRematchRequiresFreshSamples()
    {
        var buffer = Buffer();
        Add(buffer, "HOST", 5, 1_000, -5);
        Add(buffer, "CLIENT", 7, 1_000, 5);
        Equal(SynchronizedFrameStatus.Ready, buffer.TryBuildFrame(1_000, out _));

        buffer.ResetForRematch();
        Equal(SynchronizedFrameStatus.AwaitingSamples, buffer.TryBuildFrame(2_000, out _));
        False(buffer.TryAdd(Point("HOST", 5, 2_000, -4), out _));
        False(buffer.TryAdd(Point("CLIENT", 7, 2_000, 4), out _));
        Add(buffer, "HOST", 6, 2_000, -4);
        Add(buffer, "CLIENT", 8, 2_000, 4);
        Equal(SynchronizedFrameStatus.Ready, buffer.TryBuildFrame(2_000, out var frame));
        Equal(2_000L, frame.HostTimestampMicroseconds);
    }

    static void HostRejectsSimulation()
    {
        var runtime = Runtime(out _);
        False(runtime.SubmitLocalTelemetry(Sample(1, 0, simulation: true), 1_000, out _));
    }

    static void BufferedTimestampPreservesCollectionAge()
    {
        Equal(1_963_000L, PrivateMatchHostSession.MapBufferedTimestamp(
            2_000_000,
            TimeSpan.FromMilliseconds(37)));
        Equal(0L, PrivateMatchHostSession.MapBufferedTimestamp(
            20_000,
            TimeSpan.FromMilliseconds(37)));
    }

    static void ClientRejectsSimulation()
    {
        var runtime = new PrivateMatchClientRuntime(Options());
        Throws<InvalidOperationException>(() => runtime.CreateTelemetry(Sample(1, 0, simulation: true), 1_000));
        Throws<InvalidOperationException>(() => runtime.CreateReadyUpdate(Sample(1, 0, simulation: true), true));
    }

    static void ClientRepeatsGenerationButNotBoundary()
    {
        var runtime = new PrivateMatchClientRuntime(Options());
        var initial = runtime.CreateTelemetry(Sample(1, -5), 1_000);
        var boundary = runtime.CreateTelemetry(Sample(2, 0) with
        {
            Discontinuity = TelemetryDiscontinuity.SpatialJump,
        }, 2_000);
        var repeated = runtime.CreateTelemetry(Sample(3, 5), 3_000);

        Equal(1UL, initial.TrajectoryGeneration);
        Equal(2UL, boundary.TrajectoryGeneration);
        Equal(PositionBoundary.SpatialJump, boundary.Boundary);
        Equal(2UL, repeated.TrajectoryGeneration);
        Equal(PositionBoundary.None, repeated.Boundary);
    }

}
