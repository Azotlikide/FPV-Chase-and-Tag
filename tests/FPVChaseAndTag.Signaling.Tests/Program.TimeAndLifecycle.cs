using System.Net;
using System.Net.Http.Json;
using System.Net.WebSockets;
using System.Text.Json;
using System.Threading.Channels;
using FPVChaseAndTag.Signaling;
using Microsoft.AspNetCore.Http;

partial class Program
{
    static async Task WallClockCannotResetRateLimit()
    {
        var limits = new SignalingLimits(SignalsPerWindow: 2, RateWindow: TimeSpan.FromSeconds(10));
        var fixture = CreateFixture(limits);
        using var host = Connect(fixture.Registry, fixture.Room, fixture.Host);
        using var client = Connect(fixture.Registry, fixture.Room, fixture.Client);
        Assert.True(host.TryRoute(NewSignal(fixture.Client.PeerId, 1), out _));
        Assert.True(host.TryRoute(NewSignal(fixture.Client.PeerId, 2), out _));
        _ = await ReadAsync(client).ConfigureAwait(false);
        _ = await ReadAsync(client).ConfigureAwait(false);

        fixture.Time.AdjustUtc(TimeSpan.FromDays(30));
        Assert.False(host.TryRoute(NewSignal(fixture.Client.PeerId, 3), out var forwardError));
        Assert.Equal("rate-limited", forwardError);
        fixture.Time.AdjustUtc(TimeSpan.FromDays(-60));
        Assert.False(host.TryRoute(NewSignal(fixture.Client.PeerId, 3), out var backwardError));
        Assert.Equal("rate-limited", backwardError);

        fixture.Time.AdvanceMonotonic(TimeSpan.FromSeconds(10));
        Assert.True(host.TryRoute(NewSignal(fixture.Client.PeerId, 3), out var resetError), resetError);
    }

    static async Task OfflineTargetDoesNotConsumeSequence()
    {
        var fixture = CreateFixture();
        using var host = Connect(fixture.Registry, fixture.Room, fixture.Host);
        Assert.False(host.TryRoute(NewSignal(fixture.Client.PeerId, 1), out var unavailable));
        Assert.Equal("target-unavailable", unavailable);
        using var client = Connect(fixture.Registry, fixture.Room, fixture.Client);
        Assert.True(host.TryRoute(NewSignal(fixture.Client.PeerId, 1), out var retryError), retryError);
        _ = await ReadAsync(client).ConfigureAwait(false);
    }

    static Task QueueBackpressureIsBounded()
    {
        var fixture = CreateFixture(new SignalingLimits(PeerQueueCapacity: 1));
        using var host = Connect(fixture.Registry, fixture.Room, fixture.Host);
        using var client = Connect(fixture.Registry, fixture.Room, fixture.Client);
        Assert.True(host.TryRoute(NewSignal(fixture.Client.PeerId, 1), out _));
        Assert.False(host.TryRoute(NewSignal(fixture.Client.PeerId, 2), out var full));
        Assert.Equal("target-backpressure", full);
        return Task.CompletedTask;
    }

    static async Task ExpiredRoomIsClosed()
    {
        var fixture = CreateFixture();
        using var host = Connect(fixture.Registry, fixture.Room, fixture.Host);
        using var client = Connect(fixture.Registry, fixture.Room, fixture.Client);
        fixture.Time.Advance(TimeSpan.FromSeconds(SignalingProtocol.MinimumRoomLifetimeSeconds));
        Assert.Equal(1, fixture.Registry.PruneExpired());
        Assert.Equal(0, fixture.Registry.ActiveRoomCount);
        Assert.False(host.TryRoute(NewSignal(fixture.Client.PeerId, 1), out var expired));
        Assert.Equal("room-expired", expired);
        await Assert.ThrowsAsync<ChannelClosedException>(async () =>
            _ = await client.ReadAsync().ConfigureAwait(false)).ConfigureAwait(false);
    }

    static Task WallClockCannotExpireRooms()
    {
        var fixture = CreateFixture();
        fixture.Time.AdjustUtc(TimeSpan.FromDays(30));
        Assert.Equal(0, fixture.Registry.PruneExpired());
        Assert.Equal(1, fixture.Registry.ActiveRoomCount);

        fixture.Time.AdjustUtc(TimeSpan.FromDays(-60));
        Assert.Equal(0, fixture.Registry.PruneExpired());
        fixture.Time.AdvanceMonotonic(TimeSpan.FromSeconds(SignalingProtocol.MinimumRoomLifetimeSeconds));
        Assert.Equal(1, fixture.Registry.PruneExpired());
        Assert.Equal(0, fixture.Registry.ActiveRoomCount);
        return Task.CompletedTask;
    }

    static async Task ReconnectPreservesReplayGuard()
    {
        var fixture = CreateFixture();
        using var client = Connect(fixture.Registry, fixture.Room, fixture.Client);
        using (var firstHost = Connect(fixture.Registry, fixture.Room, fixture.Host))
        {
            Assert.True(firstHost.TryRoute(NewSignal(fixture.Client.PeerId, 4), out _));
            _ = await ReadAsync(client).ConfigureAwait(false);
        }

        using var secondHost = Connect(fixture.Registry, fixture.Room, fixture.Host);
        Assert.False(secondHost.TryRoute(NewSignal(fixture.Client.PeerId, 4), out var replay));
        Assert.Equal("signal-replay", replay);
        Assert.True(secondHost.TryRoute(NewSignal(fixture.Client.PeerId, 5), out _));
    }

    static Task CapacityAndPeerListAreBounded()
    {
        var time = new ManualTimeProvider(new DateTimeOffset(2026, 10, 20, 10, 0, 0, TimeSpan.Zero));
        var registry = new SignalingRoomRegistry(new SignalingLimits(MaximumActiveRooms: 1), time);
        Assert.True(registry.TryCreateRoom(NewRoomRequest(), out _, out _));
        Assert.False(registry.TryCreateRoom(NewRoomRequest(), out _, out var capacity));
        Assert.Equal("service-capacity", capacity);
        Assert.False(registry.TryCreateRoom(
            new CreateRoomRequest(["str:same", "str:same"], 30),
            out _,
            out var duplicate));
        Assert.Equal("invalid-peer-list", duplicate);
        return Task.CompletedTask;
    }

    static Task IdentityGrammarIsBounded()
    {
        Assert.True(SignalingPeerIdentity.IsValid("str:pilot-one"));
        Assert.True(SignalingPeerIdentity.IsValid("gen:00aB"));
        Assert.False(SignalingPeerIdentity.IsValid("pilot-one"));
        Assert.False(SignalingPeerIdentity.IsValid("str:bad\nidentity"));
        Assert.False(SignalingPeerIdentity.IsValid("str:" + new string('a', 32)));
        Assert.True(SignalingPeerIdentity.IsValid("str:" + string.Concat(Enumerable.Repeat("🚁", 7))));
        Assert.False(SignalingPeerIdentity.IsValid("str:" + string.Concat(Enumerable.Repeat("🚁", 8))));
        Assert.False(SignalingPeerIdentity.IsValid("gen:xyz"));
        return Task.CompletedTask;
    }

}
