using System.IO;
using System.Windows;
using FPVChaseAndTag.Networking.Testing;
using FPVChaseAndTag.Networking.Transport;

namespace FPVChaseAndTag.NetworkTest;

public partial class App : Application
{
    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        if (e.Args.Contains("--headless-host", StringComparer.Ordinal) ||
            e.Args.Contains("--headless-client", StringComparer.Ordinal))
        {
            var exitCode = await RunHeadlessAsync(e.Args).ConfigureAwait(true);
            Shutdown(exitCode);
            return;
        }

        new MainWindow().Show();
    }

    private static async Task<int> RunHeadlessAsync(string[] arguments)
    {
        try
        {
            var values = ParseArguments(arguments);
            var invitationPath = Require(values, "--invitation-file");
            var reportPath = Require(values, "--report-file");
            NetworkTestReport report;
            if (arguments.Contains("--headless-host", StringComparer.Ordinal))
            {
                var endpoint = new Uri(Require(values, "--endpoint"), UriKind.Absolute);
                var creationKey = Environment.GetEnvironmentVariable("FPVCT_SIGNALING_CREATION_KEY");
                if (string.IsNullOrEmpty(creationKey))
                {
                    return 2;
                }
                await using var host = await InternetNetworkTestHost.CreateAsync(
                    endpoint,
                    creationKey,
                    AssistedTransportOptions.LocalOnly,
                    allowInsecureLoopback: true).ConfigureAwait(true);
                await File.WriteAllTextAsync(invitationPath, host.InvitationCode).ConfigureAwait(true);
                report = await host.RunAsync().ConfigureAwait(true);
            }
            else
            {
                var code = await File.ReadAllTextAsync(invitationPath).ConfigureAwait(true);
                report = await InternetNetworkTestClient.RunAsync(
                    code,
                    allowInsecureLoopback: true).ConfigureAwait(true);
            }

            await File.WriteAllTextAsync(reportPath, report.ToJson()).ConfigureAwait(true);
            return string.Equals(report.Outcome, "passed", StringComparison.Ordinal) ? 0 : 1;
        }
        catch (Exception)
        {
            return 2;
        }
    }

    private static Dictionary<string, string> ParseArguments(string[] arguments)
    {
        var values = new Dictionary<string, string>(StringComparer.Ordinal);
        for (var index = 0; index + 1 < arguments.Length; index++)
        {
            if (arguments[index].StartsWith("--", StringComparison.Ordinal) &&
                !arguments[index + 1].StartsWith("--", StringComparison.Ordinal))
            {
                values[arguments[index]] = arguments[++index];
            }
        }
        return values;
    }

    private static string Require(Dictionary<string, string> values, string key) =>
        values.TryGetValue(key, out var value) && !string.IsNullOrWhiteSpace(value)
            ? value
            : throw new ArgumentException($"Missing required argument {key}.");
}
