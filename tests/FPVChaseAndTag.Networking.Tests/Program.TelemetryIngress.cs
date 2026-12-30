using System.Buffers.Binary;
using System.Net;
using System.Net.Sockets;
using System.Numerics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using FPVChaseAndTag.Core.Gameplay;
using FPVChaseAndTag.Networking.Protocol;
using FPVChaseAndTag.Networking.Replication;
using FPVChaseAndTag.Networking.Security;
using FPVChaseAndTag.Networking.Telemetry;
using FPVChaseAndTag.Networking.Testing;
using FPVChaseAndTag.Networking.Timing;
using FPVChaseAndTag.Networking.Transport;
using Valve.Sockets;

partial class Program
{
    static void TelemetryIngressAccepts()
    {
        var ingress = new TelemetryIngress(TestData.SessionId, "CLIENT", SynchronizedClock());
        Assert.True(ingress.TryAccept(NewTelemetry(1, 1_600), 2_100, out var accepted, out var error), error);
        Assert.Equal(new Vector3(1, 2, 3), accepted.Update.PositionMeters);
        Assert.Equal(2_050L, accepted.HostTimestampMicroseconds);
        Assert.True(accepted.Update.TimingUncertaintyMicroseconds >= 50);
    }

    static void TelemetryIngressRejectsSequenceReplay()
    {
        var ingress = new TelemetryIngress(TestData.SessionId, "CLIENT", SynchronizedClock());
        Assert.True(ingress.TryAccept(NewTelemetry(2, 1_600), 2_100, out _, out _));
        Assert.False(ingress.TryAccept(NewTelemetry(2, 1_601), 2_101, out _, out _));
        Assert.False(ingress.TryAccept(NewTelemetry(1, 1_602), 2_102, out _, out _));
    }

    static void TelemetryIngressRejectsAge()
    {
        var stale = new TelemetryIngress(TestData.SessionId, "CLIENT", SynchronizedClock());
        Assert.False(stale.TryAccept(NewTelemetry(1, 1_000), 2_000_000, out _, out _));
        var future = new TelemetryIngress(TestData.SessionId, "CLIENT", SynchronizedClock());
        Assert.False(future.TryAccept(NewTelemetry(1, 1_000_000), 1_000, out _, out _));
    }

    static void TelemetryIngressHandlesExtremeTimestamps()
    {
        var ingress = new TelemetryIngress(TestData.SessionId, "CLIENT", ZeroOffsetClock());
        Assert.True(ingress.TryAccept(
            NewTelemetry(1, long.MaxValue),
            long.MaxValue,
            out var accepted,
            out var error), error);
        Assert.Equal(long.MaxValue, accepted.HostTimestampMicroseconds);

        var invalidClock = new TelemetryIngress(TestData.SessionId, "CLIENT", ZeroOffsetClock());
        Assert.False(invalidClock.TryAccept(NewTelemetry(1, 0), -1, out _, out var invalidError));
        Assert.Equal("host monotonic timestamp is invalid", invalidError);
    }

    static void TelemetryIngressRejectsIdentityMismatch()
    {
        var ingress = new TelemetryIngress(TestData.SessionId, "OTHER", SynchronizedClock());
        Assert.False(ingress.TryAccept(NewTelemetry(1, 1_600), 2_100, out _, out _));
    }

    static void TelemetryIngressPreservesSpatialJump()
    {
        var ingress = new TelemetryIngress(TestData.SessionId, "CLIENT", SynchronizedClock());
        Assert.True(ingress.TryAccept(NewTelemetry(1, 1_600), 2_100, out _, out _));
        Assert.True(ingress.TryAccept(NewTelemetry(2, 1_700) with
        {
            TrajectoryGeneration = 2,
            Boundary = PositionBoundary.SpatialJump,
        }, 2_200, out var accepted, out _));
        Assert.Equal(PositionBoundary.SpatialJump, accepted.Update.Boundary);
    }

    static void TelemetryIngressTurnsSequenceHoleIntoGap()
    {
        var ingress = new TelemetryIngress(TestData.SessionId, "CLIENT", SynchronizedClock());
        Assert.True(ingress.TryAccept(NewTelemetry(1, 1_600), 2_100, out _, out _));
        Assert.True(ingress.TryAccept(NewTelemetry(3, 1_700), 2_200, out var accepted, out _));
        Assert.Equal(PositionBoundary.Gap, accepted.Update.Boundary);
    }

    static void TelemetryIngressRecoversLostBoundaryPacket()
    {
        var ingress = new TelemetryIngress(TestData.SessionId, "CLIENT", SynchronizedClock());
        Assert.True(ingress.TryAccept(NewTelemetry(1, 1_600), 2_100, out _, out _));

        // Generation 2 / sequence 2 represented the one-shot boundary packet but
        // was lost on the expiring telemetry channel. Repeating the generation is
        // sufficient for the host to infer a conservative gap on sequence 3.
        Assert.True(ingress.TryAccept(NewTelemetry(3, 1_800) with
        {
            TrajectoryGeneration = 2,
            Boundary = PositionBoundary.None,
        }, 2_300, out var recovered, out _));
        Assert.Equal(PositionBoundary.Gap, recovered.Update.Boundary);

        Assert.True(ingress.TryAccept(NewTelemetry(4, 1_900) with
        {
            TrajectoryGeneration = 2,
            Boundary = PositionBoundary.None,
        }, 2_400, out var continued, out _));
        Assert.Equal(PositionBoundary.None, continued.Update.Boundary);
    }

    static void TelemetryIngressRebasesNonMonotonicMapping()
    {
        var clock = new ClockSyncEstimator();
        for (var index = 0; index < 4; index++)
        {
            Assert.True(clock.TryAddSample(1_000 + index, 1_000 + index, 1_000 + index, 1_000 + index, out _));
        }
        var ingress = new TelemetryIngress(TestData.SessionId, "CLIENT", clock);
        Assert.True(ingress.TryAccept(NewTelemetry(1, 100_000), 100_000, out var initial, out var initialError), initialError);
        Assert.Equal(PositionBoundary.None, initial.Update.Boundary);

        // Gradual accepted refreshes move the median mapping backwards by 10 ms.
        for (var index = 0; index < 5; index++)
        {
            Assert.True(clock.TryAddSample(20_000 + index, 10_000 + index, 10_000 + index, 20_000 + index, out _));
        }
        Assert.Equal(-10_000L, clock.EstimatedHostMinusClientMicroseconds);

        Assert.True(ingress.TryAccept(NewTelemetry(2, 105_000), 105_000, out var rebased, out var error), error);
        Assert.Equal(PositionBoundary.Gap, rebased.Update.Boundary);
        Assert.Equal(100_001L, rebased.HostTimestampMicroseconds);

        Assert.True(ingress.TryAccept(NewTelemetry(3, 115_000), 115_000, out var recovered, out error), error);
        Assert.Equal(PositionBoundary.None, recovered.Update.Boundary);
        Assert.Equal(105_000L, recovered.HostTimestampMicroseconds);
    }

    static void TelemetryIngressRebasesMappingLacuna()
    {
        var clock = ZeroOffsetClock();
        var ingress = new TelemetryIngress(TestData.SessionId, "CLIENT", clock);
        Assert.True(ingress.TryAccept(NewTelemetry(1, 100_000), 100_000, out _, out var initialError), initialError);

        for (var index = 0; index < 5; index++)
        {
            Assert.True(clock.TryAddSample(20_000 + index, 35_000 + index, 35_000 + index, 20_000 + index, out _));
        }
        Assert.Equal(15_000L, clock.EstimatedHostMinusClientMicroseconds);

        Assert.True(ingress.TryAccept(NewTelemetry(2, 140_000), 155_000, out var rebased, out var error), error);
        Assert.Equal(PositionBoundary.Gap, rebased.Update.Boundary);
        Assert.Equal(155_000L, rebased.HostTimestampMicroseconds);
    }

    static void TelemetryIngressKeepsSmallMappingAdjustmentContinuous()
    {
        var clock = ZeroOffsetClock();
        var ingress = new TelemetryIngress(TestData.SessionId, "CLIENT", clock);
        Assert.True(ingress.TryAccept(NewTelemetry(1, 100_000), 100_000, out _, out var initialError), initialError);

        for (var index = 0; index < 5; index++)
        {
            Assert.True(clock.TryAddSample(20_000 + index, 25_000 + index, 25_000 + index, 20_000 + index, out _));
        }
        Assert.Equal(5_000L, clock.EstimatedHostMinusClientMicroseconds);

        Assert.True(ingress.TryAccept(NewTelemetry(2, 140_000), 145_000, out var continuous, out var error), error);
        Assert.Equal(PositionBoundary.None, continuous.Update.Boundary);
        Assert.Equal(145_000L, continuous.HostTimestampMicroseconds);
    }

    static ClockSyncEstimator ZeroOffsetClock()
    {
        var clock = new ClockSyncEstimator();
        for (var index = 0; index < 4; index++)
        {
            Assert.True(clock.TryAddSample(1_000 + index, 1_000 + index, 1_000 + index, 1_000 + index, out _));
        }
        return clock;
    }

}
