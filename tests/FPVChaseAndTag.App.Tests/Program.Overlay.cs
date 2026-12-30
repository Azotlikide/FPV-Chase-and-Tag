using FPVChaseAndTag.App;
using FPVChaseAndTag.App.Services;
using FPVChaseAndTag.App.ViewModels;
using FPVChaseAndTag.Core.Gameplay;
using FPVChaseAndTag.Integration;
using FPVChaseAndTag.Networking.Protocol;
using System.Windows;

partial class Program
{
    static void OverlayLayoutRoundTripsSafely()
    {
        using var scope = new TemporaryDirectory();
        var path = Path.Combine(scope.Path, "overlay-layout.json");
        var source = OverlayLayout.Default
            .WithWidget(OverlayLayout.Default.GetWidget(OverlayWidgetIds.LocalRole) with
            {
                Position = new OverlayPosition(-4d, 2d),
            })
            .WithWidget(OverlayLayout.Default.GetWidget(OverlayWidgetIds.Players) with
            {
                Position = new OverlayPosition(double.NaN, 0.5d),
            })
            .WithWidget(OverlayLayout.Default.GetWidget(OverlayWidgetIds.FinalResult) with
            {
                Position = new OverlayPosition(0.2d, 0.8d),
                IsVisible = false,
            });

        OverlayLayoutStore.SaveToPath(path, source);
        var loaded = OverlayLayoutStore.LoadFromPath(path);
        Equal(OverlayLayout.CurrentSchemaVersion, loaded.SchemaVersion);
        Equal(new OverlayPosition(0d, 1d), loaded.GetWidget(OverlayWidgetIds.LocalRole).Position);
        Equal(OverlayLayout.Default.GetWidget(OverlayWidgetIds.Players).Position, loaded.GetWidget(OverlayWidgetIds.Players).Position);
        Equal(new OverlayPosition(0.2d, 0.8d), loaded.GetWidget(OverlayWidgetIds.FinalResult).Position);
        Equal(false, loaded.GetWidget(OverlayWidgetIds.FinalResult).IsVisible);

        var legacyPath = Path.Combine(scope.Path, "overlay-layout-v1.json");
        File.WriteAllText(legacyPath, """
            {"SchemaVersion":1,"Role":{"X":0.3,"Y":0.4},"Players":{"X":0.9,"Y":0.1},"Toast":{"X":0.5,"Y":0.8},"Connection":{"X":1,"Y":1},"Results":{"X":0.2,"Y":0.7}}
            """);
        var migrated = OverlayLayoutStore.LoadFromPath(legacyPath);
        Equal(OverlayLayout.CurrentSchemaVersion, migrated.SchemaVersion);
        Equal(new OverlayPosition(0.3d, 0.4d), migrated.GetWidget(OverlayWidgetIds.LocalRole).Position);
        Equal(new OverlayPosition(0.9d, 0.1d), migrated.GetWidget(OverlayWidgetIds.Players).Position);
        Equal(new OverlayPosition(0.2d, 0.7d), migrated.GetWidget(OverlayWidgetIds.FinalResult).Position);
    }

    static void OverlayPlayerListUsesRoleColors()
    {
        var runner = new OverlayPlayerViewModel { ParticipantId = "runner", DisplayName = "Runner", Role = PlayerRole.Evader };
        var hunter = new OverlayPlayerViewModel { ParticipantId = "hunter", DisplayName = "Hunter", Role = PlayerRole.Hunter };
        Equal("#087FF5", runner.RoleAccent);
        Equal("#F4F5F7", runner.NameBrush);
        Equal("#FF5263", hunter.RoleAccent);
        Equal("#FF5263", hunter.NameBrush);
    }

    static void OverlayLeaderboardIsDeterministic()
    {
        var state = new PrivateMatchStateSnapshot(
            MatchPhase.Running,
            [
                new PrivateMatchPlayerSnapshot("local", "Local", true, PlayerRole.Evader, TimeSpan.Zero, TimeSpan.Zero, TimeSpan.FromSeconds(48)),
                new PrivateMatchPlayerSnapshot("leader", "Leader", true, PlayerRole.Hunter, TimeSpan.Zero, TimeSpan.Zero, TimeSpan.FromSeconds(275)),
                new PrivateMatchPlayerSnapshot("second", "Second", true, PlayerRole.Evader, TimeSpan.Zero, TimeSpan.Zero, TimeSpan.FromSeconds(132)),
                new PrivateMatchPlayerSnapshot("tie", "Tie", true, PlayerRole.Evader, TimeSpan.Zero, TimeSpan.Zero, TimeSpan.FromSeconds(48)),
            ],
            TimeSpan.Zero, TimeSpan.Zero, TimeSpan.Zero, false, null);
        var leaderRows = OverlayViewModel.CreateLeaderboardRows(state, "local", new OverlayLeaderboardOptions());
        Equal("1st", leaderRows[0].RankText);
        Equal(string.Empty, leaderRows[0].GapText);
        Equal("−02:23", leaderRows[1].GapText);
        Equal("3rd", leaderRows[2].RankText);
        Equal("3rd", leaderRows[3].RankText);
        Equal(true, leaderRows.Single(row => row.ParticipantId == "local").IsLocal);
        Equal(2d, leaderRows.Single(row => row.ParticipantId == "local").LocalBorderThickness);

        var previousRows = OverlayViewModel.CreateLeaderboardRows(
            state,
            "local",
            new OverlayLeaderboardOptions(GapReference: OverlayGapReference.Previous));
        Equal("−02:23", previousRows[1].GapText);
        Equal("−01:24", previousRows[2].GapText);
        Equal("00:00", previousRows[3].GapText);
        var grid = OverlayViewModel.CreateLeaderboardRows(state with { Phase = MatchPhase.Countdown },
            "local", new OverlayLeaderboardOptions());
        Equal(true, grid.All(row => row.RankText == "—" && row.GapText == string.Empty));

        using var model = new OverlayViewModel(new AppManualClock(), enableTimer: false, TestLocalize);
        foreach (var score in new[] { 5, 275, 310 })
        {
            var players = state.Players.ToArray();
            players[0] = players[0] with
            {
                ParticipantId = PrivateMatchOptions.HostParticipantId,
                TotalEscape = TimeSpan.FromSeconds(score),
            };
            model.Apply(state with { Players = players }, isHost: true);
            Equal(4, model.Players.Count);
            Equal(true, model.Leaderboard.Select(row => row.ParticipantId)
                .SequenceEqual(model.Players.Select(row => row.ParticipantId)));
            Equal(score == 275 ? 2 : 1, model.Leaderboard.Count(row => row.RankText == "1st"));
            if (score != 275)
            {
                Equal(score > 275, model.Players[0].IsLocal);
            }
            Equal(true, model.Players.Single(p => p.ParticipantId == "leader").IsHunter);
        }
    }

    static void OverlayCanvasGeometryIsDeterministic()
    {
        var surface = new Size(640, 360);
        var widget = new Size(180, 60);
        Equal(new Point(12, 12), OverlayWindow.CalculateContainedPosition(
            new OverlayPosition(0, 0), widget, surface));
        Equal(new Point(448, 288), OverlayWindow.CalculateContainedPosition(
            new OverlayPosition(1, 1), widget, surface));
        Equal(new Point(230, 150), OverlayWindow.CalculateContainedPosition(
            new OverlayPosition(0.5, 0.5), widget, surface));

        var leftSnap = OverlayWindow.SnapAxis(17, 100, [12]);
        Equal(12d, leftSnap.Position);
        Equal(12d, leftSnap.Guide);
        var centerSnap = OverlayWindow.SnapAxis(266, 100, [320]);
        Equal(270d, centerSnap.Position);
        Equal(320d, centerSnap.Guide);
        var outsideThreshold = OverlayWindow.SnapAxis(25, 100, [12]);
        Equal(25d, outsideThreshold.Position);
        Equal(null, outsideThreshold.Guide);

        Equal(true, OverlayWindow.HasAreaIntersection(
            new Rect(12, 12, 100, 100),
            new Rect(100, 100, 40, 40)));
        Equal(false, OverlayWindow.HasAreaIntersection(
            new Rect(12, 12, 100, 100),
            new Rect(112, 12, 40, 40)));

        var fittedScale = OverlayWindow.CalculateEffectiveScale(
            new Size(640, 700),
            new Size(640, 360),
            requestedScalePercent: 150);
        Equal(0.48d, fittedScale);
        var fittedSize = new Size(640 * fittedScale, 700 * fittedScale);
        var fittedPosition = OverlayWindow.CalculateContainedPosition(
            new OverlayPosition(1, 1),
            fittedSize,
            new Size(640, 360));
        Equal(321d, fittedPosition.X);
        Equal(12d, fittedPosition.Y);
    }

    static void FlightAnchorsAndManualPositionsAreStable()
    {
        foreach (var surface in new[] { new Size(640, 360), new Size(960, 540), new Size(1280, 720),
                     new Size(1600, 900), new Size(1920, 1080), new Size(2560, 1080) })
        {
            foreach (var percent in new[] { 50, 100, 125, 150 })
            {
                var layout = OverlayLayout.Default;
                foreach (var definition in OverlayWidgetRegistry.ForScene(OverlayScene.Game))
                {
                    layout = layout.WithWidget(definition.DefaultSettings with { ScalePercent = percent });
                }
                var bounds = new List<Rect>();
                foreach (var (id, width, height) in new[]
                         {
                             (OverlayWidgetIds.Leaderboard, 340, 352), (OverlayWidgetIds.PersonalTimer, 240, 64),
                             (OverlayWidgetIds.LocalRole, 168, 64), (OverlayWidgetIds.Players, 224, 352),
                             (OverlayWidgetIds.DirectionIndicator, 420, 64),
                         })
                {
                    var settings = layout.GetWidget(id);
                    var factor = OverlayWindow.FlightScale(settings, surface);
                    var size = new Size(width * factor, height * factor);
                    var position = OverlayWindow.CalculateHudPosition(settings, size, surface, layout);
                    var rectangle = new Rect(position, size);
                    Equal(true, new Rect(12, 12, surface.Width - 24, surface.Height - 24).Contains(rectangle));
                    Equal(false, bounds.Exists(previous => OverlayWindow.HasAreaIntersection(rectangle, previous)));
                    bounds.Add(rectangle);
                    var moved = settings with { Position = new OverlayPosition(0.75, 0.625) };
                    Equal(OverlayWindow.CalculateContainedPosition(moved.Position, size, surface),
                        OverlayWindow.CalculateHudPosition(moved, size, surface, layout));
                    Equal(percent, settings.ScalePercent);
                }
                Equal(true, Math.Abs(bounds[2].Left - bounds[1].Right - 12) <= 1);
                Equal(true, Math.Abs(bounds[4].Top - bounds[1].Bottom - 12) <= 1);
                Equal(true, Math.Abs((bounds[1].Left + bounds[2].Right) / 2 - surface.Width / 2) <= 1);
            }
        }
    }

    static void FlightStatusAndProjectionReuseAreDeterministic()
    {
        using var model = new OverlayViewModel(new AppManualClock(), enableTimer: false, TestLocalize);
        Equal(false, model.HasLiveMatch);
        Equal("NotConnected", model.StandbyText);
        var match = FinishedState(TimeSpan.FromSeconds(10), TimeSpan.Zero) with { Phase = MatchPhase.Running };
        model.Apply(match with { Phase = MatchPhase.Lobby }, true);
        Equal(false, model.HasLiveMatch);
        Equal("HudWaiting", model.StandbyText);
        model.Apply(match, true);
        Equal(true, model.HasLiveMatch);
        var changes = 0;
        model.Leaderboard.CollectionChanged += (_, _) => changes++;
        model.Players.CollectionChanged += (_, _) => changes++;
        model.Results.CollectionChanged += (_, _) => changes++;
        for (var index = 0; index < 100; index++)
        {
            model.Apply(match, true);
        }
        Equal(0, changes);
        model.Apply(match with { Phase = MatchPhase.Paused }, true);
        Equal(true, model.IsPaused);
        Equal(false, model.IsTimerRunning);
        model.ResetForNewSession();
        Equal(false, model.HasLiveMatch);
        Equal(false, model.IsPaused);
        Equal("00:00", model.PersonalTime);
        Equal(false, model.ShowSecondaryTime);
        Equal(0, model.Leaderboard.Count);
        Equal(0, model.Players.Count);
        Equal("NotConnected", model.StandbyText);
        model.Apply(match, true);
        Equal(true, model.HasLiveMatch);
        Equal("00:10", model.PersonalTime);
        Equal(SystemColors.WindowTextColor, OverlayWindow.FlightPalette(true)["FlightCoral"]);
        Equal(SystemColors.WindowColor, OverlayWindow.FlightPalette(true)["FlightSurface"]);
        Equal(SystemColors.WindowColor, OverlayWindow.FlightPalette(true)["FlightBase"]);
        Equal(SystemColors.WindowTextColor, OverlayWindow.FlightPalette(true)["FlightHunter"]);
        Equal(SystemColors.WindowTextColor, OverlayWindow.FlightPalette(true)["FlightEvader"]);
    }

    static void CrowdedBearingsRemainTruthful()
    {
        var first = new GroupDirectionIndicatorProjection("closest", 0, 2, 34, "#FF5263");
        var rows = OverlayDirectionIndicatorViewModel.Arrange([
            first with { ParticipantId = "farther", DistanceMeters = 42, DiameterDip = 22 },
            first,
            first with { ParticipantId = "edge", RelativeBearingDegrees = 180, DistanceMeters = 15428 },
            first with { ParticipantId = "neighbor", RelativeBearingDegrees = 36, DistanceMeters = 8 },
            first with { ParticipantId = "bad", DistanceMeters = double.NaN },
        ]);
        Equal(4, rows.Count);
        Equal("closest", rows[0].ParticipantId);
        Equal(183d, rows[0].OffsetDip);
        Equal(2, rows[0].ClusterSize);
        Equal(true, rows[0].ShowMarker && rows[0].ShowLabel);
        Equal(true, rows[1].ShowMarker);
        Equal(false, rows[1].ShowLabel);
        Equal(false, rows[2].ShowMarker || rows[2].ShowLabel);
        Equal(400d, rows[3].LabelLeft + rows[3].LabelWidth);
        Equal(7, OverlayDirectionIndicatorViewModel.Arrange(Enumerable.Repeat(first, 100).ToArray()).Count);
    }

    static void FinalResultsReplaceLiveHudOutsideEditMode()
    {
        var definitions = OverlayWidgetRegistry.All;
        Equal(7, definitions.Count);
        Equal(1, definitions.Count(definition => definition.Id == OverlayWidgetIds.FinalResult));
        Equal(5, definitions.Count(definition => definition.Scene == OverlayScene.Game));
        Equal(1, definitions.Count(definition => definition.Scene == OverlayScene.Result));
        Equal(1, definitions.Count(definition => definition.Scene == OverlayScene.Transitions));

        foreach (var definition in definitions)
        {
            var isFinalResult = definition.Id == OverlayWidgetIds.FinalResult;

            Equal(!isFinalResult, OverlayWindow.ShouldShowWidget(
                definition.Id,
                configuredVisible: true,
                isEditMode: false,
                isResultsVisible: false));
            Equal(isFinalResult, OverlayWindow.ShouldShowWidget(
                definition.Id,
                configuredVisible: true,
                isEditMode: false,
                isResultsVisible: true));

            Equal(false, OverlayWindow.ShouldShowWidget(
                definition.Id,
                configuredVisible: false,
                isEditMode: false,
                isResultsVisible: true));
            Equal(true, OverlayWindow.ShouldShowWidget(
                definition.Id,
                configuredVisible: false,
                isEditMode: true,
                isResultsVisible: false));
            Equal(true, OverlayWindow.ShouldShowWidget(
                definition.Id,
                configuredVisible: false,
                isEditMode: true,
                isResultsVisible: true));
        }
    }

    static void OverlayResultRankingIsDeterministic()
    {
        var state = FinishedState(
            TimeSpan.FromSeconds(15),
            TimeSpan.FromSeconds(7),
            hostBest: TimeSpan.FromSeconds(2),
            clientBest: TimeSpan.FromSeconds(6));
        var hostSummary = OverlayViewModel.CreateResultSummary(state, PrivateMatchOptions.HostParticipantId)
            ?? throw new InvalidOperationException("Expected finished match results.");
        Equal(OverlayMatchOutcome.Victory, hostSummary.Outcome);
        Equal("Host", hostSummary.Players[0].DisplayName);
        Equal("1st", hostSummary.Players[0].RankText);
        Equal("2nd", hostSummary.Players[1].RankText);
        Equal("00:15", hostSummary.Players[0].TimeText);
        Equal(true, hostSummary.Players[0].IsWinner);

        var presentedParticipants = new ParticipantViewModel[]
        {
            new(
                "Local Steam Pilot",
                isLocal: true,
                isHost: true,
                isReady: true,
                participantId: PrivateMatchOptions.HostParticipantId),
            new(
                "Remote Shared Pilot",
                isLocal: false,
                isHost: false,
                isReady: true,
                participantId: PrivateMatchOptions.ClientParticipantId),
        };
        var presentedSummary = OverlayViewModel.CreateResultSummary(
            state,
            PrivateMatchOptions.HostParticipantId,
            presentedParticipants)
            ?? throw new InvalidOperationException("Expected presented finished match results.");
        Equal(
            "Local Steam Pilot",
            presentedSummary.Players.Single(player => player.ParticipantId == PrivateMatchOptions.HostParticipantId).DisplayName);
        Equal(
            "Remote Shared Pilot",
            presentedSummary.Players.Single(player => player.ParticipantId == PrivateMatchOptions.ClientParticipantId).DisplayName);
        var presentedLeaderboard = OverlayViewModel.CreateLeaderboardRows(
            state,
            PrivateMatchOptions.HostParticipantId,
            new OverlayLeaderboardOptions(),
            presentedParticipants);
        Equal(
            "Local Steam Pilot",
            presentedLeaderboard.Single(player => player.ParticipantId == PrivateMatchOptions.HostParticipantId).DisplayName);

        var clientSummary = OverlayViewModel.CreateResultSummary(state, PrivateMatchOptions.ClientParticipantId)
            ?? throw new InvalidOperationException("Expected finished match results.");
        Equal(OverlayMatchOutcome.Defeat, clientSummary.Outcome);

        var draw = OverlayViewModel.CreateResultSummary(
            FinishedState(TimeSpan.FromSeconds(9), TimeSpan.FromSeconds(9)),
            PrivateMatchOptions.HostParticipantId)
            ?? throw new InvalidOperationException("Expected tied match results.");
        Equal(OverlayMatchOutcome.Draw, draw.Outcome);

        var fivePlayerState = new PrivateMatchStateSnapshot(
            MatchPhase.Finished,
            [
                ResultPlayer("one", "One", 50) with { Role = PlayerRole.Hunter },
                ResultPlayer("two", "Two", 40),
                ResultPlayer("three", "Three", 30),
                ResultPlayer("four", "Four", 20),
                ResultPlayer("five", "Five", 10),
            ],
            TimeSpan.Zero,
            TimeSpan.FromMinutes(1),
            TimeSpan.Zero,
            false,
            null);
        var fivePlayerSummary = OverlayViewModel.CreateResultSummary(fivePlayerState, "one")
            ?? throw new InvalidOperationException("Expected five-player finished match results.");
        Equal("1st", fivePlayerSummary.Players[0].RankText);
        Equal("2nd", fivePlayerSummary.Players[1].RankText);
        Equal("3rd", fivePlayerSummary.Players[2].RankText);
        Equal("4", fivePlayerSummary.Players[3].RankText);
        Equal("5", fivePlayerSummary.Players[4].RankText);
    }

    static void OverlayRematchFlowIsDeterministic()
    {
        var clock = new AppManualClock();
        using var viewModel = new OverlayViewModel(clock, enableTimer: false, TestLocalize);
        var readyRequests = new List<bool>();
        var lobbyReturns = 0;
        viewModel.RematchReadyRequested += (_, e) => readyRequests.Add(e.IsReady);
        viewModel.BackToLobbyRequested += (_, _) => lobbyReturns++;

        var finished = FinishedState(TimeSpan.FromSeconds(15), TimeSpan.FromSeconds(7));
        viewModel.Apply(finished with { Phase = MatchPhase.Running }, isHost: true, autoReturnSeconds: 10);
        viewModel.Apply(finished, isHost: true, autoReturnSeconds: 10);
        Equal(true, viewModel.IsResultsVisible);
        Equal(true, viewModel.IsAutoReturnActive);
        Equal(false, viewModel.IsLocalReadyForRematch);
        Equal(true, viewModel.Results.All(player => !player.IsReady));

        clock.Advance(TimeSpan.FromSeconds(5));
        viewModel.AdvanceTimedStatesForTest();
        Equal(true, Math.Abs(0.5d - viewModel.AutoReturnProgress) < 0.001d);

        viewModel.RematchReadyCommand.Execute(null);
        Equal(1, readyRequests.Count);
        Equal(true, readyRequests[0]);
        Equal(true, viewModel.IsLocalReadyForRematch);
        Equal(false, viewModel.IsAutoReturnActive);
        Equal(true, viewModel.Results.Single(player => player.IsLocal).IsReady);

        var lobby = finished with
        {
            Phase = MatchPhase.Lobby,
            Players =
            [
                finished.Players[0] with { IsReady = true },
                finished.Players[1] with { IsReady = false },
            ],
        };
        viewModel.Apply(lobby, isHost: true, autoReturnSeconds: 10);
        Equal(true, viewModel.IsResultsVisible);
        Equal(true, viewModel.Results.Single(player => player.IsLocal).IsReady);
        Equal(false, viewModel.Results.Single(player => !player.IsLocal).IsReady);

        viewModel.BackToLobbyCommand.Execute(null);
        Equal(false, viewModel.IsResultsVisible);
        Equal(1, lobbyReturns);
        viewModel.Apply(lobby, isHost: true, autoReturnSeconds: 10);
        Equal(false, viewModel.IsResultsVisible);

        var autoClock = new AppManualClock();
        using var autoViewModel = new OverlayViewModel(autoClock, enableTimer: false, TestLocalize);
        var automaticReturns = 0;
        autoViewModel.BackToLobbyRequested += (_, _) => automaticReturns++;
        autoViewModel.Apply(finished with { Phase = MatchPhase.Running }, isHost: true, autoReturnSeconds: 10);
        autoViewModel.Apply(finished, isHost: true, autoReturnSeconds: 10);
        autoClock.Advance(TimeSpan.FromSeconds(10));
        autoViewModel.AdvanceTimedStatesForTest();
        Equal(false, autoViewModel.IsResultsVisible);
        Equal(1, automaticReturns);
    }

    static void OverlayRejectsPreMatchResultsAndResetsNewSessions()
    {
        using var viewModel = new OverlayViewModel(new AppManualClock(), enableTimer: false, TestLocalize);
        var finished = FinishedState(TimeSpan.Zero, TimeSpan.Zero) with
        {
            RunningElapsed = TimeSpan.Zero,
        };
        var lobby = finished with { Phase = MatchPhase.Lobby };

        viewModel.Apply(lobby, isHost: true);
        viewModel.Apply(finished, isHost: true);
        Equal(false, viewModel.IsResultsVisible);
        Equal(0, viewModel.Results.Count);
        Equal(false, OverlayViewModel.ShouldCaptureResult(MatchPhase.Lobby, MatchPhase.Finished));
        Equal(false, OverlayViewModel.ShouldCaptureResult(MatchPhase.Ready, MatchPhase.Finished));
        Equal(false, OverlayViewModel.ShouldCaptureResult(null, MatchPhase.Finished));

        viewModel.Apply(finished with { Phase = MatchPhase.Running }, isHost: true);
        viewModel.Apply(finished, isHost: true);
        Equal(true, viewModel.IsResultsVisible);
        Equal(2, viewModel.Results.Count);
        Equal(true, OverlayViewModel.ShouldCaptureResult(MatchPhase.Countdown, MatchPhase.Finished));
        Equal(true, OverlayViewModel.ShouldCaptureResult(MatchPhase.Running, MatchPhase.Finished));
        Equal(true, OverlayViewModel.ShouldCaptureResult(MatchPhase.Paused, MatchPhase.Finished));

        viewModel.ResetForNewSession();
        Equal(false, viewModel.IsResultsVisible);
        Equal(0, viewModel.Results.Count);
        viewModel.Apply(lobby, isHost: true);
        Equal(false, viewModel.IsResultsVisible);
    }

    static void MatchStartCountdownIsDeterministic()
    {
        var clock = new AppManualClock();
        using var viewModel = new OverlayViewModel(clock, enableTimer: false, TestLocalize);
        var lobby = FinishedState(TimeSpan.FromSeconds(15), TimeSpan.FromSeconds(7)) with
        {
            Phase = MatchPhase.Lobby,
        };
        viewModel.Apply(lobby, isHost: true);

        var countdown = lobby with
        {
            Phase = MatchPhase.Countdown,
            CountdownRemaining = TimeSpan.FromSeconds(2.2d),
        };
        viewModel.Apply(countdown, isHost: true);
        Equal(true, viewModel.IsCountdownVisible);
        Equal("3", viewModel.CountdownText);

        clock.Advance(TimeSpan.FromSeconds(1.3d));
        viewModel.AdvanceTimedStatesForTest();
        Equal("1", viewModel.CountdownText);

        viewModel.Apply(countdown with { CountdownRemaining = TimeSpan.FromSeconds(1.8d) }, isHost: true);
        Equal("2", viewModel.CountdownText);
        viewModel.Apply(countdown with { CountdownRemaining = TimeSpan.FromSeconds(0.2d) }, isHost: true);
        Equal("1", viewModel.CountdownText);

        viewModel.Apply(countdown with { Phase = MatchPhase.Running, CountdownRemaining = TimeSpan.Zero }, isHost: true);
        Equal(true, viewModel.IsCountdownVisible);
        Equal("GO!", viewModel.CountdownText);
        clock.Advance(TimeSpan.FromMilliseconds(800));
        viewModel.AdvanceTimedStatesForTest();
        Equal(false, viewModel.IsCountdownVisible);
        Equal("3", OverlayViewModel.FormatCountdownStep(TimeSpan.FromSeconds(12)));
        Equal("1", OverlayViewModel.FormatCountdownStep(TimeSpan.Zero));
    }

    static void AuthoritativeStartPresentationUsesMonotonicDeadlines()
    {
        var clock = new AppManualClock();
        using var viewModel = new OverlayViewModel(clock, enableTimer: false, TestLocalize);
        var countdownStart = TimeSpan.FromSeconds(2).Ticks;
        var runningStart = TimeSpan.FromSeconds(5).Ticks;

        Equal(true, viewModel.TryArmStartPresentation(new PrivateMatchStartPresentation(
            countdownStart,
            runningStart)));
        Equal(false, viewModel.IsCountdownVisible);

        clock.Advance(TimeSpan.FromSeconds(2));
        viewModel.AdvanceTimedStatesForTest();
        Equal(true, viewModel.IsCountdownVisible);
        Equal("3", viewModel.CountdownText);

        clock.Advance(TimeSpan.FromSeconds(1.1d));
        viewModel.AdvanceTimedStatesForTest();
        Equal("2", viewModel.CountdownText);

        var staleCountdown = FinishedState(TimeSpan.FromSeconds(15), TimeSpan.FromSeconds(7)) with
        {
            Phase = MatchPhase.Countdown,
            CountdownRemaining = TimeSpan.FromSeconds(3),
        };
        viewModel.Apply(staleCountdown, isHost: false);
        clock.Advance(TimeSpan.FromSeconds(1.9d));
        viewModel.AdvanceTimedStatesForTest();
        Equal("GO!", viewModel.CountdownText);

        clock.Advance(TimeSpan.FromMilliseconds(800));
        viewModel.AdvanceTimedStatesForTest();
        Equal(false, viewModel.IsCountdownVisible);

        Equal(true, viewModel.TryArmStartPresentation(new PrivateMatchStartPresentation(
            clock.GetTimestamp() + TimeSpan.FromSeconds(1).Ticks,
            clock.GetTimestamp() + TimeSpan.FromSeconds(4).Ticks)));
        viewModel.CancelStartPresentation();
        clock.Advance(TimeSpan.FromSeconds(5));
        viewModel.AdvanceTimedStatesForTest();
        Equal(false, viewModel.IsCountdownVisible);

        Equal(false, viewModel.TryArmStartPresentation(new PrivateMatchStartPresentation(20, 10)));
        Equal(false, viewModel.IsCountdownVisible);
    }

    static PrivateMatchPlayerSnapshot ResultPlayer(string id, string name, double totalSeconds) => new(
        id,
        name,
        true,
        PlayerRole.Evader,
        TimeSpan.Zero,
        TimeSpan.FromSeconds(totalSeconds),
        TimeSpan.FromSeconds(totalSeconds));

    static PrivateMatchStateSnapshot FinishedState(
        TimeSpan hostTotal,
        TimeSpan clientTotal,
        TimeSpan? hostBest = null,
        TimeSpan? clientBest = null) => new(
        MatchPhase.Finished,
        [
            new PrivateMatchPlayerSnapshot(
                PrivateMatchOptions.HostParticipantId,
                "Host",
                true,
                PlayerRole.Evader,
                TimeSpan.Zero,
                hostBest ?? hostTotal,
                hostTotal),
            new PrivateMatchPlayerSnapshot(
                PrivateMatchOptions.ClientParticipantId,
                "Client",
                true,
                PlayerRole.Hunter,
                TimeSpan.Zero,
                clientBest ?? clientTotal,
                clientTotal),
        ],
        TimeSpan.Zero,
        TimeSpan.FromMinutes(1),
        TimeSpan.Zero,
        false,
        null);

    static void MatchPhasesShowPlayerRoles()
    {
        Equal(false, MainViewModel.ShouldShowPlayerRoles(null));
        Equal(false, MainViewModel.ShouldShowPlayerRoles(MatchPhase.Lobby));
        Equal(false, MainViewModel.ShouldShowPlayerRoles(MatchPhase.Ready));
        Equal(true, MainViewModel.ShouldShowPlayerRoles(MatchPhase.Countdown));
        Equal(true, MainViewModel.ShouldShowPlayerRoles(MatchPhase.Running));
        Equal(true, MainViewModel.ShouldShowPlayerRoles(MatchPhase.Paused));
        Equal(true, MainViewModel.ShouldShowPlayerRoles(MatchPhase.Finished));
    }

}
