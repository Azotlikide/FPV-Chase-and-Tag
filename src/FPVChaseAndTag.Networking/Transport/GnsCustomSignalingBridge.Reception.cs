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
    private async Task ReceiveLoopAsync(CancellationToken cancellationToken)
    {
        var buffer = ArrayPool<byte>.Shared.Rent(MaximumEnvelopeBytes);
        try
        {
            while (!cancellationToken.IsCancellationRequested && _webSocket.State == WebSocketState.Open)
            {
                var count = 0;
                ValueWebSocketReceiveResult result;
                do
                {
                    if (count == MaximumEnvelopeBytes)
                    {
                        SetFailure("signal-envelope-too-large");
                        return;
                    }

                    result = await _webSocket.ReceiveAsync(
                        buffer.AsMemory(count, MaximumEnvelopeBytes - count),
                        cancellationToken).ConfigureAwait(false);
                    if (result.MessageType == WebSocketMessageType.Close)
                    {
                        SetFailure(NormalizeCloseReason(_webSocket.CloseStatusDescription));
                        return;
                    }
                    if (result.MessageType != WebSocketMessageType.Text)
                    {
                        SetFailure("signaling-invalid-message-type");
                        return;
                    }
                    count += result.Count;
                }
                while (!result.EndOfMessage);

                var classification = ClassifyInboundPayload(buffer.AsMemory(0, count));
                if (classification.Kind == SignalingInboundPayloadKind.Error)
                {
                    SetFailure(classification.FailureCode ?? "signaling-request-rejected");
                    return;
                }
                if (classification.Kind != SignalingInboundPayloadKind.Signal)
                {
                    SetFailure("signaling-invalid-envelope");
                    return;
                }

                InboundEnvelope? envelope;
                try
                {
                    envelope = JsonSerializer.Deserialize<InboundEnvelope>(buffer.AsSpan(0, count), s_json);
                }
                catch (JsonException)
                {
                    SetFailure("signaling-invalid-envelope");
                    return;
                }

                if (envelope is null ||
                    !string.Equals(envelope.Type, "signal", StringComparison.Ordinal) ||
                    envelope.Version != ProtocolVersion ||
                    !IsRemotePeerAllowed(envelope.FromPeerId) ||
                    !TryDecodeSignal(envelope.PayloadBase64, out var signal))
                {
                    SetFailure("signaling-invalid-envelope");
                    return;
                }

                try
                {
                    if (!_receivedSequences.TryAccept(envelope.FromPeerId, envelope.Sequence))
                    {
                        SetFailure("signaling-invalid-envelope");
                        return;
                    }
                    if (!ReceiveNativeSignal(signal, envelope.FromPeerId))
                    {
                        SetFailure("native-signal-rejected");
                        return;
                    }
                }
                finally
                {
                    CryptographicOperations.ZeroMemory(signal);
                }
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
        }
        catch (WebSocketException)
        {
            SetFailure("signaling-receive-failed");
        }
        finally
        {
            CryptographicOperations.ZeroMemory(buffer);
            ArrayPool<byte>.Shared.Return(buffer);
        }
    }

    private bool ReceiveNativeSignal(byte[] signal, string authenticatedSource)
    {
        var context = new ReceiveContext(this, authenticatedSource);
        var handle = GCHandle.Alloc(context, GCHandleType.Normal);
        var signalHandle = GCHandle.Alloc(signal, GCHandleType.Pinned);
        try
        {
            return ReceivedP2PCustomSignal2(
                _sockets.NativeHandle,
                signalHandle.AddrOfPinnedObject(),
                signal.Length,
                GCHandle.ToIntPtr(handle),
                s_onConnectRequest,
                s_sendRejection);
        }
        finally
        {
            signalHandle.Free();
            handle.Free();
        }
    }

    private static bool TryDecodeSignal(string? encoded, out byte[] signal)
    {
        signal = [];
        if (string.IsNullOrEmpty(encoded) || encoded.Length > ((MaximumSignalBytes + 2) / 3 * 4))
        {
            return false;
        }
        try
        {
            signal = Convert.FromBase64String(encoded);
            return signal.Length is > 0 and <= MaximumSignalBytes;
        }
        catch (FormatException)
        {
            return false;
        }
    }


}
