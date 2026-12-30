using FPVChaseAndTag.App;
using FPVChaseAndTag.App.Gameplay;
using FPVChaseAndTag.App.Infrastructure;
using FPVChaseAndTag.App.Services;
using FPVChaseAndTag.App.ViewModels;
using FPVChaseAndTag.Core.Gameplay;
using FPVChaseAndTag.Core.Timing;
using FPVChaseAndTag.Installation;
using FPVChaseAndTag.Integration;
using FPVChaseAndTag.Networking.Protocol;
using FPVChaseAndTag.Persistence;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Media.Imaging;

partial class Program
{
    static void TelemetrySetupIntentDoesNotEscalate()
    {
        var notInstalled = new TelemetryInstallationStatus(
            TelemetryInstallationState.NotInstalled, null, null, false);
        var ready = new TelemetryInstallationStatus(
            TelemetryInstallationState.Ready,
            TelemetryInstallationManager.CurrentInstallerVersion,
            TelemetryInstallationManager.ApprovedGameBuildId,
            false);
        var update = new TelemetryInstallationStatus(
            TelemetryInstallationState.UpdateAvailable,
            "0.7.1",
            TelemetryInstallationManager.ApprovedGameBuildId,
            false);
        var repair = new TelemetryInstallationStatus(
            TelemetryInstallationState.NeedsRepair,
            "0.7.1",
            TelemetryInstallationManager.ApprovedGameBuildId,
            false,
            "managed-file-drift");
        var blocked = new TelemetryInstallationStatus(
            TelemetryInstallationState.CompatibilityReviewRequired,
            "0.7.1",
            "changed-build",
            false,
            "game-build-changed");

        Equal(
            TelemetryInstallationManager.TelemetrySetupAction.Install,
            TelemetryInstallationManager.SelectSetupAction(notInstalled));
        Equal(
            TelemetryInstallationManager.TelemetrySetupAction.None,
            TelemetryInstallationManager.SelectSetupAction(ready));
        Equal(
            TelemetryInstallationManager.TelemetrySetupAction.Update,
            TelemetryInstallationManager.SelectSetupAction(update));
        Equal(
            TelemetryInstallationManager.TelemetrySetupAction.Repair,
            TelemetryInstallationManager.SelectSetupAction(repair));
        Equal(
            TelemetryInstallationManager.TelemetrySetupAction.Blocked,
            TelemetryInstallationManager.SelectSetupAction(blocked));

        Equal(
            TelemetryInstallationManager.TelemetrySetupAction.Install,
            TelemetryInstallationManager.ResolveSetupActionForIntent(
                TelemetryInstallationManager.TelemetrySetupAction.Install,
                notInstalled));
        Equal(
            TelemetryInstallationManager.TelemetrySetupAction.None,
            TelemetryInstallationManager.ResolveSetupActionForIntent(
                TelemetryInstallationManager.TelemetrySetupAction.Install,
                ready));
        Equal(
            TelemetryInstallationManager.TelemetrySetupAction.Update,
            TelemetryInstallationManager.ResolveSetupActionForIntent(
                TelemetryInstallationManager.TelemetrySetupAction.Update,
                update));
        Equal(
            TelemetryInstallationManager.TelemetrySetupAction.Repair,
            TelemetryInstallationManager.ResolveSetupActionForIntent(
                TelemetryInstallationManager.TelemetrySetupAction.Repair,
                ready));
        Equal(
            TelemetryInstallationManager.TelemetrySetupAction.Repair,
            TelemetryInstallationManager.ResolveSetupActionForIntent(
                TelemetryInstallationManager.TelemetrySetupAction.Repair,
                update));
        Equal(
            TelemetryInstallationManager.TelemetrySetupAction.Repair,
            TelemetryInstallationManager.ResolveSetupActionForIntent(
                TelemetryInstallationManager.TelemetrySetupAction.Repair,
                repair));
        Equal(
            TelemetryInstallationManager.TelemetrySetupAction.Blocked,
            TelemetryInstallationManager.ResolveSetupActionForIntent(
                TelemetryInstallationManager.TelemetrySetupAction.Install,
                blocked));

        AssertSetupStateChanged(TelemetryInstallationManager.TelemetrySetupAction.Install, repair);
        AssertSetupStateChanged(TelemetryInstallationManager.TelemetrySetupAction.Update, repair);
        AssertSetupStateChanged(TelemetryInstallationManager.TelemetrySetupAction.Repair, notInstalled);

        static void AssertSetupStateChanged(
            TelemetryInstallationManager.TelemetrySetupAction intended,
            TelemetryInstallationStatus current)
        {
            try
            {
                _ = TelemetryInstallationManager.ResolveSetupActionForIntent(intended, current);
                throw new InvalidOperationException("Expected telemetry setup state change rejection.");
            }
            catch (InvalidOperationException exception)
            {
                Equal("telemetry-setup-state-changed", exception.Message);
            }
        }
    }

    static void TelemetrySetupFailuresExposeStableDiagnostics()
    {
        var drift = TelemetrySetupFailurePresenter.FromMessage(
            "telemetry-setup-operation-failed:At <path>:223 char:5 + throw \"An FPV Chase & Tag manifest exists but the installation has drifted. Inspect <path>\"");
        Equal("TelemetryErrorManifestDrift", drift.MessageResourceKey);
        Equal("managed-installation-drift", drift.TechnicalCode);

        var repairStateChanged = TelemetrySetupFailurePresenter.FromMessage(
            "telemetry-repair-manifest-remains");
        Equal("TelemetryErrorManifestDrift", repairStateChanged.MessageResourceKey);
        Equal("managed-installation-drift", repairStateChanged.TechnicalCode);

        var setupStateChanged = TelemetrySetupFailurePresenter.FromMessage(
            "telemetry-setup-state-changed");
        Equal("TelemetryErrorStateChanged", setupStateChanged.MessageResourceKey);
        Equal("setup-state-changed", setupStateChanged.TechnicalCode);

        var scriptFailure = TelemetrySetupFailurePresenter.FromMessage(
            "telemetry-setup-operation-failed:At C:\\Users\\Private\\install.ps1:9 char:1 + secret source excerpt");
        Equal("TelemetryErrorGeneric", scriptFailure.MessageResourceKey);
        Equal("setup-script-failed", scriptFailure.TechnicalCode);
        Equal(false, scriptFailure.TechnicalCode!.Contains("Private", StringComparison.Ordinal));

        var gameRunning = TelemetrySetupFailurePresenter.FromMessage("uncrashed-must-be-closed");
        Equal("TelemetryErrorGameRunning", gameRunning.MessageResourceKey);
        Equal(null, gameRunning.TechnicalCode);
        foreach (var reason in new[] { "ue4ss-download-failed", "telemetry-setup-operation-failed:ue4ss-download-failed" })
        {
            var download = TelemetrySetupFailurePresenter.FromMessage(reason);
            Equal("TelemetryErrorDownload", download.MessageResourceKey);
            Equal(null, download.TechnicalCode);
        }
    }

    static void TelemetrySetupStatusIsDeterministic()
    {
        TelemetryDiscoveryAndSchemaAreBounded();
        Equal("0.8.10", TelemetryInstallationManager.CurrentInstallerVersion);
        using var scope = new TelemetryStatusScope();
        Equal(TelemetryInstallationState.NotInstalled, scope.GetStatus().State);

        scope.WriteManifest(TelemetryInstallationManager.CurrentInstallerVersion, createTelemetry: true);
        Equal(TelemetryInstallationState.Ready, scope.GetStatus().State);

        scope.WriteManifest("0.6.0", createTelemetry: true, usePriorModule: true);
        Equal(TelemetryInstallationState.UpdateAvailable, scope.GetStatus().State);
    }

    static void TelemetrySetupCurrentContentSurvivesRestart()
    {
        using var scope = new TelemetryStatusScope();
        scope.WriteManifest("0.6.0", createTelemetry: true);

        var firstStart = scope.GetStatus();
        var secondStart = scope.GetStatus();
        Equal(TelemetryInstallationState.Ready, firstStart.State);
        Equal(TelemetryInstallationState.Ready, secondStart.State);
        Equal(TelemetryInstallationManager.CurrentInstallerVersion, firstStart.InstalledVersion);
        Equal(TelemetryInstallationManager.CurrentInstallerVersion, secondStart.InstalledVersion);
    }

    static void TelemetrySetupAcceptsEmptyRegistryBackup()
    {
        using var scope = new TelemetryStatusScope();
        var backupPath = scope.WriteManifestWithEmptyRegistryBackup();

        var valid = scope.GetStatus();
        Equal(TelemetryInstallationState.Ready, valid.State);

        File.WriteAllText(backupPath, "tampered");
        var drifted = scope.GetStatus();
        Equal(TelemetryInstallationState.NeedsRepair, drifted.State);
        Equal("managed-file-drift", drifted.FailureCode);
    }

    static void TelemetryStartupRetriesOnlyTransientStates()
    {
        var transientSequence = new Queue<TelemetryInstallationStatus>(
        [
            new(TelemetryInstallationState.NotInstalled, null, null, false),
            new(TelemetryInstallationState.NeedsRepair, null, null, false, "manifest-read-failed"),
            new(TelemetryInstallationState.Ready, TelemetryInstallationManager.CurrentInstallerVersion, "26145167", false),
        ]);
        var delayCount = 0;
        var recovered = TelemetryInstallationManager.StabilizeStartupStatusAsync(
                _ => Task.FromResult(transientSequence.Dequeue()),
                (_, _) =>
                {
                    delayCount++;
                    return Task.CompletedTask;
                },
                maximumAttempts: 3,
                retryDelay: TimeSpan.Zero)
            .GetAwaiter()
            .GetResult();
        Equal(TelemetryInstallationState.Ready, recovered.State);
        Equal(0, transientSequence.Count);
        Equal(2, delayCount);

        var integrityReadCount = 0;
        var integrityFailure = TelemetryInstallationManager.StabilizeStartupStatusAsync(
                _ =>
                {
                    integrityReadCount++;
                    return Task.FromResult(new TelemetryInstallationStatus(
                        TelemetryInstallationState.NeedsRepair,
                        null,
                        null,
                        false,
                        "managed-file-drift"));
                },
                (_, _) => throw new InvalidOperationException("integrity failures must not be delayed"),
                maximumAttempts: 3,
                retryDelay: TimeSpan.Zero)
            .GetAwaiter()
            .GetResult();
        Equal(TelemetryInstallationState.NeedsRepair, integrityFailure.State);
        Equal("managed-file-drift", integrityFailure.FailureCode);
        Equal(1, integrityReadCount);

        var persistentReadCount = 0;
        var persistentDelayCount = 0;
        var stillMissing = TelemetryInstallationManager.StabilizeStartupStatusAsync(
                _ =>
                {
                    persistentReadCount++;
                    return Task.FromResult(new TelemetryInstallationStatus(
                        TelemetryInstallationState.NotInstalled,
                        null,
                        null,
                        false));
                },
                (_, _) =>
                {
                    persistentDelayCount++;
                    return Task.CompletedTask;
                },
                maximumAttempts: 3,
                retryDelay: TimeSpan.Zero)
            .GetAwaiter()
            .GetResult();
        Equal(TelemetryInstallationState.NotInstalled, stillMissing.State);
        Equal(3, persistentReadCount);
        Equal(2, persistentDelayCount);
    }

    static void TelemetryPriorModuleUpdatePreservesUe4ssCore()
    {
        using var scope = new TelemetryStatusScope();
        scope.WriteManifest("0.6.0", createTelemetry: true, usePriorModule: true);
        var before = scope.GetCoreFileHashes();
        scope.WriteTelemetrySentinel();
        scope.AddUnrelatedManifestContent();
        var modsRegistryHash = scope.ReadModsRegistryHash();
        var telemetryHash = scope.ReadTelemetryHash();
        var unrelatedManifestContent = scope.ReadUnrelatedManifestContent();

        var pending = scope.GetStatus();
        Equal(TelemetryInstallationState.UpdateAvailable, pending.State);
        Equal("telemetry-module-update-available", pending.FailureCode);

        scope.ApplyCurrentModuleUpdateAsync().GetAwaiter().GetResult();

        Equal(TelemetryInstallationState.Ready, scope.GetStatus().State);
        Equal(TelemetryInstallationState.Ready, scope.GetStatus().State);
        Equal(TelemetryInstallationManager.CurrentInstallerVersion, scope.ReadInstallerVersion());
        Equal(TelemetryStatusScope.CurrentModuleHash, scope.ReadInstalledModuleHash());
        var after = scope.GetCoreFileHashes();
        Equal(string.Join('|', before), string.Join('|', after));
        Equal(modsRegistryHash, scope.ReadModsRegistryHash());
        Equal(telemetryHash, scope.ReadTelemetryHash());
        Equal(unrelatedManifestContent, scope.ReadUnrelatedManifestContent());
    }

    static void TelemetryTornModuleUpdateRecovers()
    {
        using var scope = new TelemetryStatusScope();
        scope.WriteManifest("0.6.0", createTelemetry: true, usePriorModule: true);
        var before = scope.GetCoreFileHashes();
        scope.SimulateModuleReplacedBeforeManifestCommit();

        var interrupted = scope.GetStatus();
        Equal(TelemetryInstallationState.UpdateAvailable, interrupted.State);
        Equal("telemetry-manifest-update-recovery", interrupted.FailureCode);

        scope.ApplyCurrentModuleUpdateAsync().GetAwaiter().GetResult();

        var recovered = scope.GetStatus();
        Equal(TelemetryInstallationState.Ready, recovered.State);
        Equal(TelemetryInstallationManager.CurrentInstallerVersion, recovered.InstalledVersion);
        Equal(TelemetryStatusScope.CurrentModuleHash, scope.ReadInstalledModuleHash());
        Equal(string.Join('|', before), string.Join('|', scope.GetCoreFileHashes()));
    }

    static void TelemetryMutationLockIsExclusiveAndBounded()
    {
        using var scope = new TelemetryStatusScope();
        using var first = TelemetryInstallationManager
            .AcquireOperationFileLockForTestAsync(TimeSpan.FromSeconds(1))
            .GetAwaiter()
            .GetResult();
        var timedOut = false;
        try
        {
            using var unexpected = TelemetryInstallationManager
                .AcquireOperationFileLockForTestAsync(TimeSpan.Zero)
                .GetAwaiter()
                .GetResult();
        }
        catch (InvalidOperationException exception)
        {
            timedOut = exception.Message == "telemetry-operation-lock-timeout";
        }
        Equal(true, timedOut);

        first.Dispose();
        using var reacquired = TelemetryInstallationManager
            .AcquireOperationFileLockForTestAsync(TimeSpan.FromSeconds(1))
            .GetAwaiter()
            .GetResult();
        Equal(true, reacquired.CanRead);
    }

    static void TelemetryInstallerPayloadMatchesSourceAndRejectsTampering()
    {
        using var scope = new TelemetryPayloadScope();
        var manager = new TelemetryInstallationManager(scope.PackageRoot);
        var stage = manager.StageVerifiedPayloadForTestAsync(scope.RelativePaths).GetAwaiter().GetResult();
        foreach (var relativePath in scope.RelativePaths)
        {
            Equal(true, File.Exists(Path.Combine(stage, relativePath)));
        }

        File.AppendAllText(scope.InstallScriptPath, "\r\n# tampered");
        var integrityRejected = false;
        try
        {
            _ = manager.StageVerifiedPayloadForTestAsync(scope.RelativePaths).GetAwaiter().GetResult();
        }
        catch (CryptographicException exception)
        {
            integrityRejected = exception.Message.Contains("installer-payload-integrity-failed", StringComparison.Ordinal);
        }
        Equal(true, integrityRejected);

        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        var cancellationObserved = false;
        try
        {
            _ = manager.StageVerifiedPayloadForTestAsync(scope.RelativePaths, cancellation.Token).GetAwaiter().GetResult();
        }
        catch (OperationCanceledException)
        {
            cancellationObserved = true;
        }
        Equal(true, cancellationObserved);
    }

    static void TelemetrySetupRejectsInvalidFile()
    {
        using var scope = new TelemetryStatusScope();
        scope.WriteManifest(TelemetryInstallationManager.CurrentInstallerVersion, createTelemetry: false);
        Equal(TelemetryInstallationState.NeedsRepair, scope.GetStatus().State);
    }

    static void TelemetrySetupRejectsEscapingManagedPath()
    {
        using var scope = new TelemetryStatusScope();
        scope.WriteManifest(TelemetryInstallationManager.CurrentInstallerVersion, createTelemetry: true);
        var manifest = JsonNode.Parse(File.ReadAllText(scope.ManifestPath))!.AsObject();
        manifest["createdFiles"]![0]!["path"] = Path.Combine(scope.StateRoot, "outside-managed-file.lua");
        File.WriteAllText(scope.ManifestPath, manifest.ToJsonString());

        var status = scope.GetStatus();
        Equal(TelemetryInstallationState.NeedsRepair, status.State);
        Equal("managed-file-drift", status.FailureCode);
    }

    static void TelemetrySetupBlocksChangedGameBuild()
    {
        using var scope = new TelemetryStatusScope();
        scope.WriteManifest(TelemetryInstallationManager.CurrentInstallerVersion, createTelemetry: true);
        File.AppendAllText(scope.GameExecutablePath, "updated-build");

        var status = scope.GetStatus();
        Equal(TelemetryInstallationState.CompatibilityReviewRequired, status.State);
        Equal("game-build-changed", status.FailureCode);
    }

    static void TelemetrySetupRejectsForgedGameHash()
    {
        using var scope = new TelemetryStatusScope();
        scope.WriteManifest(TelemetryInstallationManager.CurrentInstallerVersion, createTelemetry: true);
        File.WriteAllText(scope.GameExecutablePath, "unapproved-but-self-consistent-build");
        var manifest = JsonNode.Parse(File.ReadAllText(scope.ManifestPath))!.AsObject();
        manifest["game"]!["executableSha256"] = Convert.ToHexString(
            SHA256.HashData(File.ReadAllBytes(scope.GameExecutablePath)));
        File.WriteAllText(scope.ManifestPath, manifest.ToJsonString());

        var status = scope.GetStatus();
        Equal(TelemetryInstallationState.CompatibilityReviewRequired, status.State);
        Equal("game-build-changed", status.FailureCode);
    }

    static void TelemetrySetupRequiresExactUe4ssInventory()
    {
        using var scope = new TelemetryStatusScope();
        scope.WriteManifest(TelemetryInstallationManager.CurrentInstallerVersion, createTelemetry: true);
        var manifest = JsonNode.Parse(File.ReadAllText(scope.ManifestPath))!.AsObject();
        var createdFiles = manifest["createdFiles"]!.AsArray();
        var missingIndex = createdFiles
            .Select((node, index) => (node, index))
            .Single(item => string.Equals(
                item.node!["role"]!.GetValue<string>(),
                "UE4SS UE4SS.dll",
                StringComparison.Ordinal))
            .index;
        createdFiles.RemoveAt(missingIndex);
        File.WriteAllText(scope.ManifestPath, manifest.ToJsonString());

        var status = scope.GetStatus();
        Equal(TelemetryInstallationState.NeedsRepair, status.State);
        Equal("managed-file-drift", status.FailureCode);
    }

    static void TelemetrySetupRecognizesAuditedGameMigration()
    {
        using var scope = new TelemetryStatusScope();
        scope.WriteManifest("0.6.0-preview.7", createTelemetry: true);
        File.WriteAllText(scope.GameExecutablePath, "physics-3.0-audited-build");
        var approvedHash = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(scope.GameExecutablePath)));

        var status = scope.GetStatusForApprovedGame(approvedHash, "26145167");
        Equal(TelemetryInstallationState.UpdateAvailable, status.State);
        Equal("26145167", status.GameBuildId);
    }

    static void SteamPersonaSelectsMostRecentProfile()
    {
        using var scope = new TemporaryDirectory();
        var path = Path.Combine(scope.Path, "loginusers.vdf");
        File.WriteAllText(path, """
            "users"
            {
                "76561190000000001"
                {
                    "PersonaName" "Older Pilot"
                    "MostRecent" "0"
                    "Timestamp" "999"
                }
                "76561190000000002"
                {
                    "PersonaName" "Current Pilot"
                    "MostRecent" "1"
                    "Timestamp" "100"
                }
            }
            """);

        Equal(true, SteamDisplayNameProvider.TryGetDisplayNameFromLoginUsers(path, out var displayName));
        Equal("Current Pilot", displayName);
    }

    static void SteamPersonaRejectsHostileInput()
    {
        using var scope = new TemporaryDirectory();
        var malformedPath = Path.Combine(scope.Path, "malformed.vdf");
        File.WriteAllText(malformedPath, """
            "users"
            {
                "76561190000000003"
                {
                    "PersonaName" "Broken\nPilot"
                    "MostRecent" "1"
                }
            }
            """);
        Equal(false, SteamDisplayNameProvider.TryGetDisplayNameFromLoginUsers(malformedPath, out _));

        var oversizedPath = Path.Combine(scope.Path, "oversized.vdf");
        using (var stream = File.Create(oversizedPath))
        {
            stream.SetLength(1_048_577);
        }
        Equal(false, SteamDisplayNameProvider.TryGetDisplayNameFromLoginUsers(oversizedPath, out _));
    }

    static void SteamAvatarIsPrivateAndBounded()
    {
        using var scope = new TemporaryDirectory();
        var config = Path.Combine(scope.Path, "config");
        var avatarCache = Path.Combine(config, "avatarcache");
        Directory.CreateDirectory(avatarCache);
        const string localAccountId = "76561190000000042";
        var loginUsers = Path.Combine(config, "loginusers.vdf");
        File.WriteAllText(loginUsers, $$"""
            "users"
            {
                "{{localAccountId}}"
                {
                    "PersonaName" "Avatar Pilot"
                    "MostRecent" "1"
                    "Timestamp" "100"
                }
            }
            """);
        var avatarPath = Path.Combine(avatarCache, localAccountId + ".png");
        File.WriteAllBytes(avatarPath, Convert.FromBase64String(
            "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mNk+A8AAQUBAScY42YAAAAASUVORK5CYII="));

        Equal(true, SteamDisplayNameProvider.TryGetProfileFromLoginUsers(loginUsers, out var profile));
        Equal("Avatar Pilot", profile.DisplayName);
        Equal(Path.GetFullPath(avatarPath), profile.AvatarPath);

        var payload = AvatarImageService.TryCreateNetworkPayload(profile.AvatarPath);
        Equal(true, payload is not null && AvatarPayload.IsValidOptional(payload));
        Equal(false, payload!.Contains(localAccountId, StringComparison.Ordinal));
        var jpeg = Convert.FromBase64String(payload);
        Equal(true, jpeg.Length <= AvatarPayload.MaximumDecodedBytes);
        Equal(true, AvatarImageService.IsValidNetworkJpegForTest(jpeg));
        var decoded = AvatarImageService.TryDecodeNetworkPayload(payload) as BitmapSource;
        Equal(48, decoded?.PixelWidth);
        Equal(48, decoded?.PixelHeight);

        var invalidDimensions = jpeg.ToArray();
        var frameOffset = FindJpegFrameOffset(invalidDimensions);
        invalidDimensions[frameOffset + 5] = 0;
        invalidDimensions[frameOffset + 6] = 49;
        Equal(false, AvatarImageService.IsValidNetworkJpegForTest(invalidDimensions));
        Equal(null, AvatarImageService.TryDecodeNetworkPayload(Convert.ToBase64String(invalidDimensions)));

        var metadataBomb = new byte[jpeg.Length + 1029];
        jpeg.AsSpan(0, 2).CopyTo(metadataBomb);
        metadataBomb[2] = 0xFF;
        metadataBomb[3] = 0xE1;
        metadataBomb[4] = 0x04;
        metadataBomb[5] = 0x03;
        jpeg.AsSpan(2).CopyTo(metadataBomb.AsSpan(1031));
        Equal(true, AvatarPayload.IsValidOptional(Convert.ToBase64String(metadataBomb)));
        Equal(false, AvatarImageService.IsValidNetworkJpegForTest(metadataBomb));
        Equal(null, AvatarImageService.TryDecodeNetworkPayload(Convert.ToBase64String(metadataBomb)));
    }

    static void SteamIdentitySharingDefaultsOnAndCanBeDisabled()
    {
        Equal(true, new LocalSettings().ShareSteamProfileWithPeers);
        var discovered = new SteamLocalProfile("Private Pilot", @"C:\private\avatar.jpg");
        var privateIdentity = MainViewModel.SelectSteamProfileForSharing(false, discovered);
        Equal(new SteamLocalProfile("Pilot", null), privateIdentity);
        Equal(discovered, MainViewModel.SelectSteamProfileForSharing(true, discovered));

        Equal(
            discovered.DisplayName,
            MainViewModel.SelectPresentedDisplayName("LOCAL", "LOCAL", privateIdentity.DisplayName, discovered.DisplayName));
        Equal(
            privateIdentity.DisplayName,
            MainViewModel.SelectPresentedDisplayName("REMOTE", "LOCAL", privateIdentity.DisplayName, discovered.DisplayName));
        Equal(
            "local-avatar",
            MainViewModel.SelectPresentedAvatar("LOCAL", "LOCAL", null, "local-avatar"));
        Equal(
            "remote-avatar",
            MainViewModel.SelectPresentedAvatar("REMOTE", "LOCAL", "remote-avatar", "local-avatar"));
    }

    static void InstallerScriptDiagnosticsRedactPaths()
    {
        var diagnostic = TelemetryInstallationManager.RedactPowerShellOutputForTest(
            "C:\\Users\\Example\\AppData\\secret.txt\n" +
            "C:/Users/Example/Documents/private.txt\n" +
            "\\\\server\\share\\private\\capture.json\n" +
            "\\\\?\\C:\\Users\\Example\\device-path.txt\n" +
            "\\\\.\\PhysicalDrive0");
        Equal(false, diagnostic.Contains("Example", StringComparison.OrdinalIgnoreCase));
        Equal(false, diagnostic.Contains("server", StringComparison.OrdinalIgnoreCase));
        Equal(false, diagnostic.Contains("PhysicalDrive", StringComparison.OrdinalIgnoreCase));
        Equal(true, diagnostic.Contains("<path>", StringComparison.Ordinal));
    }

    static void ApplicationUpdaterDeletesRejectedInstaller()
    {
        using var scope = new TemporaryDirectory();
        var rejectedPath = Path.Combine(scope.Path, "rejected.exe");
        File.WriteAllBytes(rejectedPath, [1, 2, 3, 4]);
        Equal(false, ApplicationUpdateService.ValidateInstallerForLaunch(
            rejectedPath,
            new string('A', 64),
            (_, _) => false));
        Equal(false, File.Exists(rejectedPath));

        var acceptedPath = Path.Combine(scope.Path, "accepted.exe");
        File.WriteAllBytes(acceptedPath, [1, 2, 3, 4]);
        Equal(true, ApplicationUpdateService.ValidateInstallerForLaunch(
            acceptedPath,
            new string('A', 64),
            (_, _) => true));
        Equal(true, File.Exists(acceptedPath));
    }

    static void RunReportArchiveVerifiesOpenedPaths()
    {
        using var scope = new TemporaryDirectory();
        var archive = Path.Combine(scope.Path, "FPV Chase & Tag", "Reports");
        Directory.CreateDirectory(archive);
        var report = Path.Combine(archive, "FPVChaseAndTag-host-test.json");
        File.WriteAllText(report, "{}");
        Equal(true, RunReportArchiveService.IsVerifiedReportForTest(archive, report));

        var outside = Path.Combine(scope.Path, "FPVChaseAndTag-client-outside.json");
        File.WriteAllText(outside, "{}");
        Equal(false, RunReportArchiveService.IsVerifiedReportForTest(archive, outside));

        var link = Path.Combine(archive, "FPVChaseAndTag-client-link.json");
        try
        {
            _ = File.CreateSymbolicLink(link, outside);
            Equal(false, RunReportArchiveService.IsVerifiedReportForTest(archive, link));
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            // Some Windows installations require Developer Mode to create the test
            // symlink; regular and escaping-path checks remain deterministic.
        }
    }

}
