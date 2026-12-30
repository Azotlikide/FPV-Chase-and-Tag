using System.Buffers.Binary;
using System.Numerics;
using FPVChaseAndTag.Core.Timing;
using FPVChaseAndTag.Telemetry;

partial class Program
{
    static void CoordinatesNormalizeToMeters()
    {
        var sample = TelemetryNormalizer.Normalize(CreateFrame(), 99, false, TelemetryDiscontinuity.Started);
        Assert.Equal(new Vector3(1, -2.5f, 10), sample.PositionMeters);
        Assert.Equal(new Vector3(0.1f, 0.2f, -0.3f), sample.VelocityMetersPerSecond);
        Assert.False(sample.IsSimulation);
    }

    static void SessionChangeBreaksContinuity()
    {
        var clock = new FakeClock();
        var tracker = new TelemetryContinuityTracker(clock, TimeSpan.FromMilliseconds(250));
        Assert.Equal(TelemetryDiscontinuity.Started, tracker.Observe(CreateFrame(epoch: 1), 0));
        Assert.Equal(TelemetryDiscontinuity.SessionChanged, tracker.Observe(CreateFrame(sequence: 8, epoch: 2), 1));
    }

    static void RespawnBreaksContinuity()
    {
        var tracker = new TelemetryContinuityTracker(new FakeClock(), TimeSpan.FromMilliseconds(250));
        tracker.Observe(CreateFrame(spawn: 1), 0);
        Assert.Equal(TelemetryDiscontinuity.Respawn, tracker.Observe(CreateFrame(sequence: 8, spawn: 2), 1));
    }

    static void MapChangeBreaksContinuity()
    {
        var tracker = new TelemetryContinuityTracker(new FakeClock(), TimeSpan.FromMilliseconds(250));
        tracker.Observe(CreateFrame(map: "MapA"), 0);
        Assert.Equal(TelemetryDiscontinuity.MapChanged, tracker.Observe(CreateFrame(sequence: 8, map: "MapB"), 1));
    }

    static void MapChangeTakesPriorityOverRespawn()
    {
        var tracker = new TelemetryContinuityTracker(new FakeClock(), TimeSpan.FromMilliseconds(250));
        tracker.Observe(CreateFrame(map: "MapA", spawn: 1), 0);
        Assert.Equal(
            TelemetryDiscontinuity.MapChanged,
            tracker.Observe(CreateFrame(sequence: 8, map: "MapB", spawn: 2), 1));
    }

    static void LongGapBreaksContinuity()
    {
        var tracker = new TelemetryContinuityTracker(new FakeClock(), TimeSpan.FromMilliseconds(250));
        tracker.Observe(CreateFrame(), 0);
        Assert.Equal(TelemetryDiscontinuity.Gap, tracker.Observe(CreateFrame(sequence: 8), 251));
    }

    static void ReceiverGapAndMapBoundaries()
    {
        var tracker = new TelemetryContinuityTracker(new FakeClock(), TimeSpan.FromMilliseconds(250));
        var frame = CreateFrame(sequence: 90, map: "MapA");
        var unknown = frame with { Sequence = 92, MapId = null, State = frame.State & ~TelemetryState.MapKnown };
        Assert.Equal(TelemetryDiscontinuity.Started, tracker.Observe(frame, 100));
        Assert.Equal(TelemetryDiscontinuity.None,
            tracker.Observe(frame with { Sequence = 91, SourceTimestampMicroseconds = 0 }, 350));
        Assert.Equal(TelemetryDiscontinuity.MapChanged, tracker.Observe(unknown, 380));
        Assert.Equal(TelemetryDiscontinuity.MapChanged, tracker.Observe(CreateFrame(sequence: 93, map: "MapB"), 400));
        Assert.Equal(TelemetryDiscontinuity.Gap, tracker.Observe(CreateFrame(sequence: 94, map: "MapB"), 651));
    }

    static void MissingSequenceBreaksContinuity()
    {
        var tracker = new TelemetryContinuityTracker(new FakeClock(), TimeSpan.FromMilliseconds(250));
        tracker.Observe(CreateFrame(sequence: 10), 10);
        Assert.Equal(TelemetryDiscontinuity.Gap, tracker.Observe(CreateFrame(sequence: 12), 20));
    }

    static void ReceiverClockRollbackBreaksContinuity()
    {
        var tracker = new TelemetryContinuityTracker(new FakeClock(), TimeSpan.FromMilliseconds(250));
        tracker.Observe(CreateFrame(sequence: 10), 10);
        Assert.Equal(TelemetryDiscontinuity.Gap, tracker.Observe(CreateFrame(sequence: 11), 9));
    }

    static void SequenceWrapPreservesContinuity()
    {
        var tracker = new TelemetryContinuityTracker(new FakeClock(), TimeSpan.FromMilliseconds(250));
        tracker.Observe(CreateFrame(sequence: uint.MaxValue), 10);
        Assert.Equal(TelemetryDiscontinuity.None, tracker.Observe(CreateFrame(sequence: 0), 20));
    }

    static void RecomputeChecksum(byte[] bytes) =>
        BinaryPrimitives.WriteUInt32LittleEndian(
            bytes.AsSpan(500, 4),
            Crc32.Compute(bytes.AsSpan(0, TelemetryFrameCodec.ProtectedPrefixSize)));

    static void PositionValidityRecoveryBreaksContinuity()
    {
        var tracker = new TelemetryContinuityTracker(new FakeClock(), TimeSpan.FromMilliseconds(250));
        tracker.Observe(CreateFrame(sequence: 1), 0);
        var invalid = CreateFrame(sequence: 2) with { State = TelemetryState.MapKnown };
        Assert.Equal(TelemetryDiscontinuity.Gap, tracker.Observe(invalid, 30));
        Assert.Equal(TelemetryDiscontinuity.Gap, tracker.Observe(CreateFrame(sequence: 3), 60));
    }

    static void SpatialJumpBreaksContinuity()
    {
        var tracker = new TelemetryContinuityTracker(new FakeClock(), TimeSpan.FromMilliseconds(250));
        tracker.Observe(CreateFrame(position: Vector3.Zero), 0);
        Assert.Equal(
            TelemetryDiscontinuity.SpatialJump,
            tracker.Observe(CreateFrame(sequence: 8, position: new Vector3(1_000, 0, 0)), 30));
    }

    static void FastPlausibleMotionKeepsContinuity()
    {
        var tracker = new TelemetryContinuityTracker(new FakeClock(), TimeSpan.FromMilliseconds(250));
        tracker.Observe(CreateFrame(position: Vector3.Zero), 0);
        Assert.Equal(
            TelemetryDiscontinuity.None,
            tracker.Observe(CreateFrame(sequence: 8, position: new Vector3(400, 0, 0)), 30));
    }

}
