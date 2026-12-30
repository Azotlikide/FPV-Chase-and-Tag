using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using FPVChaseAndTag.Core.Gameplay;
using FPVChaseAndTag.Networking.Security;
using FPVChaseAndTag.Networking.Transport;

namespace FPVChaseAndTag.Integration;

public sealed class PrivateMatchInvitation : IDisposable
{
    internal PrivateMatchInvitation(
        string sessionId,
        string matchId,
        string participantId,
        AssistedInvitation transportInvitation,
        AssistedTransportOptions transportOptions)
    {
        SessionId = sessionId;
        MatchId = matchId;
        ParticipantId = participantId;
        TransportInvitation = transportInvitation;
        TransportOptions = transportOptions;
    }

    public string SessionId { get; }
    public string MatchId { get; }
    public string ParticipantId { get; }
    public AssistedInvitation TransportInvitation { get; }
    public AssistedTransportOptions TransportOptions { get; }

    public void Dispose() => TransportInvitation.Dispose();
}

public static class PrivateMatchInvitationCode
{
    public const string Prefix = "FPVCT-";
    public const string VersionMarker = "-MATCH8.";
    public const int VisibleFingerprintCharacters = 8;
    private const int CurrentVersion = 8;
    public const int MaximumCodeCharacters = 12_000;
    private static readonly JsonSerializerOptions s_json = new(JsonSerializerDefaults.Web)
    {
        AllowTrailingCommas = false,
        MaxDepth = 6,
        PropertyNameCaseInsensitive = false,
        ReadCommentHandling = JsonCommentHandling.Disallow,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
    };

    public static string Create(
        string sessionId,
        string matchId,
        AssistedInvitation invitation,
        AssistedTransportOptions options,
        string participantId = PrivateMatchOptions.ClientParticipantId)
    {
        ValidateIds(sessionId, matchId);
        _ = new PlayerId(participantId);
        ArgumentNullException.ThrowIfNull(invitation);
        ArgumentNullException.ThrowIfNull(options);
        options.Validate();
        var transportBytes = invitation.Export();
        byte[]? document = null;
        try
        {
            document = JsonSerializer.SerializeToUtf8Bytes(new InvitationDocument(
                CurrentVersion,
                sessionId,
                matchId,
                participantId,
                Convert.ToBase64String(transportBytes),
                options.StunServerList,
                options.InitialTimeoutMilliseconds), s_json);
            var fingerprint = CreateVisibleFingerprint(document);
            var code = Prefix + fingerprint + VersionMarker + Base64Url.Encode(document);
            if (code.Length > MaximumCodeCharacters)
            {
                throw new InvalidOperationException("The private-match invitation is too large.");
            }
            return code;
        }
        finally
        {
            CryptographicOperations.ZeroMemory(transportBytes);
            if (document is not null)
            {
                CryptographicOperations.ZeroMemory(document);
            }
        }
    }

    public static string CreateShareLink(string code, Uri signalingEndpoint)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(code);
        ArgumentNullException.ThrowIfNull(signalingEndpoint);
        byte[] decodedDocument = [];
        if (!TryDecodeEnvelope(code, out decodedDocument))
        {
            throw new ArgumentException("The private-match invitation is invalid.", nameof(code));
        }
        CryptographicOperations.ZeroMemory(decodedDocument);
        if (!signalingEndpoint.IsAbsoluteUri || !string.IsNullOrEmpty(signalingEndpoint.UserInfo) ||
            !string.IsNullOrEmpty(signalingEndpoint.Query) ||
            !string.IsNullOrEmpty(signalingEndpoint.Fragment) ||
            !(signalingEndpoint.Scheme.Equals(Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase) ||
              signalingEndpoint.Scheme.Equals(Uri.UriSchemeHttp, StringComparison.OrdinalIgnoreCase) &&
              System.Net.IPAddress.TryParse(signalingEndpoint.Host, out var address) &&
              System.Net.IPAddress.IsLoopback(address)))
        {
            throw new ArgumentException("The signaling endpoint cannot form a canonical invitation link.", nameof(signalingEndpoint));
        }
        return new UriBuilder(signalingEndpoint)
        {
            Path = "/join",
            Query = string.Empty,
            Fragment = code,
        }.Uri.AbsoluteUri;
    }

    public static PrivateMatchInvitation Parse(string text, bool allowInsecureLoopback = false)
    {
        if (TryParse(text, allowInsecureLoopback, out var invitation, out var error))
        {
            return invitation!;
        }

        throw new FormatException($"The private-match invitation is invalid ({error}).");
    }

    public static bool TryParse(
        string? text,
        bool allowInsecureLoopback,
        out PrivateMatchInvitation? invitation,
        out string error)
    {
        invitation = null;
        error = "invalid-invitation";
        byte[] documentBytes = [];
        byte[] transportBytes = [];
        AssistedInvitation? transportInvitation = null;
        try
        {
            if (string.IsNullOrWhiteSpace(text))
            {
                error = "invalid-size";
                return false;
            }

            var trimmed = text.Trim();
            if (trimmed.Length > MaximumCodeCharacters * 2)
            {
                error = "invalid-size";
                return false;
            }

            Uri? wrapper = null;
            if (Uri.TryCreate(trimmed, UriKind.Absolute, out var parsedLink))
            {
                wrapper = parsedLink;
                if (!IsCanonicalJoinWrapper(wrapper, allowInsecureLoopback) ||
                    string.IsNullOrEmpty(wrapper.Fragment))
                {
                    error = "invalid-link";
                    return false;
                }
                trimmed = Uri.UnescapeDataString(wrapper.Fragment[1..]);
            }

            if (!TryDecodeEnvelope(trimmed, out documentBytes))
            {
                error = "invalid-encoding";
                return false;
            }

            var document = JsonSerializer.Deserialize<InvitationDocument>(documentBytes, s_json);
            if (document is null || document.Version != CurrentVersion ||
                !AreIdsValid(document.SessionId, document.MatchId) ||
                !IsParticipantIdValid(document.ParticipantId) ||
                string.IsNullOrEmpty(document.TransportInvitationBase64) ||
                document.StunServerList is null)
            {
                error = "invalid-fields";
                return false;
            }

            var options = new AssistedTransportOptions
            {
                StunServerList = document.StunServerList,
                InitialTimeoutMilliseconds = document.InitialTimeoutMilliseconds,
            };
            options.Validate();

            transportBytes = Convert.FromBase64String(document.TransportInvitationBase64);
            if (!AssistedInvitation.TryImport(
                    transportBytes,
                    allowInsecureLoopback,
                    out transportInvitation,
                    out _))
            {
                error = "invalid-transport";
                return false;
            }

            if (wrapper is not null && !WrapperMatchesTransport(wrapper, transportInvitation!))
            {
                error = "invalid-link";
                return false;
            }

            invitation = new PrivateMatchInvitation(
                document.SessionId!,
                document.MatchId!,
                document.ParticipantId!,
                transportInvitation!,
                options);
            transportInvitation = null;
            error = string.Empty;
            return true;
        }
        catch (Exception exception) when (exception is
            ArgumentException or
            FormatException or
            InvalidOperationException or
            JsonException or
            NotSupportedException or
            OverflowException or
            UriFormatException)
        {
            invitation?.Dispose();
            invitation = null;
            error = "invalid-fields";
            return false;
        }
        finally
        {
            transportInvitation?.Dispose();
            CryptographicOperations.ZeroMemory(documentBytes);
            CryptographicOperations.ZeroMemory(transportBytes);
        }
    }

    private static void ValidateIds(string sessionId, string matchId)
    {
        if (!AreIdsValid(sessionId, matchId))
        {
            throw new ArgumentException("The private-match identifiers are invalid.");
        }
    }

    private static bool AreIdsValid(string? sessionId, string? matchId) =>
        sessionId is not null && sessionId.Length == 32 &&
        sessionId.All(Uri.IsHexDigit) &&
        !string.IsNullOrWhiteSpace(matchId) && matchId.Length <= 64 && !matchId.Any(char.IsControl);

    private static bool IsParticipantIdValid(string? participantId)
    {
        try
        {
            _ = new PlayerId(participantId!);
            return true;
        }
        catch (ArgumentException)
        {
            return false;
        }
    }

    private static string CreateVisibleFingerprint(ReadOnlySpan<byte> document)
    {
        Span<byte> digest = stackalloc byte[SHA256.HashSizeInBytes];
        SHA256.HashData(document, digest);
        return Base64Url.Encode(digest[..6]);
    }

    private static bool TryDecodeEnvelope(string code, out byte[] documentBytes)
    {
        documentBytes = [];
        if (code.Length > MaximumCodeCharacters ||
            !code.StartsWith(Prefix, StringComparison.Ordinal))
        {
            return false;
        }

        var fingerprintStart = Prefix.Length;
        var markerStart = fingerprintStart + VisibleFingerprintCharacters;
        if (code.Length <= markerStart + VersionMarker.Length ||
            !code.AsSpan(markerStart, VersionMarker.Length).SequenceEqual(VersionMarker) ||
            !IsBase64Url(code.AsSpan(fingerprintStart, VisibleFingerprintCharacters)) ||
            !Base64Url.TryDecode(code[(markerStart + VersionMarker.Length)..], out documentBytes))
        {
            return false;
        }

        var expectedFingerprint = CreateVisibleFingerprint(documentBytes);
        var suppliedFingerprint = code.AsSpan(fingerprintStart, VisibleFingerprintCharacters);
        if (!suppliedFingerprint.SequenceEqual(expectedFingerprint))
        {
            CryptographicOperations.ZeroMemory(documentBytes);
            documentBytes = [];
            return false;
        }
        return true;
    }

    private static bool IsBase64Url(ReadOnlySpan<char> value)
    {
        foreach (var character in value)
        {
            if (!char.IsAsciiLetterOrDigit(character) && character is not '-' and not '_')
            {
                return false;
            }
        }
        return true;
    }

    private static bool IsCanonicalJoinWrapper(Uri link, bool allowInsecureLoopback)
    {
        if (!link.IsAbsoluteUri || !string.IsNullOrEmpty(link.UserInfo) ||
            !string.IsNullOrEmpty(link.Query) ||
            !string.Equals(link.AbsolutePath, "/join", StringComparison.Ordinal))
        {
            return false;
        }
        if (link.Scheme.Equals(Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }
        return allowInsecureLoopback &&
            link.Scheme.Equals(Uri.UriSchemeHttp, StringComparison.OrdinalIgnoreCase) &&
            System.Net.IPAddress.TryParse(link.Host, out var address) &&
            System.Net.IPAddress.IsLoopback(address);
    }

    private static bool WrapperMatchesTransport(Uri wrapper, AssistedInvitation transport)
    {
        var endpoint = transport.SignalingWebSocketUri;
        var expectedScheme = endpoint.Scheme.Equals("wss", StringComparison.OrdinalIgnoreCase)
            ? Uri.UriSchemeHttps
            : Uri.UriSchemeHttp;
        return wrapper.Scheme.Equals(expectedScheme, StringComparison.OrdinalIgnoreCase) &&
            wrapper.IdnHost.Equals(endpoint.IdnHost, StringComparison.OrdinalIgnoreCase) &&
            wrapper.Port == endpoint.Port;
    }

    private sealed record InvitationDocument(
        int Version,
        string? SessionId,
        string? MatchId,
        string? ParticipantId,
        string? TransportInvitationBase64,
        string? StunServerList,
        int InitialTimeoutMilliseconds);

    private static class Base64Url
    {
        public static string Encode(ReadOnlySpan<byte> bytes) =>
            Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');

        public static bool TryDecode(string encoded, out byte[] bytes)
        {
            bytes = [];
            if (string.IsNullOrEmpty(encoded) || encoded.Any(character =>
                    !char.IsAsciiLetterOrDigit(character) && character is not '-' and not '_'))
            {
                return false;
            }
            var normalized = encoded.Replace('-', '+').Replace('_', '/');
            normalized += new string('=', (4 - normalized.Length % 4) % 4);
            try
            {
                bytes = Convert.FromBase64String(normalized);
                return bytes.Length != 0;
            }
            catch (FormatException)
            {
                return false;
            }
        }
    }
}
