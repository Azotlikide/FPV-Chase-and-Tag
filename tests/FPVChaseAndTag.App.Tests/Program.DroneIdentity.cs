using FPVChaseAndTag.App.ViewModels;
using FPVChaseAndTag.Telemetry;

partial class Program
{
    static void DroneProfileIdentityMonitoringAcceptsPreMapFrames()
    {
        var preMapFrame = CreateDroneIdentityFrame(
            "drone-v1-0123456789abcdef01234567",
            "Air 75 II Racing");

        Equal(TelemetryState.DroneIdentityKnown, preMapFrame.State);
        Equal(false, preMapFrame.State.HasFlag(TelemetryState.PositionValid));
        Equal(false, preMapFrame.State.HasFlag(TelemetryState.MapKnown));
        Equal(false, preMapFrame.State.HasFlag(TelemetryState.InFlightWorld));
        Equal(true, MainViewModel.HasUsableDroneProfileIdentity(preMapFrame));
        Equal(TimeSpan.FromMilliseconds(250), MainViewModel.DroneProfilePollingInterval);

        Equal(false, MainViewModel.HasUsableDroneProfileIdentity(preMapFrame with
        {
            State = TelemetryState.None,
        }));
        Equal(false, MainViewModel.HasUsableDroneProfileIdentity(preMapFrame with
        {
            DroneId = " ",
        }));
        Equal(false, MainViewModel.HasUsableDroneProfileIdentity(preMapFrame with
        {
            DroneDisplayName = " ",
        }));
        foreach (var rejectedName in new[] { "*", "-", "+", "•" })
        {
            Equal(false, MainViewModel.HasUsableDroneProfileIdentity(preMapFrame with
            {
                DroneDisplayName = rejectedName,
            }));
        }
        foreach (var acceptedName in new[]
        {
            "1",
            "2.5",
            "Freestyle",
            "X-Class",
            "5 inch Freestyle",
            "Air 65 II Champion",
            "2.5\" Kayou Mini",
            "Mobula8",
        })
        {
            Equal(true, MainViewModel.HasUsableDroneProfileIdentity(preMapFrame with
            {
                DroneDisplayName = acceptedName,
            }));
        }
        Equal(false, MainViewModel.HasUsableDroneProfileIdentity(preMapFrame with
        {
            DroneProfileGeneration = 0,
        }));
    }
}
