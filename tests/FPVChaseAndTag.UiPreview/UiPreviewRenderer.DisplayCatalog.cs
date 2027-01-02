using System.Globalization;
using System.IO;
using System.Numerics;
using System.Reflection;
using System.Security.Cryptography;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using FPVChaseAndTag.App.ViewModels;
using FPVChaseAndTag.Core.Gameplay;
using FPVChaseAndTag.Integration;
using FPVChaseAndTag.Networking.Protocol;
using FPVChaseAndTag.Telemetry;
using FPVChaseAndTag.Updates;

namespace FPVChaseAndTag.App.Services;

internal static partial class UiPreviewRenderer
{
    private static readonly string[] CatalogNames =
    [
        ParticipantViewModel.SlotName(0),
        "Li",
        "Pilot-With-A-Name-That-Tests-Ellipsis",
        "Nova",
        "VeryLongPilotName_NoSpaces_1234567890",
        "Rotor",
        "Z",
        "Omega FPV Endurance Team",
    ];

    private static readonly string[] CatalogDroneNames =
    [
        "Air 75 II Racing",
        "Tiny Whoop",
        "Ultra-Long Custom Drone Profile Name That Must Ellipsize",
        "Racing Quad",
        "Cinematic Long Range",
        "Micro Racer",
        "Prototype X8",
        "Stock drone",
    ];

    public static async Task<bool> RenderDisplayCatalogAsync(string outputDirectory)
    {
        try
        {
            var directory = Path.GetFullPath(outputDirectory);
            Directory.CreateDirectory(directory);
            if (Directory.EnumerateFiles(directory, "*.png", SearchOption.TopDirectoryOnly).Any())
            {
                return false;
            }

            foreach (var count in new[] { 2, 3, 4, 6, 8 })
            {
                await RenderRosterAsync(directory, count, MatchPhase.Lobby, scrollToBottom: false);
                if (count >= 6)
                {
                    await RenderRosterAsync(directory, count, MatchPhase.Lobby, scrollToBottom: true);
                }
            }

            await RenderRosterAsync(directory, 8, MatchPhase.Running, scrollToBottom: false);
            await RenderRosterAsync(directory, 8, MatchPhase.Running, scrollToBottom: true);
            await RenderClipboardStatesAsync(directory);

            foreach (var count in new[] { 2, 3, 4, 6, 8 })
            {
                var state = CreateCatalogState(count, MatchPhase.Running, OverlayMatchOutcome.Victory);
                var participants = CreateCatalogParticipants(count);
                await RenderCatalogOverlayAsync(
                    Path.Combine(directory, $"hud-running-{count:00}-players.png"),
                    state,
                    participants,
                    CreateDirectionIndicators(count),
                    width: 1600,
                    height: 900);
            }

            var compactState = CreateCatalogState(8, MatchPhase.Running, OverlayMatchOutcome.Victory);
            await RenderCatalogOverlayAsync(
                Path.Combine(directory, "hud-running-08-players-1280x720.png"),
                compactState,
                CreateCatalogParticipants(8),
                CreateDirectionIndicators(8),
                width: 1280,
                height: 720);

            await RenderDirectionStressAsync(directory);
            await RenderCountdownSequenceAsync(directory);
            await RenderEndingSequenceAsync(directory);
            await RenderTelemetryStressAsync(directory);
            await RenderAvailableUpdateStatesAsync(directory);
            return true;
        }
        catch (Exception exception)
        {
            try
            {
                var directory = Path.GetFullPath(outputDirectory);
                Directory.CreateDirectory(directory);
                File.WriteAllText(
                    Path.Combine(directory, "catalog-error.txt"),
                    $"{exception.GetType().Name}: {exception.Message.Replace(Environment.NewLine, " ", StringComparison.Ordinal)}");
            }
            catch (Exception writeException) when (writeException is IOException or UnauthorizedAccessException)
            {
            }
            return false;
        }
    }

    private static async Task RenderRosterAsync(
        string directory,
        int count,
        MatchPhase phase,
        bool scrollToBottom)
    {
        using var window = new MainWindow(persistSettings: false, enforceTelemetrySetup: false);
        var viewModel = (MainViewModel)window.DataContext;
        viewModel.SetParticipantRosterForPreview(
            CreateCatalogState(count, phase, OverlayMatchOutcome.Victory).Players,
            count,
            phase);
        ApplyCatalogParticipantMedia(viewModel.Participants);
        window.Show();
        await window.Dispatcher.InvokeAsync(static () => { }, DispatcherPriority.ApplicationIdle);
        if (scrollToBottom)
        {
            window.ScrollParticipantsToBottomForPreview();
        }
        else
        {
            window.ScrollParticipantsToTopForPreview();
        }
        await window.Dispatcher.InvokeAsync(static () => { }, DispatcherPriority.ApplicationIdle);
        var phaseName = phase == MatchPhase.Running ? "running" : "lobby";
        var scrollName = count >= 6 ? (scrollToBottom ? "bottom" : "top") : "full";
        RenderElement(
            (FrameworkElement)window.Content,
            Path.Combine(directory, $"roster-{count:00}-{phaseName}-{scrollName}.png"));
        window.Close();
    }

    private static async Task RenderClipboardStatesAsync(string directory)
    {
        using (var copyWindow = new MainWindow(persistSettings: false, enforceTelemetrySetup: false))
        {
            var viewModel = (MainViewModel)copyWindow.DataContext;
            viewModel.SetConnectedSessionForPreview();
            viewModel.SetClipboardFeedbackForPreview(ClipboardFeedbackKind.Copied);
            copyWindow.Show();
            await copyWindow.Dispatcher.InvokeAsync(static () => { }, DispatcherPriority.ApplicationIdle);
            RenderElement(
                (FrameworkElement)copyWindow.Content,
                Path.Combine(directory, "clipboard-copy-confirmed.png"));
            copyWindow.Close();
        }

        using var pasteWindow = new MainWindow(persistSettings: false, enforceTelemetrySetup: false);
        var pasteViewModel = (MainViewModel)pasteWindow.DataContext;
        pasteViewModel.SelectJoinCommand.Execute(null);
        pasteViewModel.InvitationInput = "7K4M-2Q9D";
        pasteViewModel.SetClipboardFeedbackForPreview(ClipboardFeedbackKind.Pasted);
        pasteWindow.Show();
        await pasteWindow.Dispatcher.InvokeAsync(static () => { }, DispatcherPriority.ApplicationIdle);
        RenderElement(
            (FrameworkElement)pasteWindow.Content,
            Path.Combine(directory, "clipboard-paste-confirmed.png"));
        pasteWindow.Close();
    }

    private static async Task RenderDirectionStressAsync(string directory)
    {
        foreach (var count in new[] { 2, 4, 6, 8 })
        {
            await RenderCatalogOverlayAsync(
                Path.Combine(directory, $"direction-bar-{count:00}-players.png"),
                CreateCatalogState(count, MatchPhase.Running, OverlayMatchOutcome.Victory),
                CreateCatalogParticipants(count),
                CreateDirectionIndicators(count),
                width: 1600,
                height: 900);
        }

        var clustered = CreateProjectedDirectionIndicators(
        [
            (-8d, 3.2d, PlayerRole.Hunter),
            (-4d, 7.8d, PlayerRole.Evader),
            (0d, 14.3d, PlayerRole.Evader),
            (2d, 27.1d, PlayerRole.Hunter),
            (5d, 49.4d, PlayerRole.Evader),
            (8d, 78.9d, PlayerRole.Evader),
            (11d, 99.9d, PlayerRole.Hunter),
        ]);
        await RenderCatalogOverlayAsync(
            Path.Combine(directory, "direction-bar-08-players-clustered.png"),
            CreateCatalogState(8, MatchPhase.Running, OverlayMatchOutcome.Victory),
            CreateCatalogParticipants(8),
            clustered,
            width: 1600,
            height: 900);
    }

    private static async Task RenderCountdownSequenceAsync(string directory)
    {
        var participants = CreateCatalogParticipants(8);
        foreach (var (label, seconds) in new[] { ("3", 2.9d), ("2", 1.9d), ("1", 0.9d) })
        {
            var countdown = CreateCatalogState(8, MatchPhase.Countdown, OverlayMatchOutcome.Victory) with
            {
                CountdownRemaining = TimeSpan.FromSeconds(seconds),
            };
            await RenderCatalogOverlayAsync(
                Path.Combine(directory, $"countdown-{label}-08-players.png"),
                countdown,
                participants,
                directions: null,
                width: 1600,
                height: 900);
        }

        await RenderCatalogOverlayAsync(
            Path.Combine(directory, "countdown-go-08-players.png"),
            CreateCatalogState(8, MatchPhase.Running, OverlayMatchOutcome.Victory),
            participants,
            directions: null,
            width: 1600,
            height: 900,
            showGoTransition: true);
    }

    private static async Task RenderEndingSequenceAsync(string directory)
    {
        var cases = new[]
        {
            (Count: 2, Outcome: OverlayMatchOutcome.Victory, Name: "victory"),
            (Count: 3, Outcome: OverlayMatchOutcome.Defeat, Name: "defeat"),
            (Count: 4, Outcome: OverlayMatchOutcome.Draw, Name: "draw"),
            (Count: 6, Outcome: OverlayMatchOutcome.Victory, Name: "victory"),
            (Count: 8, Outcome: OverlayMatchOutcome.Defeat, Name: "defeat"),
            (Count: 8, Outcome: OverlayMatchOutcome.Draw, Name: "draw"),
        };
        foreach (var item in cases)
        {
            var finished = CreateCatalogState(item.Count, MatchPhase.Finished, item.Outcome);
            await RenderCatalogOverlayAsync(
                Path.Combine(directory, $"ending-{item.Name}-{item.Count:00}-players.png"),
                finished,
                CreateCatalogParticipants(item.Count),
                directions: null,
                width: 1600,
                height: 900,
                followUpState: CreateCatalogRematchLobby(finished));
        }

        var maxVictory = CreateCatalogState(8, MatchPhase.Finished, OverlayMatchOutcome.Victory);
        var maxLobby = CreateCatalogRematchLobby(maxVictory);
        await RenderCatalogOverlayAsync(
            Path.Combine(directory, "ending-victory-08-players-rematch-ready.png"),
            maxVictory,
            CreateCatalogParticipants(8),
            directions: null,
            width: 1600,
            height: 900,
            followUpState: maxLobby,
            localReady: true);
        await RenderCatalogOverlayAsync(
            Path.Combine(directory, "ending-victory-08-players-auto-return-50.png"),
            maxVictory,
            CreateCatalogParticipants(8),
            directions: null,
            width: 1600,
            height: 900,
            followUpState: maxLobby,
            autoReturnElapsed: TimeSpan.FromSeconds(5));
    }

    private static async Task RenderTelemetryStressAsync(string directory)
    {
        var actors = new TelemetryActorSet(
            CreateActor(1, 12, 5, 2, -12),
            CreateActor(2, -45, 18, 7, 24),
            CreateActor(3, 82, -33, 15, 79),
            CreateActor(4, 104, 92, 21, -145),
            CreateActor(5, -150, -120, 34, 170),
            CreateActor(6, 4, -260, 48, -88),
            CreateActor(7, 999, 640, 72, 12));
        const TelemetryState state = TelemetryState.PositionValid |
            TelemetryState.VelocityValid |
            TelemetryState.MapKnown |
            TelemetryState.InFlightWorld |
            TelemetryState.OrientationValid |
            TelemetryState.DroneIdentityKnown |
            TelemetryState.RemoteActorsObserved;
        var previous = new TelemetryFrame(
            2, 41, state, 9, 3, 9_500_000,
            new Vector3(11_900f, -4_100f, 2_300f),
            new Vector3(2_800f, 600f, -100f),
            "Abandoned_Factory_Night_Extended_Name",
            new Vector3(-4.2f, 126.8f, 7.1f),
            "catalog-drone",
            "Ultra-Long Custom Drone Profile Name That Must Ellipsize",
            4,
            actors);
        var current = previous with
        {
            Sequence = 42,
            SourceTimestampMicroseconds = 10_000_000,
            PositionCentimeters = new Vector3(13_300f, -3_800f, 2_250f),
        };
        var droneBytes = CreateCatalogDronePng(0);
        var droneImage = DecodeImage(droneBytes);
        using var window = new TelemetryWindow(
            requiredSetup: false,
            displayNameOverride: "Pilot-With-A-Name-That-Tests-Ellipsis",
            previewMode: true);
        window.SetLiveDataForPreview(previous, current, droneImage);
        window.Show();
        await window.Dispatcher.InvokeAsync(static () => { }, DispatcherPriority.ApplicationIdle);
        window.ScrollLiveDataToTopForPreview();
        await window.Dispatcher.InvokeAsync(static () => { }, DispatcherPriority.ApplicationIdle);
        RenderElement(
            (FrameworkElement)window.Content,
            Path.Combine(directory, "telemetry-live-07-remote-drones-top.png"));
        window.ScrollLiveDataToBottomForPreview();
        await window.Dispatcher.InvokeAsync(static () => { }, DispatcherPriority.ApplicationIdle);
        RenderElement(
            (FrameworkElement)window.Content,
            Path.Combine(directory, "telemetry-live-07-remote-drones-bottom.png"));
        window.Close();
    }

    private static async Task RenderAvailableUpdateStatesAsync(string directory)
    {
        var service = new ApplicationUpdateService();
        var targetVersion = new ApplicationVersion(
            service.CurrentVersion.Major,
            service.CurrentVersion.Minor,
            checked(service.CurrentVersion.Patch + 1));
        var targetTag = $"v{targetVersion}";
        var normalRelease = new ApplicationReleaseInfo(
            targetVersion,
            targetTag,
            "Automatic profiles and fairer chases",
            "Automatic selected-drone profiles.",
            new Uri($"https://example.invalid/releases/{targetTag}"),
            new Uri("https://example.invalid/downloads/FPVChaseAndTag.zip"),
            "FPVChaseAndTag-Windows-x64.zip",
            42_000_000,
            new string('A', 64),
            ReleaseNotes: new ApplicationReleaseNotes(
            [
                "Reworks the update prompt into a flat, readable release summary with a standard caption close button.",
                "Updates selected-drone thumbnails automatically and reuses the bounded local cache after restart.",
                "Adds an independent score-gap Easy Hunter mode with a configurable two-minute full-assistance point.",
            ],
            [
                "Deterministic validation covers release parsing, cache coordination, protocol bounds and authoritative capture radii.",
                "Real Uncrashed, two-PC, Internet and physical-update behavior remains unvalidated by this synthetic preview.",
            ]));

        var longRelease = normalRelease with
        {
            Title = "Automatic selected-drone profiles, structured releases and score-gap assistance",
            ReleaseNotes = new ApplicationReleaseNotes(
            [
                .. normalRelease.ReleaseNotes!.Changes,
                "Keeps the existing time-in-role assistance independent and combines the two calculated radii by maximum rather than addition.",
                "Rejects a captured image if the telemetry session, profile generation or canonical drone asset changes while capture is in progress.",
                "Keeps remote thumbnails in memory for the authenticated session and excludes every thumbnail from rendezvous signaling.",
                "Requires a descriptive publication title and generates the visible release contract from the exact changelog version section.",
                "Preserves the existing compact one-line pending-update record while the pre-install prompt displays structured multiline notes.",
            ],
            [
                .. normalRelease.ReleaseNotes.CurrentStatus,
                "The synthetic long-note state verifies that content scrolls without increasing the fixed update-window height.",
                "No game process is started and no update package is downloaded or installed by this preview.",
            ]),
        };

        await RenderAvailableUpdateWindowAsync(
            Path.Combine(directory, "application-update-available.png"),
            service,
            normalRelease,
            static _ => { });

        await RenderAvailableUpdateWindowAsync(
            Path.Combine(directory, "application-update-available-long-notes.png"),
            service,
            longRelease,
            static _ => { });
        await RenderAvailableUpdateWindowAsync(
            Path.Combine(directory, "application-update-downloading-50.png"),
            service,
            normalRelease,
            static window => window.SetDownloadingForPreview(50d));
        await RenderAvailableUpdateWindowAsync(
            Path.Combine(directory, "application-update-match-active.png"),
            service,
            normalRelease,
            static window => window.SetMatchActiveForPreview());
        await RenderAvailableUpdateWindowAsync(
            Path.Combine(directory, "application-update-available-dpi-125.png"),
            service,
            normalRelease,
            static _ => { },
            120d);
        await RenderAvailableUpdateWindowAsync(
            Path.Combine(directory, "application-update-available-dpi-150.png"),
            service,
            normalRelease,
            static _ => { },
            144d);
        await VerifyUpdateCloseAlignmentAsync(directory, service, normalRelease);
    }

    private static async Task RenderAvailableUpdateWindowAsync(
        string path,
        ApplicationUpdateService service,
        ApplicationReleaseInfo release,
        Action<ApplicationUpdateWindow> configure,
        double dpi = 96d)
    {
        using var window = new ApplicationUpdateWindow(
            service,
            release,
            static () => false,
            previewMode: true);
        configure(window);
        window.Show();
        await window.Dispatcher.InvokeAsync(static () => { }, DispatcherPriority.ApplicationIdle);
        RenderElement((FrameworkElement)window.Content, path, dpi);
        window.Close();
    }

    private static async Task VerifyUpdateCloseAlignmentAsync(
        string directory,
        ApplicationUpdateService service,
        ApplicationReleaseInfo release)
    {
        var lines = new List<string>();
        foreach (var dpi in new[] { 96d, 120d, 144d })
        {
            using var main = new MainWindow(persistSettings: false, enforceTelemetrySetup: false);
            using var update = new ApplicationUpdateWindow(
                service,
                release,
                static () => false,
                previewMode: true);
            main.Show();
            update.Show();
            await main.Dispatcher.InvokeAsync(static () => { }, DispatcherPriority.ApplicationIdle);

            var mainContent = (FrameworkElement)main.Content;
            var updateContent = (FrameworkElement)update.Content;
            var mainOrigin = main.MainCloseCaptionButton.TranslatePoint(new Point(0, 0), mainContent);
            var updateOrigin = update.UpdateCloseCaptionButton.TranslatePoint(new Point(0, 0), updateContent);
            var scale = dpi / 96d;
            var mainTop = (int)Math.Round(mainOrigin.Y * scale, MidpointRounding.AwayFromZero);
            var updateTop = (int)Math.Round(updateOrigin.Y * scale, MidpointRounding.AwayFromZero);
            var mainRight = (int)Math.Round(
                (mainContent.ActualWidth - mainOrigin.X - main.MainCloseCaptionButton.ActualWidth) * scale,
                MidpointRounding.AwayFromZero);
            var updateRight = (int)Math.Round(
                (updateContent.ActualWidth - updateOrigin.X - update.UpdateCloseCaptionButton.ActualWidth) * scale,
                MidpointRounding.AwayFromZero);
            var topDelta = Math.Abs(mainTop - updateTop);
            var rightDelta = Math.Abs(mainRight - updateRight);
            if (topDelta > 1 || rightDelta > 1)
            {
                throw new InvalidOperationException(
                    $"Update close alignment exceeded one physical pixel at {dpi / 96d:P0}: top={topDelta}, right={rightDelta}.");
            }
            lines.Add(FormattableString.Invariant(
                $"dpi={dpi:0}; main-top={mainTop}; update-top={updateTop}; top-delta={topDelta}; main-right={mainRight}; update-right={updateRight}; right-delta={rightDelta}; result=passed"));
            update.Close();
            main.Close();
        }
        File.WriteAllLines(
            Path.Combine(directory, "application-update-close-alignment.txt"),
            lines,
            new System.Text.UTF8Encoding(false));
    }

    private static async Task RenderCatalogOverlayAsync(
        string path,
        PrivateMatchStateSnapshot state,
        IReadOnlyList<ParticipantViewModel> participants,
        IReadOnlyList<GroupDirectionIndicatorProjection>? directions,
        double width,
        double height,
        PrivateMatchStateSnapshot? followUpState = null,
        bool localReady = false,
        TimeSpan autoReturnElapsed = default,
        bool showGoTransition = false)
    {
        var clock = new PreviewMonotonicClock();
        using var viewModel = new OverlayViewModel(clock, enableTimer: false) { SuppressAnimations = true };
        if (state.Phase == MatchPhase.Finished)
        {
            viewModel.Apply(state with
            {
                Phase = MatchPhase.Running,
                MatchRemaining = TimeSpan.FromMinutes(1),
            }, isHost: true, participants);
        }
        if (showGoTransition)
        {
            viewModel.Apply(state with
            {
                Phase = MatchPhase.Countdown,
                CountdownRemaining = TimeSpan.FromMilliseconds(100),
            }, isHost: true, participants);
        }
        viewModel.Apply(state, isHost: true, participants);
        if (followUpState is not null)
        {
            viewModel.Apply(followUpState, isHost: true, participants);
        }
        if (localReady)
        {
            viewModel.SetLocalReadyIntent(true);
        }
        if (autoReturnElapsed > TimeSpan.Zero)
        {
            clock.Advance(autoReturnElapsed);
            viewModel.AdvanceTimedStatesForTest();
        }
        if (directions is not null)
        {
            viewModel.ApplyDirectionIndicators(directions);
        }

        var window = new OverlayWindow { DataContext = viewModel };
        window.ConfigurePreview(width, height);
        window.ConfigurePreviewLayout(OverlayLayout.Default);
        if (viewModel.IsVictory)
        {
            window.ConfigureVictoryPreview(5d);
        }
        window.Show();
        await window.Dispatcher.InvokeAsync(static () => { }, DispatcherPriority.ApplicationIdle);
        RenderElement((FrameworkElement)window.Content, path);
        window.Close();
    }

    private static PrivateMatchStateSnapshot CreateCatalogState(
        int count,
        MatchPhase phase,
        OverlayMatchOutcome outcome)
    {
        count = Math.Clamp(count, 2, 8);
        var totals = Enumerable.Range(0, count)
            .Select(index => outcome switch
            {
                OverlayMatchOutcome.Draw => index < 2 ? 94 : Math.Max(12, 82 - (index * 6)),
                OverlayMatchOutcome.Defeat => index == 0 ? 61 : 148 - (index * 6),
                _ => index == 0 ? 184 : 118 - (index * 8),
            })
            .ToArray();
        var players = Enumerable.Range(0, count).Select(index =>
        {
            var total = Math.Max(8, totals[index]);
            var id = index == 0 ? PrivateMatchOptions.HostParticipantId : $"CLIENT-{index}";
            return new PrivateMatchPlayerSnapshot(
                id,
                CatalogNames[index],
                IsReady: index % 3 != 1,
                Role: index % 3 == 1 ? PlayerRole.Hunter : PlayerRole.Evader,
                CurrentEscape: index == 0 ? TimeSpan.FromSeconds(37.4d) : TimeSpan.Zero,
                BestEscape: TimeSpan.FromSeconds(Math.Max(5, total - 12)),
                TotalEscape: TimeSpan.FromSeconds(total))
            {
                LastCompletedEscape = TimeSpan.FromSeconds(Math.Max(4, total - 15)),
            };
        }).ToArray();
        return new PrivateMatchStateSnapshot(
            phase,
            players,
            phase == MatchPhase.Countdown ? TimeSpan.FromSeconds(3) : TimeSpan.Zero,
            TimeSpan.FromMinutes(3.5d),
            phase == MatchPhase.Finished ? TimeSpan.Zero : TimeSpan.FromMinutes(1.5d),
            CanStart: phase == MatchPhase.Ready,
            LastEvent: null);
    }

    private static PrivateMatchStateSnapshot CreateCatalogRematchLobby(PrivateMatchStateSnapshot finished) => finished with
    {
        Phase = MatchPhase.Lobby,
        CountdownRemaining = TimeSpan.Zero,
        RunningElapsed = TimeSpan.Zero,
        MatchRemaining = TimeSpan.FromMinutes(5),
        CanStart = false,
        LastEvent = null,
        Players = finished.Players.Select((player, index) => player with
        {
            IsReady = index is 1 or 3 or 5,
            Role = PlayerRole.Evader,
            CurrentEscape = TimeSpan.Zero,
            BestEscape = TimeSpan.Zero,
            TotalEscape = TimeSpan.Zero,
            LastCompletedEscape = TimeSpan.Zero,
        }).ToArray(),
    };

    private static List<ParticipantViewModel> CreateCatalogParticipants(int count)
    {
        var result = new List<ParticipantViewModel>(count);
        for (var index = 0; index < count; index++)
        {
            var participant = new ParticipantViewModel(
                CatalogNames[index],
                isLocal: index == 0,
                isHost: index == 0,
                isReady: index % 3 != 1,
                participantId: index == 0 ? PrivateMatchOptions.HostParticipantId : $"CLIENT-{index}",
                avatarBase64: CreateCatalogAvatarPayload(index));
            participant.Role = index % 3 == 1 ? PlayerRole.Hunter : PlayerRole.Evader;
            result.Add(participant);
        }
        ApplyCatalogParticipantMedia(result);
        return result;
    }

    private static void ApplyCatalogParticipantMedia(IReadOnlyList<ParticipantViewModel> participants)
    {
        for (var index = 0; index < participants.Count; index++)
        {
            participants[index].ApplyAvatar(CreateCatalogAvatarPayload(index));
            var png = CreateCatalogDronePng(index);
            participants[index].ApplyDroneProfile(
                $"catalog-drone-{index + 1}",
                CatalogDroneNames[index],
                profileGeneration: 1,
                png,
                Convert.ToHexString(SHA256.HashData(png)));
            var latency = index switch
            {
                0 => new ParticipantLatencyPresentation(0, LatencyQuality.Excellent),
                1 => new ParticipantLatencyPresentation(24, LatencyQuality.Excellent),
                2 => new ParticipantLatencyPresentation(68, LatencyQuality.Good),
                3 => new ParticipantLatencyPresentation(134, LatencyQuality.Fair),
                4 => new ParticipantLatencyPresentation(242, LatencyQuality.Poor),
                5 => new ParticipantLatencyPresentation(680, LatencyQuality.Critical),
                6 => new ParticipantLatencyPresentation(1_200, LatencyQuality.Critical),
                _ => ParticipantLatencyPresentation.Unknown,
            };
            participants[index].ApplyLatency(latency);
        }
    }

    private static GroupDirectionIndicatorProjection[] CreateDirectionIndicators(int count)
    {
        var bearings = count switch
        {
            // A single remote pilot directly in the local crosshair. This is
            // the visual regression state for the Uncrashed HUD heading
            // body-forward convention.
            2 => new[] { 0d },
            3 => new[] { -92d, 74d },
            4 => new[] { -176d, -8d, 166d },
            6 => new[] { -166d, -78d, -12d, 49d, 172d },
            _ => new[] { -180d, -122d, -61d, -3d, 57d, 121d, 180d },
        };
        return CreateProjectedDirectionIndicators(bearings
            .Select((bearing, index) => (
                BearingDegrees: bearing,
                DistanceMeters: 4d + (index * 14.5d),
                Role: index % 3 == 0 ? PlayerRole.Hunter : PlayerRole.Evader))
            .ToArray());
    }

    private static GroupDirectionIndicatorProjection[] CreateProjectedDirectionIndicators(
        (double BearingDegrees, double DistanceMeters, PlayerRole Role)[] definitions)
    {
        const long hostNowMicroseconds = 1_000_000;
        const uint localCatalogSessionEpoch = 10_001;
        const uint remoteCatalogSessionEpochBase = 20_001;
        const string sessionId = "0123456789abcdef0123456789abcdef";
        const string mapId = "catalog-map";
        var local = new GroupTelemetryUpdateMessage(
            sessionId,
            PrivateMatchOptions.HostParticipantId,
            Sequence: 1,
            HostTimestampMicroseconds: hostNowMicroseconds,
            X: 0,
            Y: 0,
            Z: 0,
            IsValid: true,
            MapId: mapId,
            SessionEpoch: localCatalogSessionEpoch,
            Boundary: PositionBoundary.None,
            OrientationValid: true,
            PitchDegrees: 0,
            YawDegrees: 0,
            RollDegrees: 0);
        var projections = new List<GroupDirectionIndicatorProjection>(definitions.Length);
        for (var index = 0; index < definitions.Length; index++)
        {
            var definition = definitions[index];
            // Build world coordinates from the same Uncrashed body-forward
            // convention as production: desired relative bearing plus the
            // HUD's local forward heading.
            var worldBearingDegrees = definition.BearingDegrees +
                GroupDirectionIndicatorProjector.UncrashedBodyForwardYawOffsetDegrees;
            var radians = worldBearingDegrees * (Math.PI / 180d);
            var remote = new GroupTelemetryUpdateMessage(
                sessionId,
                $"CLIENT-{index + 1}",
                Sequence: 1,
                HostTimestampMicroseconds: hostNowMicroseconds - ((index + 1) * 10_000),
                X: (float)(Math.Cos(radians) * definition.DistanceMeters),
                Y: (float)(Math.Sin(radians) * definition.DistanceMeters),
                Z: 0,
                IsValid: true,
                MapId: mapId,
                SessionEpoch: checked(remoteCatalogSessionEpochBase + (uint)index),
                Boundary: PositionBoundary.None,
                OrientationValid: false);
            if (!GroupDirectionIndicatorProjector.TryProjectAuthenticatedDirect(
                    local,
                    remote,
                    definition.Role,
                    hostNowMicroseconds,
                    out var projection))
            {
                throw new InvalidOperationException(
                    "Cross-PC direction telemetry with participant-scoped epochs did not project.");
            }
            projections.Add(projection);
        }
        return projections.ToArray();
    }

    private static TelemetryActorObservation CreateActor(
        uint token,
        float xMeters,
        float yMeters,
        float zMeters,
        float yawDegrees) => new(
        token,
        TelemetryActorState.PositionValid |
            TelemetryActorState.OrientationValid |
            TelemetryActorState.PlayerControlled,
        new Vector3(xMeters * 100f, yMeters * 100f, zMeters * 100f),
        new Vector3(0f, yawDegrees, 0f));

    private static string CreateCatalogAvatarPayload(int index)
    {
        const int side = 48;
        var colors = new[]
        {
            Color.FromRgb(8, 127, 245), Color.FromRgb(255, 82, 99), Color.FromRgb(0, 207, 101),
            Color.FromRgb(246, 201, 76), Color.FromRgb(137, 104, 255), Color.FromRgb(0, 182, 199),
            Color.FromRgb(239, 119, 44), Color.FromRgb(104, 115, 138),
        };
        var visual = new DrawingVisual();
        using (var drawing = visual.RenderOpen())
        {
            drawing.DrawRectangle(new SolidColorBrush(colors[index % colors.Length]), null, new Rect(0, 0, side, side));
            var initial = CatalogNames[index][0].ToString().ToUpperInvariant();
            var text = new FormattedText(
                initial,
                CultureInfo.InvariantCulture,
                FlowDirection.LeftToRight,
                new Typeface("Segoe UI Semibold"),
                22,
                Brushes.White,
                1d);
            drawing.DrawText(text, new Point((side - text.Width) / 2d, (side - text.Height) / 2d));
        }
        var bitmap = new RenderTargetBitmap(side, side, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(visual);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var stream = new MemoryStream();
        encoder.Save(stream);
        var createPayload = typeof(AvatarImageService).GetMethod(
            "TryCreateNetworkPayload",
            BindingFlags.NonPublic | BindingFlags.Static,
            binder: null,
            types: [typeof(byte[])],
            modifiers: null);
        return createPayload?.Invoke(null, [stream.ToArray()]) as string
            ?? AvatarImageService.TryCreateBundledPreviewPayload()
            ?? string.Empty;
    }

    private static byte[] CreateCatalogDronePng(int index)
    {
        const int side = 64;
        var colors = new[]
        {
            Color.FromRgb(25, 63, 112), Color.FromRgb(94, 42, 55), Color.FromRgb(31, 88, 62),
            Color.FromRgb(95, 77, 24), Color.FromRgb(68, 48, 102), Color.FromRgb(22, 82, 88),
            Color.FromRgb(107, 55, 28), Color.FromRgb(55, 60, 72),
        };
        var visual = new DrawingVisual();
        using (var drawing = visual.RenderOpen())
        {
            drawing.DrawRoundedRectangle(
                new SolidColorBrush(colors[index % colors.Length]),
                null,
                new Rect(0, 0, side, side),
                8,
                8);
            var pen = new Pen(Brushes.White, 4) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
            drawing.DrawLine(pen, new Point(18, 18), new Point(46, 46));
            drawing.DrawLine(pen, new Point(46, 18), new Point(18, 46));
            drawing.DrawEllipse(Brushes.White, null, new Point(32, 32), 8, 8);
            drawing.DrawEllipse(null, new Pen(Brushes.White, 2), new Point(14, 14), 7, 7);
            drawing.DrawEllipse(null, new Pen(Brushes.White, 2), new Point(50, 14), 7, 7);
            drawing.DrawEllipse(null, new Pen(Brushes.White, 2), new Point(14, 50), 7, 7);
            drawing.DrawEllipse(null, new Pen(Brushes.White, 2), new Point(50, 50), 7, 7);
        }
        var bitmap = new RenderTargetBitmap(side, side, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(visual);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var stream = new MemoryStream();
        encoder.Save(stream);
        return stream.ToArray();
    }

    private static BitmapImage DecodeImage(byte[] bytes)
    {
        using var stream = new MemoryStream(bytes, writable: false);
        var image = new BitmapImage();
        image.BeginInit();
        image.CacheOption = BitmapCacheOption.OnLoad;
        image.StreamSource = stream;
        image.EndInit();
        image.Freeze();
        return image;
    }
}
