using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Threading;
using FPVChaseAndTag.App.ViewModels;
using FPVChaseAndTag.Core.Gameplay;
using FPVChaseAndTag.Integration;

namespace FPVChaseAndTag.App.Services;

// SIMULATION / DEMO. Only the isolated UiPreview assembly compiles this matrix.
internal static partial class UiPreviewRenderer
{
    private sealed class PreviewGeometryException(string code, OverlayWindow window)
        : InvalidOperationException(FormattableString.Invariant(
            $"{code} {window.ActualWidth:F0}x{window.ActualHeight:F0}"));

    private static void VerifyHudBounds(OverlayWindow window, string path)
    {
        var expectedOverlap = Path.GetFileName(path) == "overlay-hud-edit-overlap.png";
        var bounds = window.GetWidgetCanvasBounds();
        if (bounds.Count == 0 || expectedOverlap != bounds.Any(item => item.Overlaps))
        {
            throw new PreviewGeometryException(bounds.Count == 0 ? "UI_HUD_EMPTY" : "UI_HUD_COLLISION", window);
        }

        foreach (var item in bounds)
        {
            var b = item.Bounds;
            const double minimum = OverlayWindow.SafeMargin - 1;
            if (b.IsEmpty || b.Width < 1 || b.Height < 1 || b.Left < minimum || b.Top < minimum ||
                b.Right > window.ActualWidth - minimum || b.Bottom > window.ActualHeight - minimum)
            {
                throw new PreviewGeometryException("UI_HUD_BOUNDS", window);
            }
        }
    }

    private static async Task RenderHudChecksAsync(string root)
    {
        var folder = Directory.CreateDirectory(Path.Combine(root, "hud-checks")).FullName;
        string Shot(string state) => Path.Combine(folder, state + ".png");
        var classic = CreateOverlayState(MatchPhase.Running, OverlayMatchOutcome.Defeat);
        var eight = CreateInfectionOverlayState(8, MatchPhase.Running, InfectionPreviewLocalState.Evader);
        var layout = OverlayLayout.Default;
        await RenderFlightReferencesAsync(folder, layout);
        var directions = new[] { -180, -145, -85, 0, 0, 95, 180 }.Select((bearing, index) =>
            new GroupDirectionIndicatorProjection($"marker-{index}", bearing, index == 6 ? 12920 : 5 + index * 8,
                32 - index * 2, GroupDirectionIndicatorProjection.HunterAccentHex)).ToArray();
        foreach (var (width, height, dpi) in new[]
                 {
                     (640, 360, 96), (960, 540, 192), (1280, 720, 96), (1280, 720, 144),
                     (1536, 864, 120), (1920, 1080, 96), (2560, 1080, 96),
                 })
        {
            await RenderOverlayAsync(Shot($"flight-{width}x{height}-{dpi}"), eight, layout,
                directions: directions, viewport: new Size(width, height), dpi: dpi);
        }
        var longNames = classic with
        {
            Players = classic.Players.Select((player, index) => player with
            {
                DisplayName = $"Skyline {index} · Northern Ridge Team",
                TotalEscape = TimeSpan.FromSeconds(7291 - 3623 * index),
            }).ToArray(),
        };
        var options = layout
            .WithWidget(layout.GetWidget(OverlayWidgetIds.Leaderboard) with
            {
                Leaderboard = new OverlayLeaderboardOptions(GapReference: OverlayGapReference.Previous, ShowTenths: true),
            })
            .WithWidget(layout.GetWidget(OverlayWidgetIds.PersonalTimer) with
            {
                Timer = new OverlayTimerOptions(OverlayTimerMode.TotalWithAttempt, ShowTenths: true),
            })
            .WithWidget(layout.GetWidget(OverlayWidgetIds.FinalResult) with { Result = new OverlayResultOptions(true) });
        await RenderOverlayAsync(Shot("long-labels"), longNames, options, directions: directions);
        await RenderOverlayAsync(Shot("long-result"), longNames with { Phase = MatchPhase.Finished }, options);
        await RenderOverlayAsync(Shot("paused"), classic with { Phase = MatchPhase.Paused }, options);
        await RenderOverlayAsync(Shot("disconnected"), classic, options, resetSession: true);
        await RenderOverlayAsync(Shot("lobby"), classic with { Phase = MatchPhase.Lobby }, options);
        await RenderOverlayAsync(Shot("black"), eight, layout, directions: directions, backdrop: Brushes.Black);
        await RenderOverlayAsync(Shot("white"), eight, layout, directions: directions, backdrop: Brushes.White);
        await RenderOverlayAsync(Shot("minimal"), classic, layout
            .WithWidget(layout.GetWidget(OverlayWidgetIds.LocalRole) with { Role = new OverlayRoleOptions(OverlayRoleDisplayMode.IconOnly) })
            .WithWidget(layout.GetWidget(OverlayWidgetIds.PersonalTimer) with { Timer = new OverlayTimerOptions(OverlayTimerMode.CurrentAttempt) })
            .WithWidget(layout.GetWidget(OverlayWidgetIds.Leaderboard) with { Leaderboard = new OverlayLeaderboardOptions(ShowName: false, ShowGap: false) })
            .WithWidget(layout.GetWidget(OverlayWidgetIds.DirectionIndicator) with { Direction = new OverlayDirectionOptions(false) }),
            directions: directions);
        foreach (var scale in new[] { 50, 125, 150 })
        {
            var resized = layout;
            foreach (var item in OverlayWidgetRegistry.ForScene(OverlayScene.Game))
            {
                resized = resized.WithWidget(item.DefaultSettings with { ScalePercent = scale });
            }
            await RenderOverlayAsync(Shot($"scale-{scale}"), eight, resized, directions: directions);
        }

        await RenderOverlayAsync(Shot("seven"), eight, layout,
            directions: directions.Select((direction, index) => direction with
            {
                DistanceMeters = 5 + index,
                RelativeBearingDegrees = (index - 3) * 52,
            }).ToArray());
        await RenderOverlayAsync(Shot("small-result"), CreateInfectionOverlayState(
            8, MatchPhase.Finished, InfectionPreviewLocalState.Evader, finalOutcome: OverlayMatchOutcome.Victory),
            options, viewport: new Size(1280, 720));
        foreach (var count in new[] { 2, 3, 4, 6, 8 })
        {
            var pilots = CreateInfectionOverlayState(count, MatchPhase.Running, InfectionPreviewLocalState.Evader);
            await RenderOverlayAsync(Shot($"players-{count}"), pilots, layout.WithWidget(
                layout.GetWidget(OverlayWidgetIds.Players) with { Players = new OverlayPlayersOptions(OverlayPlayerListMode.AvatarsOnly) }));
            if (count is 4 or 6)
            {
                await RenderOverlayAsync(Shot($"names-{count}"), pilots, layout);
                await RenderOverlayAsync(Shot($"result-{count}"), CreateInfectionOverlayState(
                    count, MatchPhase.Finished, InfectionPreviewLocalState.Evader, finalOutcome: OverlayMatchOutcome.Draw), options);
            }
        }
        var countdown = classic with { Phase = MatchPhase.Countdown, CountdownRemaining = TimeSpan.FromSeconds(3) };
        await RenderOverlayAsync(Shot("countdown-small"), countdown, layout, viewport: new Size(640, 360),
            directions: directions);
        await RenderOverlayAsync(Shot("countdown-2"), countdown, layout, autoReturnElapsed: TimeSpan.FromSeconds(1));
        await RenderOverlayAsync(Shot("countdown-1"), countdown, layout, autoReturnElapsed: TimeSpan.FromSeconds(2));
        await RenderOverlayAsync(Shot("go"), countdown, layout, followUpState: classic);
        await RenderOverlayAsync(Shot("go-expired"), countdown, layout, followUpState: classic, autoReturnElapsed: TimeSpan.FromMilliseconds(800));
        try
        {
            SetPalette(true);
            await RenderOverlayAsync(Shot("high-contrast"), eight, layout, directions: directions, highContrast: true);
            await RenderOverlayAsync(Shot("high-contrast-result"), longNames with { Phase = MatchPhase.Finished }, options,
                celebrationTime: double.NaN, highContrast: true);
        }
        finally
        {
            SetPalette(SystemParameters.HighContrast);
        }
        await RenderEditorChecksAsync(folder);
        await CheckHudTransitionsAsync(folder);

        static void SetPalette(bool enabled)
        {
            var resources = Application.Current.Resources;
            foreach (var (name, color) in AppearanceService.PaletteFor(enabled))
            {
                resources[name] = color;
            }
        }
    }

    private static async Task RenderFlightReferencesAsync(string folder, OverlayLayout layout)
    {
        string Shot(string state) => Path.Combine(folder, $"reference-{state}.png");
        var view = new Size(1280, 720);
        var names = new[] { "Vesper", "Rook", "Mica", "Kestrel", "Nova", "Echo", "Sable", "Zephyr" };
        var totals = new[] { 84, 53, 77, 92, 67, 48, 39, 27 };
        var players = names.Select((name, index) => new PrivateMatchPlayerSnapshot(
            index == 0 ? PrivateMatchOptions.HostParticipantId : $"pilot-{index}",
            name, index % 2 == 1, index == 1 ? PlayerRole.Hunter : PlayerRole.Evader,
            TimeSpan.FromSeconds(index == 0 ? 17 : 0), TimeSpan.FromSeconds(30), TimeSpan.FromSeconds(totals[index]))).ToArray();
        var running = CreateOverlayState(MatchPhase.Running, OverlayMatchOutcome.Victory) with { Players = players[..4] };
        GroupDirectionIndicatorProjection Marker(int pilot, double angle, double distance) =>
            new(players[pilot].ParticipantId, angle, distance, 34 - (distance - 4) / 6,
                pilot == 1 ? GroupDirectionIndicatorProjection.HunterAccentHex : GroupDirectionIndicatorProjection.EvaderAccentHex);
        var contacts = new[] { Marker(1, -117, 7.8), Marker(2, -23, 34.2), Marker(3, 97, 86) };
        var group = new[] { Marker(1, -146, 7.8), Marker(2, -76, 22.3), Marker(3, -29, 31.4),
            Marker(4, 50, 61.8), Marker(5, 132, 86), Marker(6, -145, 16), Marker(7, -143, 22) };
        foreach (var (size, dpi, suffix) in new[] { (view, 96, ""), (new Size(1920, 1080), 192, "-4k") })
        {
            await RenderOverlayAsync(Shot("flight" + suffix), running, layout, directions: contacts, viewport: size, dpi: dpi);
            await RenderOverlayAsync(Shot("eight" + suffix), running with { Players = players }, layout,
                directions: group, viewport: size, dpi: dpi);
        }
        await RenderOverlayAsync(Shot("cross"), running, layout, viewport: view,
            directions: [contacts[0], Marker(2, 0, 34.2), contacts[2]]);
        await RenderOverlayAsync(Shot("distance"), running, layout.WithWidget(layout.GetWidget(OverlayWidgetIds.DirectionIndicator)
            with
        { Direction = new OverlayDirectionOptions(true) }), directions: contacts, viewport: view);
        await RenderOverlayAsync(Shot("attempt"), running, layout.WithWidget(layout.GetWidget(OverlayWidgetIds.PersonalTimer)
            with
        { Timer = new OverlayTimerOptions(OverlayTimerMode.TotalWithAttempt) }), directions: contacts, viewport: view);
        var grid = running with
        {
            Phase = MatchPhase.Countdown,
            CountdownRemaining = TimeSpan.FromSeconds(3),
            Players = running.Players.Select(p => p with { CurrentEscape = TimeSpan.Zero, TotalEscape = TimeSpan.Zero }).ToArray(),
        };
        foreach (var ms in new[] { 100, 450, 975, 1110, 1450, 2300, 2649, 2650, 2999, 3000, 3100, 3300, 3730, 3800 })
        {
            await RenderOverlayAsync(Shot($"beam-{ms}"), grid, layout, viewport: view, directions: contacts,
                followUpState: ms >= 3000 ? running : null, animateStart: true,
                autoReturnElapsed: TimeSpan.FromMilliseconds(ms >= 3000 ? ms - 3000 : ms));
        }
        var victory = running with
        {
            Phase = MatchPhase.Finished,
            Players = running.Players.Select((p, i) => i == 0 ? p with { TotalEscape = TimeSpan.FromSeconds(101) } : p).ToArray(),
        };
        var lobby = CreateRematchLobbyState(victory);
        lobby = lobby with { Players = lobby.Players.Select((p, i) => p with { IsReady = i % 2 == 1 }).ToArray() };
        foreach (var ms in new[] { 160, 520, 800, 1010, 1200, 5000, 8000 })
        {
            await RenderOverlayAsync(Shot($"victory-{ms}"), victory, layout, viewport: view,
                celebrationTime: ms / 1000d, followUpState: lobby);
        }
        await RenderOverlayAsync(Shot("still"), victory, layout, viewport: view, celebrationTime: double.NaN, followUpState: lobby);
        await RenderOverlayAsync(Shot("ready"), victory, layout, viewport: view, localReady: true, followUpState: lobby);
        await RenderOverlayAsync(Shot("defeat"), running with { Phase = MatchPhase.Finished }, layout, viewport: view, followUpState: lobby);
        await RenderOverlayAsync(Shot("draw"), victory with
        {
            Players = victory.Players.Select((p, i) => i == 3 ? p with { TotalEscape = TimeSpan.FromSeconds(101) } : p).ToArray(),
        }, layout, viewport: view, followUpState: lobby);
    }

    private static async Task CheckHudTransitionsAsync(string folder)
    {
        using var model = new OverlayViewModel(new PreviewMonotonicClock(), enableTimer: false) { SuppressAnimations = true };
        var match = CreateOverlayState(MatchPhase.Running, OverlayMatchOutcome.Victory);
        model.Apply(match, true);
        var window = new OverlayWindow { DataContext = model };
        window.ConfigurePreview(1600, 900);
        ShowHudOffscreen(window);
        try
        {
            window.BeginEditSession(OverlayLayout.Default, OverlayScene.Game, OverlayWidgetIds.Players);
            await Capture("before-move");
            var original = window.GetWidgetCanvasBounds().Single(item => item.WidgetId == OverlayWidgetIds.Players);
            if (!window.NudgeSelectedWidget(-10, 10))
            {
                throw new InvalidOperationException("HUD keyboard movement failed.");
            }
            await Capture("after-move");
            var moved = window.GetWidgetCanvasBounds().Single(item => item.WidgetId == OverlayWidgetIds.Players);
            if (moved.Bounds.Location - original.Bounds.Location != new Vector(-10, 10))
            {
                throw new InvalidOperationException("Unexpected HUD movement.");
            }
            window.EndEditSession(OverlayLayout.Default);
            await Capture("cancelled");
            model.Apply(match with { Phase = MatchPhase.Finished }, true);
            model.Apply(CreateRematchLobbyState(match), true);
            await Capture("unready");
            model.RematchReadyCommand.Execute(null);
            await Capture("ready");
            if (!model.IsLocalReadyForRematch)
            {
                throw new InvalidOperationException("Rematch did not update readiness.");
            }
            model.BackToLobbyCommand.Execute(null);
            await Capture("returned");
            if (model.IsResultsVisible || window.GetWidgetCanvasBounds().Count != 1)
            {
                throw new InvalidOperationException("Stale results remained visible.");
            }
        }
        finally
        {
            window.Close();
        }

        async Task Capture(string state)
        {
            await window.Dispatcher.InvokeAsync(static () => { }, DispatcherPriority.ApplicationIdle);
            var path = Path.Combine(folder, "action-" + state + ".png");
            VerifyHudBounds(window, path);
            RenderElement((FrameworkElement)window.Content, path);
        }
    }

    private static async Task RenderEditorChecksAsync(string folder)
    {
        using var main = new MainViewModel(persistSettings: false, enableNetwork: false);
        using var window = new HudEditorWindow(main, previewMode: true);
        var editor = (HudEditorViewModel)window.DataContext;
        ShowHudOffscreen(window);
        try
        {
            await Capture("initial");
            var role = editor.Elements.Single(item => item.Id == OverlayWidgetIds.LocalRole);
            var select = FindVisualDescendants<Button>(window.PreviewContent)
                .Single(button => button.Command == role.SelectCommand);
            var hover = ButtonStateKey(typeof(UIElement), "IsMouseOverPropertyKey");
            var pressed = ButtonStateKey(typeof(ButtonBase), "IsPressedPropertyKey");
            try
            {
                select.SetValue(hover, true);
                await Capture("hover");
                select.SetValue(pressed, true);
                await Capture("pressed");
            }
            finally
            {
                select.ClearValue(pressed);
                select.ClearValue(hover);
            }
            role.SelectCommand.Execute(null);
            role.ToggleVisibilityCommand.Execute(null);
            await Capture("hidden");
            editor.UndoCommand.Execute(null);
            if (!editor.IsSelectedVisible)
            {
                throw new InvalidOperationException("HUD visibility undo failed.");
            }
            editor.ScalePercent = 125;
            editor.OpacityPercent = 70;
            await Capture("custom");
            if (!editor.Apply() || editor.HasSaveError)
            {
                throw new InvalidOperationException("In-memory HUD draft failed.");
            }
            await Capture("applied");
            window.SetAccordionsForPreview(false, true, false);
            foreach (var item in editor.Elements)
            {
                item.SelectCommand.Execute(null);
                await Capture(item.Id);
            }
            editor.SelectWidget(OverlayWidgetIds.PersonalTimer);
            window.Width = window.MinWidth;
            window.Height = window.MinHeight;
            await Capture("minimum");
            editor.Cancel();
        }
        finally
        {
            window.Close();
        }

        async Task Capture(string name)
        {
            await window.Dispatcher.InvokeAsync(static () => { }, DispatcherPriority.ApplicationIdle);
            RenderElement(window.PreviewContent, Path.Combine(folder, "editor-" + name + ".png"));
        }
    }
}
