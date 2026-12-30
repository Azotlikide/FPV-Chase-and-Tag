using System.Buffers.Binary;
using System.IO.Compression;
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
    static void ProtocolRoundTripsTelemetry()
    {
        var telemetry = NewTelemetry(7, 2_000);
        var bytes = ProtocolCodec.Encode(telemetry, 44, ProtocolChannel.ExpiringTelemetry);
        Assert.True(ProtocolCodec.TryDecode(bytes, out var envelope, out var error), error);
        Assert.Equal(44UL, envelope.Sequence);
        Assert.Equal(telemetry, (TelemetryMessage)envelope.Message);
    }

    static void ProtocolRoundTripsExpiringState()
    {
        var message = new StateUpdateMessage(
            NewState(7) with { HostTimelineTimestampMicroseconds = 12_345 },
            RequiresAcknowledgement: false);
        var bytes = ProtocolCodec.Encode(message, 45, ProtocolChannel.ExpiringState);
        Assert.True(ProtocolCodec.TryDecode(bytes, out var envelope, out var error), error);
        Assert.Equal(ProtocolChannel.ExpiringState, envelope.Channel);
        Assert.Equal(false, ((StateUpdateMessage)envelope.Message).RequiresAcknowledgement);

        var reliable = ProtocolCodec.Encode(
            message with { RequiresAcknowledgement = true },
            46,
            ProtocolChannel.ReliableControl);
        Assert.True(ProtocolCodec.TryDecode(reliable, out var reliableEnvelope, out error), error);
        Assert.Equal(true, ((StateUpdateMessage)reliableEnvelope.Message).RequiresAcknowledgement);
        Assert.Throws<InvalidOperationException>(() => ProtocolCodec.Encode(
            message,
            47,
            ProtocolChannel.ReliableControl));
        Assert.Throws<InvalidOperationException>(() => ProtocolCodec.Encode(
            message with { RequiresAcknowledgement = true },
            48,
            ProtocolChannel.ExpiringState));
        var hostileBytes = bytes.ToArray();
        var hostileJson = Encoding.UTF8.GetString(hostileBytes, ProtocolCodec.HeaderLength, hostileBytes.Length - ProtocolCodec.HeaderLength)
            .Replace("\"requiresAcknowledgement\":false", "\"requiresAcknowledgement\":true ", StringComparison.Ordinal);
        Assert.Equal(hostileBytes.Length - ProtocolCodec.HeaderLength, Encoding.UTF8.GetByteCount(hostileJson));
        Encoding.UTF8.GetBytes(hostileJson, hostileBytes.AsSpan(ProtocolCodec.HeaderLength));
        Assert.False(ProtocolCodec.TryDecode(hostileBytes, out _, out var hostileError));
        Assert.Equal("message payload does not match its channel", hostileError);
        Assert.Throws<InvalidOperationException>(() =>
            ProtocolCodec.Encode(new ErrorMessage("test"), 49, ProtocolChannel.ExpiringState));
    }

    static void ProtocolRoundTripsSynchronizedStart()
    {
        IProtocolMessage[] messages =
        [
            new StartReadinessProbeMessage("MATCH", 1),
            new StartReadinessAcknowledgementMessage("MATCH", 1),
            new StartScheduleMessage("MATCH", 1, 1_000_000, 4_000_000),
            new StartScheduleAcknowledgementMessage("MATCH", 1, 1_000_000),
        ];
        ulong sequence = 100;
        foreach (var message in messages)
        {
            var encoded = message switch
            {
                StartReadinessProbeMessage item => ProtocolCodec.Encode(item, ++sequence, ProtocolChannel.ReliableControl),
                StartReadinessAcknowledgementMessage item => ProtocolCodec.Encode(item, ++sequence, ProtocolChannel.ReliableControl),
                StartScheduleMessage item => ProtocolCodec.Encode(item, ++sequence, ProtocolChannel.ReliableControl),
                StartScheduleAcknowledgementMessage item => ProtocolCodec.Encode(item, ++sequence, ProtocolChannel.ReliableControl),
                _ => throw new InvalidOperationException(),
            };
            Assert.True(ProtocolCodec.TryDecode(encoded, out var envelope, out var error), error);
            Assert.Equal(message.GetType(), envelope.Message.GetType());
        }

        var hostile = ProtocolCodec.Encode(
            new StartScheduleMessage("MATCH", 1, 4_000_000, 3_000_000),
            ++sequence,
            ProtocolChannel.ReliableControl);
        Assert.False(ProtocolCodec.TryDecode(hostile, out _, out _));
    }

    static void ProtocolRejectsTruncation()
    {
        var bytes = ProtocolCodec.Encode(new ErrorMessage("test"), 1, ProtocolChannel.ReliableControl);
        Assert.False(ProtocolCodec.TryDecode(bytes.AsSpan(0, bytes.Length - 1), out _, out _));
    }

    static void ProtocolRejectsUnknownVersion()
    {
        var bytes = ProtocolCodec.Encode(new ErrorMessage("test"), 1, ProtocolChannel.ReliableControl);
        bytes[4] = 99;
        Assert.False(ProtocolCodec.TryDecode(bytes, out _, out _));
    }

    static void ProtocolRejectsUnknownType()
    {
        var bytes = ProtocolCodec.Encode(new ErrorMessage("test"), 1, ProtocolChannel.ReliableControl);
        bytes[5] = 255;
        Assert.False(ProtocolCodec.TryDecode(bytes, out _, out _));
    }

    static void ProtocolRejectsWrongChannel()
    {
        var bytes = ProtocolCodec.Encode(new ErrorMessage("test"), 1, ProtocolChannel.ReliableControl);
        bytes[6] = (byte)ProtocolChannel.ExpiringTelemetry;
        Assert.False(ProtocolCodec.TryDecode(bytes, out _, out _));
    }

    static void ProtocolRejectsUnknownJsonField()
    {
        var bytes = ProtocolCodec.Encode(new ErrorMessage("test"), 1, ProtocolChannel.ReliableControl);
        var json = Encoding.UTF8.GetString(bytes.AsSpan(ProtocolCodec.HeaderLength));
        var mutated = json[..^1] + ",\"unexpected\":1}";
        var payload = Encoding.UTF8.GetBytes(mutated);
        Array.Resize(ref bytes, ProtocolCodec.HeaderLength + payload.Length);
        payload.CopyTo(bytes, ProtocolCodec.HeaderLength);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(16), (uint)payload.Length);
        Assert.False(ProtocolCodec.TryDecode(bytes, out _, out _));
    }

    static void ProtocolRejectsHostileAvatar()
    {
        var notAnImage = Convert.ToBase64String([0x01, 0x02, 0x03, 0x04]);
        var malformed = new SecureJoinRequestMessage(
            "0123456789abcdef0123456789abcdef",
            "MATCH",
            "CLIENT",
            "Friend",
            notAnImage);
        var bytes = ProtocolCodec.Encode(malformed, 1, ProtocolChannel.ReliableControl);
        Assert.False(ProtocolCodec.TryDecode(bytes, out _, out _));

        Assert.False(AvatarPayload.IsValidOptional(new string('A', AvatarPayload.MaximumEncodedCharacters + 4)));
    }

    static void ProtocolRejectsUnboundedRematchReturn()
    {
        var configuration = new MatchConfigurationMessage(
            "0123456789abcdef0123456789abcdef",
            "MATCH",
            "HOST",
            "CLIENT",
            "Host",
            "Friend",
            1.5f,
            2_000,
            3f,
            3_000,
            300,
            "HOST",
            RequiresRealTelemetry: true,
            RematchAutoReturnSeconds: 4);
        var tooShort = ProtocolCodec.Encode(configuration, 1, ProtocolChannel.ReliableControl);
        Assert.False(ProtocolCodec.TryDecode(tooShort, out _, out _));

        var tooLong = ProtocolCodec.Encode(
            configuration with { RematchAutoReturnSeconds = 31 },
            2,
            ProtocolChannel.ReliableControl);
        Assert.False(ProtocolCodec.TryDecode(tooLong, out _, out _));

        var invalidRotations = ProtocolCodec.Encode(
            configuration with
            {
                GameMode = ChaseAndTagGameMode.Infection,
                InfectionRotationCount = 0,
            },
            3,
            ProtocolChannel.ReliableControl);
        Assert.False(ProtocolCodec.TryDecode(invalidRotations, out _, out _));
        invalidRotations = ProtocolCodec.Encode(
            configuration with
            {
                GameMode = ChaseAndTagGameMode.Infection,
                InfectionRotationCount = 4,
            },
            4,
            ProtocolChannel.ReliableControl);
        Assert.False(ProtocolCodec.TryDecode(invalidRotations, out _, out _));
    }

    static void ProtocolRejectsNonFiniteTelemetry()
    {
        var bytes = ProtocolCodec.Encode(NewTelemetry(1, 1_000), 1, ProtocolChannel.ExpiringTelemetry);
        var json = Encoding.UTF8.GetString(bytes.AsSpan(ProtocolCodec.HeaderLength)).Replace("\"x\":1", "\"x\":\"NaN\"", StringComparison.Ordinal);
        var payload = Encoding.UTF8.GetBytes(json);
        Array.Resize(ref bytes, ProtocolCodec.HeaderLength + payload.Length);
        payload.CopyTo(bytes, ProtocolCodec.HeaderLength);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(16), (uint)payload.Length);
        Assert.False(ProtocolCodec.TryDecode(bytes, out _, out _));
    }

    static void ProtocolRoundTripsDroneProfileAndOrientation()
    {
        var oriented = NewTelemetry(7, 2_000) with
        {
            OrientationValid = true,
            PitchDegrees = -45.5f,
            YawDegrees = 179.25f,
            RollDegrees = 12.75f,
        };
        var telemetryBytes = ProtocolCodec.Encode(oriented, 1, ProtocolChannel.ExpiringTelemetry);
        Assert.True(ProtocolCodec.TryDecode(telemetryBytes, out var telemetryEnvelope, out var telemetryError), telemetryError);
        Assert.Equal(oriented, (TelemetryMessage)telemetryEnvelope.Message);

        var image = CreatePng(96, 96);
        var hash = Convert.ToHexString(SHA256.HashData(image));
        var profile = new DroneProfileUpdateMessage(
            TestData.SessionId,
            "CLIENT",
            "drone-v1-0123456789abcdef01234567",
            "Air 75 II Racing",
            4,
            image,
            hash);
        var profileBytes = ProtocolCodec.Encode(profile, 2, ProtocolChannel.ReliableControl);
        Assert.True(ProtocolCodec.TryDecode(profileBytes, out var profileEnvelope, out var profileError), profileError);
        var decoded = (DroneProfileUpdateMessage)profileEnvelope.Message;
        Assert.True(decoded.HasIdentity);
        Assert.Equal(profile.DroneId, decoded.DroneId);
        Assert.Equal(profile.DisplayName, decoded.DisplayName);
        Assert.Equal(profile.ProfileGeneration, decoded.ProfileGeneration);
        Assert.True(decoded.ThumbnailPng!.SequenceEqual(image));
        Assert.Equal(hash, decoded.ThumbnailSha256);
        Assert.True(ProtocolCodec.IsAllowedFromClient(ProtocolMessageType.DroneProfileUpdate));
        Assert.True(ProtocolCodec.IsAllowedFromHost(ProtocolMessageType.DroneProfileUpdate));

        var numericProfile = profile with
        {
            DroneId = "drone-v1-89abcdef0123456789abcdef",
            DisplayName = "1",
            ProfileGeneration = 5,
        };
        var numericBytes = ProtocolCodec.Encode(numericProfile, 3, ProtocolChannel.ReliableControl);
        Assert.True(ProtocolCodec.TryDecode(numericBytes, out var numericEnvelope, out var numericError), numericError);
        Assert.Equal("1", ((DroneProfileUpdateMessage)numericEnvelope.Message).DisplayName);

        var cleared = new DroneProfileUpdateMessage(TestData.SessionId, "CLIENT", string.Empty, string.Empty, 6);
        var clearedBytes = ProtocolCodec.Encode(cleared, 4, ProtocolChannel.ReliableControl);
        Assert.True(ProtocolCodec.TryDecode(clearedBytes, out var clearedEnvelope, out var clearedError), clearedError);
        Assert.Equal(cleared, (DroneProfileUpdateMessage)clearedEnvelope.Message);
        Assert.False(((DroneProfileUpdateMessage)clearedEnvelope.Message).HasIdentity);
    }

    static void ProtocolRejectsHostileDroneProfiles()
    {
        var validImage = CreatePng(128, 128);
        var valid = new DroneProfileUpdateMessage(
            TestData.SessionId,
            "CLIENT",
            "drone-v1-0123456789abcdef01234567",
            "Air 75 II Racing",
            1,
            validImage,
            Convert.ToHexString(SHA256.HashData(validImage)));

        Reject(valid with { ThumbnailSha256 = new string('0', 64) }, 10);
        Reject(valid with { DroneId = "drone-v1-0123456789ABCDEF01234567" }, 11);
        Reject(valid with { DisplayName = "Air\u202E Racing" }, 12);
        Reject(valid with { DisplayName = "*" }, 19);
        Reject(valid with { ThumbnailPng = null }, 13);
        var oversizedDimensions = CreatePng(129, 128);
        Reject(valid with
        {
            ThumbnailPng = oversizedDimensions,
            ThumbnailSha256 = Convert.ToHexString(SHA256.HashData(oversizedDimensions)),
        }, 14);

        var oversized = new byte[DroneProfilePayload.MaximumThumbnailBytes + 1];
        validImage.CopyTo(oversized, 0);
        Reject(valid with
        {
            ThumbnailPng = oversized,
            ThumbnailSha256 = Convert.ToHexString(SHA256.HashData(oversized)),
        }, 15);

        Reject(valid with { ThumbnailPng = null, ThumbnailSha256 = null, ProfileGeneration = 0 }, 16);
        Reject(valid with { ThumbnailPng = null, ThumbnailSha256 = new string('0', 64) }, 17);
        Reject(valid with { DroneId = string.Empty, DisplayName = string.Empty }, 20);
        var cleared = new DroneProfileUpdateMessage(TestData.SessionId, "CLIENT", string.Empty, string.Empty, 2);
        Reject(cleared with { DisplayName = "Unexpected name" }, 21);
        Reject(cleared with { DroneId = null! }, 22);
        Reject(cleared with { DisplayName = null! }, 23);
        Reject(cleared with { ProfileGeneration = 0 }, 24);
        Reject(cleared with { ThumbnailSha256 = valid.ThumbnailSha256 }, 25);

        var invalidOrientation = NewTelemetry(8, 3_000) with
        {
            OrientationValid = false,
            YawDegrees = 1,
        };
        var invalidOrientationBytes = ProtocolCodec.Encode(
            invalidOrientation,
            18,
            ProtocolChannel.ExpiringTelemetry);
        Assert.False(ProtocolCodec.TryDecode(invalidOrientationBytes, out _, out _));

        static void Reject(DroneProfileUpdateMessage message, ulong sequence)
        {
            var bytes = ProtocolCodec.Encode(message, sequence, ProtocolChannel.ReliableControl);
            Assert.False(ProtocolCodec.TryDecode(bytes, out _, out _));
        }
    }

    private static byte[] CreatePng(uint width, uint height)
    {
        using var image = new MemoryStream();
        image.Write([137, 80, 78, 71, 13, 10, 26, 10]);
        var header = new byte[13];
        BinaryPrimitives.WriteUInt32BigEndian(header.AsSpan(0, 4), width);
        BinaryPrimitives.WriteUInt32BigEndian(header.AsSpan(4, 4), height);
        header[8] = 8;
        header[9] = 6;
        WriteChunk(image, "IHDR"u8, header);

        var rowLength = checked(1 + ((int)width * 4));
        var scanlines = new byte[checked(rowLength * (int)height)];
        using var compressed = new MemoryStream();
        using (var deflater = new ZLibStream(compressed, CompressionLevel.SmallestSize, leaveOpen: true))
        {
            deflater.Write(scanlines);
        }
        WriteChunk(image, "IDAT"u8, compressed.ToArray());
        WriteChunk(image, "IEND"u8, []);
        return image.ToArray();

        static void WriteChunk(MemoryStream destination, ReadOnlySpan<byte> type, ReadOnlySpan<byte> data)
        {
            Span<byte> length = stackalloc byte[4];
            BinaryPrimitives.WriteUInt32BigEndian(length, (uint)data.Length);
            destination.Write(length);
            destination.Write(type);
            destination.Write(data);
            Span<byte> crc = stackalloc byte[4];
            BinaryPrimitives.WriteUInt32BigEndian(crc, PngCrc32(type, data));
            destination.Write(crc);
        }

        static uint PngCrc32(ReadOnlySpan<byte> type, ReadOnlySpan<byte> data)
        {
            var crc = uint.MaxValue;
            Update(type);
            Update(data);
            return ~crc;

            void Update(ReadOnlySpan<byte> bytes)
            {
                foreach (var value in bytes)
                {
                    crc ^= value;
                    for (var bit = 0; bit < 8; bit++)
                    {
                        crc = (crc & 1) != 0 ? 0xEDB88320u ^ (crc >> 1) : crc >> 1;
                    }
                }
            }
        }
    }

    static void ProtocolBoundsGameModesAndCaptureRadii()
    {
        var configuration = NewConfiguration("Host") with
        {
            GameMode = ChaseAndTagGameMode.Infection,
            EasyHunterEnabled = true,
            EasyHunterMaximumRadiusMeters = 4f,
            EasyHunterRampMilliseconds = 30_000,
            ScoreGapEasyHunterEnabled = true,
            ScoreGapEasyHunterMaximumRadiusMeters = 6f,
            ScoreGapEasyHunterFullAssistGapMilliseconds = 120_000,
            RearmDistanceMeters = 7f,
            PlayerCaptureRadii = [
                new PlayerCaptureRadiusConfiguration("HOST", 2f),
                new PlayerCaptureRadiusConfiguration("CLIENT", 3f),
            ],
        };
        Assert.True(ProtocolCodec.TryDecode(
            ProtocolCodec.Encode(configuration, 1, ProtocolChannel.ReliableControl),
            out var decodedEnvelope,
            out var validError), validError);
        var decoded = (MatchConfigurationMessage)decodedEnvelope.Message;
        Assert.True(decoded.ScoreGapEasyHunterEnabled);
        Assert.Equal(6f, decoded.ScoreGapEasyHunterMaximumRadiusMeters);
        Assert.Equal(120_000, decoded.ScoreGapEasyHunterFullAssistGapMilliseconds);

        var duplicate = configuration with
        {
            PlayerCaptureRadii = [
                new PlayerCaptureRadiusConfiguration("CLIENT", 2f),
                new PlayerCaptureRadiusConfiguration("CLIENT", 3f),
            ],
        };
        Assert.False(ProtocolCodec.TryDecode(
            ProtocolCodec.Encode(duplicate, 2, ProtocolChannel.ReliableControl),
            out _,
            out _));
        Assert.False(ProtocolCodec.TryDecode(
            ProtocolCodec.Encode(
                configuration with { EasyHunterMaximumRadiusMeters = 2.5f },
                3,
                ProtocolChannel.ReliableControl),
            out _,
            out _));
        Assert.False(ProtocolCodec.TryDecode(
            ProtocolCodec.Encode(
                configuration with { PlayerCaptureRadii = [new("INVALID PARTICIPANT", 2f)] },
                4,
                ProtocolChannel.ReliableControl),
            out _,
            out _));
        Assert.False(ProtocolCodec.TryDecode(
            ProtocolCodec.Encode(
                configuration with { ScoreGapEasyHunterMaximumRadiusMeters = 2.5f },
                5,
                ProtocolChannel.ReliableControl),
            out _,
            out _));
        Assert.False(ProtocolCodec.TryDecode(
            ProtocolCodec.Encode(
                configuration with { ScoreGapEasyHunterFullAssistGapMilliseconds = 0 },
                6,
                ProtocolChannel.ReliableControl),
            out _,
            out _));
        Assert.False(ProtocolCodec.TryDecode(
            ProtocolCodec.Encode(
                configuration with { RearmDistanceMeters = 5.5f },
                7,
                ProtocolChannel.ReliableControl),
            out _,
            out _));
    }

    static void ProtocolRejectsAmbiguousUnicodeText()
    {
        var canonical = NewConfiguration("Caf\u00E9 Pilot");
        Assert.True(ProtocolCodec.TryDecode(
            ProtocolCodec.Encode(canonical, 1, ProtocolChannel.ReliableControl),
            out _,
            out var canonicalError), canonicalError);

        var hostileNames = new[]
        {
            "Cafe\u0301 Pilot", // Not NFC.
            "Pilot\u00A0One",  // Non-breaking space separator.
            "Pilot\u2028One",  // Unicode line separator.
            "Pilot\u200BOne",  // Zero-width format character.
            "Pilot\u202EOne",  // Bidi override.
        };
        ulong sequence = 1;
        foreach (var hostileName in hostileNames)
        {
            var bytes = ProtocolCodec.Encode(
                NewConfiguration(hostileName),
                ++sequence,
                ProtocolChannel.ReliableControl);
            Assert.False(ProtocolCodec.TryDecode(bytes, out _, out _));
        }
    }

    static MatchConfigurationMessage NewConfiguration(string hostDisplayName) => new(
        "0123456789abcdef0123456789abcdef",
        "MATCH",
        "HOST",
        "CLIENT",
        hostDisplayName,
        "Friend Pilot",
        1.5f,
        2_000,
        3f,
        3_000,
        300,
        "HOST",
        RequiresRealTelemetry: true,
        RematchAutoReturnSeconds: 10);

}
