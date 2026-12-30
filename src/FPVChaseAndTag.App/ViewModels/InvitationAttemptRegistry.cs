using System.Security.Cryptography;
using System.Text;

namespace FPVChaseAndTag.App.ViewModels;

/// <summary>
/// Keeps only bounded, one-way fingerprints of invitations attempted during
/// this application run. Assisted signaling replay state survives a socket
/// reconnect, so retrying the same invitation cannot be presented as safe.
/// </summary>
internal sealed class InvitationAttemptRegistry
{
    internal const int MaximumRememberedAttempts = 16;

    private readonly Queue<string> _insertionOrder = [];
    private readonly HashSet<string> _fingerprints = new(StringComparer.Ordinal);

    internal int Count => _fingerprints.Count;

    internal bool TryRegister(string invitation)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(invitation);
        var invitationBytes = Encoding.UTF8.GetBytes(invitation);
        string fingerprint;
        try
        {
            fingerprint = Convert.ToHexString(SHA256.HashData(invitationBytes));
        }
        finally
        {
            CryptographicOperations.ZeroMemory(invitationBytes);
        }

        if (!_fingerprints.Add(fingerprint))
        {
            return false;
        }

        _insertionOrder.Enqueue(fingerprint);
        while (_insertionOrder.Count > MaximumRememberedAttempts)
        {
            _fingerprints.Remove(_insertionOrder.Dequeue());
        }
        return true;
    }

    internal void Clear()
    {
        _insertionOrder.Clear();
        _fingerprints.Clear();
    }
}
