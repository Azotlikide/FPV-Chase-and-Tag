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
    public sealed class HostPreparation : IDisposable
    {
        private byte[] _hostCertificate;
        private string? _hostAccessToken;
        private AssistedInvitation? _invitation;
        private int _state;

        internal HostPreparation(
            string rootCertificate,
            byte[] hostCertificate,
            Uri hostWebSocketUri,
            string hostAccessToken,
            string expectedClientIdentity,
            bool allowInsecureLoopback,
            AssistedTransportOptions transportOptions,
            AssistedInvitation invitation)
        {
            RootCertificate = rootCertificate;
            _hostCertificate = hostCertificate;
            HostWebSocketUri = hostWebSocketUri;
            _hostAccessToken = hostAccessToken;
            ExpectedClientIdentity = expectedClientIdentity;
            AllowInsecureLoopback = allowInsecureLoopback;
            TransportOptions = transportOptions;
            _invitation = invitation;
        }

        public AssistedInvitation Invitation => _invitation ??
            throw new ObjectDisposedException(nameof(HostPreparation));

        internal string RootCertificate { get; }
        internal Uri HostWebSocketUri { get; }
        internal string ExpectedClientIdentity { get; }
        internal bool AllowInsecureLoopback { get; }
        internal AssistedTransportOptions TransportOptions { get; }

        /// <summary>
        /// Starts the native peer after the user has explicitly started the
        /// session. This is the first host-preparation step that may resolve or
        /// contact a configured STUN server.
        /// </summary>
        public async Task<GnsAssistedPeer> ActivateAsync(CancellationToken cancellationToken = default)
        {
            if (Interlocked.CompareExchange(ref _state, 1, 0) != 0 ||
                _invitation is null || _hostAccessToken is null)
            {
                throw new InvalidOperationException("The prepared assisted host has already been activated or disposed.");
            }

            try
            {
                var peer = await CreateNativeAsync(
                    RootCertificate,
                    _hostCertificate,
                    HostWebSocketUri,
                    _hostAccessToken,
                    ExpectedClientIdentity,
                    true,
                    Invitation.ExpiresAt,
                    AllowInsecureLoopback,
                    TransportOptions,
                    cancellationToken).ConfigureAwait(false);
                peer.Invitation = _invitation;
                _invitation = null;
                return peer;
            }
            finally
            {
                CryptographicOperations.ZeroMemory(_hostCertificate);
                _hostCertificate = [];
                _hostAccessToken = null;
            }
        }

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _state, 2) == 2)
            {
                return;
            }
            CryptographicOperations.ZeroMemory(_hostCertificate);
            _hostCertificate = [];
            _hostAccessToken = null;
            _invitation?.Dispose();
            _invitation = null;
        }
    }

    public static async Task<GnsAssistedPeer> CreateHostAsync(
        Uri signalingService,
        TimeSpan invitationLifetime,
        bool allowInsecureLoopback = false,
        AssistedTransportOptions? transportOptions = null,
        CancellationToken cancellationToken = default)
    {
        using var preparation = await PrepareHostAsync(
            signalingService,
            invitationLifetime,
            allowInsecureLoopback,
            transportOptions,
            cancellationToken).ConfigureAwait(false);
        return await preparation.ActivateAsync(cancellationToken).ConfigureAwait(false);
    }

    public static async Task<GnsAssistedPeer> CreateHostAsync(
        Uri signalingService,
        string creationKey,
        TimeSpan invitationLifetime,
        bool allowInsecureLoopback = false,
        AssistedTransportOptions? transportOptions = null,
        CancellationToken cancellationToken = default)
    {
        using var preparation = await PrepareHostAsync(
            signalingService,
            creationKey,
            invitationLifetime,
            allowInsecureLoopback,
            transportOptions,
            cancellationToken).ConfigureAwait(false);
        return await preparation.ActivateAsync(cancellationToken).ConfigureAwait(false);
    }

    public static async Task<HostPreparation> PrepareHostAsync(
        Uri signalingService,
        TimeSpan invitationLifetime,
        bool allowInsecureLoopback = false,
        AssistedTransportOptions? transportOptions = null,
        CancellationToken cancellationToken = default) =>
        await PrepareHostCoreAsync(
            signalingService,
            creationKey: null,
            invitationLifetime,
            allowInsecureLoopback,
            transportOptions,
            cancellationToken).ConfigureAwait(false);

    public static async Task<HostPreparation> PrepareHostAsync(
        Uri signalingService,
        string creationKey,
        TimeSpan invitationLifetime,
        bool allowInsecureLoopback = false,
        AssistedTransportOptions? transportOptions = null,
        CancellationToken cancellationToken = default) =>
        await PrepareHostCoreAsync(
            signalingService,
            creationKey,
            invitationLifetime,
            allowInsecureLoopback,
            transportOptions,
            cancellationToken).ConfigureAwait(false);

    private static async Task<HostPreparation> PrepareHostCoreAsync(
        Uri signalingService,
        string? creationKey,
        TimeSpan invitationLifetime,
        bool allowInsecureLoopback,
        AssistedTransportOptions? transportOptions,
        CancellationToken cancellationToken)
    {
        transportOptions ??= AssistedTransportOptions.LocalOnly;
        transportOptions.Validate();
        ValidateServiceEndpoint(signalingService, allowInsecureLoopback);
        if (creationKey is not null &&
            System.Text.Encoding.UTF8.GetByteCount(creationKey) is < 32 or > 512)
        {
            throw new ArgumentException("The signaling creation key must contain between 32 and 512 UTF-8 bytes.", nameof(creationKey));
        }
        if (invitationLifetime < TimeSpan.FromSeconds(30) || invitationLifetime > TimeSpan.FromHours(1))
        {
            throw new ArgumentOutOfRangeException(nameof(invitationLifetime));
        }

        var now = DateTimeOffset.UtcNow;
        using var authority = NetworkingCertificateAuthority.Create(now, invitationLifetime + TimeSpan.FromMinutes(2));
        var hostIdentity = NewIdentity("host");
        var clientIdentity = NewIdentity("client");
        var hostCertificate = authority.Issue(hostIdentity, now, invitationLifetime + TimeSpan.FromMinutes(1));
        var clientCertificate = authority.Issue(clientIdentity, now, invitationLifetime + TimeSpan.FromMinutes(1));

        var hostCertificateTransferred = false;
        try
        {
            var room = await CreateRoomAsync(
                signalingService,
                creationKey,
                hostIdentity,
                clientIdentity,
                invitationLifetime,
                allowInsecureLoopback,
                cancellationToken).ConfigureAwait(false);

            var hostCredential = room.Credentials.Single(item =>
                string.Equals(item.PeerId, hostIdentity, StringComparison.Ordinal));
            var clientCredential = room.Credentials.Single(item =>
                string.Equals(item.PeerId, clientIdentity, StringComparison.Ordinal));
            var hostWebSocket = BuildPeerWebSocketUri(signalingService, room.RoomId, hostIdentity);
            var clientWebSocket = BuildPeerWebSocketUri(signalingService, room.RoomId, clientIdentity);

            var invitation = new AssistedInvitation(
                clientWebSocket,
                hostIdentity,
                clientIdentity,
                authority.RootCertificate,
                clientCertificate,
                clientCredential.AccessToken,
                room.ExpiresAt,
                allowInsecureLoopback);
            var preparation = new HostPreparation(
                authority.RootCertificate,
                hostCertificate,
                hostWebSocket,
                hostCredential.AccessToken,
                clientIdentity,
                allowInsecureLoopback,
                transportOptions,
                invitation);
            hostCertificateTransferred = true;
            return preparation;
        }
        finally
        {
            if (!hostCertificateTransferred)
            {
                CryptographicOperations.ZeroMemory(hostCertificate);
            }
            CryptographicOperations.ZeroMemory(clientCertificate);
        }
    }

    public static async Task<GnsAssistedPeer> ConnectClientAsync(
        AssistedInvitation invitation,
        AssistedTransportOptions? transportOptions = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(invitation);
        transportOptions ??= AssistedTransportOptions.LocalOnly;
        transportOptions.Validate();
        if (invitation.IsExpired(DateTimeOffset.UtcNow))
        {
            throw new InvalidOperationException("The assisted invitation has expired.");
        }

        var clientCertificate = invitation.ClientCertificate.ToArray();
        GnsAssistedPeer peer;
        try
        {
            peer = await CreateNativeAsync(
                invitation.RootCertificate,
                clientCertificate,
                invitation.SignalingWebSocketUri,
                invitation.GetAccessToken(),
                invitation.HostIdentity,
                false,
                invitation.ExpiresAt,
                invitation.AllowInsecureLoopback,
                transportOptions,
                cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(clientCertificate);
        }
        try
        {
            peer._connection = peer._signaling.ConnectP2P(invitation.HostIdentity);
            return peer;
        }
        catch
        {
            await peer.DisposeAsync().ConfigureAwait(false);
            throw;
        }
    }

    private static async Task<CreateRoomResponse> CreateRoomAsync(
        Uri service,
        string? creationKey,
        string hostIdentity,
        string clientIdentity,
        TimeSpan lifetime,
        bool allowInsecureLoopback,
        CancellationToken cancellationToken)
    {
        using var http = new HttpClient { BaseAddress = EnsureTrailingSlash(service) };
        using var request = new HttpRequestMessage(HttpMethod.Post, "v1/rooms");
        if (creationKey is not null)
        {
            request.Headers.TryAddWithoutValidation("X-FPVCT-Creation-Key", creationKey);
        }
        request.Content = JsonContent.Create(
            new CreateRoomRequest([hostIdentity, clientIdentity], checked((int)lifetime.TotalSeconds)),
            options: s_json);
        using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken)
            .ConfigureAwait(false);
        if (response.StatusCode != HttpStatusCode.Created)
        {
            throw new InvalidOperationException(response.StatusCode switch
            {
                HttpStatusCode.TooManyRequests => "rate-limited",
                HttpStatusCode.ServiceUnavailable => "room-unavailable",
                _ => "signaling-request-rejected",
            });
        }
        var room = await ReadBoundedRoomResponseAsync(response.Content, cancellationToken).ConfigureAwait(false);
        if (room.Version != ProtocolVersion || room.Credentials.Count != 2 || room.ExpiresAt <= DateTimeOffset.UtcNow ||
            room.Credentials.Any(item => !GnsIdentityGrammar.IsValid(item.PeerId) || !SignalingEndpointPolicy.IsTokenValid(item.AccessToken)))
        {
            throw new InvalidOperationException("Signaling room creation returned an invalid response.");
        }
        return room;
    }

    private static Uri BuildPeerWebSocketUri(Uri service, string roomId, string peerId)
    {
        if (!IsRoomIdValid(roomId))
        {
            throw new InvalidOperationException("Signaling room creation returned an invalid room identifier.");
        }
        var root = EnsureTrailingSlash(service);
        var httpUri = new Uri(root, $"v1/rooms/{Uri.EscapeDataString(roomId)}/peers/{Uri.EscapeDataString(peerId)}");
        var builder = new UriBuilder(httpUri)
        {
            Scheme = httpUri.Scheme.Equals("https", StringComparison.OrdinalIgnoreCase) ? "wss" : "ws",
        };
        return builder.Uri;
    }

    private static Uri EnsureTrailingSlash(Uri uri) =>
        uri.AbsoluteUri.EndsWith('/') ? uri : new Uri(uri.AbsoluteUri + "/");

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

    private static void ValidateServiceEndpoint(Uri uri, bool allowInsecureLoopback)
    {
        ArgumentNullException.ThrowIfNull(uri);
        if (!uri.IsAbsoluteUri || !string.IsNullOrEmpty(uri.UserInfo) || !string.IsNullOrEmpty(uri.Query) ||
            !string.IsNullOrEmpty(uri.Fragment))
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
            throw new ArgumentException("The signaling service requires HTTPS; HTTP is limited to explicit loopback tests.", nameof(uri));
        }
    }

    private static string NewIdentity(string role) =>
        $"str:{role}-{Convert.ToHexString(RandomNumberGenerator.GetBytes(6)).ToLowerInvariant()}";

    private sealed record CreateRoomRequest(IReadOnlyList<string> PeerIds, int LifetimeSeconds);
    private sealed record PeerCredential(string PeerId, string AccessToken);
    private sealed record CreateRoomResponse(
        int Version,
        string RoomId,
        DateTimeOffset ExpiresAt,
        IReadOnlyList<PeerCredential> Credentials);
}
