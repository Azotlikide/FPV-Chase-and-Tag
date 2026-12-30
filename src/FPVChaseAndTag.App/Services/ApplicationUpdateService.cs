using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;
using FPVChaseAndTag.Persistence;
using FPVChaseAndTag.Updates;

namespace FPVChaseAndTag.App.Services;

internal sealed class ApplicationUpdateService
{
    private static readonly TimeSpan StartupCheckInterval = TimeSpan.FromHours(12);
    private static readonly HttpClient SharedHttpClient = new(CreateUpdateHttpHandler());

    internal static HttpClientHandler CreateUpdateHttpHandler() => new()
    {
        // Redirects are followed manually by GitHubReleaseClient so every hop
        // is checked against the updater host allowlist.
        AllowAutoRedirect = false,
        CheckCertificateRevocationList = true,
        UseCookies = false,
        AutomaticDecompression = System.Net.DecompressionMethods.All,
    };

    private readonly GitHubReleaseClient _client;
    private readonly GitHubAppDeviceClient _authClient;
    private readonly ApplicationUpdateConfiguration _configuration;
    private readonly string _expectedSignerSha256;

    public ApplicationUpdateService()
    {
        var hasRepository = PublicServiceConfiguration.TryGetGitHubRepository(out var owner, out var repository);
        var hasPinnedSigner = PublicServiceConfiguration.TryGetUpdateSignerSha256(out _expectedSignerSha256);
        if (!hasRepository)
        {
            owner = "Azotlikide";
            repository = "FPV-Chase-and-Tag";
        }
        _configuration = new ApplicationUpdateConfiguration(
            owner,
            repository,
            hasPinnedSigner
                ? "FPVChaseAndTag-Setup.exe"
                : ApplicationUpdateConfiguration.PortableAssetTemplate);
        _client = new GitHubReleaseClient(SharedHttpClient, _configuration);
        _ = PublicServiceConfiguration.TryGetGitHubAppClientId(out var clientId);
        _authClient = new GitHubAppDeviceClient(SharedHttpClient, clientId);
        CurrentVersion = ReadCurrentVersion();
    }

    public ApplicationVersion CurrentVersion { get; }

    public ApplicationUpdateCheckResult? LastResult { get; private set; }

    public static string CurrentApplicationVersion => ReadCurrentVersion().ToString();

    public bool IsConfigured => _configuration.IsConfigured;

    public bool HasGitHubAccess => _configuration.IsConfigured && GitHubUpdateCredentials.Load() is not null;

    public bool CanConnectGitHub => _authClient.IsConfigured;

    public Task<GitHubDeviceChallenge?> BeginGitHubSignInAsync(CancellationToken cancellationToken = default) =>
        _authClient.StartAsync(cancellationToken);

    public async Task<ApplicationUpdateCheckResult> CompleteGitHubSignInAsync(
        GitHubDeviceChallenge challenge,
        CancellationToken cancellationToken = default)
    {
        var tokens = await _authClient.CompleteAsync(challenge, cancellationToken).ConfigureAwait(false);
        if (tokens is null)
            return new(ApplicationUpdateState.AuthenticationRequired, TechnicalReason: "github-sign-in-incomplete");
        var result = await _client.CheckLatestAsync(CurrentVersion, tokens.AccessToken, cancellationToken).ConfigureAwait(false);
        if (result.State is ApplicationUpdateState.UpToDate or ApplicationUpdateState.Available)
        {
            if (!GitHubUpdateCredentials.Save(tokens))
                return new(ApplicationUpdateState.AuthenticationRequired, TechnicalReason: "credential-save-failed");
            LastResult = result;
        }
        return result;
    }

    public void DisconnectGitHub()
    {
        GitHubUpdateCredentials.Delete();
        LastResult = null;
    }

    public Uri? RepositoryPage => IsConfigured
        ? new Uri($"https://github.com/{Uri.EscapeDataString(_configuration.RepositoryOwner)}/{Uri.EscapeDataString(_configuration.RepositoryName)}")
        : null;

    public static bool TryConsumeLatestPortableUpdateResult(out PortableUpdateResult? result) =>
        TryConsumeLatestPortableUpdateResult(
            Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "FPVChaseAndTag",
                "Updates"),
            out result);

    internal static bool TryConsumeLatestPortableUpdateResult(
        string updatesRoot,
        out PortableUpdateResult? result)
    {
        result = null;
        try
        {
            var root = new DirectoryInfo(Path.GetFullPath(updatesRoot));
            if (!root.Exists || root.Attributes.HasFlag(FileAttributes.ReparsePoint))
            {
                return false;
            }

            var candidates = root.EnumerateDirectories()
                .Where(directory => !directory.Attributes.HasFlag(FileAttributes.ReparsePoint))
                .Take(128)
                .Select(directory => new FileInfo(Path.Combine(
                    directory.FullName,
                    PortableUpdateResultStore.ResultFileName)))
                .Where(file => file.Exists && file.Length is > 0 and <= 4096 &&
                    !file.Attributes.HasFlag(FileAttributes.ReparsePoint))
                .OrderByDescending(file => file.LastWriteTimeUtc)
                .ToArray();

            foreach (var candidate in candidates)
            {
                if (!PortableUpdateResultStore.TryConsume(candidate.FullName, out var parsed) ||
                    parsed is null)
                {
                    continue;
                }

                var now = DateTimeOffset.UtcNow;
                if (parsed.RecordedAtUtc < now.AddDays(-30) ||
                    parsed.RecordedAtUtc > now.AddMinutes(5))
                {
                    continue;
                }

                result ??= parsed;
            }
            return result is not null;
        }
        catch (Exception exception) when (exception is IOException or
                                           UnauthorizedAccessException or
                                           ArgumentException or
                                           NotSupportedException)
        {
            return false;
        }
    }

    public async Task<ApplicationUpdateCheckResult> CheckAsync(
        bool manual,
        CancellationToken cancellationToken = default)
    {
        if (!IsConfigured)
        {
            return new(ApplicationUpdateState.NotConfigured);
        }

        var state = ApplicationUpdateStateStore.Load();
        if (!manual && state.LastSuccessfulCheckUtc is { } checkedAt &&
            DateTimeOffset.UtcNow - checkedAt < StartupCheckInterval)
        {
            return new(ApplicationUpdateState.UpToDate, TechnicalReason: "startup-check-throttled");
        }

        var result = await _client.CheckLatestAsync(CurrentVersion, cancellationToken: cancellationToken).ConfigureAwait(false);
        if (result.State is ApplicationUpdateState.AuthenticationRequired or ApplicationUpdateState.RateLimited)
        {
            var accessToken = await GetAccessTokenAsync(cancellationToken).ConfigureAwait(false);
            if (accessToken is not null)
                result = await _client.CheckLatestAsync(CurrentVersion, accessToken, cancellationToken).ConfigureAwait(false);
        }
        LastResult = result;
        if (result.State is ApplicationUpdateState.UpToDate or ApplicationUpdateState.Available)
        {
            ApplicationUpdateStateStore.Save(new(DateTimeOffset.UtcNow));
        }
        return result;
    }

    public async Task<ApplicationUpdateDownloadResult> DownloadAndLaunchAsync(
        ApplicationReleaseInfo release,
        IProgress<double>? progress = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(release);
        if (release.AssetName.EndsWith(".zip", StringComparison.Ordinal) && !IsPortableInstallation())
            return new(false, TechnicalReason: "portable-installation-required");
        var destination = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "FPVChaseAndTag",
            "Updates",
            release.Version.ToString());
        var accessToken = release.RequiresAuthentication
            ? await GetAccessTokenAsync(cancellationToken).ConfigureAwait(false)
            : null;
        var download = await _client.DownloadInstallerAsync(
            release,
            destination,
            progress,
            accessToken,
            cancellationToken).ConfigureAwait(false);
        if (!download.Succeeded || string.IsNullOrWhiteSpace(download.InstallerPath))
        {
            return download;
        }

        if (release.AssetName.EndsWith(".zip", StringComparison.Ordinal))
        {
            return await LaunchPortableUpdaterAsync(
                release,
                download.InstallerPath,
                destination,
                cancellationToken).ConfigureAwait(false);
        }

        if (!ValidateInstallerForLaunch(
                download.InstallerPath,
                _expectedSignerSha256,
                InstallerAuthenticodeVerifier.IsTrusted))
        {
            return new(false, TechnicalReason: "installer-signature-invalid");
        }

        try
        {
            // Re-open and revalidate immediately before shell execution. This
            // closes the ordinary verify/use window for a replaced file.
            if (!ValidateInstallerForLaunch(
                    download.InstallerPath,
                    _expectedSignerSha256,
                    InstallerAuthenticodeVerifier.IsTrusted))
            {
                return new(false, TechnicalReason: "installer-signature-changed-before-launch");
            }
            _ = Process.Start(new ProcessStartInfo(download.InstallerPath)
            {
                UseShellExecute = true,
                WorkingDirectory = destination,
            });
            return download;
        }
        catch (Exception exception) when (exception is System.ComponentModel.Win32Exception or
                                           InvalidOperationException or IOException)
        {
            return new(false, download.InstallerPath, $"installer-launch-failed:{exception.GetType().Name}");
        }
    }

    private async Task<string?> GetAccessTokenAsync(CancellationToken cancellationToken)
    {
        var tokens = GitHubUpdateCredentials.Load();
        if (tokens is null) return null;
        if (tokens.AccessExpiresUtc > DateTimeOffset.UtcNow.AddMinutes(2)) return tokens.AccessToken;
        if (tokens.RefreshExpiresUtc <= DateTimeOffset.UtcNow)
        {
            GitHubUpdateCredentials.Delete();
            return null;
        }
        try
        {
            var refreshed = await _authClient.RefreshAsync(tokens.RefreshToken, cancellationToken).ConfigureAwait(false);
            return refreshed is not null && GitHubUpdateCredentials.Save(refreshed)
                ? refreshed.AccessToken : null;
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return null;
        }
        catch (Exception exception) when (exception is HttpRequestException or IOException or InvalidDataException or JsonException)
        {
            return null;
        }
    }

    private static async Task<ApplicationUpdateDownloadResult> LaunchPortableUpdaterAsync(
        ApplicationReleaseInfo release,
        string archivePath,
        string destination,
        CancellationToken cancellationToken)
    {
        var installationDirectory = AppContext.BaseDirectory;
        if (!IsPortableInstallation())
            return new(false, archivePath, "portable-installation-required");

        const string updaterFileName = "FPVChaseAndTag.Updater.exe";
        if (!PortableUpdateInstaller.TryGetValidatedPackageFile(
                installationDirectory,
                updaterFileName,
                out var sourceUpdater))
        {
            return new(false, archivePath, "updater-launch-failed:helper-invalid");
        }

        Process? helper = null;
        try
        {
            Directory.CreateDirectory(destination);
            var helperPath = Path.Combine(destination, updaterFileName);
            var temporaryHelper = Path.Combine(
                destination,
                $".{updaterFileName}.{Guid.NewGuid():N}.tmp");
            try
            {
                File.Copy(sourceUpdater, temporaryHelper, overwrite: false);
                // Revalidate the installed package after the copy. This keeps
                // a local replacement of the source helper from turning the
                // copy/hash check into a comparison between two altered files.
                if (!PortableUpdateInstaller.TryGetValidatedPackageFile(
                        installationDirectory,
                        updaterFileName,
                        out var revalidatedUpdater) ||
                    !string.Equals(
                        sourceUpdater,
                        revalidatedUpdater,
                        StringComparison.OrdinalIgnoreCase) ||
                    !FilesMatch(revalidatedUpdater, temporaryHelper))
                {
                    return new(false, archivePath, "updater-launch-failed:helper-copy-mismatch");
                }
                File.Move(temporaryHelper, helperPath, overwrite: true);
            }
            finally
            {
                try { File.Delete(temporaryHelper); }
                catch (Exception exception) when (exception is IOException or UnauthorizedAccessException) { }
            }

            var resultPath = Path.Combine(destination, PortableUpdateResultStore.ResultFileName);
            _ = PortableUpdateResultStore.TryConsume(resultPath, out _);
            var start = new ProcessStartInfo(helperPath)
            {
                UseShellExecute = false,
                WorkingDirectory = destination,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
            };
            foreach (var argument in new[]
            {
                PortableUpdaterProtocol.ApplyCommand,
                archivePath,
                release.AssetSha256,
                release.Version.ToString(),
                installationDirectory,
                Environment.ProcessId.ToString(System.Globalization.CultureInfo.InvariantCulture),
                resultPath,
            })
                start.ArgumentList.Add(argument);

            helper = Process.Start(start);
            if (helper is null)
            {
                return new(false, archivePath, "updater-launch-failed:no-process");
            }

            using var readinessCancellation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            readinessCancellation.CancelAfter(TimeSpan.FromSeconds(15));
            string? readiness;
            try
            {
                readiness = await helper.StandardOutput
                    .ReadLineAsync(readinessCancellation.Token)
                    .ConfigureAwait(false);
                await Task.Delay(TimeSpan.FromMilliseconds(250), readinessCancellation.Token)
                    .ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                StopUnreadyHelper(helper);
                _ = PortableUpdateResultStore.TryConsume(resultPath, out _);
                cancellationToken.ThrowIfCancellationRequested();
                return new(false, archivePath, "updater-launch-failed:readiness-timeout");
            }

            helper.Refresh();
            if (!string.Equals(readiness, PortableUpdaterProtocol.ReadyMessage, StringComparison.Ordinal) ||
                helper.HasExited)
            {
                StopUnreadyHelper(helper);
                _ = PortableUpdateResultStore.TryConsume(resultPath, out _);
                return new(false, archivePath, "updater-launch-failed:readiness-invalid");
            }

            return new(true, archivePath);
        }
        catch (Exception exception) when (exception is System.ComponentModel.Win32Exception or
                                           InvalidOperationException or IOException or UnauthorizedAccessException)
        {
            return new(false, archivePath, $"updater-launch-failed:{exception.GetType().Name}");
        }
        finally
        {
            helper?.Dispose();
        }
    }

    private static bool FilesMatch(string first, string second)
    {
        var firstInfo = new FileInfo(first);
        var secondInfo = new FileInfo(second);
        if (!firstInfo.Exists || !secondInfo.Exists || firstInfo.Length != secondInfo.Length)
        {
            return false;
        }
        using var firstStream = File.OpenRead(first);
        using var secondStream = File.OpenRead(second);
        return CryptographicOperations.FixedTimeEquals(
            SHA256.HashData(firstStream),
            SHA256.HashData(secondStream));
    }

    private static void StopUnreadyHelper(Process helper)
    {
        try
        {
            if (!helper.HasExited)
            {
                helper.Kill(entireProcessTree: true);
                _ = helper.WaitForExit(TimeSpan.FromSeconds(5));
            }
        }
        catch (Exception exception) when (exception is InvalidOperationException or
                                           System.ComponentModel.Win32Exception or
                                           NotSupportedException)
        {
            // The main application remains open because readiness was not established.
        }
    }

    private static bool IsPortableInstallation() =>
        !string.IsNullOrWhiteSpace(Environment.ProcessPath) &&
        string.Equals(Path.GetFileName(Environment.ProcessPath), "FPVChaseAndTag.exe", StringComparison.OrdinalIgnoreCase) &&
        File.Exists(Path.Combine(AppContext.BaseDirectory, "MANIFEST.json"));

    internal static bool ValidateInstallerForLaunch(
        string path,
        string expectedSignerSha256,
        Func<string, string, bool> verifier)
    {
        ArgumentNullException.ThrowIfNull(verifier);
        if (IsRegularInstaller(path) && verifier(path, expectedSignerSha256))
        {
            return true;
        }

        DeleteRejectedInstaller(path);
        return false;
    }

    private static bool IsRegularInstaller(string path)
    {
        try
        {
            var info = new FileInfo(path);
            return info.Exists && info.Length is > 0 and <= GitHubReleaseClient.MaximumInstallerBytes &&
                   !info.Attributes.HasFlag(FileAttributes.Directory) &&
                   !info.Attributes.HasFlag(FileAttributes.ReparsePoint);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return false;
        }
    }

    private static void DeleteRejectedInstaller(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException)
        {
            // The installer remains unlaunched and the failure remains explicit.
        }
    }

    private static ApplicationVersion ReadCurrentVersion()
    {
        var assembly = typeof(ApplicationUpdateService).Assembly;
        var informational = assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()
            ?.InformationalVersion.Split('+', 2)[0];
        if (ApplicationVersion.TryParse(informational, out var parsed))
        {
            return parsed;
        }

        var version = assembly.GetName().Version;
        return version is null
            ? new ApplicationVersion(0, 0, 0)
            : new ApplicationVersion(
                Math.Clamp(version.Major, 0, 999),
                Math.Clamp(version.Minor, 0, 999),
                Math.Clamp(Math.Max(version.Build, 0), 0, 999));
    }
}

internal sealed record ApplicationUpdateStateDocument(DateTimeOffset? LastSuccessfulCheckUtc = null);

internal static class ApplicationUpdateStateStore
{
    private const int MaximumBytes = 4096;

    public static ApplicationUpdateStateDocument Load()
    {
        var path = GetPath();
        try
        {
            var persisted = BoundedJsonFile.Read(
                path,
                MaximumBytes,
                maximumDepth: 8,
                quarantineInvalid: false);
            if (persisted.Status != BoundedJsonFileStatus.Loaded || persisted.Utf8Json is null)
            {
                return new();
            }
            return JsonSerializer.Deserialize<ApplicationUpdateStateDocument>(persisted.Utf8Json) ?? new();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException)
        {
            return new();
        }
    }

    public static void Save(ApplicationUpdateStateDocument state)
    {
        var path = GetPath();
        try
        {
            var bytes = JsonSerializer.SerializeToUtf8Bytes(state);
            if (bytes.Length > MaximumBytes)
            {
                return;
            }
            AtomicFile.WriteAllBytes(path, bytes, MaximumBytes);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // Update checks are optional and must never prevent application startup.
        }
    }

    private static string GetPath() => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "FPVChaseAndTag",
        "application-update-state.json");
}
