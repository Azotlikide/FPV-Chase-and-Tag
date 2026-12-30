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
    internal static SignalingInboundPayloadClassification ClassifyInboundPayload(
        ReadOnlyMemory<byte> payload)
    {
        try
        {
            using var document = JsonDocument.Parse(payload, new JsonDocumentOptions
            {
                AllowTrailingCommas = false,
                CommentHandling = JsonCommentHandling.Disallow,
                MaxDepth = 8,
            });
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object ||
                !root.TryGetProperty("type", out var typeElement) ||
                typeElement.ValueKind != JsonValueKind.String)
            {
                return default;
            }

            var type = typeElement.GetString();
            if (string.Equals(type, "signal", StringComparison.Ordinal))
            {
                return new(SignalingInboundPayloadKind.Signal);
            }
            if (!string.Equals(type, "error", StringComparison.Ordinal) ||
                root.EnumerateObject().Count() != 3 ||
                !root.TryGetProperty("version", out var versionElement) ||
                versionElement.ValueKind != JsonValueKind.Number ||
                !versionElement.TryGetInt32(out var version) ||
                version != ProtocolVersion ||
                !root.TryGetProperty("code", out var codeElement) ||
                codeElement.ValueKind != JsonValueKind.String)
            {
                return default;
            }

            return new(
                SignalingInboundPayloadKind.Error,
                NormalizeSignalingErrorCode(codeElement.GetString()));
        }
        catch (JsonException)
        {
            return default;
        }
    }

    internal static string NormalizeCloseReason(string? reason) =>
        string.Equals(reason, "room-expired", StringComparison.Ordinal)
            ? "room-expired"
            : "signaling-closed";

    internal static string NormalizeSignalingErrorCode(string? code) => code switch
    {
        "connection-stale" or
        "invalid-signal" or
        "peer-already-connected" or
        "rate-limited" or
        "room-expired" or
        "room-unavailable" or
        "signal-replay" or
        "target-backpressure" or
        "target-not-authorized" or
        "target-unavailable" or
        "unauthorized" => code,
        _ => "signaling-request-rejected",
    };

    private static void ValidateWebSocketUri(Uri uri, bool allowInsecureLoopback)
    {
        if (!uri.IsAbsoluteUri || !string.IsNullOrEmpty(uri.UserInfo) ||
            !string.IsNullOrEmpty(uri.Query) || !string.IsNullOrEmpty(uri.Fragment))
        {
            throw new ArgumentException("The signaling WebSocket URI is invalid.", nameof(uri));
        }
        if (uri.Scheme.Equals("wss", StringComparison.OrdinalIgnoreCase))
        {
            return;
        }
        if (!allowInsecureLoopback ||
            !uri.Scheme.Equals("ws", StringComparison.OrdinalIgnoreCase) ||
            !IPAddress.TryParse(uri.Host, out var address) ||
            !IPAddress.IsLoopback(address))
        {
            throw new ArgumentException("Signaling requires WSS; plain WS is limited to explicit loopback tests.", nameof(uri));
        }
    }

    private static void ValidateToken(string token)
    {
        if (string.IsNullOrWhiteSpace(token) || token.Length != 43 ||
            token.Any(character => !char.IsAsciiLetterOrDigit(character) && character is not '-' and not '_'))
        {
            throw new ArgumentException("The signaling access token is invalid.", nameof(token));
        }
    }

    private static void ValidatePeerId(string peerId, string parameterName)
    {
        var valid = peerId.StartsWith("str:", StringComparison.Ordinal)
            ? peerId.Length is >= 5 and <= 35 && !peerId.AsSpan(4).ContainsAny('\0', '\r', '\n')
            : peerId.StartsWith("gen:", StringComparison.Ordinal) &&
                peerId.Length is >= 6 and <= 68 &&
                (peerId.Length - 4) % 2 == 0 &&
                peerId.AsSpan(4).IndexOfAnyExcept(s_hexCharacters) < 0;
        if (!valid)
        {
            throw new ArgumentException("The GNS peer identity is invalid.", parameterName);
        }
    }


}
