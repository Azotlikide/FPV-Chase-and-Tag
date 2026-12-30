using FPVChaseAndTag.Networking.Protocol;

namespace FPVChaseAndTag.Integration;

internal sealed class SecureJoinGate(string expectedSessionId, string expectedMatchId)
{
    private SecureJoinRequestMessage? _pending;

    public void Queue(SecureJoinRequestMessage join)
    {
        ArgumentNullException.ThrowIfNull(join);
        if (!string.Equals(join.SessionId, expectedSessionId, StringComparison.Ordinal))
        {
            throw new InvalidOperationException("secure-join-session-mismatch");
        }
        if (!string.Equals(join.MatchId, expectedMatchId, StringComparison.Ordinal))
        {
            throw new InvalidOperationException("secure-join-match-mismatch");
        }
        if (!string.Equals(join.ParticipantId, PrivateMatchOptions.ClientParticipantId, StringComparison.Ordinal))
        {
            throw new InvalidOperationException("secure-join-participant-mismatch");
        }

        if (_pending is not null && _pending != join)
        {
            throw new InvalidOperationException("secure-join-conflict");
        }
        _pending ??= join;
    }

    public bool TryTake(bool securityVerified, out SecureJoinRequestMessage join)
    {
        if (!securityVerified || _pending is null)
        {
            join = null!;
            return false;
        }

        join = _pending;
        _pending = null;
        return true;
    }
}
