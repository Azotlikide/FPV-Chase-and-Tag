using System.Buffers;
using System.Net;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading.Channels;
using Valve.Sockets;

namespace FPVChaseAndTag.Networking.Transport;

internal enum SignalingInboundPayloadKind
{
    Invalid = 0,
    Signal = 1,
    Error = 2,
}

internal readonly record struct SignalingInboundPayloadClassification(
    SignalingInboundPayloadKind Kind,
    string? FailureCode = null);

/// <summary>
/// Bridges opaque GameNetworkingSockets rendezvous messages to the bounded
/// FPV Chase &amp; Tag signaling WebSocket. Game traffic never enters this
/// channel; once ICE has selected a route, it flows directly through GNS.
/// </summary>
public sealed partial class GnsCustomSignalingBridge : IAsyncDisposable
{
    public const int MaximumSignalBytes = 8_192;
    public const int MaximumEnvelopeBytes = 12_288;
    public const ulong MaximumSequence = 9_007_199_254_740_991;
    private const int ProtocolVersion = 1;
    private const int QueueCapacity = 64;
    private const string NativeLibraryName = "GameNetworkingSockets";

    private static readonly SendSignalCallback s_sendSignal = SendSignal;
    private static readonly ReleaseCallback s_release = Release;
    private static readonly OnConnectRequestCallback s_onConnectRequest = OnConnectRequest;
    private static readonly SendRejectionSignalCallback s_sendRejection = SendRejectionSignal;
    private static readonly SearchValues<char> s_hexCharacters = SearchValues.Create("0123456789abcdefABCDEF");
    private static readonly JsonSerializerOptions s_json = new(JsonSerializerDefaults.Web)
    {
        AllowTrailingCommas = false,
        MaxDepth = 8,
        PropertyNameCaseInsensitive = false,
        ReadCommentHandling = JsonCommentHandling.Disallow,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
    };

    private readonly NetworkingSockets _sockets;
    private readonly ClientWebSocket _webSocket = new();
    private readonly SequencedSignalingOutboundQueue _outbound = new(QueueCapacity);
    private readonly CancellationTokenSource _shutdown = new();
    private readonly HashSet<string> _remotePeerIds;
    private readonly SignalingPeerSequenceGuard _receivedSequences;
    private readonly int _localVirtualPort;
    private Task? _receiveTask;
    private Task? _sendTask;
    private int _disposed;
    private string? _failureCode;

    public GnsCustomSignalingBridge(
        NetworkingSockets sockets,
        Uri webSocketUri,
        string accessToken,
        string remotePeerId,
        int localVirtualPort = 0,
        bool allowInsecureLoopback = false)
        : this(
            sockets,
            webSocketUri,
            accessToken,
            [remotePeerId],
            localVirtualPort,
            allowInsecureLoopback)
    {
    }

    public GnsCustomSignalingBridge(
        NetworkingSockets sockets,
        Uri webSocketUri,
        string accessToken,
        IReadOnlyCollection<string> remotePeerIds,
        int localVirtualPort = 0,
        bool allowInsecureLoopback = false)
    {
        ArgumentNullException.ThrowIfNull(sockets);
        ArgumentNullException.ThrowIfNull(webSocketUri);
        ArgumentNullException.ThrowIfNull(remotePeerIds);
        if (remotePeerIds.Count is < 1 or > 7)
        {
            throw new ArgumentOutOfRangeException(nameof(remotePeerIds));
        }
        _remotePeerIds = new HashSet<string>(StringComparer.Ordinal);
        foreach (var remotePeerId in remotePeerIds)
        {
            ValidatePeerId(remotePeerId, nameof(remotePeerIds));
            if (!_remotePeerIds.Add(remotePeerId))
            {
                throw new ArgumentException("Remote peer identities must be unique.", nameof(remotePeerIds));
            }
        }
        _receivedSequences = new SignalingPeerSequenceGuard(_remotePeerIds);
        ValidateToken(accessToken);
        if (localVirtualPort is < 0 or > 65_535)
        {
            throw new ArgumentOutOfRangeException(nameof(localVirtualPort));
        }

        ValidateWebSocketUri(webSocketUri, allowInsecureLoopback);
        _sockets = sockets;
        WebSocketUri = webSocketUri;
        _localVirtualPort = localVirtualPort;
        _webSocket.Options.SetRequestHeader("Authorization", $"Bearer {accessToken}");
    }

    public Uri WebSocketUri { get; }

    public string? FailureCode => Volatile.Read(ref _failureCode);

    public event Action<uint>? IncomingConnection;

    public event Action<uint, string>? IncomingPeerConnection;

    internal bool IsRemotePeerAllowed(string peerId) => _remotePeerIds.Contains(peerId);


}

internal sealed class SignalingPeerSequenceGuard
{
    private readonly HashSet<string> _allowedPeers;
    private readonly Dictionary<string, ulong> _lastSequences = new(StringComparer.Ordinal);

    public SignalingPeerSequenceGuard(IEnumerable<string> allowedPeers)
    {
        ArgumentNullException.ThrowIfNull(allowedPeers);
        _allowedPeers = new HashSet<string>(allowedPeers, StringComparer.Ordinal);
        if (_allowedPeers.Count is < 1 or > 7)
        {
            throw new ArgumentException("The signaling peer set is invalid.", nameof(allowedPeers));
        }
    }

    public bool TryAccept(string peerId, ulong sequence)
    {
        if (!_allowedPeers.Contains(peerId) ||
            sequence is 0 or > GnsCustomSignalingBridge.MaximumSequence ||
            _lastSequences.TryGetValue(peerId, out var previous) && sequence <= previous)
        {
            return false;
        }
        _lastSequences[peerId] = sequence;
        return true;
    }
}
