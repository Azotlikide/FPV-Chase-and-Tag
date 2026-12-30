using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using FPVChaseAndTag.Networking.Security;
using Valve.Sockets;
using Address = Valve.Sockets.Address;

namespace FPVChaseAndTag.Networking.Transport;

public sealed class GnsDirectHost : IDisposable
{
    private const int ConnectionFlagUnauthenticated = 1;
    private const int ConnectionFlagUnencrypted = 2;
    private const int MaximumReceivedPackets = 256;
    private readonly NetworkingSockets _sockets;
    private readonly NetworkingUtils _utils;
    private readonly GnsStatusCallbackAdapter _statusCallback;
    private readonly BoundedInbox<ReceivedPacket> _inbox = new(MaximumReceivedPackets);
    private readonly string _expectedClientIdentity;
    private uint _listenSocket;
    private bool _disposed;
    private uint _connection;
    private int _inboxFailureSignaled;

    private GnsDirectHost(NetworkingSockets sockets, NetworkingUtils utils, string expectedClientIdentity)
    {
        _sockets = sockets;
        _utils = utils;
        _expectedClientIdentity = expectedClientIdentity;
        _statusCallback = new GnsStatusCallbackAdapter(_utils, OnStatusChanged);
        _utils.SetDebugCallback(DebugType.Important, OnDebug);
    }

    public DirectInvitation Invitation { get; private set; } = null!;

    public bool Connected { get; private set; }

    public bool SecurityVerified { get; private set; }

    public long NowMicroseconds => _utils.Time;

    public ConnectionState LastState { get; private set; }

    public string? FailureCode { get; private set; }

    public string? NativeDiagnosticCode { get; private set; }

    public int LastEndReason { get; private set; }

    public static GnsDirectHost Create(TimeSpan invitationLifetime) =>
        CreateOnInterface(IPAddress.Loopback, invitationLifetime);

    public static GnsDirectHost CreateLan(IPAddress localAddress, TimeSpan invitationLifetime)
    {
        ArgumentNullException.ThrowIfNull(localAddress);
        if (localAddress.AddressFamily != AddressFamily.InterNetwork ||
            IPAddress.IsLoopback(localAddress) ||
            !IsPrivateLanAddress(localAddress) ||
            !IsLocalUnicastAddress(localAddress))
        {
            throw new ArgumentException(
                "LAN hosting requires an active private IPv4 address assigned to this machine.",
                nameof(localAddress));
        }

        return CreateOnInterface(localAddress, invitationLifetime);
    }

    private static GnsDirectHost CreateOnInterface(IPAddress localAddress, TimeSpan invitationLifetime)
    {
        if (invitationLifetime <= TimeSpan.Zero || invitationLifetime > TimeSpan.FromHours(24))
        {
            throw new ArgumentOutOfRangeException(nameof(invitationLifetime));
        }

        NativeLibraryGate.Acquire();
        var initialized = false;
        NetworkingUtils? utils = null;
        DirectInvitation? invitation = null;
        try
        {
            var now = DateTimeOffset.UtcNow;
            using var authority = NetworkingCertificateAuthority.Create(now, invitationLifetime + TimeSpan.FromMinutes(1));
            var hostIdentity = $"str:host-{Convert.ToHexString(RandomNumberGenerator.GetBytes(6)).ToLowerInvariant()}";
            var clientIdentity = $"str:client-{Convert.ToHexString(RandomNumberGenerator.GetBytes(6)).ToLowerInvariant()}";
            var hostCertificate = authority.Issue(hostIdentity, now, invitationLifetime);
            // Certificates use whole-second timestamps. Keep a small validity
            // margin so the invitation's sub-second expiry never outlives it.
            var clientCertificate = authority.Issue(clientIdentity, now, invitationLifetime + TimeSpan.FromSeconds(30));

            if (!Library.Initialize(out var initializationError))
            {
                throw new InvalidOperationException($"Native transport initialization failed: {Sanitize(initializationError)}");
            }

            initialized = true;
            var sockets = new NetworkingSockets();
            utils = new NetworkingUtils();
            if (!utils.SetGlobalConfigValueInt32(ConfigurationValue.Unencrypted, 0))
            {
                throw new InvalidOperationException("Unable to require native transport encryption.");
            }

            if (!sockets.AddTrustedRootCA(authority.RootCertificate, out var trustError))
            {
                throw new InvalidOperationException($"Transport trust initialization failed: {Sanitize(trustError)}");
            }

            bool certificateInstalled;
            string certificateError;
            try
            {
                certificateInstalled = sockets.SetCertificate(hostCertificate, out certificateError);
            }
            finally
            {
                CryptographicOperations.ZeroMemory(hostCertificate);
            }

            if (!certificateInstalled)
            {
                throw new InvalidOperationException($"Transport certificate initialization failed: {Sanitize(certificateError)}");
            }

            var authenticationStatus = sockets.InitAuthentication();
            if (authenticationStatus != Availability.Current)
            {
                throw new InvalidOperationException($"Native authentication is not ready: {authenticationStatus}.");
            }

            var host = new GnsDirectHost(sockets, utils, clientIdentity);

            try
            {
                for (var attempt = 0; attempt < 5; attempt++)
                {
                    var port = FindFreeUdpPort(localAddress);
                    var bindAddress = default(Address);
                    bindAddress.SetAddress(localAddress.ToString(), port);
                    var listenSocket = sockets.CreateListenSocket(ref bindAddress);
                    if (listenSocket == 0)
                    {
                        continue;
                    }

                    var actualAddress = default(Address);
                    if (!sockets.GetListenSocketAddress(listenSocket, ref actualAddress) || actualAddress.port != port)
                    {
                        sockets.CloseListenSocket(listenSocket);
                        continue;
                    }

                    host._listenSocket = listenSocket;
                    invitation = DirectInvitation.Create(
                        localAddress,
                        port,
                        hostIdentity,
                        clientIdentity,
                        authority.RootCertificate,
                        clientCertificate,
                        now + invitationLifetime);
                    host.Invitation = invitation;
                    return host;
                }

                throw new InvalidOperationException("Unable to bind a local UDP endpoint after five attempts.");
            }
            finally
            {
                CryptographicOperations.ZeroMemory(clientCertificate);
            }
        }
        catch
        {
            invitation?.Dispose();
            utils?.Dispose();
            if (initialized)
            {
                Library.Deinitialize();
            }

            NativeLibraryGate.Release();
            throw;
        }
    }

    public void Poll()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        _sockets.RunCallbacks();
        if (_connection == 0)
        {
            return;
        }

        _sockets.ReceiveMessagesOnConnection(_connection, (in NetworkingMessage message) =>
        {
            if (message.length is <= 0 or > Protocol.ProtocolCodec.HeaderLength + Protocol.ProtocolCodec.MaximumControlPayloadBytes)
            {
                return;
            }

            var reliable = (message.flags & (int)SendFlags.Reliable) != 0;
            if (!_inbox.TryEnqueue(
                    new(message.AsSpan().ToArray(), message.timeReceived, reliable),
                    critical: reliable) && reliable)
            {
                FailReliableInboxOverflow();
            }
        }, 32);
    }

    public bool TryReceive(out ReceivedPacket packet)
    {
        if (_inbox.TryDequeue(out var item))
        {
            packet = item;
            return true;
        }

        packet = default;
        return false;
    }

    public bool TrySend(ReadOnlySpan<byte> data, bool reliable)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (!Connected || _connection == 0 || data.IsEmpty ||
            data.Length > Protocol.ProtocolCodec.HeaderLength + Protocol.ProtocolCodec.MaximumControlPayloadBytes)
        {
            return false;
        }

        var flags = reliable ? SendFlags.ReliableNoNagle : SendFlags.UnreliableNoDelay;
        if (_sockets.SendMessageToConnection(_connection, data, flags) != Result.OK)
        {
            return false;
        }

        return !reliable || _sockets.FlushMessagesOnConnection(_connection) == Result.OK;
    }

    public DirectConnectionMetrics GetMetrics()
    {
        if (_connection == 0)
        {
            return new(
                Connected: false,
                RoundTripMilliseconds: 0,
                LocalQualityPercent: 0,
                PendingReliableBytes: 0,
                PendingUnreliableBytes: 0,
                DroppedExpiringPackets: _inbox.RejectedNonCriticalCount + _inbox.EvictedNonCriticalCount,
                RejectedReliablePackets: _inbox.RejectedCriticalCount);
        }

        var status = default(ConnectionStatus);
        if (_sockets.GetConnectionStatus(_connection, ref status) != Result.OK)
        {
            return new(
                Connected,
                0,
                0,
                0,
                0,
                DroppedExpiringPackets: _inbox.RejectedNonCriticalCount + _inbox.EvictedNonCriticalCount,
                RejectedReliablePackets: _inbox.RejectedCriticalCount);
        }

        return new(
            Connected,
            status.ping,
            Math.Clamp(status.connectionQualityLocal * 100f, 0f, 100f),
            status.pendingReliable,
            status.pendingUnreliable,
            status.sentUnackedReliable,
            _inbox.RejectedNonCriticalCount + _inbox.EvictedNonCriticalCount,
            _inbox.RejectedCriticalCount);
    }

    private void FailReliableInboxOverflow()
    {
        if (Interlocked.Exchange(ref _inboxFailureSignaled, 1) != 0)
        {
            return;
        }

        FailureCode ??= "reliable-inbox-overflow";
        Connected = false;
        SecurityVerified = false;
        if (_connection != 0)
        {
            _sockets.CloseConnection(_connection, 0, "reliable inbox overflow", enableLinger: false);
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        if (_connection != 0)
        {
            _sockets.CloseConnection(_connection, 0, "host shutdown", enableLinger: true);
        }

        if (_listenSocket != 0)
        {
            _sockets.CloseListenSocket(_listenSocket);
        }
        _statusCallback.Dispose();
        _utils.Dispose();
        Invitation?.Dispose();
        Library.Deinitialize();
        NativeLibraryGate.Release();
    }

    private void OnStatusChanged(GnsStatusInfo info)
    {
        if (info.ConnectionInfo.listenSocket != _listenSocket && info.Connection != _connection)
        {
            return;
        }

        LastState = info.ConnectionInfo.state;
        LastEndReason = info.ConnectionInfo.endReason;
        switch (info.ConnectionInfo.state)
        {
            case ConnectionState.Connecting when _connection == 0:
                if (!IsExpectedSecureClient(info.ConnectionInfo, requireEncryption: false, out var connectedSecurityFailure))
                {
                    FailureCode = connectedSecurityFailure;
                    _sockets.CloseConnection(info.Connection, 0, "authenticated client certificate required", false);
                    break;
                }

                _connection = info.Connection;
                if (_sockets.AcceptConnection(info.Connection) != Result.OK)
                {
                    FailureCode = "accept-failed";
                    _sockets.CloseConnection(info.Connection, 0, "accept failed", false);
                }

                break;
            case ConnectionState.Connecting:
                _sockets.CloseConnection(info.Connection, 0, "host is full", false);
                break;
            case ConnectionState.Connected:
                if (!IsExpectedSecureClient(info.ConnectionInfo, requireEncryption: true, out var securityFailure))
                {
                    FailureCode = securityFailure;
                    _sockets.CloseConnection(info.Connection, 0, "secure client identity required", false);
                    break;
                }

                SecurityVerified = true;
                Connected = true;
                break;
            case ConnectionState.ClosedByPeer:
            case ConnectionState.ProblemDetectedLocally:
                Connected = false;
                SecurityVerified = false;
                FailureCode ??= "connection-closed";
                _sockets.CloseConnection(info.Connection, 0, "closed", false);
                break;
        }
    }

    private void OnDebug(DebugType type, string message)
    {
        NativeDiagnosticCode = NativeDiagnosticClassifier.Classify(type, message);
    }

    private bool IsExpectedSecureClient(ConnectionInfo info, bool requireEncryption, out string failure)
    {
        if (!string.Equals(info.identity.ToString(), _expectedClientIdentity, StringComparison.Ordinal))
        {
            failure = "client-identity-mismatch";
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

    private static ushort FindFreeUdpPort(IPAddress localAddress)
    {
        using var probe = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, System.Net.Sockets.ProtocolType.Udp);
        probe.Bind(new IPEndPoint(localAddress, 0));
        return checked((ushort)((IPEndPoint)probe.LocalEndPoint!).Port);
    }

    private static bool IsPrivateLanAddress(IPAddress address)
    {
        var bytes = address.GetAddressBytes();
        return bytes[0] == 10 ||
            (bytes[0] == 172 && bytes[1] is >= 16 and <= 31) ||
            (bytes[0] == 192 && bytes[1] == 168) ||
            (bytes[0] == 169 && bytes[1] == 254);
    }

    private static bool IsLocalUnicastAddress(IPAddress address) =>
        NetworkInterface.GetAllNetworkInterfaces()
            .Where(networkInterface => networkInterface.OperationalStatus == OperationalStatus.Up)
            .SelectMany(networkInterface => networkInterface.GetIPProperties().UnicastAddresses)
            .Any(unicast => unicast.Address.Equals(address));

    private static string Sanitize(string? error) => string.IsNullOrWhiteSpace(error) ? "unknown" : "native-error";
}
