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

sealed class RecordingProgress<T> : IProgress<T>
{
    public List<T> Values { get; } = [];

    public void Report(T value) => Values.Add(value);
}

sealed class TemporaryDirectory : IDisposable
{
    public TemporaryDirectory()
    {
        Path = System.IO.Path.Combine(
            AppContext.BaseDirectory,
            "test-data",
            Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path);
    }

    public string Path { get; }

    public void Dispose()
    {
        var fullPath = System.IO.Path.GetFullPath(Path);
        var expectedRoot = System.IO.Path.GetFullPath(System.IO.Path.Combine(
            AppContext.BaseDirectory,
            "test-data"));
        if (fullPath.StartsWith(expectedRoot + System.IO.Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) &&
            Directory.Exists(fullPath))
        {
            Directory.Delete(fullPath, recursive: true);
        }
    }
}

sealed class TelemetryStatusScope : IDisposable
{
    private const string GameFixture = "audited-build";
    private const string ModuleFixture = "-- fixture";
    private const string PriorModuleFixture = "-- prior fixture";
    private const string DwmapiFixture = "fixture-dwmapi";
    private const string Ue4ssFixture = "fixture-ue4ss";
    private const string Ue4ssSettingsFixture = "fixture-settings";
    private readonly TemporaryDirectory _directory = new();
    private readonly string? _previousEnabled = Environment.GetEnvironmentVariable("FPVCT_ENABLE_TEST_OVERRIDES");
    private readonly string? _previousRoot = Environment.GetEnvironmentVariable("FPVCT_TEST_INSTALL_STATE_ROOT");
    private string _telemetryPath = string.Empty;

    public TelemetryStatusScope()
    {
        StateRoot = System.IO.Path.Combine(_directory.Path, "install-state");
        Directory.CreateDirectory(StateRoot);
        Environment.SetEnvironmentVariable("FPVCT_ENABLE_TEST_OVERRIDES", "1");
        Environment.SetEnvironmentVariable("FPVCT_TEST_INSTALL_STATE_ROOT", StateRoot);
    }

    public string StateRoot { get; }
    public string ManifestPath => System.IO.Path.Combine(StateRoot, "install-manifest.json");
    public string GameExecutablePath { get; private set; } = string.Empty;
    public static string CurrentModuleHash => HashText(ModuleFixture);
    private string BinaryDirectory { get; set; } = string.Empty;
    private string ModulePath => System.IO.Path.Combine(
        BinaryDirectory,
        "Mods",
        "FPVChaseAndTagTelemetry",
        "Scripts",
        "main.lua");
    private string TelemetryPath => _telemetryPath;
    private string ModsRegistryPath => System.IO.Path.Combine(BinaryDirectory, "Mods", "mods.txt");

    public TelemetryInstallationStatus GetStatus() => GetStatusForApprovedGame(
        Convert.ToHexString(SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(GameFixture))),
        "25207393");

    public TelemetryInstallationStatus GetStatusForApprovedGame(string gameSha256, string buildId)
    {
        if (!Directory.Exists(StateRoot))
        {
            throw new InvalidOperationException("telemetry-test-state-root-missing");
        }
        return TelemetryInstallationManager.GetStatusForTest(
            gameSha256,
            buildId,
            Convert.ToHexString(SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(ModuleFixture))),
            Convert.ToHexString(SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(DwmapiFixture))),
            Convert.ToHexString(SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(Ue4ssFixture))),
            Convert.ToHexString(SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(Ue4ssSettingsFixture))),
            HashText(PriorModuleFixture),
            "0.6.0");
    }

    public void WriteManifest(string version, bool createTelemetry, bool usePriorModule = false)
    {
        var binaryDirectory = System.IO.Path.Combine(_directory.Path, "game", "Uncrashed", "Binaries", "Win64");
        BinaryDirectory = binaryDirectory;
        GameExecutablePath = System.IO.Path.Combine(binaryDirectory, "Uncrashed-Win64-Shipping.exe");
        var telemetryPath = System.IO.Path.Combine(binaryDirectory, "Mods", "FPVChaseAndTagTelemetry", "Scripts",
            usePriorModule ? "uncrashed-v1.bin" : "uncrashed-v2.bin");
        _telemetryPath = telemetryPath;
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(telemetryPath)!);
        File.WriteAllText(GameExecutablePath, GameFixture);
        var modulePath = System.IO.Path.Combine(binaryDirectory, "Mods", "FPVChaseAndTagTelemetry", "Scripts", "main.lua");
        File.WriteAllText(modulePath, usePriorModule ? PriorModuleFixture : ModuleFixture);
        var dwmapiPath = System.IO.Path.Combine(binaryDirectory, "dwmapi.dll");
        var ue4ssPath = System.IO.Path.Combine(binaryDirectory, "UE4SS.dll");
        var ue4ssSettingsPath = System.IO.Path.Combine(binaryDirectory, "UE4SS-settings.ini");
        File.WriteAllText(dwmapiPath, DwmapiFixture);
        File.WriteAllText(ue4ssPath, Ue4ssFixture);
        File.WriteAllText(ue4ssSettingsPath, Ue4ssSettingsFixture);
        var modsPath = System.IO.Path.Combine(binaryDirectory, "Mods", "mods.txt");
        File.WriteAllText(modsPath, "FPVChaseAndTagTelemetry : 1");
        if (createTelemetry)
        {
            using var stream = File.Create(telemetryPath);
            stream.SetLength(usePriorModule ? 256 : 1024);
        }
        else if (File.Exists(telemetryPath))
        {
            File.Delete(telemetryPath);
        }

        var manifest = new
        {
            schemaVersion = 1,
            application = "FPV Chase & Tag",
            installerVersion = version,
            game = new
            {
                buildId = "25207393",
                binaryDirectory,
                executableSha256 = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(GameExecutablePath))),
            },
            ue4ss = new
            {
                version = "3.0.1",
                archiveSha256 = "4B47D4BCEDDD2F561A4E395BFA00924CCFC945AF576A2D0C613E6537846C57EC",
                installedByThisProject = true,
                preexistingCoreFiles = Array.Empty<object>(),
            },
            telemetry = new
            {
                protocol = usePriorModule ? 1 : 2,
                outputPath = telemetryPath,
                fileSize = usePriorModule ? 256 : 1024,
            },
            createdFiles = new[]
            {
                new
                {
                    path = modulePath,
                    role = "FPV Chase & Tag telemetry module",
                    sha256 = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(modulePath))),
                },
                new
                {
                    path = dwmapiPath,
                    role = "UE4SS dwmapi.dll",
                    sha256 = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(dwmapiPath))),
                },
                new
                {
                    path = ue4ssPath,
                    role = "UE4SS UE4SS.dll",
                    sha256 = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(ue4ssPath))),
                },
                new
                {
                    path = ue4ssSettingsPath,
                    role = "UE4SS UE4SS-settings.ini",
                    sha256 = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(ue4ssSettingsPath))),
                },
                new
                {
                    path = modsPath,
                    role = "UE4SS mod registry",
                    sha256 = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(modsPath))),
                },
            },
            modifiedFiles = Array.Empty<object>(),
        };
        File.WriteAllText(ManifestPath, JsonSerializer.Serialize(manifest));
    }

    public string WriteManifestWithEmptyRegistryBackup()
    {
        WriteManifest(TelemetryInstallationManager.CurrentInstallerVersion, createTelemetry: true);

        var manifest = JsonNode.Parse(File.ReadAllText(ManifestPath))!.AsObject();
        var createdFiles = manifest["createdFiles"]!.AsArray();
        var preexistingCoreFiles = new JsonArray();
        for (var index = createdFiles.Count - 1; index >= 0; index--)
        {
            var record = createdFiles[index]!.AsObject();
            var role = record["role"]!.GetValue<string>();
            if (role.StartsWith("UE4SS ", StringComparison.Ordinal) &&
                !string.Equals(role, "UE4SS mod registry", StringComparison.Ordinal))
            {
                preexistingCoreFiles.Add(new JsonObject
                {
                    ["path"] = record["path"]!.GetValue<string>(),
                    ["sha256"] = record["sha256"]!.GetValue<string>(),
                });
                createdFiles.RemoveAt(index);
            }
            else if (string.Equals(role, "UE4SS mod registry", StringComparison.Ordinal))
            {
                createdFiles.RemoveAt(index);
            }
        }

        manifest["ue4ss"]!["installedByThisProject"] = false;
        manifest["ue4ss"]!["preexistingCoreFiles"] = preexistingCoreFiles;

        var backupPath = System.IO.Path.Combine(StateRoot, "mods.txt.before-install.bin");
        File.WriteAllBytes(backupPath, []);
        var modifiedFiles = new JsonArray
        {
            new JsonObject
            {
                ["path"] = ModsRegistryPath,
                ["role"] = "UE4SS mod registry",
                ["beforeSha256"] = HashFile(backupPath),
                ["afterSha256"] = HashFile(ModsRegistryPath),
                ["backupPath"] = backupPath,
            },
        };
        manifest["modifiedFiles"] = modifiedFiles;
        File.WriteAllText(ManifestPath, manifest.ToJsonString());
        return backupPath;
    }

    public async Task ApplyCurrentModuleUpdateAsync()
    {
        var stagedModulePath = System.IO.Path.Combine(StateRoot, "current-main.lua");
        await File.WriteAllTextAsync(stagedModulePath, ModuleFixture);
        await TelemetryInstallationManager.ApplyTelemetryModuleUpdateForTestAsync(
            stagedModulePath,
            HashText(GameFixture),
            "25207393",
            HashText(ModuleFixture),
            HashText(PriorModuleFixture),
            "0.6.0",
            HashText(DwmapiFixture),
            HashText(Ue4ssFixture),
            HashText(Ue4ssSettingsFixture));
    }

    public string[] GetCoreFileHashes() =>
    [
        HashFile(System.IO.Path.Combine(BinaryDirectory, "dwmapi.dll")),
        HashFile(System.IO.Path.Combine(BinaryDirectory, "UE4SS.dll")),
        HashFile(System.IO.Path.Combine(BinaryDirectory, "UE4SS-settings.ini")),
    ];

    public string ReadInstalledModuleHash() => HashFile(ModulePath);

    public void SimulateModuleReplacedBeforeManifestCommit() => File.WriteAllText(ModulePath, ModuleFixture);

    public void WriteTelemetrySentinel() => File.WriteAllBytes(
        TelemetryPath,
        Enumerable.Range(0, 256).Select(value => (byte)value).ToArray());

    public string ReadTelemetryHash() => HashFile(TelemetryPath);

    public string ReadModsRegistryHash() => HashFile(ModsRegistryPath);

    public void AddUnrelatedManifestContent()
    {
        var manifest = JsonNode.Parse(File.ReadAllText(ManifestPath))!.AsObject();
        manifest["unrelatedFixture"] = new JsonObject
        {
            ["keep"] = "unchanged",
            ["count"] = 7,
        };
        File.WriteAllText(ManifestPath, manifest.ToJsonString());
    }

    public string ReadUnrelatedManifestContent() => JsonNode.Parse(File.ReadAllText(ManifestPath))!
        ["unrelatedFixture"]!.ToJsonString();

    public string ReadInstallerVersion() => JsonNode.Parse(File.ReadAllText(ManifestPath))!
        ["installerVersion"]!.GetValue<string>();

    private static string HashText(string value) => Convert.ToHexString(
        SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(value)));

    private static string HashFile(string path) => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path)));

    public void Dispose()
    {
        Environment.SetEnvironmentVariable("FPVCT_ENABLE_TEST_OVERRIDES", _previousEnabled);
        Environment.SetEnvironmentVariable("FPVCT_TEST_INSTALL_STATE_ROOT", _previousRoot);
        _directory.Dispose();
    }
}

sealed class TelemetryPayloadScope : IDisposable
{
    private readonly TemporaryDirectory _directory = new();
    private readonly string? _previousEnabled = Environment.GetEnvironmentVariable("FPVCT_ENABLE_TEST_OVERRIDES");
    private readonly string? _previousStagingRoot = Environment.GetEnvironmentVariable("FPVCT_TEST_INSTALLER_STAGING_ROOT");

    public TelemetryPayloadScope()
    {
        var projectRoot = FindProjectRoot();
        PackageRoot = Path.Combine(_directory.Path, "package");
        StagingRoot = Path.Combine(_directory.Path, "stage");
        RelativePaths =
        [
            Path.Combine("tools", "install-telemetry-mod.ps1"),
            Path.Combine("tools", "uninstall-telemetry-mod.ps1"),
            Path.Combine("mods", "FPVChaseAndTagTelemetry", "scripts", "main.lua"),
        ];
        foreach (var relativePath in RelativePaths)
        {
            var destination = Path.Combine(PackageRoot, relativePath);
            Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
            File.Copy(Path.Combine(projectRoot, relativePath), destination);
            if (string.Equals(Path.GetExtension(destination), ".ps1", StringComparison.OrdinalIgnoreCase))
            {
                var script = File.ReadAllText(destination).ReplaceLineEndings("\r\n");
                File.WriteAllText(destination, script,
                    new System.Text.UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
            }
        }
        Environment.SetEnvironmentVariable("FPVCT_ENABLE_TEST_OVERRIDES", "1");
        Environment.SetEnvironmentVariable("FPVCT_TEST_INSTALLER_STAGING_ROOT", StagingRoot);
    }

    public string PackageRoot { get; }
    public string StagingRoot { get; }
    public string[] RelativePaths { get; }
    public string InstallScriptPath => Path.Combine(PackageRoot, RelativePaths[0]);

    public void Dispose()
    {
        Environment.SetEnvironmentVariable("FPVCT_ENABLE_TEST_OVERRIDES", _previousEnabled);
        Environment.SetEnvironmentVariable("FPVCT_TEST_INSTALLER_STAGING_ROOT", _previousStagingRoot);
        _directory.Dispose();
    }

    private static string FindProjectRoot()
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            if (File.Exists(Path.Combine(directory.FullName, "FPVChaseAndTag.slnx")))
            {
                return directory.FullName;
            }
        }
        throw new DirectoryNotFoundException("project-root-not-found");
    }
}

sealed class AppManualClock : IMonotonicClock
{
    private long _timestamp;

    public long GetTimestamp() => _timestamp;

    public TimeSpan GetElapsedTime(long startingTimestamp, long endingTimestamp) =>
        TimeSpan.FromTicks(endingTimestamp - startingTimestamp);

    public void Advance(TimeSpan elapsed) => _timestamp += elapsed.Ticks;
}

sealed class QueuedSynchronizationContext : SynchronizationContext
{
    private readonly Queue<(SendOrPostCallback Callback, object? State)> _pending = [];

    public int PendingCallbacks => _pending.Count;

    public override void Post(SendOrPostCallback d, object? state) => _pending.Enqueue((d, state));

    public void DrainOne()
    {
        if (_pending.TryDequeue(out var work))
        {
            work.Callback(work.State);
        }
    }

    public void Drain()
    {
        while (_pending.TryDequeue(out var work))
        {
            work.Callback(work.State);
        }
    }
}
