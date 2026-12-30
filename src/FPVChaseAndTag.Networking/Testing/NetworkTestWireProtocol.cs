using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace FPVChaseAndTag.Networking.Testing;

public enum NetworkTestMessageType
{
    Hello = 1,
    HelloAcknowledgement = 2,
    ReliableProbe = 3,
    ReliableAcknowledgement = 4,
    UnreliableProbe = 5,
    UnreliableAcknowledgement = 6,
    TimeRequest = 7,
    TimeResponse = 8,
    CaptureEvent = 9,
    CaptureAcknowledgement = 10,
    ReconnectOffer = 11,
    ReconnectAcknowledgement = 12,
    Complete = 13,
    Goodbye = 14,
    TimeResult = 15,
}

public sealed record NetworkTestWireMessage(
    int Version,
    NetworkTestMessageType Type,
    string TestId,
    ulong Sequence,
    long TimestampMicroseconds,
    long AuxiliaryTimestampOne,
    long AuxiliaryTimestampTwo,
    string? Code,
    string? PayloadBase64,
    string? InvitationCode);

public static class NetworkTestWireProtocol
{
    public const int CurrentVersion = 1;
    public const int MaximumMessageBytes = 16 * 1024;
    public const int MaximumProbePayloadBytes = 1_024;
    public const int MaximumInvitationCharacters = 12_000;
    private static readonly JsonSerializerOptions s_json = new(JsonSerializerDefaults.Web)
    {
        AllowTrailingCommas = false,
        MaxDepth = 8,
        PropertyNameCaseInsensitive = false,
        ReadCommentHandling = JsonCommentHandling.Disallow,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
    };

    public static byte[] Encode(NetworkTestWireMessage message)
    {
        Validate(message);
        var bytes = JsonSerializer.SerializeToUtf8Bytes(message, s_json);
        if (bytes.Length > MaximumMessageBytes)
        {
            CryptographicOperations.ZeroMemory(bytes);
            throw new InvalidOperationException("The network test message is too large.");
        }
        return bytes;
    }

    public static bool TryDecode(ReadOnlySpan<byte> bytes, out NetworkTestWireMessage? message, out string error)
    {
        message = null;
        error = string.Empty;
        if (bytes.IsEmpty || bytes.Length > MaximumMessageBytes)
        {
            error = "invalid-size";
            return false;
        }

        try
        {
            message = JsonSerializer.Deserialize<NetworkTestWireMessage>(bytes, s_json);
            if (message is null)
            {
                error = "empty-message";
                return false;
            }
            Validate(message);
            return true;
        }
        catch (Exception exception) when (exception is JsonException or FormatException or ArgumentException or InvalidOperationException)
        {
            message = null;
            error = "invalid-message";
            return false;
        }
    }

    public static string HashPayload(string? payloadBase64)
    {
        var payload = DecodePayload(payloadBase64);
        try
        {
            return Convert.ToHexString(SHA256.HashData(payload)).ToLowerInvariant();
        }
        finally
        {
            CryptographicOperations.ZeroMemory(payload);
        }
    }

    private static void Validate(NetworkTestWireMessage message)
    {
        if (message.Version != CurrentVersion || !Enum.IsDefined(message.Type) ||
            message.TestId.Length != 32 || message.TestId.Any(character => !Uri.IsHexDigit(character)) ||
            message.Sequence == 0 || message.TimestampMicroseconds < 0 ||
            message.AuxiliaryTimestampOne < 0 || message.AuxiliaryTimestampTwo < 0)
        {
            throw new FormatException("The network test message fields are invalid.");
        }

        if (message.Code is { } code &&
            (code.Length is < 1 or > 128 || code.Any(character =>
                !char.IsAsciiLetterOrDigit(character) && character is not '-' and not '_' and not ':')))
        {
            throw new FormatException("The network test code is invalid.");
        }

        if (message.InvitationCode is { } invitation &&
            (invitation.Length is < 1 or > MaximumInvitationCharacters || invitation.Any(char.IsControl)))
        {
            throw new FormatException("The reconnect invitation is invalid.");
        }

        if (message.Type is NetworkTestMessageType.ReliableProbe or NetworkTestMessageType.UnreliableProbe)
        {
            _ = DecodePayload(message.PayloadBase64);
        }
        else if (message.PayloadBase64 is not null)
        {
            throw new FormatException("A payload is not allowed for this message type.");
        }

        if ((message.Type == NetworkTestMessageType.ReconnectOffer) != (message.InvitationCode is not null))
        {
            throw new FormatException("The reconnect invitation is missing or unexpected.");
        }
    }

    private static byte[] DecodePayload(string? payloadBase64)
    {
        if (string.IsNullOrEmpty(payloadBase64) || payloadBase64.Length > 4 * ((MaximumProbePayloadBytes + 2) / 3))
        {
            throw new FormatException("The probe payload is invalid.");
        }

        var payload = Convert.FromBase64String(payloadBase64);
        if (payload.Length is < 1 or > MaximumProbePayloadBytes)
        {
            CryptographicOperations.ZeroMemory(payload);
            throw new FormatException("The probe payload is invalid.");
        }
        return payload;
    }
}
