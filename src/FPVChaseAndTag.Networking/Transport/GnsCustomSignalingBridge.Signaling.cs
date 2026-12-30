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

public sealed partial class GnsCustomSignalingBridge
{
    public async Task ConnectAsync(CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) != 0, this);
        if (_receiveTask is not null)
        {
            throw new InvalidOperationException("The signaling bridge is already connected.");
        }

        await _webSocket.ConnectAsync(WebSocketUri, cancellationToken).ConfigureAwait(false);
        _sendTask = Task.Run(() => SendLoopAsync(_shutdown.Token), CancellationToken.None);
        _receiveTask = Task.Run(() => ReceiveLoopAsync(_shutdown.Token), CancellationToken.None);
    }

    public uint ConnectP2P(string expectedRemoteIdentity, int remoteVirtualPort = 0)
    {
        ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) != 0, this);
        if (_webSocket.State != WebSocketState.Open)
        {
            throw new InvalidOperationException("The signaling WebSocket is not connected.");
        }
        if (remoteVirtualPort is < 0 or > 65_535)
        {
            throw new ArgumentOutOfRangeException(nameof(remoteVirtualPort));
        }
        if (!IsRemotePeerAllowed(expectedRemoteIdentity))
        {
            throw new ArgumentException("The native and signaling peer identity is not authorized.", nameof(expectedRemoteIdentity));
        }

        var identity = default(NetworkingIdentity);
        if (!identity.ParseString(expectedRemoteIdentity))
        {
            throw new ArgumentException("The remote GNS identity is invalid.", nameof(expectedRemoteIdentity));
        }

        var signaling = CreateSignalingObject(expectedRemoteIdentity);
        var connection = ConnectP2PCustomSignaling(
            _sockets.NativeHandle,
            signaling,
            ref identity,
            remoteVirtualPort,
            0,
            0);
        if (connection == 0)
        {
            // ConnectP2PCustomSignaling takes ownership before attempting
            // InternalConnectP2P and releases the adapter on every failure.
            throw new InvalidOperationException("GameNetworkingSockets refused the assisted P2P connection attempt.");
        }

        return connection;
    }

    private nint CreateSignalingObject(string targetPeerId)
    {
        var context = new SendContext(this, targetPeerId);
        var handle = GCHandle.Alloc(context, GCHandleType.Normal);
        var pointer = CreateCustomSignaling(GCHandle.ToIntPtr(handle), s_sendSignal, s_release);
        if (pointer == 0)
        {
            handle.Free();
            throw new InvalidOperationException("GameNetworkingSockets could not create a signaling adapter.");
        }
        context.NativePointer = pointer;
        return pointer;
    }


}
