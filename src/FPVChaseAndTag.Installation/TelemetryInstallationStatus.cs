namespace FPVChaseAndTag.Installation;

public enum TelemetryInstallationState
{
    NotInstalled,
    Ready,
    UpdateAvailable,
    NeedsRepair,
    CompatibilityReviewRequired,
}

public sealed record TelemetryInstallationStatus(
    TelemetryInstallationState State,
    string? InstalledVersion,
    string? GameBuildId,
    bool GameIsRunning,
    string? FailureCode = null);

public sealed record TelemetrySetupProgress(int Percent, string Step);
