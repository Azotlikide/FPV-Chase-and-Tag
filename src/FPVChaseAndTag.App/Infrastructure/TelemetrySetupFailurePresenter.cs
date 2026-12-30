namespace FPVChaseAndTag.App.Infrastructure;

internal readonly record struct TelemetrySetupFailurePresentation(
    string MessageResourceKey,
    string? TechnicalCode);

internal static class TelemetrySetupFailurePresenter
{
    private const string OperationFailurePrefix = "telemetry-setup-operation-failed:";

    internal static TelemetrySetupFailurePresentation FromMessage(string? message)
    {
        if (string.IsNullOrWhiteSpace(message))
        {
            return new("TelemetryErrorGeneric", null);
        }

        if (message.StartsWith("uncrashed-must-be-closed", StringComparison.Ordinal))
        {
            return new("TelemetryErrorGameRunning", null);
        }

        if (message.Contains("uncrashed-installation-not-found", StringComparison.Ordinal))
        {
            return new("TelemetryErrorGameMissing", null);
        }

        if (message is "ue4ss-download-failed" or OperationFailurePrefix + "ue4ss-download-failed")
        {
            return new("TelemetryErrorDownload", null);
        }

        if (message.Contains("installer-payload", StringComparison.Ordinal))
        {
            return new("TelemetryErrorPayload", null);
        }

        if (message.Contains("manifest exists but the installation has drifted", StringComparison.OrdinalIgnoreCase) ||
            message.Contains("managed-file-drift", StringComparison.Ordinal) ||
            message.Contains("telemetry-repair-manifest-remains", StringComparison.Ordinal) ||
            message.Contains("telemetry-update-module-drift", StringComparison.Ordinal))
        {
            return new("TelemetryErrorManifestDrift", "managed-installation-drift");
        }

        if (message.Contains("telemetry-setup-state-changed", StringComparison.Ordinal) ||
            message.Contains("telemetry-update-state-changed", StringComparison.Ordinal))
        {
            return new("TelemetryErrorStateChanged", "setup-state-changed");
        }

        // PowerShell formats terminating errors with source excerpts, line
        // numbers and paths. Never echo that process output into the UI. A
        // stable code keeps the message useful without exposing internals.
        if (message.StartsWith(OperationFailurePrefix, StringComparison.Ordinal))
        {
            return new("TelemetryErrorGeneric", "setup-script-failed");
        }

        return new("TelemetryErrorGeneric", null);
    }
}
