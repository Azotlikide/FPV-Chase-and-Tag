namespace FPVChaseAndTag.Networking.Protocol;

public enum ProtocolSequenceDecision
{
    Reject,
    Accept,
    DropLateTelemetry,
}

public sealed class ProtocolSequenceGuard
{
    private ulong _lastControlSequence;
    private ulong _lastTelemetrySequence;
    private ulong _lastStateSequence;
    private ulong _seenTelemetry;

    public bool TryAccept(ProtocolChannel channel, ulong sequence) =>
        CheckAndAdvance(channel, sequence) == ProtocolSequenceDecision.Accept;

    public ProtocolSequenceDecision CheckAndAdvance(ProtocolChannel channel, ulong sequence)
    {
        if (sequence == 0)
        {
            return ProtocolSequenceDecision.Reject;
        }

        return channel switch
        {
            ProtocolChannel.ReliableControl => TryAdvance(ref _lastControlSequence, sequence),
            ProtocolChannel.ExpiringTelemetry => CheckTelemetry(sequence),
            ProtocolChannel.ExpiringState => TryAdvance(ref _lastStateSequence, sequence),
            _ => throw new ArgumentOutOfRangeException(nameof(channel)),
        };
    }

    private ProtocolSequenceDecision CheckTelemetry(ulong sequence)
    {
        // Bit zero represents the high-water mark. The window distinguishes
        // a first late arrival from a replay, never authorizing either one.
        if (sequence > _lastTelemetrySequence)
        {
            var advance = sequence - _lastTelemetrySequence;
            _seenTelemetry = advance >= 64 ? 1UL : (_seenTelemetry << (int)advance) | 1UL;
            _lastTelemetrySequence = sequence;
            return ProtocolSequenceDecision.Accept;
        }

        var age = _lastTelemetrySequence - sequence;
        if (age >= 64 || (_seenTelemetry & (1UL << (int)age)) != 0)
        {
            return ProtocolSequenceDecision.Reject;
        }
        _seenTelemetry |= 1UL << (int)age;
        return ProtocolSequenceDecision.DropLateTelemetry;
    }

    private static ProtocolSequenceDecision TryAdvance(ref ulong last, ulong sequence)
    {
        if (sequence <= last)
        {
            return ProtocolSequenceDecision.Reject;
        }

        last = sequence;
        return ProtocolSequenceDecision.Accept;
    }
}
