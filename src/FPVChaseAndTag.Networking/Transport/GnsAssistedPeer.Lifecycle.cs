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

    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }

        if (_connection != 0)
        {
            _sockets.CloseConnection(_connection, 0, "assisted peer shutdown", enableLinger: true);
            for (var index = 0; index < 3; index++)
            {
                _sockets.RunCallbacks();
                await Task.Yield();
            }
        }
        _signaling.IncomingConnection -= OnIncomingConnection;
        await _signaling.DisposeAsync().ConfigureAwait(false);
        _statusCallback.Dispose();
        _utils.Dispose();
        Invitation?.Dispose();
        Library.Deinitialize();
        NativeLibraryGate.Release();
    }

    private static async Task<GnsAssistedPeer> CreateNativeAsync(
        string rootCertificate,
        byte[] localCertificate,
        Uri webSocketUri,
        string accessToken,
        string expectedPeerIdentity,
        bool isHost,
        DateTimeOffset signalingExpiresAtUtc,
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
                throw new InvalidOperationException("Native assisted transport initialization failed.");
            }
            initialized = true;
            var sockets = new NetworkingSockets();
            utils = new NetworkingUtils();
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
                !utils.SetGlobalConfigValueInt32(ConfigurationValue.TimeoutInitial, transportOptions.InitialTimeoutMilliseconds))
            {
                throw new InvalidOperationException("Unable to configure the direct-only ICE policy.");
            }
            if (!sockets.AddTrustedRootCA(rootCertificate, out _))
            {
                throw new InvalidOperationException("Assisted transport trust initialization failed.");
            }
            if (!sockets.SetCertificate(localCertificate, out _))
            {
                throw new InvalidOperationException("Assisted transport certificate initialization failed.");
            }
            if (sockets.InitAuthentication() != Availability.Current)
            {
                throw new InvalidOperationException("Native assisted authentication is not ready.");
            }

            signaling = new GnsCustomSignalingBridge(
                sockets,
                webSocketUri,
                accessToken,
                expectedPeerIdentity,
                allowInsecureLoopback: allowInsecureLoopback);
            var peer = new GnsAssistedPeer(
                sockets,
                utils,
                signaling,
                expectedPeerIdentity,
                isHost,
                signalingExpiresAtUtc);
            try
            {
                await signaling.ConnectAsync(cancellationToken).ConfigureAwait(false);
                return peer;
            }
            catch
            {
                peer._statusCallback.Dispose();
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


}
