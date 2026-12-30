using System.Net;
using System.Net.Http.Json;
using System.Net.WebSockets;
using System.Text.Json;
using System.Threading.Channels;
using FPVChaseAndTag.Signaling;
using Microsoft.AspNetCore.Http;

partial class Program
{
    static Task CredentialsAuthenticateAssignedPeer()
    {
        var fixture = CreateFixture();
        Assert.False(fixture.Registry.TryConnect(
            fixture.Room.RoomId,
            fixture.Host.PeerId,
            fixture.Client.AccessToken,
            out _,
            out var wrongPeerError));
        Assert.Equal("unauthorized", wrongPeerError);
        Assert.False(fixture.Registry.TryConnect(
            fixture.Room.RoomId,
            fixture.Host.PeerId,
            "not-a-token",
            out _,
            out var malformedError));
        Assert.Equal("unauthorized", malformedError);
        using var host = Connect(fixture.Registry, fixture.Room, fixture.Host);
        Assert.Equal(fixture.Host.PeerId, host.PeerId);
        return Task.CompletedTask;
    }

    static Task CredentialsRequireExactLength()
    {
        var fixture = CreateFixture();
        var tooShort = Convert.ToBase64String(new byte[SignalingProtocol.AccessTokenBytes - 1])
            .TrimEnd('=').Replace('+', '-').Replace('/', '_');
        var tooLong = Convert.ToBase64String(new byte[SignalingProtocol.AccessTokenBytes + 1])
            .TrimEnd('=').Replace('+', '-').Replace('/', '_');
        Assert.False(fixture.Registry.TryConnect(
            fixture.Room.RoomId, fixture.Host.PeerId, tooShort, out _, out var shortError));
        Assert.Equal("unauthorized", shortError);
        Assert.False(fixture.Registry.TryConnect(
            fixture.Room.RoomId, fixture.Host.PeerId, tooLong, out _, out var longError));
        Assert.Equal("unauthorized", longError);
        return Task.CompletedTask;
    }

    static async Task OpaqueSignalIsRouted()
    {
        var fixture = CreateFixture();
        using var host = Connect(fixture.Registry, fixture.Room, fixture.Host);
        using var client = Connect(fixture.Registry, fixture.Room, fixture.Client);
        var payload = Convert.ToBase64String([0, 255, 1, 254, 2, 253]);
        Assert.True(host.TryRoute(NewSignal(fixture.Client.PeerId, 1, payload), out var error), error);
        var received = await ReadAsync(client).ConfigureAwait(false);
        Assert.Equal("signal", received.Type);
        Assert.Equal(fixture.Host.PeerId, received.FromPeerId);
        Assert.Equal(1UL, received.Sequence);
        Assert.Equal(payload, received.PayloadBase64);
    }

    static async Task ReplayAndOutOfOrderAreRejected()
    {
        var fixture = CreateFixture();
        using var host = Connect(fixture.Registry, fixture.Room, fixture.Host);
        using var client = Connect(fixture.Registry, fixture.Room, fixture.Client);
        Assert.True(host.TryRoute(NewSignal(fixture.Client.PeerId, 2), out _));
        _ = await ReadAsync(client).ConfigureAwait(false);
        Assert.False(host.TryRoute(NewSignal(fixture.Client.PeerId, 2), out var duplicate));
        Assert.Equal("signal-replay", duplicate);
        Assert.False(host.TryRoute(NewSignal(fixture.Client.PeerId, 1), out var older));
        Assert.Equal("signal-replay", older);
    }

    static Task UnknownAndSelfTargetsAreRejected()
    {
        var fixture = CreateFixture();
        using var host = Connect(fixture.Registry, fixture.Room, fixture.Host);
        Assert.False(host.TryRoute(NewSignal("str:not-in-room", 1), out var unknown));
        Assert.Equal("target-not-authorized", unknown);
        Assert.False(host.TryRoute(NewSignal(fixture.Host.PeerId, 1), out var self));
        Assert.Equal("target-not-authorized", self);
        return Task.CompletedTask;
    }

    static Task InvalidPayloadsAreRejected()
    {
        var fixture = CreateFixture();
        using var host = Connect(fixture.Registry, fixture.Room, fixture.Host);
        using var client = Connect(fixture.Registry, fixture.Room, fixture.Client);
        Assert.False(host.TryRoute(NewSignal(fixture.Client.PeerId, 1, string.Empty), out var empty));
        Assert.Equal("invalid-signal", empty);
        var oversized = Convert.ToBase64String(new byte[SignalingProtocol.MaximumSignalBytes + 1]);
        Assert.False(host.TryRoute(NewSignal(fixture.Client.PeerId, 1, oversized), out var tooLarge));
        Assert.Equal("invalid-signal", tooLarge);
        return Task.CompletedTask;
    }

    static async Task RateIsBounded()
    {
        var limits = new SignalingLimits(SignalsPerWindow: 2, RateWindow: TimeSpan.FromSeconds(10));
        var fixture = CreateFixture(limits);
        using var host = Connect(fixture.Registry, fixture.Room, fixture.Host);
        using var client = Connect(fixture.Registry, fixture.Room, fixture.Client);
        Assert.True(host.TryRoute(NewSignal(fixture.Client.PeerId, 1), out _));
        Assert.True(host.TryRoute(NewSignal(fixture.Client.PeerId, 2), out _));
        Assert.False(host.TryRoute(NewSignal(fixture.Client.PeerId, 3), out var limited));
        Assert.Equal("rate-limited", limited);
        _ = await ReadAsync(client).ConfigureAwait(false);
        _ = await ReadAsync(client).ConfigureAwait(false);
        fixture.Time.Advance(TimeSpan.FromSeconds(10));
        Assert.True(host.TryRoute(NewSignal(fixture.Client.PeerId, 3), out var resetError), resetError);
    }

    static Task InvalidFramesConsumeQuota()
    {
        var fixture = CreateFixture(new SignalingLimits(SignalsPerWindow: 2));
        using var host = Connect(fixture.Registry, fixture.Room, fixture.Host);
        using var client = Connect(fixture.Registry, fixture.Room, fixture.Client);
        Assert.False(host.TryRoute(NewSignal(fixture.Client.PeerId, 1, string.Empty), out var first));
        Assert.Equal("invalid-signal", first);
        Assert.False(host.TryRoute(NewSignal(fixture.Client.PeerId, 2, "%%%"), out var second));
        Assert.Equal("invalid-signal", second);
        Assert.False(host.TryRoute(NewSignal(fixture.Client.PeerId, 3), out var limited));
        Assert.Equal("rate-limited", limited);
        return Task.CompletedTask;
    }

    static async Task SequenceRangeIsPortable()
    {
        var fixture = CreateFixture();
        using var host = Connect(fixture.Registry, fixture.Room, fixture.Host);
        using var client = Connect(fixture.Registry, fixture.Room, fixture.Client);
        Assert.True(host.TryRoute(NewSignal(fixture.Client.PeerId, SignalingProtocol.MaximumSequence), out var accepted), accepted);
        var delivered = await ReadAsync(client).ConfigureAwait(false);
        Assert.Equal(SignalingProtocol.MaximumSequence, delivered.Sequence);
        Assert.False(host.TryRoute(NewSignal(fixture.Client.PeerId, SignalingProtocol.MaximumSequence + 1), out var rejected));
        Assert.Equal("invalid-signal", rejected);
    }

    static Task SharedCompatibilityVectorIsExact()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "fixtures", "signaling-v1-compatibility.json");
        var vector = JsonSerializer.Deserialize<SignalingCompatibilityVector>(
            File.ReadAllText(path),
            SignalingJson.Options) ?? throw new InvalidOperationException("The signaling compatibility vector is empty.");

        Assert.Equal(SignalingProtocol.CurrentVersion, vector.ProtocolVersion);
        Assert.Equal(SignalingProtocol.AccessTokenBytes, vector.AccessTokenBytes);
        Assert.Equal(SignalingProtocol.MaximumSignalBytes, vector.MaximumSignalBytes);
        Assert.Equal(SignalingProtocol.MaximumEnvelopeBytes, vector.MaximumEnvelopeBytes);
        Assert.Equal(SignalingProtocol.MaximumSequence, vector.MaximumSafeSequence);
        var paddedToken = vector.AccessTokenBase64Url.Replace('-', '+').Replace('_', '/') + "=";
        Assert.Equal(SignalingProtocol.AccessTokenBytes, Convert.FromBase64String(paddedToken).Length);
        Assert.True(SignalingPeerIdentity.IsValid(vector.HostPeerId));
        Assert.True(SignalingPeerIdentity.IsValid(vector.ClientPeerId));
        Assert.True(SignalingPeerIdentity.IsValid(vector.ValidUtf8PeerId));
        Assert.False(SignalingPeerIdentity.IsValid(vector.InvalidUtf8PeerId));

        var outbound = JsonSerializer.Deserialize<OutboundSignal>(vector.OutboundWire, SignalingJson.Options);
        Assert.NotNull(outbound);
        Assert.Equal(vector.OutboundWire, JsonSerializer.Serialize(outbound, SignalingJson.Options));
        var inbound = new InboundSignal(
            "signal",
            vector.ProtocolVersion,
            vector.HostPeerId,
            vector.MaximumSafeSequence,
            vector.PayloadBase64);
        Assert.Equal(vector.InboundWire, JsonSerializer.Serialize(inbound, SignalingJson.Options));

        var fixture = CreateFixture();
        using var host = Connect(fixture.Registry, fixture.Room, fixture.Host);
        using var client = Connect(fixture.Registry, fixture.Room, fixture.Client);
        foreach (var invalidSequence in vector.InvalidSequences)
        {
            Assert.False(host.TryRoute(
                NewSignal(fixture.Client.PeerId, invalidSequence),
                out var error));
            Assert.Equal("invalid-signal", error);
        }
        return Task.CompletedTask;
    }

}
