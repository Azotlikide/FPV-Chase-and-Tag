using System.Buffers.Binary;
using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using FPVChaseAndTag.Core.Gameplay;
using FPVChaseAndTag.Core.Profiles;

namespace FPVChaseAndTag.Networking.Protocol;

public readonly record struct DecodedEnvelope(
    ProtocolMessageType MessageType,
    ProtocolChannel Channel,
    ulong Sequence,
    IProtocolMessage Message);

public static class ProtocolCodec
{
    public const int HeaderLength = 20;
    public const int MaximumControlPayloadBytes = 16 * 1024;
    public const int MaximumGroupConfigurationPayloadBytes = 64 * 1024;
    public const int MaximumTelemetryPayloadBytes = 1024;
    public const int MaximumEncodedMessageBytes = HeaderLength + MaximumGroupConfigurationPayloadBytes;
    private const uint Magic = 0x54435646; // "FVCT" in little endian.
    private const byte Version = 1;
    private const long MaximumTimelineTicks = TimeSpan.TicksPerDay * 7;
    private const long MaximumCumulativeTicks = TimeSpan.TicksPerDay * 365;
    private const long MaximumRoleTransitionLeadMicroseconds = 60_000_000;
    private const long MaximumRoleTransitionPauseMicroseconds = 60_000_000;
    private const int MaximumCounter = 1_000_000;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = false,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        NumberHandling = JsonNumberHandling.Strict,
        MaxDepth = 16,
    };

    public static byte[] Encode<T>(T message, ulong sequence, ProtocolChannel channel)
        where T : IProtocolMessage
    {
        ArgumentNullException.ThrowIfNull(message);
        ValidateChannel(T.MessageType, channel);
        ValidatePayloadChannelCoherence(message, channel);
        var payload = JsonSerializer.SerializeToUtf8Bytes(message, JsonOptions);
        var maximum = GetMaximumPayloadBytes(T.MessageType, channel);
        if (payload.Length > maximum)
        {
            throw new InvalidOperationException("Protocol payload exceeds its channel limit.");
        }

        var encoded = new byte[HeaderLength + payload.Length];
        BinaryPrimitives.WriteUInt32LittleEndian(encoded, Magic);
        encoded[4] = Version;
        encoded[5] = (byte)T.MessageType;
        encoded[6] = (byte)channel;
        encoded[7] = 0;
        BinaryPrimitives.WriteUInt64LittleEndian(encoded.AsSpan(8), sequence);
        BinaryPrimitives.WriteUInt32LittleEndian(encoded.AsSpan(16), (uint)payload.Length);
        payload.CopyTo(encoded, HeaderLength);
        return encoded;
    }

    public static bool TryDecode(ReadOnlySpan<byte> encoded, out DecodedEnvelope envelope, out string error)
    {
        envelope = default;
        error = string.Empty;
        if (encoded.Length < HeaderLength ||
            BinaryPrimitives.ReadUInt32LittleEndian(encoded) != Magic ||
            encoded[4] != Version || encoded[7] != 0)
        {
            error = "invalid protocol header";
            return false;
        }

        if (!Enum.IsDefined((ProtocolMessageType)encoded[5]) ||
            !Enum.IsDefined((ProtocolChannel)encoded[6]))
        {
            error = "unknown protocol type";
            return false;
        }

        var type = (ProtocolMessageType)encoded[5];
        var channel = (ProtocolChannel)encoded[6];
        try
        {
            ValidateChannel(type, channel);
        }
        catch (InvalidOperationException)
        {
            error = "message is not allowed on this channel";
            return false;
        }

        var length = BinaryPrimitives.ReadUInt32LittleEndian(encoded[16..]);
        var maximum = GetMaximumPayloadBytes(type, channel);
        if (length > maximum || length != encoded.Length - HeaderLength)
        {
            error = "invalid protocol payload length";
            return false;
        }

        try
        {
            var payload = encoded[HeaderLength..];
            IProtocolMessage? message = type switch
            {
                ProtocolMessageType.Challenge => JsonSerializer.Deserialize<ChallengeMessage>(payload, JsonOptions),
                ProtocolMessageType.JoinRequest => JsonSerializer.Deserialize<JoinRequestMessage>(payload, JsonOptions),
                ProtocolMessageType.JoinAccepted => JsonSerializer.Deserialize<JoinAcceptedMessage>(payload, JsonOptions),
                ProtocolMessageType.TimeSyncRequest => JsonSerializer.Deserialize<TimeSyncRequestMessage>(payload, JsonOptions),
                ProtocolMessageType.TimeSyncResponse => JsonSerializer.Deserialize<TimeSyncResponseMessage>(payload, JsonOptions),
                ProtocolMessageType.Telemetry => JsonSerializer.Deserialize<TelemetryMessage>(payload, JsonOptions),
                ProtocolMessageType.StateUpdate => JsonSerializer.Deserialize<StateUpdateMessage>(payload, JsonOptions),
                ProtocolMessageType.StateAcknowledgement => JsonSerializer.Deserialize<StateAcknowledgementMessage>(payload, JsonOptions),
                ProtocolMessageType.Error => JsonSerializer.Deserialize<ErrorMessage>(payload, JsonOptions),
                ProtocolMessageType.Goodbye => JsonSerializer.Deserialize<GoodbyeMessage>(payload, JsonOptions),
                ProtocolMessageType.TimeSyncResult => JsonSerializer.Deserialize<TimeSyncResultMessage>(payload, JsonOptions),
                ProtocolMessageType.SecureJoinRequest => JsonSerializer.Deserialize<SecureJoinRequestMessage>(payload, JsonOptions),
                ProtocolMessageType.MatchConfiguration => JsonSerializer.Deserialize<MatchConfigurationMessage>(payload, JsonOptions),
                ProtocolMessageType.ReadyUpdate => JsonSerializer.Deserialize<ReadyUpdateMessage>(payload, JsonOptions),
                ProtocolMessageType.StartReadinessProbe => JsonSerializer.Deserialize<StartReadinessProbeMessage>(payload, JsonOptions),
                ProtocolMessageType.StartReadinessAcknowledgement => JsonSerializer.Deserialize<StartReadinessAcknowledgementMessage>(payload, JsonOptions),
                ProtocolMessageType.StartSchedule => JsonSerializer.Deserialize<StartScheduleMessage>(payload, JsonOptions),
                ProtocolMessageType.StartScheduleAcknowledgement => JsonSerializer.Deserialize<StartScheduleAcknowledgementMessage>(payload, JsonOptions),
                ProtocolMessageType.StartScheduleCancellation => JsonSerializer.Deserialize<StartScheduleCancellationMessage>(payload, JsonOptions),
                ProtocolMessageType.RoleTransitionSchedule => JsonSerializer.Deserialize<RoleTransitionScheduleMessage>(payload, JsonOptions),
                ProtocolMessageType.RoleTransitionScheduleAcknowledgement => JsonSerializer.Deserialize<RoleTransitionScheduleAcknowledgementMessage>(payload, JsonOptions),
                ProtocolMessageType.RoleTransitionCancellation => JsonSerializer.Deserialize<RoleTransitionCancellationMessage>(payload, JsonOptions),
                ProtocolMessageType.RoleTransitionCommit => JsonSerializer.Deserialize<RoleTransitionCommitMessage>(payload, JsonOptions),
                ProtocolMessageType.RoleTransitionCommitAcknowledgement => JsonSerializer.Deserialize<RoleTransitionCommitAcknowledgementMessage>(payload, JsonOptions),
                ProtocolMessageType.DroneProfileUpdate => JsonSerializer.Deserialize<DroneProfileUpdateMessage>(payload, JsonOptions),
                ProtocolMessageType.GroupMatchConfiguration => JsonSerializer.Deserialize<GroupMatchConfigurationMessage>(payload, JsonOptions),
                ProtocolMessageType.GroupTelemetryUpdate => JsonSerializer.Deserialize<GroupTelemetryUpdateMessage>(payload, JsonOptions),
                ProtocolMessageType.GroupLatencyUpdate => JsonSerializer.Deserialize<GroupLatencyUpdateMessage>(payload, JsonOptions),
                _ => null,
            };
            if (message is null || !ValidateMessage(message, out error))
            {
                error = string.IsNullOrEmpty(error) ? "empty protocol payload" : error;
                return false;
            }
            if (!IsPayloadChannelCoherent(message, channel))
            {
                error = "message payload does not match its channel";
                return false;
            }

            envelope = new(type, channel, BinaryPrimitives.ReadUInt64LittleEndian(encoded[8..]), message);
            return true;
        }
        catch (JsonException)
        {
            error = "malformed protocol payload";
            return false;
        }
    }

    public static bool IsAllowedFromClient(ProtocolMessageType type) => type is
        ProtocolMessageType.JoinRequest or
        ProtocolMessageType.TimeSyncRequest or
        ProtocolMessageType.TimeSyncResult or
        ProtocolMessageType.SecureJoinRequest or
        ProtocolMessageType.ReadyUpdate or
        ProtocolMessageType.StartReadinessAcknowledgement or
        ProtocolMessageType.StartScheduleAcknowledgement or
        ProtocolMessageType.RoleTransitionScheduleAcknowledgement or
        ProtocolMessageType.RoleTransitionCommitAcknowledgement or
        ProtocolMessageType.DroneProfileUpdate or
        ProtocolMessageType.Telemetry or
        ProtocolMessageType.StateAcknowledgement or
        ProtocolMessageType.Goodbye;

    public static bool IsAllowedFromHost(ProtocolMessageType type) => type is
        ProtocolMessageType.Challenge or
        ProtocolMessageType.JoinAccepted or
        ProtocolMessageType.MatchConfiguration or
        ProtocolMessageType.GroupMatchConfiguration or
        ProtocolMessageType.GroupTelemetryUpdate or
        ProtocolMessageType.GroupLatencyUpdate or
        ProtocolMessageType.TimeSyncResponse or
        ProtocolMessageType.StateUpdate or
        ProtocolMessageType.StartReadinessProbe or
        ProtocolMessageType.StartSchedule or
        ProtocolMessageType.StartScheduleCancellation or
        ProtocolMessageType.RoleTransitionSchedule or
        ProtocolMessageType.RoleTransitionCancellation or
        ProtocolMessageType.RoleTransitionCommit or
        ProtocolMessageType.DroneProfileUpdate or
        ProtocolMessageType.Error or
        ProtocolMessageType.Goodbye;

    private static void ValidateChannel(ProtocolMessageType type, ProtocolChannel channel)
    {
        var valid = type switch
        {
            ProtocolMessageType.Telemetry or ProtocolMessageType.GroupTelemetryUpdate =>
                channel == ProtocolChannel.ExpiringTelemetry,
            ProtocolMessageType.StateUpdate => channel is ProtocolChannel.ReliableControl or ProtocolChannel.ExpiringState,
            ProtocolMessageType.GroupLatencyUpdate => channel == ProtocolChannel.ExpiringState,
            _ => channel == ProtocolChannel.ReliableControl,
        };
        if (!valid)
        {
            throw new InvalidOperationException("The message is not permitted on the selected protocol channel.");
        }
    }

    private static int GetMaximumPayloadBytes(
        ProtocolMessageType type,
        ProtocolChannel channel) => channel == ProtocolChannel.ExpiringTelemetry
            ? MaximumTelemetryPayloadBytes
            : type == ProtocolMessageType.GroupMatchConfiguration
                ? MaximumGroupConfigurationPayloadBytes
                : MaximumControlPayloadBytes;

    private static void ValidatePayloadChannelCoherence(IProtocolMessage message, ProtocolChannel channel)
    {
        if (!IsPayloadChannelCoherent(message, channel))
        {
            throw new InvalidOperationException("The message payload does not match its channel.");
        }
    }

    private static bool IsPayloadChannelCoherent(IProtocolMessage message, ProtocolChannel channel) =>
        message is not StateUpdateMessage state ||
        state.RequiresAcknowledgement == (channel == ProtocolChannel.ReliableControl);

    private static bool ValidateMessage(IProtocolMessage message, out string error)
    {
        error = string.Empty;
        switch (message)
        {
            case ChallengeMessage challenge when !IsSessionId(challenge.SessionId) || !IsBase64(challenge.ServerNonce, 32):
                error = "invalid challenge payload";
                return false;
            case TelemetryMessage telemetry when
                !float.IsFinite(telemetry.X) || !float.IsFinite(telemetry.Y) || !float.IsFinite(telemetry.Z) ||
                !IsValidOrientation(telemetry) ||
                !IsSafeText(telemetry.MapId, 128, 256) ||
                !IsSessionId(telemetry.SessionId) || !IsParticipantId(telemetry.ParticipantId) ||
                telemetry.Sequence == 0 || telemetry.TrajectoryGeneration == 0 ||
                telemetry.ClientTimestampMicroseconds < 0 ||
                !Enum.IsDefined(telemetry.Boundary):
                error = "invalid telemetry payload";
                return false;
            case GroupTelemetryUpdateMessage telemetry when !IsValidGroupTelemetry(telemetry):
                error = "invalid group telemetry payload";
                return false;
            case GroupLatencyUpdateMessage latency when !IsValidGroupLatency(latency):
                error = "invalid group latency payload";
                return false;
            case DroneProfileUpdateMessage profile when !IsValidDroneProfile(profile):
                error = "invalid drone profile payload";
                return false;
            case JoinRequestMessage request when !IsDisplayName(request.DisplayName) ||
                !IsParticipantId(request.ParticipantId) || !IsSessionId(request.SessionId) ||
                !IsBase64(request.ClientNonce, 32) || !IsBase64(request.Proof, 32):
                error = "invalid join payload";
                return false;
            case JoinAcceptedMessage accepted when !IsSessionId(accepted.SessionId) || !IsParticipantId(accepted.ParticipantId):
                error = "invalid join acceptance payload";
                return false;
            case TimeSyncRequestMessage request when request.ClientSendMicroseconds < 0:
                error = "invalid clock request payload";
                return false;
            case TimeSyncResponseMessage response when response.ClientSendMicroseconds < 0 ||
                response.HostReceiveMicroseconds < 0 || response.HostSendMicroseconds < response.HostReceiveMicroseconds:
                error = "invalid clock response payload";
                return false;
            case TimeSyncResultMessage result when result.ClientSendMicroseconds < 0 ||
                result.HostReceiveMicroseconds < 0 || result.HostSendMicroseconds < result.HostReceiveMicroseconds ||
                result.ClientReceiveMicroseconds < result.ClientSendMicroseconds:
                error = "invalid clock result payload";
                return false;
            case SecureJoinRequestMessage request when
                !IsSessionId(request.SessionId) || !IsMatchId(request.MatchId) ||
                !IsParticipantId(request.ParticipantId) || !IsDisplayName(request.DisplayName) ||
                !AvatarPayload.IsValidOptional(request.AvatarBase64):
                error = "invalid secure join payload";
                return false;
            case MatchConfigurationMessage configuration when !IsValidConfiguration(configuration):
                error = "invalid match configuration payload";
                return false;
            case GroupMatchConfigurationMessage configuration when !IsValidGroupConfiguration(configuration):
                error = "invalid group match configuration payload";
                return false;
            case ReadyUpdateMessage ready when
                !IsSessionId(ready.SessionId) || !IsParticipantId(ready.ParticipantId) ||
                ready.TelemetryValid && (!IsSafeText(ready.MapId, 128, 256) || ready.SessionEpoch == 0) ||
                !ready.TelemetryValid && ready.MapId is not null:
                error = "invalid ready payload";
                return false;
            case StartReadinessProbeMessage probe when
                !IsMatchId(probe.MatchId) || probe.RequestId == 0:
                error = "invalid start readiness probe payload";
                return false;
            case StartReadinessAcknowledgementMessage acknowledgement when
                !IsMatchId(acknowledgement.MatchId) || acknowledgement.RequestId == 0:
                error = "invalid start readiness acknowledgement payload";
                return false;
            case StartScheduleMessage schedule when
                !IsMatchId(schedule.MatchId) || schedule.RequestId == 0 ||
                schedule.CountdownStartHostMicroseconds < 0 ||
                schedule.RunningStartHostMicroseconds < schedule.CountdownStartHostMicroseconds ||
                schedule.RunningStartHostMicroseconds - schedule.CountdownStartHostMicroseconds > 60_000_000:
                error = "invalid start schedule payload";
                return false;
            case StartScheduleAcknowledgementMessage acknowledgement when
                !IsMatchId(acknowledgement.MatchId) || acknowledgement.RequestId == 0 ||
                acknowledgement.CountdownStartHostMicroseconds < 0:
                error = "invalid start schedule acknowledgement payload";
                return false;
            case StartScheduleCancellationMessage cancellation when
                !IsMatchId(cancellation.MatchId) || cancellation.RequestId == 0 ||
                !IsProtocolCode(cancellation.Reason, 64):
                error = "invalid start schedule cancellation payload";
                return false;
            case RoleTransitionScheduleMessage schedule when !IsValidRoleTransitionSchedule(schedule):
                error = "invalid role transition schedule payload";
                return false;
            case RoleTransitionScheduleAcknowledgementMessage acknowledgement when
                !IsMatchId(acknowledgement.MatchId) || acknowledgement.TransitionId == 0 ||
                acknowledgement.CaptureStateVersion == 0 ||
                !IsSafeText(acknowledgement.CaptureEventId, 64, 128) ||
                acknowledgement.RevealHostMicroseconds < 0 ||
                acknowledgement.ResumeHostMicroseconds <= acknowledgement.RevealHostMicroseconds ||
                acknowledgement.ResumeHostMicroseconds - acknowledgement.RevealHostMicroseconds >
                    MaximumRoleTransitionPauseMicroseconds:
                error = "invalid role transition schedule acknowledgement payload";
                return false;
            case RoleTransitionCancellationMessage cancellation when
                !IsMatchId(cancellation.MatchId) || cancellation.TransitionId == 0 ||
                cancellation.CaptureStateVersion == 0 ||
                !IsProtocolCode(cancellation.Reason, 64):
                error = "invalid role transition cancellation payload";
                return false;
            case RoleTransitionCommitMessage commit when
                !IsMatchId(commit.MatchId) || commit.TransitionId == 0 ||
                commit.CaptureStateVersion == 0 ||
                !IsSafeText(commit.CaptureEventId, 64, 128) ||
                commit.RevealHostMicroseconds < 0 ||
                commit.ResumeHostMicroseconds <= commit.RevealHostMicroseconds ||
                commit.ResumeHostMicroseconds - commit.RevealHostMicroseconds >
                    MaximumRoleTransitionPauseMicroseconds:
                error = "invalid role transition commit payload";
                return false;
            case RoleTransitionCommitAcknowledgementMessage acknowledgement when
                !IsMatchId(acknowledgement.MatchId) || acknowledgement.TransitionId == 0 ||
                acknowledgement.CaptureStateVersion == 0 ||
                !IsSafeText(acknowledgement.CaptureEventId, 64, 128) ||
                acknowledgement.RevealHostMicroseconds < 0 ||
                acknowledgement.ResumeHostMicroseconds <= acknowledgement.RevealHostMicroseconds ||
                acknowledgement.ResumeHostMicroseconds - acknowledgement.RevealHostMicroseconds >
                    MaximumRoleTransitionPauseMicroseconds:
                error = "invalid role transition commit acknowledgement payload";
                return false;
            case StateUpdateMessage update when !IsValidState(update.State):
                error = "invalid authoritative state payload";
                return false;
            case StateAcknowledgementMessage acknowledgement when
                !IsMatchId(acknowledgement.MatchId) || acknowledgement.StateVersion == 0:
                error = "invalid state acknowledgement payload";
                return false;
            case ErrorMessage protocolError when !IsProtocolCode(protocolError.Code, 64):
                error = "invalid error payload";
                return false;
            case GoodbyeMessage goodbye when !IsProtocolCode(goodbye.Reason, 128):
                error = "invalid goodbye payload";
                return false;
        }

        return true;
    }

    private static bool IsValidOrientation(TelemetryMessage telemetry)
    {
        if (!telemetry.OrientationValid)
        {
            return telemetry.PitchDegrees == 0 && telemetry.YawDegrees == 0 && telemetry.RollDegrees == 0;
        }

        return float.IsFinite(telemetry.PitchDegrees) &&
            float.IsFinite(telemetry.YawDegrees) &&
            float.IsFinite(telemetry.RollDegrees) &&
            MathF.Abs(telemetry.PitchDegrees) <= 180.001f &&
            MathF.Abs(telemetry.YawDegrees) <= 180.001f &&
            MathF.Abs(telemetry.RollDegrees) <= 180.001f;
    }

    private static bool IsValidGroupTelemetry(GroupTelemetryUpdateMessage telemetry)
    {
        if (!float.IsFinite(telemetry.X) || !float.IsFinite(telemetry.Y) ||
            !float.IsFinite(telemetry.Z) || !IsSessionId(telemetry.SessionId) ||
            MathF.Abs(telemetry.X) > 100_000f || MathF.Abs(telemetry.Y) > 100_000f ||
            MathF.Abs(telemetry.Z) > 100_000f ||
            !IsParticipantId(telemetry.ParticipantId) || telemetry.Sequence == 0 ||
            telemetry.HostTimestampMicroseconds < 0 ||
            !IsSafeText(telemetry.MapId, 128, 256) || telemetry.SessionEpoch == 0 ||
            !Enum.IsDefined(telemetry.Boundary))
        {
            return false;
        }
        if (!telemetry.OrientationValid)
        {
            return telemetry.PitchDegrees == 0 && telemetry.YawDegrees == 0 && telemetry.RollDegrees == 0;
        }
        return float.IsFinite(telemetry.PitchDegrees) &&
            float.IsFinite(telemetry.YawDegrees) &&
            float.IsFinite(telemetry.RollDegrees) &&
            MathF.Abs(telemetry.PitchDegrees) <= 180.001f &&
            MathF.Abs(telemetry.YawDegrees) <= 180.001f &&
            MathF.Abs(telemetry.RollDegrees) <= 180.001f;
    }

    private static bool IsValidGroupLatency(GroupLatencyUpdateMessage latency)
    {
        if (!IsSessionId(latency.SessionId) || latency.HostTimestampMicroseconds < 0 ||
            latency.Participants is not { Count: >= 2 and <= 8 } participants ||
            participants.Any(value => value is null || !IsParticipantId(value.ParticipantId) ||
                value.RoundTripToHostMilliseconds is < 0 or > 5_000) ||
            participants.Select(value => value.ParticipantId)
                .Distinct(StringComparer.Ordinal).Count() != participants.Count)
        {
            return false;
        }

        return participants.Any(value => value.RoundTripToHostMilliseconds.HasValue);
    }

    private static bool IsValidDroneProfile(DroneProfileUpdateMessage profile)
    {
        if (!IsSessionId(profile.SessionId) || !IsParticipantId(profile.ParticipantId) ||
            profile.ProfileGeneration == 0)
        {
            return false;
        }

        if (!profile.HasIdentity)
        {
            return profile.DroneId == string.Empty && profile.DisplayName == string.Empty &&
                profile.ThumbnailPng is null && profile.ThumbnailSha256 is null;
        }
        if (!IsCanonicalDroneId(profile.DroneId) || !IsDroneDisplayName(profile.DisplayName))
        {
            return false;
        }

        if (profile.ThumbnailPng is null)
        {
            return profile.ThumbnailSha256 is null;
        }

        return profile.ThumbnailPng.Length is >= 33 and <= DroneProfilePayload.MaximumThumbnailBytes &&
            IsPngThumbnail(profile.ThumbnailPng) &&
            profile.ThumbnailSha256 is { Length: 64 } hash &&
            hash.All(char.IsAsciiHexDigit) &&
            string.Equals(
                Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(profile.ThumbnailPng)),
                hash,
                StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsPngThumbnail(ReadOnlySpan<byte> payload)
    {
        ReadOnlySpan<byte> signature = [137, 80, 78, 71, 13, 10, 26, 10];
        if (payload.Length < 57 || !payload[..8].SequenceEqual(signature))
        {
            return false;
        }

        var offset = 8;
        var width = 0u;
        var height = 0u;
        var channels = 0;
        var sawHeader = false;
        var sawData = false;
        using var compressed = new MemoryStream(DroneProfilePayload.MaximumThumbnailBytes);
        while (offset <= payload.Length - 12)
        {
            var length = BinaryPrimitives.ReadUInt32BigEndian(payload[offset..(offset + 4)]);
            if (length > DroneProfilePayload.MaximumThumbnailBytes ||
                length > payload.Length - offset - 12)
            {
                return false;
            }

            var type = payload.Slice(offset + 4, 4);
            var data = payload.Slice(offset + 8, checked((int)length));
            var expectedCrc = BinaryPrimitives.ReadUInt32BigEndian(
                payload.Slice(offset + 8 + checked((int)length), 4));
            if (!IsPngChunkType(type) || PngCrc32(type, data) != expectedCrc)
            {
                return false;
            }

            var nextOffset = checked(offset + 12 + (int)length);
            if (type.SequenceEqual("IHDR"u8))
            {
                if (sawHeader || offset != 8 || length != 13)
                {
                    return false;
                }
                width = BinaryPrimitives.ReadUInt32BigEndian(data[..4]);
                height = BinaryPrimitives.ReadUInt32BigEndian(data[4..8]);
                channels = data[9] switch
                {
                    2 => 3,
                    6 => 4,
                    _ => 0,
                };
                if (width is < DroneProfilePayload.MinimumThumbnailPixels or > DroneProfilePayload.MaximumThumbnailPixels ||
                    height is < DroneProfilePayload.MinimumThumbnailPixels or > DroneProfilePayload.MaximumThumbnailPixels ||
                    data[8] != 8 || channels == 0 || data[10] != 0 || data[11] != 0 || data[12] != 0)
                {
                    return false;
                }
                sawHeader = true;
            }
            else if (type.SequenceEqual("IDAT"u8))
            {
                if (!sawHeader || length == 0 || compressed.Length + length > DroneProfilePayload.MaximumThumbnailBytes)
                {
                    return false;
                }
                compressed.Write(data);
                sawData = true;
            }
            else if (type.SequenceEqual("IEND"u8))
            {
                if (!sawHeader || !sawData || length != 0 || nextOffset != payload.Length)
                {
                    return false;
                }

                return HasValidPngScanlines(compressed, width, height, channels);
            }
            else if ((type[0] & 0x20) == 0)
            {
                // Unknown critical chunks change decoding semantics.
                return false;
            }

            offset = nextOffset;
        }

        return false;
    }

    private static bool HasValidPngScanlines(MemoryStream compressed, uint width, uint height, int channels)
    {
        var rowLength = checked(1 + ((int)width * channels));
        var expectedLength = checked(rowLength * (int)height);
        var decoded = new byte[expectedLength + 1];
        try
        {
            compressed.Position = 0;
            using var inflater = new ZLibStream(compressed, CompressionMode.Decompress, leaveOpen: true);
            var total = 0;
            while (total < decoded.Length)
            {
                var read = inflater.Read(decoded, total, decoded.Length - total);
                if (read == 0)
                {
                    break;
                }
                total += read;
            }
            if (total != expectedLength || inflater.ReadByte() != -1)
            {
                return false;
            }
        }
        catch (InvalidDataException)
        {
            return false;
        }

        for (var row = 0; row < height; row++)
        {
            if (decoded[checked((int)row * rowLength)] > 4)
            {
                return false;
            }
        }
        return true;
    }

    private static bool IsPngChunkType(ReadOnlySpan<byte> type)
    {
        if (type.Length != 4)
        {
            return false;
        }
        foreach (var character in type)
        {
            if (character is not (>= (byte)'A' and <= (byte)'Z') and
                not (>= (byte)'a' and <= (byte)'z'))
            {
                return false;
            }
        }
        return true;
    }

    private static uint PngCrc32(ReadOnlySpan<byte> type, ReadOnlySpan<byte> data)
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

    private static bool IsCanonicalDroneId(string? value) =>
        value is { Length: 33 } && value.StartsWith("drone-v1-", StringComparison.Ordinal) &&
        value[9..].All(character => character is >= '0' and <= '9' or >= 'a' and <= 'f');

    private static bool IsValidRoleTransitionSchedule(RoleTransitionScheduleMessage schedule)
    {
        if (!IsMatchId(schedule.MatchId) || schedule.TransitionId == 0 ||
            schedule.CaptureStateVersion == 0 ||
            !IsSafeText(schedule.CaptureEventId, 64, 128) ||
            !IsValidState(schedule.PostCaptureState) ||
            !string.Equals(schedule.MatchId, schedule.PostCaptureState.MatchId, StringComparison.Ordinal) ||
            schedule.RevealHostMicroseconds < schedule.PostCaptureState.HostTimelineTimestampMicroseconds ||
            schedule.ResumeHostMicroseconds <= schedule.RevealHostMicroseconds ||
            schedule.RevealHostMicroseconds - schedule.PostCaptureState.HostTimelineTimestampMicroseconds >
                MaximumRoleTransitionLeadMicroseconds ||
            schedule.ResumeHostMicroseconds - schedule.RevealHostMicroseconds >
                MaximumRoleTransitionPauseMicroseconds)
        {
            return false;
        }

        var capture = schedule.PostCaptureState.LastEvent;
        return capture is not null &&
            capture.Kind == GameEventKind.Capture &&
            capture.StateVersion == schedule.CaptureStateVersion &&
            capture.StateVersion <= schedule.PostCaptureState.StateVersion &&
            string.Equals(capture.EventId, schedule.CaptureEventId, StringComparison.Ordinal);
    }

    private static bool IsValidState(AuthoritativeState? state)
    {
        if (state is null || !IsMatchId(state.MatchId) || state.StateVersion == 0 ||
            !Enum.IsDefined(state.Phase) || state.CountdownRemainingTicks < 0 || state.RunningElapsedTicks < 0 ||
            state.CountdownRemainingTicks > MaximumTimelineTicks ||
            state.RunningElapsedTicks > MaximumTimelineTicks ||
            state.MatchRemainingTicks is < 0 or > MaximumTimelineTicks ||
            state.MapId is not null && !IsSafeText(state.MapId, 128, 256) ||
            !Enum.IsDefined(state.GameMode) ||
            state.Players is null || state.Players.Count is < 2 or > 8 ||
            state.Hunters is null || state.Hunters.Count > 8 ||
            state.Hunter is not null && !IsParticipantId(state.Hunter) ||
            state.HostTimelineTimestampMicroseconds < 0)
        {
            return false;
        }

        var playerIds = new HashSet<string>(StringComparer.Ordinal);
        foreach (var player in state.Players)
        {
            if (player is null || !IsParticipantId(player.PlayerId) ||
                !IsDisplayName(player.DisplayName) || !Enum.IsDefined(player.Role) ||
                player.CurrentEscapeTicks < 0 || player.BestValidEscapeTicks < 0 || player.HunterTimeTicks < 0 ||
                player.TotalActiveEscapeTicks < 0 || player.LastCompletedEscapeTicks < 0 ||
                player.RoundEscapeTicks < 0 || player.SeriesTotalEscapeTicks < 0 ||
                player.CurrentEscapeTicks > MaximumTimelineTicks ||
                player.BestValidEscapeTicks > MaximumCumulativeTicks ||
                player.HunterTimeTicks > MaximumCumulativeTicks ||
                player.TotalActiveEscapeTicks > MaximumCumulativeTicks ||
                player.LastCompletedEscapeTicks > MaximumTimelineTicks ||
                player.RoundEscapeTicks > MaximumTimelineTicks ||
                player.SeriesTotalEscapeTicks > MaximumCumulativeTicks ||
                player.CapturesMade < 0 || player.CapturesSuffered < 0 ||
                player.CapturesMade > MaximumCounter || player.CapturesSuffered > MaximumCounter ||
                player.CompletedAttempts is < 0 or > MaximumCounter ||
                player.InterruptedAttempts is < 0 or > MaximumCounter || !playerIds.Add(player.PlayerId))
            {
                return false;
            }
        }

        if (state.Hunter is not null && !playerIds.Contains(state.Hunter))
        {
            return false;
        }

        var hunters = state.Players
            .Where(player => player.Role == PlayerRole.Hunter)
            .Select(player => player.PlayerId)
            .OrderBy(player => player, StringComparer.Ordinal)
            .ToArray();
        var declaredHunters = state.Hunters is { Count: > 0 }
            ? state.Hunters.ToArray()
            : state.Hunter is null
                ? Array.Empty<string>()
                : [state.Hunter];
        if (declaredHunters.Length != declaredHunters.Distinct(StringComparer.Ordinal).Count() ||
            declaredHunters.Any(player => !playerIds.Contains(player)) ||
            !declaredHunters.OrderBy(player => player, StringComparer.Ordinal).SequenceEqual(hunters) ||
            (hunters.Length == 0) != (state.Hunter is null) ||
            state.GameMode == ChaseAndTagGameMode.Classic && hunters.Length > 1 ||
            hunters.Length > 0 && !string.Equals(hunters[0], state.Hunter, StringComparison.Ordinal))
        {
            return false;
        }

        if (!IsValidInfectionSeries(state, playerIds))
        {
            return false;
        }

        return state.LastEvent is not { } gameEvent ||
            IsSafeText(gameEvent.EventId, 64, 128) && gameEvent.StateVersion is > 0 &&
            gameEvent.StateVersion <= state.StateVersion && Enum.IsDefined(gameEvent.Kind) &&
            (gameEvent.Kind == GameEventKind.Capture
                ? gameEvent.CaptureCountDelta is >= 0 and <= 8
                : gameEvent.CaptureCountDelta == 0) &&
            (gameEvent.Actor is null || playerIds.Contains(gameEvent.Actor)) &&
            (gameEvent.Target is null || playerIds.Contains(gameEvent.Target));
    }

    private static bool IsValidInfectionSeries(
        AuthoritativeState state,
        HashSet<string> playerIds)
    {
        if (state.GameMode == ChaseAndTagGameMode.Classic)
        {
            return state.InfectionSeries is null;
        }
        if (state.InfectionSeries is not { } series)
        {
            return state.Phase is MatchPhase.Lobby or MatchPhase.Ready;
        }
        if (!Enum.IsDefined(series.Status) ||
            series.HunterOrder is not { Count: >= 2 and <= 8 } order ||
            order.Count != playerIds.Count ||
            order.Distinct(StringComparer.Ordinal).Count() != order.Count ||
            order.Any(player => !playerIds.Contains(player)) ||
            series.TotalRounds < order.Count || series.TotalRounds > order.Count * 3 ||
            series.TotalRounds % order.Count != 0 ||
            series.CurrentRound is < 1 || series.CurrentRound > series.TotalRounds ||
            series.CompletedRounds is < 0 || series.CompletedRounds > series.TotalRounds ||
            series.IntermissionRemainingTicks is < 0 or > TimeSpan.TicksPerSecond * 30)
        {
            return false;
        }

        var expectedInitialHunter = order[(series.CurrentRound - 1) % order.Count];
        var initialHunter = state.Players.Single(player =>
            string.Equals(player.PlayerId, expectedInitialHunter, StringComparison.Ordinal));
        if (initialHunter.RoundEscapeTicks != 0 || state.Players.Any(player =>
                player.SeriesTotalEscapeTicks < player.RoundEscapeTicks))
        {
            return false;
        }

        return series.Status switch
        {
            InfectionSeriesStatus.Complete =>
                state.Phase == MatchPhase.Finished &&
                series.CurrentRound == series.TotalRounds &&
                series.CompletedRounds == series.TotalRounds &&
                series.IntermissionRemainingTicks == 0 &&
                !series.PreparingNextRound,
            InfectionSeriesStatus.Aborted =>
                state.Phase == MatchPhase.Finished &&
                series.CompletedRounds < series.TotalRounds &&
                series.IntermissionRemainingTicks == 0 &&
                !series.PreparingNextRound,
            InfectionSeriesStatus.InProgress when series.CompletedRounds == series.CurrentRound =>
                series.CurrentRound < series.TotalRounds &&
                state.Phase is MatchPhase.Finished or MatchPhase.Lobby or MatchPhase.Ready &&
                (!series.PreparingNextRound || series.IntermissionRemainingTicks == 0),
            InfectionSeriesStatus.InProgress when series.CompletedRounds == series.CurrentRound - 1 =>
                state.Phase is not MatchPhase.Finished &&
                series.IntermissionRemainingTicks == 0 &&
                !series.PreparingNextRound &&
                (state.Phase is MatchPhase.Lobby or MatchPhase.Ready ||
                 state.Hunters.Contains(expectedInitialHunter, StringComparer.Ordinal)),
            _ => false,
        };
    }

    private static bool IsSessionId(string? value) =>
        value is { Length: 32 } && value.All(Uri.IsHexDigit);

    private static bool IsParticipantId(string? value) =>
        value is { Length: >= 1 and <= 32 } &&
        value.All(character => char.IsAsciiLetterOrDigit(character) || character is '-' or '_');

    private static bool IsMatchId(string? value) =>
        value is { Length: >= 1 and <= 64 } &&
        value.All(character => char.IsAsciiLetterOrDigit(character) || character is '-' or '_');

    private static bool IsBoundedText(string? value, int maximumLength) =>
        IsSafeText(value, maximumLength, checked(maximumLength * 4));

    private static bool IsSafeText(string? value, int maximumLength, int maximumUtf8Bytes) =>
        !string.IsNullOrWhiteSpace(value) && value.Length <= maximumLength &&
        value.IsNormalized(NormalizationForm.FormC) &&
        Encoding.UTF8.GetByteCount(value) <= maximumUtf8Bytes &&
        HasSafeUnicodeCategories(value);

    private static bool HasSafeUnicodeCategories(string value)
    {
        foreach (var rune in value.EnumerateRunes())
        {
            var category = Rune.GetUnicodeCategory(rune);
            if (rune.Value == Rune.ReplacementChar.Value ||
                category is UnicodeCategory.Control or UnicodeCategory.Format or
                    UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator ||
                category == UnicodeCategory.SpaceSeparator && rune.Value != ' ')
            {
                return false;
            }
        }

        return true;
    }

    private static bool IsProtocolCode(string? value, int maximumLength) =>
        value is { Length: >= 1 } && value.Length <= maximumLength &&
        value.All(character => char.IsAsciiLetterOrDigit(character) || character is '-' or '_' or '.');

    private static bool IsDisplayName(string? value) =>
        IsSafeText(value, 64, 256);

    private static bool IsDroneDisplayName(string? value) =>
        IsDisplayName(value) && DroneProfileDisplayName.IsPlausible(value);

    private static bool IsValidConfiguration(MatchConfigurationMessage configuration)
    {
        var playerCaptureRadii = configuration.PlayerCaptureRadii ??
            Array.Empty<PlayerCaptureRadiusConfiguration>();
        var maximumConfiguredRadius = Math.Max(
            configuration.CaptureRadiusMeters,
            playerCaptureRadii.Count == 0
                ? configuration.CaptureRadiusMeters
                : playerCaptureRadii.Max(value => value?.CaptureRadiusMeters ?? float.NaN));
        var maximumEffectiveRadius = maximumConfiguredRadius;
        if (configuration.EasyHunterEnabled)
        {
            maximumEffectiveRadius = Math.Max(
                maximumEffectiveRadius,
                configuration.EasyHunterMaximumRadiusMeters);
        }
        if (configuration.ScoreGapEasyHunterEnabled)
        {
            maximumEffectiveRadius = Math.Max(
                maximumEffectiveRadius,
                configuration.ScoreGapEasyHunterMaximumRadiusMeters);
        }
        return IsSessionId(configuration.SessionId) && IsMatchId(configuration.MatchId) &&
        IsParticipantId(configuration.HostParticipantId) && IsParticipantId(configuration.ClientParticipantId) &&
        !string.Equals(configuration.HostParticipantId, configuration.ClientParticipantId, StringComparison.Ordinal) &&
        IsDisplayName(configuration.HostDisplayName) && IsDisplayName(configuration.ClientDisplayName) &&
        Enum.IsDefined(configuration.GameMode) &&
        float.IsFinite(configuration.CaptureRadiusMeters) && configuration.CaptureRadiusMeters is >= 0.1f and <= 25f &&
        float.IsFinite(configuration.EasyHunterMaximumRadiusMeters) &&
        configuration.EasyHunterMaximumRadiusMeters is >= 0.1f and <= 25f &&
        configuration.EasyHunterRampMilliseconds is >= 1_000 and <= 3_600_000 &&
        float.IsFinite(configuration.ScoreGapEasyHunterMaximumRadiusMeters) &&
        configuration.ScoreGapEasyHunterMaximumRadiusMeters is >= 0.1f and <= 25f &&
        configuration.ScoreGapEasyHunterFullAssistGapMilliseconds is >= 1_000 and <= 3_600_000 &&
        playerCaptureRadii.Count <= 8 && playerCaptureRadii.All(value =>
            value is not null &&
            IsParticipantId(value.ParticipantId) &&
            float.IsFinite(value.CaptureRadiusMeters) && value.CaptureRadiusMeters is >= 0.1f and <= 25f) &&
        playerCaptureRadii.Select(value => value.ParticipantId).Distinct(StringComparer.Ordinal).Count() ==
            playerCaptureRadii.Count &&
        (!configuration.EasyHunterEnabled || configuration.EasyHunterMaximumRadiusMeters >= maximumConfiguredRadius) &&
        (!configuration.ScoreGapEasyHunterEnabled ||
            configuration.ScoreGapEasyHunterMaximumRadiusMeters >= maximumConfiguredRadius) &&
        float.IsFinite(configuration.RearmDistanceMeters) &&
        configuration.RearmDistanceMeters > maximumEffectiveRadius && configuration.RearmDistanceMeters <= 100f &&
        configuration.RecaptureProtectionMilliseconds is >= 0 and <= 60_000 &&
        configuration.InitialCountdownMilliseconds is >= 0 and <= 60_000 &&
        configuration.MatchDurationSeconds is null or >= 1 and <= 86_400 &&
        configuration.InfectionRotationCount is >= 1 and <= 3 &&
        (configuration.GameMode != ChaseAndTagGameMode.Infection || configuration.MatchDurationSeconds is not null) &&
        configuration.RematchAutoReturnSeconds is >= 5 and <= 30 &&
        (string.Equals(configuration.InitialHunterId, configuration.HostParticipantId, StringComparison.Ordinal) ||
         string.Equals(configuration.InitialHunterId, configuration.ClientParticipantId, StringComparison.Ordinal) ||
         string.Equals(configuration.InitialHunterId, MatchConfigurationSelections.RandomInitialHunter, StringComparison.Ordinal)) &&
        configuration.RequiresRealTelemetry &&
        AvatarPayload.IsValidOptional(configuration.HostAvatarBase64) &&
        AvatarPayload.IsValidOptional(configuration.ClientAvatarBase64);
    }

    private static bool IsValidGroupConfiguration(GroupMatchConfigurationMessage configuration)
    {
        if (configuration.Participants is not { Count: >= 2 and <= 8 } participants ||
            participants.Any(value => value is null ||
                !IsParticipantId(value.ParticipantId) || !IsDisplayName(value.DisplayName) ||
                !AvatarPayload.IsValidOptional(value.AvatarBase64)) ||
            participants.Select(value => value.ParticipantId)
                .Distinct(StringComparer.Ordinal).Count() != participants.Count ||
            !participants.Any(value => string.Equals(
                value.ParticipantId,
                configuration.HostParticipantId,
                StringComparison.Ordinal)) ||
            !participants.Any(value => string.Equals(
                value.ParticipantId,
                configuration.RecipientParticipantId,
                StringComparison.Ordinal)))
        {
            return false;
        }

        var radii = configuration.PlayerCaptureRadii ??
            Array.Empty<PlayerCaptureRadiusConfiguration>();
        var participantIds = participants.Select(value => value.ParticipantId)
            .ToHashSet(StringComparer.Ordinal);
        var maximumConfiguredRadius = Math.Max(
            configuration.CaptureRadiusMeters,
            radii.Count == 0
                ? configuration.CaptureRadiusMeters
                : radii.Max(value => value?.CaptureRadiusMeters ?? float.NaN));
        var maximumEffectiveRadius = maximumConfiguredRadius;
        if (configuration.EasyHunterEnabled)
        {
            maximumEffectiveRadius = Math.Max(
                maximumEffectiveRadius,
                configuration.EasyHunterMaximumRadiusMeters);
        }
        if (configuration.ScoreGapEasyHunterEnabled)
        {
            maximumEffectiveRadius = Math.Max(
                maximumEffectiveRadius,
                configuration.ScoreGapEasyHunterMaximumRadiusMeters);
        }
        return IsSessionId(configuration.SessionId) && IsMatchId(configuration.MatchId) &&
            IsParticipantId(configuration.HostParticipantId) &&
            IsParticipantId(configuration.RecipientParticipantId) &&
            Enum.IsDefined(configuration.GameMode) &&
            float.IsFinite(configuration.CaptureRadiusMeters) &&
            configuration.CaptureRadiusMeters is >= 0.1f and <= 25f &&
            float.IsFinite(configuration.EasyHunterMaximumRadiusMeters) &&
            configuration.EasyHunterMaximumRadiusMeters is >= 0.1f and <= 25f &&
            configuration.EasyHunterRampMilliseconds is >= 1_000 and <= 3_600_000 &&
            float.IsFinite(configuration.ScoreGapEasyHunterMaximumRadiusMeters) &&
            configuration.ScoreGapEasyHunterMaximumRadiusMeters is >= 0.1f and <= 25f &&
            configuration.ScoreGapEasyHunterFullAssistGapMilliseconds is >= 1_000 and <= 3_600_000 &&
            radii.Count <= participants.Count && radii.All(value =>
                value is not null && participantIds.Contains(value.ParticipantId) &&
                float.IsFinite(value.CaptureRadiusMeters) &&
                value.CaptureRadiusMeters is >= 0.1f and <= 25f) &&
            radii.Select(value => value.ParticipantId).Distinct(StringComparer.Ordinal).Count() == radii.Count &&
            (!configuration.EasyHunterEnabled ||
                configuration.EasyHunterMaximumRadiusMeters >= maximumConfiguredRadius) &&
            (!configuration.ScoreGapEasyHunterEnabled ||
                configuration.ScoreGapEasyHunterMaximumRadiusMeters >= maximumConfiguredRadius) &&
            float.IsFinite(configuration.RearmDistanceMeters) &&
            configuration.RearmDistanceMeters > maximumEffectiveRadius &&
            configuration.RearmDistanceMeters <= 100f &&
            configuration.RecaptureProtectionMilliseconds is >= 0 and <= 60_000 &&
            configuration.InitialCountdownMilliseconds is >= 0 and <= 60_000 &&
            configuration.MatchDurationSeconds is null or >= 1 and <= 86_400 &&
            configuration.InfectionRotationCount is >= 1 and <= 3 &&
            (configuration.GameMode != ChaseAndTagGameMode.Infection ||
                configuration.MatchDurationSeconds is not null) &&
            configuration.RematchAutoReturnSeconds is >= 5 and <= 30 &&
            (participantIds.Contains(configuration.InitialHunterId) || string.Equals(
                configuration.InitialHunterId,
                MatchConfigurationSelections.RandomInitialHunter,
                StringComparison.Ordinal)) &&
            configuration.RequiresRealTelemetry;
    }

    private static bool IsBase64(string? value, int expectedBytes)
    {
        if (string.IsNullOrEmpty(value) || value.Length > 4 * ((expectedBytes + 2) / 3))
        {
            return false;
        }

        Span<byte> destination = stackalloc byte[expectedBytes];
        return Convert.TryFromBase64String(value, destination, out var written) && written == expectedBytes;
    }
}
