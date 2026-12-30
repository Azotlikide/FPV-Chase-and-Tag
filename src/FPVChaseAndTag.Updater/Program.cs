using System.ComponentModel;
using System.Diagnostics;
using System.Security;
using FPVChaseAndTag.Updates;

namespace FPVChaseAndTag.Updater;

internal static class Program
{
    private const int InvalidArgumentsExitCode = 2;
    private const int JournalUnavailableExitCode = 3;
    private const int InstallFailedExitCode = 4;
    private const int RelaunchFailedExitCode = 5;

    private static int Main(string[] args)
    {
        if (!TryParseArguments(args, out var request))
        {
            return InvalidArgumentsExitCode;
        }

        if (!PortableUpdateResultStore.TryWrite(
                request.ResultPath,
                PortableUpdateResultStore.Create(
                    PortableUpdateResultState.Starting,
                    request.Version,
                    "helper-ready")))
        {
            return JournalUnavailableExitCode;
        }

        Console.Out.WriteLine(PortableUpdaterProtocol.ReadyMessage);
        Console.Out.Flush();

        if (!WaitForParentExit(request.ApplicationProcessId))
        {
            _ = PortableUpdateResultStore.TryWrite(
                request.ResultPath,
                PortableUpdateResultStore.Create(
                    PortableUpdateResultState.InstallFailed,
                    request.Version,
                    "application-close-timeout"));
            return InstallFailedExitCode;
        }

        try
        {
            PortableUpdateInstaller.Apply(
                request.ArchivePath,
                request.ExpectedSha256,
                request.Version,
                request.InstallationDirectory,
                applicationProcessId: 0);
        }
        catch (Exception exception) when (exception is not (OutOfMemoryException or AccessViolationException))
        {
            var failureReason = FailureReason(exception);
            // Publish the terminal result before starting the old app. The
            // relaunched process can otherwise consume the earlier Starting
            // record before this helper has a chance to replace it.
            WriteRelaunchResult(
                request,
                PortableUpdateResultState.InstallFailed,
                failureReason,
                relaunchSucceeded: true);
            var relaunched = TryRelaunch(request.InstallationDirectory);
            if (!relaunched)
            {
                WriteRelaunchResult(
                    request,
                    PortableUpdateResultState.InstallFailed,
                    failureReason,
                    relaunchSucceeded: false);
            }
            return InstallFailedExitCode;
        }

        // Write the successful terminal record before Process.Start so the
        // new application can never observe the transient Starting record.
        // If Process.Start fails, no new process can consume this optimistic
        // record and it is immediately replaced with the failure state below.
        WriteRelaunchResult(
            request,
            PortableUpdateResultState.Installed,
            "installed",
            relaunchSucceeded: true);
        var updatedApplicationStarted = TryRelaunch(request.InstallationDirectory);
        if (!updatedApplicationStarted)
        {
            WriteRelaunchResult(
                request,
                PortableUpdateResultState.InstalledRelaunchFailed,
                "relaunch-failed",
                relaunchSucceeded: false);
        }
        return updatedApplicationStarted ? 0 : RelaunchFailedExitCode;
    }

    private static void WriteRelaunchResult(
        UpdateRequest request,
        PortableUpdateResultState state,
        string reasonCode,
        bool relaunchSucceeded) =>
        _ = PortableUpdateResultStore.TryWrite(
            request.ResultPath,
            PortableUpdateResultStore.Create(
                state,
                request.Version,
                reasonCode,
                relaunchAttempted: true,
                relaunchSucceeded: relaunchSucceeded));

    private static bool TryParseArguments(string[] args, out UpdateRequest request)
    {
        request = default;
        if (args.Length != PortableUpdaterProtocol.ArgumentCount ||
            !string.Equals(args[0], PortableUpdaterProtocol.ApplyCommand, StringComparison.Ordinal) ||
            string.IsNullOrWhiteSpace(args[1]) ||
            args[2].Length != 64 ||
            !args[2].All(Uri.IsHexDigit) ||
            !ApplicationVersion.TryParse(args[3], out var version) ||
            string.IsNullOrWhiteSpace(args[4]) ||
            !int.TryParse(
                args[5],
                System.Globalization.NumberStyles.None,
                System.Globalization.CultureInfo.InvariantCulture,
                out var processId) ||
            processId <= 0 ||
            string.IsNullOrWhiteSpace(args[6]))
        {
            return false;
        }

        try
        {
            var archive = Path.GetFullPath(args[1]);
            var installationDirectory = Path.GetFullPath(args[4]);
            var resultPath = Path.GetFullPath(args[6]);
            var archiveDirectory = Path.GetDirectoryName(archive);
            if (!File.Exists(archive) || IsReparsePoint(archive) ||
                !Directory.Exists(installationDirectory) ||
                archiveDirectory is null || !Directory.Exists(archiveDirectory) ||
                IsReparsePoint(archiveDirectory) ||
                !string.Equals(Path.GetDirectoryName(resultPath), archiveDirectory, StringComparison.OrdinalIgnoreCase) ||
                !string.Equals(
                    Path.GetFileName(resultPath),
                    PortableUpdateResultStore.ResultFileName,
                    StringComparison.Ordinal) ||
                (File.Exists(resultPath) && IsReparsePoint(resultPath)))
            {
                return false;
            }

            request = new(
                archive,
                args[2],
                version,
                installationDirectory,
                processId,
                resultPath);
            return true;
        }
        catch (Exception exception) when (exception is ArgumentException or
                                           NotSupportedException or
                                           PathTooLongException or
                                           SecurityException or
                                           IOException or
                                           UnauthorizedAccessException)
        {
            return false;
        }
    }

    private static bool WaitForParentExit(int processId)
    {
        try
        {
            using var process = Process.GetProcessById(processId);
            return process.WaitForExit(TimeSpan.FromMinutes(2));
        }
        catch (ArgumentException)
        {
            return true;
        }
        catch (Exception exception) when (exception is InvalidOperationException or Win32Exception)
        {
            return false;
        }
    }

    private static bool TryRelaunch(string installationDirectory)
    {
        try
        {
            if (!PortableUpdateInstaller.TryGetValidatedPackageFile(
                    installationDirectory, "FPVChaseAndTag.exe", out var executable))
            {
                return false;
            }

            using var process = Process.Start(new ProcessStartInfo(executable)
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                WorkingDirectory = installationDirectory,
            });
            return process is not null;
        }
        catch (Exception exception) when (exception is Win32Exception or
                                           InvalidOperationException or
                                           IOException or
                                           UnauthorizedAccessException or
                                           ArgumentException or
                                           NotSupportedException)
        {
            return false;
        }
    }

    private static string FailureReason(Exception exception) => exception switch
    {
        InvalidDataException => "package-validation-failed",
        UnauthorizedAccessException => "access-denied",
        SecurityException => "security-check-failed",
        IOException => "file-operation-failed",
        Win32Exception => "process-operation-failed",
        ArgumentException or NotSupportedException => "invalid-input",
        _ => "unexpected-failure",
    };

    private static bool IsReparsePoint(string path) =>
        (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0;

    private readonly record struct UpdateRequest(
        string ArchivePath,
        string ExpectedSha256,
        ApplicationVersion Version,
        string InstallationDirectory,
        int ApplicationProcessId,
        string ResultPath);
}
