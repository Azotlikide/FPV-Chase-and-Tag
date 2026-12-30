using System.Globalization;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using Valve.Sockets;

namespace FPVChaseAndTag.Networking.Security;

public sealed class DirectInvitation : IDisposable
{
    public const int CurrentProtocolVersion = 2;
    public const int SecretLength = 32;
    public const int MaximumCertificateLength = 4_096;
    public const int MaximumEncodedLength = 8_192;
    public const string Scheme = "fpvchaseandtag";
    public static readonly TimeSpan MaximumLifetime = TimeSpan.FromHours(24);

    private byte[] _secret;
    private byte[] _clientCertificate;

    private DirectInvitation(
        int protocolVersion,
        string sessionId,
        IPAddress host,
        ushort port,
        string hostIdentity,
        string clientIdentity,
        string rootCertificate,
        DateTimeOffset expiresAt,
        byte[] clientCertificate,
        byte[] secret)
    {
        ProtocolVersion = protocolVersion;
        SessionId = sessionId;
        Host = host;
        Port = port;
        HostIdentity = hostIdentity;
        ClientIdentity = clientIdentity;
        RootCertificate = rootCertificate;
        ExpiresAt = expiresAt;
        _clientCertificate = clientCertificate;
        _secret = secret;
    }

    public int ProtocolVersion { get; }

    public string SessionId { get; }

    public IPAddress Host { get; }

    public ushort Port { get; }

    public string HostIdentity { get; }

    public string ClientIdentity { get; }

    public string RootCertificate { get; }

    public DateTimeOffset ExpiresAt { get; }

    public ReadOnlySpan<byte> ClientCertificate
    {
        get
        {
            ObjectDisposedException.ThrowIf(_clientCertificate.Length == 0, this);
            return _clientCertificate;
        }
    }

    public bool IsExpired(DateTimeOffset now) => now >= ExpiresAt;

    public static DirectInvitation Create(
        IPAddress host,
        ushort port,
        string hostIdentity,
        string clientIdentity,
        string rootCertificate,
        ReadOnlySpan<byte> clientCertificate,
        DateTimeOffset expiresAt)
    {
        ArgumentNullException.ThrowIfNull(host);
        Span<byte> sessionBytes = stackalloc byte[16];
        RandomNumberGenerator.Fill(sessionBytes);
        var secret = RandomNumberGenerator.GetBytes(SecretLength);
        var certificateCopy = clientCertificate.ToArray();
        try
        {
            return CreateValidated(
                CurrentProtocolVersion,
                Convert.ToHexString(sessionBytes).ToLowerInvariant(),
                host,
                port,
                hostIdentity,
                clientIdentity,
                rootCertificate,
                expiresAt,
                certificateCopy,
                secret);
        }
        catch
        {
            CryptographicOperations.ZeroMemory(certificateCopy);
            CryptographicOperations.ZeroMemory(secret);
            throw;
        }
    }

    public string Encode()
    {
        ObjectDisposedException.ThrowIf(_secret.Length == 0, this);
        var query = string.Join("&",
            $"v={ProtocolVersion.ToString(CultureInfo.InvariantCulture)}",
            $"sid={SessionId}",
            $"host={Uri.EscapeDataString(Host.ToString())}",
            $"port={Port.ToString(CultureInfo.InvariantCulture)}",
            $"hostidentity={Uri.EscapeDataString(HostIdentity)}",
            $"clientidentity={Uri.EscapeDataString(ClientIdentity)}",
            $"root={Uri.EscapeDataString(RootCertificate)}",
            $"clientcert={Base64Url.Encode(_clientCertificate)}",
            $"expires={ExpiresAt.ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture)}",
            $"secret={Base64Url.Encode(_secret)}");
        var encoded = $"{Scheme}://join?{query}";
        if (encoded.Length > MaximumEncodedLength)
        {
            throw new InvalidOperationException("Invitation exceeds the protocol size limit.");
        }

        return encoded;
    }

    public byte[] CreateProof(
        string participantId,
        ReadOnlySpan<byte> serverNonce,
        ReadOnlySpan<byte> clientNonce)
    {
        ObjectDisposedException.ThrowIf(_secret.Length == 0, this);
        ValidateParticipantId(participantId);
        if (serverNonce.Length != 32 || clientNonce.Length != 32)
        {
            throw new ArgumentException("Authentication nonces must be exactly 32 bytes.");
        }

        var transcript = BuildTranscript(ProtocolVersion, SessionId, participantId, serverNonce, clientNonce);
        return HMACSHA256.HashData(_secret, transcript);
    }

    public static bool TryParse(
        string? encoded,
        DateTimeOffset now,
        out DirectInvitation? invitation,
        out string error)
    {
        invitation = null;
        error = string.Empty;
        if (string.IsNullOrWhiteSpace(encoded) || encoded.Length > MaximumEncodedLength ||
            !Uri.TryCreate(encoded, UriKind.Absolute, out var uri) ||
            !string.Equals(uri.Scheme, Scheme, StringComparison.Ordinal) ||
            !string.Equals(uri.Host, "join", StringComparison.Ordinal) ||
            !string.IsNullOrEmpty(uri.Fragment))
        {
            error = "invalid invitation URI";
            return false;
        }

        if (!TryReadQuery(uri.Query, out var values, out error))
        {
            return false;
        }

        string[] required =
        [
            "v", "sid", "host", "port", "hostidentity", "clientidentity", "root", "clientcert", "expires", "secret",
        ];
        if (values.Count != required.Length || required.Any(key => !values.ContainsKey(key)))
        {
            error = "unexpected invitation fields";
            return false;
        }

        if (!int.TryParse(values["v"], NumberStyles.None, CultureInfo.InvariantCulture, out var version) ||
            version != CurrentProtocolVersion)
        {
            error = "unsupported protocol version";
            return false;
        }

        byte[] secret = [];
        byte[] clientCertificate = [];
        if (!IPAddress.TryParse(values["host"], out var host) ||
            !ushort.TryParse(values["port"], NumberStyles.None, CultureInfo.InvariantCulture, out var port) ||
            port == 0 ||
            !long.TryParse(values["expires"], NumberStyles.Integer, CultureInfo.InvariantCulture, out var expirySeconds) ||
            !Base64Url.TryDecode(values["clientcert"], MaximumCertificateLength, out clientCertificate) ||
            clientCertificate.Length == 0 ||
            !Base64Url.TryDecode(values["secret"], SecretLength, out secret) ||
            secret.Length != SecretLength)
        {
            CryptographicOperations.ZeroMemory(clientCertificate);
            CryptographicOperations.ZeroMemory(secret);
            error = "invalid invitation value";
            return false;
        }

        try
        {
            var expiresAt = DateTimeOffset.FromUnixTimeSeconds(expirySeconds);
            invitation = CreateValidated(
                version,
                values["sid"],
                host,
                port,
                values["hostidentity"],
                values["clientidentity"],
                values["root"],
                expiresAt,
                clientCertificate,
                secret);
            if (invitation.IsExpired(now) || expiresAt - now > MaximumLifetime)
            {
                invitation.Dispose();
                invitation = null;
                error = "invitation expiry is outside the accepted window";
                return false;
            }

            return true;
        }
        catch (Exception exception) when (exception is ArgumentException or FormatException)
        {
            CryptographicOperations.ZeroMemory(clientCertificate);
            CryptographicOperations.ZeroMemory(secret);
            error = "invalid invitation value";
            return false;
        }
    }

    public override string ToString() => $"{Scheme}://join?[REDACTED]";

    public void Dispose()
    {
        if (_secret.Length == 0)
        {
            return;
        }

        CryptographicOperations.ZeroMemory(_secret);
        _secret = [];
        CryptographicOperations.ZeroMemory(_clientCertificate);
        _clientCertificate = [];
    }

    internal static byte[] BuildTranscript(
        int protocolVersion,
        string sessionId,
        string participantId,
        ReadOnlySpan<byte> serverNonce,
        ReadOnlySpan<byte> clientNonce)
    {
        var prefix = Encoding.UTF8.GetBytes($"FPVCT-AUTH\0{protocolVersion}\0{sessionId}\0{participantId}\0");
        var transcript = new byte[prefix.Length + serverNonce.Length + clientNonce.Length];
        prefix.CopyTo(transcript, 0);
        serverNonce.CopyTo(transcript.AsSpan(prefix.Length));
        clientNonce.CopyTo(transcript.AsSpan(prefix.Length + serverNonce.Length));
        return transcript;
    }

    internal static void ValidateParticipantId(string participantId)
    {
        if (string.IsNullOrWhiteSpace(participantId) || participantId.Length > 32 ||
            participantId.Any(character => !(char.IsAsciiLetterOrDigit(character) || character is '-' or '_')))
        {
            throw new ArgumentException("Participant identifier is invalid.", nameof(participantId));
        }
    }

    private static DirectInvitation CreateValidated(
        int protocolVersion,
        string sessionId,
        IPAddress host,
        ushort port,
        string hostIdentity,
        string clientIdentity,
        string rootCertificate,
        DateTimeOffset expiresAt,
        byte[] clientCertificate,
        byte[] secret)
    {
        ArgumentNullException.ThrowIfNull(host);
        if (protocolVersion != CurrentProtocolVersion ||
            sessionId.Length != 32 || !sessionId.All(Uri.IsHexDigit) ||
            port == 0 ||
            !hostIdentity.StartsWith("str:", StringComparison.Ordinal) ||
            Encoding.UTF8.GetByteCount(hostIdentity[4..]) is < 1 or > 31 ||
            !clientIdentity.StartsWith("str:", StringComparison.Ordinal) ||
            Encoding.UTF8.GetByteCount(clientIdentity[4..]) is < 1 or > 31 ||
            rootCertificate.Length is < 32 or > 4096 ||
            clientCertificate.Length is < 32 or > MaximumCertificateLength ||
            secret.Length != SecretLength ||
            expiresAt <= DateTimeOffset.UnixEpoch)
        {
            throw new ArgumentException("Invitation values violate the protocol limits.");
        }

        try
        {
            if (Convert.FromBase64String(rootCertificate).Length is < 32 or > 3072)
            {
                throw new ArgumentException("Root certificate is invalid.");
            }
        }
        catch (FormatException exception)
        {
            throw new ArgumentException("Root certificate is invalid.", exception);
        }

        NetworkingCertificateInfo certificateInfo;
        try
        {
            certificateInfo = NetworkingCertificate.Read(clientCertificate);
        }
        catch (FormatException exception)
        {
            throw new ArgumentException("Client certificate is invalid.", exception);
        }

        if (!certificateInfo.HasPrivateKey ||
            !string.Equals(certificateInfo.Identity, clientIdentity, StringComparison.Ordinal) ||
            certificateInfo.Expiry < expiresAt)
        {
            throw new ArgumentException("Client certificate does not bind the invitation identity and lifetime.");
        }

        return new DirectInvitation(
            protocolVersion,
            sessionId.ToLowerInvariant(),
            host,
            port,
            hostIdentity,
            clientIdentity,
            rootCertificate,
            expiresAt,
            clientCertificate,
            secret);
    }

    private static bool TryReadQuery(
        string query,
        out Dictionary<string, string> values,
        out string error)
    {
        values = new(StringComparer.Ordinal);
        error = string.Empty;
        foreach (var part in query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var separator = part.IndexOf('=');
            if (separator <= 0)
            {
                error = "malformed invitation query";
                return false;
            }

            string key;
            string value;
            try
            {
                key = Uri.UnescapeDataString(part[..separator]);
                value = Uri.UnescapeDataString(part[(separator + 1)..]);
            }
            catch (UriFormatException)
            {
                error = "malformed invitation encoding";
                return false;
            }

            if (!values.TryAdd(key, value))
            {
                error = "duplicate invitation field";
                return false;
            }
        }

        return true;
    }
}
