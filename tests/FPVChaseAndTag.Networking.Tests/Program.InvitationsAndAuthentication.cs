using System.Buffers.Binary;
using System.Net;
using System.Net.Sockets;
using System.Numerics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using FPVChaseAndTag.Core.Gameplay;
using FPVChaseAndTag.Networking.Protocol;
using FPVChaseAndTag.Networking.Replication;
using FPVChaseAndTag.Networking.Security;
using FPVChaseAndTag.Networking.Telemetry;
using FPVChaseAndTag.Networking.Testing;
using FPVChaseAndTag.Networking.Timing;
using FPVChaseAndTag.Networking.Transport;
using Valve.Sockets;

partial class Program
{
    static void MonotonicClockSynchronizationWorks()
    {
        var clean = MonotonicClockSynchronization.EstimateSample(
            localSendMicroseconds: 1_000,
            remoteReceiveMicroseconds: 6_100,
            remoteSendMicroseconds: 6_150,
            localReceiveMicroseconds: 1_250);
        var noisy = MonotonicClockSynchronization.EstimateSample(2_000, 7_400, 7_450, 2_650);

        Assert.Equal(200L, clean.RoundTripMicroseconds);
        Assert.Equal(5_000L, clean.OffsetMicroseconds);
        Assert.Equal(clean, MonotonicClockSynchronization.SelectBest([noisy, clean]));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            MonotonicClockSynchronization.EstimateSample(1_000, 6_200, 6_100, 1_300));
    }

    static void InvitationRoundTrips()
    {
        using var source = NewInvitation();
        Assert.True(DirectInvitation.TryParse(source.Encode(), DateTimeOffset.UtcNow, out var parsed, out var error), error);
        using (parsed!)
        {
            Assert.Equal(source.SessionId, parsed!.SessionId);
            Assert.Equal(source.Host, parsed.Host);
            Assert.Equal(source.Port, parsed.Port);
            Assert.Equal(source.HostIdentity, parsed.HostIdentity);
            Assert.Equal(source.ClientIdentity, parsed.ClientIdentity);
            Assert.Equal(source.RootCertificate, parsed.RootCertificate);
            Assert.True(source.ClientCertificate.SequenceEqual(parsed.ClientCertificate));
            Assert.Equal(source.Encode(), parsed.Encode());
        }
    }

    static void InvitationIsRandom()
    {
        using var first = NewInvitation();
        using var second = NewInvitation();
        Assert.NotEqual(first.SessionId, second.SessionId);
        Assert.NotEqual(first.Encode(), second.Encode());
    }

    static void InvitationIsRedacted()
    {
        using var invitation = NewInvitation();
        Assert.Equal("fpvchaseandtag://join?[REDACTED]", invitation.ToString());
        Assert.False(invitation.ToString().Contains(invitation.SessionId, StringComparison.Ordinal));
    }

    static void ExpiredInvitationIsRejected()
    {
        using var invitation = NewInvitation(DateTimeOffset.UtcNow.AddSeconds(-1));
        Assert.False(DirectInvitation.TryParse(invitation.Encode(), DateTimeOffset.UtcNow, out _, out _));
    }

    static void OverlongInvitationLifetimeIsRejected()
    {
        using var invitation = NewInvitation(DateTimeOffset.UtcNow + DirectInvitation.MaximumLifetime + TimeSpan.FromMinutes(1));
        Assert.False(DirectInvitation.TryParse(invitation.Encode(), DateTimeOffset.UtcNow, out _, out _));
    }

    static void DuplicateInvitationFieldIsRejected()
    {
        using var invitation = NewInvitation();
        Assert.False(DirectInvitation.TryParse(invitation.Encode() + "&v=2", DateTimeOffset.UtcNow, out _, out _));
    }

    static void UnknownInvitationProtocolIsRejected()
    {
        using var invitation = NewInvitation();
        Assert.False(DirectInvitation.TryParse(invitation.Encode().Replace("?v=2&", "?v=999&", StringComparison.Ordinal), DateTimeOffset.UtcNow, out _, out _));
    }

    static void NonLiteralHostIsRejected()
    {
        using var invitation = NewInvitation();
        var encoded = ReplaceQueryValue(invitation.Encode(), "host", "example.invalid");
        Assert.False(DirectInvitation.TryParse(encoded, DateTimeOffset.UtcNow, out _, out _));
    }

    static void OversizedInvitationIsRejected()
    {
        var oversized = "fpvchaseandtag://join?" + new string('a', DirectInvitation.MaximumEncodedLength);
        Assert.False(DirectInvitation.TryParse(oversized, DateTimeOffset.UtcNow, out _, out _));
    }

    static void ValidProofAuthenticatesOnce()
    {
        using var hostInvitation = NewInvitation();
        using var clientInvitation = Parse(hostInvitation.Encode());
        using var authenticator = new InvitationAuthenticator(hostInvitation, DateTimeOffset.UtcNow);
        var serverNonce = authenticator.CreateChallenge(DateTimeOffset.UtcNow);
        var clientNonce = RandomNumberGenerator.GetBytes(32);
        var proof = clientInvitation.CreateProof("CLIENT", serverNonce, clientNonce);
        Assert.True(authenticator.Verify("CLIENT", serverNonce, clientNonce, proof, DateTimeOffset.UtcNow, out _));
        Assert.Throws<InvalidOperationException>(() => authenticator.CreateChallenge(DateTimeOffset.UtcNow));
    }

    static void WrongProofIsRejected()
    {
        using var invitation = NewInvitation();
        using var authenticator = new InvitationAuthenticator(invitation, DateTimeOffset.UtcNow);
        var serverNonce = authenticator.CreateChallenge(DateTimeOffset.UtcNow);
        Assert.False(authenticator.Verify("CLIENT", serverNonce, RandomNumberGenerator.GetBytes(32), new byte[32], DateTimeOffset.UtcNow, out _));
    }

    static void ChallengeReplayIsRejected()
    {
        using var hostInvitation = NewInvitation();
        using var clientInvitation = Parse(hostInvitation.Encode());
        using var authenticator = new InvitationAuthenticator(hostInvitation, DateTimeOffset.UtcNow);
        var serverNonce = authenticator.CreateChallenge(DateTimeOffset.UtcNow);
        var clientNonce = RandomNumberGenerator.GetBytes(32);
        var proof = clientInvitation.CreateProof("CLIENT", serverNonce, clientNonce);
        Assert.True(authenticator.Verify("CLIENT", serverNonce, clientNonce, proof, DateTimeOffset.UtcNow, out _));
        Assert.False(authenticator.Verify("CLIENT", serverNonce, clientNonce, proof, DateTimeOffset.UtcNow, out _));
    }

    static void FailuresRevokeInvitation()
    {
        using var invitation = NewInvitation();
        using var authenticator = new InvitationAuthenticator(invitation, DateTimeOffset.UtcNow);
        for (var index = 0; index < InvitationAuthenticator.MaximumFailedAttempts; index++)
        {
            var challenge = authenticator.CreateChallenge(DateTimeOffset.UtcNow);
            Assert.False(authenticator.Verify("CLIENT", challenge, RandomNumberGenerator.GetBytes(32), new byte[32], DateTimeOffset.UtcNow, out _));
        }

        Assert.Throws<InvalidOperationException>(() => authenticator.CreateChallenge(DateTimeOffset.UtcNow));
    }

    static void InvalidParticipantIsRejected()
    {
        using var invitation = NewInvitation();
        using var authenticator = new InvitationAuthenticator(invitation, DateTimeOffset.UtcNow);
        var challenge = authenticator.CreateChallenge(DateTimeOffset.UtcNow);
        Assert.False(authenticator.Verify("CLIENT/../BAD", challenge, new byte[32], new byte[32], DateTimeOffset.UtcNow, out _));
    }

}
