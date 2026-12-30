using System.Security.Cryptography;

namespace FPVChaseAndTag.Networking.Security;

public sealed class InvitationAuthenticator(DirectInvitation invitation, DateTimeOffset createdAt) : IDisposable
{
    public const int MaximumFailedAttempts = 5;

    private string? _activeChallenge;
    private int _failedAttempts;
    private bool _consumed;
    private bool _revoked;

    public byte[] CreateChallenge(DateTimeOffset now)
    {
        EnsureUsable(now);
        var nonce = RandomNumberGenerator.GetBytes(32);
        _activeChallenge = Convert.ToHexString(nonce);
        return nonce;
    }

    public bool Verify(
        string participantId,
        ReadOnlySpan<byte> serverNonce,
        ReadOnlySpan<byte> clientNonce,
        ReadOnlySpan<byte> proof,
        DateTimeOffset now,
        out string error)
    {
        error = string.Empty;
        try
        {
            EnsureUsable(now);
            DirectInvitation.ValidateParticipantId(participantId);
        }
        catch (Exception exception) when (exception is InvalidOperationException or ArgumentException)
        {
            error = exception.Message;
            return false;
        }

        var challengeKey = Convert.ToHexString(serverNonce);
        if (serverNonce.Length != 32 || clientNonce.Length != 32 || proof.Length != 32 ||
            !string.Equals(_activeChallenge, challengeKey, StringComparison.Ordinal))
        {
            RegisterFailure();
            error = "invalid or replayed authentication challenge";
            return false;
        }

        _activeChallenge = null;

        var expected = invitation.CreateProof(participantId, serverNonce, clientNonce);
        var valid = CryptographicOperations.FixedTimeEquals(expected, proof);
        CryptographicOperations.ZeroMemory(expected);
        if (!valid)
        {
            RegisterFailure();
            error = "authentication proof rejected";
            return false;
        }

        _consumed = true;
        return true;
    }

    public void Revoke() => _revoked = true;

    public void Dispose() => invitation.Dispose();

    private void EnsureUsable(DateTimeOffset now)
    {
        if (_revoked || _failedAttempts >= MaximumFailedAttempts)
        {
            throw new InvalidOperationException("invitation revoked");
        }

        if (_consumed)
        {
            throw new InvalidOperationException("invitation already used");
        }

        if (now < createdAt - TimeSpan.FromMinutes(1) || invitation.IsExpired(now))
        {
            throw new InvalidOperationException("invitation expired");
        }
    }

    private void RegisterFailure()
    {
        _failedAttempts++;
        if (_failedAttempts >= MaximumFailedAttempts)
        {
            _revoked = true;
        }
    }
}
