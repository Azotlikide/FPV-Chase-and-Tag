using System.Net;

namespace FPVChaseAndTag.Networking.Transport;

/// <summary>
/// Explicit ICE policy for an assisted GameNetworkingSockets connection.
/// TURN is deliberately absent: the milestone 5 network test must fail cleanly
/// when a direct ICE path cannot be established. A configured STUN server sees
/// the peer's source address and returns its public endpoint; it never receives
/// game traffic. The list is applied only while activating an explicitly
/// started host/client session, never while merely preparing an invitation.
/// </summary>
public sealed record AssistedTransportOptions
{
    public const string UpstreamTestStunServer = "stun.l.google.com:19302";
    public const int DefaultInitialTimeoutMilliseconds = 45_000;
    public const int MaximumStunServers = 4;

    public string StunServerList { get; init; } = string.Empty;

    public int InitialTimeoutMilliseconds { get; init; } = DefaultInitialTimeoutMilliseconds;

    public static AssistedTransportOptions LocalOnly { get; } = new();

    public static AssistedTransportOptions InternetDirectOnly { get; } = new()
    {
        StunServerList = UpstreamTestStunServer,
    };

    public void Validate()
    {
        if (InitialTimeoutMilliseconds is < 5_000 or > 120_000)
        {
            throw new ArgumentOutOfRangeException(nameof(InitialTimeoutMilliseconds));
        }

        _ = ParseStunServers(StunServerList);
    }

    public static IReadOnlyList<string> ParseStunServers(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return [];
        }

        if (value.Length > 1_024 || value.Any(char.IsControl))
        {
            throw new ArgumentException("The STUN server list is invalid.", nameof(value));
        }

        var servers = value.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        if (servers.Length is < 1 or > MaximumStunServers || servers.Distinct(StringComparer.OrdinalIgnoreCase).Count() != servers.Length)
        {
            throw new ArgumentException("The STUN server list is invalid.", nameof(value));
        }

        foreach (var server in servers)
        {
            ValidateServer(server);
        }

        return servers;
    }

    private static void ValidateServer(string server)
    {
        if (server.Length is < 3 or > 255 || server.Contains("//", StringComparison.Ordinal))
        {
            throw new ArgumentException("A STUN server endpoint is invalid.", nameof(server));
        }

        var candidate = server.StartsWith('[')
            ? server
            : $"udp://{server}";
        if (server.StartsWith('['))
        {
            candidate = $"udp://{server}";
        }

        if (!Uri.TryCreate(candidate, UriKind.Absolute, out var uri) ||
            !string.Equals(uri.Scheme, "udp", StringComparison.Ordinal) ||
            string.IsNullOrWhiteSpace(uri.Host) || uri.Port is <= 0 or > 65_535 ||
            !string.IsNullOrEmpty(uri.UserInfo) || !string.IsNullOrEmpty(uri.Query) ||
            !string.IsNullOrEmpty(uri.Fragment) || uri.AbsolutePath != "/")
        {
            throw new ArgumentException("A STUN server endpoint is invalid.", nameof(server));
        }

        if (IPAddress.TryParse(uri.Host, out _))
        {
            return;
        }

        if (uri.Host.Length > 253 || uri.Host.Split('.').Any(label =>
                label.Length is < 1 or > 63 ||
                label[0] == '-' || label[^1] == '-' ||
                label.Any(character => !char.IsAsciiLetterOrDigit(character) && character != '-')))
        {
            throw new ArgumentException("A STUN server host name is invalid.", nameof(server));
        }
    }
}
