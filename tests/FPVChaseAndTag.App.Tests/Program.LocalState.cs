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
    static void NetworkRuntimePresence()
    {
        Equal("https://aka.ms/vc14/vc_redist.x64.exe", NetworkRuntime.DownloadUrl);
        const string root = @"C:\Windows\System32";
        var files = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            Path.Combine(root, "VCRUNTIME140.dll"),
            Path.Combine(root, "VCRUNTIME140_1.dll"),
            Path.Combine(root, "MSVCP140.dll"),
        };
        Equal(true, NetworkRuntime.HasRuntimeFiles(root, files.Contains));
        foreach (var file in files)
        {
            var without = new HashSet<string>(files) { Path.Combine(root, "vcruntime140_cor3.dll") };
            without.Remove(file);
            Equal(false, NetworkRuntime.HasRuntimeFiles(root, without.Contains));
        }
        Equal(false, NetworkRuntime.HasRuntimeFiles(".", _ => throw new InvalidOperationException()));
    }

    static void LocalSettingsRoundTrip()
    {
        using var scope = new TemporaryDirectory();
        var path = Path.Combine(scope.Path, "settings.json");
        var expected = new LocalSettings(
            CaptureDistanceMeters: 2.5d,
            CooldownSeconds: 4d,
            DurationMinutes: 18,
            InfectionRotationCount: 3,
            ScoreGapEasyHunterEnabled: true,
            ScoreGapEasyHunterMaximumRadiusMeters: 7.5d,
            ScoreGapEasyHunterFullAssistSeconds: 180,
            RematchAutoReturnSeconds: 25,
            RecordDetailedDiagnostics: true,
            LastSessionMode: "create",
            RememberLastSessionMode: false,
            MinimizeToSystemTray: true,
            InterfaceScalePercent: 125,
            ReduceMotion: true,
            SaveRunReports: false,
            OverlayDisplayId: @"\\.\DISPLAY2",
            MasterVolumePercent: 84,
            EvaderRoleSoundVolumePercent: 42,
            HunterRoleSoundVolumePercent: 57,
            VictorySoundVolumePercent: 66,
            DefeatSoundVolumePercent: 31,
            EvaderRoleSoundId: "049",
            HunterRoleSoundId: "121",
            VictorySoundId: MatchResultSoundCatalog.DefaultVictorySoundId,
            DefeatSoundId: MatchResultSoundCatalog.DefaultDefeatSoundId,
             SynchronizeRoleSounds: false,
             CheckForApplicationUpdates: false,
             DismissedApplicationUpdateVersion: "1.2.3",
             HudEditorPlacement: new HudEditorWindowPlacement(
                 @"\\.\DISPLAY2",
                 LeftPixels: 120,
                 TopPixels: 80,
                 WidthPixels: 720,
                 HeightPixels: 900));
        LocalSettings.SaveToPath(path, expected);
        Equal(expected, LocalSettings.LoadFromPath(path));
    }

    static void WindowsTermsRequireConsent()
    {
        using var scope = new TemporaryDirectory();
        var path = Path.Combine(scope.Path, "terms.json");
        Equal(false, WindowsComponentTerms.Confirm(path, () => false));
        Equal(false, File.Exists(path));
        Equal(true, WindowsComponentTerms.Confirm(path, () => true));
        Equal(true, WindowsComponentTerms.Confirm(path, () => throw new InvalidOperationException("Asked twice.")));
        foreach (var invalid in new[] { "{}", "{\"accepted\":\"previous edition\"}", "{", new string('x', 129) })
        {
            File.WriteAllText(path, invalid);
            Equal(false, WindowsComponentTerms.Confirm(path, () => false));
            Equal(invalid, File.ReadAllText(path));
        }
        var blocked = Path.Combine(path, "unwritable.json");
        Equal(true, WindowsComponentTerms.Confirm(blocked, () => true));
        Equal(false, WindowsComponentTerms.Confirm(blocked, () => false));
    }

    static void FreshLobbyDefaultsMatchRequestedValues()
    {
        var settings = new LocalSettings();
        Equal(1.5d, settings.CaptureDistanceMeters);
        Equal(2d, settings.CooldownSeconds);
        Equal(5, settings.DurationMinutes);
        Equal(10, settings.RematchAutoReturnSeconds);
        Equal(1, settings.InfectionRotationCount);
        Equal(false, settings.ScoreGapEasyHunterEnabled);
        Equal(4d, settings.ScoreGapEasyHunterMaximumRadiusMeters);
        Equal(120, settings.ScoreGapEasyHunterFullAssistSeconds);
        Equal(100, settings.MasterVolumePercent);
        Equal(70, settings.EvaderRoleSoundVolumePercent);
        Equal(70, settings.HunterRoleSoundVolumePercent);
        Equal(80, settings.VictorySoundVolumePercent);
        Equal(80, settings.DefeatSoundVolumePercent);
        Equal(RoleSoundCatalog.DefaultSoundId, settings.EvaderRoleSoundId);
        Equal(RoleSoundCatalog.DefaultSoundId, settings.HunterRoleSoundId);
        Equal(MatchResultSoundCatalog.DefaultVictorySoundId, settings.VictorySoundId);
        Equal(MatchResultSoundCatalog.DefaultDefeatSoundId, settings.DefeatSoundId);
        Equal(true, settings.SynchronizeRoleSounds);
        Equal(true, settings.ShareSteamProfileWithPeers);
        Equal(LocalSettings.CurrentSteamProfileSharingDefaultVersion, settings.SteamProfileSharingDefaultVersion);
        Equal(true, settings.CheckForApplicationUpdates);
        Equal(string.Empty, settings.DismissedApplicationUpdateVersion);
    }

    static void SteamSharingPreservesSavedChoices()
    {
        using var scope = new TemporaryDirectory();
        var path = Path.Combine(scope.Path, "settings.json");
        Equal(true, LocalSettings.LoadFromPath(path).ShareSteamProfileWithPeers);
        Equal(true, LocalSettings.LoadFromPath(Path.Combine(scope.Path, "fresh", "settings.json")).ShareSteamProfileWithPeers);
        foreach (var (json, expected) in new[]
        {
            ("""{"ShareSteamProfileWithPeers":false}""", false),
            ("""{"ShareSteamProfileWithPeers":true}""", true),
            ("""{"ShareSteamProfileWithPeers":false,"SteamProfileSharingDefaultVersion":0}""", false),
            ("""{"ShareSteamProfileWithPeers":false,"RoleSoundVolumePercent":"bad"}""", false),
            ("""{"ShareSteamProfileWithPeers":false,"SteamProfileSharingDefaultVersion":1}""", false),
            ("""{"SteamProfileSharingDefaultVersion":1}""", false),
            ("{}", false),
        })
        {
            File.WriteAllText(path, json);
            var result = LocalSettings.LoadFromPathWithStatus(path);
            Equal(null, result.Notice);
            Equal(expected, result.Settings.ShareSteamProfileWithPeers);
            Equal(LocalSettings.CurrentSteamProfileSharingDefaultVersion, result.Settings.SteamProfileSharingDefaultVersion);
            LocalSettings.SaveToPath(path, result.Settings with { MasterVolumePercent = 37 });
            Equal(expected, LocalSettings.LoadFromPath(path).ShareSteamProfileWithPeers);
        }
    }

    static void SteamSharingRecoversPrivately()
    {
        using var scope = new TemporaryDirectory();
        var path = Path.Combine(scope.Path, "settings.json");
        foreach (var json in new[]
        {
            """{"ShareSteamProfileWithPeers":false,"ShareSteamProfileWithPeers":true}""",
            """{"ShareSteamProfileWithPeers":"false"}""",
            """{"ShareSteamProfileWithPeers":false,"SteamProfileSharingDefaultVersion":null}""",
            "{",
        })
        {
            File.WriteAllText(path, json);
            var recovery = LocalSettings.LoadFromPathWithStatus(path);
            Equal(false, recovery.Settings.ShareSteamProfileWithPeers);
            Equal("settings-json-invalid", recovery.Notice?.Reason);
            Equal(true, File.Exists(recovery.Notice?.QuarantinePath));
            Equal(false, LocalSettings.LoadFromPath(path).ShareSteamProfileWithPeers);
            Equal(true, LocalSettings.LoadFromPath(Path.Combine(scope.Path, "other.json")).ShareSteamProfileWithPeers);
        }

        LocalSettings.SaveToPath(path, new LocalSettings(ShareSteamProfileWithPeers: true));
        using (File.Open(path, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            var locked = LocalSettings.LoadFromPathWithStatus(path);
            Equal("settings-unreadable", locked.Notice?.Reason);
            Equal(false, locked.Settings.ShareSteamProfileWithPeers);
        }
        Equal(true, LocalSettings.LoadFromPath(path).ShareSteamProfileWithPeers);
    }

    static void LocalSettingsRejectHostileValues()
    {
        using var scope = new TemporaryDirectory();
        var path = Path.Combine(scope.Path, "settings.json");
        LocalSettings.SaveToPath(path, new LocalSettings(
            CaptureDistanceMeters: double.NaN,
            CooldownSeconds: 999999,
            DurationMinutes: -50,
            InfectionRotationCount: 99,
            ScoreGapEasyHunterEnabled: true,
            ScoreGapEasyHunterMaximumRadiusMeters: double.NaN,
            ScoreGapEasyHunterFullAssistSeconds: 0,
            RematchAutoReturnSeconds: 999,
            RecordDetailedDiagnostics: true,
            LastSessionMode: "hostile",
            InterfaceScalePercent: 777, OverlayDisplayId: "hostile",
            MasterVolumePercent: 999,
            EvaderRoleSoundVolumePercent: -5,
            HunterRoleSoundVolumePercent: 999,
            VictorySoundVolumePercent: -50,
            DefeatSoundVolumePercent: 500,
            EvaderRoleSoundId: "../../escape",
            HunterRoleSoundId: "999",
            VictorySoundId: "../../escape",
            DefeatSoundId: "not-a-cue",
             SynchronizeRoleSounds: false,
             DismissedApplicationUpdateVersion: "../../hostile",
             HudEditorPlacement: new HudEditorWindowPlacement(
                 "hostile",
                 LeftPixels: int.MaxValue,
                 TopPixels: int.MinValue,
                 WidthPixels: 1,
                 HeightPixels: 50_000)));
        var settings = LocalSettings.LoadFromPath(path);
        Equal(1.5d, settings.CaptureDistanceMeters);
        Equal(30d, settings.CooldownSeconds);
        Equal(1, settings.DurationMinutes);
        Equal(30, settings.RematchAutoReturnSeconds);
        Equal(3, settings.InfectionRotationCount);
        Equal(true, settings.ScoreGapEasyHunterEnabled);
        Equal(4d, settings.ScoreGapEasyHunterMaximumRadiusMeters);
        Equal(1, settings.ScoreGapEasyHunterFullAssistSeconds);
        Equal(true, settings.RecordDetailedDiagnostics);
        Equal("join", settings.LastSessionMode);
        Equal(100, settings.InterfaceScalePercent);
        Equal(string.Empty, settings.OverlayDisplayId);
        Equal(100, settings.MasterVolumePercent);
        Equal(0, settings.EvaderRoleSoundVolumePercent);
        Equal(100, settings.HunterRoleSoundVolumePercent);
        Equal(0, settings.VictorySoundVolumePercent);
        Equal(100, settings.DefeatSoundVolumePercent);
        Equal(RoleSoundCatalog.DefaultSoundId, settings.EvaderRoleSoundId);
        Equal(RoleSoundCatalog.DefaultSoundId, settings.HunterRoleSoundId);
        Equal(MatchResultSoundCatalog.DefaultVictorySoundId, settings.VictorySoundId);
        Equal(MatchResultSoundCatalog.DefaultDefeatSoundId, settings.DefeatSoundId);
        Equal(string.Empty, settings.DismissedApplicationUpdateVersion);
        Equal(null, settings.HudEditorPlacement);
    }

    static void LocalSettingsAreBoundedQuarantinedAndAtomic()
    {
        using var scope = new TemporaryDirectory();

        var oversizedPath = Path.Combine(scope.Path, "oversized-settings.json");
        File.WriteAllBytes(oversizedPath, new byte[LocalSettings.MaximumSettingsBytes + 1]);
        var oversized = LocalSettings.LoadFromPathWithStatus(oversizedPath);
        Equal(new LocalSettings(ShareSteamProfileWithPeers: false), oversized.Settings);
        Equal("settings-size-invalid", oversized.Notice?.Reason);
        Equal(false, File.Exists(oversizedPath));
        Equal(true, oversized.Notice?.QuarantinePath is { } oversizedQuarantine && File.Exists(oversizedQuarantine));

        var deepPath = Path.Combine(scope.Path, "deep-settings.json");
        var deepJson = "{}";
        for (var depth = 0; depth < LocalSettings.MaximumJsonDepth + 2; depth++)
        {
            deepJson = "{\"nested\":" + deepJson + "}";
        }
        File.WriteAllText(deepPath, deepJson);
        var deep = LocalSettings.LoadFromPathWithStatus(deepPath);
        Equal("settings-json-invalid", deep.Notice?.Reason);
        Equal(false, File.Exists(deepPath));
        Equal(true, deep.Notice?.QuarantinePath is { } deepQuarantine && File.Exists(deepQuarantine));

        var savedPath = Path.Combine(scope.Path, "settings.json");
        LocalSettings.SaveToPath(savedPath, new LocalSettings(ShareSteamProfileWithPeers: true));
        Equal(true, File.Exists(savedPath));
        Equal(true, LocalSettings.LoadFromPath(savedPath).ShareSteamProfileWithPeers);
        Equal(0, Directory.EnumerateFiles(scope.Path, ".settings.json.*.tmp").Count());
    }

    static void PersistenceBoundaryOwnsLocalStorage()
    {
        Equal("FPVChaseAndTag.Persistence", typeof(BoundedJsonFile).Assembly.GetName().Name);
        using var scope = new TemporaryDirectory();

        var jsonPath = Path.Combine(scope.Path, "state.json");
        var predictableTemporary = jsonPath + ".tmp";
        File.WriteAllText(predictableTemporary, "unrelated");
        AtomicFile.WriteAllText(jsonPath, "{\"schemaVersion\":1}", maximumBytes: 1024);
        var json = BoundedJsonFile.Read(jsonPath, maximumBytes: 1024, maximumDepth: 8, quarantineInvalid: true);
        Equal(BoundedJsonFileStatus.Loaded, json.Status);
        Equal("unrelated", File.ReadAllText(predictableTemporary));
        Equal(0, Directory.EnumerateFiles(scope.Path, ".state.json.*.tmp").Count());

        var archiveRoot = Path.Combine(scope.Path, "archive", "reports");
        var archive = new SafeArchiveStore(archiveRoot, "Report-", ".json", maximumFileBytes: 4096);
        var saved = archive.SaveNew("Report-host.json", System.Text.Encoding.UTF8.GetBytes("{}"));
        Equal(true, archive.IsVerifiedFile(saved));
        Equal(1, archive.List().Count);
        var exported = Path.Combine(scope.Path, "exported.json");
        archive.Export("Report-host.json", saved, exported);
        Equal("{}", File.ReadAllText(exported));
    }

    static void LegacyRoleVolumeMigrates()
    {
        using var scope = new TemporaryDirectory();
        var path = Path.Combine(scope.Path, "settings.json");
        File.WriteAllText(path, """
            {
              "Language": "fr",
              "RoleSoundVolumePercent": 33,
              "EvaderRoleSoundId": "049",
              "HunterRoleSoundId": "121",
              "SynchronizeRoleSounds": false
            }
            """);
        var settings = LocalSettings.LoadFromPath(path);
        Equal(100, settings.MasterVolumePercent);
        Equal(33, settings.EvaderRoleSoundVolumePercent);
        Equal(33, settings.HunterRoleSoundVolumePercent);
        Equal(80, settings.VictorySoundVolumePercent);
        Equal(80, settings.DefeatSoundVolumePercent);
    }

}
