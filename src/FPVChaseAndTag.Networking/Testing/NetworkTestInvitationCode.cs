using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using FPVChaseAndTag.Networking.Security;
using FPVChaseAndTag.Networking.Transport;

namespace FPVChaseAndTag.Networking.Testing;

public sealed class NetworkTestInvitation : IDisposable
{
    internal NetworkTestInvitation(string testId, AssistedInvitation transportInvitation, AssistedTransportOptions options)
    {
        TestId = testId;
        TransportInvitation = transportInvitation;
        TransportOptions = options;
    }

    public string TestId { get; }
    public AssistedInvitation TransportInvitation { get; }
    public AssistedTransportOptions TransportOptions { get; }

    public void Dispose() => TransportInvitation.Dispose();
}

public static class NetworkTestInvitationCode
{
    public const string Prefix = "FPVCT-NET1.";
    public const int MaximumCodeCharacters = 12_000;
    private static readonly JsonSerializerOptions s_json = new(JsonSerializerDefaults.Web)
    {
        AllowTrailingCommas = false,
        MaxDepth = 6,
        PropertyNameCaseInsensitive = false,
        ReadCommentHandling = JsonCommentHandling.Disallow,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
    };

    public static string Create(string testId, AssistedInvitation invitation, AssistedTransportOptions options)
    {
        ValidateTestId(testId);
        ArgumentNullException.ThrowIfNull(invitation);
        ArgumentNullException.ThrowIfNull(options);
        options.Validate();

        var invitationBytes = invitation.Export();
        byte[]? document = null;
        try
        {
            document = JsonSerializer.SerializeToUtf8Bytes(new InvitationDocument(
                1,
                testId,
                Convert.ToBase64String(invitationBytes),
                options.StunServerList,
                options.InitialTimeoutMilliseconds), s_json);
            var code = Prefix + Base64UrlEncode(document);
            if (code.Length > MaximumCodeCharacters)
            {
                throw new InvalidOperationException("The network test invitation is too large.");
            }
            return code;
        }
        finally
        {
            CryptographicOperations.ZeroMemory(invitationBytes);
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
        if (!code.StartsWith(Prefix, StringComparison.Ordinal))
        {
            throw new ArgumentException("The invitation code is invalid.", nameof(code));
        }
        var builder = new UriBuilder(signalingEndpoint)
        {
            Path = "/join",
            Query = string.Empty,
            Fragment = code,
        };
        return builder.Uri.AbsoluteUri;
    }

    public static NetworkTestInvitation Parse(string text, bool allowInsecureLoopback = false)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(text);
        var trimmed = text.Trim();
        if (trimmed.Length > MaximumCodeCharacters * 2)
        {
            throw new FormatException("The invitation is too large.");
        }

        if (Uri.TryCreate(trimmed, UriKind.Absolute, out var link) && !string.IsNullOrEmpty(link.Fragment))
        {
            trimmed = Uri.UnescapeDataString(link.Fragment[1..]);
        }
        if (!trimmed.StartsWith(Prefix, StringComparison.Ordinal) || trimmed.Length > MaximumCodeCharacters)
        {
            throw new FormatException("The invitation prefix is invalid.");
        }

        var documentBytes = Base64UrlDecode(trimmed[Prefix.Length..]);
        InvitationDocument document;
        try
        {
            document = JsonSerializer.Deserialize<InvitationDocument>(documentBytes, s_json)
                ?? throw new FormatException("The invitation is empty.");
        }
        catch (JsonException exception)
        {
            throw new FormatException("The invitation is malformed.", exception);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(documentBytes);
        }

        if (document.Version != 1)
        {
            throw new FormatException("The invitation version is unsupported.");
        }
        ValidateTestId(document.TestId);
        var options = new AssistedTransportOptions
        {
            StunServerList = document.StunServerList,
            InitialTimeoutMilliseconds = document.InitialTimeoutMilliseconds,
        };
        options.Validate();

        byte[] transportBytes;
        try
        {
            transportBytes = Convert.FromBase64String(document.TransportInvitationBase64);
        }
        catch (FormatException exception)
        {
            throw new FormatException("The transport invitation is invalid.", exception);
        }

        try
        {
            return new NetworkTestInvitation(
                document.TestId,
                AssistedInvitation.Import(transportBytes, allowInsecureLoopback),
                options);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(transportBytes);
        }
    }

    private static void ValidateTestId(string testId)
    {
        if (testId.Length != 32 || testId.Any(character => !Uri.IsHexDigit(character)))
        {
            throw new ArgumentException("The test identifier is invalid.", nameof(testId));
        }
    }

    private static string Base64UrlEncode(ReadOnlySpan<byte> bytes) =>
        Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    private static byte[] Base64UrlDecode(string encoded)
    {
        if (string.IsNullOrEmpty(encoded) || encoded.Any(character =>
                !char.IsAsciiLetterOrDigit(character) && character is not '-' and not '_'))
        {
            throw new FormatException("The invitation encoding is invalid.");
        }
        var normalized = encoded.Replace('-', '+').Replace('_', '/');
        normalized += new string('=', (4 - normalized.Length % 4) % 4);
        return Convert.FromBase64String(normalized);
    }

    private sealed record InvitationDocument(
        int Version,
        string TestId,
        string TransportInvitationBase64,
        string StunServerList,
        int InitialTimeoutMilliseconds);
}
