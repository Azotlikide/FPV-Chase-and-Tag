using System.Security.Cryptography;
using System.Text.Json.Nodes;
using FPVChaseAndTag.Installation;

partial class Program
{
    // SIMULATION / DEMO. No registry discovery, game process or real Steam library.
    static void TelemetryDiscoveryAndSchemaAreBounded()
    {
        using var scope = new TelemetryStatusScope();
        File.WriteAllText(scope.ManifestPath, """{"schemaVersion":9999999999}""");
        var invalid = scope.GetStatus();
        Equal(TelemetryInstallationState.NeedsRepair, invalid.State);
        Equal("manifest-identity-invalid", invalid.FailureCode);

        var paths = TelemetryInstallationManager.ParseSteamLibraryPaths("""
            "path" "D:\\Games\\Été 東京"
            "path" "Z:/More Games"
            "path" "X:relative"
            "path" "\\\\host\\share"
            """).ToArray();
        Equal(2, paths.Length);
        Equal(@"D:\Games\Été 東京", paths[0]);
        Equal(@"Z:\More Games", paths[1]);

        var steam = Directory.CreateDirectory(Path.Combine(scope.StateRoot, "Steam")).FullName;
        var library = Path.Combine(scope.StateRoot, "Jeux été", new string('x', 96), new string('y', 96));
        var other = Path.Combine(scope.StateRoot, "Other");
        var stale = CreateSteamInstall(steam, "1682970", withExecutable: false);
        var expected = CreateSteamInstall(library, "1682970", withExecutable: true);
        _ = CreateSteamInstall(other, "123", withExecutable: true);
        File.WriteAllText(Path.Combine(steam, "steamapps", "libraryfolders.vdf"),
            $"\"path\" \"{library.Replace("\\", "\\\\", StringComparison.Ordinal)}\"");
        Equal(expected, TelemetryInstallationManager.ResolveGameDirectoryFromRoots([steam, other, library]));
        Equal(expected, TelemetryInstallationManager.ResolveGameDirectoryFromRoots([steam, other]));
        try
        {
            TelemetryInstallationManager.ResolveGameDirectory(expected);
            throw new InvalidOperationException("An unaudited game build was accepted for staging.");
        }
        catch (InvalidOperationException error) when (error.Message == "compatibility-review-required")
        {
        }

        File.WriteAllText(Path.Combine(stale, "Uncrashed-Win64-Shipping.exe"), "fixture");
        try
        {
            TelemetryInstallationManager.ResolveGameDirectoryFromRoots([steam]);
            throw new InvalidOperationException("Ambiguous installations must require manual selection.");
        }
        catch (InvalidOperationException error) when (error.Message == "multiple-uncrashed-installations-found")
        {
        }

        static string CreateSteamInstall(string root, string appId, bool withExecutable)
        {
            var apps = Path.Combine(root, "steamapps");
            var binaries = Directory.CreateDirectory(
                Path.Combine(apps, "common", "Jeu été", "Uncrashed", "Binaries", "Win64")).FullName;
            File.WriteAllText(Path.Combine(apps, "appmanifest_1682970.acf"),
                $"\"appid\" \"{appId}\"\n\"installdir\" \"Jeu été\"");
            if (withExecutable)
                File.WriteAllText(Path.Combine(binaries, "Uncrashed-Win64-Shipping.exe"), "fixture");
            return binaries;
        }

        TelemetryUpdateRollsBackLockedManifest();
        TelemetryUpdateHonorsForeignOutput();
        TelemetryArchiveStagingStaysOffline();
    }

    static void TelemetryArchiveStagingStaysOffline()
    {
        using var scope = new TelemetryPayloadScope();
        var manager = new TelemetryInstallationManager(scope.PackageRoot);
        var progress = new RecordingProgress<TelemetrySetupProgress>();
        const string archive = "artifacts/downloads/UE4SS_v3.0.1.zip";
        var staged = Path.Combine(scope.StagingRoot, TelemetryInstallationManager.CurrentInstallerVersion, archive);
        foreach (var path in scope.RelativePaths)
        {
            manager.StageVerifiedPayloadForTestAsync([path], progress).GetAwaiter().GetResult();
            Equal(false, File.Exists(staged));
            Equal("verifying", progress.Values.Single().Step);
            progress.Values.Clear();
        }

        // An invalid cache cannot start a download through the test entry point.
        Directory.CreateDirectory(Path.GetDirectoryName(staged)!);
        File.WriteAllText(staged, "unverified cache");
        var fullPayload = scope.RelativePaths.Append(archive).ToArray();
        try
        {
            manager.StageVerifiedPayloadForTestAsync(fullPayload, progress).GetAwaiter().GetResult();
            throw new InvalidOperationException("Unverified archive was accepted.");
        }
        catch (InvalidOperationException error) when (error.Message == "ue4ss-download-failed")
        {
            Equal("unverified cache", File.ReadAllText(staged));
            Equal(false, progress.Values.Any(value => value.Step == "downloading"));
            progress.Values.Clear();
        }

        // Optionally exercise the exact approved cache when already available
        // in a developer checkout. A clean checkout needs no download.
        for (var root = new DirectoryInfo(AppContext.BaseDirectory); root is not null; root = root.Parent)
        {
            if (!File.Exists(Path.Combine(root.FullName, "FPVChaseAndTag.slnx"))) continue;
            var source = Path.Combine(root.FullName, archive);
            if (!File.Exists(source)) break;
            var info = new FileInfo(source);
            Equal(false, info.Attributes.HasFlag(FileAttributes.ReparsePoint));
            Equal(5_523_402L, info.Length);
            File.Copy(source, staged, overwrite: true);
            using var held = File.Open(staged, FileMode.Open, FileAccess.Read, FileShare.Read);
            Equal("4B47D4BCEDDD2F561A4E395BFA00924CCFC945AF576A2D0C613E6537846C57EC",
                Convert.ToHexString(SHA256.HashData(held)));
            manager.StageVerifiedPayloadForTestAsync(fullPayload, progress).GetAwaiter().GetResult();
            Equal(fullPayload.Length, progress.Values.Count);
            Equal(true, progress.Values.All(value => value.Step == "verifying"));
            Equal(100, progress.Values[^1].Percent);
            Equal(false, File.Exists(Path.Combine(scope.PackageRoot, archive)));
            break;
        }
    }

    static void TelemetryUpdateRollsBackLockedManifest()
    {
        using var scope = new TelemetryStatusScope();
        scope.WriteManifest("0.6.0", createTelemetry: true, usePriorModule: true);
        var original = File.ReadAllText(scope.ManifestPath);
        var moduleHash = scope.ReadInstalledModuleHash();
        var output = JsonNode.Parse(original)!["telemetry"]!["outputPath"]!.GetValue<string>();
        var currentOutput = Path.Combine(Path.GetDirectoryName(output)!, "uncrashed-v2.bin");
        using (File.Open(scope.ManifestPath, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            try
            {
                scope.ApplyCurrentModuleUpdateAsync().GetAwaiter().GetResult();
                throw new InvalidOperationException("A locked manifest was replaced.");
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                Equal(moduleHash, scope.ReadInstalledModuleHash());
                Equal(original, File.ReadAllText(scope.ManifestPath));
                Equal(false, File.Exists(currentOutput));
            }
        }
        scope.ApplyCurrentModuleUpdateAsync().GetAwaiter().GetResult();
        Equal(TelemetryInstallationState.Ready, scope.GetStatus().State);
        Equal(true, JsonNode.Parse(File.ReadAllText(scope.ManifestPath))!["telemetry"]!["ownedMutableFile"]!.GetValue<bool>());
    }

    static void TelemetryUpdateHonorsForeignOutput()
    {
        using var scope = new TelemetryStatusScope();
        scope.WriteManifest("0.6.0", createTelemetry: true, usePriorModule: true);
        var manifest = JsonNode.Parse(File.ReadAllText(scope.ManifestPath))!;
        var telemetry = manifest["telemetry"]!;
        var output = Path.Combine(Path.GetDirectoryName(telemetry["outputPath"]!.GetValue<string>())!, "uncrashed-v2.bin");
        File.WriteAllBytes(output, new byte[1024]);
        telemetry["outputPath"] = output;
        telemetry["protocol"] = 2;
        telemetry["fileSize"] = 1024;
        telemetry["ownedMutableFile"] = false;
        File.WriteAllText(scope.ManifestPath, manifest.ToJsonString());
        scope.ApplyCurrentModuleUpdateAsync().GetAwaiter().GetResult();
        Equal(TelemetryInstallationState.Ready, scope.GetStatus().State);
        Equal(false, JsonNode.Parse(File.ReadAllText(scope.ManifestPath))!["telemetry"]!["ownedMutableFile"]!.GetValue<bool>());
    }
}
