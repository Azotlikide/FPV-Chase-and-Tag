using System.Diagnostics;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace FPVChaseAndTag.Installation;

public sealed partial class TelemetryInstallationManager
{
    public const string CurrentInstallerVersion = "0.8.10";
    public const string SteamAppId = "1682970";
    public const string ApprovedGameBuildId = "26145167";
    public const string ApprovedGameExecutableSha256 =
        "7ADECB40BA7D89829B5B280343C8BE0BBD27C29F6C6249EEE39975D14060A38C";

    private const string ApprovedTelemetryModuleSha256 =
        "C025B47BBA7ECB7BCA652FCF84223474734AF330C03D0ABB22D1BC36A058E889";
    private const string ApprovedUe4ssArchiveSha256 =
        "4B47D4BCEDDD2F561A4E395BFA00924CCFC945AF576A2D0C613E6537846C57EC";
    private static readonly Dictionary<string, string> RecognizedPriorTelemetryModuleVersions =
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["A06DE444E541710E0552593644B46B4808E3C34EA6D5172A86CBFBE639A549E4"] = "0.6.0",
            ["295A4BA288538796FC36AAE220D260F63037DB2B92C70C2609BAD865CAA2DEB2"] = "0.7.1",
            ["CDD76B18BED57A0FCDADA4F383A1A153FB92CA7B6699C4FA6368B0F36FA292C4"] = "0.8.0",
            ["6FB3E5F8E70859C586690450597C7839BB810497EB817B5ACAE8BE448FE8E60E"] = "0.8.0",
            ["6924DF65EBBBD0E808E3FBC7A852AC3E3254C6D0A1C2227ABBBFBD376E128EDD"] = "0.8.0",
            ["59FC8D0878838F0E977ABB79B9C1F321A3B4D2296ED17229956C648EED3A8FEC"] = "0.8.1",
            ["3F4C73D951446E20DEA0D2334D314612B165C4F053A96BD9CCCE85C9D216F4F9"] = "0.8.2",
            ["CEFD63C579073629C99F2DDC46D64BB57BA7B12EDDF9207FBFBF8940F9274E84"] = "0.8.3",
            ["CB97D646180535491AAAE9BEF6871E3A8FBCDDC08D03BA0F3A38FE2580B924CC"] = "0.8.4",
            ["D5B8ABE23F6AE37687B1E52132A0A5525C29B765C5EA4C6A53A978AF55994B05"] = "0.8.5",
            ["EA2E9DE8E3FB8263AAC12AE68F19645ADD567ACA1968DE5D084963B0F2382270"] = "0.8.6",
            ["2AF0BB5F5083B23372A97F433EE7B2138B3673738A6906C518D17FD72290D6BE"] = "0.8.7",
            ["CA84D8847E45181DAB61A401E66E59149218E243A3B92910616177615A235343"] = "0.8.8",
            ["5B36983F22019E3EB5B232D14B163268F56488369EEB8C6ADF2AB3571E48D4C7"] = "0.8.9",
        };
    private static readonly InstallationIntegrityPolicy ProductionIntegrityPolicy = new(
        ApprovedGameExecutableSha256,
        ApprovedGameBuildId,
        ApprovedTelemetryModuleSha256,
        RecognizedPriorTelemetryModuleVersions,
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["dwmapi.dll"] = "CE596412BEFA68C30B7F88F65BEB77D9BDAD55E9B96A276A5A9CF690C63F24BB",
            ["UE4SS.dll"] = "8AC18FBFFC1EF96B0662D4A2D537B3F224C26D65CAABA7989A9404C566102B26",
            ["UE4SS-settings.ini"] = "B3A9A1EB5B11F93413CD1C64278CDCDF5C6099601EAF2D8056DA39B289A0914B",
        });

    private static readonly PayloadFile TelemetryModulePayload =
        new("mods/FPVChaseAndTagTelemetry/scripts/main.lua", 24_426, "C025B47BBA7ECB7BCA652FCF84223474734AF330C03D0ABB22D1BC36A058E889");
    private static readonly PayloadFile Ue4ssArchivePayload =
        new("artifacts/downloads/UE4SS_v3.0.1.zip", 5_523_402, "4B47D4BCEDDD2F561A4E395BFA00924CCFC945AF576A2D0C613E6537846C57EC");
    private static readonly PayloadFile[] PayloadFiles =
    [
        new("tools/install-telemetry-mod.ps1", 19_990, "AF84ECC7D1B397C588BDA9D7D14FDBD2E3CBA279E91AFE105DA3D475E40C7F01"),
        new("tools/uninstall-telemetry-mod.ps1", 24_627, "CA61178A5BC55BB47DF5EE395AA46EDF727317A9B206DAA4C472E314516EC56B"),
        TelemetryModulePayload,
        Ue4ssArchivePayload,
    ];
    private static readonly PayloadFile[] UninstallPayloadFiles = [PayloadFiles[1]];
    private static readonly JsonSerializerOptions IndentedJsonOptions = new() { WriteIndented = true };
    private static readonly SemaphoreSlim InstallationOperationGate = new(1, 1);
    private static readonly TimeSpan InterprocessLockTimeout = TimeSpan.FromSeconds(30);
    private const int MaximumCapturedScriptCharactersPerStream = 16 * 1024;

    private readonly string _packageRoot;

    public TelemetryInstallationManager(string? packageRoot = null)
    {
        _packageRoot = Path.GetFullPath(packageRoot ?? Path.Combine(AppContext.BaseDirectory, "InstallerPayload"));
    }

    private static string LocalRoot => Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
    private static string StateRoot => GetTestOverride(
        "FPVCT_TEST_INSTALL_STATE_ROOT",
        Path.Combine(LocalRoot, "FPVChaseAndTag", "Install"));
    private static string ManifestPath => Path.Combine(StateRoot, "install-manifest.json");
    private static string StagingBase => GetTestOverride(
        "FPVCT_TEST_INSTALLER_STAGING_ROOT",
        Path.Combine(LocalRoot, "FPVChaseAndTag", "InstallerPayload"));
    private static string StagingRoot => Path.Combine(StagingBase, CurrentInstallerVersion);

    public static TelemetryInstallationStatus GetStatus() => GetStatusCore(ProductionIntegrityPolicy);

    public static Task<TelemetryInstallationStatus> GetStatusAsync(CancellationToken cancellationToken = default) =>
        Task.Run(GetStatus, cancellationToken);

    /// <summary>
    /// Reads the installation state with a short, bounded retry only for
    /// startup states that can be caused by a transient manifest read. Real
    /// integrity failures are returned immediately and are never hidden.
    /// </summary>
    public static Task<TelemetryInstallationStatus> GetStableStartupStatusAsync(
        CancellationToken cancellationToken = default) =>
        StabilizeStartupStatusAsync(
            token => GetStatusAsync(token),
            static (delay, token) => Task.Delay(delay, token),
            maximumAttempts: 3,
            retryDelay: TimeSpan.FromMilliseconds(120),
            cancellationToken);

    internal static async Task<TelemetryInstallationStatus> StabilizeStartupStatusAsync(
        Func<CancellationToken, Task<TelemetryInstallationStatus>> readStatusAsync,
        Func<TimeSpan, CancellationToken, Task> delayAsync,
        int maximumAttempts,
        TimeSpan retryDelay,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(readStatusAsync);
        ArgumentNullException.ThrowIfNull(delayAsync);
        ArgumentOutOfRangeException.ThrowIfLessThan(maximumAttempts, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(retryDelay, TimeSpan.Zero);

        TelemetryInstallationStatus? status = null;
        for (var attempt = 1; attempt <= maximumAttempts; attempt++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            status = await readStatusAsync(cancellationToken).ConfigureAwait(false);
            if (!IsTransientStartupStatus(status) || attempt == maximumAttempts)
            {
                return status;
            }
            await delayAsync(retryDelay, cancellationToken).ConfigureAwait(false);
        }

        return status!;
    }

    private static bool IsTransientStartupStatus(TelemetryInstallationStatus status) =>
        status.State == TelemetryInstallationState.NotInstalled ||
        status.State == TelemetryInstallationState.NeedsRepair &&
        string.Equals(status.FailureCode, "manifest-read-failed", StringComparison.Ordinal);

    internal static TelemetryInstallationStatus GetStatusForTest(
        string approvedGameExecutableSha256,
        string approvedGameBuildId,
        string approvedTelemetryModuleSha256,
        string approvedDwmapiSha256,
        string approvedUe4ssSha256,
        string approvedUe4ssSettingsSha256,
        string? recognizedPriorTelemetryModuleSha256 = null,
        string? recognizedPriorTelemetryInstallerVersion = null)
    {
        if (!IsSha256(approvedGameExecutableSha256) ||
            !IsSha256(approvedTelemetryModuleSha256) ||
            !IsSha256(approvedDwmapiSha256) ||
            !IsSha256(approvedUe4ssSha256) ||
            !IsSha256(approvedUe4ssSettingsSha256) ||
            string.IsNullOrWhiteSpace(approvedGameBuildId) ||
            (recognizedPriorTelemetryModuleSha256 is not null &&
             (!IsSha256(recognizedPriorTelemetryModuleSha256) ||
              string.IsNullOrWhiteSpace(recognizedPriorTelemetryInstallerVersion))))
        {
            throw new ArgumentException("invalid-approved-game-build");
        }
        return GetStatusCore(new InstallationIntegrityPolicy(
            approvedGameExecutableSha256.ToUpperInvariant(),
            approvedGameBuildId,
            approvedTelemetryModuleSha256.ToUpperInvariant(),
            recognizedPriorTelemetryModuleSha256 is null
                ? new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                : new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                {
                    [recognizedPriorTelemetryModuleSha256.ToUpperInvariant()] =
                        recognizedPriorTelemetryInstallerVersion!,
                },
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["dwmapi.dll"] = approvedDwmapiSha256.ToUpperInvariant(),
                ["UE4SS.dll"] = approvedUe4ssSha256.ToUpperInvariant(),
                ["UE4SS-settings.ini"] = approvedUe4ssSettingsSha256.ToUpperInvariant(),
            }));
    }

    private static TelemetryInstallationStatus GetStatusCore(InstallationIntegrityPolicy integrityPolicy)
    {
        try
        {
            var info = new FileInfo(ManifestPath);
            if (!info.Exists)
            {
                return new(TelemetryInstallationState.NotInstalled, null, null, IsGameRunning());
            }

            if (info.Length is <= 0 or > 1_048_576 || info.Attributes.HasFlag(FileAttributes.ReparsePoint))
            {
                return new(TelemetryInstallationState.NeedsRepair, null, null, IsGameRunning(), "manifest-invalid");
            }

            using var document = JsonDocument.Parse(File.ReadAllBytes(info.FullName), new JsonDocumentOptions
            {
                AllowTrailingCommas = false,
                CommentHandling = JsonCommentHandling.Disallow,
                MaxDepth = 16,
            });
            var root = document.RootElement;
            if (!root.TryGetProperty("schemaVersion", out var schema) ||
                schema.ValueKind != JsonValueKind.Number || !schema.TryGetInt32(out var schemaVersion) || schemaVersion != 1 ||
                !root.TryGetProperty("application", out var application) || application.GetString() != "FPV Chase & Tag")
            {
                return new(TelemetryInstallationState.NeedsRepair, null, null, IsGameRunning(), "manifest-identity-invalid");
            }

            var installedVersion = root.TryGetProperty("installerVersion", out var installerVersion)
                ? installerVersion.GetString()
                : null;
            var buildId = root.TryGetProperty("game", out var game) && game.TryGetProperty("buildId", out var build)
                ? build.GetString()
                : null;
            if (!root.TryGetProperty("game", out game) ||
                !game.TryGetProperty("binaryDirectory", out var binaryDirectoryProperty) ||
                string.IsNullOrWhiteSpace(binaryDirectoryProperty.GetString()))
            {
                return new(TelemetryInstallationState.NeedsRepair, installedVersion, buildId, IsGameRunning(), "game-path-missing");
            }
            var binaryDirectory = Path.GetFullPath(binaryDirectoryProperty.GetString()!);
            if (!Directory.Exists(binaryDirectory) || File.GetAttributes(binaryDirectory).HasFlag(FileAttributes.ReparsePoint))
            {
                return new(TelemetryInstallationState.NeedsRepair, installedVersion, buildId, IsGameRunning(), "game-path-invalid");
            }
            if (!game.TryGetProperty("executableSha256", out var executableHashProperty) ||
                executableHashProperty.GetString() is not { } expectedExecutableHash ||
                !IsSha256(expectedExecutableHash))
            {
                return new(TelemetryInstallationState.NeedsRepair, installedVersion, buildId, IsGameRunning(), "game-hash-missing");
            }
            var executable = new FileInfo(Path.Combine(binaryDirectory, "Uncrashed-Win64-Shipping.exe"));
            if (!executable.Exists || executable.Length is <= 0 or > 536_870_912 ||
                executable.Attributes.HasFlag(FileAttributes.ReparsePoint))
            {
                return new(TelemetryInstallationState.NeedsRepair, installedVersion, buildId, IsGameRunning(), "game-executable-invalid");
            }
            var approvedGameBuildUpdate = !string.Equals(
                buildId,
                integrityPolicy.GameBuildId,
                StringComparison.Ordinal);
            using (var executableStream = executable.OpenRead())
            {
                var actualExecutableHash = Convert.ToHexString(SHA256.HashData(executableStream));
                if (!string.Equals(actualExecutableHash, integrityPolicy.GameExecutableSha256,
                        StringComparison.Ordinal))
                {
                    return new(TelemetryInstallationState.CompatibilityReviewRequired, installedVersion, buildId,
                        IsGameRunning(), "game-build-changed");
                }
                if (!string.Equals(actualExecutableHash, expectedExecutableHash, StringComparison.OrdinalIgnoreCase))
                {
                    approvedGameBuildUpdate = true;
                }
                buildId = integrityPolicy.GameBuildId;
            }
            if (!root.TryGetProperty("telemetry", out var telemetry) ||
                !telemetry.TryGetProperty("outputPath", out var outputPathProperty) ||
                string.IsNullOrWhiteSpace(outputPathProperty.GetString()))
            {
                return new(TelemetryInstallationState.NeedsRepair, installedVersion, buildId, IsGameRunning(), "telemetry-path-missing");
            }

            var outputPath = Path.GetFullPath(outputPathProperty.GetString()!);
            var expectedOutputPath = Path.GetFullPath(Path.Combine(binaryDirectory, "Mods", "FPVChaseAndTagTelemetry",
                "Scripts", "uncrashed-v2.bin"));
            var legacyOutputPath = Path.GetFullPath(Path.Combine(binaryDirectory, "Mods", "FPVChaseAndTagTelemetry",
                "Scripts", "uncrashed-v1.bin"));
            var legacyTelemetryProtocol = string.Equals(
                outputPath,
                legacyOutputPath,
                StringComparison.OrdinalIgnoreCase);
            if (!string.Equals(outputPath, expectedOutputPath, StringComparison.OrdinalIgnoreCase) &&
                !legacyTelemetryProtocol ||
                !IsContainedPath(binaryDirectory, outputPath))
            {
                return new(TelemetryInstallationState.NeedsRepair, installedVersion, buildId, IsGameRunning(), "telemetry-path-invalid");
            }
            var protocol = 0;
            var recordedFileSize = 0;
            var hasProtocol = telemetry.TryGetProperty("protocol", out var protocolProperty) &&
                              protocolProperty.TryGetInt32(out protocol);
            var hasFileSize = telemetry.TryGetProperty("fileSize", out var fileSizeProperty) &&
                              fileSizeProperty.TryGetInt32(out recordedFileSize);
            if (legacyTelemetryProtocol
                    ? hasProtocol && protocol != 1 || hasFileSize && recordedFileSize != 256
                    : !hasProtocol || protocol != 2 || !hasFileSize || recordedFileSize != 1024)
            {
                return new(TelemetryInstallationState.NeedsRepair, installedVersion, buildId, IsGameRunning(),
                    "telemetry-protocol-invalid");
            }
            var outputInfo = new FileInfo(outputPath);
            var expectedOutputLength = legacyTelemetryProtocol
                ? 256
                : 1024;
            if (!outputInfo.Exists || outputInfo.Length != expectedOutputLength ||
                outputInfo.Attributes.HasFlag(FileAttributes.ReparsePoint))
            {
                return new(TelemetryInstallationState.NeedsRepair, installedVersion, buildId, IsGameRunning(), "telemetry-file-invalid");
            }

            var managedFiles = ValidateManagedFiles(root, binaryDirectory, integrityPolicy);
            if (!managedFiles.IsValid ||
                managedFiles.PriorInstallerVersion is not null &&
                !string.Equals(installedVersion, managedFiles.PriorInstallerVersion, StringComparison.Ordinal))
            {
                return new(TelemetryInstallationState.NeedsRepair, installedVersion, buildId, IsGameRunning(), "managed-file-drift");
            }

            var state = managedFiles.PriorInstallerVersion is not null || approvedGameBuildUpdate || legacyTelemetryProtocol
                ? TelemetryInstallationState.UpdateAvailable
                : TelemetryInstallationState.Ready;
            var failureCode = managedFiles.ManifestRecordRecoveryRequired
                ? "telemetry-manifest-update-recovery"
                : managedFiles.PriorInstallerVersion is not null
                ? "telemetry-module-update-available"
                : legacyTelemetryProtocol
                    ? "telemetry-protocol-update-available"
                : state == TelemetryInstallationState.UpdateAvailable
                    ? "telemetry-component-update-available"
                    : null;
            var reportedInstalledVersion = state == TelemetryInstallationState.Ready
                ? CurrentInstallerVersion
                : installedVersion;
            return new(state, reportedInstalledVersion, buildId, IsGameRunning(), failureCode);
        }
        catch (Exception exception) when (exception is JsonException or IOException or UnauthorizedAccessException or
                                           InvalidOperationException or ArgumentException or NotSupportedException)
        {
            return new(TelemetryInstallationState.NeedsRepair, null, null, IsGameRunning(), "manifest-read-failed");
        }
    }

    public Task InstallAsync(bool consentGranted, IProgress<TelemetrySetupProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        RequireConsent(consentGranted);
        return RunSerializedOperationAsync(
            () => InstallAtCoreAsync(null, consentGranted, progress, cancellationToken),
            cancellationToken);
    }

    public Task InstallAsync(string? gameDirectory, bool consentGranted,
        IProgress<TelemetrySetupProgress>? progress = null, CancellationToken cancellationToken = default)
    {
        RequireConsent(consentGranted);
        return RunSerializedOperationAsync(
            () => InstallAtCoreAsync(gameDirectory, consentGranted, progress, cancellationToken),
            cancellationToken);
    }

    public Task UpdateAsync(bool consentGranted, IProgress<TelemetrySetupProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        RequireConsent(consentGranted);
        return RunSerializedOperationAsync(
            () => UpdateCoreAsync(consentGranted, progress, cancellationToken),
            cancellationToken);
    }

    private async Task UpdateCoreAsync(bool consentGranted, IProgress<TelemetrySetupProgress>? progress,
        CancellationToken cancellationToken)
    {
        RequireConsent(consentGranted);
        EnsureGameClosed();
        var status = await GetStatusAsync(cancellationToken).ConfigureAwait(false);
        switch (ResolveSetupActionForIntent(TelemetrySetupAction.Update, status))
        {
            case TelemetrySetupAction.Blocked:
                throw new InvalidOperationException("compatibility-review-required");
            case TelemetrySetupAction.None:
                progress?.Report(new(100, "installed"));
                return;
            case TelemetrySetupAction.Update:
                await UpdateTelemetryModuleAsync(progress, cancellationToken).ConfigureAwait(false);
                return;
            default:
                throw new InvalidOperationException("telemetry-setup-state-invalid");
        }
    }

    public Task RepairAsync(bool consentGranted, IProgress<TelemetrySetupProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        RequireConsent(consentGranted);
        return RunSerializedOperationAsync(
            () => RepairCoreAsync(consentGranted, progress, cancellationToken),
            cancellationToken);
    }

    private async Task RepairCoreAsync(bool consentGranted, IProgress<TelemetrySetupProgress>? progress,
        CancellationToken cancellationToken)
    {
        RequireConsent(consentGranted);
        EnsureGameClosed();
        var status = await GetStatusAsync(cancellationToken).ConfigureAwait(false);
        switch (ResolveSetupActionForIntent(TelemetrySetupAction.Repair, status))
        {
            case TelemetrySetupAction.Blocked:
                throw new InvalidOperationException("compatibility-review-required");
            case TelemetrySetupAction.Repair:
                await ReinstallManagedTelemetryAsync(progress, cancellationToken).ConfigureAwait(false);
                return;
            default:
                throw new InvalidOperationException("telemetry-setup-state-invalid");
        }
    }

    private async Task ReinstallManagedTelemetryAsync(
        IProgress<TelemetrySetupProgress>? progress,
        CancellationToken cancellationToken)
    {
        progress?.Report(new(5, "detecting"));
        var gameDirectory = await Task.Run(() => ResolveGameDirectory(null), cancellationToken).ConfigureAwait(false);
        progress?.Report(new(10, "verifying"));
        var stage = await StageVerifiedPayloadAsync(PayloadFiles, progress, 10, 38, cancellationToken, allowArchiveDownload: true)
            .ConfigureAwait(false);
        progress?.Report(new(42, "removing"));
        EnsureGameClosed();
        await RunPowerShellAsync(
            Path.Combine(stage, "tools", "uninstall-telemetry-mod.ps1"),
            ["-ManifestPath", ManifestPath, "-ConsentToModifyGame"],
            cancellationToken).ConfigureAwait(false);
        if (File.Exists(ManifestPath))
        {
            throw new InvalidOperationException("telemetry-repair-manifest-remains");
        }
        progress?.Report(new(60, "installing"));
        EnsureGameClosed();
        await RunInstallerPowerShellAsync(stage, gameDirectory, cancellationToken).ConfigureAwait(false);
        progress?.Report(new(100, "installed"));
    }

    private async Task UpdateTelemetryModuleAsync(
        IProgress<TelemetrySetupProgress>? progress,
        CancellationToken cancellationToken)
    {
        progress?.Report(new(10, "verifying"));
        var stage = await StageVerifiedPayloadAsync(
            [TelemetryModulePayload],
            progress,
            10,
            45,
            cancellationToken).ConfigureAwait(false);
        cancellationToken.ThrowIfCancellationRequested();
        EnsureGameClosed();
        if (GetStatus().State != TelemetryInstallationState.UpdateAvailable)
        {
            throw new InvalidOperationException("telemetry-update-state-changed");
        }

        progress?.Report(new(55, "installing"));
        await ApplyTelemetryModuleUpdateAsync(
            Path.Combine(stage, TelemetryModulePayload.RelativePath.Replace('/', Path.DirectorySeparatorChar)),
            TelemetryModulePayload,
            ProductionIntegrityPolicy,
            CurrentInstallerVersion,
            IsGameRunning,
            cancellationToken).ConfigureAwait(false);
        progress?.Report(new(100, "installed"));
    }

    private static async Task ApplyTelemetryModuleUpdateAsync(
        string stagedModulePath,
        PayloadFile modulePayload,
        InstallationIntegrityPolicy integrityPolicy,
        string targetInstallerVersion,
        Func<bool> isGameRunning,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(isGameRunning);
        if (GetStatusCore(integrityPolicy).State != TelemetryInstallationState.UpdateAvailable)
        {
            throw new InvalidOperationException("telemetry-update-state-changed");
        }
        await VerifyRegularFileAsync(stagedModulePath, modulePayload, cancellationToken)
            .ConfigureAwait(false);
        var manifestInfo = new FileInfo(ManifestPath);
        if (!manifestInfo.Exists || manifestInfo.Length is <= 0 or > 1_048_576 ||
            manifestInfo.Attributes.HasFlag(FileAttributes.ReparsePoint))
        {
            throw new InvalidOperationException("telemetry-update-manifest-invalid");
        }

        var originalManifestBytes = await File.ReadAllBytesAsync(manifestInfo.FullName, cancellationToken)
            .ConfigureAwait(false);
        var manifest = JsonNode.Parse(
            originalManifestBytes,
            documentOptions: new JsonDocumentOptions
            {
                AllowTrailingCommas = false,
                CommentHandling = JsonCommentHandling.Disallow,
                MaxDepth = 16,
            }) as JsonObject ?? throw new InvalidOperationException("telemetry-update-manifest-invalid");
        var game = manifest["game"] as JsonObject ??
                   throw new InvalidOperationException("telemetry-update-game-invalid");
        var binaryDirectoryValue = game["binaryDirectory"]?.GetValue<string>();
        if (string.IsNullOrWhiteSpace(binaryDirectoryValue))
        {
            throw new InvalidOperationException("telemetry-update-game-invalid");
        }
        var binaryDirectory = Path.GetFullPath(binaryDirectoryValue);
        var modulePath = Path.GetFullPath(Path.Combine(
            binaryDirectory,
            "Mods",
            "FPVChaseAndTagTelemetry",
            "Scripts",
            "main.lua"));
        var scriptsDirectory = Path.GetDirectoryName(modulePath)!;
        var currentTelemetryPath = Path.GetFullPath(Path.Combine(scriptsDirectory, "uncrashed-v2.bin"));
        var legacyTelemetryPath = Path.GetFullPath(Path.Combine(scriptsDirectory, "uncrashed-v1.bin"));
        if (!IsContainedPath(binaryDirectory, modulePath) || HasReparsePointInPath(binaryDirectory, modulePath))
        {
            throw new InvalidOperationException("telemetry-update-module-path-invalid");
        }
        var telemetry = manifest["telemetry"] as JsonObject ??
                        throw new InvalidOperationException("telemetry-update-manifest-invalid");
        var recordedTelemetryPathValue = telemetry["outputPath"]?.GetValue<string>();
        if (string.IsNullOrWhiteSpace(recordedTelemetryPathValue))
        {
            throw new InvalidOperationException("telemetry-update-output-invalid");
        }
        var recordedTelemetryPath = Path.GetFullPath(recordedTelemetryPathValue);
        var migratingLegacyTelemetry = string.Equals(
            recordedTelemetryPath,
            legacyTelemetryPath,
            StringComparison.OrdinalIgnoreCase);
        if (!migratingLegacyTelemetry && !string.Equals(
                recordedTelemetryPath,
                currentTelemetryPath,
                StringComparison.OrdinalIgnoreCase) ||
            !IsContainedPath(binaryDirectory, recordedTelemetryPath) ||
            HasReparsePointInPath(binaryDirectory, scriptsDirectory))
        {
            throw new InvalidOperationException("telemetry-update-output-invalid");
        }

        var createdFiles = manifest["createdFiles"] as JsonArray ??
                           throw new InvalidOperationException("telemetry-update-manifest-invalid");
        JsonObject? moduleRecord = null;
        foreach (var node in createdFiles)
        {
            if (node is JsonObject candidate &&
                string.Equals(
                    candidate["role"]?.GetValue<string>(),
                    "FPV Chase & Tag telemetry module",
                    StringComparison.Ordinal))
            {
                if (moduleRecord is not null)
                {
                    throw new InvalidOperationException("telemetry-update-module-record-invalid");
                }
                moduleRecord = candidate;
            }
        }
        if (moduleRecord is null ||
            !string.Equals(
                Path.GetFullPath(moduleRecord["path"]?.GetValue<string>() ?? string.Empty),
                modulePath,
                StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("telemetry-update-module-record-invalid");
        }

        var moduleInfo = new FileInfo(modulePath);
        if (!moduleInfo.Exists || moduleInfo.Length is <= 0 or > 1_048_576 ||
            moduleInfo.Attributes.HasFlag(FileAttributes.ReparsePoint))
        {
            throw new InvalidOperationException("telemetry-update-module-invalid");
        }
        string installedModuleHash;
        await using (var moduleStream = OpenSequentialRead(moduleInfo.FullName))
        {
            installedModuleHash = Convert.ToHexString(
                await SHA256.HashDataAsync(moduleStream, cancellationToken).ConfigureAwait(false));
        }
        var recordedModuleHash = moduleRecord["sha256"]?.GetValue<string>();
        var recordedHashIsCurrent = string.Equals(
            recordedModuleHash,
            integrityPolicy.TelemetryModuleSha256,
            StringComparison.OrdinalIgnoreCase);
        var recordedHashIsPrior = recordedModuleHash is not null &&
                                  integrityPolicy.PriorTelemetryModuleVersions.ContainsKey(recordedModuleHash);
        var installedModuleIsCurrent = string.Equals(
            installedModuleHash,
            integrityPolicy.TelemetryModuleSha256,
            StringComparison.OrdinalIgnoreCase);
        var installedModuleMatchesPriorRecord = recordedHashIsPrior &&
                                                string.Equals(
                                                    installedModuleHash,
                                                    recordedModuleHash,
                                                    StringComparison.OrdinalIgnoreCase);
        if (!installedModuleMatchesPriorRecord &&
            !(installedModuleIsCurrent && (recordedHashIsCurrent || recordedHashIsPrior)))
        {
            throw new InvalidOperationException("telemetry-update-module-drift");
        }

        var originalModuleBytes = await File.ReadAllBytesAsync(modulePath, cancellationToken).ConfigureAwait(false);
        cancellationToken.ThrowIfCancellationRequested();
        var manifestTemporary = ManifestPath + ".update-" + Guid.NewGuid().ToString("N");
        var createdCurrentTelemetry = false;
        var moduleReplaced = false;
        var manifestReplaced = false;
        try
        {
            EnsureGameClosed(isGameRunning);
            if (migratingLegacyTelemetry)
            {
                if (File.Exists(currentTelemetryPath))
                {
                    throw new InvalidOperationException("telemetry-update-output-exists");
                }
                await using (var stream = new FileStream(
                    currentTelemetryPath,
                    FileMode.CreateNew,
                    FileAccess.Write,
                    FileShare.ReadWrite,
                    bufferSize: 4096,
                    FileOptions.WriteThrough))
                {
                    stream.SetLength(1024);
                    await stream.FlushAsync(CancellationToken.None).ConfigureAwait(false);
                    stream.Flush(flushToDisk: true);
                }
                createdCurrentTelemetry = true;
            }
            if (!installedModuleIsCurrent)
            {
                await CopyVerifiedFileAsync(
                    stagedModulePath,
                    modulePath,
                    modulePayload,
                    CancellationToken.None).ConfigureAwait(false);
                moduleReplaced = true;
            }
            manifest["installerVersion"] = targetInstallerVersion;
            manifest["updatedAtUtc"] = DateTimeOffset.UtcNow.ToString("o");
            game["buildId"] = integrityPolicy.GameBuildId;
            game["executableSha256"] = integrityPolicy.GameExecutableSha256;
            moduleRecord["sha256"] = integrityPolicy.TelemetryModuleSha256;
            telemetry["protocol"] = 2;
            telemetry["outputPath"] = currentTelemetryPath;
            telemetry["fileSize"] = 1024;
            telemetry["ownedMutableFile"] = createdCurrentTelemetry ||
                (telemetry["ownedMutableFile"] is JsonValue ownership && ownership.TryGetValue<bool>(out var owned) && owned);
            telemetry["location"] = "module-private-runtime-file";
            telemetry["networkAccess"] = false;
            telemetry["controlsDrone"] = false;
            var updatedManifest = JsonSerializer.Serialize(manifest, IndentedJsonOptions) +
                                  Environment.NewLine;
            await File.WriteAllTextAsync(
                manifestTemporary,
                updatedManifest,
                new System.Text.UTF8Encoding(encoderShouldEmitUTF8Identifier: false),
                CancellationToken.None).ConfigureAwait(false);
            EnsureGameClosed(isGameRunning);
            File.Move(manifestTemporary, ManifestPath, overwrite: true);
            manifestReplaced = true;
            if (GetStatusCore(integrityPolicy).State != TelemetryInstallationState.Ready)
            {
                throw new InvalidOperationException("telemetry-update-verification-failed");
            }
        }
        catch
        {
            if (!isGameRunning())
            {
                // Never reopen an unchanged, locked file for writing. This
                // would prevent rollback of the newly created protocol file.
                if (moduleReplaced)
                {
                    await File.WriteAllBytesAsync(modulePath, originalModuleBytes, CancellationToken.None).ConfigureAwait(false);
                }
                if (manifestReplaced)
                {
                    await File.WriteAllBytesAsync(ManifestPath, originalManifestBytes, CancellationToken.None).ConfigureAwait(false);
                }
                if (createdCurrentTelemetry && File.Exists(currentTelemetryPath))
                {
                    var info = new FileInfo(currentTelemetryPath);
                    if (!info.Attributes.HasFlag(FileAttributes.ReparsePoint) && info.Length == 1024)
                    {
                        File.Delete(currentTelemetryPath);
                    }
                }
            }
            throw;
        }
        finally
        {
            if (File.Exists(manifestTemporary))
            {
                File.Delete(manifestTemporary);
            }
        }
    }

    public Task RemoveAsync(bool consentGranted, IProgress<TelemetrySetupProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        RequireConsent(consentGranted);
        return RunSerializedOperationAsync(
            () => RemoveCoreAsync(consentGranted, progress, cancellationToken),
            cancellationToken);
    }

    private async Task RemoveCoreAsync(bool consentGranted, IProgress<TelemetrySetupProgress>? progress,
        CancellationToken cancellationToken)
    {
        RequireConsent(consentGranted);
        EnsureGameClosed();
        if ((await GetStatusAsync(cancellationToken).ConfigureAwait(false)).State == TelemetryInstallationState.NotInstalled)
        {
            progress?.Report(new(100, "removed"));
            return;
        }

        progress?.Report(new(10, "verifying"));
        var stage = await StageVerifiedPayloadAsync(UninstallPayloadFiles, progress, 10, 30, cancellationToken)
            .ConfigureAwait(false);
        progress?.Report(new(35, "removing"));
        EnsureGameClosed();
        await RunPowerShellAsync(
            Path.Combine(stage, "tools", "uninstall-telemetry-mod.ps1"),
            ["-ManifestPath", ManifestPath, "-ConsentToModifyGame"],
            cancellationToken).ConfigureAwait(false);
        progress?.Report(new(100, "removed"));
    }

    public static bool IsGameRunning()
    {
        foreach (var name in new[] { "Uncrashed", "Uncrashed-Win64-Shipping", "UE4SS" })
        {
            var processes = Process.GetProcessesByName(name);
            try
            {
                if (processes.Length > 0)
                {
                    return true;
                }
            }
            finally
            {
                foreach (var process in processes)
                {
                    process.Dispose();
                }
            }
        }
        return false;
    }

    public static void LaunchUncrashed() =>
        Process.Start(new ProcessStartInfo($"steam://run/{SteamAppId}") { UseShellExecute = true });

    private async Task InstallAtCoreAsync(string? requestedGameDirectory, bool consentGranted,
        IProgress<TelemetrySetupProgress>? progress, CancellationToken cancellationToken)
    {
        RequireConsent(consentGranted);
        EnsureGameClosed();

        // The UI reads status before entering the interprocess operation lock.
        // Re-evaluate an automatic install request inside that lock, but never
        // broaden the user's install consent into update or repair consent.
        // Explicit-path installs preserve their existing strict behavior.
        if (requestedGameDirectory is null)
        {
            var status = await GetStatusAsync(cancellationToken).ConfigureAwait(false);
            switch (ResolveSetupActionForIntent(TelemetrySetupAction.Install, status))
            {
                case TelemetrySetupAction.Blocked:
                    throw new InvalidOperationException("compatibility-review-required");
                case TelemetrySetupAction.None:
                    progress?.Report(new(100, "installed"));
                    return;
                case TelemetrySetupAction.Install:
                    break;
                default:
                    throw new InvalidOperationException("telemetry-setup-state-invalid");
            }
        }

        await InstallFreshAtCoreAsync(requestedGameDirectory, progress, cancellationToken).ConfigureAwait(false);
    }

    private async Task InstallFreshAtCoreAsync(
        string? requestedGameDirectory,
        IProgress<TelemetrySetupProgress>? progress,
        CancellationToken cancellationToken)
    {
        progress?.Report(new(5, "detecting"));
        var gameDirectory = await Task.Run(() => ResolveGameDirectory(requestedGameDirectory), cancellationToken)
            .ConfigureAwait(false);
        progress?.Report(new(18, "verifying"));
        var stage = await StageVerifiedPayloadAsync(PayloadFiles, progress, 18, 40, cancellationToken, allowArchiveDownload: true)
            .ConfigureAwait(false);
        progress?.Report(new(42, "installing"));
        EnsureGameClosed();
        await RunInstallerPowerShellAsync(stage, gameDirectory, cancellationToken).ConfigureAwait(false);
        progress?.Report(new(100, "installed"));
    }

    internal static TelemetrySetupAction SelectSetupAction(TelemetryInstallationStatus status) =>
        status.State switch
        {
            TelemetryInstallationState.Ready => TelemetrySetupAction.None,
            TelemetryInstallationState.NotInstalled => TelemetrySetupAction.Install,
            TelemetryInstallationState.UpdateAvailable => TelemetrySetupAction.Update,
            TelemetryInstallationState.NeedsRepair => TelemetrySetupAction.Repair,
            TelemetryInstallationState.CompatibilityReviewRequired => TelemetrySetupAction.Blocked,
            _ => throw new ArgumentOutOfRangeException(nameof(status)),
        };

    internal static TelemetrySetupAction ResolveSetupActionForIntent(
        TelemetrySetupAction intendedAction,
        TelemetryInstallationStatus currentStatus)
    {
        var currentAction = SelectSetupAction(currentStatus);
        if (currentAction == TelemetrySetupAction.Blocked)
        {
            return TelemetrySetupAction.Blocked;
        }

        return intendedAction switch
        {
            TelemetrySetupAction.Install when currentAction == TelemetrySetupAction.Install =>
                TelemetrySetupAction.Install,
            TelemetrySetupAction.Install when currentAction == TelemetrySetupAction.None =>
                TelemetrySetupAction.None,
            TelemetrySetupAction.Update when currentAction == TelemetrySetupAction.Update =>
                TelemetrySetupAction.Update,
            TelemetrySetupAction.Update when currentAction == TelemetrySetupAction.None =>
                TelemetrySetupAction.None,
            TelemetrySetupAction.Repair when currentAction is TelemetrySetupAction.None or
                TelemetrySetupAction.Update or TelemetrySetupAction.Repair =>
                TelemetrySetupAction.Repair,
            _ => throw new InvalidOperationException("telemetry-setup-state-changed"),
        };
    }

    internal enum TelemetrySetupAction
    {
        None,
        Install,
        Update,
        Repair,
        Blocked,
    }

    private static Task RunInstallerPowerShellAsync(string stage, string gameDirectory,
        CancellationToken cancellationToken) =>
        RunPowerShellAsync(
            Path.Combine(stage, "tools", "install-telemetry-mod.ps1"),
            [
                "-GameBinaryDirectory", gameDirectory,
                "-Ue4ssArchive", Path.Combine(stage, "artifacts", "downloads", "UE4SS_v3.0.1.zip"),
                "-InstallStateRoot", StateRoot,
                "-ConsentToModifyGame",
            ],
            cancellationToken);

    private static void RequireConsent(bool consentGranted)
    {
        if (!consentGranted)
        {
            throw new InvalidOperationException("local-consent-required");
        }
    }

    private static void EnsureGameClosed()
        => EnsureGameClosed(IsGameRunning);

    private static void EnsureGameClosed(Func<bool> isGameRunning)
    {
        ArgumentNullException.ThrowIfNull(isGameRunning);
        if (isGameRunning())
        {
            throw new InvalidOperationException("uncrashed-must-be-closed");
        }
    }

    private static async Task RunSerializedOperationAsync(
        Func<Task> operation,
        CancellationToken cancellationToken)
    {
        await InstallationOperationGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            await using var operationLock = await AcquireOperationFileLockAsync(
                InterprocessLockTimeout,
                cancellationToken).ConfigureAwait(false);
            await operation().ConfigureAwait(false);
        }
        finally
        {
            InstallationOperationGate.Release();
        }
    }

    private static async Task<FileStream> AcquireOperationFileLockAsync(
        TimeSpan timeout,
        CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(timeout, TimeSpan.Zero);
        var stateRoot = Path.GetFullPath(StateRoot);
        if (string.Equals(
                stateRoot.TrimEnd(Path.DirectorySeparatorChar),
                Path.GetPathRoot(stateRoot)?.TrimEnd(Path.DirectorySeparatorChar),
                StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("unsafe-install-state-root");
        }
        Directory.CreateDirectory(stateRoot);
        RejectReparsePoint(stateRoot);
        var lockPath = Path.GetFullPath(Path.Combine(stateRoot, "telemetry-operation.lock"));
        if (!IsContainedPath(stateRoot, lockPath))
        {
            throw new InvalidOperationException("invalid-telemetry-operation-lock-path");
        }

        var startedAt = Stopwatch.GetTimestamp();
        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (File.Exists(lockPath) &&
                File.GetAttributes(lockPath).HasFlag(FileAttributes.ReparsePoint))
            {
                throw new InvalidOperationException("telemetry-operation-lock-reparse-point-refused");
            }
            FileStream? stream = null;
            try
            {
                stream = new FileStream(lockPath, new FileStreamOptions
                {
                    Mode = FileMode.OpenOrCreate,
                    Access = FileAccess.ReadWrite,
                    Share = FileShare.None,
                    BufferSize = 1,
                    Options = FileOptions.Asynchronous,
                });
                if (File.GetAttributes(lockPath).HasFlag(FileAttributes.ReparsePoint))
                {
                    await stream.DisposeAsync().ConfigureAwait(false);
                    throw new InvalidOperationException("telemetry-operation-lock-reparse-point-refused");
                }
                return stream;
            }
            catch (IOException exception)
            {
                if (stream is not null)
                {
                    await stream.DisposeAsync().ConfigureAwait(false);
                }
                if (Stopwatch.GetElapsedTime(startedAt) >= timeout)
                {
                    throw new InvalidOperationException("telemetry-operation-lock-timeout", exception);
                }
                await Task.Delay(TimeSpan.FromMilliseconds(50), cancellationToken).ConfigureAwait(false);
            }
        }
    }

    internal static Task<FileStream> AcquireOperationFileLockForTestAsync(
        TimeSpan timeout,
        CancellationToken cancellationToken = default) =>
        AcquireOperationFileLockAsync(timeout, cancellationToken);

    internal Task<string> StageVerifiedPayloadForTestAsync(IReadOnlyCollection<string> relativePaths,
        CancellationToken cancellationToken = default) =>
        StageVerifiedPayloadForTestAsync(relativePaths, progress: null, cancellationToken);

    internal Task<string> StageVerifiedPayloadForTestAsync(IReadOnlyCollection<string> relativePaths,
        IProgress<TelemetrySetupProgress>? progress,
        CancellationToken cancellationToken = default)
    {
        var requested = relativePaths
            .Select(path => path.Replace('\\', '/'))
            .ToHashSet(StringComparer.Ordinal);
        var selected = PayloadFiles.Where(payload => requested.Contains(payload.RelativePath)).ToArray();
        if (requested.Count == 0 || selected.Length != requested.Count)
        {
            throw new ArgumentException("invalid-test-payload-selection", nameof(relativePaths));
        }
        return StageVerifiedPayloadAsync(selected, progress, 0, 100, cancellationToken);
    }

    internal static Task ApplyTelemetryModuleUpdateForTestAsync(
        string stagedModulePath,
        string approvedGameExecutableSha256,
        string approvedGameBuildId,
        string approvedTelemetryModuleSha256,
        string recognizedPriorTelemetryModuleSha256,
        string recognizedPriorTelemetryInstallerVersion,
        string approvedDwmapiSha256,
        string approvedUe4ssSha256,
        string approvedUe4ssSettingsSha256,
        CancellationToken cancellationToken = default)
    {
        var hashes = new[]
        {
            approvedGameExecutableSha256,
            approvedTelemetryModuleSha256,
            recognizedPriorTelemetryModuleSha256,
            approvedDwmapiSha256,
            approvedUe4ssSha256,
            approvedUe4ssSettingsSha256,
        };
        if (hashes.Any(hash => !IsSha256(hash)) ||
            string.IsNullOrWhiteSpace(approvedGameBuildId) ||
            string.IsNullOrWhiteSpace(recognizedPriorTelemetryInstallerVersion))
        {
            throw new ArgumentException("invalid-telemetry-update-test-policy");
        }
        var stagedInfo = new FileInfo(stagedModulePath);
        if (!stagedInfo.Exists || stagedInfo.Length is <= 0 or > 1_048_576)
        {
            throw new ArgumentException("invalid-telemetry-update-test-module", nameof(stagedModulePath));
        }
        var policy = new InstallationIntegrityPolicy(
            approvedGameExecutableSha256.ToUpperInvariant(),
            approvedGameBuildId,
            approvedTelemetryModuleSha256.ToUpperInvariant(),
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                [recognizedPriorTelemetryModuleSha256.ToUpperInvariant()] =
                    recognizedPriorTelemetryInstallerVersion,
            },
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["dwmapi.dll"] = approvedDwmapiSha256.ToUpperInvariant(),
                ["UE4SS.dll"] = approvedUe4ssSha256.ToUpperInvariant(),
                ["UE4SS-settings.ini"] = approvedUe4ssSettingsSha256.ToUpperInvariant(),
            });
        var payload = new PayloadFile(
            Path.GetFileName(stagedModulePath),
            stagedInfo.Length,
            approvedTelemetryModuleSha256.ToUpperInvariant());
        return ApplyTelemetryModuleUpdateAsync(
            stagedModulePath,
            payload,
            policy,
            CurrentInstallerVersion,
            static () => false,
            cancellationToken);
    }

    private async Task<string> StageVerifiedPayloadAsync(IReadOnlyList<PayloadFile> payloadFiles,
        IProgress<TelemetrySetupProgress>? progress, int progressStart, int progressEnd,
        CancellationToken cancellationToken, bool allowArchiveDownload = false)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var localBase = Path.GetFullPath(StagingBase);
        var stage = Path.GetFullPath(StagingRoot);
        if (!stage.StartsWith(localBase + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("invalid-installer-staging-path");
        }

        if (!Directory.Exists(_packageRoot))
        {
            throw new DirectoryNotFoundException("installer-payload-not-found");
        }
        RejectReparsePoint(_packageRoot);
        Directory.CreateDirectory(localBase);
        RejectReparsePoint(localBase);
        EnsureSafeDirectoryTree(localBase, stage);
        for (var index = 0; index < payloadFiles.Count; index++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var payload = payloadFiles[index];
            var relative = payload.RelativePath.Replace('/', Path.DirectorySeparatorChar);
            var source = Path.GetFullPath(Path.Combine(_packageRoot, relative));
            var destination = Path.GetFullPath(Path.Combine(stage, relative));
            if (!source.StartsWith(_packageRoot + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) ||
                !destination.StartsWith(stage + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException("invalid-installer-payload-path");
            }
            var externalArchive = payload == Ue4ssArchivePayload;
            if (!externalArchive)
            {
                await VerifyRegularFileAsync(source, payload, cancellationToken).ConfigureAwait(false);
            }
            EnsureSafeDirectoryTree(stage, Path.GetDirectoryName(destination)!);
            if (Directory.Exists(destination) ||
                (File.Exists(destination) && File.GetAttributes(destination).HasFlag(FileAttributes.ReparsePoint)))
            {
                throw new InvalidOperationException("installer-payload-reparse-point-refused");
            }
            if (!await IsVerifiedRegularFileAsync(destination, payload, cancellationToken).ConfigureAwait(false))
            {
                if (externalArchive)
                {
                    // Only consented install/repair includes this final item.
                    // A verified staged copy works without any network access.
                    if (!allowArchiveDownload)
                    {
                        throw new InvalidOperationException("ue4ss-download-failed");
                    }
                    EnsureGameClosed();
                    cancellationToken.ThrowIfCancellationRequested();
                    var completed = progressStart + (index * (progressEnd - progressStart) / payloadFiles.Count);
                    progress?.Report(new(completed, "downloading"));
                    await StageUe4ssArchiveAsync(destination, cancellationToken).ConfigureAwait(false);
                    await VerifyRegularFileAsync(destination, payload, cancellationToken).ConfigureAwait(false);
                    // A slow download can outlive the earlier checks on the
                    // scripts and Lua. Verify them again before any removal.
                    for (var previous = 0; previous < index; previous++)
                    {
                        var staged = payloadFiles[previous];
                        await VerifyRegularFileAsync(Path.Combine(stage, staged.RelativePath), staged, cancellationToken)
                            .ConfigureAwait(false);
                    }
                }
                else
                {
                    await CopyVerifiedFileAsync(source, destination, payload, cancellationToken).ConfigureAwait(false);
                }
            }
            var percent = progressStart + ((index + 1) * (progressEnd - progressStart) / payloadFiles.Count);
            progress?.Report(new(percent, "verifying"));
        }
        return stage;
    }

    private static async Task RunPowerShellAsync(string script, IReadOnlyList<string> arguments,
        CancellationToken cancellationToken)
    {
        var start = new ProcessStartInfo("powershell.exe")
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        start.ArgumentList.Add("-NoLogo");
        start.ArgumentList.Add("-NoProfile");
        start.ArgumentList.Add("-NonInteractive");
        start.ArgumentList.Add("-ExecutionPolicy");
        start.ArgumentList.Add("RemoteSigned");
        start.ArgumentList.Add("-File");
        start.ArgumentList.Add(script);
        foreach (var argument in arguments)
        {
            start.ArgumentList.Add(argument);
        }

        using var process = Process.Start(start) ?? throw new InvalidOperationException("powershell-start-failed");
        // Keep draining both redirected streams while cancellation is handled by
        // WaitForExitAsync below. Cancelling the reads first can leave the child
        // blocked on a full pipe before its process tree is terminated.
        var outputTask = ReadBoundedTextAsync(
            process.StandardOutput,
            MaximumCapturedScriptCharactersPerStream);
        var errorTask = ReadBoundedTextAsync(
            process.StandardError,
            MaximumCapturedScriptCharactersPerStream);
        try
        {
            await process.WaitForExitAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            try
            {
                if (!process.HasExited)
                {
                    process.Kill(entireProcessTree: true);
                }
                await process.WaitForExitAsync(CancellationToken.None).ConfigureAwait(false);
            }
            catch (Exception exception) when (exception is InvalidOperationException or System.ComponentModel.Win32Exception)
            {
            }
            _ = await Task.WhenAll(outputTask, errorTask).ConfigureAwait(false);
            throw;
        }
        var output = await outputTask.ConfigureAwait(false);
        var error = await errorTask.ConfigureAwait(false);
        if (process.ExitCode != 0)
        {
            var diagnostic = RedactPowerShellOutput(output + Environment.NewLine + error);
            throw new InvalidOperationException($"telemetry-setup-operation-failed:{diagnostic[..Math.Min(diagnostic.Length, 240)]}");
        }
    }

    private static async Task<string> ReadBoundedTextAsync(StreamReader reader, int maximumCharacters)
    {
        var output = new System.Text.StringBuilder(Math.Min(maximumCharacters, 4096));
        var buffer = new char[2048];
        var truncated = false;
        while (true)
        {
            var count = await reader.ReadAsync(buffer.AsMemory(), CancellationToken.None).ConfigureAwait(false);
            if (count == 0)
            {
                break;
            }

            var remaining = maximumCharacters - output.Length;
            if (remaining > 0)
            {
                output.Append(buffer, 0, Math.Min(remaining, count));
            }
            if (count > remaining)
            {
                truncated = true;
            }
        }

        if (truncated)
        {
            output.Append(" [output truncated]");
        }
        return output.ToString();
    }

    private static string RedactPowerShellOutput(string value)
    {
        var diagnostic = SensitiveWindowsPathRegex().Replace(value, "<path>");
        return diagnostic.Replace('\r', ' ').Replace('\n', ' ').Trim();
    }

    internal static string RedactPowerShellOutputForTest(string value) => RedactPowerShellOutput(value);

    internal static string ResolveGameDirectory(string? requested)
    {
        var directory = string.IsNullOrWhiteSpace(requested)
            ? ResolveGameDirectoryFromRoots(DiscoverSteamRoots())
            : ValidateGameDirectory(requested);
        // Resolve both automatic and explicit targets before starting an
        // external dependency download or removing a damaged installation.
        if (!ValidateRegularFile(Path.Combine(directory, "Uncrashed-Win64-Shipping.exe"), directory,
                ApprovedGameExecutableSha256, 536_870_912))
        {
            throw new InvalidOperationException("compatibility-review-required");
        }
        return directory;
    }

    internal static string ResolveGameDirectoryFromRoots(IEnumerable<string> roots)
    {
        var candidates = roots
            .SelectMany(DiscoverLibraries)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Select(FindGameInLibrary)
            .Where(path => path is not null)
            .Cast<string>()
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
        return candidates.Length switch
        {
            1 => ValidateGameDirectory(candidates[0]),
            0 => throw new DirectoryNotFoundException("uncrashed-installation-not-found"),
            _ => throw new InvalidOperationException("multiple-uncrashed-installations-found"),
        };
    }

    private static IEnumerable<string> DiscoverSteamRoots()
    {
        var roots = new List<string>();
        ReadRegistryPath(Registry.CurrentUser, @"Software\Valve\Steam", "SteamPath", roots);
        ReadRegistryPath(Registry.LocalMachine, @"SOFTWARE\WOW6432Node\Valve\Steam", "InstallPath", roots);
        ReadRegistryPath(Registry.LocalMachine, @"SOFTWARE\Valve\Steam", "InstallPath", roots);
        var programFiles = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
        if (!string.IsNullOrWhiteSpace(programFiles))
        {
            roots.Add(Path.Combine(programFiles, "Steam"));
        }
        return roots.Where(Directory.Exists).Select(Path.GetFullPath).Distinct(StringComparer.OrdinalIgnoreCase);
    }

    private static void ReadRegistryPath(RegistryKey hive, string keyName, string valueName, List<string> output)
    {
        try
        {
            using var key = hive.OpenSubKey(keyName, writable: false);
            if (key?.GetValue(valueName) is string value && !string.IsNullOrWhiteSpace(value))
            {
                output.Add(value.Replace('/', Path.DirectorySeparatorChar));
            }
        }
        catch (Exception exception) when (exception is UnauthorizedAccessException or IOException)
        {
        }
    }

    private static IEnumerable<string> DiscoverLibraries(string steamRoot)
    {
        yield return steamRoot;
        var libraryFile = Path.Combine(steamRoot, "steamapps", "libraryfolders.vdf");
        if (!File.Exists(libraryFile))
        {
            yield break;
        }
        var info = new FileInfo(libraryFile);
        if (info.Length is <= 0 or > 4_194_304 || info.Attributes.HasFlag(FileAttributes.ReparsePoint))
        {
            yield break;
        }
        foreach (var library in ParseSteamLibraryPaths(File.ReadAllText(libraryFile)).Where(Directory.Exists))
        {
            yield return library;
        }
    }

    internal static IEnumerable<string> ParseSteamLibraryPaths(string content)
    {
        foreach (Match match in SteamLibraryPathRegex().Matches(content))
        {
            var value = match.Groups["path"].Value.Replace("\\\\", "\\", StringComparison.Ordinal);
            if (value.Length is >= 3 and <= 32_767 && char.IsAsciiLetter(value[0]) && value[1] == ':' &&
                value[2] is '\\' or '/' && !value.Any(char.IsControl))
            {
                yield return Path.GetFullPath(value);
            }
        }
    }

    private static string? FindGameInLibrary(string library)
    {
        var manifest = Path.Combine(library, "steamapps", $"appmanifest_{SteamAppId}.acf");
        if (!File.Exists(manifest))
        {
            return null;
        }
        var info = new FileInfo(manifest);
        if (info.Length is <= 0 or > 1_048_576 || info.Attributes.HasFlag(FileAttributes.ReparsePoint))
        {
            return null;
        }
        var content = File.ReadAllText(manifest);
        var app = SteamAppIdRegex().Match(content);
        if (!app.Success || app.Groups["id"].Value != SteamAppId || app.NextMatch().Success)
        {
            return null;
        }
        var match = InstallDirectoryRegex().Match(content);
        var installDirectory = match.Success ? match.Groups["directory"].Value : string.Empty;
        if (string.IsNullOrWhiteSpace(installDirectory) || match.NextMatch().Success ||
            installDirectory.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 ||
            installDirectory.EndsWith('.') || installDirectory.EndsWith(' '))
        {
            return null;
        }
        var binaryDirectory = Path.Combine(library, "steamapps", "common", installDirectory, "Uncrashed", "Binaries", "Win64");
        var executable = new FileInfo(Path.Combine(binaryDirectory, "Uncrashed-Win64-Shipping.exe"));
        return executable.Exists && executable.Length > 0 && !HasReparsePointInPath(library, executable.FullName)
            ? binaryDirectory
            : null;
    }

    private static string ValidateGameDirectory(string path)
    {
        var fullPath = Path.GetFullPath(path);
        if (!Directory.Exists(fullPath) || !string.Equals(Path.GetFileName(fullPath), "Win64", StringComparison.OrdinalIgnoreCase) ||
            !File.Exists(Path.Combine(fullPath, "Uncrashed-Win64-Shipping.exe")))
        {
            throw new DirectoryNotFoundException("invalid-uncrashed-binary-directory");
        }
        RejectReparsePoint(fullPath);
        return fullPath;
    }

    private static void EnsureSafeDirectoryTree(string root, string destination)
    {
        var relative = Path.GetRelativePath(root, destination);
        if (relative.StartsWith("..", StringComparison.Ordinal) || Path.IsPathFullyQualified(relative))
        {
            throw new InvalidOperationException("installer-directory-escape-refused");
        }
        var current = root;
        foreach (var segment in relative.Split(Path.DirectorySeparatorChar, StringSplitOptions.RemoveEmptyEntries))
        {
            current = Path.Combine(current, segment);
            Directory.CreateDirectory(current);
            RejectReparsePoint(current);
        }
    }

    private static ManagedFilesValidation ValidateManagedFiles(
        JsonElement root,
        string binaryDirectory,
        InstallationIntegrityPolicy integrityPolicy)
    {
        if (!root.TryGetProperty("ue4ss", out var ue4ss) || ue4ss.ValueKind != JsonValueKind.Object ||
            !TryGetExactString(ue4ss, "version", "3.0.1") ||
            !TryGetExactString(ue4ss, "archiveSha256", ApprovedUe4ssArchiveSha256) ||
            !ue4ss.TryGetProperty("installedByThisProject", out var installedProperty) ||
            installedProperty.ValueKind is not (JsonValueKind.True or JsonValueKind.False) ||
            !root.TryGetProperty("createdFiles", out var createdFiles) ||
            createdFiles.ValueKind != JsonValueKind.Array || createdFiles.GetArrayLength() > 6 ||
            !root.TryGetProperty("modifiedFiles", out var modifiedFiles) ||
            modifiedFiles.ValueKind != JsonValueKind.Array || modifiedFiles.GetArrayLength() > 1)
        {
            return ManagedFilesValidation.Invalid;
        }

        var installedByThisProject = installedProperty.GetBoolean();
        var createdByRole = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
        foreach (var file in createdFiles.EnumerateArray())
        {
            if (!TryGetBoundedString(file, "role", 96, out var role) || !createdByRole.TryAdd(role, file))
            {
                return ManagedFilesValidation.Invalid;
            }
        }

        var expectedCreatedRoles = new HashSet<string>(StringComparer.Ordinal)
        {
            "FPV Chase & Tag telemetry module",
        };
        if (installedByThisProject)
        {
            foreach (var coreName in integrityPolicy.Ue4ssFileSha256.Keys)
            {
                expectedCreatedRoles.Add($"UE4SS {coreName}");
            }
        }

        var hasCreatedRegistry = createdByRole.ContainsKey("UE4SS mod registry");
        var hasModifiedRegistry = modifiedFiles.GetArrayLength() == 1;
        if (hasCreatedRegistry == hasModifiedRegistry)
        {
            return ManagedFilesValidation.Invalid;
        }
        if (hasCreatedRegistry)
        {
            expectedCreatedRoles.Add("UE4SS mod registry");
        }
        if (!expectedCreatedRoles.SetEquals(createdByRole.Keys))
        {
            return ManagedFilesValidation.Invalid;
        }

        var modulePath = Path.Combine(
            binaryDirectory,
            "Mods",
            "FPVChaseAndTagTelemetry",
            "Scripts",
            "main.lua");
        var moduleRecord = createdByRole["FPV Chase & Tag telemetry module"];
        if (!TryGetBoundedString(moduleRecord, "sha256", 64, out var recordedModuleHash) ||
            !IsSha256(recordedModuleHash))
        {
            return ManagedFilesValidation.Invalid;
        }
        recordedModuleHash = recordedModuleHash.ToUpperInvariant();
        string? priorInstallerVersion = null;
        var recordIsCurrent = string.Equals(
            recordedModuleHash,
            integrityPolicy.TelemetryModuleSha256,
            StringComparison.OrdinalIgnoreCase);
        if (!recordIsCurrent &&
            !integrityPolicy.PriorTelemetryModuleVersions.TryGetValue(recordedModuleHash, out priorInstallerVersion))
        {
            return ManagedFilesValidation.Invalid;
        }
        if (!TryGetBoundedString(moduleRecord, "path", 32_768, out var modulePathValue) ||
            !string.Equals(
                Path.GetFullPath(modulePathValue),
                Path.GetFullPath(modulePath),
                StringComparison.OrdinalIgnoreCase) ||
            !TryGetRegularFileHash(modulePath, binaryDirectory, 1_048_576, out var actualModuleHash))
        {
            return ManagedFilesValidation.Invalid;
        }
        var actualIsCurrent = string.Equals(
            actualModuleHash,
            integrityPolicy.TelemetryModuleSha256,
            StringComparison.OrdinalIgnoreCase);
        var manifestRecordRecoveryRequired = !recordIsCurrent && actualIsCurrent;
        if (recordIsCurrent && !actualIsCurrent ||
            !recordIsCurrent && !manifestRecordRecoveryRequired &&
            !string.Equals(actualModuleHash, recordedModuleHash, StringComparison.OrdinalIgnoreCase))
        {
            return ManagedFilesValidation.Invalid;
        }

        foreach (var (coreName, expectedHash) in integrityPolicy.Ue4ssFileSha256)
        {
            var corePath = Path.Combine(binaryDirectory, coreName);
            if (installedByThisProject &&
                (!createdByRole.TryGetValue($"UE4SS {coreName}", out var record) ||
                 !ValidateManifestFileRecord(record, binaryDirectory, corePath, expectedHash, 268_435_456)))
            {
                return ManagedFilesValidation.Invalid;
            }
            if (!ValidateRegularFile(corePath, binaryDirectory, expectedHash, 268_435_456))
            {
                return ManagedFilesValidation.Invalid;
            }
        }

        if (!ue4ss.TryGetProperty("preexistingCoreFiles", out var preexistingCoreFiles) ||
            preexistingCoreFiles.ValueKind != JsonValueKind.Array ||
            !ValidatePreexistingCoreInventory(
                preexistingCoreFiles,
                binaryDirectory,
                integrityPolicy,
                installedByThisProject))
        {
            return ManagedFilesValidation.Invalid;
        }

        var modsPath = Path.Combine(binaryDirectory, "Mods", "mods.txt");
        if (hasCreatedRegistry)
        {
            if (!TryGetBoundedString(createdByRole["UE4SS mod registry"], "sha256", 64, out var recordedHash) ||
                !IsSha256(recordedHash) ||
                !ValidateManifestFileRecord(
                    createdByRole["UE4SS mod registry"],
                    binaryDirectory,
                    modsPath,
                    recordedHash.ToUpperInvariant(),
                    1_048_576))
            {
                return ManagedFilesValidation.Invalid;
            }
        }
        else if (!ValidateModifiedRegistryRecord(modifiedFiles[0], binaryDirectory, modsPath))
        {
            return ManagedFilesValidation.Invalid;
        }

        var modsFile = new FileInfo(modsPath);
        return modsFile.Exists && modsFile.Length is > 0 and <= 1_048_576 &&
               !modsFile.Attributes.HasFlag(FileAttributes.ReparsePoint) &&
               !HasReparsePointInPath(binaryDirectory, modsFile.FullName) &&
               EnabledTelemetryModRegex().IsMatch(File.ReadAllText(modsFile.FullName))
            ? new ManagedFilesValidation(true, priorInstallerVersion, manifestRecordRecoveryRequired)
            : ManagedFilesValidation.Invalid;
    }

    private static bool ValidatePreexistingCoreInventory(
        JsonElement records,
        string binaryDirectory,
        InstallationIntegrityPolicy integrityPolicy,
        bool installedByThisProject)
    {
        if (installedByThisProject)
        {
            return records.GetArrayLength() == 0;
        }
        if (records.GetArrayLength() != integrityPolicy.Ue4ssFileSha256.Count)
        {
            return false;
        }

        var observed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var record in records.EnumerateArray())
        {
            if (!TryGetBoundedString(record, "path", 32_768, out var pathValue) ||
                !TryGetBoundedString(record, "sha256", 64, out var recordedHash) ||
                !IsSha256(recordedHash))
            {
                return false;
            }
            var path = Path.GetFullPath(pathValue);
            var name = Path.GetFileName(path);
            if (!observed.Add(name) ||
                !integrityPolicy.Ue4ssFileSha256.TryGetValue(name, out var expectedHash) ||
                !string.Equals(recordedHash, expectedHash, StringComparison.OrdinalIgnoreCase) ||
                !ValidateRegularFile(path, binaryDirectory, expectedHash, 268_435_456))
            {
                return false;
            }
        }
        return observed.SetEquals(integrityPolicy.Ue4ssFileSha256.Keys);
    }

    private static bool ValidateModifiedRegistryRecord(JsonElement record, string binaryDirectory, string modsPath)
    {
        if (!TryGetExactString(record, "role", "UE4SS mod registry") ||
            !TryGetBoundedString(record, "path", 32_768, out var pathValue) ||
            !TryGetBoundedString(record, "afterSha256", 64, out var afterHash) ||
            !TryGetBoundedString(record, "beforeSha256", 64, out var beforeHash) ||
            !TryGetBoundedString(record, "backupPath", 32_768, out var backupPathValue) ||
            !IsSha256(afterHash) || !IsSha256(beforeHash))
        {
            return false;
        }

        var path = Path.GetFullPath(pathValue);
        var backupPath = Path.GetFullPath(backupPathValue);
        return string.Equals(path, Path.GetFullPath(modsPath), StringComparison.OrdinalIgnoreCase) &&
               ValidateRegularFile(path, binaryDirectory, afterHash.ToUpperInvariant(), 1_048_576) &&
               IsContainedPath(StateRoot, backupPath) &&
               ValidateRegularFile(
                   backupPath,
                   StateRoot,
                   beforeHash.ToUpperInvariant(),
                   1_048_576,
                   allowEmpty: true);
    }

    private static bool ValidateManifestFileRecord(
        JsonElement record,
        string containmentRoot,
        string expectedPath,
        string expectedHash,
        long maximumBytes)
    {
        if (!TryGetBoundedString(record, "path", 32_768, out var pathValue) ||
            !TryGetBoundedString(record, "sha256", 64, out var recordedHash) ||
            !string.Equals(recordedHash, expectedHash, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }
        var path = Path.GetFullPath(pathValue);
        return string.Equals(path, Path.GetFullPath(expectedPath), StringComparison.OrdinalIgnoreCase) &&
               ValidateRegularFile(path, containmentRoot, expectedHash, maximumBytes);
    }

    private static bool ValidateRegularFile(
        string path,
        string containmentRoot,
        string expectedHash,
        long maximumBytes,
        bool allowEmpty = false)
    {
        return TryGetRegularFileHash(path, containmentRoot, maximumBytes, out var actualHash, allowEmpty) &&
               string.Equals(actualHash, expectedHash, StringComparison.OrdinalIgnoreCase);
    }

    private static bool TryGetRegularFileHash(
        string path,
        string containmentRoot,
        long maximumBytes,
        out string hash,
        bool allowEmpty = false)
    {
        hash = string.Empty;
        if (!IsContainedPath(containmentRoot, path) || HasReparsePointInPath(containmentRoot, path))
        {
            return false;
        }
        var info = new FileInfo(path);
        if (!info.Exists || (!allowEmpty && info.Length == 0) || info.Length > maximumBytes ||
            info.Attributes.HasFlag(FileAttributes.ReparsePoint))
        {
            return false;
        }
        using var stream = info.OpenRead();
        hash = Convert.ToHexString(SHA256.HashData(stream));
        return true;
    }

    private static bool TryGetExactString(JsonElement value, string propertyName, string expected) =>
        TryGetBoundedString(value, propertyName, Math.Max(1, expected.Length), out var actual) &&
        string.Equals(actual, expected, StringComparison.Ordinal);

    private static bool TryGetBoundedString(
        JsonElement value,
        string propertyName,
        int maximumCharacters,
        out string result)
    {
        result = string.Empty;
        if (value.ValueKind != JsonValueKind.Object ||
            !value.TryGetProperty(propertyName, out var property) ||
            property.ValueKind != JsonValueKind.String ||
            property.GetString() is not { } text ||
            string.IsNullOrWhiteSpace(text) || text.Length > maximumCharacters || text.Any(char.IsControl))
        {
            return false;
        }
        result = text;
        return true;
    }

    private static bool HasReparsePointInPath(string root, string path)
    {
        var normalizedRoot = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar);
        var normalizedPath = Path.GetFullPath(path);
        if (!IsContainedPath(normalizedRoot, normalizedPath))
        {
            return true;
        }
        var relative = Path.GetRelativePath(normalizedRoot, normalizedPath);
        var current = normalizedRoot;
        foreach (var segment in relative.Split(Path.DirectorySeparatorChar, StringSplitOptions.RemoveEmptyEntries))
        {
            current = Path.Combine(current, segment);
            if ((Directory.Exists(current) || File.Exists(current)) &&
                File.GetAttributes(current).HasFlag(FileAttributes.ReparsePoint))
            {
                return true;
            }
        }
        return false;
    }

    private static bool IsSha256(string value) =>
        value.Length == 64 && value.All(Uri.IsHexDigit);

    private static bool IsContainedPath(string root, string path)
    {
        var normalizedRoot = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        var normalizedPath = Path.GetFullPath(path);
        return normalizedPath.StartsWith(normalizedRoot, StringComparison.OrdinalIgnoreCase);
    }

    private static void RejectReparsePoint(string path)
    {
        if (File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint))
        {
            throw new InvalidOperationException("reparse-point-refused");
        }
    }

    private static async Task<bool> IsVerifiedRegularFileAsync(string path, PayloadFile payload,
        CancellationToken cancellationToken)
    {
        var info = new FileInfo(path);
        if (!info.Exists)
        {
            return false;
        }
        if (info.Attributes.HasFlag(FileAttributes.ReparsePoint))
        {
            throw new InvalidOperationException("installer-payload-missing-or-unsafe");
        }
        if (info.Length != payload.Length)
        {
            return false;
        }
        await using var stream = OpenSequentialRead(path);
        var actual = Convert.ToHexString(await SHA256.HashDataAsync(stream, cancellationToken).ConfigureAwait(false));
        return string.Equals(actual, payload.Sha256, StringComparison.Ordinal);
    }

    private static async Task VerifyRegularFileAsync(string path, PayloadFile payload,
        CancellationToken cancellationToken)
    {
        if (!await IsVerifiedRegularFileAsync(path, payload, cancellationToken).ConfigureAwait(false))
        {
            throw new CryptographicException("installer-payload-integrity-failed");
        }
    }

    private static async Task CopyVerifiedFileAsync(string source, string destination, PayloadFile payload,
        CancellationToken cancellationToken)
    {
        var temporary = destination + ".partial-" + Guid.NewGuid().ToString("N");
        try
        {
            await using (var input = OpenSequentialRead(source))
            await using (var output = new FileStream(temporary, new FileStreamOptions
            {
                Mode = FileMode.CreateNew,
                Access = FileAccess.Write,
                Share = FileShare.None,
                BufferSize = 64 * 1024,
                Options = FileOptions.Asynchronous | FileOptions.SequentialScan,
            }))
            {
                await input.CopyToAsync(output, 64 * 1024, cancellationToken).ConfigureAwait(false);
                await output.FlushAsync(cancellationToken).ConfigureAwait(false);
            }
            await VerifyRegularFileAsync(temporary, payload, cancellationToken).ConfigureAwait(false);
            File.Move(temporary, destination, overwrite: true);
        }
        finally
        {
            if (File.Exists(temporary))
            {
                File.Delete(temporary);
            }
        }
    }

    private static FileStream OpenSequentialRead(string path) => new(path, new FileStreamOptions
    {
        Mode = FileMode.Open,
        Access = FileAccess.Read,
        Share = FileShare.Read,
        BufferSize = 64 * 1024,
        Options = FileOptions.Asynchronous | FileOptions.SequentialScan,
    });

    private static string GetTestOverride(string name, string fallback)
    {
        if (Environment.GetEnvironmentVariable("FPVCT_ENABLE_TEST_OVERRIDES") != "1" ||
            string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(name)))
        {
            return fallback;
        }
        var path = Path.GetFullPath(Environment.GetEnvironmentVariable(name)!);
        if (string.Equals(path.TrimEnd(Path.DirectorySeparatorChar), Path.GetPathRoot(path)?.TrimEnd(Path.DirectorySeparatorChar),
            StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("unsafe-test-override-root");
        }
        return path;
    }

    [GeneratedRegex("\\\"path\\\"\\s+\\\"(?<path>(?:\\\\.|[^\\\"])*)\\\"", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex SteamLibraryPathRegex();

    [GeneratedRegex("\"appid\"\\s+\"(?<id>[^\"]*)\"", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex SteamAppIdRegex();

    [GeneratedRegex("\\\"installdir\\\"\\s+\\\"(?<directory>[^\\\"]+)\\\"", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex InstallDirectoryRegex();

    [GeneratedRegex("(?i)(?:(?:\\\\\\\\[?.]\\\\)|(?:\\\\\\\\[^\\\\\\r\\n]+\\\\[^\\\\\\r\\n]+)|(?:[A-Z]:[\\\\/]))[^\\r\\n]*", RegexOptions.CultureInvariant)]
    private static partial Regex SensitiveWindowsPathRegex();

    [GeneratedRegex("^FPVChaseAndTagTelemetry\\s*:\\s*1\\s*$", RegexOptions.Multiline | RegexOptions.CultureInvariant)]
    private static partial Regex EnabledTelemetryModRegex();

    private sealed record PayloadFile(string RelativePath, long Length, string Sha256);

    private sealed record ManagedFilesValidation(
        bool IsValid,
        string? PriorInstallerVersion,
        bool ManifestRecordRecoveryRequired)
    {
        public static ManagedFilesValidation Invalid { get; } = new(false, null, false);
    }

    private sealed record InstallationIntegrityPolicy(
        string GameExecutableSha256,
        string GameBuildId,
        string TelemetryModuleSha256,
        IReadOnlyDictionary<string, string> PriorTelemetryModuleVersions,
        IReadOnlyDictionary<string, string> Ue4ssFileSha256);
}
