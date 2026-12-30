using System.Buffers;
using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using FPVChaseAndTag.Networking.Security;
using Valve.Sockets;

namespace FPVChaseAndTag.Networking.Transport;

/// <summary>
/// One authenticated GNS peer whose rendezvous messages use the optional
/// self-hosted signaling service. The service never receives game packets.
/// </summary>
public sealed partial class GnsAssistedPeer
{
    public void Poll()
    {
        ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) != 0, this);
        _sockets.RunCallbacks();
        FailureCode ??= ResolvePreConnectionFailure(
            Connected,
            _signaling.FailureCode,
            _signalingExpiresAtUtc,
            DateTimeOffset.UtcNow);
        if (_connection == 0)
        {
            return;
        }

        var info = default(ConnectionInfo);
        if (_sockets.GetConnectionInfo(_connection, ref info))
        {
            LastState = info.state;
            LastEndReason = info.endReason;
        }

        _sockets.ReceiveMessagesOnConnection(_connection, (in NetworkingMessage message) =>
        {
            if (message.length is <= 0 or > Protocol.ProtocolCodec.MaximumEncodedMessageBytes)
            {
                return;
            }
            var reliable = (message.flags & (int)SendFlags.Reliable) != 0;
            if (!_inbox.TryEnqueue(
                    new ReceivedPacket(message.AsSpan().ToArray(), message.timeReceived, reliable),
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

    private void OnIncomingConnection(uint connection)
    {
        if (!_isHost || connection == 0)
        {
            FailureCode ??= "unexpected-connect-request";
            if (connection != 0)
            {
                _sockets.CloseConnection(connection, 0, "unexpected connection", false);
            }
            return;
        }
        if (Interlocked.CompareExchange(ref _connection, connection, 0) != 0)
        {
            _sockets.CloseConnection(connection, 0, "host is full", false);
        }
    }

    private void OnStatusChanged(GnsStatusInfo status)
    {
        if (status.Connection != _connection)
        {
            return;
        }
        LastState = status.ConnectionInfo.state;
        LastEndReason = status.ConnectionInfo.endReason;
        switch (status.ConnectionInfo.state)
        {
            case ConnectionState.Connecting when _isHost:
                if (!IsExpectedSecurePeer(status.ConnectionInfo, requireEncryption: false, out var initialFailure))
                {
                    FailureCode = initialFailure;
                    _sockets.CloseConnection(status.Connection, 0, "authenticated identity required", false);
                    break;
                }
                if (_sockets.AcceptConnection(status.Connection) != Result.OK)
                {
                    FailureCode = "accept-failed";
                    _sockets.CloseConnection(status.Connection, 0, "accept failed", false);
                }
                break;
            case ConnectionState.Connected:
                if (!IsExpectedSecurePeer(status.ConnectionInfo, requireEncryption: true, out var securityFailure))
                {
                    FailureCode = securityFailure;
                    _sockets.CloseConnection(status.Connection, 0, "secure peer required", false);
                    break;
                }
                if (ClassifyPath(status.ConnectionInfo) == ConnectionPath.Failed)
                {
                    FailureCode = "relay-not-permitted";
                    Connected = false;
                    SecurityVerified = false;
                    _sockets.CloseConnection(status.Connection, 0, "relay path not permitted", false);
                    break;
                }
                SecurityVerified = true;
                Connected = true;
                break;
            case ConnectionState.ClosedByPeer:
            case ConnectionState.ProblemDetectedLocally:
                Connected = false;
                SecurityVerified = false;
                FailureCode ??= _signaling.FailureCode ?? "connection-closed";
                break;
        }
    }

    private bool IsExpectedSecurePeer(ConnectionInfo info, bool requireEncryption, out string failure)
    {
        if (!string.Equals(info.identity.ToString(), _expectedPeerIdentity, StringComparison.Ordinal))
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


}
