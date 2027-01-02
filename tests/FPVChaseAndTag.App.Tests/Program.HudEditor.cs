using FPVChaseAndTag.App.Services;
using FPVChaseAndTag.App.ViewModels;

partial class Program
{
    static void HudEditorPlacementIsBounded()
    {
        using var scope = new TemporaryDirectory();
        var path = Path.Combine(scope.Path, "hud-editor-settings.json");
        var placement = new HudEditorWindowPlacement(
            @"\\.\DISPLAY2",
            LeftPixels: -1_920,
            TopPixels: 120,
            WidthPixels: 720,
            HeightPixels: 1_080);

        LocalSettings.SaveToPath(path, new LocalSettings(HudEditorPlacement: placement));
        Equal(placement, LocalSettings.LoadFromPath(path).HudEditorPlacement);

        LocalSettings.SaveToPath(path, new LocalSettings(
            HudEditorPlacement: new HudEditorWindowPlacement(
                "not-a-display",
                LeftPixels: int.MinValue,
                TopPixels: int.MaxValue,
                WidthPixels: int.MaxValue,
                HeightPixels: 1)));
        Equal<HudEditorWindowPlacement?>(null, LocalSettings.LoadFromPath(path).HudEditorPlacement);

        var constrainedScale = HudEditorWindowPlacementService.CalculateEffectiveApplicationScale(
            requestedScale: 1.5d,
            workAreaWidthPixels: 1_920,
            workAreaHeightPixels: 1_040,
            dpiX: 144d,
            dpiY: 144d);
        Equal(true, Math.Abs(constrainedScale - (669.3333333333334d / 720d)) < 0.000001d);

        var unconstrainedScale = HudEditorWindowPlacementService.CalculateEffectiveApplicationScale(
            requestedScale: 1.25d,
            workAreaWidthPixels: 3_840,
            workAreaHeightPixels: 2_120,
            dpiX: 192d,
            dpiY: 192d);
        Equal(1.25d, unconstrainedScale);
    }

    static void HudEditorPreviewIsRepresentative()
    {
        var preview = new OverlayEditPreviewViewModel();

        Equal(8, preview.Players.Count);
        for (var index = 0; index < preview.Players.Count; index++)
        {
            var expected = "Player " + "ABCDEFGH"[index];
            Equal(expected, preview.Players[index].DisplayName);
            Equal(expected, preview.Leaderboard[index].DisplayName);
        }
        Equal(8, preview.Players.Select(player => player.DisplayName).Distinct(StringComparer.Ordinal).Count());
        Equal(8, preview.Players.Select(player => player.AvatarSource).Distinct().Count());
        Equal(true, preview.Players.All(player => player.AvatarSource is not null));
        Equal(1, preview.Players.Count(player => player.IsHunter));
        Equal(1, preview.Players.Count(player => player.IsLocal));
        Equal(8, preview.Leaderboard.Count);
        Equal(string.Empty, preview.Leaderboard[0].GapText);
        Equal(true, preview.Leaderboard.Skip(1).All(row => row.GapText.Length > 0));
        Equal(8, preview.Results.Count);
        Equal(true, preview.Results[0].IsWinner && preview.Results[0].IsLocal);
        Equal(true, preview.Results.Any(result => result.IsReady));
        Equal(true, preview.Results.Any(result => !result.IsReady));
        Equal(5, preview.DirectionIndicators.Count);
        Equal(true, preview.DirectionIndicators.All(indicator => indicator.DistanceText.EndsWith(" m", StringComparison.Ordinal)));
        Equal("3", preview.CountdownText);

        var layout = OverlayLayout.Default
            .WithWidget(OverlayLayout.Default.GetWidget(OverlayWidgetIds.Leaderboard) with
            {
                Leaderboard = new OverlayLeaderboardOptions(
                    ShowRank: false,
                    ShowName: true,
                    ShowTotal: false,
                    ShowGap: true,
                    GapReference: OverlayGapReference.Previous,
                    ShowTenths: true),
            })
            .WithWidget(OverlayLayout.Default.GetWidget(OverlayWidgetIds.PersonalTimer) with
            {
                Timer = new OverlayTimerOptions(OverlayTimerMode.TotalWithAttempt, ShowTenths: true),
            })
            .WithWidget(OverlayLayout.Default.GetWidget(OverlayWidgetIds.Players) with
            {
                Players = new OverlayPlayersOptions(OverlayPlayerListMode.AvatarsOnly),
            })
            .WithWidget(OverlayLayout.Default.GetWidget(OverlayWidgetIds.FinalResult) with
            {
                Result = new OverlayResultOptions(ShowBestAttempt: true),
            });

        preview.ApplyOptions(layout);
        Equal(false, preview.ShowLeaderboardRank);
        Equal(true, preview.ShowLeaderboardName);
        Equal(false, preview.ShowLeaderboardTotal);
        Equal(true, preview.ShowLeaderboardGap);
        Equal("−00:11.3", preview.Leaderboard[2].GapText);
        Equal("03:42.8", preview.PersonalTime);
        Equal("00:38.2", preview.SecondaryTime);
        Equal(true, preview.ShowSecondaryTime);
        Equal(false, preview.ShowPlayerNames);
        Equal(true, preview.ShowResultBestAttempts);
    }
}
