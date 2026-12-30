using FPVChaseAndTag.App.ViewModels;
using System.Windows;

partial class Program
{
    static void ParticipantDronePlaceholderTracksKnownIdentity()
    {
        RunOnSta(() =>
        {
            Application.Current.Resources["DroneProfileWaiting"] = "Waiting for drone";

            var local = new ParticipantViewModel(
                "Pilot",
                isLocal: true,
                isHost: true,
                isReady: false,
                participantId: "HOST");
            Equal("Waiting for drone", local.DroneDisplayText);
            local.ApplyDroneProfile(
                "drone-v1-0123456789abcdef01234567",
                "Rookie",
                1,
                thumbnailPng: null,
                thumbnailSha256: null);
            Equal(false, local.HasDroneIdentity);
            Equal("Waiting for drone", local.DroneDisplayText);

            local.ApplyDroneProfile(
                "drone-v1-89abcdef0123456789abcdef",
                "Air 75 II Racing",
                2,
                thumbnailPng: null,
                thumbnailSha256: null);
            Equal("Air 75 II Racing", local.DroneDisplayText);

            local.ClearDroneProfile();
            Equal("Waiting for drone", local.DroneDisplayText);

            var remote = new ParticipantViewModel(
                "Friend",
                isLocal: false,
                isHost: false,
                isReady: false,
                participantId: "CLIENT");
            Equal("Waiting for drone", remote.DroneDisplayText);
        });
    }
}
