using System.Security.Cryptography;
using System.Diagnostics;
using System.Threading.Channels;
using FPVChaseAndTag.Core.Gameplay;
using FPVChaseAndTag.Networking.Protocol;
using FPVChaseAndTag.Networking.Timing;
using FPVChaseAndTag.Networking.Transport;
using FPVChaseAndTag.Telemetry;

namespace FPVChaseAndTag.Integration;

public static partial class PrivateMatchClientSession
{
    private static bool Send<T>(
        GnsAssistedPeer peer,
        T message,
        ref ulong sequence,
        bool reliable,
        PrivateMatchDiagnosticTrace? diagnostics)
        where T : IProtocolMessage
    {
        var channel = message is TelemetryMessage ? ProtocolChannel.ExpiringTelemetry : ProtocolChannel.ReliableControl;
        var nextSequence = ++sequence;
        var sent = peer.TrySend(ProtocolCodec.Encode(message, nextSequence, channel), reliable);
        diagnostics?.RecordTransport(
            PrivateMatchDiagnosticDirection.Sent,
            T.MessageType,
            nextSequence,
            peer.NowMicroseconds,
            sent);
        if (!sent && T.MessageType != ProtocolMessageType.DroneProfileUpdate)
        {
            throw new InvalidOperationException("transport-send-failed");
        }
        return sent;
    }

    private static bool HasPassed(PrivateMatchMeasurements measurements) =>
        measurements.RealTelemetryObserved && measurements.SameMapObserved &&
        measurements.LocalTelemetrySamples > 0 && measurements.ClockSamples >= RequiredClockSamples &&
        measurements.AuthoritativeStates > 0 && measurements.Captures > 0;
}
