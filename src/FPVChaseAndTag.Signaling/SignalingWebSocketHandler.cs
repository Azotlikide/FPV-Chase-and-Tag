using System.Buffers;
using System.Net.WebSockets;
using System.Security.Cryptography;
using System.Text.Json;

namespace FPVChaseAndTag.Signaling;

public static class SignalingWebSocketHandler
{
    public static async Task HandleAsync(
        HttpContext context,
        SignalingRoomRegistry registry,
        string roomId,
        string peerId)
    {
        if (!context.WebSockets.IsWebSocketRequest)
        {
            context.Response.StatusCode = StatusCodes.Status400BadRequest;
            return;
        }

        var authorization = context.Request.Headers.Authorization.ToString();
        const string bearerPrefix = "Bearer ";
        var connectionError = "unauthorized";
        SignalingPeerConnection? peer = null;
        if (!authorization.StartsWith(bearerPrefix, StringComparison.Ordinal) ||
            !registry.TryConnect(
                roomId,
                peerId,
                authorization[bearerPrefix.Length..],
                out peer,
                out connectionError))
        {
            context.Response.Headers.WWWAuthenticate = "Bearer";
            context.Response.Headers["X-FPVCT-Error"] = SafeError(connectionError);
            context.Response.StatusCode = StatusCodes.Status401Unauthorized;
            return;
        }

        var authenticatedPeer = peer!;
        using (authenticatedPeer)
        using (var socket = await context.WebSockets.AcceptWebSocketAsync().ConfigureAwait(false))
        using (var sendLock = new SemaphoreSlim(1, 1))
        using (var cancellation = CancellationTokenSource.CreateLinkedTokenSource(context.RequestAborted))
        {
            var sendTask = SendQueuedAsync(socket, authenticatedPeer, sendLock, cancellation.Token);
            var receiveTask = ReceiveAsync(socket, authenticatedPeer, sendLock, cancellation.Token);
            try
            {
                var completed = await Task.WhenAny(receiveTask, sendTask).ConfigureAwait(false);
                await completed.ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
            {
                // Request or coordinated WebSocket shutdown.
            }
            catch (WebSocketException)
            {
                // A peer process or network path may disappear without a close
                // handshake. This is a normal transport disconnect, not a server
                // fault, and no peer-provided detail is logged.
            }
            catch (TimeoutException)
            {
                await CloseBestEffortAsync(
                    socket,
                    WebSocketCloseStatus.PolicyViolation,
                    "slow-consumer").ConfigureAwait(false);
            }
            catch
            {
                // The signaling loop is an untrusted-input boundary. Convert an
                // unexpected failure into one stable close code and never leak
                // exception text or peer-controlled values.
                await CloseBestEffortAsync(
                    socket,
                    WebSocketCloseStatus.InternalServerError,
                    "connection-failure").ConfigureAwait(false);
            }
            finally
            {
                cancellation.Cancel();
                await ObserveShutdownAsync(receiveTask).ConfigureAwait(false);
                await ObserveShutdownAsync(sendTask).ConfigureAwait(false);
            }
        }
    }

    private static async Task ReceiveAsync(
        WebSocket socket,
        SignalingPeerConnection peer,
        SemaphoreSlim sendLock,
        CancellationToken cancellationToken)
    {
        var buffer = ArrayPool<byte>.Shared.Rent(SignalingProtocol.MaximumEnvelopeBytes);
        try
        {
            while (!cancellationToken.IsCancellationRequested && socket.State == WebSocketState.Open)
            {
                var count = 0;
                ValueWebSocketReceiveResult result;
                do
                {
                    if (count == SignalingProtocol.MaximumEnvelopeBytes)
                    {
                        await socket.CloseAsync(
                            WebSocketCloseStatus.MessageTooBig,
                            "signal-too-large",
                            cancellationToken).ConfigureAwait(false);
                        return;
                    }

                    result = await socket.ReceiveAsync(
                        buffer.AsMemory(count, SignalingProtocol.MaximumEnvelopeBytes - count),
                        cancellationToken).ConfigureAwait(false);
                    if (result.MessageType == WebSocketMessageType.Close)
                    {
                        await socket.CloseOutputAsync(
                            WebSocketCloseStatus.NormalClosure,
                            "closed",
                            CancellationToken.None).ConfigureAwait(false);
                        return;
                    }

                    if (result.MessageType != WebSocketMessageType.Text)
                    {
                        await socket.CloseAsync(
                            WebSocketCloseStatus.InvalidMessageType,
                            "text-required",
                            cancellationToken).ConfigureAwait(false);
                        return;
                    }

                    count += result.Count;
                }
                while (!result.EndOfMessage);

                if (!peer.TryConsumeInboundFrame(out var budgetError))
                {
                    await SendAsync(
                        socket,
                        new SignalingError("error", SignalingProtocol.CurrentVersion, SafeError(budgetError)),
                        sendLock,
                        cancellationToken).ConfigureAwait(false);
                    await CloseBestEffortAsync(
                        socket,
                        WebSocketCloseStatus.PolicyViolation,
                        SafeError(budgetError)).ConfigureAwait(false);
                    return;
                }

                OutboundSignal? signal;
                try
                {
                    signal = JsonSerializer.Deserialize<OutboundSignal>(
                        buffer.AsSpan(0, count),
                        SignalingJson.Options);
                }
                catch (JsonException)
                {
                    await socket.CloseAsync(
                        WebSocketCloseStatus.InvalidPayloadData,
                        "invalid-envelope",
                        cancellationToken).ConfigureAwait(false);
                    return;
                }

                if (signal is null)
                {
                    await socket.CloseAsync(
                        WebSocketCloseStatus.InvalidPayloadData,
                        "invalid-envelope",
                        cancellationToken).ConfigureAwait(false);
                    return;
                }

                if (!peer.TryRoutePrecharged(signal, out var error))
                {
                    await SendAsync(
                        socket,
                        new SignalingError("error", SignalingProtocol.CurrentVersion, SafeError(error)),
                        sendLock,
                        cancellationToken).ConfigureAwait(false);
                }
            }
        }
        finally
        {
            CryptographicOperations.ZeroMemory(buffer);
            ArrayPool<byte>.Shared.Return(buffer);
        }
    }

    private static async Task SendQueuedAsync(
        WebSocket socket,
        SignalingPeerConnection peer,
        SemaphoreSlim sendLock,
        CancellationToken cancellationToken)
    {
        // The registry queue is bounded to 64 envelopes by default, which caps
        // queued serialized data at MaximumOutboundQueuedBytes. A send that
        // cannot drain within OutboundSendTimeout terminates this socket.
        await foreach (var signal in peer.ReadAllAsync(cancellationToken).ConfigureAwait(false))
        {
            await SendAsync(socket, signal, sendLock, cancellationToken).ConfigureAwait(false);
        }
    }

    private static async Task SendAsync<T>(
        WebSocket socket,
        T message,
        SemaphoreSlim sendLock,
        CancellationToken cancellationToken)
    {
        var payload = JsonSerializer.SerializeToUtf8Bytes(message, SignalingJson.Options);
        if (payload.Length > SignalingProtocol.MaximumEnvelopeBytes)
        {
            throw new InvalidOperationException("Serialized signaling envelope exceeds its bound.");
        }

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(SignalingProtocol.OutboundSendTimeout);
        var lockTaken = false;
        try
        {
            try
            {
                await sendLock.WaitAsync(timeout.Token).ConfigureAwait(false);
                lockTaken = true;
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                throw new TimeoutException("The signaling consumer did not drain within its bounded deadline.");
            }

            if (socket.State == WebSocketState.Open)
            {
                try
                {
                    await socket.SendAsync(
                        payload,
                        WebSocketMessageType.Text,
                        endOfMessage: true,
                        timeout.Token).ConfigureAwait(false);
                }
                catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
                {
                    throw new TimeoutException("The signaling consumer did not drain within its bounded deadline.");
                }
            }
        }
        finally
        {
            CryptographicOperations.ZeroMemory(payload);
            if (lockTaken)
            {
                sendLock.Release();
            }
        }
    }

    private static async Task ObserveShutdownAsync(Task task)
    {
        try
        {
            await task.ConfigureAwait(false);
        }
        catch
        {
            // The primary loop already converted the first failure into a
            // bounded close. The sibling task must still be observed.
        }
    }

    private static async Task CloseBestEffortAsync(
        WebSocket socket,
        WebSocketCloseStatus status,
        string reason)
    {
        if (socket.State is not (WebSocketState.Open or WebSocketState.CloseReceived))
        {
            return;
        }

        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(2));
        try
        {
            await socket.CloseOutputAsync(status, reason, timeout.Token).ConfigureAwait(false);
        }
        catch
        {
            // The transport is already gone or did not accept the bounded close.
        }
    }

    private static string SafeError(string? error) => error switch
    {
        "connection-stale" or
        "invalid-signal" or
        "peer-already-connected" or
        "rate-limited" or
        "room-expired" or
        "room-unavailable" or
        "signal-replay" or
        "slow-consumer" or
        "target-backpressure" or
        "target-not-authorized" or
        "target-unavailable" or
        "unauthorized" => error,
        _ => "request-rejected",
    };
}
