using FPVChaseAndTag.Installation;

namespace FPVChaseAndTag.PrivateMatchTest;

internal static class TelemetrySetup
{
    private const string InstallConsent = "INSTALL";
    private const string RemoveConsent = "REMOVE";

    public static async Task<int> ShowStatusAsync()
    {
        var status = TelemetryInstallationManager.GetStatus();
        Console.WriteLine($"TELEMETRY_SETUP={status.State.ToString().ToLowerInvariant()}");
        await Task.CompletedTask;
        return 0;
    }

    public static async Task<int> InstallAsync(IReadOnlyDictionary<string, string> arguments,
        CancellationToken cancellationToken)
    {
        RequireConsent(arguments, InstallConsent,
            "This downloads UE4SS 3.0.1 from GitHub if needed and verifies it before installing the pinned files and read-only telemetry module. Only for an approved solo test. Close Uncrashed first.");
        var manager = new TelemetryInstallationManager();
        await manager.InstallAsync(arguments.GetValueOrDefault("game-dir"), true, cancellationToken: cancellationToken);
        Console.WriteLine("TELEMETRY_SETUP=installed");
        return 0;
    }

    public static async Task<int> RemoveAsync(IReadOnlyDictionary<string, string> arguments,
        CancellationToken cancellationToken)
    {
        var manager = new TelemetryInstallationManager();
        if (TelemetryInstallationManager.GetStatus().State == TelemetryInstallationState.NotInstalled)
        {
            Console.WriteLine("TELEMETRY_SETUP=not-installed");
            return 0;
        }
        RequireConsent(arguments, RemoveConsent,
            "This removes only files recorded as owned by FPV Chase & Tag. Uncrashed must be closed.");
        await manager.RemoveAsync(true, cancellationToken: cancellationToken);
        Console.WriteLine("TELEMETRY_SETUP=removed");
        return 0;
    }

    public static async Task EnsureInstalledForMatchAsync(IReadOnlyDictionary<string, string> arguments,
        CancellationToken cancellationToken)
    {
        var manager = new TelemetryInstallationManager();
        if (TelemetryInstallationManager.GetStatus().State != TelemetryInstallationState.Ready)
        {
            Console.WriteLine("TELEMETRY_SETUP=required");
            await InstallAsync(arguments, cancellationToken);
        }
        if (!TelemetryInstallationManager.IsGameRunning())
        {
            Console.WriteLine("GAME=launching-through-steam");
            TelemetryInstallationManager.LaunchUncrashed();
            Console.WriteLine("Select the same solo map on both PCs and start flying.");
        }
    }

    private static void RequireConsent(IReadOnlyDictionary<string, string> arguments, string expected,
        string notice)
    {
        if (arguments.TryGetValue("consent", out var supplied) && supplied == expected)
        {
            return;
        }
        if (Console.IsInputRedirected)
        {
            throw new InvalidOperationException("local-consent-required");
        }
        Console.WriteLine(notice);
        Console.Write($"Type {expected} to confirm locally: ");
        if (!string.Equals(Console.ReadLine(), expected, StringComparison.Ordinal))
        {
            throw new InvalidOperationException("local-consent-declined");
        }
    }
}
