using System.IO;
using System.Text.Json;
using FPVChaseAndTag.Persistence;
using FPVChaseAndTag.Updates;

namespace FPVChaseAndTag.App.Services;

internal sealed record LocalSettings(
    double CaptureDistanceMeters = 1.5d,
    double CooldownSeconds = 2d,
    int DurationMinutes = 5,
    int RematchAutoReturnSeconds = 10,
    bool RecordDetailedDiagnostics = false,
    string LastSessionMode = "join",
    bool RememberLastSessionMode = true,
    bool MinimizeToSystemTray = false,
    int InterfaceScalePercent = 100,
    bool ReduceMotion = false,
    bool SaveRunReports = true,
    string OverlayDisplayId = "",
    int MasterVolumePercent = 100,
    int EvaderRoleSoundVolumePercent = 70,
    int HunterRoleSoundVolumePercent = 70,
    int VictorySoundVolumePercent = 80,
    int DefeatSoundVolumePercent = 80,
    string EvaderRoleSoundId = RoleSoundCatalog.DefaultSoundId,
    string HunterRoleSoundId = RoleSoundCatalog.DefaultSoundId,
    string VictorySoundId = MatchResultSoundCatalog.DefaultVictorySoundId,
    string DefeatSoundId = MatchResultSoundCatalog.DefaultDefeatSoundId,
    bool SynchronizeRoleSounds = true,
    bool ShareSteamProfileWithPeers = true,
    int SteamProfileSharingDefaultVersion = 1,
    bool CheckForApplicationUpdates = true,
    string DismissedApplicationUpdateVersion = "",
    int MaximumPlayers = 2,
    string GameMode = "Classic",
    int InfectionRotationCount = 1,
    bool EasyHunterEnabled = false,
    double EasyHunterMaximumRadiusMeters = 4d,
    int EasyHunterRampSeconds = 30,
    bool ScoreGapEasyHunterEnabled = false,
    double ScoreGapEasyHunterMaximumRadiusMeters = 4d,
    int ScoreGapEasyHunterFullAssistSeconds = 120,
    IReadOnlyList<double>? ParticipantCaptureRadiiMeters = null,
    HudEditorWindowPlacement? HudEditorPlacement = null)
{
    internal const int CurrentSteamProfileSharingDefaultVersion = 1;
    internal const int MaximumSettingsBytes = 64 * 1024;
    internal const int MaximumJsonDepth = 16;
    private static LocalSettingsLoadNotice? s_pendingLoadNotice;
    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        WriteIndented = true,
        MaxDepth = MaximumJsonDepth,
    };

    public static LocalSettings Load()
    {
        var result = LoadFromPathWithStatus(GetPath());
        if (result.Notice is not null)
        {
            Interlocked.CompareExchange(ref s_pendingLoadNotice, result.Notice, null);
        }
        return result.Settings;
    }

    internal static LocalSettings LoadFromPath(string path) => LoadFromPathWithStatus(path).Settings;

    internal static LocalSettingsLoadResult LoadFromPathWithStatus(string path)
    {
        var persisted = BoundedJsonFile.Read(
            path,
            MaximumSettingsBytes,
            MaximumJsonDepth,
            quarantineInvalid: true);
        if (persisted.Status == BoundedJsonFileStatus.Missing)
        {
            return new(new LocalSettings());
        }
        if (persisted.Status == BoundedJsonFileStatus.Invalid)
        {
            return new(
                new LocalSettings(),
                new LocalSettingsLoadNotice(
                    $"settings-{persisted.Reason ?? "invalid"}",
                    persisted.QuarantinePath));
        }
        if (persisted.Status == BoundedJsonFileStatus.Unreadable || persisted.Utf8Json is null)
        {
            return new(
                new LocalSettings(),
                new LocalSettingsLoadNotice("settings-unreadable", null));
        }

        try
        {
            var json = persisted.Utf8Json;
            using var document = JsonDocument.Parse(json, new JsonDocumentOptions
            {
                MaxDepth = MaximumJsonDepth,
            });
            if (document.RootElement.ValueKind != JsonValueKind.Object)
            {
                throw new JsonException("The settings document root must be an object.");
            }
            var settings = JsonSerializer.Deserialize<LocalSettings>(json, SerializerOptions)
                ?? throw new JsonException("The settings document was empty.");
            var hasCurrentSteamProfileSharingDefault =
                document.RootElement.TryGetProperty(nameof(SteamProfileSharingDefaultVersion), out var sharingDefaultVersion) &&
                sharingDefaultVersion.TryGetInt32(out var persistedSharingDefaultVersion) &&
                persistedSharingDefaultVersion >= CurrentSteamProfileSharingDefaultVersion;
            if (!hasCurrentSteamProfileSharingDefault)
            {
                settings = settings with
                {
                    ShareSteamProfileWithPeers = true,
                    SteamProfileSharingDefaultVersion = CurrentSteamProfileSharingDefaultVersion,
                };
            }
            if (document.RootElement.TryGetProperty("RoleSoundVolumePercent", out var legacyVolume) &&
                legacyVolume.TryGetInt32(out var legacyValue))
            {
                if (!document.RootElement.TryGetProperty(nameof(EvaderRoleSoundVolumePercent), out _))
                {
                    settings = settings with { EvaderRoleSoundVolumePercent = legacyValue };
                }
                if (!document.RootElement.TryGetProperty(nameof(HunterRoleSoundVolumePercent), out _))
                {
                    settings = settings with { HunterRoleSoundVolumePercent = legacyValue };
                }
            }
            return new(Normalize(settings));
        }
        catch (JsonException)
        {
            return new(
                new LocalSettings(),
                new LocalSettingsLoadNotice(
                    "settings-json-invalid",
                    BoundedJsonFile.Quarantine(path)));
        }
    }

    internal static LocalSettingsLoadNotice? ConsumePendingLoadNotice() =>
        Interlocked.Exchange(ref s_pendingLoadNotice, null);

    public static void Save(LocalSettings settings)
    {
        try
        {
            SaveToPath(GetPath(), settings);
        }
        catch (IOException)
        {
            // A read-only profile must not prevent the companion from running.
        }
        catch (UnauthorizedAccessException)
        {
            // A read-only profile must not prevent the companion from running.
        }
    }

    internal static void SaveToPath(string path, LocalSettings settings)
    {
        var normalized = Normalize(settings);
        AtomicFile.WriteAllText(
            path,
            JsonSerializer.Serialize(normalized, SerializerOptions),
            MaximumSettingsBytes);
    }

    private static LocalSettings Normalize(LocalSettings settings)
    {
        var captureDistance = double.IsFinite(settings.CaptureDistanceMeters)
            ? Math.Clamp(settings.CaptureDistanceMeters, 0.25d, 25d)
            : 1.5d;
        var cooldown = double.IsFinite(settings.CooldownSeconds)
            ? Math.Clamp(settings.CooldownSeconds, 0d, 30d)
            : 2d;
        var rematchAutoReturnSeconds = Math.Clamp(settings.RematchAutoReturnSeconds, 5, 30);
        var lastSessionMode = string.Equals(settings.LastSessionMode, "create", StringComparison.OrdinalIgnoreCase)
            ? "create"
            : "join";
        var scale = settings.InterfaceScalePercent switch
        {
            80 or 90 or 100 or 110 or 125 or 150 => settings.InterfaceScalePercent,
            _ => 100,
        };
        var evaderRoleSoundId = RoleSoundCatalog.NormalizeId(settings.EvaderRoleSoundId);
        var dismissedUpdateVersion = ApplicationVersion.TryParse(
            settings.DismissedApplicationUpdateVersion,
            out var parsedDismissedVersion)
            ? parsedDismissedVersion.ToString()
            : string.Empty;
        var easyHunterMaximumRadius = double.IsFinite(settings.EasyHunterMaximumRadiusMeters)
            ? Math.Clamp(settings.EasyHunterMaximumRadiusMeters, 0.1d, 25d)
            : 4d;
        var scoreGapEasyHunterMaximumRadius = double.IsFinite(settings.ScoreGapEasyHunterMaximumRadiusMeters)
            ? Math.Clamp(settings.ScoreGapEasyHunterMaximumRadiusMeters, 0.1d, 25d)
            : 4d;
        var participantCaptureRadii = settings.ParticipantCaptureRadiiMeters is null
            ? null
            : settings.ParticipantCaptureRadiiMeters
                .Take(8)
                .Select(value => Math.Clamp(double.IsFinite(value) ? value : captureDistance, 0.1d, 25d))
                .ToArray();
        return settings with
        {
            CaptureDistanceMeters = captureDistance,
            CooldownSeconds = cooldown,
            DurationMinutes = Math.Clamp(settings.DurationMinutes, 1, 60),
            RematchAutoReturnSeconds = rematchAutoReturnSeconds,
            LastSessionMode = lastSessionMode,
            InterfaceScalePercent = scale,
            OverlayDisplayId = NormalizeDisplayId(settings.OverlayDisplayId),
            MasterVolumePercent = Math.Clamp(settings.MasterVolumePercent, 0, 100),
            EvaderRoleSoundVolumePercent = Math.Clamp(settings.EvaderRoleSoundVolumePercent, 0, 100),
            HunterRoleSoundVolumePercent = Math.Clamp(settings.HunterRoleSoundVolumePercent, 0, 100),
            VictorySoundVolumePercent = Math.Clamp(settings.VictorySoundVolumePercent, 0, 100),
            DefeatSoundVolumePercent = Math.Clamp(settings.DefeatSoundVolumePercent, 0, 100),
            EvaderRoleSoundId = evaderRoleSoundId,
            HunterRoleSoundId = settings.SynchronizeRoleSounds
                ? evaderRoleSoundId
                : RoleSoundCatalog.NormalizeId(settings.HunterRoleSoundId),
            VictorySoundId = MatchResultSoundCatalog.NormalizeVictoryId(settings.VictorySoundId),
            DefeatSoundId = MatchResultSoundCatalog.NormalizeDefeatId(settings.DefeatSoundId),
            SteamProfileSharingDefaultVersion = CurrentSteamProfileSharingDefaultVersion,
            DismissedApplicationUpdateVersion = dismissedUpdateVersion,
            MaximumPlayers = Math.Clamp(settings.MaximumPlayers, 2, 8),
            GameMode = string.Equals(settings.GameMode, "Infection", StringComparison.Ordinal)
                ? "Infection"
                : "Classic",
            InfectionRotationCount = Math.Clamp(settings.InfectionRotationCount, 1, 3),
            EasyHunterMaximumRadiusMeters = easyHunterMaximumRadius,
            EasyHunterRampSeconds = Math.Clamp(settings.EasyHunterRampSeconds, 1, 3_600),
            ScoreGapEasyHunterMaximumRadiusMeters = scoreGapEasyHunterMaximumRadius,
            ScoreGapEasyHunterFullAssistSeconds = Math.Clamp(
                settings.ScoreGapEasyHunterFullAssistSeconds,
                1,
                3_600),
            ParticipantCaptureRadiiMeters = participantCaptureRadii,
            HudEditorPlacement = NormalizeHudEditorPlacement(settings.HudEditorPlacement),
        };
    }

    private static HudEditorWindowPlacement? NormalizeHudEditorPlacement(HudEditorWindowPlacement? placement)
    {
        if (placement is null)
        {
            return null;
        }

        var displayId = NormalizeDisplayId(placement.DisplayId);
        if (displayId.Length == 0 ||
            placement.WidthPixels is < 200 or > 20_000 ||
            placement.HeightPixels is < 200 or > 20_000 ||
            placement.LeftPixels is < -100_000 or > 100_000 ||
            placement.TopPixels is < -100_000 or > 100_000)
        {
            return null;
        }

        return placement with { DisplayId = displayId };
    }

    private static string NormalizeDisplayId(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return string.Empty;
        }

        var trimmed = value.Trim();
        return trimmed.Length <= 64 &&
               trimmed.StartsWith(@"\\.\DISPLAY", StringComparison.OrdinalIgnoreCase) &&
               trimmed.All(character => char.IsLetterOrDigit(character) || character is '\\' or '.' or '-' or '_')
            ? trimmed
            : string.Empty;
    }

    private static string GetPath() => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "FPVChaseAndTag",
        "settings.json");
}

internal sealed record LocalSettingsLoadNotice(string Reason, string? QuarantinePath);

internal sealed record LocalSettingsLoadResult(
    LocalSettings Settings,
    LocalSettingsLoadNotice? Notice = null);

internal sealed record HudEditorWindowPlacement(
    string DisplayId,
    int LeftPixels,
    int TopPixels,
    int WidthPixels,
    int HeightPixels);
