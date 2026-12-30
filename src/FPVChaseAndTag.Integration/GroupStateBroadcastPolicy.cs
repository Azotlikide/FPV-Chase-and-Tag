using FPVChaseAndTag.Core.Gameplay;
using FPVChaseAndTag.Networking.Protocol;

namespace FPVChaseAndTag.Integration;

/// <summary>
/// One decision per group poll. A frame advances the state version even
/// when only timers have changed. Keep those updates off reliable control.
/// </summary>
internal sealed class GroupStateBroadcastPolicy
{
    private const long IntervalMicroseconds = 100_000;
    private MatchSnapshot? _lastSent;
    private long _lastSentAt;

    public ProtocolChannel? SelectChannel(MatchSnapshot snapshot, GameEvent? lastEvent, long hostNowMicroseconds)
    {
        if (_lastSent is { } previous && snapshot.StateVersion <= previous.StateVersion)
        {
            return null;
        }

        // A retained rematch clears the event history. Its new phase must
        // still follow the configuration on the ordered control channel.
        var reliable = _lastSent is null || snapshot.Phase != _lastSent.Phase ||
            snapshot.Rules != _lastSent.Rules || lastEvent?.StateVersion > _lastSent.StateVersion;
        if (!reliable && hostNowMicroseconds - _lastSentAt < IntervalMicroseconds)
        {
            return null;
        }

        _lastSent = snapshot;
        _lastSentAt = hostNowMicroseconds;
        return reliable ? ProtocolChannel.ReliableControl : ProtocolChannel.ExpiringState;
    }
}
