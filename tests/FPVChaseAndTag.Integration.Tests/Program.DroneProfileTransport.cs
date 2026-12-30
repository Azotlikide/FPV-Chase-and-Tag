using System.Diagnostics;
using System.Security.Cryptography;
using FPVChaseAndTag.Integration;
using FPVChaseAndTag.Networking.Protocol;
using FPVChaseAndTag.Networking.Security;
using FPVChaseAndTag.Networking.Transport;

partial class Program
{
    private const string OrangeProfileThumbnail =
        "iVBORw0KGgoAAAANSUhEUgAAACAAAAAgCAIAAAD8GO2jAAAAKklEQVR42mP4kGBAU8QwasGoBaMWjFowasGoBaMWjFowasGoBaMWDBULAC4LAFteUsxFAAAAAElFTkSuQmCC";
    private const string BlueProfileThumbnail =
        "iVBORw0KGgoAAAANSUhEUgAAACAAAAAgCAIAAAD8GO2jAAAAKklEQVR42u3NQQkAAAgEsItiZKMZyRQ+hMH+S/WcikAgEAgEAoFAIPgSLG2xAFvboUj9AAAAAElFTkSuQmCC";

    private static int RunDroneProfileLoopback(string side, string invitationPath)
    {
        Console.WriteLine("SIMULATION / DEMO — DRONE PROFILE LOOPBACK — NO GAME DATA");
        try
        {
            var ownProfiles = BuildLoopbackProfiles(side == "host");
            var control = new PrivateMatchSessionControl();
            ApplyLoopbackProfile(control, ownProfiles[0]);
            if (side == "host")
            {
                using var host = GnsDirectHost.Create(TimeSpan.FromMinutes(1));
                File.WriteAllText(invitationPath + ".pending", host.Invitation.Encode());
                File.Move(invitationPath + ".pending", invitationPath);
                ExchangeLoopbackProfiles(host.Invitation.SessionId, true, control, ownProfiles, host.Poll,
                    () => host.SecurityVerified,
                    payload => host.TrySend(payload, reliable: true),
                    () => host.TryReceive(out var packet) ? packet : null,
                    () => $"state={host.LastState} code={host.FailureCode ?? "none"}");
            }
            else if (side == "client" && DirectInvitation.TryParse(
                         File.ReadAllText(invitationPath), DateTimeOffset.UtcNow, out var invitation, out _) &&
                     invitation is not null)
            {
                using (invitation)
                {
                    True(System.Net.IPAddress.IsLoopback(invitation.Host));
                    using var client = GnsDirectClient.Connect(invitation);
                    ExchangeLoopbackProfiles(invitation.SessionId, false, control, ownProfiles, client.Poll,
                        () => client.SecurityVerified,
                        payload => client.TrySend(payload, reliable: true),
                        () => client.TryReceive(out var packet) ? packet : null,
                        () => $"state={client.LastState} code={client.FailureCode ?? "none"}");
                }
            }
            else
            {
                return 2;
            }

            Console.WriteLine("PROFILE_LOOPBACK=passed");
            return 0;
        }
        catch (Exception exception)
        {
            Console.Error.WriteLine($"PROFILE_LOOPBACK=failed ({exception.GetType().Name})");
            return 1;
        }
    }

    private static void ExchangeLoopbackProfiles(
        string sessionId,
        bool isHost,
        PrivateMatchSessionControl control,
        LoopbackProfile?[] ownProfiles,
        Action poll,
        Func<bool> isSecure,
        Func<byte[], bool> send,
        Func<ReceivedPacket?> receive,
        Func<string> connectionStatus)
    {
        var peerProfiles = BuildLoopbackProfiles(!isHost);
        var localParticipantId = isHost ? "P1" : "P2";
        var peerParticipantId = isHost ? "P2" : "P1";
        var deadline = Stopwatch.StartNew();
        long revision = 0;
        var sent = 0;
        var received = 0;
        var sentGoodbye = false;
        var receivedGoodbye = false;
        DroneProfileUpdateMessage? lastPeerProfile = null;

        while (deadline.Elapsed < TimeSpan.FromSeconds(20))
        {
            poll();
            if (isSecure() && sent <= received && sent < ownProfiles.Length)
            {
                if (sent > 0)
                {
                    ApplyLoopbackProfile(control, ownProfiles[sent]);
                }

                True(control.TryGetLocalDroneProfileUpdate(revision, sessionId, localParticipantId,
                    out revision, out var update));
                True(send(ProtocolCodec.Encode(update, (ulong)++sent, ProtocolChannel.ReliableControl)));
            }

            while (receive() is { } packet)
            {
                True(isSecure());
                True(packet.Reliable);
                True(ProtocolCodec.TryDecode(packet.Data, out var envelope, out _));
                if (envelope.Message is GoodbyeMessage { Reason: "profile-probe-complete" })
                {
                    Equal(ownProfiles.Length, sent);
                    Equal(peerProfiles.Length, received);
                    receivedGoodbye = true;
                    continue;
                }

                True(received < peerProfiles.Length);
                True(envelope.Channel == ProtocolChannel.ReliableControl);
                var update = (DroneProfileUpdateMessage)envelope.Message;
                True(DroneProfileUpdatePolicy.ShouldAccept(lastPeerProfile, update));
                Equal(sessionId, update.SessionId);
                Equal(peerParticipantId, update.ParticipantId);
                Equal((ulong)received + 1, envelope.Sequence);
                var expected = peerProfiles[received];
                Equal(expected is not null, update.HasIdentity);
                Equal(expected?.Id ?? string.Empty, update.DroneId);
                Equal(expected?.Name ?? string.Empty, update.DisplayName);
                Equal(expected?.ImageHash, update.ThumbnailSha256);
                True((expected?.Image).AsSpan().SequenceEqual(update.ThumbnailPng));
                Equal(received <= 1 ? 1u : (uint)received, update.ProfileGeneration);
                if (received == peerProfiles.Length - 1)
                {
                    var ownProfile = ownProfiles[received]!;
                    Equal(ownProfile.Id, update.DroneId);
                    Equal(ownProfile.Name, update.DisplayName);
                    False(ownProfile.Image.AsSpan().SequenceEqual(update.ThumbnailPng));
                }
                lastPeerProfile = update;
                received++;
            }

            if (!sentGoodbye && sent == ownProfiles.Length && received == peerProfiles.Length)
            {
                True(send(ProtocolCodec.Encode(new GoodbyeMessage("profile-probe-complete"),
                    (ulong)ownProfiles.Length + 1, ProtocolChannel.ReliableControl)));
                sentGoodbye = true;
            }

            if (sentGoodbye && receivedGoodbye)
            {
                return;
            }

            Thread.Sleep(10);
        }

        Console.Error.WriteLine($"PROFILE_LOOPBACK_TIMEOUT secure={isSecure()} sent={sent} received={received} {connectionStatus()}");
        throw new TimeoutException("profile-loopback-timeout");
    }

    private static void ApplyLoopbackProfile(PrivateMatchSessionControl control, LoopbackProfile? profile)
    {
        if (profile is null)
        {
            control.ClearLocalDroneProfile();
            return;
        }
        control.SetLocalDroneProfile(profile.Id, profile.Name, profile.SourceGeneration,
            profile.Image, profile.ImageHash, profile.SourceEpoch);
    }

    private static LoopbackProfile?[] BuildLoopbackProfiles(bool isHost)
    {
        var first = Convert.FromBase64String(isHost ? OrangeProfileThumbnail : BlueProfileThumbnail);
        var second = Convert.FromBase64String(isHost ? BlueProfileThumbnail : OrangeProfileThumbnail);
        var firstId = "drone-v1-" + new string(isHost ? 'a' : 'c', 24);
        var secondId = "drone-v1-" + new string(isHost ? 'b' : 'd', 24);
        var firstName = isHost ? "Scout 75" : "Racer 85";
        var secondName = isHost ? "Scout 85" : "Racer 95";
        return
        [
            new(firstId, firstName, 1, 50, null, null),
            new(firstId, firstName, 1, 50, first, Convert.ToHexStringLower(SHA256.HashData(first))),
            null,
            new(secondId, secondName, 2, 1, second, Convert.ToHexStringLower(SHA256.HashData(second))),
            new("drone-v1-" + new string('e', 24), "Shared 75", 2, 2, first,
                Convert.ToHexStringLower(SHA256.HashData(first))),
        ];
    }

    private sealed record LoopbackProfile(
        string Id, string Name, uint SourceEpoch, uint SourceGeneration, byte[]? Image, string? ImageHash);
}
