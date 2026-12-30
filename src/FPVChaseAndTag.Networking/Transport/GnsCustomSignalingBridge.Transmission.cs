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
    private async Task SendLoopAsync(CancellationToken cancellationToken)
    {
        try
        {
            while (await _outbound.WaitToReadAsync(cancellationToken).ConfigureAwait(false))
            {
                while (true)
                {
                    var result = _outbound.TryRead(out var signal);
                    if (result == SignalingOutboundReadResult.Empty)
                    {
                        break;
                    }
                    if (result == SignalingOutboundReadResult.SequenceExhausted)
                    {
                        SetFailure("signaling-sequence-exhausted");
                        return;
                    }

                    var ownedSignal = signal!;
                    using (ownedSignal)
                    {
                        var envelope = new OutboundEnvelope(
                            ProtocolVersion,
                            ownedSignal.TargetPeerId,
                            ownedSignal.Sequence,
                            Convert.ToBase64String(ownedSignal.Payload));
                        var payload = JsonSerializer.SerializeToUtf8Bytes(envelope, s_json);
                        try
                        {
                            if (payload.Length > MaximumEnvelopeBytes)
                            {
                                SetFailure("signal-envelope-too-large");
                                return;
                            }

                            await _webSocket.SendAsync(
                                payload,
                                WebSocketMessageType.Text,
                                endOfMessage: true,
                                cancellationToken).ConfigureAwait(false);
                        }
                        finally
                        {
                            CryptographicOperations.ZeroMemory(payload);
                        }
                    }
                }
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
        }
        catch (WebSocketException)
        {
            SetFailure("signaling-send-failed");
        }
        finally
        {
            _outbound.Complete();
            _outbound.ClearPending();
        }
    }

    private bool TryQueue(string targetPeerId, nint message, int messageLength)
    {
        if (Volatile.Read(ref _disposed) != 0 ||
            !IsRemotePeerAllowed(targetPeerId) ||
            message == 0 || messageLength is <= 0 or > MaximumSignalBytes)
        {
            return false;
        }

        var bytes = new byte[messageLength];
        try
        {
            Marshal.Copy(message, bytes, 0, messageLength);
            if (_outbound.TryEnqueueOwned(targetPeerId, bytes))
            {
                return true;
            }
        }
        catch
        {
            CryptographicOperations.ZeroMemory(bytes);
            throw;
        }

        Interlocked.CompareExchange(ref _failureCode, "signaling-send-queue-full", null);
        return false;
    }

    private static bool SendSignal(nint context, uint connection, nint connectionInfo, nint message, int messageLength)
    {
        try
        {
            return context != 0 &&
                GCHandle.FromIntPtr(context).Target is SendContext send &&
                send.Bridge.TryQueue(send.TargetPeerId, message, messageLength);
        }
        catch
        {
            return false;
        }
    }

    private static void SendRejectionSignal(
        nint context,
        ref NetworkingIdentity peerIdentity,
        nint message,
        int messageLength)
    {
        try
        {
            if (context != 0 && GCHandle.FromIntPtr(context).Target is ReceiveContext receive &&
                string.Equals(peerIdentity.ToString(), receive.AuthenticatedSource, StringComparison.Ordinal))
            {
                receive.Bridge.TryQueue(receive.AuthenticatedSource, message, messageLength);
            }
        }
        catch
        {
        }
    }


}

internal enum SignalingOutboundReadResult
{
    Empty = 0,
    Success = 1,
    SequenceExhausted = 2,
}

internal sealed class SequencedSignalingOutbound : IDisposable
{
    private byte[] _payload;

    internal SequencedSignalingOutbound(string targetPeerId, ulong sequence, byte[] payload)
    {
        TargetPeerId = targetPeerId;
        Sequence = sequence;
        _payload = payload;
    }

    public string TargetPeerId { get; }
    public ulong Sequence { get; }
    public ReadOnlySpan<byte> Payload => _payload;

    public void Dispose()
    {
        CryptographicOperations.ZeroMemory(_payload);
        _payload = [];
    }
}

internal sealed class SequencedSignalingOutboundQueue
{
    private readonly Channel<PendingSignalingOutbound> _channel;
    private ulong _sequence;

    public SequencedSignalingOutboundQueue(int capacity)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(capacity, 1);

        _channel = Channel.CreateBounded<PendingSignalingOutbound>(
            new BoundedChannelOptions(capacity)
            {
                AllowSynchronousContinuations = false,
                // TryWrite must report saturation to the native signaling callback.
                // DropWrite can report success while silently discarding the
                // rendezvous signal, which makes a failed handshake ambiguous.
                FullMode = BoundedChannelFullMode.Wait,
                SingleReader = true,
                SingleWriter = false,
            });
    }

    public bool TryEnqueueOwned(string targetPeerId, byte[] payload)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(targetPeerId);
        ArgumentNullException.ThrowIfNull(payload);
        var pending = new PendingSignalingOutbound(targetPeerId, payload);
        if (_channel.Writer.TryWrite(pending))
        {
            return true;
        }

        pending.Dispose();
        return false;
    }

    public ValueTask<bool> WaitToReadAsync(CancellationToken cancellationToken) =>
        _channel.Reader.WaitToReadAsync(cancellationToken);

    public SignalingOutboundReadResult TryRead(out SequencedSignalingOutbound? signal)
    {
        signal = null;
        if (!_channel.Reader.TryRead(out var pending))
        {
            return SignalingOutboundReadResult.Empty;
        }
        if (_sequence >= GnsCustomSignalingBridge.MaximumSequence)
        {
            pending.Dispose();
            return SignalingOutboundReadResult.SequenceExhausted;
        }

        signal = pending.AttachSequence(++_sequence);
        return SignalingOutboundReadResult.Success;
    }

    public void Complete() => _channel.Writer.TryComplete();

    public void ClearPending()
    {
        while (_channel.Reader.TryRead(out var pending))
        {
            pending.Dispose();
        }
    }

    private sealed class PendingSignalingOutbound(string targetPeerId, byte[] payload) : IDisposable
    {
        private byte[] _payload = payload;

        public SequencedSignalingOutbound AttachSequence(ulong sequence)
        {
            var ownedPayload = _payload;
            _payload = [];
            return new SequencedSignalingOutbound(targetPeerId, sequence, ownedPayload);
        }

        public void Dispose()
        {
            CryptographicOperations.ZeroMemory(_payload);
            _payload = [];
        }
    }
}
