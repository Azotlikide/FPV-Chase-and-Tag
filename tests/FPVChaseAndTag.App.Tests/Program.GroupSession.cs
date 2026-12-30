using FPVChaseAndTag.App.Services;
using FPVChaseAndTag.App.ViewModels;
using FPVChaseAndTag.Core.Gameplay;
using FPVChaseAndTag.Integration;
using FPVChaseAndTag.Networking.Protocol;

partial class Program
{
    static void GroupLobbyBuildsBoundedHostRules()
    {
        Equal(true, MainViewModel.CanEditMaximumPlayerCount(settingsEditable: true, roomCreated: false));
        Equal(false, MainViewModel.CanEditMaximumPlayerCount(settingsEditable: true, roomCreated: true));
        Equal(false, MainViewModel.CanEditMaximumPlayerCount(settingsEditable: false, roomCreated: false));
        RunOnSta(() =>
        {
            using var viewModel = new MainViewModel(persistSettings: false, enableNetwork: false);
            viewModel.MaximumPlayers = 4;
            Equal(4, viewModel.Participants.Count);
            Equal("HOST", viewModel.Participants[0].ParticipantId);
            Equal("CLIENT-1", viewModel.Participants[1].ParticipantId);
            Equal("CLIENT-3", viewModel.Participants[3].ParticipantId);
            Equal("1/4", viewModel.PlayerCountText);

            viewModel.SelectedGameMode = ChaseAndTagGameMode.Infection;
            viewModel.InfectionRotationCount = 3;
            viewModel.EasyHunterEnabled = true;
            viewModel.EasyHunterMaximumRadius = 5d;
            viewModel.EasyHunterRampSeconds = 12;
            viewModel.ScoreGapEasyHunterEnabled = true;
            viewModel.ScoreGapEasyHunterMaximumRadius = 6d;
            viewModel.ScoreGapEasyHunterFullAssistSeconds = 120;
            viewModel.Participants[2].CaptureRadiusMeters = -10d;
            Equal(0.1d, viewModel.Participants[2].CaptureRadiusMeters);
            viewModel.Participants[2].CaptureRadiusMeters = 100d;
            Equal(25d, viewModel.Participants[2].CaptureRadiusMeters);
            viewModel.Participants[2].CaptureRadiusMeters = 3.25d;
            viewModel.EasyHunterMaximumRadius = 5d;
            viewModel.ScoreGapEasyHunterMaximumRadius = 6d;
            var rules = viewModel.BuildRules();

            Equal(4, rules.MaximumPlayers);
            Equal(ChaseAndTagGameMode.Infection, rules.GameMode);
            Equal(3, rules.InfectionRotationCount);
            Equal(true, rules.EasyHunterEnabled);
            Equal(5f, rules.EasyHunterMaximumRadiusMeters);
            Equal(TimeSpan.FromSeconds(12), rules.EasyHunterRampDuration);
            Equal(true, rules.ScoreGapEasyHunterEnabled);
            Equal(6f, rules.ScoreGapEasyHunterMaximumRadiusMeters);
            Equal(TimeSpan.FromSeconds(120), rules.ScoreGapEasyHunterFullAssistGap);
            Equal(7f, rules.RearmDistanceMeters);
            Equal(4, rules.PlayerCaptureRadii.Count);
            Equal(3.25f, rules.PlayerCaptureRadii.Single(value =>
                value.PlayerId.Value == "CLIENT-2").CaptureRadiusMeters);
            rules.Validate();
            rules.ValidateParticipantOverrides(viewModel.Participants.Select(participant =>
                new PlayerId(participant.ParticipantId)));

            var diagnostics = new FPVChaseAndTag.Networking.Transport.AssistedConnectionDiagnostics(
                true,
                FPVChaseAndTag.Networking.Transport.ConnectionPath.DirectInternet,
                42,
                100,
                100,
                2_000,
                0,
                0,
                default);
            viewModel.ApplyGroupParticipantLatency("CLIENT-2", diagnostics);
            Equal(false, viewModel.Participants[1].HasLatencySample);
            Equal(true, viewModel.Participants[2].HasLatencySample);
            Equal("42 ms", viewModel.Participants[2].LatencyDisplayText);
        });

        RunOnSta(() =>
        {
            using var scope = new TemporaryDirectory();
            var source = Path.Combine(scope.Path, "avatar.png");
            File.WriteAllBytes(source, Convert.FromBase64String(
                "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mNk+A8AAQUBAScY42YAAAAASUVORK5CYII="));
            var avatar = AvatarImageService.TryCreateNetworkPayload(source);
            Equal(true, avatar is not null);
            using var viewModel = new MainViewModel(persistSettings: false, enableNetwork: false);
            var firstConfiguration = new GroupMatchConfigurationMessage(
                "0123456789abcdef0123456789abcdef",
                "GROUP-MATCH",
                "HOST",
                "HOST",
                [new("HOST", "Host"), new("CLIENT-1", "One", avatar), new("CLIENT-2", "Two", avatar)],
                CaptureRadiusMeters: 1.5f,
                RecaptureProtectionMilliseconds: 0,
                RearmDistanceMeters: 3f,
                InitialCountdownMilliseconds: 0,
                MatchDurationSeconds: 300,
                InitialHunterId: "HOST",
                RequiresRealTelemetry: true);
            viewModel.ApplyGroupConfiguration(firstConfiguration);
            Equal(3, viewModel.Participants.Count);
            Equal(true, viewModel.SettingsEditable);
            Equal(true, viewModel.Participants[1].HasAvatar);
            Equal(true, viewModel.Participants[2].HasAvatar);
            viewModel.ApplyGroupLatencyUpdate(new GroupLatencyUpdateMessage(
                "0123456789abcdef0123456789abcdef",
                1_000,
                [new("HOST", 30), new("CLIENT-1", 20), new("CLIENT-2", 40)]));
            Equal("30 ms", viewModel.Participants[0].LatencyDisplayText);
            Equal("20 ms", viewModel.Participants[1].LatencyDisplayText);
            Equal("40 ms", viewModel.Participants[2].LatencyDisplayText);

            viewModel.ApplyGroupConfiguration(firstConfiguration with
            {
                CaptureRadiusMeters = 2.5f,
                InitialHunterId = "CLIENT-2",
                RematchAutoReturnSeconds = 15,
                GameMode = ChaseAndTagGameMode.Infection,
                InfectionRotationCount = 2,
                EasyHunterEnabled = true,
                EasyHunterMaximumRadiusMeters = 6f,
                EasyHunterRampMilliseconds = 12_000,
                ScoreGapEasyHunterEnabled = true,
                ScoreGapEasyHunterMaximumRadiusMeters = 7f,
                ScoreGapEasyHunterFullAssistGapMilliseconds = 90_000,
                PlayerCaptureRadii =
                [
                    new("HOST", 1.5f),
                    new("CLIENT-1", 2f),
                    new("CLIENT-2", 2.5f),
                ],
            });
            Equal(3, viewModel.Participants.Count);
            Equal(ChaseAndTagGameMode.Infection, viewModel.SelectedGameMode);
            Equal(2, viewModel.InfectionRotationCount);
            Equal(true, viewModel.EasyHunterEnabled);
            Equal(6d, viewModel.EasyHunterMaximumRadius);
            Equal(12, viewModel.EasyHunterRampSeconds);
            Equal(true, viewModel.ScoreGapEasyHunterEnabled);
            Equal(7d, viewModel.ScoreGapEasyHunterMaximumRadius);
            Equal(90, viewModel.ScoreGapEasyHunterFullAssistSeconds);
            Equal(15, viewModel.RematchAutoReturnSeconds);
            Equal(2.5d, viewModel.Participants.Single(value =>
                value.ParticipantId == "CLIENT-2").CaptureRadiusMeters);
            Equal(false, viewModel.Participants.Any(value => value.IsReady));
            Equal("30 ms", viewModel.Participants[0].LatencyDisplayText);
            Equal("20 ms", viewModel.Participants[1].LatencyDisplayText);
            Equal("40 ms", viewModel.Participants[2].LatencyDisplayText);

            var expiry = DateTimeOffset.UtcNow.AddMinutes(10);
            viewModel.SetGroupInvitationSlots([
                new("CLIENT-1", "CODE-1", "https://example.invalid/1", expiry),
                new("CLIENT-2", "CODE-2", "https://example.invalid/2", expiry),
            ]);
            Equal(0, viewModel.SelectedInvitationSlotIndex);
            Equal("CODE-1", viewModel.InvitationCode);
            Equal(true, viewModel.CopyInvitationCommand.CanExecute(null));
            viewModel.SetGroupInvitationSlots([
                new("CLIENT-1", "CODE-1", "https://example.invalid/1", expiry,
                    PrivateMatchGroupInvitationSlotState.Connected),
                new("CLIENT-2", "CODE-2", "https://example.invalid/2", expiry),
            ]);
            Equal(1, viewModel.SelectedInvitationSlotIndex);
            Equal("CODE-2", viewModel.InvitationCode);
            viewModel.SetGroupInvitationSlots([
                new("CLIENT-1", "CODE-1", "https://example.invalid/1", expiry,
                    PrivateMatchGroupInvitationSlotState.Consumed),
                new("CLIENT-2", "CODE-2", "https://example.invalid/2", expiry,
                    PrivateMatchGroupInvitationSlotState.Connected),
            ]);
            Equal("—", viewModel.InvitationCode);
            Equal(false, viewModel.CopyInvitationCommand.CanExecute(null));
        });

        RunOnSta(() =>
        {
            using var viewModel = new MainViewModel(persistSettings: false, enableNetwork: false);
            var configuration = new GroupMatchConfigurationMessage(
                "0123456789abcdef0123456789abcdef",
                "GROUP-MATCH",
                "HOST",
                "HOST",
                [new("HOST", "Host"), new("CLIENT-1", "Friend")],
                CaptureRadiusMeters: 1.5f,
                RecaptureProtectionMilliseconds: 0,
                RearmDistanceMeters: 3f,
                InitialCountdownMilliseconds: 0,
                MatchDurationSeconds: 300,
                InitialHunterId: "HOST",
                RequiresRealTelemetry: true);
            viewModel.ApplyGroupConfiguration(configuration);
            Equal("2/2", viewModel.PlayerCountText);

            viewModel.HandleGroupProgress(0, new PrivateMatchGroupProgress(
                "lobby",
                "group-roster-progress",
                ConnectedPlayers: 1));
            Equal("1/2", viewModel.PlayerCountText);
            Equal(true, viewModel.IsWaitingForSecondPlayer);

            var immutableRosterState = new PrivateMatchStateSnapshot(
                MatchPhase.Ready,
                [
                    new("HOST", "Host", true, PlayerRole.Hunter, TimeSpan.Zero, TimeSpan.Zero, TimeSpan.Zero),
                    new("CLIENT-1", "Friend", true, PlayerRole.Evader, TimeSpan.Zero, TimeSpan.Zero, TimeSpan.Zero),
                ],
                TimeSpan.Zero,
                TimeSpan.Zero,
                TimeSpan.FromMinutes(5),
                CanStart: true,
                LastEvent: null);
            viewModel.HandleGroupProgress(0, new PrivateMatchGroupProgress(
                "match",
                "group-state-updated",
                State: immutableRosterState));
            Equal("1/2", viewModel.PlayerCountText);
            Equal(true, viewModel.IsWaitingForSecondPlayer);
            Equal(false, viewModel.LocalParticipant.IsReady);
            Equal(false, MainViewModel.CanStartWithAuthenticatedGroupRoster(
                authoritativeCanStart: true,
                isHost: true,
                rosterComplete: false));
            Equal(true, MainViewModel.CanStartWithAuthenticatedGroupRoster(
                authoritativeCanStart: true,
                isHost: false,
                rosterComplete: false));
        });

        RunOnSta(() =>
        {
            using var viewModel = new MainViewModel(persistSettings: false, enableNetwork: false);
            var configuration = new GroupMatchConfigurationMessage(
                "0123456789abcdef0123456789abcdef",
                "GROUP-MATCH",
                "HOST",
                "HOST",
                [new("HOST", "Host"), new("CLIENT-1", "Friend")],
                CaptureRadiusMeters: 1.5f,
                RecaptureProtectionMilliseconds: 0,
                RearmDistanceMeters: 3f,
                InitialCountdownMilliseconds: 0,
                MatchDurationSeconds: 300,
                InitialHunterId: "HOST",
                RequiresRealTelemetry: true);
            viewModel.ApplyGroupConfiguration(configuration);
            viewModel.ApplyGroupLatencyUpdate(new GroupLatencyUpdateMessage(
                configuration.SessionId,
                1_000,
                [new("HOST", 20), new("CLIENT-1", 30)]));
            viewModel.HandleGroupProgress(0, new PrivateMatchGroupProgress(
                "match",
                "group-state-updated",
                State: new PrivateMatchStateSnapshot(
                    MatchPhase.Finished,
                    [
                        new("HOST", "Host", false, PlayerRole.Hunter, TimeSpan.Zero,
                            TimeSpan.Zero, TimeSpan.Zero),
                        new("CLIENT-1", "Friend", false, PlayerRole.Hunter, TimeSpan.Zero,
                            TimeSpan.Zero, TimeSpan.Zero),
                    ],
                    TimeSpan.Zero,
                    TimeSpan.Zero,
                    TimeSpan.FromMinutes(5),
                    CanStart: false,
                    LastEvent: null)
                {
                    GameMode = ChaseAndTagGameMode.Infection,
                }));

            viewModel.ClearGroupSessionPresentation();

            Equal("1/2", viewModel.PlayerCountText);
            Equal(true, viewModel.IsWaitingForSecondPlayer);
            Equal(true, viewModel.ShowWaitingParticipantSkeleton);
            Equal(1, viewModel.Participants.Count(participant => !participant.IsPlaceholder));
            Equal(1, viewModel.Participants.Count(participant => participant.IsPlaceholder));
            Equal(true, viewModel.LocalParticipant.IsLocal);
            Equal(false, viewModel.LocalParticipant.IsReady);
            Equal(null, viewModel.LocalParticipant.Role);
            Equal(false, viewModel.LocalParticipant.HasLatencySample);
            Equal(false, viewModel.CanToggleReady);

            viewModel.SetConnectionFailureForPreview(
                "group-participant-disconnected",
                wasConnected: true);

            Equal("1/2", viewModel.PlayerCountText);
            Equal(true, viewModel.IsWaitingForSecondPlayer);
            Equal(true, viewModel.ShowWaitingParticipantSkeleton);
            Equal(false, viewModel.ShowPlayerRoles);
            Equal(LocalizationService.Get("Ready"), viewModel.PrimaryActionText);
            Equal(false, viewModel.CanUsePrimaryAction);
            Equal(LocalizationService.Get("ConnectionFailureClosed"), viewModel.ConnectionSummary);
        });

        for (var players = 2; players <= 8; players++)
        {
            for (var connected = 1; connected <= players; connected++)
            {
                Equal(connected, MainViewModel.NormalizeGroupConnectedPlayers(connected, players));
            }
        }
        Equal(1, MainViewModel.NormalizeGroupConnectedPlayers(-1, 8));
        Equal(8, MainViewModel.NormalizeGroupConnectedPlayers(99, 8));

        using var scope = new TemporaryDirectory();
        var settingsPath = Path.Combine(scope.Path, "group-settings.json");
        LocalSettings.SaveToPath(settingsPath, new LocalSettings(
            MaximumPlayers: 99,
            GameMode: "hostile",
            EasyHunterMaximumRadiusMeters: double.NaN,
            EasyHunterRampSeconds: 0,
            ScoreGapEasyHunterMaximumRadiusMeters: double.NaN,
            ScoreGapEasyHunterFullAssistSeconds: 0,
            ParticipantCaptureRadiiMeters: [double.NaN, -1, 30, 2, 3, 4, 5, 6, 7]));
        var normalized = LocalSettings.LoadFromPath(settingsPath);
        Equal(8, normalized.MaximumPlayers);
        Equal("Classic", normalized.GameMode);
        Equal(4d, normalized.EasyHunterMaximumRadiusMeters);
        Equal(1, normalized.EasyHunterRampSeconds);
        Equal(4d, normalized.ScoreGapEasyHunterMaximumRadiusMeters);
        Equal(1, normalized.ScoreGapEasyHunterFullAssistSeconds);
        Equal(8, normalized.ParticipantCaptureRadiiMeters?.Count ?? 0);
        Equal(1.5d, normalized.ParticipantCaptureRadiiMeters![0]);
        Equal(0.1d, normalized.ParticipantCaptureRadiiMeters[1]);
        Equal(25d, normalized.ParticipantCaptureRadiiMeters[2]);
    }

    static void GroupPresentationExpiresAndProgressCoalesces()
    {
        Equal(0d, OverlayViewModel.CalculateDirectionIndicatorLeft(-180d, 18d));
        Equal(
            OverlayViewModel.DirectionBarCanvasWidthDip - 34d,
            OverlayViewModel.CalculateDirectionIndicatorLeft(180d, 34d));
        var centeredLeft = OverlayViewModel.CalculateDirectionIndicatorLeft(0d, 34d);
        Equal((OverlayViewModel.DirectionBarCanvasWidthDip - 34d) / 2d, centeredLeft);
        Equal(true, centeredLeft >= 0d);
        Equal(true, centeredLeft + 34d <= OverlayViewModel.DirectionBarCanvasWidthDip);
        Equal(44d, GroupDirectionIndicatorProjector.MaximumDiameterDip + 10d);
        Equal(true, MainViewModel.ShouldShowDirectionTarget(
            ChaseAndTagGameMode.Classic,
            PlayerRole.Hunter,
            PlayerRole.Hunter));
        Equal(false, MainViewModel.ShouldShowDirectionTarget(
            ChaseAndTagGameMode.Infection,
            PlayerRole.Hunter,
            PlayerRole.Hunter));
        Equal(true, MainViewModel.ShouldShowDirectionTarget(
            ChaseAndTagGameMode.Infection,
            PlayerRole.Hunter,
            PlayerRole.Evader));
        Equal(false, MainViewModel.ShouldShowDirectionTarget(
            ChaseAndTagGameMode.Infection,
            PlayerRole.Evader,
            PlayerRole.Evader));
        Equal(true, MainViewModel.ShouldShowDirectionTarget(
            ChaseAndTagGameMode.Infection,
            PlayerRole.Evader,
            PlayerRole.Hunter));
        var clock = new AppManualClock();
        using var overlay = new OverlayViewModel(clock, enableTimer: false, value => value);
        overlay.ApplyDirectionIndicators([
            new GroupDirectionIndicatorProjection("CLIENT-1", 20, 8, 24, "#FF5263"),
        ]);
        Equal(true, overlay.HasDirectionIndicators);
        Equal(1, overlay.DirectionIndicators.Count);
        clock.Advance(TimeSpan.FromMilliseconds(749));
        overlay.AdvanceTimedStatesForTest();
        Equal(true, overlay.HasDirectionIndicators);
        clock.Advance(TimeSpan.FromMilliseconds(1));
        overlay.AdvanceTimedStatesForTest();
        Equal(false, overlay.HasDirectionIndicators);
        Equal(0, overlay.DirectionIndicators.Count);

        const string directionSessionId = "0123456789abcdef0123456789abcdef";
        var directionState = new PrivateMatchStateSnapshot(
            MatchPhase.Running,
            [
                new("HOST", "Host", true, PlayerRole.Hunter, TimeSpan.Zero,
                    TimeSpan.Zero, TimeSpan.Zero),
                new("CLIENT-1", "Friend", true, PlayerRole.Evader, TimeSpan.Zero,
                    TimeSpan.Zero, TimeSpan.Zero),
            ],
            TimeSpan.Zero,
            TimeSpan.Zero,
            TimeSpan.FromMinutes(5),
            CanStart: false,
            LastEvent: null)
        {
            GameMode = ChaseAndTagGameMode.Infection,
        };
        var directionTelemetry = new Dictionary<string, GroupTelemetryUpdateMessage>(StringComparer.Ordinal)
        {
            ["HOST"] = GroupTelemetry("HOST", 1_000_000, 0, 0, yawDegrees: 0) with
            {
                SessionId = directionSessionId,
                SessionEpoch = 1_793_701_586,
            },
            ["CLIENT-1"] = GroupTelemetry("CLIENT-1", 990_000, 10, 0) with
            {
                SessionId = directionSessionId,
                SessionEpoch = 1_791_968_386,
            },
        };
        var crossPcDirections = MainViewModel.BuildGroupDirectionIndicators(
            directionState,
            "HOST",
            directionTelemetry);
        Equal(1, crossPcDirections.Count);
        Equal("CLIENT-1", crossPcDirections[0].ParticipantId);
        Equal(10d, crossPcDirections[0].DistanceMeters);
        Equal(0, MainViewModel.BuildGroupDirectionIndicators(
            directionState with { Phase = MatchPhase.Finished },
            "HOST",
            directionTelemetry).Count);

        var telemetry = new GroupTelemetryUpdateMessage(
            "0123456789abcdef0123456789abcdef",
            "CLIENT-1",
            1,
            1_000,
            1,
            2,
            3,
            true,
            "map",
            1,
            PositionBoundary.None,
            true,
            0,
            0,
            0);
        Equal(true, MainViewModel.CanCoalesceGroupSessionProgress(
            new PrivateMatchGroupProgress("telemetry", "remote-telemetry-updated", RemoteTelemetry: telemetry),
            new PrivateMatchGroupProgress(
                "telemetry",
                "remote-telemetry-updated",
                RemoteTelemetry: telemetry with { Sequence = 2 })));
        Equal(false, MainViewModel.CanCoalesceGroupSessionProgress(
            new PrivateMatchGroupProgress("telemetry", "remote-telemetry-updated", RemoteTelemetry: telemetry),
            new PrivateMatchGroupProgress(
                "telemetry",
                "remote-telemetry-updated",
                RemoteTelemetry: telemetry with { ParticipantId = "CLIENT-2" })));

        var latency = new GroupLatencyUpdateMessage(
            "0123456789abcdef0123456789abcdef",
            1_000,
            [new("HOST", 20), new("CLIENT-1", 20)]);
        Equal(true, MainViewModel.CanCoalesceGroupSessionProgress(
            new PrivateMatchGroupProgress("connection", "group-latency-updated", Latency: latency),
            new PrivateMatchGroupProgress(
                "connection",
                "group-latency-updated",
                Latency: latency with { HostTimestampMicroseconds = 2_000 })));

        var state = new PrivateMatchStateSnapshot(
            MatchPhase.Running,
            [],
            TimeSpan.Zero,
            TimeSpan.Zero,
            TimeSpan.FromMinutes(5),
            false,
            new AuthoritativeEvent("event-1", 1, GameEventKind.Capture, "HOST", "CLIENT-1"));
        Equal(true, MainViewModel.CanCoalesceGroupSessionProgress(
            new PrivateMatchGroupProgress("match", "group-state-updated", State: state),
            new PrivateMatchGroupProgress(
                "match",
                "group-state-updated",
                State: state with { StateVersion = 2 })));
        Equal(false, MainViewModel.CanCoalesceGroupSessionProgress(
            new PrivateMatchGroupProgress("match", "group-state-updated", State: state),
            new PrivateMatchGroupProgress(
                "match",
                "group-state-updated",
                State: state with
                {
                    StateVersion = 2,
                    LastEvent = state.LastEvent! with { EventId = "event-2", StateVersion = 2 },
                })));
    }
}
