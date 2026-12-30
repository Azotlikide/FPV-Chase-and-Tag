using System.Buffers.Binary;
using System.Globalization;
using System.Numerics;
using System.Text;
using FPVChaseAndTag.Core.Profiles;

namespace FPVChaseAndTag.Telemetry;

public static class TelemetryFrameCodec
{
    public const ushort LegacyProtocolVersion = 1;
    public const ushort CurrentProtocolVersion = 2;
    public const int LegacyFrameSize = 128;
    public const int LegacyFileSize = LegacyFrameSize * 2;
    public const int FrameSize = 512;
    public const int FileSize = FrameSize * 2;
    public const int ProtectedPrefixSize = 500;
    public const int MaximumMapIdBytes = 32;
    public const int MaximumDroneIdBytes = 48;
    public const int MaximumDroneDisplayNameBytes = 64;

    private const int LegacyProtectedPrefixSize = 116;
    private const int MapOffset = 80;
    private const int DroneIdOffset = 112;
    private const int DroneDisplayNameOffset = 160;
    private const int RemoteActorsOffset = 224;
    private const int RemoteActorSize = 32;
    private const int ReservedOffset = 448;
    private const int ReservedLength = 52;
    private const float MaximumAbsolutePositionCentimeters = 10_000_000f;
    private const float MaximumAbsoluteVelocityCentimetersPerSecond = 1_000_000f;
    private const float MaximumAbsoluteRotationDegrees = 180.001f;
    private const TelemetryState LegacyKnownStates =
        TelemetryState.PositionValid |
        TelemetryState.VelocityValid |
        TelemetryState.MapKnown |
        TelemetryState.InFlightWorld;
    private const TelemetryState KnownStates = LegacyKnownStates |
        TelemetryState.OrientationValid |
        TelemetryState.DroneIdentityKnown |
        TelemetryState.RemoteActorsObserved;
    private const TelemetryActorState KnownActorStates =
        TelemetryActorState.PositionValid |
        TelemetryActorState.OrientationValid |
        TelemetryActorState.PlayerControlled;
    private static readonly byte[] HeaderMagic = "FCT2"u8.ToArray();
    private static readonly byte[] FooterMagic = "END2"u8.ToArray();
    private static readonly byte[] LegacyHeaderMagic = "FCT1"u8.ToArray();
    private static readonly byte[] LegacyFooterMagic = "END1"u8.ToArray();
    private static readonly UTF8Encoding StrictUtf8 = new(false, true);

    public static bool TryDecode(
        ReadOnlySpan<byte> data,
        out TelemetryFrame? frame,
        out TelemetryDecodeError error)
    {
        if (data.Length == LegacyFrameSize)
        {
            return TryDecodeLegacy(data, out frame, out error);
        }

        if (data.Length == FrameSize)
        {
            return TryDecodeCurrent(data, out frame, out error);
        }

        frame = null;
        error = TelemetryDecodeError.WrongLength;
        return false;
    }

    /// <summary>Encodes deterministic test frames using their declared protocol version.</summary>
    public static byte[] Encode(TelemetryFrame frame)
    {
        ArgumentNullException.ThrowIfNull(frame);
        return frame.ProtocolVersion switch
        {
            CurrentProtocolVersion => EncodeCurrent(frame),
            LegacyProtocolVersion => EncodeLegacy(frame),
            _ => throw new ArgumentOutOfRangeException(nameof(frame), "Unsupported telemetry protocol version."),
        };
    }

    private static bool TryDecodeCurrent(
        ReadOnlySpan<byte> data,
        out TelemetryFrame? frame,
        out TelemetryDecodeError error)
    {
        frame = null;
        error = TelemetryDecodeError.None;

        if (!data[..4].SequenceEqual(HeaderMagic) || !data[508..512].SequenceEqual(FooterMagic))
        {
            error = TelemetryDecodeError.WrongMagic;
            return false;
        }

        if (BinaryPrimitives.ReadUInt16LittleEndian(data[4..6]) != CurrentProtocolVersion)
        {
            error = TelemetryDecodeError.UnsupportedProtocol;
            return false;
        }

        if (BinaryPrimitives.ReadUInt16LittleEndian(data[6..8]) != FrameSize)
        {
            error = TelemetryDecodeError.InvalidDeclaredSize;
            return false;
        }

        var sequence = BinaryPrimitives.ReadUInt32LittleEndian(data[8..12]);
        if (sequence != BinaryPrimitives.ReadUInt32LittleEndian(data[504..508]))
        {
            error = TelemetryDecodeError.SequenceMismatch;
            return false;
        }

        if (Crc32.Compute(data[..ProtectedPrefixSize]) != BinaryPrimitives.ReadUInt32LittleEndian(data[500..504]))
        {
            error = TelemetryDecodeError.ChecksumMismatch;
            return false;
        }

        var mapLength = BinaryPrimitives.ReadUInt16LittleEndian(data[68..70]);
        var droneIdLength = BinaryPrimitives.ReadUInt16LittleEndian(data[70..72]);
        var droneNameLength = BinaryPrimitives.ReadUInt16LittleEndian(data[72..74]);
        var actorCount = data[74];
        if (mapLength > MaximumMapIdBytes)
        {
            error = TelemetryDecodeError.InvalidMapLength;
            return false;
        }
        if (droneIdLength > MaximumDroneIdBytes || droneNameLength > MaximumDroneDisplayNameBytes)
        {
            error = TelemetryDecodeError.InvalidDroneIdentity;
            return false;
        }
        if (actorCount > TelemetryActorSet.MaximumActors)
        {
            error = TelemetryDecodeError.InvalidRemoteActor;
            return false;
        }

        if (data[75] != 0 || data[ReservedOffset..(ReservedOffset + ReservedLength)].IndexOfAnyExcept((byte)0) >= 0 ||
            HasNonZeroPadding(data.Slice(MapOffset, MaximumMapIdBytes), mapLength) ||
            HasNonZeroPadding(data.Slice(DroneIdOffset, MaximumDroneIdBytes), droneIdLength) ||
            HasNonZeroPadding(data.Slice(DroneDisplayNameOffset, MaximumDroneDisplayNameBytes), droneNameLength))
        {
            error = TelemetryDecodeError.NonZeroReservedData;
            return false;
        }

        var state = (TelemetryState)BinaryPrimitives.ReadUInt32LittleEndian(data[12..16]);
        var sessionEpoch = BinaryPrimitives.ReadUInt32LittleEndian(data[16..20]);
        var spawnGeneration = BinaryPrimitives.ReadUInt32LittleEndian(data[20..24]);
        var profileGeneration = BinaryPrimitives.ReadUInt32LittleEndian(data[76..80]);
        var identityPayloadPresent = droneIdLength > 0 || droneNameLength > 0 || profileGeneration > 0;
        var identityPayloadComplete = droneIdLength > 0 && droneNameLength > 0 && profileGeneration > 0;
        if ((state & ~KnownStates) != 0 ||
            state.HasFlag(TelemetryState.MapKnown) != (mapLength > 0) ||
            identityPayloadPresent != identityPayloadComplete ||
            state.HasFlag(TelemetryState.DroneIdentityKnown) != identityPayloadComplete ||
            state.HasFlag(TelemetryState.RemoteActorsObserved) != (actorCount > 0) ||
            state.HasFlag(TelemetryState.PositionValid) && (sessionEpoch == 0 || spawnGeneration == 0))
        {
            error = TelemetryDecodeError.InvalidState;
            return false;
        }

        var position = ReadVector3(data[32..44]);
        var velocity = ReadVector3(data[44..56]);
        var rotation = ReadVector3(data[56..68]);
        if (!ValidateVectors(position, velocity, rotation, state, out error))
        {
            return false;
        }

        if (!TryReadText(data.Slice(MapOffset, mapLength), false, out var mapId) ||
            !TryReadText(data.Slice(DroneIdOffset, droneIdLength), true, out var droneId) ||
            !TryReadText(data.Slice(DroneDisplayNameOffset, droneNameLength), false, out var droneName))
        {
            error = droneIdLength > 0 || droneNameLength > 0
                ? TelemetryDecodeError.InvalidDroneIdentity
                : TelemetryDecodeError.InvalidMapEncoding;
            return false;
        }

        if ((droneId is not null && !IsCanonicalDroneId(droneId)) ||
            (droneName is not null && !DroneProfileDisplayName.IsPlausible(droneName)))
        {
            error = TelemetryDecodeError.InvalidDroneIdentity;
            return false;
        }

        if (!TryDecodeRemoteActors(data, actorCount, out var remoteActors, out error))
        {
            return false;
        }

        frame = new TelemetryFrame(
            CurrentProtocolVersion,
            sequence,
            state,
            sessionEpoch,
            spawnGeneration,
            BinaryPrimitives.ReadUInt64LittleEndian(data[24..32]),
            position,
            velocity,
            mapId,
            rotation,
            droneId,
            droneName,
            profileGeneration,
            remoteActors);
        return true;
    }

    private static bool TryDecodeLegacy(
        ReadOnlySpan<byte> data,
        out TelemetryFrame? frame,
        out TelemetryDecodeError error)
    {
        frame = null;
        error = TelemetryDecodeError.None;
        if (!data[..4].SequenceEqual(LegacyHeaderMagic) || !data[124..128].SequenceEqual(LegacyFooterMagic))
        {
            error = TelemetryDecodeError.WrongMagic;
            return false;
        }
        if (BinaryPrimitives.ReadUInt16LittleEndian(data[4..6]) != LegacyProtocolVersion)
        {
            error = TelemetryDecodeError.UnsupportedProtocol;
            return false;
        }
        if (BinaryPrimitives.ReadUInt16LittleEndian(data[6..8]) != LegacyFrameSize)
        {
            error = TelemetryDecodeError.InvalidDeclaredSize;
            return false;
        }

        var sequence = BinaryPrimitives.ReadUInt32LittleEndian(data[8..12]);
        if (sequence != BinaryPrimitives.ReadUInt32LittleEndian(data[120..124]))
        {
            error = TelemetryDecodeError.SequenceMismatch;
            return false;
        }
        if (Crc32.Compute(data[..LegacyProtectedPrefixSize]) != BinaryPrimitives.ReadUInt32LittleEndian(data[116..120]))
        {
            error = TelemetryDecodeError.ChecksumMismatch;
            return false;
        }

        var mapLength = BinaryPrimitives.ReadUInt16LittleEndian(data[56..58]);
        if (mapLength > MaximumMapIdBytes)
        {
            error = TelemetryDecodeError.InvalidMapLength;
            return false;
        }
        if (data[90..116].IndexOfAnyExcept((byte)0) >= 0 ||
            HasNonZeroPadding(data.Slice(58, MaximumMapIdBytes), mapLength))
        {
            error = TelemetryDecodeError.NonZeroReservedData;
            return false;
        }

        var state = (TelemetryState)BinaryPrimitives.ReadUInt32LittleEndian(data[12..16]);
        var sessionEpoch = BinaryPrimitives.ReadUInt32LittleEndian(data[16..20]);
        var spawnGeneration = BinaryPrimitives.ReadUInt32LittleEndian(data[20..24]);
        if ((state & ~LegacyKnownStates) != 0 ||
            state.HasFlag(TelemetryState.MapKnown) != (mapLength > 0) ||
            state.HasFlag(TelemetryState.PositionValid) && (sessionEpoch == 0 || spawnGeneration == 0))
        {
            error = TelemetryDecodeError.InvalidState;
            return false;
        }

        var position = ReadVector3(data[32..44]);
        var velocity = ReadVector3(data[44..56]);
        if (!ValidateVectors(position, velocity, Vector3.Zero, state, out error))
        {
            return false;
        }
        if (!TryReadText(data.Slice(58, mapLength), false, out var mapId))
        {
            error = TelemetryDecodeError.InvalidMapEncoding;
            return false;
        }

        frame = new TelemetryFrame(
            LegacyProtocolVersion,
            sequence,
            state,
            sessionEpoch,
            spawnGeneration,
            BinaryPrimitives.ReadUInt64LittleEndian(data[24..32]),
            position,
            velocity,
            mapId);
        return true;
    }

    private static byte[] EncodeCurrent(TelemetryFrame frame)
    {
        var data = new byte[FrameSize];
        HeaderMagic.CopyTo(data, 0);
        BinaryPrimitives.WriteUInt16LittleEndian(data.AsSpan(4, 2), CurrentProtocolVersion);
        BinaryPrimitives.WriteUInt16LittleEndian(data.AsSpan(6, 2), FrameSize);
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(8, 4), frame.Sequence);
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(12, 4), (uint)frame.State);
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(16, 4), frame.SessionEpoch);
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(20, 4), frame.SpawnGeneration);
        BinaryPrimitives.WriteUInt64LittleEndian(data.AsSpan(24, 8), frame.SourceTimestampMicroseconds);
        WriteVector3(data.AsSpan(32, 12), frame.PositionCentimeters);
        WriteVector3(data.AsSpan(44, 12), frame.VelocityCentimetersPerSecond);
        WriteVector3(data.AsSpan(56, 12), frame.RotationDegrees);

        var mapBytes = GetTextBytes(frame.MapId, MaximumMapIdBytes, false, nameof(frame));
        var droneIdBytes = GetTextBytes(frame.DroneId, MaximumDroneIdBytes, true, nameof(frame));
        var droneNameBytes = GetTextBytes(frame.DroneDisplayName, MaximumDroneDisplayNameBytes, false, nameof(frame));
        var actorCount = ValidateForEncoding(frame, mapBytes.Length, droneIdBytes.Length, droneNameBytes.Length);

        BinaryPrimitives.WriteUInt16LittleEndian(data.AsSpan(68, 2), checked((ushort)mapBytes.Length));
        BinaryPrimitives.WriteUInt16LittleEndian(data.AsSpan(70, 2), checked((ushort)droneIdBytes.Length));
        BinaryPrimitives.WriteUInt16LittleEndian(data.AsSpan(72, 2), checked((ushort)droneNameBytes.Length));
        data[74] = checked((byte)actorCount);
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(76, 4), frame.DroneProfileGeneration);
        mapBytes.CopyTo(data, MapOffset);
        droneIdBytes.CopyTo(data, DroneIdOffset);
        droneNameBytes.CopyTo(data, DroneDisplayNameOffset);

        for (var index = 0; index < actorCount; index++)
        {
            WriteRemoteActor(data.AsSpan(RemoteActorsOffset + (index * RemoteActorSize), RemoteActorSize), frame.RemoteActors![index]!);
        }

        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(500, 4), Crc32.Compute(data.AsSpan(0, ProtectedPrefixSize)));
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(504, 4), frame.Sequence);
        FooterMagic.CopyTo(data, 508);
        return data;
    }

    private static byte[] EncodeLegacy(TelemetryFrame frame)
    {
        if ((frame.State & ~LegacyKnownStates) != 0 || frame.RotationDegrees != Vector3.Zero ||
            frame.DroneId is not null || frame.DroneDisplayName is not null ||
            frame.DroneProfileGeneration != 0 || frame.RemoteActors is not null ||
            !ValidateVectors(frame.PositionCentimeters, frame.VelocityCentimetersPerSecond, Vector3.Zero, frame.State, out _))
        {
            throw new ArgumentOutOfRangeException(nameof(frame), "Protocol v1 requires valid motion and no v2 telemetry fields.");
        }

        var data = new byte[LegacyFrameSize];
        LegacyHeaderMagic.CopyTo(data, 0);
        BinaryPrimitives.WriteUInt16LittleEndian(data.AsSpan(4, 2), LegacyProtocolVersion);
        BinaryPrimitives.WriteUInt16LittleEndian(data.AsSpan(6, 2), LegacyFrameSize);
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(8, 4), frame.Sequence);
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(12, 4), (uint)frame.State);
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(16, 4), frame.SessionEpoch);
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(20, 4), frame.SpawnGeneration);
        BinaryPrimitives.WriteUInt64LittleEndian(data.AsSpan(24, 8), frame.SourceTimestampMicroseconds);
        WriteVector3(data.AsSpan(32, 12), frame.PositionCentimeters);
        WriteVector3(data.AsSpan(44, 12), frame.VelocityCentimetersPerSecond);
        var mapBytes = GetTextBytes(frame.MapId, MaximumMapIdBytes, false, nameof(frame));
        if (frame.State.HasFlag(TelemetryState.MapKnown) != (mapBytes.Length > 0) ||
            frame.State.HasFlag(TelemetryState.PositionValid) && (frame.SessionEpoch == 0 || frame.SpawnGeneration == 0))
        {
            throw new ArgumentOutOfRangeException(nameof(frame), "Telemetry state and map identity must be coherent and bounded.");
        }
        BinaryPrimitives.WriteUInt16LittleEndian(data.AsSpan(56, 2), checked((ushort)mapBytes.Length));
        mapBytes.CopyTo(data, 58);
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(116, 4), Crc32.Compute(data.AsSpan(0, LegacyProtectedPrefixSize)));
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(120, 4), frame.Sequence);
        LegacyFooterMagic.CopyTo(data, 124);
        return data;
    }

    private static int ValidateForEncoding(TelemetryFrame frame, int mapLength, int droneIdLength, int droneNameLength)
    {
        var actorCount = frame.RemoteActors?.Count ?? 0;
        var identityPayloadPresent = droneIdLength > 0 || droneNameLength > 0 || frame.DroneProfileGeneration > 0;
        var identityPayloadComplete = droneIdLength > 0 && droneNameLength > 0 && frame.DroneProfileGeneration > 0;
        if ((frame.State & ~KnownStates) != 0 ||
            frame.State.HasFlag(TelemetryState.MapKnown) != (mapLength > 0) ||
            identityPayloadPresent != identityPayloadComplete ||
            frame.State.HasFlag(TelemetryState.DroneIdentityKnown) != identityPayloadComplete ||
            frame.State.HasFlag(TelemetryState.RemoteActorsObserved) != (actorCount > 0) ||
            frame.State.HasFlag(TelemetryState.PositionValid) && (frame.SessionEpoch == 0 || frame.SpawnGeneration == 0) ||
            !ValidateVectors(frame.PositionCentimeters, frame.VelocityCentimetersPerSecond, frame.RotationDegrees, frame.State, out _))
        {
            throw new ArgumentOutOfRangeException(nameof(frame), "Telemetry fields must be coherent, finite and bounded.");
        }
        if (droneIdLength > 0 && (!IsCanonicalDroneId(frame.DroneId!) ||
            !DroneProfileDisplayName.IsPlausible(frame.DroneDisplayName)))
        {
            throw new ArgumentOutOfRangeException(nameof(frame), "The drone identity is invalid.");
        }
        if (frame.RemoteActors is { } actors)
        {
            var seenTokens = new HashSet<uint>();
            for (var index = 0; index < TelemetryActorSet.MaximumActors; index++)
            {
                var actor = actors[index];
                if (index < actorCount)
                {
                    if (actor is null || !ValidateRemoteActor(actor, seenTokens))
                    {
                        throw new ArgumentOutOfRangeException(nameof(frame), "Remote actors must be contiguous, unique and bounded.");
                    }
                }
                else if (actor is not null)
                {
                    throw new ArgumentOutOfRangeException(nameof(frame), "Remote actors must be contiguous.");
                }
            }
        }
        return actorCount;
    }

    private static bool TryDecodeRemoteActors(
        ReadOnlySpan<byte> data,
        int count,
        out TelemetryActorSet? actors,
        out TelemetryDecodeError error)
    {
        actors = null;
        error = TelemetryDecodeError.None;
        var values = new TelemetryActorObservation?[TelemetryActorSet.MaximumActors];
        var seenTokens = new HashSet<uint>();
        for (var index = 0; index < TelemetryActorSet.MaximumActors; index++)
        {
            var bytes = data.Slice(RemoteActorsOffset + (index * RemoteActorSize), RemoteActorSize);
            if (index >= count)
            {
                if (bytes.IndexOfAnyExcept((byte)0) >= 0)
                {
                    error = TelemetryDecodeError.NonZeroReservedData;
                    return false;
                }
                continue;
            }

            var actor = new TelemetryActorObservation(
                BinaryPrimitives.ReadUInt32LittleEndian(bytes[0..4]),
                (TelemetryActorState)BinaryPrimitives.ReadUInt32LittleEndian(bytes[4..8]),
                ReadVector3(bytes[8..20]),
                ReadVector3(bytes[20..32]));
            if (!ValidateRemoteActor(actor, seenTokens))
            {
                error = TelemetryDecodeError.InvalidRemoteActor;
                return false;
            }
            values[index] = actor;
        }

        if (count > 0)
        {
            actors = new TelemetryActorSet(values[0], values[1], values[2], values[3], values[4], values[5], values[6]);
        }
        return true;
    }

    private static bool ValidateRemoteActor(TelemetryActorObservation actor, HashSet<uint> seenTokens)
    {
        if (actor.Token == 0 || !seenTokens.Add(actor.Token) ||
            (actor.State & ~KnownActorStates) != 0 ||
            !actor.State.HasFlag(TelemetryActorState.PlayerControlled) ||
            !IsFinite(actor.PositionCentimeters) || !IsFinite(actor.RotationDegrees) ||
            ExceedsAbsolute(actor.PositionCentimeters, MaximumAbsolutePositionCentimeters) ||
            ExceedsAbsolute(actor.RotationDegrees, MaximumAbsoluteRotationDegrees) ||
            !actor.State.HasFlag(TelemetryActorState.PositionValid) && actor.PositionCentimeters != Vector3.Zero ||
            !actor.State.HasFlag(TelemetryActorState.OrientationValid) && actor.RotationDegrees != Vector3.Zero)
        {
            return false;
        }
        return true;
    }

    private static void WriteRemoteActor(Span<byte> data, TelemetryActorObservation actor)
    {
        BinaryPrimitives.WriteUInt32LittleEndian(data[0..4], actor.Token);
        BinaryPrimitives.WriteUInt32LittleEndian(data[4..8], (uint)actor.State);
        WriteVector3(data[8..20], actor.PositionCentimeters);
        WriteVector3(data[20..32], actor.RotationDegrees);
    }

    private static bool ValidateVectors(
        Vector3 position,
        Vector3 velocity,
        Vector3 rotation,
        TelemetryState state,
        out TelemetryDecodeError error)
    {
        error = TelemetryDecodeError.None;
        if (!IsFinite(position) || !IsFinite(velocity) || !IsFinite(rotation))
        {
            error = TelemetryDecodeError.NonFiniteNumber;
            return false;
        }
        if (ExceedsAbsolute(position, MaximumAbsolutePositionCentimeters))
        {
            error = TelemetryDecodeError.ImplausiblePosition;
            return false;
        }
        if (ExceedsAbsolute(velocity, MaximumAbsoluteVelocityCentimetersPerSecond))
        {
            error = TelemetryDecodeError.ImplausibleVelocity;
            return false;
        }
        if (!state.HasFlag(TelemetryState.PositionValid) && position != Vector3.Zero ||
            !state.HasFlag(TelemetryState.VelocityValid) && velocity != Vector3.Zero)
        {
            error = TelemetryDecodeError.InvalidState;
            return false;
        }
        if (ExceedsAbsolute(rotation, MaximumAbsoluteRotationDegrees) ||
            !state.HasFlag(TelemetryState.OrientationValid) && rotation != Vector3.Zero)
        {
            error = TelemetryDecodeError.ImplausibleOrientation;
            return false;
        }
        return true;
    }

    private static bool TryReadText(ReadOnlySpan<byte> bytes, bool canonicalId, out string? value)
    {
        value = null;
        if (bytes.Length == 0)
        {
            return true;
        }
        try
        {
            value = StrictUtf8.GetString(bytes);
        }
        catch (DecoderFallbackException)
        {
            return false;
        }
        return value.Length > 0 && value == value.Trim() &&
            (canonicalId ? value.All(IsCanonicalIdCharacter) : value.EnumerateRunes().All(IsSafeTextRune));
    }

    private static byte[] GetTextBytes(string? value, int maximumBytes, bool canonicalId, string parameterName)
    {
        if (value is null)
        {
            return [];
        }
        if (value.Length == 0 || value != value.Trim() ||
            (canonicalId ? !value.All(IsCanonicalIdCharacter) : !value.EnumerateRunes().All(IsSafeTextRune)))
        {
            throw new ArgumentOutOfRangeException(parameterName, "Telemetry text must be normalized and contain no unsafe characters.");
        }
        var bytes = StrictUtf8.GetBytes(value);
        if (bytes.Length > maximumBytes)
        {
            throw new ArgumentOutOfRangeException(parameterName, "Telemetry text exceeds its UTF-8 byte limit.");
        }
        return bytes;
    }

    internal static bool IsSafeTextRune(Rune value)
    {
        var category = Rune.GetUnicodeCategory(value);
        return category is not (UnicodeCategory.Control or UnicodeCategory.Format or UnicodeCategory.Surrogate or
            UnicodeCategory.PrivateUse or UnicodeCategory.OtherNotAssigned or UnicodeCategory.LineSeparator or
            UnicodeCategory.ParagraphSeparator);
    }

    private static bool IsCanonicalIdCharacter(char value) =>
        value is >= 'a' and <= 'z' or >= '0' and <= '9' or '-';

    private static bool IsCanonicalDroneId(string value) =>
        value.Length is >= 16 and <= MaximumDroneIdBytes &&
        value.StartsWith("drone-v1-", StringComparison.Ordinal) &&
        value[9..].All(character => character is >= '0' and <= '9' or >= 'a' and <= 'f');

    private static bool HasNonZeroPadding(ReadOnlySpan<byte> field, int usedLength) =>
        field[usedLength..].IndexOfAnyExcept((byte)0) >= 0;

    private static Vector3 ReadVector3(ReadOnlySpan<byte> data) => new(
        BitConverter.Int32BitsToSingle(BinaryPrimitives.ReadInt32LittleEndian(data[0..4])),
        BitConverter.Int32BitsToSingle(BinaryPrimitives.ReadInt32LittleEndian(data[4..8])),
        BitConverter.Int32BitsToSingle(BinaryPrimitives.ReadInt32LittleEndian(data[8..12])));

    private static void WriteVector3(Span<byte> data, Vector3 value)
    {
        BinaryPrimitives.WriteInt32LittleEndian(data[0..4], BitConverter.SingleToInt32Bits(value.X));
        BinaryPrimitives.WriteInt32LittleEndian(data[4..8], BitConverter.SingleToInt32Bits(value.Y));
        BinaryPrimitives.WriteInt32LittleEndian(data[8..12], BitConverter.SingleToInt32Bits(value.Z));
    }

    private static bool IsFinite(Vector3 value) =>
        float.IsFinite(value.X) && float.IsFinite(value.Y) && float.IsFinite(value.Z);

    private static bool ExceedsAbsolute(Vector3 value, float maximum) =>
        MathF.Abs(value.X) > maximum || MathF.Abs(value.Y) > maximum || MathF.Abs(value.Z) > maximum;
}
