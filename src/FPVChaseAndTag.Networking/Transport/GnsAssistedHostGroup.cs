using System.Buffers;
using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using FPVChaseAndTag.Networking.Security;
using Valve.Sockets;

namespace FPVChaseAndTag.Networking.Transport;

public sealed record AssistedHostInvitationSlot(
    string ParticipantId,
    AssistedInvitation Invitation);

public readonly record struct AssistedGroupReceivedPacket(
    string ParticipantId,
    ReceivedPacket Packet);

public sealed record AssistedGroupPeerSnapshot(
    string ParticipantId,
    bool Connected,
    bool SecurityVerified,
    ConnectionState State,
    string? FailureCode,
    int LastEndReason,
    DirectConnectionMetrics Metrics,
    AssistedConnectionDiagnostics Diagnostics);

/// <summary>
/// One authenticated host-side GNS runtime for up to seven clients. Rendezvous
/// signals share one bounded WebSocket, while every gameplay packet remains on
/// its authenticated direct GNS connection.
/// </summary>
public sealed class GnsAssistedHostGroup : IAsyncDisposable
{
    public const int MaximumClients = 7;
    private const int ConnectionFlagUnauthenticated = 1;
    private const int ConnectionFlagUnencrypted = 2;
    private const int ConnectionFlagLoopbackBuffers = 4;
    private const int ConnectionFlagFast = 8;
    private const int ConnectionFlagRelayed = 16;
    private const int IceCandidatePrivate = 2;
    private const int IceCandidatePublic = 4;
    private const int MaximumRoomResponseBytes = 65_536;
    private const int ProtocolVersion = 1;
    private const int MaximumPacketsPerPeerPoll = 32;
    private const int MaximumGroupInboxPackets = MaximumClients * 128;
    private static readonly JsonSerializerOptions s_json = new(JsonSerializerDefaults.Web)
    {
        AllowTrailingCommas = false,
        MaxDepth = 8,
        PropertyNameCaseInsensitive = false,
        ReadCommentHandling = JsonCommentHandling.Disallow,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
    };

    private readonly object _gate = new();
    private readonly NetworkingSockets _sockets;
    private readonly NetworkingUtils _utils;
    private readonly GnsStatusCallbackAdapter _statusCallback;
    private readonly GnsCustomSignalingBridge _signaling;
    private readonly BoundedInbox<AssistedGroupReceivedPacket> _inbox = new(MaximumGroupInboxPackets);
    private readonly Dictionary<string, PeerState> _peersByIdentity;
    private readonly Dictionary<string, PeerState> _peersByParticipant;
    private readonly Dictionary<uint, PeerState> _peersByConnection = [];
    private readonly IReadOnlyList<AssistedHostInvitationSlot> _invitationSlots;
    private readonly DateTimeOffset _signalingExpiresAtUtc;
    private int _disposed;
    private string? _failureCode;

    private GnsAssistedHostGroup(
        NetworkingSockets sockets,
        NetworkingUtils utils,
        GnsCustomSignalingBridge signaling,
        IReadOnlyList<PreparedClient> clients,
        IReadOnlyList<AssistedHostInvitationSlot> invitationSlots,
        DateTimeOffset signalingExpiresAtUtc)
    {
        _sockets = sockets;
        _utils = utils;
        _signaling = signaling;
        _signalingExpiresAtUtc = signalingExpiresAtUtc.ToUniversalTime();
        _invitationSlots = invitationSlots;
        _peersByIdentity = clients.ToDictionary(
            client => client.ClientIdentity,
            client => new PeerState(client.ParticipantId, client.ClientIdentity),
            StringComparer.Ordinal);
        _peersByParticipant = _peersByIdentity.Values.ToDictionary(
            peer => peer.ParticipantId,
            StringComparer.Ordinal);
        _statusCallback = new GnsStatusCallbackAdapter(_utils, OnStatusChanged);
        _utils.SetDebugCallback(DebugType.Important, OnDebug);
        _signaling.IncomingPeerConnection += OnIncomingPeerConnection;
    }

    public IReadOnlyList<AssistedHostInvitationSlot> InvitationSlots => _invitationSlots;

    public long NowMicroseconds => _utils.Time;

    public string? FailureCode => Volatile.Read(ref _failureCode) ??
        GnsAssistedPeer.ResolvePreConnectionFailure(
            ConnectedCount > 0,
            _signaling.FailureCode,
            _signalingExpiresAtUtc,
            DateTimeOffset.UtcNow);

    public int ConnectedCount
    {
        get
        {
            lock (_gate)
            {
                return _peersByParticipant.Values.Count(peer => peer.Connected && peer.SecurityVerified);
            }
        }
    }

    public static Task<GnsAssistedHostGroup> CreateAsync(
        Uri signalingService,
        IReadOnlyList<string> participantIds,
        TimeSpan invitationLifetime,
        bool allowInsecureLoopback = false,
        AssistedTransportOptions? transportOptions = null,
        CancellationToken cancellationToken = default) =>
        CreateCoreAsync(
            signalingService,
            creationKey: null,
            participantIds,
            invitationLifetime,
            allowInsecureLoopback,
            transportOptions,
            cancellationToken);

    public static Task<GnsAssistedHostGroup> CreateAsync(
        Uri signalingService,
        string creationKey,
        IReadOnlyList<string> participantIds,
        TimeSpan invitationLifetime,
        bool allowInsecureLoopback = false,
        AssistedTransportOptions? transportOptions = null,
        CancellationToken cancellationToken = default) =>
        CreateCoreAsync(
            signalingService,
            creationKey,
            participantIds,
            invitationLifetime,
            allowInsecureLoopback,
            transportOptions,
            cancellationToken);

    private static async Task<GnsAssistedHostGroup> CreateCoreAsync(
        Uri signalingService,
        string? creationKey,
        IReadOnlyList<string> participantIds,
        TimeSpan invitationLifetime,
        bool allowInsecureLoopback,
        AssistedTransportOptions? transportOptions,
        CancellationToken cancellationToken)
    {
        ValidateParticipantIds(participantIds);
        ValidateServiceEndpoint(signalingService, allowInsecureLoopback);
        ValidateCreationKey(creationKey);
        if (invitationLifetime < TimeSpan.FromSeconds(30) || invitationLifetime > TimeSpan.FromHours(1))
        {
            throw new ArgumentOutOfRangeException(nameof(invitationLifetime));
        }

        transportOptions ??= AssistedTransportOptions.LocalOnly;
        transportOptions.Validate();
        var now = DateTimeOffset.UtcNow;
        using var authority = NetworkingCertificateAuthority.Create(
            now,
            invitationLifetime + TimeSpan.FromMinutes(2));
        var hostIdentity = NewIdentity("host");
        var hostCertificate = authority.Issue(
            hostIdentity,
            now,
            invitationLifetime + TimeSpan.FromMinutes(1));
        var preparedClients = participantIds
            .Select(participantId => new PreparedClient(participantId, NewIdentity("client")))
            .ToArray();
        var requestedPeerIds = new[] { hostIdentity }
            .Concat(preparedClients.Select(client => client.ClientIdentity))
            .ToArray();
        var room = await CreateRoomAsync(
            signalingService,
            creationKey,
            requestedPeerIds,
            invitationLifetime,
            cancellationToken).ConfigureAwait(false);
        ValidateRoom(room, requestedPeerIds);

        var credentials = room.Credentials.ToDictionary(
            credential => credential.PeerId,
            StringComparer.Ordinal);
        var invitationSlots = new List<AssistedHostInvitationSlot>(preparedClients.Length);
        try
        {
            foreach (var client in preparedClients)
            {
                var clientCertificate = authority.Issue(
                    client.ClientIdentity,
                    now,
                    invitationLifetime + TimeSpan.FromMinutes(1));
                try
                {
                    invitationSlots.Add(new AssistedHostInvitationSlot(
                        client.ParticipantId,
                        new AssistedInvitation(
                            BuildPeerWebSocketUri(signalingService, room.RoomId, client.ClientIdentity),
                            hostIdentity,
                            client.ClientIdentity,
                            authority.RootCertificate,
                            clientCertificate,
                            credentials[client.ClientIdentity].AccessToken,
                            room.ExpiresAt,
                            allowInsecureLoopback)));
                }
                finally
                {
                    CryptographicOperations.ZeroMemory(clientCertificate);
                }
            }

            return await CreateNativeAsync(
                authority.RootCertificate,
                hostCertificate,
                BuildPeerWebSocketUri(signalingService, room.RoomId, hostIdentity),
                credentials[hostIdentity].AccessToken,
                preparedClients,
                invitationSlots,
                room.ExpiresAt,
                allowInsecureLoopback,
                transportOptions,
                cancellationToken).ConfigureAwait(false);
        }
        catch
        {
            foreach (var slot in invitationSlots)
            {
                slot.Invitation.Dispose();
            }
            throw;
        }
        finally
        {
            CryptographicOperations.ZeroMemory(hostCertificate);
        }
    }

    private static async Task<GnsAssistedHostGroup> CreateNativeAsync(
        string rootCertificate,
        byte[] hostCertificate,
        Uri hostWebSocketUri,
        string hostAccessToken,
        IReadOnlyList<PreparedClient> clients,
        IReadOnlyList<AssistedHostInvitationSlot> invitationSlots,
        DateTimeOffset expiresAtUtc,
        bool allowInsecureLoopback,
        AssistedTransportOptions transportOptions,
        CancellationToken cancellationToken)
    {
        NativeLibraryGate.Acquire();
        var initialized = false;
        NetworkingUtils? utils = null;
        GnsCustomSignalingBridge? signaling = null;
        try
        {
            if (!Library.Initialize(out _))
            {
                throw new InvalidOperationException("Native assisted group transport initialization failed.");
            }
            initialized = true;
            var sockets = new NetworkingSockets();
            utils = new NetworkingUtils();
            ConfigureNativeTransport(sockets, utils, rootCertificate, hostCertificate, transportOptions);
            signaling = new GnsCustomSignalingBridge(
                sockets,
                hostWebSocketUri,
                hostAccessToken,
                clients.Select(client => client.ClientIdentity).ToArray(),
                allowInsecureLoopback: allowInsecureLoopback);
            var group = new GnsAssistedHostGroup(
                sockets,
                utils,
                signaling,
                clients,
                invitationSlots,
                expiresAtUtc);
            try
            {
                await signaling.ConnectAsync(cancellationToken).ConfigureAwait(false);
                return group;
            }
            catch
            {
                signaling.IncomingPeerConnection -= group.OnIncomingPeerConnection;
                group._statusCallback.Dispose();
                throw;
            }
        }
        catch
        {
            if (signaling is not null)
            {
                await signaling.DisposeAsync().ConfigureAwait(false);
            }
            utils?.Dispose();
            if (initialized)
            {
                Library.Deinitialize();
            }
            NativeLibraryGate.Release();
            throw;
        }
    }

    private static void ConfigureNativeTransport(
        NetworkingSockets sockets,
        NetworkingUtils utils,
        string rootCertificate,
        byte[] hostCertificate,
        AssistedTransportOptions transportOptions)
    {
        if (!utils.SetGlobalConfigValueInt32(ConfigurationValue.Unencrypted, 0))
        {
            throw new InvalidOperationException("Unable to require native assisted transport encryption.");
        }
        var stunServers = AssistedTransportOptions.ParseStunServers(transportOptions.StunServerList);
        if (stunServers.Count != 0 &&
            !utils.SetGlobalConfigValueString(ConfigurationValue.P2PSTUNServerList, string.Join(',', stunServers)))
        {
            throw new InvalidOperationException("Unable to configure the ICE STUN server list.");
        }
        var allowedIceCandidates = IceCandidatePrivate | (stunServers.Count == 0 ? 0 : IceCandidatePublic);
        if (!utils.SetGlobalConfigValueInt32(ConfigurationValue.P2PTransportICEEnable, allowedIceCandidates) ||
            !utils.SetGlobalConfigValueInt32(
                ConfigurationValue.TimeoutInitial,
                transportOptions.InitialTimeoutMilliseconds))
        {
            throw new InvalidOperationException("Unable to configure the direct-only ICE policy.");
        }
        if (!sockets.AddTrustedRootCA(rootCertificate, out _) ||
            !sockets.SetCertificate(hostCertificate, out _) ||
            sockets.InitAuthentication() != Availability.Current)
        {
            throw new InvalidOperationException("Assisted group transport authentication is not ready.");
        }
    }

    public void Poll()
    {
        ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) != 0, this);
        _sockets.RunCallbacks();
        if (_signaling.FailureCode is { } signalingFailure)
        {
            Interlocked.CompareExchange(ref _failureCode, signalingFailure, null);
        }

        PeerState[] peers;
        lock (_gate)
        {
            peers = _peersByConnection.Values.Distinct().ToArray();
        }
        foreach (var peer in peers)
        {
            var connection = peer.Connection;
            if (connection == 0)
            {
                continue;
            }
            var info = default(ConnectionInfo);
            if (_sockets.GetConnectionInfo(connection, ref info))
            {
                peer.State = info.state;
                peer.LastEndReason = info.endReason;
            }
            _sockets.ReceiveMessagesOnConnection(connection, (in NetworkingMessage message) =>
            {
                if (message.length is <= 0 or >
                    Protocol.ProtocolCodec.MaximumEncodedMessageBytes)
                {
                    return;
                }
                var reliable = (message.flags & (int)SendFlags.Reliable) != 0;
                var packet = new AssistedGroupReceivedPacket(
                    peer.ParticipantId,
                    new ReceivedPacket(message.AsSpan().ToArray(), message.timeReceived, reliable));
                if (!_inbox.TryEnqueue(packet, critical: reliable) && reliable)
                {
                    FailPeer(peer, "reliable-inbox-overflow");
                }
            }, MaximumPacketsPerPeerPoll);
        }
    }

    public bool TryReceive(out AssistedGroupReceivedPacket packet)
    {
        if (_inbox.TryDequeue(out var item))
        {
            packet = item;
            return true;
        }
        packet = default;
        return false;
    }

    public bool TrySend(string participantId, ReadOnlySpan<byte> data, bool reliable)
    {
        ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) != 0, this);
        PeerState? peer;
        lock (_gate)
        {
            _peersByParticipant.TryGetValue(participantId, out peer);
        }
        if (peer is not { Connected: true, SecurityVerified: true } || peer.Connection == 0 ||
            data.IsEmpty || data.Length >
                Protocol.ProtocolCodec.MaximumEncodedMessageBytes)
        {
            return false;
        }
        var flags = reliable ? SendFlags.ReliableNoNagle : SendFlags.UnreliableNoDelay;
        if (_sockets.SendMessageToConnection(peer.Connection, data, flags) != Result.OK)
        {
            return false;
        }
        return !reliable || _sockets.FlushMessagesOnConnection(peer.Connection) == Result.OK;
    }

    public int Broadcast(ReadOnlySpan<byte> data, bool reliable, string? exceptParticipantId = null)
    {
        string[] participants;
        lock (_gate)
        {
            participants = _peersByParticipant.Values
                .Where(peer => peer.Connected && peer.SecurityVerified &&
                    !string.Equals(peer.ParticipantId, exceptParticipantId, StringComparison.Ordinal))
                .Select(peer => peer.ParticipantId)
                .ToArray();
        }
        var sent = 0;
        foreach (var participantId in participants)
        {
            if (TrySend(participantId, data, reliable))
            {
                sent++;
            }
        }
        return sent;
    }

    public IReadOnlyList<AssistedGroupPeerSnapshot> GetPeerSnapshots()
    {
        lock (_gate)
        {
            return _peersByParticipant.Values
                .OrderBy(peer => peer.ParticipantId, StringComparer.Ordinal)
                .Select(peer => new AssistedGroupPeerSnapshot(
                    peer.ParticipantId,
                    peer.Connected,
                    peer.SecurityVerified,
                    peer.State,
                    peer.FailureCode,
                    peer.LastEndReason,
                    GetMetrics(peer),
                    GetDiagnostics(peer)))
                .ToArray();
        }
    }

    public bool Disconnect(string participantId, string reason = "host removed participant")
    {
        PeerState? peer;
        lock (_gate)
        {
            _peersByParticipant.TryGetValue(participantId, out peer);
        }
        if (peer is null || peer.Connection == 0)
        {
            return false;
        }
        _sockets.CloseConnection(peer.Connection, 0, reason, enableLinger: true);
        return true;
    }

    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }
        uint[] connections;
        lock (_gate)
        {
            connections = _peersByConnection.Keys.ToArray();
        }
        foreach (var connection in connections)
        {
            _sockets.CloseConnection(connection, 0, "assisted group shutdown", enableLinger: true);
        }
        for (var index = 0; index < 3; index++)
        {
            _sockets.RunCallbacks();
            await Task.Yield();
        }
        _signaling.IncomingPeerConnection -= OnIncomingPeerConnection;
        await _signaling.DisposeAsync().ConfigureAwait(false);
        _statusCallback.Dispose();
        _utils.Dispose();
        foreach (var slot in _invitationSlots)
        {
            slot.Invitation.Dispose();
        }
        Library.Deinitialize();
        NativeLibraryGate.Release();
    }

    private void OnIncomingPeerConnection(uint connection, string clientIdentity)
    {
        if (connection == 0)
        {
            Interlocked.CompareExchange(ref _failureCode, "unexpected-connect-request", null);
            return;
        }
        lock (_gate)
        {
            if (!_peersByIdentity.TryGetValue(clientIdentity, out var peer) ||
                peer.Connection != 0 || _peersByConnection.ContainsKey(connection))
            {
                _sockets.CloseConnection(connection, 0, "host slot unavailable", false);
                return;
            }
            peer.Connection = connection;
            _peersByConnection.Add(connection, peer);
        }
    }

    private void OnStatusChanged(GnsStatusInfo status)
    {
        PeerState? peer;
        lock (_gate)
        {
            if (!_peersByConnection.TryGetValue(status.Connection, out peer))
            {
                var identity = status.ConnectionInfo.identity.ToString();
                if (!_peersByIdentity.TryGetValue(identity, out peer) || peer.Connection != 0)
                {
                    if (status.ConnectionInfo.state == ConnectionState.Connecting)
                    {
                        _sockets.CloseConnection(status.Connection, 0, "unauthorized participant", false);
                    }
                    return;
                }
                peer.Connection = status.Connection;
                _peersByConnection[status.Connection] = peer;
            }
        }

        peer.State = status.ConnectionInfo.state;
        peer.LastEndReason = status.ConnectionInfo.endReason;
        switch (status.ConnectionInfo.state)
        {
            case ConnectionState.Connecting:
                if (!IsExpectedSecurePeer(peer, status.ConnectionInfo, requireEncryption: false, out var initialFailure))
                {
                    FailPeer(peer, initialFailure);
                    return;
                }
                if (_sockets.AcceptConnection(status.Connection) != Result.OK)
                {
                    FailPeer(peer, "accept-failed");
                }
                break;
            case ConnectionState.Connected:
                if (!IsExpectedSecurePeer(peer, status.ConnectionInfo, requireEncryption: true, out var securityFailure))
                {
                    FailPeer(peer, securityFailure);
                    return;
                }
                if (ClassifyPath(status.ConnectionInfo) == ConnectionPath.Failed)
                {
                    FailPeer(peer, "relay-not-permitted");
                    return;
                }
                peer.SecurityVerified = true;
                peer.Connected = true;
                peer.FailureCode = null;
                break;
            case ConnectionState.ClosedByPeer:
            case ConnectionState.ProblemDetectedLocally:
                peer.Connected = false;
                peer.SecurityVerified = false;
                peer.FailureCode ??= _signaling.FailureCode ?? "connection-closed";
                lock (_gate)
                {
                    _peersByConnection.Remove(status.Connection);
                    if (peer.Connection == status.Connection)
                    {
                        peer.Connection = 0;
                    }
                }
                break;
        }
    }

    private void FailPeer(PeerState peer, string failureCode)
    {
        peer.FailureCode ??= failureCode;
        peer.Connected = false;
        peer.SecurityVerified = false;
        if (peer.Connection != 0)
        {
            _sockets.CloseConnection(peer.Connection, 0, "peer rejected", false);
        }
    }

    private static bool IsExpectedSecurePeer(
        PeerState peer,
        ConnectionInfo info,
        bool requireEncryption,
        out string failure)
    {
        if (!string.Equals(info.identity.ToString(), peer.ClientIdentity, StringComparison.Ordinal))
        {
            failure = "peer-identity-mismatch";
            return false;
        }
        if ((info.flags & ConnectionFlagUnauthenticated) != 0)
        {
            failure = "peer-unauthenticated";
            return false;
        }
        if (requireEncryption && (info.flags & ConnectionFlagUnencrypted) != 0)
        {
            failure = "transport-unencrypted";
            return false;
        }
        failure = string.Empty;
        return true;
    }

    private DirectConnectionMetrics GetMetrics(PeerState peer)
    {
        if (peer.Connection == 0)
        {
            return default;
        }
        var status = default(ConnectionStatus);
        if (_sockets.GetConnectionStatus(peer.Connection, ref status) != Result.OK)
        {
            return new DirectConnectionMetrics(peer.Connected, 0, 0, 0, 0);
        }
        return new DirectConnectionMetrics(
            peer.Connected,
            Math.Clamp(status.ping, 0, 120_000),
            ClampQuality(status.connectionQualityLocal),
            Math.Max(0, status.pendingReliable),
            Math.Max(0, status.pendingUnreliable),
            Math.Max(0, status.sentUnackedReliable),
            _inbox.RejectedNonCriticalCount + _inbox.EvictedNonCriticalCount,
            _inbox.RejectedCriticalCount);
    }

    private AssistedConnectionDiagnostics GetDiagnostics(PeerState peer)
    {
        if (peer.Connection == 0)
        {
            return new AssistedConnectionDiagnostics(
                false,
                ConnectionPath.Failed,
                0,
                0,
                0,
                0,
                0,
                0,
                default);
        }
        var status = default(ConnectionStatus);
        var info = default(ConnectionInfo);
        if (_sockets.GetConnectionStatus(peer.Connection, ref status) != Result.OK ||
            !_sockets.GetConnectionInfo(peer.Connection, ref info))
        {
            return new AssistedConnectionDiagnostics(
                peer.Connected,
                ConnectionPath.Failed,
                0,
                0,
                0,
                0,
                0,
                0,
                default);
        }
        return new AssistedConnectionDiagnostics(
            peer.Connected,
            ClassifyPath(info),
            Math.Clamp(status.ping, 0, 120_000),
            ClampQuality(status.connectionQualityLocal),
            ClampQuality(status.connectionQualityRemote),
            Math.Clamp(status.maxJitter, 0, 120_000_000),
            Math.Max(0, status.pendingReliable),
            Math.Max(0, status.pendingUnreliable),
            new AssistedTrafficMetrics(
                status.outPacketsPerSecond,
                status.outBytesPerSecond,
                status.inPacketsPerSecond,
                status.inBytesPerSecond,
                status.sentUnackedReliable),
            _inbox.RejectedNonCriticalCount + _inbox.EvictedNonCriticalCount,
            _inbox.RejectedCriticalCount);
    }

    private void OnDebug(DebugType type, string message)
    {
        if (type >= DebugType.Error)
        {
            Interlocked.CompareExchange(ref _failureCode, "native-transport-error", null);
        }
    }

    private static float ClampQuality(float value) =>
        float.IsFinite(value) && value >= 0 ? Math.Clamp(value * 100f, 0f, 100f) : 0f;

    private static ConnectionPath ClassifyPath(ConnectionInfo info) =>
        GnsTransportCapabilities.ClassifyEstablishedPath(
            isLan: (info.flags & ConnectionFlagFast) != 0,
            isRelayed: (info.flags & ConnectionFlagRelayed) != 0,
            isLoopback: (info.flags & ConnectionFlagLoopbackBuffers) != 0 || info.address.IsLocalHost);

    private static async Task<CreateRoomResponse> CreateRoomAsync(
        Uri service,
        string? creationKey,
        IReadOnlyList<string> peerIds,
        TimeSpan lifetime,
        CancellationToken cancellationToken)
    {
        using var http = new HttpClient { BaseAddress = EnsureTrailingSlash(service) };
        using var request = new HttpRequestMessage(HttpMethod.Post, "v1/rooms");
        if (creationKey is not null)
        {
            request.Headers.TryAddWithoutValidation("X-FPVCT-Creation-Key", creationKey);
        }
        request.Content = JsonContent.Create(
            new CreateRoomRequest(peerIds, checked((int)lifetime.TotalSeconds)),
            options: s_json);
        using var response = await http.SendAsync(
            request,
            HttpCompletionOption.ResponseHeadersRead,
            cancellationToken).ConfigureAwait(false);
        if (response.StatusCode != HttpStatusCode.Created)
        {
            throw new InvalidOperationException(response.StatusCode switch
            {
                HttpStatusCode.TooManyRequests => "rate-limited",
                HttpStatusCode.ServiceUnavailable => "room-unavailable",
                _ => "signaling-request-rejected",
            });
        }
        return await ReadBoundedRoomResponseAsync(response.Content, cancellationToken).ConfigureAwait(false);
    }

    private static async Task<CreateRoomResponse> ReadBoundedRoomResponseAsync(
        HttpContent content,
        CancellationToken cancellationToken)
    {
        if (content.Headers.ContentLength is > MaximumRoomResponseBytes)
        {
            throw new InvalidOperationException("Signaling room creation response exceeds its size bound.");
        }
        var rented = ArrayPool<byte>.Shared.Rent(MaximumRoomResponseBytes + 1);
        try
        {
            await using var stream = await content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
            var count = 0;
            while (count <= MaximumRoomResponseBytes)
            {
                var read = await stream.ReadAsync(
                    rented.AsMemory(count, MaximumRoomResponseBytes + 1 - count),
                    cancellationToken).ConfigureAwait(false);
                if (read == 0)
                {
                    break;
                }
                count += read;
            }
            if (count == 0 || count > MaximumRoomResponseBytes)
            {
                throw new InvalidOperationException("Signaling room creation response has an invalid size.");
            }
            try
            {
                return JsonSerializer.Deserialize<CreateRoomResponse>(rented.AsSpan(0, count), s_json)
                    ?? throw new InvalidOperationException("Signaling room creation returned no body.");
            }
            catch (JsonException exception)
            {
                throw new InvalidOperationException("Signaling room creation returned invalid JSON.", exception);
            }
        }
        finally
        {
            CryptographicOperations.ZeroMemory(rented);
            ArrayPool<byte>.Shared.Return(rented);
        }
    }

    private static void ValidateRoom(CreateRoomResponse room, string[] requestedPeerIds)
    {
        if (room.Version != ProtocolVersion || room.ExpiresAt <= DateTimeOffset.UtcNow ||
            room.Credentials.Count != requestedPeerIds.Length ||
            room.Credentials.Select(credential => credential.PeerId)
                .Distinct(StringComparer.Ordinal).Count() != room.Credentials.Count ||
            room.Credentials.Any(credential =>
                !GnsIdentityGrammar.IsValid(credential.PeerId) ||
                !SignalingEndpointPolicy.IsTokenValid(credential.AccessToken)) ||
            !requestedPeerIds.All(requested => room.Credentials.Any(credential =>
                string.Equals(credential.PeerId, requested, StringComparison.Ordinal))))
        {
            throw new InvalidOperationException("Signaling room creation returned an invalid group response.");
        }
    }

    private static void ValidateParticipantIds(IReadOnlyList<string> participantIds)
    {
        ArgumentNullException.ThrowIfNull(participantIds);
        if (!AreParticipantIdsValid(participantIds))
        {
            throw new ArgumentException("The assisted host group participant list is invalid.", nameof(participantIds));
        }
    }

    internal static bool AreParticipantIdsValid(IReadOnlyList<string>? participantIds) =>
        participantIds is not null &&
        participantIds.Count is >= 1 and <= MaximumClients &&
        participantIds.Distinct(StringComparer.Ordinal).Count() == participantIds.Count &&
        participantIds.All(participantId => participantId is not null &&
            participantId.Length is >= 1 and <= 32 &&
            participantId.All(character =>
                char.IsAsciiLetterOrDigit(character) || character is '-' or '_'));

    private static void ValidateCreationKey(string? creationKey)
    {
        if (creationKey is not null &&
            System.Text.Encoding.UTF8.GetByteCount(creationKey) is < 32 or > 512)
        {
            throw new ArgumentException(
                "The signaling creation key must contain between 32 and 512 UTF-8 bytes.",
                nameof(creationKey));
        }
    }

    private static void ValidateServiceEndpoint(Uri uri, bool allowInsecureLoopback)
    {
        ArgumentNullException.ThrowIfNull(uri);
        if (!uri.IsAbsoluteUri || !string.IsNullOrEmpty(uri.UserInfo) ||
            !string.IsNullOrEmpty(uri.Query) || !string.IsNullOrEmpty(uri.Fragment))
        {
            throw new ArgumentException("The signaling service endpoint is invalid.", nameof(uri));
        }
        if (uri.Scheme.Equals("https", StringComparison.OrdinalIgnoreCase))
        {
            return;
        }
        if (!allowInsecureLoopback || !uri.Scheme.Equals("http", StringComparison.OrdinalIgnoreCase) ||
            !IPAddress.TryParse(uri.Host, out var address) || !IPAddress.IsLoopback(address))
        {
            throw new ArgumentException(
                "The signaling service requires HTTPS; HTTP is limited to explicit loopback tests.",
                nameof(uri));
        }
    }

    private static Uri BuildPeerWebSocketUri(Uri service, string roomId, string peerId)
    {
        if (!IsRoomIdValid(roomId))
        {
            throw new InvalidOperationException("Signaling room creation returned an invalid room identifier.");
        }
        var root = EnsureTrailingSlash(service);
        var httpUri = new Uri(
            root,
            $"v1/rooms/{Uri.EscapeDataString(roomId)}/peers/{Uri.EscapeDataString(peerId)}");
        return new UriBuilder(httpUri)
        {
            Scheme = httpUri.Scheme.Equals("https", StringComparison.OrdinalIgnoreCase) ? "wss" : "ws",
        }.Uri;
    }

    private static Uri EnsureTrailingSlash(Uri uri) =>
        uri.AbsoluteUri.EndsWith('/') ? uri : new Uri(uri.AbsoluteUri + "/");

    private static bool IsRoomIdValid(string? roomId)
    {
        if (string.IsNullOrWhiteSpace(roomId) || roomId.Length is < 20 or > 24)
        {
            return false;
        }
        var normalized = roomId.Replace('-', '+').Replace('_', '/');
        normalized += new string('=', (4 - normalized.Length % 4) % 4);
        try
        {
            return Convert.FromBase64String(normalized).Length == 16;
        }
        catch (FormatException)
        {
            return false;
        }
    }

    private static string NewIdentity(string role) =>
        $"str:{role}-{Convert.ToHexString(RandomNumberGenerator.GetBytes(6)).ToLowerInvariant()}";

    private sealed class PeerState(string participantId, string clientIdentity)
    {
        public string ParticipantId { get; } = participantId;
        public string ClientIdentity { get; } = clientIdentity;
        public uint Connection { get; set; }
        public bool Connected { get; set; }
        public bool SecurityVerified { get; set; }
        public ConnectionState State { get; set; }
        public string? FailureCode { get; set; }
        public int LastEndReason { get; set; }
    }

    private sealed record PreparedClient(string ParticipantId, string ClientIdentity);
    private sealed record CreateRoomRequest(IReadOnlyList<string> PeerIds, int LifetimeSeconds);
    private sealed record PeerCredential(string PeerId, string AccessToken);
    private sealed record CreateRoomResponse(
        int Version,
        string RoomId,
        DateTimeOffset ExpiresAt,
        IReadOnlyList<PeerCredential> Credentials);
}
