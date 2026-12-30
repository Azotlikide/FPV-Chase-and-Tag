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
    private static void Release(nint context)
    {
        if (context == 0)
        {
            return;
        }

        try
        {
            var handle = GCHandle.FromIntPtr(context);
            if (handle.Target is SendContext send)
            {
                send.NativePointer = 0;
            }
            handle.Free();
        }
        catch (InvalidOperationException)
        {
            // Defensive against a duplicate native release callback.
        }
    }

    private static nint OnConnectRequest(
        nint context,
        uint connection,
        ref NetworkingIdentity peerIdentity,
        int localVirtualPort)
    {
        try
        {
            if (context == 0 || GCHandle.FromIntPtr(context).Target is not ReceiveContext receive)
            {
                return 0;
            }

            var identity = peerIdentity.ToString();
            if (!string.Equals(identity, receive.AuthenticatedSource, StringComparison.Ordinal) ||
                !receive.Bridge.IsRemotePeerAllowed(identity) ||
                localVirtualPort != receive.Bridge._localVirtualPort)
            {
                receive.Bridge.SetFailure("signaling-peer-identity-mismatch");
                return 0;
            }

            receive.Bridge.IncomingConnection?.Invoke(connection);
            receive.Bridge.IncomingPeerConnection?.Invoke(connection, identity);
            return receive.Bridge.CreateSignalingObject(receive.AuthenticatedSource);
        }
        catch
        {
            return 0;
        }
    }

    [DllImport(NativeLibraryName, CallingConvention = CallingConvention.Cdecl,
        EntryPoint = "SteamAPI_ISteamNetworkingSockets_CreateCustomSignaling")]
    private static extern nint CreateCustomSignaling(
        nint context,
        SendSignalCallback sendSignal,
        ReleaseCallback release);

    [DllImport(NativeLibraryName, CallingConvention = CallingConvention.Cdecl,
        EntryPoint = "SteamAPI_ISteamNetworkingSockets_ConnectP2PCustomSignaling")]
    private static extern uint ConnectP2PCustomSignaling(
        nint sockets,
        nint signaling,
        ref NetworkingIdentity remoteIdentity,
        int remoteVirtualPort,
        int optionsCount,
        nint options);

    [DllImport(NativeLibraryName, CallingConvention = CallingConvention.Cdecl,
        EntryPoint = "SteamAPI_ISteamNetworkingSockets_ReceivedP2PCustomSignal2")]
    [return: MarshalAs(UnmanagedType.U1)]
    private static extern bool ReceivedP2PCustomSignal2(
        nint sockets,
        nint message,
        int messageLength,
        nint context,
        OnConnectRequestCallback onConnectRequest,
        SendRejectionSignalCallback sendRejectionSignal);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    [return: MarshalAs(UnmanagedType.U1)]
    private delegate bool SendSignalCallback(
        nint context,
        uint connection,
        nint connectionInfo,
        nint message,
        int messageLength);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void ReleaseCallback(nint context);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate nint OnConnectRequestCallback(
        nint context,
        uint connection,
        ref NetworkingIdentity peerIdentity,
        int localVirtualPort);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void SendRejectionSignalCallback(
        nint context,
        ref NetworkingIdentity peerIdentity,
        nint message,
        int messageLength);

    private sealed class SendContext(GnsCustomSignalingBridge bridge, string targetPeerId)
    {
        public GnsCustomSignalingBridge Bridge { get; } = bridge;
        public string TargetPeerId { get; } = targetPeerId;
        public nint NativePointer { get; set; }
    }

    private sealed record ReceiveContext(GnsCustomSignalingBridge Bridge, string AuthenticatedSource);
    private sealed record OutboundEnvelope(int Version, string ToPeerId, ulong Sequence, string PayloadBase64);
    private sealed record InboundEnvelope(string Type, int Version, string FromPeerId, ulong Sequence, string PayloadBase64);
}
