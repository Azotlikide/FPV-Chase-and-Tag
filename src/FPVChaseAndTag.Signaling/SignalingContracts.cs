using System.Text;

namespace FPVChaseAndTag.Signaling;

public static class SignalingProtocol
{
    public const int CurrentVersion = 1;
    public const int MinimumRoomLifetimeSeconds = 30;
    public const int MaximumRoomLifetimeSeconds = 3_600;
    public const int MinimumPeers = 2;
    public const int MaximumPeers = 8;
    public const int AccessTokenBytes = 32;
    public const int MaximumSignalBytes = 8_192;
    public const int MaximumEnvelopeBytes = 12_288;
    public const ulong MaximumSequence = 9_007_199_254_740_991;
    public const int DefaultPeerQueueCapacity = 64;
    public const int MaximumOutboundQueuedBytes = DefaultPeerQueueCapacity * MaximumEnvelopeBytes;
    public static readonly TimeSpan OutboundSendTimeout = TimeSpan.FromSeconds(10);
}

public sealed record CreateRoomRequest(IReadOnlyList<string> PeerIds, int LifetimeSeconds);

public sealed record PeerCredential(string PeerId, string AccessToken);

public sealed record CreateRoomResponse(
    int Version,
    string RoomId,
    DateTimeOffset ExpiresAt,
    IReadOnlyList<PeerCredential> Credentials);

public sealed record OutboundSignal(
    int Version,
    string ToPeerId,
    ulong Sequence,
    string PayloadBase64);

public sealed record InboundSignal(
    string Type,
    int Version,
    string FromPeerId,
    ulong Sequence,
    string PayloadBase64);

public sealed record SignalingError(string Type, int Version, string Code);

public sealed record SignalingHealth(
    string Status,
    int ProtocolVersion,
    bool CarriesGameTraffic,
    bool RequiresEndToEndPeerAuthentication);

public sealed record SignalingReadiness(
    string Status,
    int ProtocolVersion,
    int ActiveRooms,
    bool StorageReady,
    bool SecurityReady);

public static class SignalingPeerIdentity
{
    public static bool IsValid(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return false;
        }

        if (value.StartsWith("str:", StringComparison.Ordinal))
        {
            var identity = value.AsSpan(4);
            return Encoding.UTF8.GetByteCount(identity) is >= 1 and <= 31 &&
                !identity.ContainsAny('\0', '\r', '\n');
        }

        if (!value.StartsWith("gen:", StringComparison.Ordinal))
        {
            return false;
        }

        var generic = value.AsSpan(4);
        return IsHex(generic);
    }

    private static bool IsHex(ReadOnlySpan<char> value)
    {
        if (value.Length is < 2 or > 64 || value.Length % 2 != 0)
        {
            return false;
        }

        foreach (var character in value)
        {
            if (!char.IsAsciiHexDigit(character))
            {
                return false;
            }
        }

        return true;
    }
}
