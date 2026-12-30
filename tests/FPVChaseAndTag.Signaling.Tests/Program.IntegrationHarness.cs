using System.Net;
using System.Net.Http.Json;
using System.Net.WebSockets;
using System.Text.Json;
using System.Threading.Channels;
using FPVChaseAndTag.Signaling;
using Microsoft.AspNetCore.Http;

partial class Program
{
    static DefaultHttpContext NewHttpContext(string remote, string local, bool isHttps)
    {
        var context = new DefaultHttpContext();
        context.Connection.RemoteIpAddress = IPAddress.Parse(remote);
        context.Connection.LocalIpAddress = IPAddress.Parse(local);
        context.Request.Scheme = isHttps ? "https" : "http";
        return context;
    }

    static async Task<int> RunIntegrationAsync(Uri baseUri)
    {
        try
        {
            using var http = new HttpClient { BaseAddress = baseUri, Timeout = TimeSpan.FromSeconds(5) };
            var health = await http.GetFromJsonAsync<SignalingHealth>("healthz", SignalingJson.Options)
                .ConfigureAwait(false);
            Assert.NotNull(health);
            Assert.Equal("ok", health!.Status);
            Assert.False(health.CarriesGameTraffic);
            Assert.True(health.RequiresEndToEndPeerAuthentication);

            var readiness = await http.GetFromJsonAsync<SignalingReadiness>("readyz", SignalingJson.Options)
                .ConfigureAwait(false);
            Assert.NotNull(readiness);
            Assert.Equal("ready", readiness!.Status);
            Assert.True(readiness.StorageReady);
            Assert.True(readiness.SecurityReady);

            using var createResponse = await http.PostAsJsonAsync("v1/rooms", NewRoomRequest(), SignalingJson.Options)
                .ConfigureAwait(false);
            Assert.Equal(HttpStatusCode.Created, createResponse.StatusCode);
            Assert.Equal("no-store", createResponse.Headers.CacheControl?.ToString());
            Assert.True(createResponse.Headers.Pragma.Any(value =>
                string.Equals(value.Name, "no-cache", StringComparison.OrdinalIgnoreCase)));
            Assert.True(createResponse.Headers.TryGetValues("Referrer-Policy", out var referrerPolicies) &&
                referrerPolicies.Single() == "no-referrer");
            Assert.True(createResponse.Headers.TryGetValues("X-Content-Type-Options", out var contentTypeOptions) &&
                contentTypeOptions.Single() == "nosniff");
            var room = await createResponse.Content.ReadFromJsonAsync<CreateRoomResponse>(SignalingJson.Options)
                .ConfigureAwait(false);
            Assert.NotNull(room);
            var hostCredential = room!.Credentials.Single(credential => credential.PeerId == "str:host-test");
            var clientCredential = room.Credentials.Single(credential => credential.PeerId == "str:client-test");

            using (var unauthorized = NewSocket("invalid-token"))
            {
                await Assert.ThrowsAsync<WebSocketException>(() =>
                    unauthorized.ConnectAsync(PeerUri(baseUri, room.RoomId, hostCredential.PeerId), CancellationToken.None))
                    .ConfigureAwait(false);
            }

            using var host = NewSocket(hostCredential.AccessToken);
            using var client = NewSocket(clientCredential.AccessToken);
            await host.ConnectAsync(PeerUri(baseUri, room.RoomId, hostCredential.PeerId), CancellationToken.None)
                .ConfigureAwait(false);
            await client.ConnectAsync(PeerUri(baseUri, room.RoomId, clientCredential.PeerId), CancellationToken.None)
                .ConfigureAwait(false);

            await SendAsync(host, NewSignal(clientCredential.PeerId, 1, Convert.ToBase64String([1, 2, 3])))
                .ConfigureAwait(false);
            var clientReceived = await ReceiveAsync<InboundSignal>(client).ConfigureAwait(false);
            Assert.Equal(hostCredential.PeerId, clientReceived.FromPeerId);
            Assert.Equal("AQID", clientReceived.PayloadBase64);

            await SendAsync(client, NewSignal(hostCredential.PeerId, 1, Convert.ToBase64String([4, 5, 6])))
                .ConfigureAwait(false);
            var hostReceived = await ReceiveAsync<InboundSignal>(host).ConfigureAwait(false);
            Assert.Equal(clientCredential.PeerId, hostReceived.FromPeerId);

            await SendAsync(host, NewSignal(clientCredential.PeerId, 1)).ConfigureAwait(false);
            var replay = await ReceiveAsync<SignalingError>(host).ConfigureAwait(false);
            Assert.Equal("error", replay.Type);
            Assert.Equal("signal-replay", replay.Code);

            await host.CloseAsync(WebSocketCloseStatus.NormalClosure, "test-reconnect", CancellationToken.None)
                .ConfigureAwait(false);
            using var reconnectedHost = NewSocket(hostCredential.AccessToken);
            await reconnectedHost.ConnectAsync(
                PeerUri(baseUri, room.RoomId, hostCredential.PeerId),
                CancellationToken.None).ConfigureAwait(false);
            await SendAsync(reconnectedHost, NewSignal(clientCredential.PeerId, 2)).ConfigureAwait(false);
            var afterReconnect = await ReceiveAsync<InboundSignal>(client).ConfigureAwait(false);
            Assert.Equal(2UL, afterReconnect.Sequence);

            await reconnectedHost.CloseAsync(WebSocketCloseStatus.NormalClosure, "done", CancellationToken.None)
                .ConfigureAwait(false);
            await client.CloseAsync(WebSocketCloseStatus.NormalClosure, "done", CancellationToken.None)
                .ConfigureAwait(false);
            Console.WriteLine("PASS signaling integration: authenticated bidirectional WebSocket rendezvous and reconnect between processes.");
            return 0;
        }
        catch (Exception exception)
        {
            Console.Error.WriteLine($"FAIL signaling integration: {exception.Message}");
            return 1;
        }
    }

    static SignalingFixture CreateFixture(SignalingLimits? limits = null)
    {
        var time = new ManualTimeProvider(new DateTimeOffset(2026, 10, 20, 10, 0, 0, TimeSpan.Zero));
        var registry = new SignalingRoomRegistry(limits, time);
        Assert.True(registry.TryCreateRoom(NewRoomRequest(), out var room, out var error), error);
        var host = room!.Credentials.Single(credential => credential.PeerId == "str:host-test");
        var client = room.Credentials.Single(credential => credential.PeerId == "str:client-test");
        return new(registry, time, room, host, client);
    }

    static CreateRoomRequest NewRoomRequest() => new(
        ["str:host-test", "str:client-test"],
        SignalingProtocol.MinimumRoomLifetimeSeconds);

    static SignalingPeerConnection Connect(
        SignalingRoomRegistry registry,
        CreateRoomResponse room,
        PeerCredential credential)
    {
        Assert.True(registry.TryConnect(
            room.RoomId,
            credential.PeerId,
            credential.AccessToken,
            out var connection,
            out var error), error);
        return connection!;
    }

    static OutboundSignal NewSignal(string target, ulong sequence, string? payload = null) => new(
        SignalingProtocol.CurrentVersion,
        target,
        sequence,
        payload ?? Convert.ToBase64String([42]));

    static async Task<InboundSignal> ReadAsync(SignalingPeerConnection connection)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(2));
        return await connection.ReadAsync(timeout.Token).ConfigureAwait(false);
    }

    static ClientWebSocket NewSocket(string accessToken)
    {
        var socket = new ClientWebSocket();
        socket.Options.SetRequestHeader("Authorization", $"Bearer {accessToken}");
        return socket;
    }

    static Uri PeerUri(Uri baseUri, string roomId, string peerId)
    {
        var builder = new UriBuilder(new Uri(baseUri, $"v1/rooms/{roomId}/peers/{Uri.EscapeDataString(peerId)}"))
        {
            Scheme = baseUri.Scheme == Uri.UriSchemeHttps ? "wss" : "ws",
        };
        return builder.Uri;
    }

    static async Task SendAsync(ClientWebSocket socket, OutboundSignal signal)
    {
        var bytes = JsonSerializer.SerializeToUtf8Bytes(signal, SignalingJson.Options);
        await socket.SendAsync(bytes, WebSocketMessageType.Text, true, CancellationToken.None)
            .ConfigureAwait(false);
    }

    static async Task<T> ReceiveAsync<T>(ClientWebSocket socket)
    {
        var buffer = new byte[SignalingProtocol.MaximumEnvelopeBytes];
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        var count = 0;
        ValueWebSocketReceiveResult result;
        do
        {
            result = await socket.ReceiveAsync(buffer.AsMemory(count), timeout.Token).ConfigureAwait(false);
            Assert.Equal(WebSocketMessageType.Text, result.MessageType);
            count += result.Count;
            Assert.True(count < buffer.Length || result.EndOfMessage, "Integration envelope exceeded its bound.");
        }
        while (!result.EndOfMessage);

        return JsonSerializer.Deserialize<T>(buffer.AsSpan(0, count), SignalingJson.Options)
            ?? throw new InvalidOperationException("The integration response was empty.");
    }

}
