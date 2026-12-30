using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Threading.Channels;

namespace FPVChaseAndTag.Signaling;

public sealed record SignalingLimits(
    int MaximumActiveRooms = 1_024,
    int PeerQueueCapacity = SignalingProtocol.DefaultPeerQueueCapacity,
    int SignalsPerWindow = 128,
    TimeSpan? RateWindow = null)
{
    public TimeSpan EffectiveRateWindow => RateWindow ?? TimeSpan.FromSeconds(10);

    public void Validate()
    {
        if (MaximumActiveRooms is < 1 or > 100_000 ||
            PeerQueueCapacity is < 1 or > SignalingProtocol.DefaultPeerQueueCapacity ||
            SignalsPerWindow is < 1 or > 10_000 ||
            EffectiveRateWindow < TimeSpan.FromMilliseconds(100) ||
            EffectiveRateWindow > TimeSpan.FromMinutes(5))
        {
            throw new ArgumentOutOfRangeException(nameof(SignalingLimits));
        }
    }
}

public sealed class SignalingRoomRegistry
{
    private readonly ConcurrentDictionary<string, RoomState> _rooms = new(StringComparer.Ordinal);
    private readonly object _creationGate = new();
    private readonly SignalingLimits _limits;
    private readonly TimeProvider _timeProvider;

    public SignalingRoomRegistry(SignalingLimits? limits = null, TimeProvider? timeProvider = null)
    {
        _limits = limits ?? new SignalingLimits();
        _limits.Validate();
        _timeProvider = timeProvider ?? TimeProvider.System;
    }

    public int ActiveRoomCount
    {
        get
        {
            PruneExpired();
            return _rooms.Count;
        }
    }

    public bool TryCreateRoom(
        CreateRoomRequest request,
        out CreateRoomResponse? response,
        out string error)
    {
        ArgumentNullException.ThrowIfNull(request);
        response = null;
        error = string.Empty;

        if (request.PeerIds is null ||
            request.PeerIds.Count is < SignalingProtocol.MinimumPeers or > SignalingProtocol.MaximumPeers ||
            request.PeerIds.Any(peerId => !SignalingPeerIdentity.IsValid(peerId)) ||
            request.PeerIds.Distinct(StringComparer.Ordinal).Count() != request.PeerIds.Count)
        {
            error = "invalid-peer-list";
            return false;
        }

        if (request.LifetimeSeconds is < SignalingProtocol.MinimumRoomLifetimeSeconds or > SignalingProtocol.MaximumRoomLifetimeSeconds)
        {
            error = "invalid-lifetime";
            return false;
        }

        lock (_creationGate)
        {
            PruneExpired();
            if (_rooms.Count >= _limits.MaximumActiveRooms)
            {
                error = "service-capacity";
                return false;
            }

            var nowUtc = _timeProvider.GetUtcNow();
            var lifetime = TimeSpan.FromSeconds(request.LifetimeSeconds);
            var expiresAt = nowUtc.Add(lifetime);
            var createdAtTimestamp = _timeProvider.GetTimestamp();
            for (var attempt = 0; attempt < 8; attempt++)
            {
                var roomId = Base64Url.Encode(RandomNumberGenerator.GetBytes(16));
                var credentials = new List<PeerCredential>(request.PeerIds.Count);
                var peers = new Dictionary<string, PeerState>(StringComparer.Ordinal);
                foreach (var peerId in request.PeerIds)
                {
                    var token = RandomNumberGenerator.GetBytes(SignalingProtocol.AccessTokenBytes);
                    try
                    {
                        credentials.Add(new(peerId, Base64Url.Encode(token)));
                        peers.Add(peerId, new PeerState(SHA256.HashData(token)));
                    }
                    finally
                    {
                        CryptographicOperations.ZeroMemory(token);
                    }
                }

                var room = new RoomState(roomId, expiresAt, createdAtTimestamp, lifetime, peers);
                if (_rooms.TryAdd(roomId, room))
                {
                    response = new(
                        SignalingProtocol.CurrentVersion,
                        roomId,
                        expiresAt,
                        credentials.AsReadOnly());
                    return true;
                }

                room.Close();
            }
        }

        error = "room-id-collision";
        return false;
    }

    public bool TryConnect(
        string roomId,
        string peerId,
        string accessToken,
        out SignalingPeerConnection? connection,
        out string error)
    {
        connection = null;
        error = string.Empty;
        if (!IsValidRoomId(roomId) || !SignalingPeerIdentity.IsValid(peerId))
        {
            error = "unauthorized";
            return false;
        }

        byte[] token = [];
        try
        {
            if (!Base64Url.TryDecodeExact(accessToken, SignalingProtocol.AccessTokenBytes, out token))
            {
                error = "unauthorized";
                return false;
            }

            if (!_rooms.TryGetValue(roomId, out var room))
            {
                error = "room-unavailable";
                return false;
            }

            lock (room.Gate)
            {
                if (ExpireIfNeeded(room, _timeProvider.GetTimestamp()))
                {
                    error = "room-expired";
                    return false;
                }

                if (!room.Peers.TryGetValue(peerId, out var peer))
                {
                    error = "unauthorized";
                    return false;
                }

                var presentedHash = SHA256.HashData(token);
                bool authorized;
                try
                {
                    authorized = CryptographicOperations.FixedTimeEquals(presentedHash, peer.TokenHash);
                }
                finally
                {
                    CryptographicOperations.ZeroMemory(presentedHash);
                }
                if (!authorized)
                {
                    error = "unauthorized";
                    return false;
                }

                if (peer.ActiveSession is not null)
                {
                    error = "peer-already-connected";
                    return false;
                }

                var sessionId = Guid.NewGuid();
                var channel = Channel.CreateBounded<InboundSignal>(new BoundedChannelOptions(_limits.PeerQueueCapacity)
                {
                    AllowSynchronousContinuations = false,
                    FullMode = BoundedChannelFullMode.Wait,
                    SingleReader = true,
                    SingleWriter = false,
                });
                peer.ActiveSession = new(sessionId, channel);
                connection = new(this, room, peer, peerId, sessionId, channel.Reader);
                return true;
            }
        }
        finally
        {
            CryptographicOperations.ZeroMemory(token);
        }
    }

    public int PruneExpired()
    {
        var nowTimestamp = _timeProvider.GetTimestamp();
        var removed = 0;
        foreach (var room in _rooms.Values)
        {
            lock (room.Gate)
            {
                if (ExpireIfNeeded(room, nowTimestamp))
                {
                    removed++;
                }
            }
        }

        return removed;
    }

    internal bool TryRoute(SignalingPeerConnection source, OutboundSignal signal, out string error)
        => TryRoute(source, signal, consumeFrameBudget: true, out error);

    internal bool TryRoutePrecharged(SignalingPeerConnection source, OutboundSignal signal, out string error)
        => TryRoute(source, signal, consumeFrameBudget: false, out error);

    internal bool TryConsumeInboundFrame(SignalingPeerConnection source, out string error)
    {
        ArgumentNullException.ThrowIfNull(source);
        error = string.Empty;
        var room = source.Room;
        lock (room.Gate)
        {
            if (ExpireIfNeeded(room, _timeProvider.GetTimestamp()))
            {
                error = "room-expired";
                return false;
            }

            if (!room.Peers.TryGetValue(source.PeerId, out var registeredSource) ||
                !ReferenceEquals(registeredSource, source.Peer) ||
                registeredSource.ActiveSession?.SessionId != source.SessionId)
            {
                error = "connection-stale";
                return false;
            }

            if (!registeredSource.RateLimiter.TryAcquire(
                _timeProvider.GetTimestamp(),
                _timeProvider,
                _limits.SignalsPerWindow,
                _limits.EffectiveRateWindow))
            {
                error = "rate-limited";
                return false;
            }

            return true;
        }
    }

    private bool TryRoute(
        SignalingPeerConnection source,
        OutboundSignal signal,
        bool consumeFrameBudget,
        out string error)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(signal);
        error = string.Empty;

        if (consumeFrameBudget && !TryConsumeInboundFrame(source, out error))
        {
            return false;
        }

        if (signal.Version != SignalingProtocol.CurrentVersion ||
            signal.Sequence is 0 or > SignalingProtocol.MaximumSequence ||
            !SignalingPeerIdentity.IsValid(signal.ToPeerId) ||
            !Base64Url.TryDecode(signal.PayloadBase64, SignalingProtocol.MaximumSignalBytes, out var payload) ||
            payload.Length == 0)
        {
            error = "invalid-signal";
            return false;
        }

        CryptographicOperations.ZeroMemory(payload);
        var room = source.Room;
        lock (room.Gate)
        {
            if (ExpireIfNeeded(room, _timeProvider.GetTimestamp()))
            {
                error = "room-expired";
                return false;
            }

            if (!ReferenceEquals(room, source.Room) ||
                !room.Peers.TryGetValue(source.PeerId, out var registeredSource) ||
                !ReferenceEquals(registeredSource, source.Peer) ||
                registeredSource.ActiveSession?.SessionId != source.SessionId)
            {
                error = "connection-stale";
                return false;
            }

            if (string.Equals(signal.ToPeerId, source.PeerId, StringComparison.Ordinal) ||
                !room.Peers.TryGetValue(signal.ToPeerId, out var target))
            {
                error = "target-not-authorized";
                return false;
            }

            if (target.ActiveSession is null)
            {
                error = "target-unavailable";
                return false;
            }

            if (registeredSource.LastSequences.TryGetValue(signal.ToPeerId, out var previousSequence) &&
                signal.Sequence <= previousSequence)
            {
                error = "signal-replay";
                return false;
            }

            var forwarded = new InboundSignal(
                "signal",
                SignalingProtocol.CurrentVersion,
                source.PeerId,
                signal.Sequence,
                signal.PayloadBase64);
            if (!target.ActiveSession.Channel.Writer.TryWrite(forwarded))
            {
                error = "target-backpressure";
                return false;
            }

            registeredSource.LastSequences[signal.ToPeerId] = signal.Sequence;
            return true;
        }
    }

    internal static void Disconnect(SignalingPeerConnection connection)
    {
        var room = connection.Room;
        lock (room.Gate)
        {
            if (connection.Peer.ActiveSession?.SessionId == connection.SessionId)
            {
                connection.Peer.ActiveSession.Channel.Writer.TryComplete();
                connection.Peer.ActiveSession = null;
            }
        }
    }

    private bool ExpireIfNeeded(RoomState room, long nowTimestamp)
    {
        if (nowTimestamp >= room.CreatedAtTimestamp &&
            _timeProvider.GetElapsedTime(room.CreatedAtTimestamp, nowTimestamp) < room.Lifetime)
        {
            return false;
        }

        _rooms.TryRemove(new KeyValuePair<string, RoomState>(room.RoomId, room));
        room.Close();
        return true;
    }

    private static bool IsValidRoomId(string value) =>
        value.Length == 22 && value.All(character =>
            char.IsAsciiLetterOrDigit(character) || character is '-' or '_');

    internal sealed class RoomState(
        string roomId,
        DateTimeOffset expiresAt,
        long createdAtTimestamp,
        TimeSpan lifetime,
        Dictionary<string, PeerState> peers)
    {
        public object Gate { get; } = new();

        public string RoomId { get; } = roomId;

        public DateTimeOffset ExpiresAt { get; } = expiresAt;

        public long CreatedAtTimestamp { get; } = createdAtTimestamp;

        public TimeSpan Lifetime { get; } = lifetime;

        public Dictionary<string, PeerState> Peers { get; } = peers;

        public bool Closed { get; private set; }

        public void Close()
        {
            if (Closed)
            {
                return;
            }

            Closed = true;
            foreach (var peer in Peers.Values)
            {
                CryptographicOperations.ZeroMemory(peer.TokenHash);
                peer.ActiveSession?.Channel.Writer.TryComplete();
                peer.ActiveSession = null;
            }
        }
    }

    internal sealed class PeerState(byte[] tokenHash)
    {
        public byte[] TokenHash { get; } = tokenHash;

        public PeerSession? ActiveSession { get; set; }

        public Dictionary<string, ulong> LastSequences { get; } = new(StringComparer.Ordinal);

        public PeerRateLimiter RateLimiter { get; } = new();
    }

    internal sealed record PeerSession(Guid SessionId, Channel<InboundSignal> Channel);

    internal sealed class PeerRateLimiter
    {
        private long _windowStartTimestamp;
        private bool _windowStarted;
        private int _count;

        public bool TryAcquire(long nowTimestamp, TimeProvider timeProvider, int limit, TimeSpan duration)
        {
            ArgumentNullException.ThrowIfNull(timeProvider);
            if (!_windowStarted ||
                nowTimestamp >= _windowStartTimestamp &&
                timeProvider.GetElapsedTime(_windowStartTimestamp, nowTimestamp) >= duration)
            {
                _windowStartTimestamp = nowTimestamp;
                _windowStarted = true;
                _count = 0;
            }

            // A monotonic timestamp rollback is an invariant violation. Do not
            // reset the window, because that would let a clock anomaly bypass
            // the signaling rate limit.
            if (nowTimestamp < _windowStartTimestamp)
            {
                return false;
            }

            if (_count >= limit)
            {
                return false;
            }

            _count++;
            return true;
        }
    }

    private static class Base64Url
    {
        public static string Encode(ReadOnlySpan<byte> data) =>
            Convert.ToBase64String(data).TrimEnd('=').Replace('+', '-').Replace('/', '_');

        public static bool TryDecode(string? value, int maximumBytes, out byte[] data)
        {
            data = [];
            if (string.IsNullOrWhiteSpace(value) || value.Length > ((maximumBytes + 2) / 3 * 4))
            {
                return false;
            }

            var normalized = value.Replace('-', '+').Replace('_', '/');
            normalized += (normalized.Length % 4) switch
            {
                0 => string.Empty,
                2 => "==",
                3 => "=",
                _ => "invalid",
            };

            try
            {
                data = Convert.FromBase64String(normalized);
                if (data.Length > maximumBytes)
                {
                    CryptographicOperations.ZeroMemory(data);
                    data = [];
                    return false;
                }

                return true;
            }
            catch (FormatException)
            {
                return false;
            }
        }

        public static bool TryDecodeExact(string? value, int expectedBytes, out byte[] data)
        {
            if (!TryDecode(value, expectedBytes, out data))
            {
                return false;
            }

            if (data.Length == expectedBytes)
            {
                return true;
            }

            CryptographicOperations.ZeroMemory(data);
            data = [];
            return false;
        }
    }
}

public sealed class SignalingPeerConnection : IDisposable
{
    private readonly SignalingRoomRegistry _registry;
    private readonly ChannelReader<InboundSignal> _reader;
    private int _disposed;

    internal SignalingPeerConnection(
        SignalingRoomRegistry registry,
        SignalingRoomRegistry.RoomState room,
        SignalingRoomRegistry.PeerState peer,
        string peerId,
        Guid sessionId,
        ChannelReader<InboundSignal> reader)
    {
        _registry = registry;
        Room = room;
        Peer = peer;
        PeerId = peerId;
        SessionId = sessionId;
        _reader = reader;
    }

    public string RoomId => Room.RoomId;

    public string PeerId { get; }

    internal SignalingRoomRegistry.RoomState Room { get; }

    internal SignalingRoomRegistry.PeerState Peer { get; }

    internal Guid SessionId { get; }

    public bool TryRoute(OutboundSignal signal, out string error)
    {
        ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) != 0, this);
        return _registry.TryRoute(this, signal, out error);
    }

    internal bool TryConsumeInboundFrame(out string error)
    {
        ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) != 0, this);
        return _registry.TryConsumeInboundFrame(this, out error);
    }

    internal bool TryRoutePrecharged(OutboundSignal signal, out string error)
    {
        ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) != 0, this);
        return _registry.TryRoutePrecharged(this, signal, out error);
    }

    public IAsyncEnumerable<InboundSignal> ReadAllAsync(CancellationToken cancellationToken = default) =>
        _reader.ReadAllAsync(cancellationToken);

    public ValueTask<InboundSignal> ReadAsync(CancellationToken cancellationToken = default) =>
        _reader.ReadAsync(cancellationToken);

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) == 0)
        {
            SignalingRoomRegistry.Disconnect(this);
        }
    }
}
