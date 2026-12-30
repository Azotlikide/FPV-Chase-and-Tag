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

public sealed class GnsDirectClient : IDisposable
{
    private const int ConnectionFlagUnauthenticated = 1;
    private const int ConnectionFlagUnencrypted = 2;
    private const int MaximumReceivedPackets = 256;
    private readonly NetworkingSockets _sockets;
    private readonly NetworkingUtils _utils;
    private readonly GnsStatusCallbackAdapter _statusCallback;
    private readonly BoundedInbox<ReceivedPacket> _inbox = new(MaximumReceivedPackets);
    private readonly string _expectedHostIdentity;
    private uint _connection;
    private bool _disposed;
    private int _inboxFailureSignaled;

    private GnsDirectClient(
        NetworkingSockets sockets,
        NetworkingUtils utils,
        string expectedHostIdentity)
    {
        _sockets = sockets;
        _utils = utils;
        _expectedHostIdentity = expectedHostIdentity;
        _statusCallback = new GnsStatusCallbackAdapter(_utils, OnStatusChanged);
        _utils.SetDebugCallback(DebugType.Important, OnDebug);
    }

    public bool Connected { get; private set; }

    public bool SecurityVerified { get; private set; }

    public long NowMicroseconds => _utils.Time;

    public ConnectionState LastState { get; private set; }

    public string? FailureCode { get; private set; }

    public string? NativeDiagnosticCode { get; private set; }

    public int LastEndReason { get; private set; }

    public static GnsDirectClient Connect(DirectInvitation invitation)
    {
        ArgumentNullException.ThrowIfNull(invitation);
        if (invitation.IsExpired(DateTimeOffset.UtcNow))
        {
            throw new InvalidOperationException("Invitation has expired.");
        }

        NativeLibraryGate.Acquire();
        var initialized = false;
        NetworkingUtils? utils = null;
        try
        {
            if (!Library.Initialize(out var initializationError))
            {
                throw new InvalidOperationException($"Native transport initialization failed: {Sanitize(initializationError)}");
            }

            initialized = true;
            var sockets = new NetworkingSockets();
            utils = new NetworkingUtils();
            if (!sockets.AddTrustedRootCA(invitation.RootCertificate, out var trustError))
            {
                throw new InvalidOperationException($"Transport trust initialization failed: {Sanitize(trustError)}");
            }

            if (!sockets.SetCertificate(invitation.ClientCertificate, out var certificateError))
            {
                throw new InvalidOperationException($"Client certificate initialization failed: {Sanitize(certificateError)}");
            }

            var authenticationStatus = sockets.InitAuthentication();
            if (authenticationStatus != Availability.Current)
            {
                throw new InvalidOperationException($"Native authentication is not ready: {authenticationStatus}.");
            }

            var client = new GnsDirectClient(sockets, utils, invitation.HostIdentity);
            var address = default(Address);
            address.SetAddress(invitation.Host.ToString(), invitation.Port);
            var connection = sockets.Connect(ref address,
            [
                Configuration.Int32(ConfigurationValue.IPAllowWithoutAuth, 0),
                Configuration.Int32(ConfigurationValue.IPLocalHostAllowWithoutAuth, 0),
                Configuration.Int32(ConfigurationValue.Unencrypted, 0),
                Configuration.Int32(ConfigurationValue.TimeoutInitial, 5_000),
                Configuration.Int32(ConfigurationValue.TimeoutConnected, 10_000),
            ]);
            if (connection == 0)
            {
                throw new InvalidOperationException("Native transport refused the connection attempt.");
            }

            client._connection = connection;
            return client;
        }
        catch
        {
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
        var connectionInfo = default(ConnectionInfo);
        if (_sockets.GetConnectionInfo(_connection, ref connectionInfo))
        {
            LastState = connectionInfo.state;
            LastEndReason = connectionInfo.endReason;
            if (connectionInfo.state is ConnectionState.ClosedByPeer or ConnectionState.ProblemDetectedLocally)
            {
                FailureCode ??= NativeDiagnosticClassifier.ClassifyEnd(connectionInfo.EndDebug);
            }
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
        if (!Connected || data.IsEmpty || data.Length > Protocol.ProtocolCodec.HeaderLength + Protocol.ProtocolCodec.MaximumControlPayloadBytes)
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
        _sockets.CloseConnection(_connection, 0, "client shutdown", enableLinger: true);
        _statusCallback.Dispose();
        _utils.Dispose();
        Library.Deinitialize();
        NativeLibraryGate.Release();
    }

    private void OnStatusChanged(GnsStatusInfo info)
    {
        if (info.Connection != _connection)
        {
            return;
        }

        LastState = info.ConnectionInfo.state;
        LastEndReason = info.ConnectionInfo.endReason;
        switch (info.ConnectionInfo.state)
        {
            case ConnectionState.Connected:
                if (!string.Equals(info.ConnectionInfo.identity.ToString(), _expectedHostIdentity, StringComparison.Ordinal))
                {
                    FailureCode = "host-identity-mismatch";
                    _sockets.CloseConnection(_connection, 0, "identity mismatch", false);
                    break;
                }

                if ((info.ConnectionInfo.flags & ConnectionFlagUnauthenticated) != 0)
                {
                    FailureCode = "peer-unauthenticated";
                    _sockets.CloseConnection(_connection, 0, "authentication required", false);
                    break;
                }

                if ((info.ConnectionInfo.flags & ConnectionFlagUnencrypted) != 0)
                {
                    FailureCode = "transport-unencrypted";
                    _sockets.CloseConnection(_connection, 0, "encryption required", false);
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
                break;
        }
    }

    private void OnDebug(DebugType type, string message)
    {
        NativeDiagnosticCode = NativeDiagnosticClassifier.Classify(type, message);
    }

    private static string Sanitize(string? error) => string.IsNullOrWhiteSpace(error) ? "unknown" : "native-error";
}
