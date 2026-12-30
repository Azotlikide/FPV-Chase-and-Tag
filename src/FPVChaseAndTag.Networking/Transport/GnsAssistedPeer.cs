using System.Buffers;
using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using FPVChaseAndTag.Networking.Security;
using Valve.Sockets;

namespace FPVChaseAndTag.Networking.Transport;

public readonly record struct AssistedTrafficMetrics(
    float OutPacketsPerSecond,
    float OutBytesPerSecond,
    float InPacketsPerSecond,
    float InBytesPerSecond,
    int SentUnacknowledgedReliableBytes);

public readonly record struct AssistedConnectionDiagnostics(
    bool Connected,
    ConnectionPath Path,
    int RoundTripMilliseconds,
    float LocalQualityPercent,
    float RemoteQualityPercent,
    int MaximumJitterMicroseconds,
    int PendingReliableBytes,
    int PendingUnreliableBytes,
    AssistedTrafficMetrics Traffic,
    long DroppedExpiringPackets = 0,
    long RejectedReliablePackets = 0);

/// <summary>
/// One authenticated GNS peer whose rendezvous messages use the optional
/// self-hosted signaling service. The service never receives game packets.
/// </summary>
public sealed partial class GnsAssistedPeer : IAsyncDisposable
{
    private const int ConnectionFlagUnauthenticated = 1;
    private const int ConnectionFlagUnencrypted = 2;
    private const int ConnectionFlagLoopbackBuffers = 4;
    private const int ConnectionFlagFast = 8;
    private const int ConnectionFlagRelayed = 16;
    private const int IceCandidatePrivate = 2;
    private const int IceCandidatePublic = 4;
    private const int MaximumReceivedPackets = 256;
    private const int MaximumRoomResponseBytes = 65_536;
    private const int ProtocolVersion = 1;
    private static readonly JsonSerializerOptions s_json = new(JsonSerializerDefaults.Web)
    {
        AllowTrailingCommas = false,
        MaxDepth = 8,
        PropertyNameCaseInsensitive = false,
        ReadCommentHandling = JsonCommentHandling.Disallow,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
    };

    private readonly NetworkingSockets _sockets;
    private readonly NetworkingUtils _utils;
    private readonly GnsStatusCallbackAdapter _statusCallback;
    private readonly GnsCustomSignalingBridge _signaling;
    private readonly BoundedInbox<ReceivedPacket> _inbox = new(MaximumReceivedPackets);
    private readonly string _expectedPeerIdentity;
    private readonly bool _isHost;
    private readonly DateTimeOffset _signalingExpiresAtUtc;
    private uint _connection;
    private int _disposed;
    private int _inboxFailureSignaled;

    private GnsAssistedPeer(
        NetworkingSockets sockets,
        NetworkingUtils utils,
        GnsCustomSignalingBridge signaling,
        string expectedPeerIdentity,
        bool isHost,
        DateTimeOffset signalingExpiresAtUtc)
    {
        _sockets = sockets;
        _utils = utils;
        _signaling = signaling;
        _expectedPeerIdentity = expectedPeerIdentity;
        _isHost = isHost;
        _signalingExpiresAtUtc = signalingExpiresAtUtc.ToUniversalTime();
        _statusCallback = new GnsStatusCallbackAdapter(utils, OnStatusChanged);
        _utils.SetDebugCallback(DebugType.Important, OnDebug);
        _signaling.IncomingConnection += OnIncomingConnection;
    }

    public AssistedInvitation? Invitation { get; private set; }
    public bool IsHost => _isHost;
    public bool Connected { get; private set; }
    public bool SecurityVerified { get; private set; }
    public long NowMicroseconds => _utils.Time;
    public ConnectionState LastState { get; private set; }
    public string? FailureCode { get; private set; }
    public string? NativeDiagnosticCode { get; private set; }
    public int LastEndReason { get; private set; }


}
