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
    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }

        _outbound.Complete();
        _shutdown.Cancel();
        if (_webSocket.State is WebSocketState.Open or WebSocketState.CloseReceived)
        {
            try
            {
                await _webSocket.CloseOutputAsync(
                    WebSocketCloseStatus.NormalClosure,
                    "shutdown",
                    CancellationToken.None).ConfigureAwait(false);
            }
            catch (WebSocketException)
            {
                // The peer may already have closed the signaling channel.
            }
        }

        var tasks = new[] { _sendTask, _receiveTask }.Where(task => task is not null).Cast<Task>().ToArray();
        if (tasks.Length != 0)
        {
            try
            {
                await Task.WhenAll(tasks).WaitAsync(TimeSpan.FromSeconds(2)).ConfigureAwait(false);
            }
            catch (Exception exception) when (exception is OperationCanceledException or TimeoutException or WebSocketException)
            {
                // Cancellation and a closed socket are normal during disposal.
            }
        }

        if (_sendTask is null || _sendTask.IsCompleted)
        {
            _outbound.ClearPending();
        }

        _webSocket.Dispose();
        _shutdown.Dispose();
    }

    private void SetFailure(string code) => Interlocked.CompareExchange(ref _failureCode, code, null);


}
