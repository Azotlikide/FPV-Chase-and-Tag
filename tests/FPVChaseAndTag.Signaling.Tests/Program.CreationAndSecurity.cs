using System.Net;
using System.Net.Http.Json;
using System.Net.WebSockets;
using System.Text.Json;
using System.Threading.Channels;
using FPVChaseAndTag.Signaling;
using Microsoft.AspNetCore.Http;

partial class Program
{
    static Task CreationRateIsBounded()
    {
        var time = new ManualTimeProvider(new DateTimeOffset(2026, 10, 20, 10, 0, 0, TimeSpan.Zero));
        var limiter = new RoomCreationRateLimiter(
            new RoomCreationRateLimits(MaximumCreationsPerWindow: 2, Window: TimeSpan.FromMinutes(1)),
            time);
        Assert.True(limiter.TryAcquire("requester-a", out _));
        Assert.True(limiter.TryAcquire("requester-a", out _));
        Assert.False(limiter.TryAcquire("requester-a", out var retryAfter));
        Assert.Equal(60, retryAfter);
        Assert.True(limiter.TryAcquire("requester-b", out _));
        time.AdvanceMonotonic(TimeSpan.FromMinutes(1));
        Assert.True(limiter.TryAcquire("requester-a", out _));
        return Task.CompletedTask;
    }

    static Task ConcurrentCapacityIsBounded()
    {
        var registry = new SignalingRoomRegistry(new SignalingLimits(MaximumActiveRooms: 1));
        var successfulCreations = 0;
        Parallel.For(0, 16, index =>
        {
            _ = index;
            if (registry.TryCreateRoom(NewRoomRequest(), out var createdRoom, out var creationError))
            {
                Assert.NotNull(createdRoom);
                Assert.Equal(string.Empty, creationError);
                Interlocked.Increment(ref successfulCreations);
            }
        });
        Assert.Equal(1, successfulCreations);
        Assert.Equal(1, registry.ActiveRoomCount);
        return Task.CompletedTask;
    }

    static Task ProductionCreationSecurityIsStrict()
    {
        const string key = "0123456789abcdef0123456789abcdef";
        using var security = new SignalingRequestSecurity(allowInsecureLoopback: false, key);
        var context = NewHttpContext("203.0.113.10", "198.51.100.20", isHttps: false);
        context.Request.Headers[SignalingRequestSecurity.CreationKeyHeader] = key;
        Assert.False(security.IsProtectedTransport(context));

        context.Request.Scheme = "https";
        Assert.True(security.IsProtectedTransport(context));
        Assert.True(security.IsRoomCreationAuthorized(context));
        context.Request.Headers[SignalingRequestSecurity.CreationKeyHeader] = new string('x', 32);
        Assert.False(security.IsRoomCreationAuthorized(context));
        return Task.CompletedTask;
    }

    static Task InsecureOverrideIsLoopbackOnly()
    {
        using var security = new SignalingRequestSecurity(allowInsecureLoopback: true, creationKey: null);
        var loopback = NewHttpContext("127.0.0.1", "127.0.0.1", isHttps: false);
        Assert.True(security.IsProtectedTransport(loopback));
        Assert.True(security.IsRoomCreationAuthorized(loopback));

        var remoteTls = NewHttpContext("203.0.113.10", "198.51.100.20", isHttps: true);
        Assert.True(security.IsProtectedTransport(remoteTls));
        Assert.False(security.IsRoomCreationAuthorized(remoteTls));
        return Task.CompletedTask;
    }

    static Task ReverseProxyTransportIsAuthenticated()
    {
        const string proxyKey = "proxy-key-0123456789abcdef0123456789abcdef";
        using var security = new SignalingRequestSecurity(
            allowInsecureLoopback: false,
            creationKey: "creation-0123456789abcdef0123456789abcdef",
            reverseProxyKey: proxyKey);
        var context = NewHttpContext("172.20.0.2", "172.20.0.3", isHttps: false);
        context.Request.Headers["X-Forwarded-Proto"] = "https";
        context.Request.Headers[SignalingRequestSecurity.ReverseProxyKeyHeader] = proxyKey;
        Assert.True(security.IsProtectedTransport(context));

        context.Request.Headers[SignalingRequestSecurity.ReverseProxyKeyHeader] = new string('x', 32);
        Assert.False(security.IsProtectedTransport(context));
        context.Request.Headers[SignalingRequestSecurity.ReverseProxyKeyHeader] = proxyKey;
        context.Request.Headers["X-Forwarded-Proto"] = "http";
        Assert.False(security.IsProtectedTransport(context));
        return Task.CompletedTask;
    }

    static Task SecretFilesAreSupported()
    {
        var previousDirect = Environment.GetEnvironmentVariable(
            SignalingRequestSecurity.CreationKeyEnvironmentVariable);
        var previousFile = Environment.GetEnvironmentVariable(
            SignalingRequestSecurity.CreationKeyFileEnvironmentVariable);
        var secretPath = Path.Combine(Path.GetTempPath(), $"fpvct-signaling-secret-{Guid.NewGuid():N}.txt");
        try
        {
            File.WriteAllText(secretPath, "0123456789abcdef0123456789abcdef\n");
            Environment.SetEnvironmentVariable(SignalingRequestSecurity.CreationKeyEnvironmentVariable, null);
            Environment.SetEnvironmentVariable(SignalingRequestSecurity.CreationKeyFileEnvironmentVariable, secretPath);
            using var security = SignalingRequestSecurity.FromEnvironment(allowInsecureLoopback: false);
            Assert.True(security.HasCreationKey);
            Assert.True(security.IsReady);
        }
        finally
        {
            Environment.SetEnvironmentVariable(
                SignalingRequestSecurity.CreationKeyEnvironmentVariable,
                previousDirect);
            Environment.SetEnvironmentVariable(
                SignalingRequestSecurity.CreationKeyFileEnvironmentVariable,
                previousFile);
            File.Delete(secretPath);
        }
        return Task.CompletedTask;
    }

}
