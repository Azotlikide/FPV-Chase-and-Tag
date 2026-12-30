using FPVChaseAndTag.Core.Gameplay;
using FPVChaseAndTag.Integration;
using FPVChaseAndTag.Networking.Protocol;

partial class Program
{
    static void GroupDroneProfilesDeliverLatestSnapshots()
    {
        var options = GroupOptions(3, ChaseAndTagGameMode.Classic);
        var client = new PrivateMatchGroupClientRuntime(options.ToConfiguration("P1"));
        var profile = new DroneProfileUpdateMessage(
            SessionId, "P2", "drone-v1-0123456789abcdef01234567", "Air 75 II Racing", 1);
        var enriched = profile with
        {
            ThumbnailPng = [1, 2, 3, 4],
            ThumbnailSha256 = new string('a', 64),
        };
        var cleared = new DroneProfileUpdateMessage(SessionId, "P2", string.Empty, string.Empty, 2);

        False(client.TryApplyDroneProfile(profile with { ParticipantId = "P1" }));
        True(client.TryApplyDroneProfile(profile));
        True(client.TryApplyDroneProfile(enriched));
        True(client.TryApplyDroneProfile(cleared));
        False(client.DroneProfiles["P2"].HasIdentity);
        False(client.TryApplyDroneProfile(enriched));
        True(client.TryApplyDroneProfile(profile with { ProfileGeneration = 3 }));
        True(client.DroneProfiles["P2"].HasIdentity);

        var hostProfile = profile with { ParticipantId = "HOST" };
        True(client.TryApplyDroneProfile(hostProfile));
        Equal(2, client.DroneProfiles.Count);
        Equal(client.DroneProfiles["HOST"].DroneId, client.DroneProfiles["P2"].DroneId);
        True(client.TryApplyDroneProfile(cleared with { ProfileGeneration = 4 }));
        True(client.DroneProfiles["HOST"].HasIdentity);
        False(client.DroneProfiles["P2"].HasIdentity);

        var localProfile = profile with { ParticipantId = "P1" };
        var profiles = new Dictionary<string, DroneProfileUpdateMessage>(StringComparer.Ordinal)
        {
            ["HOST"] = hostProfile,
            ["P1"] = localProfile,
            ["P2"] = enriched,
        };
        var deliveredToFirst = new Dictionary<string, DroneProfileUpdateMessage>(StringComparer.Ordinal)
        {
            ["HOST"] = hostProfile,
            ["P2"] = profile,
        };
        // An existing peer needs the new thumbnail. A late peer needs the whole remote snapshot.
        True(PrivateMatchGroupHostCoordinator.PendingDroneProfiles("P1", profiles, deliveredToFirst)
            .SequenceEqual([enriched]));
        var deliveredToSecond = new Dictionary<string, DroneProfileUpdateMessage>(StringComparer.Ordinal);
        var secondSnapshot = PrivateMatchGroupHostCoordinator.PendingDroneProfiles("P2", profiles, deliveredToSecond);
        True(secondSnapshot.ToHashSet().SetEquals([hostProfile, localProfile]));
        deliveredToFirst["P2"] = enriched;
        False(PrivateMatchGroupHostCoordinator.PendingDroneProfiles("P1", profiles, deliveredToFirst).Any());
        profiles["P2"] = cleared;
        True(PrivateMatchGroupHostCoordinator.PendingDroneProfiles("P1", profiles, deliveredToFirst)
            .SequenceEqual([cleared]));
    }
}
