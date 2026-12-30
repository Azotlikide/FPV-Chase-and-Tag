using System.IO;
using System.Text.Json;
using FPVChaseAndTag.Persistence;

namespace FPVChaseAndTag.App.Services;

internal static class OverlayWidgetIds
{
    public const string Leaderboard = "leaderboard";
    public const string PersonalTimer = "personal-timer";
    public const string LocalRole = "local-role";
    public const string Players = "players";
    public const string DirectionIndicator = "direction-indicator";
    public const string FinalResult = "final-result";
    public const string StartCountdown = "start-countdown";
}

internal enum OverlayScene
{
    Game = 0,
    Result = 1,
    Transitions = 2,
}

internal enum OverlayGapReference
{
    Leader = 0,
    Previous = 1,
}

internal enum OverlayTimerMode
{
    TotalEscape = 0,
    CurrentAttempt = 1,
    TotalWithAttempt = 2,
}

internal enum OverlayPlayerListMode
{
    AvatarsOnly = 0,
    AvatarsAndNames = 1,
}

internal enum OverlayRoleDisplayMode
{
    IconAndText = 0,
    IconOnly = 1,
}

internal readonly record struct OverlayPosition(double X, double Y);

internal sealed record OverlayLeaderboardOptions(
    bool ShowRank = true,
    bool ShowName = true,
    bool ShowTotal = true,
    bool ShowGap = true,
    OverlayGapReference GapReference = OverlayGapReference.Leader,
    bool ShowTenths = false);

internal sealed record OverlayTimerOptions(
    OverlayTimerMode Mode = OverlayTimerMode.TotalEscape,
    bool ShowTenths = false);

internal sealed record OverlayPlayersOptions(
    OverlayPlayerListMode Mode = OverlayPlayerListMode.AvatarsAndNames);

internal sealed record OverlayResultOptions(bool ShowBestAttempt = false);

internal sealed record OverlayRoleOptions(
    OverlayRoleDisplayMode Mode = OverlayRoleDisplayMode.IconAndText);

internal sealed record OverlayDirectionOptions(bool ShowDistance = false);

internal sealed record OverlayWidgetSettings(
    string Id,
    bool IsVisible,
    OverlayPosition Position,
    OverlayLeaderboardOptions? Leaderboard = null,
    OverlayTimerOptions? Timer = null,
    OverlayPlayersOptions? Players = null,
    OverlayResultOptions? Result = null,
    int ScalePercent = 100,
    int OpacityPercent = 100,
    OverlayRoleOptions? Role = null,
    OverlayDirectionOptions? Direction = null);

internal sealed record OverlayWidgetDefinition(
    string Id,
    OverlayScene Scene,
    int ZIndex,
    OverlayWidgetSettings DefaultSettings);

internal static class OverlayWidgetRegistry
{
    public static IReadOnlyList<OverlayWidgetDefinition> All { get; } =
    [
        new(OverlayWidgetIds.Leaderboard, OverlayScene.Game, 10, new OverlayWidgetSettings(
            OverlayWidgetIds.Leaderboard, true, new OverlayPosition(0.025d, 0.045d),
            Leaderboard: new OverlayLeaderboardOptions())),
        new(OverlayWidgetIds.PersonalTimer, OverlayScene.Game, 20, new OverlayWidgetSettings(
            OverlayWidgetIds.PersonalTimer, true, new OverlayPosition(0.5d, 0.045d),
            Timer: new OverlayTimerOptions())),
        new(OverlayWidgetIds.LocalRole, OverlayScene.Game, 30, new OverlayWidgetSettings(
            OverlayWidgetIds.LocalRole, true, new OverlayPosition(0.5d, 0.24d),
            Role: new OverlayRoleOptions())),
        new(OverlayWidgetIds.Players, OverlayScene.Game, 40, new OverlayWidgetSettings(
            OverlayWidgetIds.Players, true, new OverlayPosition(0.975d, 0.045d),
            Players: new OverlayPlayersOptions())),
        new(OverlayWidgetIds.DirectionIndicator, OverlayScene.Game, 50, new OverlayWidgetSettings(
            OverlayWidgetIds.DirectionIndicator, true, new OverlayPosition(0.5d, 0.12d),
            Direction: new OverlayDirectionOptions())),
        new(OverlayWidgetIds.FinalResult, OverlayScene.Result, 60, new OverlayWidgetSettings(
            OverlayWidgetIds.FinalResult, true, new OverlayPosition(0.025d, 0.88d),
            Result: new OverlayResultOptions())),
        new(OverlayWidgetIds.StartCountdown, OverlayScene.Transitions, 70, new OverlayWidgetSettings(
            OverlayWidgetIds.StartCountdown, true, new OverlayPosition(0.5d, 0.5d))),
    ];

    public static OverlayWidgetDefinition Get(string id) => All.First(definition =>
        string.Equals(definition.Id, id, StringComparison.Ordinal));

    public static IReadOnlyList<OverlayWidgetDefinition> ForScene(OverlayScene scene) => All
        .Where(definition => definition.Scene == scene)
        .OrderBy(definition => definition.ZIndex)
        .ToArray();
}

internal sealed record OverlayLayout(int SchemaVersion, Dictionary<string, OverlayWidgetSettings> Widgets)
{
    public const int CurrentSchemaVersion = 3;

    public static OverlayLayout Default => new(
        CurrentSchemaVersion,
        OverlayWidgetRegistry.All.ToDictionary(
            definition => definition.Id,
            definition => definition.DefaultSettings,
            StringComparer.Ordinal));

    public OverlayWidgetSettings GetWidget(string id) =>
        Widgets.TryGetValue(id, out var settings)
            ? settings
            : OverlayWidgetRegistry.Get(id).DefaultSettings;

    public OverlayLayout WithWidget(OverlayWidgetSettings settings)
    {
        var widgets = new Dictionary<string, OverlayWidgetSettings>(Widgets, StringComparer.Ordinal)
        {
            [settings.Id] = settings,
        };
        return this with { Widgets = widgets };
    }
}

internal static class OverlayLayoutStore
{
    private const int MaximumLayoutBytes = 64 * 1024;
    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        WriteIndented = true,
    };

    public static OverlayLayout Load() => LoadFromPath(GetPath());

    internal static OverlayLayout LoadFromPath(string path)
    {
        try
        {
            var persisted = BoundedJsonFile.Read(
                path,
                MaximumLayoutBytes,
                maximumDepth: 16,
                quarantineInvalid: false);
            if (persisted.Status != BoundedJsonFileStatus.Loaded || persisted.Utf8Json is null)
            {
                return OverlayLayout.Default;
            }

            var json = persisted.Utf8Json;
            using var document = JsonDocument.Parse(json, new JsonDocumentOptions { MaxDepth = 16 });
            var version = document.RootElement.TryGetProperty(nameof(OverlayLayout.SchemaVersion), out var schema)
                && schema.TryGetInt32(out var parsed)
                ? parsed
                : 1;
            if (version == 1)
            {
                return Normalize(MigrateVersionOne(document.RootElement));
            }

            var layout = JsonSerializer.Deserialize<OverlayLayout>(json, SerializerOptions);
            if (version == 2)
            {
                layout = MigrateVersionTwo(layout);
            }
            return Normalize(layout);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException)
        {
            return OverlayLayout.Default;
        }
    }

    public static void Save(OverlayLayout layout)
    {
        _ = TrySave(layout);
    }

    public static bool TrySave(OverlayLayout layout) => TrySaveToPath(GetPath(), layout);

    internal static void SaveToPath(string path, OverlayLayout layout)
    {
        var json = JsonSerializer.Serialize(Normalize(layout), SerializerOptions);
        AtomicFile.WriteAllText(path, json, MaximumLayoutBytes);
    }

    internal static bool TrySaveToPath(string path, OverlayLayout layout)
    {
        try
        {
            SaveToPath(path, layout);
            return true;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // A read-only Windows profile must not make the in-game overlay unusable.
            return false;
        }
    }

    internal static OverlayLayout Normalize(OverlayLayout? layout)
    {
        var source = layout?.Widgets ?? [];
        var normalized = new Dictionary<string, OverlayWidgetSettings>(StringComparer.Ordinal);
        foreach (var definition in OverlayWidgetRegistry.All)
        {
            var candidate = source.TryGetValue(definition.Id, out var value)
                ? value
                : definition.DefaultSettings;
            normalized[definition.Id] = NormalizeWidget(candidate, definition.DefaultSettings);
        }
        return new OverlayLayout(OverlayLayout.CurrentSchemaVersion, normalized);
    }

    private static OverlayWidgetSettings NormalizeWidget(
        OverlayWidgetSettings? candidate,
        OverlayWidgetSettings fallback)
    {
        candidate ??= fallback;
        var position = NormalizePosition(candidate.Position, fallback.Position);
        var leaderboard = fallback.Leaderboard is null
            ? null
            : candidate.Leaderboard ?? fallback.Leaderboard;
        if (leaderboard is not null && !Enum.IsDefined(leaderboard.GapReference))
        {
            leaderboard = leaderboard with
            {
                GapReference = fallback.Leaderboard?.GapReference ?? OverlayGapReference.Leader,
            };
        }
        if (leaderboard is not null && !leaderboard.ShowRank && !leaderboard.ShowName &&
            !leaderboard.ShowTotal && !leaderboard.ShowGap)
        {
            leaderboard = leaderboard with { ShowName = true, ShowTotal = true };
        }

        var timer = fallback.Timer is null ? null : candidate.Timer ?? fallback.Timer;
        if (timer is not null && !Enum.IsDefined(timer.Mode))
        {
            timer = fallback.Timer;
        }
        var players = fallback.Players is null ? null : candidate.Players ?? fallback.Players;
        if (players is not null && !Enum.IsDefined(players.Mode))
        {
            players = fallback.Players;
        }
        var role = fallback.Role is null ? null : candidate.Role ?? fallback.Role;
        if (role is not null && !Enum.IsDefined(role.Mode))
        {
            role = fallback.Role;
        }
        var direction = fallback.Direction is null ? null : candidate.Direction ?? fallback.Direction;

        return fallback with
        {
            IsVisible = candidate.IsVisible,
            Position = position,
            Leaderboard = leaderboard,
            Timer = timer,
            Players = players,
            Result = fallback.Result is null ? null : candidate.Result ?? fallback.Result,
            ScalePercent = Math.Clamp(candidate.ScalePercent, 50, 150),
            OpacityPercent = Math.Clamp(candidate.OpacityPercent, 30, 100),
            Role = role,
            Direction = direction,
        };
    }

    private static OverlayLayout MigrateVersionTwo(OverlayLayout? layout)
    {
        if (layout?.Widgets is null)
        {
            return OverlayLayout.Default;
        }

        var migrated = new Dictionary<string, OverlayWidgetSettings>(StringComparer.Ordinal);
        foreach (var definition in OverlayWidgetRegistry.All)
        {
            if (!layout.Widgets.TryGetValue(definition.Id, out var candidate) || candidate is null)
            {
                continue;
            }

            migrated[definition.Id] = candidate with
            {
                ScalePercent = definition.DefaultSettings.ScalePercent,
                OpacityPercent = definition.DefaultSettings.OpacityPercent,
                Role = definition.DefaultSettings.Role,
                Direction = definition.DefaultSettings.Direction,
            };
        }

        return new OverlayLayout(OverlayLayout.CurrentSchemaVersion, migrated);
    }

    private static OverlayLayout MigrateVersionOne(JsonElement root)
    {
        var layout = OverlayLayout.Default;
        layout = MigratePosition(root, "Role", OverlayWidgetIds.LocalRole, layout);
        layout = MigratePosition(root, "Players", OverlayWidgetIds.Players, layout);
        layout = MigratePosition(root, "Results", OverlayWidgetIds.FinalResult, layout);
        return layout;
    }

    private static OverlayLayout MigratePosition(
        JsonElement root,
        string legacyName,
        string widgetId,
        OverlayLayout layout)
    {
        if (!root.TryGetProperty(legacyName, out var value) ||
            !value.TryGetProperty(nameof(OverlayPosition.X), out var xElement) ||
            !value.TryGetProperty(nameof(OverlayPosition.Y), out var yElement) ||
            !xElement.TryGetDouble(out var x) || !yElement.TryGetDouble(out var y))
        {
            return layout;
        }

        var widget = layout.GetWidget(widgetId) with
        {
            Position = NormalizePosition(new OverlayPosition(x, y), layout.GetWidget(widgetId).Position),
        };
        return layout.WithWidget(widget);
    }

    private static OverlayPosition NormalizePosition(OverlayPosition position, OverlayPosition fallback)
    {
        if (!double.IsFinite(position.X) || !double.IsFinite(position.Y))
        {
            return fallback;
        }
        return new OverlayPosition(Math.Clamp(position.X, 0d, 1d), Math.Clamp(position.Y, 0d, 1d));
    }

    private static string GetPath() => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "FPVChaseAndTag",
        "overlay-layout.json");
}
