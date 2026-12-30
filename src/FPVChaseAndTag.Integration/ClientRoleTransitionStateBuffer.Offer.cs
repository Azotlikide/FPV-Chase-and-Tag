using FPVChaseAndTag.Core.Gameplay;
using FPVChaseAndTag.Networking.Protocol;

namespace FPVChaseAndTag.Integration;

internal sealed partial class ClientRoleTransitionStateBuffer
{
    public bool TryTakeDueBeforeNewer(
        StateUpdateMessage next,
        ClientRoleTransitionSynchronizer synchronizer,
        long estimatedHostNowMicroseconds,
        out StateUpdateMessage message)
    {
        ArgumentNullException.ThrowIfNull(next);
        ArgumentNullException.ThrowIfNull(synchronizer);
        message = null!;
        if (_pending is not { } pending ||
            synchronizer.ActiveSchedule is not { } active ||
            next.State.Phase != MatchPhase.Running ||
            next.State.StateVersion <= pending.State.StateVersion ||
            next.State.StateVersion <= active.PostCaptureState.StateVersion ||
            !IsCoherentCompletion(next.State, active) ||
            !synchronizer.IsResumeDue(estimatedHostNowMicroseconds))
        {
            return false;
        }

        _pending = null;
        message = pending;
        return true;
    }

    public ClientRoleTransitionStateOffer Offer(
        StateUpdateMessage message,
        ClientRoleTransitionSynchronizer synchronizer,
        long estimatedHostNowMicroseconds)
    {
        ArgumentNullException.ThrowIfNull(message);
        ArgumentNullException.ThrowIfNull(synchronizer);
        if (synchronizer.ActiveSchedule is not { } active)
        {
            return new(ClientRoleTransitionStateDisposition.ApplyNow, message);
        }

        var captureVersion = active.PostCaptureState.StateVersion;
        if (message.State.StateVersion < captureVersion)
        {
            return new(ClientRoleTransitionStateDisposition.ApplyNow, message);
        }
        if (message.State.StateVersion == captureVersion ||
            !IsCoherentCompletion(message.State, active))
        {
            return new(
                ClientRoleTransitionStateDisposition.Rejected,
                Error: "role-transition-state-incoherent");
        }

        // Finished cumulatively supersedes a pending resume and remains an
        // immediate terminal path even before the local resume deadline.
        if (message.State.Phase == MatchPhase.Finished)
        {
            _pending = null;
            return new(ClientRoleTransitionStateDisposition.ApplyNow, message);
        }

        if (_pending is { } pending)
        {
            var disposition = ClientRoleTransitionStateDisposition.Coalesced;
            if (pending.State.StateVersion == message.State.StateVersion)
            {
                if (!StrictlyEquals(pending, message))
                {
                    return new(
                        ClientRoleTransitionStateDisposition.Rejected,
                        Error: "role-transition-state-buffer-conflict");
                }
            }
            else if (PreferIncoming(pending, message))
            {
                _pending = message;
                pending = message;
                disposition = ClientRoleTransitionStateDisposition.Buffered;
            }

            if (synchronizer.IsResumeDue(estimatedHostNowMicroseconds))
            {
                _pending = null;
                return new(ClientRoleTransitionStateDisposition.ApplyNow, pending);
            }
            return new(disposition);
        }

        if (synchronizer.IsResumeDue(estimatedHostNowMicroseconds))
        {
            return new(ClientRoleTransitionStateDisposition.ApplyNow, message);
        }

        _pending = message;
        return new(ClientRoleTransitionStateDisposition.Buffered);
    }

    private static bool PreferIncoming(
        StateUpdateMessage pending,
        StateUpdateMessage incoming)
    {
        if (pending.RequiresAcknowledgement != incoming.RequiresAcknowledgement)
        {
            return incoming.RequiresAcknowledgement;
        }

        return incoming.State.StateVersion > pending.State.StateVersion;
    }
}
