using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Valve.Sockets;

namespace FPVChaseAndTag.Networking.Security;

/// <summary>
/// Private, short-lived material required by one invited peer to join an
/// assisted P2P session. It is a bearer secret and must never be logged.
/// </summary>
public sealed class AssistedInvitation : IDisposable
{
    public const int CurrentVersion = 1;
    public const int MaximumSerializedBytes = 65_536;
    private static readonly JsonSerializerOptions s_json = new(JsonSerializerDefaults.Web)
    {
        AllowTrailingCommas = false,
        MaxDepth = 8,
        PropertyNameCaseInsensitive = false,
        ReadCommentHandling = JsonCommentHandling.Disallow,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
    };

    private byte[] _clientCertificate;
    private byte[] _accessToken;
    private bool _disposed;

    internal AssistedInvitation(
        Uri signalingWebSocketUri,
        string hostIdentity,
        string clientIdentity,
        string rootCertificate,
        ReadOnlySpan<byte> clientCertificate,
        string accessToken,
        DateTimeOffset expiresAt,
        bool allowInsecureLoopback)
    {
        Validate(
            signalingWebSocketUri,
            hostIdentity,
            clientIdentity,
            rootCertificate,
            clientCertificate,
            accessToken,
            expiresAt,
            allowInsecureLoopback);

        SignalingWebSocketUri = signalingWebSocketUri;
        HostIdentity = hostIdentity;
        ClientIdentity = clientIdentity;
        RootCertificate = rootCertificate;
        ExpiresAt = expiresAt;
        AllowInsecureLoopback = allowInsecureLoopback;
        _clientCertificate = clientCertificate.ToArray();
        _accessToken = Encoding.ASCII.GetBytes(accessToken);
    }

    public Uri SignalingWebSocketUri { get; }
    public string HostIdentity { get; }
    public string ClientIdentity { get; }
    public string RootCertificate { get; }
    public DateTimeOffset ExpiresAt { get; }
    public bool AllowInsecureLoopback { get; }
    public ReadOnlySpan<byte> ClientCertificate => _clientCertificate;

    internal string GetAccessToken()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        return Encoding.ASCII.GetString(_accessToken);
    }

    public byte[] Export()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        var model = new InvitationModel(
            CurrentVersion,
            SignalingWebSocketUri.AbsoluteUri,
            HostIdentity,
            ClientIdentity,
            RootCertificate,
            Convert.ToBase64String(_clientCertificate),
            Encoding.ASCII.GetString(_accessToken),
            ExpiresAt);
        var bytes = JsonSerializer.SerializeToUtf8Bytes(model, s_json);
        if (bytes.Length > MaximumSerializedBytes)
        {
            CryptographicOperations.ZeroMemory(bytes);
            throw new InvalidOperationException("The assisted invitation exceeds its size bound.");
        }
        return bytes;
    }

    public static AssistedInvitation Import(ReadOnlySpan<byte> bytes, bool allowInsecureLoopback = false)
    {
        if (TryImport(bytes, allowInsecureLoopback, out var invitation, out var error))
        {
            return invitation!;
        }

        throw new FormatException($"The assisted invitation is invalid ({error}).");
    }

    public static bool TryImport(
        ReadOnlySpan<byte> bytes,
        bool allowInsecureLoopback,
        out AssistedInvitation? invitation,
        out string error)
    {
        invitation = null;
        error = "invalid-invitation";
        byte[] certificate = [];
        try
        {
            if (bytes.IsEmpty || bytes.Length > MaximumSerializedBytes)
            {
                error = "invalid-size";
                return false;
            }

            var model = JsonSerializer.Deserialize<InvitationModel>(bytes, s_json);
            if (model is null || model.Version != CurrentVersion ||
                string.IsNullOrEmpty(model.SignalingWebSocketUri) ||
                string.IsNullOrEmpty(model.HostIdentity) ||
                string.IsNullOrEmpty(model.ClientIdentity) ||
                string.IsNullOrEmpty(model.RootCertificate) ||
                string.IsNullOrEmpty(model.ClientCertificateBase64) ||
                string.IsNullOrEmpty(model.AccessToken) ||
                !Uri.TryCreate(model.SignalingWebSocketUri, UriKind.Absolute, out var uri))
            {
                error = "invalid-fields";
                return false;
            }

            certificate = Convert.FromBase64String(model.ClientCertificateBase64);
            invitation = new AssistedInvitation(
                uri,
                model.HostIdentity,
                model.ClientIdentity,
                model.RootCertificate,
                certificate,
                model.AccessToken,
                model.ExpiresAt,
                allowInsecureLoopback);
            error = string.Empty;
            return true;
        }
        catch (Exception exception) when (exception is
            ArgumentException or
            FormatException or
            InvalidOperationException or
            JsonException or
            NotSupportedException or
            OverflowException)
        {
            invitation?.Dispose();
            invitation = null;
            error = "invalid-fields";
            return false;
        }
        finally
        {
            CryptographicOperations.ZeroMemory(certificate);
        }
    }

    public bool IsExpired(DateTimeOffset now) => now >= ExpiresAt;

    public override string ToString() =>
        $"AssistedInvitation(host={HostIdentity}, client={ClientIdentity}, expires={ExpiresAt:O}, secret=<redacted>)";

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }
        _disposed = true;
        CryptographicOperations.ZeroMemory(_clientCertificate);
        CryptographicOperations.ZeroMemory(_accessToken);
        _clientCertificate = [];
        _accessToken = [];
    }

    private static void Validate(
        Uri signalingWebSocketUri,
        string hostIdentity,
        string clientIdentity,
        string rootCertificate,
        ReadOnlySpan<byte> clientCertificate,
        string accessToken,
        DateTimeOffset expiresAt,
        bool allowInsecureLoopback)
    {
        ArgumentNullException.ThrowIfNull(signalingWebSocketUri);
        if (!GnsIdentityGrammar.IsValid(hostIdentity) || !GnsIdentityGrammar.IsValid(clientIdentity) ||
            string.Equals(hostIdentity, clientIdentity, StringComparison.Ordinal))
        {
            throw new ArgumentException("Assisted invitation identities are invalid.");
        }

        if (!SignalingEndpointPolicy.IsAllowed(signalingWebSocketUri, allowInsecureLoopback))
        {
            throw new ArgumentException("Assisted signaling requires WSS; WS is limited to explicit loopback tests.");
        }

        if (expiresAt <= DateTimeOffset.UtcNow || expiresAt > DateTimeOffset.UtcNow.AddHours(1).AddMinutes(1))
        {
            throw new ArgumentException("Assisted invitation expiry is invalid.");
        }

        byte[] rootCertificateBytes = [];
        try
        {
            rootCertificateBytes = Convert.FromBase64String(rootCertificate);
            if (rootCertificateBytes.Length is < 32 or > 3_072)
            {
                throw new ArgumentException("The root certificate is invalid.");
            }
        }
        catch (FormatException exception)
        {
            throw new ArgumentException("The root certificate is invalid.", exception);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(rootCertificateBytes);
        }

        NetworkingCertificateInfo certificateInfo;
        try
        {
            certificateInfo = NetworkingCertificate.Read(clientCertificate);
        }
        catch (FormatException exception)
        {
            throw new ArgumentException("The client certificate is invalid.", exception);
        }
        if (!certificateInfo.HasPrivateKey ||
            !string.Equals(certificateInfo.Identity, clientIdentity, StringComparison.Ordinal) ||
            certificateInfo.Expiry < expiresAt)
        {
            throw new ArgumentException("The client certificate does not bind the invited identity and lifetime.");
        }

        if (!SignalingEndpointPolicy.IsTokenValid(accessToken))
        {
            throw new ArgumentException("The signaling access token is invalid.");
        }
    }

    private sealed record InvitationModel(
        int Version,
        string? SignalingWebSocketUri,
        string? HostIdentity,
        string? ClientIdentity,
        string? RootCertificate,
        string? ClientCertificateBase64,
        string? AccessToken,
        DateTimeOffset ExpiresAt);
}

internal static class GnsIdentityGrammar
{
    public static bool IsValid(string? identity)
    {
        if (string.IsNullOrWhiteSpace(identity))
        {
            return false;
        }
        if (identity.StartsWith("str:", StringComparison.Ordinal))
        {
            var value = identity.AsSpan(4);
            return Encoding.UTF8.GetByteCount(value) is >= 1 and <= 31 &&
                !value.ContainsAny('\0', '\r', '\n');
        }
        if (!identity.StartsWith("gen:", StringComparison.Ordinal))
        {
            return false;
        }
        var hex = identity.AsSpan(4);
        if (hex.Length is < 2 or > 64 || hex.Length % 2 != 0)
        {
            return false;
        }
        foreach (var character in hex)
        {
            if (!char.IsAsciiHexDigit(character))
            {
                return false;
            }
        }
        return true;
    }
}

internal static class SignalingEndpointPolicy
{
    public static bool IsAllowed(Uri uri, bool allowInsecureLoopback)
    {
        if (!uri.IsAbsoluteUri || !string.IsNullOrEmpty(uri.UserInfo) ||
            !string.IsNullOrEmpty(uri.Query) || !string.IsNullOrEmpty(uri.Fragment) ||
            !HasCanonicalPeerPath(uri))
        {
            return false;
        }
        if (uri.Scheme.Equals("wss", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }
        return allowInsecureLoopback && uri.Scheme.Equals("ws", StringComparison.OrdinalIgnoreCase) &&
            System.Net.IPAddress.TryParse(uri.Host, out var address) &&
            System.Net.IPAddress.IsLoopback(address);
    }

    public static bool IsTokenValid(string? token) =>
        !string.IsNullOrWhiteSpace(token) && token.Length == 43 &&
        token.All(character => char.IsAsciiLetterOrDigit(character) || character is '-' or '_');

    private static bool HasCanonicalPeerPath(Uri uri)
    {
        var segments = uri.AbsolutePath.Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (segments.Length != 5 ||
            !string.Equals(segments[0], "v1", StringComparison.Ordinal) ||
            !string.Equals(segments[1], "rooms", StringComparison.Ordinal) ||
            segments[2].Length != 22 ||
            segments[2].Any(character => !char.IsAsciiLetterOrDigit(character) && character is not '-' and not '_') ||
            !string.Equals(segments[3], "peers", StringComparison.Ordinal))
        {
            return false;
        }

        try
        {
            return GnsIdentityGrammar.IsValid(Uri.UnescapeDataString(segments[4]));
        }
        catch (UriFormatException)
        {
            return false;
        }
    }
}
