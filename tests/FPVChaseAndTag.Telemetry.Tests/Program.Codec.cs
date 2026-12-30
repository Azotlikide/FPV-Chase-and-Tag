using System.Buffers.Binary;
using System.Numerics;
using FPVChaseAndTag.Core.Timing;
using FPVChaseAndTag.Telemetry;

partial class Program
{
    static TelemetryFrame CreateFrame(
        uint sequence = 7,
        uint epoch = 42,
        uint spawn = 1,
        string? map = "TestMap",
        Vector3? position = null,
        Vector3? velocity = null) => new(
            TelemetryFrameCodec.CurrentProtocolVersion,
            sequence,
            TelemetryState.PositionValid | TelemetryState.VelocityValid | TelemetryState.MapKnown | TelemetryState.InFlightWorld,
            epoch,
            spawn,
            123_456,
            position ?? new Vector3(100, -250, 1_000),
            velocity ?? new Vector3(10, 20, -30),
            map);

    static void FrameRoundTrip()
    {
        var expected = CreateFrame();
        Assert.True(TelemetryFrameCodec.TryDecode(TelemetryFrameCodec.Encode(expected), out var actual, out var error), error.ToString());
        Assert.Equal(expected, actual);
    }

    static void ExtendedFrameRoundTrip()
    {
        var actors = new TelemetryActorSet(
            new TelemetryActorObservation(
                17,
                TelemetryActorState.PositionValid | TelemetryActorState.OrientationValid |
                    TelemetryActorState.PlayerControlled,
                new Vector3(400, -500, 600),
                new Vector3(-4, 90, 12)),
            new TelemetryActorObservation(
                18,
                TelemetryActorState.PositionValid | TelemetryActorState.PlayerControlled,
                new Vector3(-700, 800, 900),
                Vector3.Zero));
        var expected = CreateFrame() with
        {
            State = CreateFrame().State | TelemetryState.OrientationValid |
                TelemetryState.DroneIdentityKnown | TelemetryState.RemoteActorsObserved,
            RotationDegrees = new Vector3(-12.5f, 179.25f, 2),
            DroneId = "drone-v1-0123456789abcdef01234567",
            DroneDisplayName = "Air 75 II Racing",
            DroneProfileGeneration = 3,
            RemoteActors = actors,
        };

        Assert.True(TelemetryFrameCodec.TryDecode(
            TelemetryFrameCodec.Encode(expected), out var actual, out var error), error.ToString());
        Assert.Equal(expected, actual);
        var sample = TelemetryNormalizer.Normalize(actual!, 42, false, TelemetryDiscontinuity.None);
        Assert.True(sample.OrientationValid);
        Assert.Equal(expected.RotationDegrees, sample.RotationDegrees);
        Assert.Equal(expected.DroneId, sample.DroneId);
        Assert.Equal(2, sample.RemoteActors!.Count);
    }

    static void LegacyFrameRemainsReadable()
    {
        var expected = CreateFrame(sequence: 21) with { ProtocolVersion = TelemetryFrameCodec.LegacyProtocolVersion };
        var bytes = TelemetryFrameCodec.Encode(expected);
        Assert.Equal(TelemetryFrameCodec.LegacyFrameSize, bytes.Length);
        Assert.True(TelemetryFrameCodec.TryDecode(bytes, out var actual, out var error), error.ToString());
        Assert.Equal(expected, actual);
        using var fixture = new TelemetryFileFixture(bytes, bytes);
        Assert.True(UncrashedTelemetryFileReader.TryReadLatest(fixture.Path, out actual, out var readError), readError.ToString());
        Assert.Equal(expected, actual);
    }

    static void UnknownDronePreservesFlightFrames()
    {
        var unknown = CreateFrame(sequence: 51) with
        {
            State = CreateFrame().State | TelemetryState.OrientationValid,
            RotationDegrees = new Vector3(-10, 20, 30),
        };
        var before = unknown with
        {
            Sequence = 50,
            State = unknown.State | TelemetryState.DroneIdentityKnown,
            DroneId = "drone-v1-0123456789abcdef01234567",
            DroneDisplayName = "Air 75 II Racing",
            DroneProfileGeneration = 2,
        };
        using var cleared = new TelemetryFileFixture(before, unknown);
        Assert.True(UncrashedTelemetryFileReader.TryReadLatest(cleared.Path, out var latest, out _));
        Assert.Equal(unknown, latest);
        var sample = TelemetryNormalizer.Normalize(latest!, 51, false, TelemetryDiscontinuity.None);
        Assert.True(sample.PositionValid);
        Assert.True(sample.OrientationValid);

        var after = before with
        {
            Sequence = 52,
            DroneId = "drone-v1-89abcdef0123456789abcdef",
            DroneDisplayName = "Air 65 II Champion",
            DroneProfileGeneration = 4,
        };
        using var recovered = new TelemetryFileFixture(unknown, after);
        Assert.True(UncrashedTelemetryFileReader.TryReadLatest(recovered.Path, out latest, out _));
        Assert.Equal(after, latest);
    }

    static void NewestSlotWins()
    {
        using var fixture = new TelemetryFileFixture(CreateFrame(sequence: 10), CreateFrame(sequence: 11));
        Assert.True(UncrashedTelemetryFileReader.TryReadLatest(fixture.Path, out var frame, out var error), error.ToString());
        Assert.Equal(11u, frame!.Sequence);
    }

    static void SequenceWrapSelectsZero()
    {
        using var fixture = new TelemetryFileFixture(CreateFrame(sequence: uint.MaxValue), CreateFrame(sequence: 0));
        Assert.True(UncrashedTelemetryFileReader.TryReadLatest(fixture.Path, out var frame, out var error), error.ToString());
        Assert.Equal(0u, frame!.Sequence);
    }

    static void TornNewestSlotFallsBack()
    {
        var oldFrame = TelemetryFrameCodec.Encode(CreateFrame(sequence: 10));
        var tornFrame = TelemetryFrameCodec.Encode(CreateFrame(sequence: 11));
        tornFrame[40] ^= 0x55;
        using var fixture = new TelemetryFileFixture(oldFrame, tornFrame);
        Assert.True(UncrashedTelemetryFileReader.TryReadLatest(fixture.Path, out var frame, out var error), error.ToString());
        Assert.Equal(10u, frame!.Sequence);
    }

    static void MixedEpochSlotsWaitForRestart()
    {
        using var fixture = new TelemetryFileFixture(CreateFrame(sequence: 900, epoch: 7), CreateFrame(sequence: 1, epoch: 8));
        Assert.False(UncrashedTelemetryFileReader.TryReadLatest(fixture.Path, out var frame, out var error));
        Assert.True(frame is null);
        Assert.Equal(TelemetryReadError.NoValidFrame, error);
        fixture.WriteSlot(0, CreateFrame(sequence: 2, epoch: 8));
        Assert.True(UncrashedTelemetryFileReader.TryReadLatest(fixture.Path, out frame, out error), error.ToString());
        Assert.Equal(8u, frame!.SessionEpoch);
        Assert.Equal(2u, frame.Sequence);
    }

    static void AmbiguousSlotOrderingRejected()
    {
        foreach (var second in new[] { CreateFrame(sequence: 9, map: "AnotherMap"), CreateFrame(sequence: 0x8000_0009) })
        {
            using var fixture = new TelemetryFileFixture(CreateFrame(sequence: 9), second);
            Assert.False(UncrashedTelemetryFileReader.TryReadLatest(fixture.Path, out var frame, out var error));
            Assert.True(frame is null);
            Assert.Equal(TelemetryReadError.NoValidFrame, error);
        }
    }

    static void ManagedFileSizeMustMatchName()
    {
        using var fixture = new TelemetryPathFixture();
        var current = fixture.WriteManifest(useExpectedOutput: true);
        var legacy = fixture.WriteManifest(useExpectedOutput: true, legacy: true);
        var v2 = TelemetryFrameCodec.Encode(CreateFrame());
        var v1 = TelemetryFrameCodec.Encode(CreateFrame() with { ProtocolVersion = TelemetryFrameCodec.LegacyProtocolVersion });
        File.WriteAllBytes(current, [.. v1, .. v1]);
        File.WriteAllBytes(legacy, [.. v2, .. v2]);
        Assert.False(UncrashedTelemetryFileReader.TryReadLatest(current, out _, out var error));
        Assert.Equal(TelemetryReadError.TruncatedFile, error);
        Assert.False(UncrashedTelemetryFileReader.TryReadLatest(legacy, out _, out error));
        Assert.Equal(TelemetryReadError.TruncatedFile, error);
        File.WriteAllBytes(current, [.. v2, .. v2]);
        File.WriteAllBytes(legacy, [.. v1, .. v1]);
        Assert.True(UncrashedTelemetryFileReader.TryReadLatest(current, out _, out _));
        Assert.True(UncrashedTelemetryFileReader.TryReadLatest(legacy, out _, out _));
    }

    static void TruncatedFileRejected()
    {
        var path = System.IO.Path.GetTempFileName();
        try
        {
            File.WriteAllBytes(path, new byte[12]);
            Assert.False(UncrashedTelemetryFileReader.TryReadLatest(path, out _, out var error));
            Assert.Equal(TelemetryReadError.TruncatedFile, error);
        }
        finally
        {
            File.Delete(path);
        }
    }

    static void ProtocolMismatchRejected()
    {
        var bytes = TelemetryFrameCodec.Encode(CreateFrame());
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(4, 2), 99);
        Assert.False(TelemetryFrameCodec.TryDecode(bytes, out _, out var error));
        Assert.Equal(TelemetryDecodeError.UnsupportedProtocol, error);
    }

    static void NonFinitePositionRejected()
    {
        var bytes = TelemetryFrameCodec.Encode(CreateFrame());
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(32, 4), BitConverter.SingleToInt32Bits(float.NaN));
        RecomputeChecksum(bytes);
        Assert.False(TelemetryFrameCodec.TryDecode(bytes, out _, out var error));
        Assert.Equal(TelemetryDecodeError.NonFiniteNumber, error);
    }

    static void ImplausiblePositionRejected()
    {
        var bytes = TelemetryFrameCodec.Encode(CreateFrame());
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(32, 4), BitConverter.SingleToInt32Bits(10_000_001));
        RecomputeChecksum(bytes);
        Assert.False(TelemetryFrameCodec.TryDecode(bytes, out _, out var error));
        Assert.Equal(TelemetryDecodeError.ImplausiblePosition, error);
    }

    static void NonFiniteOrientationRejected()
    {
        var frame = CreateFrame() with
        {
            State = CreateFrame().State | TelemetryState.OrientationValid,
            RotationDegrees = new Vector3(float.NaN, 0, 0),
        };
        var bytes = new byte[TelemetryFrameCodec.FrameSize];
        var valid = CreateFrame() with
        {
            State = CreateFrame().State | TelemetryState.OrientationValid,
            RotationDegrees = new Vector3(1, 2, 3),
        };
        TelemetryFrameCodec.Encode(valid).CopyTo(bytes, 0);
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(56, 4), BitConverter.SingleToInt32Bits(frame.RotationDegrees.X));
        RecomputeChecksum(bytes);
        Assert.False(TelemetryFrameCodec.TryDecode(bytes, out _, out var error));
        Assert.Equal(TelemetryDecodeError.NonFiniteNumber, error);
    }

    static void DuplicateRemoteActorTokenRejected()
    {
        var actor = new TelemetryActorObservation(
            7,
            TelemetryActorState.PositionValid | TelemetryActorState.PlayerControlled,
            new Vector3(1, 2, 3),
            Vector3.Zero);
        var frame = CreateFrame() with
        {
            State = CreateFrame().State | TelemetryState.RemoteActorsObserved,
            RemoteActors = new TelemetryActorSet(actor, actor),
        };
        var threw = false;
        try
        {
            _ = TelemetryFrameCodec.Encode(frame);
        }
        catch (ArgumentOutOfRangeException)
        {
            threw = true;
        }
        Assert.True(threw);
    }

    static void PartialDroneIdentityRejected()
    {
        var frame = CreateFrame() with { DroneDisplayName = "Air 75 II Racing" };
        var threw = false;
        try
        {
            _ = TelemetryFrameCodec.Encode(frame);
        }
        catch (ArgumentOutOfRangeException)
        {
            threw = true;
        }
        Assert.True(threw);
    }

    static void PunctuationOnlyDroneIdentityRejected()
    {
        var valid = CreateFrame() with
        {
            State = CreateFrame().State | TelemetryState.DroneIdentityKnown,
            DroneId = "drone-v1-0123456789abcdef01234567",
            DroneDisplayName = "Air 65 II Champion",
            DroneProfileGeneration = 1,
        };

        foreach (var rejected in new[] { "*", "-", "+", "•" })
        {
            var threw = false;
            try
            {
                _ = TelemetryFrameCodec.Encode(valid with { DroneDisplayName = rejected });
            }
            catch (ArgumentOutOfRangeException)
            {
                threw = true;
            }
            Assert.True(threw, $"Telemetry encoded hostile drone name '{rejected}'.");
        }

        var bytes = TelemetryFrameCodec.Encode(valid);
        bytes.AsSpan(160, TelemetryFrameCodec.MaximumDroneDisplayNameBytes).Clear();
        bytes[160] = (byte)'*';
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(72, 2), 1);
        RecomputeChecksum(bytes);
        Assert.False(TelemetryFrameCodec.TryDecode(bytes, out _, out var error));
        Assert.Equal(TelemetryDecodeError.InvalidDroneIdentity, error);

        foreach (var accepted in new[]
        {
            "1",
            "2.5",
            "Freestyle",
            "X-Class",
            "5 inch Freestyle",
            "Air 65 II Champion",
            "2.5\" Kayou Mini",
            "Mobula8",
        })
        {
            var frame = valid with { DroneDisplayName = accepted };
            Assert.True(TelemetryFrameCodec.TryDecode(
                TelemetryFrameCodec.Encode(frame), out var decoded, out error), error.ToString());
            Assert.Equal(accepted, decoded!.DroneDisplayName);
        }
    }

    static void UnknownTelemetryStateRejected()
    {
        var bytes = TelemetryFrameCodec.Encode(CreateFrame());
        BinaryPrimitives.WriteUInt32LittleEndian(
            bytes.AsSpan(12, 4),
            BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(12, 4)) | 0x8000_0000u);
        RecomputeChecksum(bytes);
        Assert.False(TelemetryFrameCodec.TryDecode(bytes, out _, out var error));
        Assert.Equal(TelemetryDecodeError.InvalidState, error);
    }

    static void MapFlagMismatchRejected()
    {
        var bytes = TelemetryFrameCodec.Encode(CreateFrame());
        var state = BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(12, 4));
        BinaryPrimitives.WriteUInt32LittleEndian(
            bytes.AsSpan(12, 4),
            state & ~(uint)TelemetryState.MapKnown);
        RecomputeChecksum(bytes);
        Assert.False(TelemetryFrameCodec.TryDecode(bytes, out _, out var error));
        Assert.Equal(TelemetryDecodeError.InvalidState, error);
    }

    static void ReservedBytesRejected()
    {
        var bytes = TelemetryFrameCodec.Encode(CreateFrame());
        bytes[90] = 1;
        RecomputeChecksum(bytes);
        Assert.False(TelemetryFrameCodec.TryDecode(bytes, out _, out var error));
        Assert.Equal(TelemetryDecodeError.NonZeroReservedData, error);
    }

    static void UnflaggedMotionRejected()
    {
        foreach (var version in new[] { TelemetryFrameCodec.LegacyProtocolVersion, TelemetryFrameCodec.CurrentProtocolVersion })
        {
            var frame = CreateFrame() with { ProtocolVersion = version };
            foreach (var flag in new[] { TelemetryState.PositionValid, TelemetryState.VelocityValid })
            {
                var data = TelemetryFrameCodec.Encode(frame);
                var state = frame.State & ~flag;
                BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(12), (uint)state);
                var crcOffset = data.Length - 12;
                BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(crcOffset), Crc32.Compute(data.AsSpan(0, crcOffset)));
                Assert.False(TelemetryFrameCodec.TryDecode(data, out _, out var error));
                Assert.Equal(TelemetryDecodeError.InvalidState, error);

                var rejected = false;
                try
                {
                    TelemetryFrameCodec.Encode(frame with { State = state });
                }
                catch (ArgumentOutOfRangeException)
                {
                    rejected = true;
                }
                Assert.True(rejected);
            }

            var idle = frame with
            {
                State = TelemetryState.None,
                SpawnGeneration = 0,
                MapId = null,
                PositionCentimeters = Vector3.Zero,
                VelocityCentimetersPerSecond = Vector3.Zero,
            };
            Assert.True(TelemetryFrameCodec.TryDecode(TelemetryFrameCodec.Encode(idle), out var decoded, out _));
            Assert.Equal(idle, decoded);
        }
    }

}
