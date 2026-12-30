using System.Runtime.InteropServices;
using Valve.Sockets;

namespace FPVChaseAndTag.Networking.Transport;

/// <summary>
/// Decodes SteamNetConnectionStatusChangedCallback_t without relying on the
/// incorrect Windows packing in GameNetworkingSockets.Net 0.3.1.
/// </summary>
/// <remarks>
/// Valve uses VALVE_CALLBACK_PACK_LARGE (8) on Windows and
/// VALVE_CALLBACK_PACK_SMALL (4) on Unix. Version 0.3.1 of the managed binding
/// hard-codes Pack=4 for StatusInfo, which shifts its embedded ConnectionInfo
/// by four bytes on Windows. The native connection is then never accepted and
/// the initiator eventually reports k_ESteamNetConnectionEnd_Misc_Timeout
/// (5003). Registering a raw callback keeps the workaround local and removable
/// once the package fixes its public layout.
/// </remarks>
internal sealed class GnsStatusCallbackAdapter : IDisposable
{
    private const string NativeLibraryName = "GameNetworkingSockets";
    private static readonly int s_connectionInfoSize = Marshal.SizeOf<ConnectionInfo>();
    private static readonly int s_connectionInfoOffset = OperatingSystem.IsWindows() ? 8 : 4;

    private readonly Action<GnsStatusInfo> _callback;
    private RawStatusCallback? _nativeCallback;
    private nint _utils;

    public GnsStatusCallbackAdapter(NetworkingUtils utils, Action<GnsStatusInfo> callback)
    {
        ArgumentNullException.ThrowIfNull(utils);
        ArgumentNullException.ThrowIfNull(callback);

        if (s_connectionInfoSize != 696)
        {
            throw new PlatformNotSupportedException(
                $"Unsupported GameNetworkingSockets connection-info ABI size: {s_connectionInfoSize}.");
        }

        _callback = callback;
        _utils = utils.NativeHandle;
        _nativeCallback = Dispatch;
        if (!SetGlobalStatusCallback(_utils, _nativeCallback))
        {
            _nativeCallback = null;
            _utils = 0;
            throw new InvalidOperationException("Unable to register the native connection callback.");
        }
    }

    public void Dispose()
    {
        var utils = Interlocked.Exchange(ref _utils, 0);
        if (utils != 0)
        {
            SetGlobalStatusCallback(utils, null);
        }

        _nativeCallback = null;
    }

    private void Dispatch(nint payload)
    {
        if (payload == 0)
        {
            return;
        }

        var connection = unchecked((uint)Marshal.ReadInt32(payload));
        var connectionInfo = Marshal.PtrToStructure<ConnectionInfo>(payload + s_connectionInfoOffset);
        var oldState = (ConnectionState)Marshal.ReadInt32(
            payload + s_connectionInfoOffset + s_connectionInfoSize);

        _callback(new GnsStatusInfo(connection, connectionInfo, oldState));
    }

    [DllImport(NativeLibraryName, CallingConvention = CallingConvention.Cdecl,
        EntryPoint = "SteamAPI_ISteamNetworkingUtils_SetGlobalCallback_SteamNetConnectionStatusChanged")]
    [return: MarshalAs(UnmanagedType.U1)]
    private static extern bool SetGlobalStatusCallback(nint utils, RawStatusCallback? callback);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void RawStatusCallback(nint payload);
}

internal readonly record struct GnsStatusInfo(
    uint Connection,
    ConnectionInfo ConnectionInfo,
    ConnectionState OldState);
