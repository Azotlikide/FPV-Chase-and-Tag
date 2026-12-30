using System.Security.Cryptography;
using System.Diagnostics;
using System.Threading.Channels;
using FPVChaseAndTag.Core.Gameplay;
using FPVChaseAndTag.Networking.Protocol;
using FPVChaseAndTag.Networking.Timing;
using FPVChaseAndTag.Networking.Transport;
using FPVChaseAndTag.Telemetry;

namespace FPVChaseAndTag.Integration;

public sealed partial class PrivateMatchHostSession
{
    private bool Send<T>(
        T message,
        bool reliable,
        ProtocolChannel? channel = null) where T : IProtocolMessage
    {
        var selectedChannel = channel ?? (message is TelemetryMessage
            ? ProtocolChannel.ExpiringTelemetry
            : ProtocolChannel.ReliableControl);
        var sequence = ++_sendSequence;
        var sent = _peer.TrySend(ProtocolCodec.Encode(message, sequence, selectedChannel), reliable);
        var sentAt = _peer.NowMicroseconds;
        _diagnostics?.RecordTransport(
            PrivateMatchDiagnosticDirection.Sent,
            T.MessageType,
            sequence,
            sentAt,
            sent);
        if (sent && message is StateUpdateMessage stateUpdate)
        {
            _diagnostics?.RecordAuthoritativeState(
                PrivateMatchDiagnosticDirection.Sent,
                sentAt,
                stateUpdate.State);
        }
        if (!sent && T.MessageType != ProtocolMessageType.DroneProfileUpdate)
        {
            throw new InvalidOperationException("transport-send-failed");
        }
        return sent;
    }

    internal static void RegisterProtocolViolation(ref int violations)
    {
        violations = checked(violations + 1);
        if (violations >= MaximumProtocolViolations)
        {
            throw new InvalidOperationException("protocol-violation-budget-exceeded");
        }
    }

    internal static bool IsAllowedForHostSession(ProtocolMessageType type, bool established) => established
        ? type is ProtocolMessageType.TimeSyncRequest or ProtocolMessageType.TimeSyncResult or
            ProtocolMessageType.ReadyUpdate or ProtocolMessageType.StartReadinessAcknowledgement or
            ProtocolMessageType.StartScheduleAcknowledgement or
            ProtocolMessageType.RoleTransitionScheduleAcknowledgement or
            ProtocolMessageType.RoleTransitionCommitAcknowledgement or ProtocolMessageType.Telemetry or
            ProtocolMessageType.DroneProfileUpdate or
            ProtocolMessageType.StateAcknowledgement or ProtocolMessageType.Goodbye
        : type is ProtocolMessageType.SecureJoinRequest or ProtocolMessageType.Goodbye;

    internal static bool IsAllowedForClientSession(
        ProtocolMessageType type,
        bool joinAccepted,
        bool established) => established
            ? type is ProtocolMessageType.MatchConfiguration or ProtocolMessageType.TimeSyncResponse or
                ProtocolMessageType.StartReadinessProbe or ProtocolMessageType.StartSchedule or
                ProtocolMessageType.StartScheduleCancellation or ProtocolMessageType.RoleTransitionSchedule or
                ProtocolMessageType.RoleTransitionCommit or ProtocolMessageType.RoleTransitionCancellation or
                ProtocolMessageType.DroneProfileUpdate or
                ProtocolMessageType.StateUpdate or
                ProtocolMessageType.Error or ProtocolMessageType.Goodbye
            : joinAccepted
                ? type is ProtocolMessageType.MatchConfiguration or ProtocolMessageType.Error or ProtocolMessageType.Goodbye
                : type is ProtocolMessageType.JoinAccepted or ProtocolMessageType.Error or ProtocolMessageType.Goodbye;

    private sealed class PendingStateDelivery(StateUpdateMessage message, long retryAtMicroseconds)
    {
        public StateUpdateMessage Message { get; } = message;

        public long RetryAtMicroseconds { get; set; } = retryAtMicroseconds;

        public int Attempts { get; set; } = 1;
    }


}
