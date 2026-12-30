using FPVChaseAndTag.App.Services;
using FPVChaseAndTag.Updates;

partial class Program
{
    static void UpdateTransportChecksCertificates()
    {
        using var handler = ApplicationUpdateService.CreateUpdateHttpHandler();
        Equal(true, handler.CheckCertificateRevocationList);
        Equal(false, handler.AllowAutoRedirect);
        Equal(false, handler.UseCookies);
        Equal(true, handler.ServerCertificateCustomValidationCallback is null);
    }

    static void PendingApplicationUpdateDetailsAreConsumedOnce()
    {
        using var directory = new TemporaryDirectory();
        var path = System.IO.Path.Combine(directory.Path, PendingApplicationUpdateStore.FileName);
        var now = DateTimeOffset.UtcNow;
        var release = new ApplicationReleaseInfo(
            new ApplicationVersion(0, 7, 13),
            "v0.7.13",
            "Cleaner update and telemetry startup",
            "Shows the installed changes inside FPV Chase & Tag and preserves a verified telemetry setup.",
            new Uri("https://github.com/Azotlikide/FPV-Chase-and-Tag/releases/tag/v0.7.13"),
            new Uri("https://github.com/Azotlikide/FPV-Chase-and-Tag/releases/download/v0.7.13/app.zip"),
            "FPVChaseAndTag-0.7.13-win-x64.zip",
            123,
            new string('A', 64));

        Equal(true, PendingApplicationUpdateStore.Save(path, release, now));
        Equal(true, PendingApplicationUpdateStore.TryConsume(path, "0.7.13", now, out var details));
        Equal(release.Title, details!.Title);
        Equal(release.Summary, details.Summary);
        Equal(false, File.Exists(path));
        Equal(false, PendingApplicationUpdateStore.TryConsume(path, "0.7.13", now, out _));

        Equal(true, PendingApplicationUpdateStore.Save(path, release, now));
        Equal(false, PendingApplicationUpdateStore.TryConsume(path, "0.7.14", now, out _));
        Equal(false, File.Exists(path));

        var hostile = release with { Summary = "unsafe\nsummary" };
        Equal(false, PendingApplicationUpdateStore.Save(path, hostile, now));

        var oversized = release with { Summary = new string('x', 602) };
        Equal(false, PendingApplicationUpdateStore.Save(path, oversized, now));
    }

    static void PortableUpdateResultsAreConsumedOnce()
    {
        using var directory = new TemporaryDirectory();
        var updatesRoot = System.IO.Path.Combine(directory.Path, "Updates");
        var olderDirectory = System.IO.Path.Combine(updatesRoot, "0.7.9");
        var newerDirectory = System.IO.Path.Combine(updatesRoot, "0.7.10");
        var invalidDirectory = System.IO.Path.Combine(updatesRoot, "invalid");
        Directory.CreateDirectory(olderDirectory);
        Directory.CreateDirectory(newerDirectory);
        Directory.CreateDirectory(invalidDirectory);

        var olderPath = System.IO.Path.Combine(
            olderDirectory,
            PortableUpdateResultStore.ResultFileName);
        var newerPath = System.IO.Path.Combine(
            newerDirectory,
            PortableUpdateResultStore.ResultFileName);
        var invalidPath = System.IO.Path.Combine(
            invalidDirectory,
            PortableUpdateResultStore.ResultFileName);

        Equal(true, PortableUpdateResultStore.TryWrite(
            olderPath,
            PortableUpdateResultStore.Create(
                PortableUpdateResultState.InstallFailed,
                new ApplicationVersion(0, 7, 9),
                "package-validation-failed")));
        Equal(true, PortableUpdateResultStore.TryWrite(
            newerPath,
            PortableUpdateResultStore.Create(
                PortableUpdateResultState.Installed,
                new ApplicationVersion(0, 7, 10),
                "installed",
                relaunchAttempted: true,
                relaunchSucceeded: true)));
        File.SetLastWriteTimeUtc(olderPath, DateTime.UtcNow.AddMinutes(-2));
        File.SetLastWriteTimeUtc(newerPath, DateTime.UtcNow.AddMinutes(-1));
        File.WriteAllText(invalidPath, "{not-json");
        File.SetLastWriteTimeUtc(invalidPath, DateTime.UtcNow);

        // More than the historical 32-file window ensures one startup drains
        // the complete bounded backlog instead of resurfacing stale notices.
        for (var index = 0; index < 40; index++)
        {
            var staleDirectory = System.IO.Path.Combine(updatesRoot, $"stale-{index:D2}");
            Directory.CreateDirectory(staleDirectory);
            var stalePath = System.IO.Path.Combine(
                staleDirectory,
                PortableUpdateResultStore.ResultFileName);
            Equal(true, PortableUpdateResultStore.TryWrite(
                stalePath,
                PortableUpdateResultStore.Create(
                    PortableUpdateResultState.InstallFailed,
                    new ApplicationVersion(0, 7, 8),
                    "stale-result")));
            File.SetLastWriteTimeUtc(stalePath, DateTime.UtcNow.AddHours(-2).AddSeconds(index));
        }

        Equal(true, ApplicationUpdateService.TryConsumeLatestPortableUpdateResult(
            updatesRoot,
            out var result));
        Equal(PortableUpdateResultState.Installed, result!.State);
        Equal("0.7.10", result.TargetVersion);
        Equal(false, File.Exists(invalidPath));
        Equal(false, File.Exists(newerPath));
        Equal(false, File.Exists(olderPath));
        Equal(false, ApplicationUpdateService.TryConsumeLatestPortableUpdateResult(
            updatesRoot,
            out _));
    }
}
