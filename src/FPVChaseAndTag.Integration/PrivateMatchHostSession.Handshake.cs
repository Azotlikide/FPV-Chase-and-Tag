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
    public static Task<PrivateMatchHostSession> CreateAsync(
        Uri signalingEndpoint,
        string hostDisplayName,
        ChaseAndTagRules rules,
        string initialHunterId = PrivateMatchOptions.HostParticipantId,
        AssistedTransportOptions? transportOptions = null,
        bool allowInsecureLoopback = false,
        IProgress<PrivateMatchProgress>? progress = null,
        PrivateMatchDiagnosticTrace? diagnostics = null,
        string? hostAvatarBase64 = null,
        CancellationToken cancellationToken = default) =>
        CreateCoreAsync(
            signalingEndpoint,
            creationKey: null,
            hostDisplayName,
            rules,
            initialHunterId,
            transportOptions,
            allowInsecureLoopback,
            progress,
            diagnostics,
            hostAvatarBase64,
            cancellationToken);

    public static async Task<PrivateMatchHostSession> CreateAsync(
        Uri signalingEndpoint,
        string creationKey,
        string hostDisplayName,
        ChaseAndTagRules rules,
        string initialHunterId = PrivateMatchOptions.HostParticipantId,
        AssistedTransportOptions? transportOptions = null,
        bool allowInsecureLoopback = false,
        IProgress<PrivateMatchProgress>? progress = null,
        PrivateMatchDiagnosticTrace? diagnostics = null,
        string? hostAvatarBase64 = null,
        CancellationToken cancellationToken = default) =>
        await CreateCoreAsync(
            signalingEndpoint,
            creationKey,
            hostDisplayName,
            rules,
            initialHunterId,
            transportOptions,
            allowInsecureLoopback,
            progress,
            diagnostics,
            hostAvatarBase64,
            cancellationToken).ConfigureAwait(false);

    private static async Task<PrivateMatchHostSession> CreateCoreAsync(
        Uri signalingEndpoint,
        string? creationKey,
        string hostDisplayName,
        ChaseAndTagRules rules,
        string initialHunterId,
        AssistedTransportOptions? transportOptions,
        bool allowInsecureLoopback,
        IProgress<PrivateMatchProgress>? progress,
        PrivateMatchDiagnosticTrace? diagnostics,
        string? hostAvatarBase64,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(signalingEndpoint);
        ArgumentException.ThrowIfNullOrWhiteSpace(hostDisplayName);
        if (!AvatarPayload.IsValidOptional(hostAvatarBase64))
        {
            throw new ArgumentException("The host avatar payload is invalid.", nameof(hostAvatarBase64));
        }
        ArgumentNullException.ThrowIfNull(rules);
        rules.Validate();
        transportOptions ??= AssistedTransportOptions.InternetDirectOnly;
        transportOptions.Validate();
        progress?.Report(new PrivateMatchProgress("room", "creating-secure-room"));
        var peer = creationKey is null
            ? await GnsAssistedPeer.CreateHostAsync(
                signalingEndpoint,
                TimeSpan.FromMinutes(30),
                allowInsecureLoopback,
                transportOptions,
                cancellationToken).ConfigureAwait(false)
            : await GnsAssistedPeer.CreateHostAsync(
                signalingEndpoint,
                creationKey,
                TimeSpan.FromMinutes(30),
                allowInsecureLoopback,
                transportOptions,
                cancellationToken).ConfigureAwait(false);
        try
        {
            var sessionId = Convert.ToHexString(RandomNumberGenerator.GetBytes(16)).ToLowerInvariant();
            var matchId = "match-" + Convert.ToHexString(RandomNumberGenerator.GetBytes(8)).ToLowerInvariant();
            diagnostics?.SetSessionContext("host", sessionId, matchId);
            var invitation = peer.Invitation ?? throw new InvalidOperationException("invitation-missing");
            var code = PrivateMatchInvitationCode.Create(sessionId, matchId, invitation, transportOptions);
            var link = PrivateMatchInvitationCode.CreateShareLink(code, signalingEndpoint);
            progress?.Report(new PrivateMatchProgress("room", "invitation-ready"));
            return new PrivateMatchHostSession(
                peer,
                sessionId,
                matchId,
                hostDisplayName,
                hostAvatarBase64,
                rules,
                initialHunterId,
                code,
                link,
                invitation.ExpiresAt,
                progress,
                diagnostics);
        }
        catch
        {
            await peer.DisposeAsync().ConfigureAwait(false);
            throw;
        }
    }


}
