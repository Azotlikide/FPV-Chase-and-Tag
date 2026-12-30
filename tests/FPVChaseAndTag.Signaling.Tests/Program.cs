using System.Net;
using System.Net.Http.Json;
using System.Net.WebSockets;
using System.Text.Json;
using System.Threading.Channels;
using FPVChaseAndTag.Signaling;
using Microsoft.AspNetCore.Http;

if (args.Length == 2 && string.Equals(args[0], "--integration", StringComparison.Ordinal))
{
    return await RunIntegrationAsync(new Uri(args[1], UriKind.Absolute)).ConfigureAwait(false);
}

if (args.Length != 0)
{
    Console.Error.WriteLine("Usage: FPVChaseAndTag.Signaling.Tests [--integration <base-uri>]");
    return 2;
}

var tests = new (string Name, Func<Task> Run)[]
{
    ("room credentials authenticate only their assigned peer", CredentialsAuthenticateAssignedPeer),
    ("room credentials decode to exactly 32 bytes", CredentialsRequireExactLength),
    ("opaque signal is routed with an authenticated source", OpaqueSignalIsRouted),
    ("duplicate and out-of-order signals are rejected", ReplayAndOutOfOrderAreRejected),
    ("unknown and self targets are rejected", UnknownAndSelfTargetsAreRejected),
    ("oversized and empty payloads are rejected", InvalidPayloadsAreRejected),
    ("per-peer signaling rate is bounded", RateIsBounded),
    ("invalid signaling frames consume the same quota", InvalidFramesConsumeQuota),
    ("signaling sequences stay inside the JavaScript-safe range", SequenceRangeIsPortable),
    ("shared Cloudflare and .NET compatibility vector is exact", SharedCompatibilityVectorIsExact),
    ("wall-clock changes cannot reset signaling rate limits", WallClockCannotResetRateLimit),
    ("offline target fails without consuming sequence", OfflineTargetDoesNotConsumeSequence),
    ("bounded target queue applies backpressure", QueueBackpressureIsBounded),
    ("expired room disconnects peers and clears registry", ExpiredRoomIsClosed),
    ("wall-clock changes cannot expire signaling rooms", WallClockCannotExpireRooms),
    ("peer can reconnect while replay guard persists", ReconnectPreservesReplayGuard),
    ("room capacity and peer list are bounded", CapacityAndPeerListAreBounded),
    ("room capacity remains bounded under concurrent creation", ConcurrentCapacityIsBounded),
    ("identity grammar accepts only bounded GNS identities", IdentityGrammarIsBounded),
    ("room creation rate is bounded per pseudonymous requester", CreationRateIsBounded),
    ("production room creation requires TLS and the creation key", ProductionCreationSecurityIsStrict),
    ("insecure test override is confined to loopback", InsecureOverrideIsLoopbackOnly),
    ("TLS reverse proxy requires its independent shared key", ReverseProxyTransportIsAuthenticated),
    ("deployment secrets can be loaded from mounted files", SecretFilesAreSupported),
};

var failures = 0;
foreach (var test in tests)
{
    try
    {
        await test.Run().ConfigureAwait(false);
        Console.WriteLine($"PASS {test.Name}");
    }
    catch (Exception exception)
    {
        failures++;
        Console.Error.WriteLine($"FAIL {test.Name}: {exception.Message}");
    }
}

Console.WriteLine($"{tests.Length - failures}/{tests.Length} signaling tests passed.");
return failures == 0 ? 0 : 1;

partial class Program
{
}
