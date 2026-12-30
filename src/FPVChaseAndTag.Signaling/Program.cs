using System.Text.Json;
using FPVChaseAndTag.Signaling;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;

const string insecureLoopbackSwitch = "--allow-insecure-loopback";
var allowInsecureLoopback = args.Contains(insecureLoopbackSwitch, StringComparer.Ordinal);
var builderArguments = args.Where(argument =>
    !string.Equals(argument, insecureLoopbackSwitch, StringComparison.Ordinal)).ToArray();

var builder = WebApplication.CreateBuilder(builderArguments);
builder.Logging.AddFilter("Microsoft.AspNetCore", LogLevel.Warning);
builder.Logging.AddFilter("Microsoft.Hosting.Lifetime", LogLevel.Warning);
builder.WebHost.ConfigureKestrel(options =>
{
    options.AddServerHeader = false;
    options.Limits.MaxRequestBodySize = SignalingProtocol.MaximumEnvelopeBytes;
});

builder.Services.AddSingleton<SignalingRoomRegistry>();
builder.Services.AddSingleton(SignalingRequestSecurity.FromEnvironment(allowInsecureLoopback));
builder.Services.AddSingleton<RoomCreationRateLimiter>();
builder.Services.AddHostedService<SignalingCleanupService>();

var app = builder.Build();
app.UseWebSockets(new WebSocketOptions
{
    KeepAliveInterval = TimeSpan.FromSeconds(20),
    AllowedOrigins = { },
});

app.MapGet("/healthz", () => Results.Json(
        new SignalingHealth(
            "ok",
            SignalingProtocol.CurrentVersion,
            CarriesGameTraffic: false,
            RequiresEndToEndPeerAuthentication: true),
        SignalingJson.Options));

app.MapGet("/readyz", (
    SignalingRoomRegistry registry,
    SignalingRequestSecurity security) =>
{
    var storageReady = true;
    var activeRooms = 0;
    try
    {
        activeRooms = registry.ActiveRoomCount;
    }
    catch
    {
        storageReady = false;
    }
    var ready = storageReady && security.IsReady;
    return Results.Json(
        new SignalingReadiness(
            ready ? "ready" : "not-ready",
            SignalingProtocol.CurrentVersion,
            activeRooms,
            storageReady,
            security.IsReady),
        SignalingJson.Options,
        statusCode: ready ? StatusCodes.Status200OK : StatusCodes.Status503ServiceUnavailable);
});

app.MapPost("/v1/rooms", async (
    HttpContext context,
    SignalingRoomRegistry registry,
    SignalingRequestSecurity security,
    RoomCreationRateLimiter creationRateLimiter) =>
{
    SetTokenResponseHeaders(context.Response);
    if (!security.IsProtectedTransport(context))
    {
        return Error(StatusCodes.Status426UpgradeRequired, "secure-transport-required");
    }

    if (!security.IsRoomCreationAuthorized(context))
    {
        return Error(StatusCodes.Status401Unauthorized, "room-creation-unauthorized");
    }

    if (!security.TryGetRequesterFingerprint(context, out var requesterFingerprint))
    {
        return Error(StatusCodes.Status503ServiceUnavailable, "service-misconfigured");
    }
    if (!creationRateLimiter.TryAcquire(requesterFingerprint, out var retryAfterSeconds))
    {
        context.Response.Headers.RetryAfter = Math.Max(1, retryAfterSeconds).ToString(
            System.Globalization.CultureInfo.InvariantCulture);
        return Error(StatusCodes.Status429TooManyRequests, "rate-limited");
    }

    CreateRoomRequest? request;
    try
    {
        request = await JsonSerializer.DeserializeAsync<CreateRoomRequest>(
            context.Request.Body,
            SignalingJson.Options,
            context.RequestAborted).ConfigureAwait(false);
    }
    catch (JsonException)
    {
        return Error(StatusCodes.Status400BadRequest, "invalid-request");
    }

    CreateRoomResponse? response = null;
    var error = "invalid-request";
    if (request is null || !registry.TryCreateRoom(request, out response, out error))
    {
        var status = string.Equals(error, "service-capacity", StringComparison.Ordinal)
            ? StatusCodes.Status429TooManyRequests
            : StatusCodes.Status400BadRequest;
        return Error(status, SafeCreationError(error));
    }

    return Results.Json(response, SignalingJson.Options, statusCode: StatusCodes.Status201Created);
});

app.MapGet("/v1/rooms/{roomId}/peers/{peerId}", async (
    HttpContext context,
    SignalingRoomRegistry registry,
    SignalingRequestSecurity security,
    string roomId,
    string peerId) =>
{
    if (!security.IsProtectedTransport(context))
    {
        context.Response.StatusCode = StatusCodes.Status426UpgradeRequired;
        return;
    }

    await SignalingWebSocketHandler.HandleAsync(context, registry, roomId, peerId)
        .ConfigureAwait(false);
});

app.Lifetime.ApplicationStarted.Register(() =>
{
    var addresses = app.Services.GetRequiredService<IServer>()
        .Features.Get<IServerAddressesFeature>()?.Addresses ?? [];
    foreach (var port in addresses
        .Select(address => Uri.TryCreate(address, UriKind.Absolute, out var uri) ? uri.Port : -1)
        .Where(port => port is > 0 and <= 65_535)
        .Distinct()
        .Order())
    {
        Console.WriteLine($"SIGNALING_READY_PORT={port}");
    }

    Console.WriteLine(allowInsecureLoopback
        ? "SIGNALING_SECURITY=loopback-test-only"
        : "SIGNALING_SECURITY=tls-and-creation-key-required");
});

await app.RunAsync().ConfigureAwait(false);

static IResult Error(int statusCode, string code) => Results.Json(
    new SignalingError("error", SignalingProtocol.CurrentVersion, code),
    SignalingJson.Options,
    statusCode: statusCode);

static string SafeCreationError(string? error) => error switch
{
    "invalid-lifetime" or
    "invalid-peer-list" or
    "service-capacity" => error,
    _ => "request-rejected",
};

static void SetTokenResponseHeaders(HttpResponse response)
{
    response.Headers.CacheControl = "no-store";
    response.Headers.Pragma = "no-cache";
    response.Headers["Referrer-Policy"] = "no-referrer";
    response.Headers["X-Content-Type-Options"] = "nosniff";
}
