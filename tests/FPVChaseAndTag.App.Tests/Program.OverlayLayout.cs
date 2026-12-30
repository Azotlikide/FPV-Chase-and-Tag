using FPVChaseAndTag.App.Services;

partial class Program
{
    static void OverlayLayoutSchemaThreeMigratesSafely()
    {
        Equal(3, OverlayLayout.CurrentSchemaVersion);
        Equal(7, OverlayWidgetRegistry.All.Count);
        Equal(
            string.Join(",", new[]
            {
                OverlayWidgetIds.Leaderboard,
                OverlayWidgetIds.PersonalTimer,
                OverlayWidgetIds.LocalRole,
                OverlayWidgetIds.Players,
                OverlayWidgetIds.DirectionIndicator,
                OverlayWidgetIds.FinalResult,
                OverlayWidgetIds.StartCountdown,
            }),
            string.Join(",", OverlayWidgetRegistry.All.Select(definition => definition.Id)));
        Equal(
            "10,20,30,40,50,60,70",
            string.Join(",", OverlayWidgetRegistry.All.Select(definition => definition.ZIndex)));
        Equal(5, OverlayWidgetRegistry.ForScene(OverlayScene.Game).Count);
        Equal(OverlayWidgetIds.FinalResult, OverlayWidgetRegistry.ForScene(OverlayScene.Result).Single().Id);
        Equal(OverlayWidgetIds.StartCountdown, OverlayWidgetRegistry.ForScene(OverlayScene.Transitions).Single().Id);

        using var scope = new TemporaryDirectory();
        var schemaTwoPath = Path.Combine(scope.Path, "overlay-layout-v2.json");
        File.WriteAllText(schemaTwoPath, """
            {
              "SchemaVersion": 2,
              "Widgets": {
                "leaderboard": {
                  "Id": "leaderboard",
                  "IsVisible": false,
                  "Position": { "X": 0.125, "Y": 0.25 },
                  "Leaderboard": {
                    "ShowRank": false,
                    "ShowName": true,
                    "ShowTotal": false,
                    "ShowGap": true,
                    "GapReference": 1,
                    "ShowTenths": true
                  }
                },
                "personal-timer": {
                  "Id": "personal-timer",
                  "IsVisible": true,
                  "Position": { "X": 0.6, "Y": 0.07 },
                  "Timer": { "Mode": 2, "ShowTenths": true }
                },
                "local-role": {
                  "Id": "local-role",
                  "IsVisible": false,
                  "Position": { "X": 0.45, "Y": 0.3 }
                },
                "players": {
                  "Id": "players",
                  "IsVisible": true,
                  "Position": { "X": 0.91, "Y": 0.08 },
                  "Players": { "Mode": 0 }
                },
                "final-result": {
                  "Id": "final-result",
                  "IsVisible": true,
                  "Position": { "X": 0.22, "Y": 0.77 },
                  "Result": { "ShowBestAttempt": true }
                }
              }
            }
            """);

        var migrated = OverlayLayoutStore.LoadFromPath(schemaTwoPath);
        Equal(OverlayLayout.CurrentSchemaVersion, migrated.SchemaVersion);
        var leaderboard = migrated.GetWidget(OverlayWidgetIds.Leaderboard);
        var leaderboardOptions = leaderboard.Leaderboard
            ?? throw new InvalidOperationException("Expected migrated leaderboard options.");
        Equal(false, leaderboard.IsVisible);
        Equal(new OverlayPosition(0.125d, 0.25d), leaderboard.Position);
        Equal(false, leaderboardOptions.ShowRank);
        Equal(true, leaderboardOptions.ShowName);
        Equal(false, leaderboardOptions.ShowTotal);
        Equal(true, leaderboardOptions.ShowGap);
        Equal(OverlayGapReference.Previous, leaderboardOptions.GapReference);
        Equal(true, leaderboardOptions.ShowTenths);
        Equal(OverlayTimerMode.TotalWithAttempt, migrated.GetWidget(OverlayWidgetIds.PersonalTimer).Timer!.Mode);
        Equal(true, migrated.GetWidget(OverlayWidgetIds.PersonalTimer).Timer!.ShowTenths);
        Equal(false, migrated.GetWidget(OverlayWidgetIds.LocalRole).IsVisible);
        Equal(new OverlayPosition(0.45d, 0.3d), migrated.GetWidget(OverlayWidgetIds.LocalRole).Position);
        Equal(OverlayPlayerListMode.AvatarsOnly, migrated.GetWidget(OverlayWidgetIds.Players).Players!.Mode);
        Equal(true, migrated.GetWidget(OverlayWidgetIds.FinalResult).Result!.ShowBestAttempt);

        foreach (var widget in migrated.Widgets.Values)
        {
            Equal(100, widget.ScalePercent);
            Equal(100, widget.OpacityPercent);
        }
        Equal(OverlayRoleDisplayMode.IconAndText, migrated.GetWidget(OverlayWidgetIds.LocalRole).Role!.Mode);
        Equal(false, migrated.GetWidget(OverlayWidgetIds.DirectionIndicator).Direction!.ShowDistance);
        var direction = migrated.GetWidget(OverlayWidgetIds.DirectionIndicator);
        var optedIn = migrated.WithWidget(direction with { Direction = new OverlayDirectionOptions(true) });
        var customPath = Path.Combine(scope.Path, "radar-distance.json");
        OverlayLayoutStore.SaveToPath(customPath, optedIn);
        Equal(true, OverlayLayoutStore.LoadFromPath(customPath).GetWidget(direction.Id).Direction!.ShowDistance);
        Equal(
            OverlayLayout.Default.GetWidget(OverlayWidgetIds.DirectionIndicator).Position,
            migrated.GetWidget(OverlayWidgetIds.DirectionIndicator).Position);
        Equal(
            OverlayLayout.Default.GetWidget(OverlayWidgetIds.StartCountdown).Position,
            migrated.GetWidget(OverlayWidgetIds.StartCountdown).Position);

        var hostile = OverlayLayout.Default
            .WithWidget(OverlayLayout.Default.GetWidget(OverlayWidgetIds.Leaderboard) with
            {
                ScalePercent = -20,
                OpacityPercent = 900,
                Leaderboard = new OverlayLeaderboardOptions(
                    ShowRank: false,
                    ShowName: false,
                    ShowTotal: false,
                    ShowGap: false,
                    GapReference: (OverlayGapReference)999),
            })
            .WithWidget(OverlayLayout.Default.GetWidget(OverlayWidgetIds.LocalRole) with
            {
                ScalePercent = 900,
                OpacityPercent = -20,
                Role = new OverlayRoleOptions((OverlayRoleDisplayMode)999),
            });
        var normalized = OverlayLayoutStore.Normalize(hostile);
        var normalizedLeaderboard = normalized.GetWidget(OverlayWidgetIds.Leaderboard);
        var normalizedLeaderboardOptions = normalizedLeaderboard.Leaderboard
            ?? throw new InvalidOperationException("Expected normalized leaderboard options.");
        Equal(50, normalizedLeaderboard.ScalePercent);
        Equal(100, normalizedLeaderboard.OpacityPercent);
        Equal(true, normalizedLeaderboardOptions.ShowName);
        Equal(true, normalizedLeaderboardOptions.ShowTotal);
        Equal(OverlayGapReference.Leader, normalizedLeaderboardOptions.GapReference);
        var normalizedRole = normalized.GetWidget(OverlayWidgetIds.LocalRole);
        Equal(150, normalizedRole.ScalePercent);
        Equal(30, normalizedRole.OpacityPercent);
        Equal(OverlayRoleDisplayMode.IconAndText, normalizedRole.Role!.Mode);

        var savePath = Path.Combine(scope.Path, "overlay-layout-v3.json");
        Equal(true, OverlayLayoutStore.TrySaveToPath(savePath, hostile));
        var directoryTarget = Path.Combine(scope.Path, "occupied-directory");
        Directory.CreateDirectory(directoryTarget);
        Equal(false, OverlayLayoutStore.TrySaveToPath(directoryTarget, hostile));
    }

    static void OverlayEditorSessionIsTransactional()
    {
        var initial = OverlayLayout.Default;
        var session = new OverlayEditorSession(initial);
        Equal(false, session.IsDirty);
        Equal(false, session.CanUndo);
        Equal(false, session.CanRedo);

        session.UpdateWidget(
            OverlayWidgetIds.LocalRole,
            widget => widget with { Position = new OverlayPosition(0.4d, widget.Position.Y) },
            coalesceKey: "drag-local-role");
        session.UpdateWidget(
            OverlayWidgetIds.LocalRole,
            widget => widget with { Position = new OverlayPosition(0.3d, widget.Position.Y) },
            coalesceKey: "drag-local-role");
        session.EndCoalescedChange();
        Equal(true, session.IsDirty);
        Equal(true, session.CanUndo);
        Equal(true, session.Undo());
        Equal(initial.GetWidget(OverlayWidgetIds.LocalRole).Position, session.Draft.GetWidget(OverlayWidgetIds.LocalRole).Position);
        Equal(false, session.CanUndo);
        Equal(true, session.CanRedo);
        Equal(true, session.Redo());
        Equal(new OverlayPosition(0.3d, 0.24d), session.Draft.GetWidget(OverlayWidgetIds.LocalRole).Position);

        session.Apply();
        Equal(false, session.IsDirty);
        Equal(false, session.CanUndo);
        Equal(false, session.CanRedo);
        Equal(new OverlayPosition(0.3d, 0.24d), session.Baseline.GetWidget(OverlayWidgetIds.LocalRole).Position);

        session.UpdateWidget(
            OverlayWidgetIds.LocalRole,
            widget => widget with { IsVisible = false });
        Equal(true, session.IsDirty);
        session.Cancel();
        Equal(false, session.IsDirty);
        Equal(true, session.Draft.GetWidget(OverlayWidgetIds.LocalRole).IsVisible);
        Equal(new OverlayPosition(0.3d, 0.24d), session.Draft.GetWidget(OverlayWidgetIds.LocalRole).Position);

        session.UpdateWidget(
            OverlayWidgetIds.LocalRole,
            widget => widget with { IsVisible = false });
        Equal(true, session.Undo());
        Equal(true, session.CanRedo);
        session.UpdateWidget(
            OverlayWidgetIds.LocalRole,
            widget => widget with { ScalePercent = 110 });
        Equal(false, session.CanRedo);

        var bounded = new OverlayEditorSession(initial);
        for (var index = 1; index <= 120; index++)
        {
            var x = index / 200d;
            bounded.UpdateWidget(
                OverlayWidgetIds.LocalRole,
                widget => widget with { Position = new OverlayPosition(x, widget.Position.Y) });
        }

        var undoCount = 0;
        while (bounded.Undo())
        {
            undoCount++;
        }
        Equal(OverlayEditorSession.HistoryCapacity, undoCount);
        Equal(true, bounded.IsDirty);
        Equal(new OverlayPosition(0.1d, 0.24d), bounded.Draft.GetWidget(OverlayWidgetIds.LocalRole).Position);
    }
}
