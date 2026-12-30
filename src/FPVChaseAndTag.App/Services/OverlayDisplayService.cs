using System.Windows;

namespace FPVChaseAndTag.App.Services;

internal sealed record OverlayDisplayOption(string Id, string Label)
{
    public override string ToString() => Label;
}

internal static class OverlayDisplayService
{
    public static IReadOnlyList<OverlayDisplayOption> GetOptions()
    {
        var screens = System.Windows.Forms.Screen.AllScreens
            .OrderByDescending(screen => screen.Primary)
            .ThenBy(screen => screen.Bounds.Left)
            .ThenBy(screen => screen.Bounds.Top)
            .ToArray();
        var options = new List<OverlayDisplayOption>
        {
            new(string.Empty, LocalizationService.Get("SettingsOverlayAutomatic")),
        };

        for (var index = 0; index < screens.Length; index++)
        {
            var screen = screens[index];
            var primary = screen.Primary ? $" · {LocalizationService.Get("SettingsPrimaryDisplay")}" : string.Empty;
            options.Add(new OverlayDisplayOption(
                screen.DeviceName,
                $"{LocalizationService.Get("SettingsDisplayLabel")} {index + 1} · {screen.Bounds.Width} × {screen.Bounds.Height}{primary}"));
        }

        return options;
    }

    public static bool TryGetSelectedBounds(out Int32Rect bounds)
    {
        var selectedId = LocalSettings.Load().OverlayDisplayId;
        var screen = string.IsNullOrEmpty(selectedId)
            ? null
            : System.Windows.Forms.Screen.AllScreens.FirstOrDefault(
                candidate => string.Equals(candidate.DeviceName, selectedId, StringComparison.OrdinalIgnoreCase));
        if (screen is null)
        {
            bounds = default;
            return false;
        }

        bounds = new Int32Rect(screen.Bounds.Left, screen.Bounds.Top, screen.Bounds.Width, screen.Bounds.Height);
        return true;
    }
}
