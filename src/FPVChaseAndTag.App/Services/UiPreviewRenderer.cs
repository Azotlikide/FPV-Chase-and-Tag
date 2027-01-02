using System.IO;
using System.Numerics;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Input;
using System.Windows.Threading;
using FPVChaseAndTag.App.Gameplay;
using FPVChaseAndTag.App.ViewModels;
using FPVChaseAndTag.Core.Gameplay;
using FPVChaseAndTag.Core.Timing;
using FPVChaseAndTag.Integration;
using FPVChaseAndTag.Networking.Protocol;
using FPVChaseAndTag.Telemetry;
using FPVChaseAndTag.Updates;

namespace FPVChaseAndTag.App.Services;

internal static partial class UiPreviewRenderer
{
    public static async Task<bool> RenderAsync(string outputDirectory, bool hudOnly = false)
    {
        try
        {
            var directory = Path.GetFullPath(outputDirectory);
            Directory.CreateDirectory(directory);
            var mainPath = Path.Combine(directory, "main-window.png");
            var mainInfectionPath = Path.Combine(directory, "main-window-infection.png");
            var mainDpi150Path = Path.Combine(directory, "main-window-dpi-150.png");
            var mainUpdateAvailableDpi150Path = Path.Combine(directory, "main-window-update-available-dpi-150.png");
            var settingsUpdateButtonPath = Path.Combine(directory, "settings-update-notification-dpi-150.png");
            var settingsUpdateMenuPath = Path.Combine(directory, "settings-update-available-menu-dpi-150.png");
            var joinPath = Path.Combine(directory, "join-window.png");
            var joinDpi150Path = Path.Combine(directory, "join-window-dpi-150.png");
            var joinInvalidFocusedPath = Path.Combine(directory, "join-invalid-focused.png");
            var createAfterInvalidJoinPath = Path.Combine(directory, "create-after-invalid-join.png");
            var readyPath = Path.Combine(directory, "ready-window.png");
            var gameRunningPath = Path.Combine(directory, "game-running-window.png");
            var waitingPath = Path.Combine(directory, "waiting-window.png");
            var waitingDesignPath = Path.Combine(directory, "waiting-design-surface.png");
            var connectionFailedPath = Path.Combine(directory, "connection-failed-window.png");
            var invalidDroneProfilePath = Path.Combine(directory, "drone-profile-invalid-name-window.png");
            var numericDroneProfilePath = Path.Combine(directory, "drone-profile-numeric-name-window.png");
            var droneProfilePath = Path.Combine(directory, "drone-profile-window.png");
            var dronePreviewPath = Path.Combine(directory, "drone-profile-preview-open.png");
            var dronePreviewDpi150Path = Path.Combine(directory, "drone-profile-preview-open-dpi-150.png");
            var disconnectedFinishedPath = Path.Combine(directory, "connection-closed-finished-window.png");
            var waitingDpiMatrix = new (string FileName, double Dpi)[]
            {
                ("waiting-window-dpi-125.png", 120d),
                ("waiting-window-dpi-150.png", 144d),
                ("waiting-window-dpi-175.png", 168d),
                ("waiting-window-dpi-200.png", 192d),
                ("waiting-window-dpi-250.png", 240d),
                ("waiting-window-dpi-300.png", 288d),
                ("waiting-window-dpi-400.png", 384d),
            };
            var waitingDesignDpiMatrix = new (string FileName, double Dpi)[]
            {
                ("waiting-design-surface-dpi-125.png", 120d),
                ("waiting-design-surface-dpi-150.png", 144d),
                ("waiting-design-surface-dpi-175.png", 168d),
                ("waiting-design-surface-dpi-200.png", 192d),
                ("waiting-design-surface-dpi-250.png", 240d),
                ("waiting-design-surface-dpi-300.png", 288d),
                ("waiting-design-surface-dpi-400.png", 384d),
            };
            var numericMaximumPath = Path.Combine(directory, "numeric-maximum-window.png");
            var overlayPath = Path.Combine(directory, "overlay.png");
            var overlayRunningPath = Path.Combine(directory, "overlay-hud-running.png");
            var overlayCountdownPath = Path.Combine(directory, "overlay-hud-countdown.png");
            var overlayAvatarsPath = Path.Combine(directory, "overlay-hud-avatars-only.png");
            var overlayPreviousGapPath = Path.Combine(directory, "overlay-hud-gap-previous.png");
            var overlayVictoryPath = Path.Combine(directory, "overlay-hud-victory.png");
            var overlayVictoryReadyPath = Path.Combine(directory, "overlay-hud-victory-ready.png");
            var overlayVictoryProgressPath = Path.Combine(directory, "overlay-hud-victory-progress.png");
            var overlayVictoryRainPath = Path.Combine(directory, "overlay-hud-victory-rain.png");
            var overlayVictoryAmbientPath = Path.Combine(directory, "overlay-hud-victory-ambient.png");
            var overlayDefeatPath = Path.Combine(directory, "overlay-hud-defeat.png");
            var overlayDrawPath = Path.Combine(directory, "overlay-hud-draw.png");
            var overlayEditTopLeftPath = Path.Combine(directory, "overlay-hud-edit-top-left.png");
            var overlayEditBottomRightPath = Path.Combine(directory, "overlay-hud-edit-bottom-right.png");
            var overlayEditorFiles = new[]
            {
                "overlay-hud-edit-hidden-selected.png",
                "overlay-hud-edit-transitions.png",
                "overlay-hud-edit-overlap.png",
                "overlay-hud-edit-guides.png",
            };
            var hudEditorFiles = new[]
            {
                "hud-editor-game.png",
                "hud-editor-game-content.png",
                "hud-editor-game-dpi-150.png",
                "hud-editor-result.png",
                "hud-editor-transitions.png",
                "hud-editor-overlap.png",
                "hud-editor-save-error.png",
                "hud-editor-reset.png",
            };
            var infectionOverlayFiles = new[]
            {
                "overlay-infection-hunter.png",
                "overlay-infection-evader.png",
                "overlay-infection-captured.png",
                "overlay-infection-intermission-0.png",
                "overlay-infection-intermission-progress.png",
                "overlay-infection-intermission-preparing.png",
                "overlay-infection-final-victory.png",
                "overlay-infection-final-defeat.png",
                "overlay-infection-final-draw.png",
                "overlay-infection-players-2.png",
                "overlay-infection-players-3.png",
                "overlay-infection-players-8.png",
                "overlay-infection-intermission-dpi-125.png",
                "overlay-infection-intermission-dpi-150.png",
                "overlay-infection-intermission-dpi-175.png",
                "overlay-infection-intermission-dpi-200.png",
                "overlay-infection-intermission-dpi-250.png",
                "overlay-infection-intermission-dpi-300.png",
                "overlay-infection-intermission-dpi-400.png",
            };
            var telemetrySetupPath = Path.Combine(directory, "telemetry-setup.png");
            var telemetrySettingsPath = Path.Combine(directory, "telemetry-settings.png");
            var settingsPath = Path.Combine(directory, "application-settings.png");
            var settingsGeneralInfectionPath = Path.Combine(directory, "application-settings-general-infection.png");
            var settingsGameRulesPath = Path.Combine(directory, "application-settings-game-rules.png");
            var settingsTimeEasyHunterPath = Path.Combine(directory, "application-settings-game-rules-time.png");
            var settingsScoreGapEasyHunterPath = Path.Combine(directory, "application-settings-game-rules-score-gap.png");
            var settingsBothEasyHunterTopPath = Path.Combine(directory, "application-settings-game-rules-both-top.png");
            var settingsBothEasyHunterBottomPath = Path.Combine(directory, "application-settings-game-rules-both-bottom.png");
            var settingsInfectionRulesPath = Path.Combine(directory, "application-settings-game-rules-infection.png");
            var settingsInterfacePath = Path.Combine(directory, "application-settings-interface.png");
            var settingsScaledPath = Path.Combine(directory, "application-settings-scale-150.png");
            var settingsAudioPath = Path.Combine(directory, "application-settings-audio.png");
            var settingsAudioVolumesPath = Path.Combine(directory, "application-settings-audio-volumes.png");
            var settingsTelemetryPath = Path.Combine(directory, "application-settings-telemetry.png");
            var settingsUpdatesPath = Path.Combine(directory, "application-settings-updates.png");
            var settingsDiagnosticsPath = Path.Combine(directory, "application-settings-diagnostics.png");
            var applicationUpdateResultPath = Path.Combine(directory, "application-update-completed.png");
            var applicationUpdateRelaunchFailedPath = Path.Combine(directory, "application-update-relaunch-failed.png");
            var applicationUpdateFailedPath = Path.Combine(directory, "application-update-failed.png");
            var helpPath = Path.Combine(directory, "help.png");
            if (File.Exists(mainPath) || File.Exists(mainInfectionPath) || File.Exists(mainDpi150Path) || File.Exists(mainUpdateAvailableDpi150Path) || File.Exists(settingsUpdateButtonPath) || File.Exists(settingsUpdateMenuPath) || File.Exists(joinPath) || File.Exists(joinDpi150Path) || File.Exists(joinInvalidFocusedPath) || File.Exists(createAfterInvalidJoinPath) || File.Exists(readyPath) || File.Exists(gameRunningPath) || File.Exists(waitingPath) || File.Exists(waitingDesignPath) || File.Exists(connectionFailedPath) || File.Exists(invalidDroneProfilePath) || File.Exists(droneProfilePath) || File.Exists(dronePreviewPath) || File.Exists(dronePreviewDpi150Path) || File.Exists(disconnectedFinishedPath) || waitingDpiMatrix.Any(render => File.Exists(Path.Combine(directory, render.FileName))) || waitingDesignDpiMatrix.Any(render => File.Exists(Path.Combine(directory, render.FileName))) || File.Exists(numericMaximumPath) || File.Exists(overlayPath) ||
                File.Exists(overlayRunningPath) || File.Exists(overlayCountdownPath) || File.Exists(overlayAvatarsPath) || File.Exists(overlayPreviousGapPath) ||
                File.Exists(overlayVictoryPath) || File.Exists(overlayVictoryReadyPath) || File.Exists(overlayVictoryProgressPath) || File.Exists(overlayVictoryRainPath) || File.Exists(overlayVictoryAmbientPath) ||
                File.Exists(overlayDefeatPath) || File.Exists(overlayDrawPath) ||
                File.Exists(overlayEditTopLeftPath) || File.Exists(overlayEditBottomRightPath) ||
                overlayEditorFiles.Any(fileName => File.Exists(Path.Combine(directory, fileName))) ||
                hudEditorFiles.Any(fileName => File.Exists(Path.Combine(directory, fileName))) ||
                infectionOverlayFiles.Any(fileName => File.Exists(Path.Combine(directory, fileName))) ||
                File.Exists(telemetrySetupPath) || File.Exists(telemetrySettingsPath) || File.Exists(settingsPath) || File.Exists(settingsGeneralInfectionPath) ||
                File.Exists(settingsGameRulesPath) || File.Exists(settingsTimeEasyHunterPath) ||
                File.Exists(settingsScoreGapEasyHunterPath) || File.Exists(settingsBothEasyHunterTopPath) ||
                File.Exists(settingsBothEasyHunterBottomPath) || File.Exists(settingsInfectionRulesPath) ||
                File.Exists(settingsInterfacePath) || File.Exists(settingsScaledPath) || File.Exists(settingsAudioPath) ||
                File.Exists(settingsAudioVolumesPath) ||
                File.Exists(settingsTelemetryPath) || File.Exists(settingsUpdatesPath) ||
                File.Exists(settingsDiagnosticsPath) || File.Exists(applicationUpdateResultPath) ||
                File.Exists(applicationUpdateRelaunchFailedPath) || File.Exists(applicationUpdateFailedPath) ||
                File.Exists(helpPath))
            {
                return false;
            }

            if (hudOnly)
            {
                await RenderHudAsync();
                await RenderHudChecksAsync(directory);
                return true;
            }

            using (var mainWindow = new MainWindow(persistSettings: false, enforceTelemetrySetup: false))
            {
                var viewModel = (MainViewModel)mainWindow.DataContext;
                viewModel.SetConnectedSessionForPreview();
                foreach (var participant in viewModel.Participants)
                {
                    participant.ApplyLatency(new ParticipantLatencyPresentation(
                        RoundTripMilliseconds: 24,
                        LatencyQuality.Excellent));
                }
                mainWindow.Show();
                await mainWindow.Dispatcher.InvokeAsync(static () => { }, DispatcherPriority.ApplicationIdle);
                VerifyVerticalRhythm(mainWindow);
                VerifyCaptionPlacement(mainWindow);
                VerifyWindowsComponents(mainWindow, directory);
                VerifyNetworkRuntime(mainWindow, directory);
                var layoutDpi = VisualTreeHelper.GetDpi(mainWindow).PixelsPerInchX;
                RenderMainDesignAtDpi(mainWindow, layoutDpi, design => RenderElement(design, mainPath));
                viewModel.SelectedGameMode = ChaseAndTagGameMode.Infection;
                viewModel.InfectionRotationCount = 3;
                await mainWindow.Dispatcher.InvokeAsync(static () => { }, DispatcherPriority.ApplicationIdle);
                RenderMainDesignAtDpi(mainWindow, layoutDpi, design => RenderElement(design, mainInfectionPath));
                viewModel.SelectedGameMode = ChaseAndTagGameMode.Classic;
                RenderMainDesignAtDpi(mainWindow, 144d, design =>
                {
                    RenderElement(design, mainDpi150Path, 144d);
                    mainWindow.ShowAvailableUpdateForPreview();
                    RenderElement(design, mainUpdateAvailableDpi150Path, 144d);
                    RenderElementRegion(
                        design,
                        mainWindow.SettingsButtonForPreview,
                        settingsUpdateButtonPath,
                        padding: 10d,
                        dpi: 144d);
                });
                mainWindow.OpenSettingsPopupForPreview();
                await mainWindow.Dispatcher.InvokeAsync(static () => { }, DispatcherPriority.ApplicationIdle);
                RenderElement(mainWindow.SettingsPopupContentForPreview, settingsUpdateMenuPath, 144d);
                if (!mainWindow.DismissSettingsPopupForPointer(settingsButtonPressed: true) ||
                    mainWindow.IsSettingsPopupOpenForPreview)
                {
                    throw new InvalidOperationException("The Settings button did not close its open popup.");
                }
                mainWindow.OpenSettingsPopupForPreview();
                if (mainWindow.DismissSettingsPopupForPointer(settingsButtonPressed: false) ||
                    mainWindow.IsSettingsPopupOpenForPreview)
                {
                    throw new InvalidOperationException("An outside pointer press did not dismiss the Settings popup transparently.");
                }
                viewModel.PrimaryActionCommand.Execute(null);
                await mainWindow.Dispatcher.InvokeAsync(static () => { }, DispatcherPriority.ApplicationIdle);
                RenderElement((FrameworkElement)mainWindow.Content, readyPath);
                viewModel.ToggleReadyCommand.Execute(null);
                viewModel.SetUncrashedRunningForPreview(true);
                await mainWindow.Dispatcher.InvokeAsync(static () => { }, DispatcherPriority.ApplicationIdle);
                RenderElement((FrameworkElement)mainWindow.Content, gameRunningPath);
                viewModel.SetUncrashedRunningForPreview(false);
                viewModel.CaptureDistance = 25d;
                viewModel.CooldownSeconds = 30d;
                viewModel.DurationMinutes = 60;
                await mainWindow.Dispatcher.InvokeAsync(static () => { }, DispatcherPriority.ApplicationIdle);
                RenderElement((FrameworkElement)mainWindow.Content, numericMaximumPath);
                viewModel.SelectJoinCommand.Execute(null);
                await Task.Delay(220);
                viewModel.SetInvitationInputValidationForPreview(true);
                viewModel.InvitationInput = "aa";
                mainWindow.InvitationInputBox.CaretBrush = Brushes.Transparent;
                mainWindow.InvitationInputBox.Focus();
                Keyboard.Focus(mainWindow.InvitationInputBox);
                await mainWindow.Dispatcher.InvokeAsync(static () => { }, DispatcherPriority.ApplicationIdle);
                RenderElement((FrameworkElement)mainWindow.Content, joinInvalidFocusedPath);
                viewModel.SetInvitationInputValidationForPreview(false);
                viewModel.SelectCreateCommand.Execute(null);
                await Task.Delay(220);
                await mainWindow.Dispatcher.InvokeAsync(static () => { }, DispatcherPriority.ApplicationIdle);
                RenderElement((FrameworkElement)mainWindow.Content, createAfterInvalidJoinPath);
                viewModel.SelectJoinCommand.Execute(null);
                viewModel.InvitationInput = "7K4M-2Q9D";
                viewModel.JoinSessionCommand.Execute(null);
                await Task.Delay(220);
                await mainWindow.Dispatcher.InvokeAsync(static () => { }, DispatcherPriority.ApplicationIdle);
                RenderElement((FrameworkElement)mainWindow.Content, joinPath);
                RenderElement((FrameworkElement)mainWindow.Content, joinDpi150Path, 144d);
                mainWindow.Close();
            }

            using (var droneProfileWindow = new MainWindow(persistSettings: false, enforceTelemetrySetup: false))
            {
                var viewModel = (MainViewModel)droneProfileWindow.DataContext;
                viewModel.SetConnectedSessionForPreview();
                var thumbnail = DroneThumbnailExtractor.TryNormalizeJpeg(
                    FPVChaseAndTag.Tests.Fixtures.SavedDroneThumbnailFixture.Create());
                if (thumbnail is not { Succeeded: true } || thumbnail.PngBytes is null || thumbnail.Sha256 is null ||
                    thumbnail.PreviewPngBytes is null || thumbnail.PreviewSha256 is null)
                {
                    throw new InvalidOperationException("The deterministic drone preview could not be cropped.");
                }
                var invalidFrame = new TelemetryFrame(
                    ProtocolVersion: TelemetryFrameCodec.CurrentProtocolVersion,
                    Sequence: 1,
                    State: TelemetryState.DroneIdentityKnown,
                    SessionEpoch: 1,
                    SpawnGeneration: 1,
                    SourceTimestampMicroseconds: 1,
                    PositionCentimeters: Vector3.Zero,
                    VelocityCentimetersPerSecond: Vector3.Zero,
                    MapId: null,
                    DroneId: "drone-v1-3848bc8216443fbaa18f991c",
                    DroneDisplayName: "*",
                    DroneProfileGeneration: 1);
                if (viewModel.ApplyDroneProfileForPreview(invalidFrame))
                {
                    throw new InvalidOperationException(
                        "A punctuation-only drone identity reached the player-list presentation.");
                }
                var previewParticipant = viewModel.Participants.Single(participant => participant.IsLocal);
                if (previewParticipant.HasDroneIdentity || previewParticipant.HasDroneImage ||
                    !string.Equals(
                        previewParticipant.DroneDisplayText,
                        "Waiting for drone",
                        StringComparison.Ordinal))
                {
                    throw new InvalidOperationException(
                        "The rejected punctuation-only profile did not leave the closed-game roster neutral.");
                }
                droneProfileWindow.Show();
                await droneProfileWindow.Dispatcher.InvokeAsync(static () => { }, DispatcherPriority.ApplicationIdle);
                if (FindVisualDescendants<Button>(droneProfileWindow).Any(button =>
                    button.IsEnabled && string.Equals(
                        AutomationProperties.GetAutomationId(button),
                        "DronePreviewButton",
                        StringComparison.Ordinal)))
                {
                    throw new InvalidOperationException(
                        "The rejected punctuation-only profile left a clickable drone preview.");
                }
                RenderElement((FrameworkElement)droneProfileWindow.Content, invalidDroneProfilePath);

                var numericFrame = invalidFrame with
                {
                    Sequence = 2,
                    DroneId = "drone-v1-6e756d657269633100000001",
                    DroneDisplayName = "1",
                    DroneProfileGeneration = 2,
                };
                if (!viewModel.ApplyDroneProfileForPreview(
                        numericFrame,
                        thumbnail.PngBytes,
                        thumbnail.Sha256,
                        thumbnail.PreviewPngBytes,
                        thumbnail.PreviewSha256) ||
                    !previewParticipant.HasDroneIdentity || !previewParticipant.HasDroneImage ||
                    !string.Equals(previewParticipant.DroneDisplayText, "1", StringComparison.Ordinal))
                {
                    throw new InvalidOperationException(
                        "The observed numeric drone profile is not visible in the player list.");
                }
                await droneProfileWindow.Dispatcher.InvokeAsync(static () => { }, DispatcherPriority.ApplicationIdle);
                var numericPreviewButton = FindVisualDescendants<Button>(droneProfileWindow)
                    .FirstOrDefault(button => button.IsEnabled &&
                        string.Equals(
                            AutomationProperties.GetAutomationId(button),
                            "DronePreviewButton",
                            StringComparison.Ordinal))
                    ?? throw new InvalidOperationException(
                        "The observed numeric drone profile did not expose a clickable preview.");
                RenderElement((FrameworkElement)droneProfileWindow.Content, numericDroneProfilePath);
                numericPreviewButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent, numericPreviewButton));
                await droneProfileWindow.Dispatcher.InvokeAsync(static () => { }, DispatcherPriority.ApplicationIdle);
                var numericPreviewWindow = droneProfileWindow.OwnedWindows
                    .OfType<DronePreviewWindow>()
                    .SingleOrDefault()
                    ?? throw new InvalidOperationException(
                        "Clicking the observed numeric drone profile did not open its preview.");
                if (!numericPreviewWindow.Title.Contains('1'))
                {
                    throw new InvalidOperationException(
                        "The numeric drone preview title did not retain the observed display name.");
                }
                numericPreviewWindow.Close();
                await droneProfileWindow.Dispatcher.InvokeAsync(static () => { }, DispatcherPriority.ApplicationIdle);

                var validFrame = numericFrame with
                {
                    Sequence = 3,
                    DroneId = "drone-v1-1f2e3d4c5b6a79880796a5b4",
                    DroneDisplayName = "Air 65 II Champion",
                    DroneProfileGeneration = 3,
                };
                if (!viewModel.ApplyDroneProfileForPreview(
                        validFrame,
                        thumbnail.PngBytes,
                        thumbnail.Sha256,
                        thumbnail.PreviewPngBytes,
                        thumbnail.PreviewSha256) ||
                    !previewParticipant.HasDroneIdentity || !previewParticipant.HasDroneImage ||
                    !string.Equals(
                        previewParticipant.DroneDisplayText,
                        "Air 65 II Champion",
                        StringComparison.Ordinal))
                {
                    throw new InvalidOperationException(
                        "The recovered Air 65 II Champion profile is not visible in the player list.");
                }
                var remote = viewModel.Participants.Single(participant => !participant.IsLocal);
                var remoteThumbnail = CreateCroppedDronePreview(alternateColor: true);
                var remoteProfile = new DroneProfileUpdateMessage(
                    "11111111111111111111111111111111", remote.ParticipantId,
                    validFrame.DroneId!, validFrame.DroneDisplayName!, 1,
                    remoteThumbnail.PngBytes, remoteThumbnail.Sha256);
                viewModel.ApplyReceivedDroneProfile(remoteProfile);
                if (remote.DroneDisplayText != previewParticipant.DroneDisplayText || !remote.HasDroneImage)
                {
                    throw new InvalidOperationException("The shared drone model is missing from the remote player row.");
                }
                await droneProfileWindow.Dispatcher.InvokeAsync(static () => { }, DispatcherPriority.ApplicationIdle);
                RenderElement((FrameworkElement)droneProfileWindow.Content, droneProfilePath);
                var previewButton = FindVisualDescendants<Button>(droneProfileWindow)
                    .FirstOrDefault(button => button.IsEnabled &&
                        string.Equals(
                            AutomationProperties.GetAutomationId(button),
                            "DronePreviewButton",
                            StringComparison.Ordinal))
                    ?? throw new InvalidOperationException("The drone preview button is missing or disabled.");
                previewButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent, previewButton));
                await droneProfileWindow.Dispatcher.InvokeAsync(static () => { }, DispatcherPriority.ApplicationIdle);
                var previewWindow = droneProfileWindow.OwnedWindows
                    .OfType<DronePreviewWindow>()
                    .SingleOrDefault()
                    ?? throw new InvalidOperationException("Clicking the drone thumbnail did not open its owned preview.");
                VerifyCaptionPlacement(previewWindow);
                RenderElement((FrameworkElement)previewWindow.Content, dronePreviewPath);
                previewButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent, previewButton));
                await droneProfileWindow.Dispatcher.InvokeAsync(static () => { }, DispatcherPriority.ApplicationIdle);
                if (droneProfileWindow.OwnedWindows.OfType<DronePreviewWindow>().Count() != 1 ||
                    !ReferenceEquals(previewWindow, droneProfileWindow.OwnedWindows.OfType<DronePreviewWindow>().Single()))
                {
                    throw new InvalidOperationException("Repeated drone-thumbnail clicks did not reuse the owned preview window.");
                }
                RenderElement((FrameworkElement)previewWindow.Content, dronePreviewDpi150Path, 144d);
                previewParticipant = previewButton.DataContext as ParticipantViewModel
                    ?? throw new InvalidOperationException("The drone preview button has no participant context.");
                previewParticipant.ApplyDroneProfile(
                    "updated-drone",
                    "Updated drone",
                    profileGeneration: 2,
                    thumbnailPng: thumbnail.PngBytes,
                    thumbnailSha256: thumbnail.Sha256);
                previewParticipant.ApplyDronePreview(thumbnail.PreviewPngBytes, thumbnail.PreviewSha256);
                await droneProfileWindow.Dispatcher.InvokeAsync(static () => { }, DispatcherPriority.ApplicationIdle);
                if (!ReferenceEquals(previewWindow.DataContext, previewParticipant) ||
                    !previewWindow.Title.Contains("Updated drone", StringComparison.Ordinal))
                {
                    throw new InvalidOperationException("The open drone preview did not follow its participant identity.");
                }
                previewParticipant.ClearDroneProfile();
                await droneProfileWindow.Dispatcher.InvokeAsync(static () => { }, DispatcherPriority.ApplicationIdle);
                if (previewWindow.IsVisible ||
                    droneProfileWindow.OwnedWindows.OfType<DronePreviewWindow>().Any())
                {
                    throw new InvalidOperationException("Clearing a session-only drone profile did not close its preview.");
                }
                previewParticipant.ApplyDroneProfile(
                    "drone-v1-1f2e3d4c5b6a79880796a5b4",
                    "Air 65 II Champion",
                    profileGeneration: 3,
                    thumbnailPng: thumbnail.PngBytes,
                    thumbnailSha256: thumbnail.Sha256);
                previewParticipant.ApplyDronePreview(thumbnail.PreviewPngBytes, thumbnail.PreviewSha256);
                previewButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent, previewButton));
                await droneProfileWindow.Dispatcher.InvokeAsync(static () => { }, DispatcherPriority.ApplicationIdle);
                previewWindow = droneProfileWindow.OwnedWindows
                    .OfType<DronePreviewWindow>()
                    .SingleOrDefault()
                    ?? throw new InvalidOperationException("The drone preview did not reopen after a profile refresh.");
                var presentationSource = PresentationSource.FromVisual(previewWindow)
                    ?? throw new InvalidOperationException("The open drone preview has no presentation source.");
                previewWindow.RaiseEvent(new KeyEventArgs(
                    Keyboard.PrimaryDevice,
                    presentationSource,
                    Environment.TickCount,
                    Key.Escape)
                {
                    RoutedEvent = Keyboard.PreviewKeyDownEvent,
                });
                await droneProfileWindow.Dispatcher.InvokeAsync(static () => { }, DispatcherPriority.ApplicationIdle);
                if (previewWindow.IsVisible ||
                    droneProfileWindow.OwnedWindows.OfType<DronePreviewWindow>().Any())
                {
                    throw new InvalidOperationException("Escape did not close the owned drone preview.");
                }

                previewButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent, previewButton));
                await droneProfileWindow.Dispatcher.InvokeAsync(static () => { }, DispatcherPriority.ApplicationIdle);
                var reopenedPreviewWindow = droneProfileWindow.OwnedWindows
                    .OfType<DronePreviewWindow>()
                    .SingleOrDefault()
                    ?? throw new InvalidOperationException("The drone preview did not reopen after Escape.");
                var closeButton = FindVisualDescendants<Button>(reopenedPreviewWindow)
                    .SingleOrDefault(button => string.Equals(
                        AutomationProperties.GetName(button),
                        LocalizationService.Get("Close"),
                        StringComparison.Ordinal))
                    ?? throw new InvalidOperationException("The drone preview close button is missing.");
                closeButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent, closeButton));
                await droneProfileWindow.Dispatcher.InvokeAsync(static () => { }, DispatcherPriority.ApplicationIdle);
                if (reopenedPreviewWindow.IsVisible ||
                    droneProfileWindow.OwnedWindows.OfType<DronePreviewWindow>().Any())
                {
                    throw new InvalidOperationException("The caption close button did not close the owned drone preview.");
                }
                droneProfileWindow.Close();
            }

            using (var disconnectedWindow = new MainWindow(persistSettings: false, enforceTelemetrySetup: false))
            {
                var viewModel = (MainViewModel)disconnectedWindow.DataContext;
                if (viewModel.HasAudioOutput)
                {
                    throw new InvalidOperationException("Preview rendering must run without audio output.");
                }
                viewModel.SelectedGameMode = ChaseAndTagGameMode.Infection;
                viewModel.SetParticipantRosterForPreview(
                    [
                        new PrivateMatchPlayerSnapshot(
                            PrivateMatchOptions.HostParticipantId,
                            "SkyRider",
                            IsReady: true,
                            PlayerRole.Evader,
                            TimeSpan.FromSeconds(43),
                            TimeSpan.FromSeconds(43),
                            TimeSpan.FromSeconds(43)),
                        new PrivateMatchPlayerSnapshot(
                            PrivateMatchOptions.ClientParticipantId,
                            "PixelFPV",
                            IsReady: true,
                            PlayerRole.Hunter,
                            TimeSpan.Zero,
                            TimeSpan.Zero,
                            TimeSpan.Zero),
                    ],
                    maximumPlayers: 2,
                    MatchPhase.Finished);
                foreach (var participant in viewModel.Participants)
                {
                    participant.ApplyLatency(new ParticipantLatencyPresentation(
                        RoundTripMilliseconds: 24,
                        LatencyQuality.Excellent));
                }
                viewModel.ClearGroupSessionPresentation();
                viewModel.SetConnectionFailureForPreview(
                    "group-participant-disconnected",
                    wasConnected: true);
                disconnectedWindow.Show();
                await disconnectedWindow.Dispatcher.InvokeAsync(static () => { }, DispatcherPriority.ApplicationIdle);
                RenderElement((FrameworkElement)disconnectedWindow.Content, disconnectedFinishedPath);
                disconnectedWindow.Close();
            }

            using (var waitingWindow = new MainWindow(persistSettings: false, enforceTelemetrySetup: false))
            {
                var viewModel = (MainViewModel)waitingWindow.DataContext;
                viewModel.SetWaitingForFriendForPreview();
                viewModel.CaptureDistance = 1d;
                viewModel.CooldownSeconds = 30d;
                viewModel.DurationMinutes = 7;
                waitingWindow.Show();
                await waitingWindow.Dispatcher.InvokeAsync(static () => { }, DispatcherPriority.ApplicationIdle);
                if (waitingWindow.Content is not System.Windows.Controls.ScrollViewer waitingViewport ||
                    waitingViewport.Content is not FrameworkElement waitingDesign)
                {
                    throw new InvalidOperationException("Waiting preview is missing its complete design surface.");
                }
                // Keep the real work-area-bounded ScrollViewer matrix so
                // cropping, scrolling and physical-DPI dimensions remain
                // covered on small hosted desktops.
                RenderElement((FrameworkElement)waitingWindow.Content, waitingPath);
                foreach (var (fileName, dpi) in waitingDpiMatrix)
                {
                    RenderElement((FrameworkElement)waitingWindow.Content, Path.Combine(directory, fileName), dpi);
                }

                // Render a second matrix from the complete fixed design
                // surface. Geometry probes for controls outside a cropped
                // viewport must use these images and fail closed rather than
                // clamping their coordinates onto the viewport edge. Remove
                // the user's persisted interface transform while collecting
                // this evidence so its coordinate system is always 760x780.
                var savedDesignTransform = waitingDesign.LayoutTransform;
                var savedDesignWidth = waitingDesign.Width;
                var savedDesignHeight = waitingDesign.Height;
                try
                {
                    waitingDesign.LayoutTransform = Transform.Identity;
                    waitingDesign.Width = 760d;
                    waitingDesign.Height = 780d;
                    waitingDesign.UpdateLayout();
                    RenderElement(waitingDesign, waitingDesignPath);
                    foreach (var (fileName, dpi) in waitingDesignDpiMatrix)
                    {
                        RenderElement(waitingDesign, Path.Combine(directory, fileName), dpi);
                    }
                }
                finally
                {
                    waitingDesign.LayoutTransform = savedDesignTransform;
                    waitingDesign.Width = savedDesignWidth;
                    waitingDesign.Height = savedDesignHeight;
                    waitingDesign.UpdateLayout();
                }
                viewModel.SetConnectionFailureForPreview("room-expired");
                await waitingWindow.Dispatcher.InvokeAsync(static () => { }, DispatcherPriority.ApplicationIdle);
                RenderElement((FrameworkElement)waitingWindow.Content, connectionFailedPath);
                waitingWindow.Close();
            }

            using (var setupWindow = new TelemetryWindow(
                       requiredSetup: true,
                       displayNameOverride: "SkyRider",
                       previewMode: true))
            {
                setupWindow.Show();
                await setupWindow.Dispatcher.InvokeAsync(static () => { }, DispatcherPriority.ApplicationIdle);
                VerifyCaptionPlacement(setupWindow);
                RenderElement((FrameworkElement)setupWindow.Content, telemetrySetupPath);
                setupWindow.Close();
            }

            using (var telemetryWindow = new TelemetryWindow(
                       requiredSetup: false,
                       displayNameOverride: "SkyRider",
                       previewMode: true))
            {
                telemetryWindow.Show();
                await telemetryWindow.Dispatcher.InvokeAsync(static () => { }, DispatcherPriority.ApplicationIdle);
                VerifyCaptionPlacement(telemetryWindow);
                RenderElement((FrameworkElement)telemetryWindow.Content, telemetrySettingsPath);
                telemetryWindow.Close();
            }

            using (var settingsViewModel = new MainViewModel(persistSettings: false, enableNetwork: false))
            {
                var settingsWindow = new SettingsWindow(
                    settingsViewModel,
                    static () => { },
                    updatesConfigured: true,
                    currentApplicationVersion: ApplicationUpdateService.CurrentApplicationVersion,
                    lastUpdateResult: new ApplicationUpdateCheckResult(ApplicationUpdateState.AuthenticationRequired),
                    previewMode: true,
                    canConnectGitHub: true);
                settingsWindow.Show();
                await settingsWindow.Dispatcher.InvokeAsync(static () => { }, DispatcherPriority.ApplicationIdle);
                VerifyCaptionPlacement(settingsWindow);
                RenderElement((FrameworkElement)settingsWindow.Content, settingsPath);
                settingsWindow.SelectPage("game-rules");
                await settingsWindow.Dispatcher.InvokeAsync(static () => { }, DispatcherPriority.ApplicationIdle);
                RenderElement((FrameworkElement)settingsWindow.Content, settingsGameRulesPath);
                settingsViewModel.EasyHunterEnabled = true;
                await settingsWindow.Dispatcher.InvokeAsync(static () => { }, DispatcherPriority.ApplicationIdle);
                RenderElement((FrameworkElement)settingsWindow.Content, settingsTimeEasyHunterPath);
                settingsViewModel.EasyHunterEnabled = false;
                settingsViewModel.ScoreGapEasyHunterEnabled = true;
                settingsWindow.ScrollGameRulesToBottomForPreview();
                await settingsWindow.Dispatcher.InvokeAsync(static () => { }, DispatcherPriority.ApplicationIdle);
                RenderElement((FrameworkElement)settingsWindow.Content, settingsScoreGapEasyHunterPath);
                settingsViewModel.EasyHunterEnabled = true;
                settingsWindow.ScrollGameRulesToTopForPreview();
                await settingsWindow.Dispatcher.InvokeAsync(static () => { }, DispatcherPriority.ApplicationIdle);
                RenderElement((FrameworkElement)settingsWindow.Content, settingsBothEasyHunterTopPath);
                settingsWindow.ScrollGameRulesToBottomForPreview();
                await settingsWindow.Dispatcher.InvokeAsync(static () => { }, DispatcherPriority.ApplicationIdle);
                RenderElement((FrameworkElement)settingsWindow.Content, settingsBothEasyHunterBottomPath);
                settingsViewModel.EasyHunterEnabled = false;
                settingsViewModel.ScoreGapEasyHunterEnabled = false;
                settingsWindow.ScrollGameRulesToTopForPreview();
                settingsViewModel.SelectedGameMode = ChaseAndTagGameMode.Infection;
                await settingsWindow.Dispatcher.InvokeAsync(static () => { }, DispatcherPriority.ApplicationIdle);
                RenderElement((FrameworkElement)settingsWindow.Content, settingsInfectionRulesPath);
                settingsWindow.SelectPage("general");
                await settingsWindow.Dispatcher.InvokeAsync(static () => { }, DispatcherPriority.ApplicationIdle);
                RenderElement((FrameworkElement)settingsWindow.Content, settingsGeneralInfectionPath);
                settingsWindow.SelectPage("interface");
                await settingsWindow.Dispatcher.InvokeAsync(static () => { }, DispatcherPriority.ApplicationIdle);
                RenderElement((FrameworkElement)settingsWindow.Content, settingsInterfacePath);
                settingsWindow.SetScaleForPreview(150);
                await settingsWindow.Dispatcher.InvokeAsync(static () => { }, DispatcherPriority.ApplicationIdle);
                // SourceInitialized, DPI and placement callbacks can enqueue a
                // normal persisted-scale refresh while the preview window is
                // settling. Reapply the requested preview scale after those
                // callbacks drain, then render synchronously so local and
                // packaged executions exercise the same adaptive layout.
                settingsWindow.SetScaleForPreview(150);
                RenderElement((FrameworkElement)settingsWindow.Content, settingsScaledPath);
                settingsWindow.SetScaleForPreview(100);
                settingsWindow.SelectPage("audio");
                await settingsWindow.Dispatcher.InvokeAsync(static () => { }, DispatcherPriority.ApplicationIdle);
                RenderElement((FrameworkElement)settingsWindow.Content, settingsAudioPath);
                settingsWindow.ScrollAudioToBottomForPreview();
                await settingsWindow.Dispatcher.InvokeAsync(static () => { }, DispatcherPriority.ApplicationIdle);
                RenderElement((FrameworkElement)settingsWindow.Content, settingsAudioVolumesPath);
                settingsWindow.SelectPage("telemetry");
                await settingsWindow.Dispatcher.InvokeAsync(static () => { }, DispatcherPriority.ApplicationIdle);
                RenderElement((FrameworkElement)settingsWindow.Content, settingsTelemetryPath);
                settingsWindow.SelectPage("updates");
                await settingsWindow.Dispatcher.InvokeAsync(static () => { }, DispatcherPriority.ApplicationIdle);
                RenderElement((FrameworkElement)settingsWindow.Content, settingsUpdatesPath);
                settingsWindow.SelectPage("diagnostics");
                await settingsWindow.Dispatcher.InvokeAsync(static () => { }, DispatcherPriority.ApplicationIdle);
                RenderElement((FrameworkElement)settingsWindow.Content, settingsDiagnosticsPath);
                settingsWindow.Close();
            }

            var updateResultWindow = new ApplicationUpdateResultWindow(
                PortableUpdateResultStore.Create(
                    PortableUpdateResultState.Installed,
                    new ApplicationVersion(0, 7, 13),
                    "installed",
                    relaunchAttempted: true,
                    relaunchSucceeded: true),
                new PendingApplicationUpdateDetails(
                    PendingApplicationUpdateStore.CurrentSchemaVersion,
                    "0.7.13",
                    "Cleaner updates and telemetry startup",
                    "The update result now appears inside FPV Chase & Tag, shows what changed, and preserves a verified telemetry setup across application updates.",
                    DateTimeOffset.UtcNow),
                previewMode: true);
            updateResultWindow.Show();
            await updateResultWindow.Dispatcher.InvokeAsync(static () => { }, DispatcherPriority.ApplicationIdle);
            RenderElement((FrameworkElement)updateResultWindow.Content, applicationUpdateResultPath);
            updateResultWindow.Close();

            var relaunchFailedWindow = new ApplicationUpdateResultWindow(
                PortableUpdateResultStore.Create(
                    PortableUpdateResultState.InstalledRelaunchFailed,
                    new ApplicationVersion(0, 7, 13),
                    "relaunch-failed",
                    relaunchAttempted: true,
                    relaunchSucceeded: false),
                details: null,
                previewMode: true);
            relaunchFailedWindow.Show();
            await relaunchFailedWindow.Dispatcher.InvokeAsync(static () => { }, DispatcherPriority.ApplicationIdle);
            RenderElement((FrameworkElement)relaunchFailedWindow.Content, applicationUpdateRelaunchFailedPath);
            relaunchFailedWindow.Close();

            var failedWindow = new ApplicationUpdateResultWindow(
                PortableUpdateResultStore.Create(
                    PortableUpdateResultState.InstallFailed,
                    new ApplicationVersion(0, 7, 13),
                    "replace-failed",
                    relaunchAttempted: false,
                    relaunchSucceeded: false),
                details: null,
                previewMode: true);
            failedWindow.Show();
            await failedWindow.Dispatcher.InvokeAsync(static () => { }, DispatcherPriority.ApplicationIdle);
            RenderElement((FrameworkElement)failedWindow.Content, applicationUpdateFailedPath);
            failedWindow.Close();

            var helpWindow = new HelpWindow();
            helpWindow.Show();
            await helpWindow.Dispatcher.InvokeAsync(static () => { }, DispatcherPriority.ApplicationIdle);
            VerifyCaptionPlacement(helpWindow);
            RenderElement((FrameworkElement)helpWindow.Content, helpPath);
            helpWindow.Close();

            await RenderHudAsync();
            return true;

            async Task RenderHudAsync()
            {
                await RenderHudEditorAsync(
                    Path.Combine(directory, "hud-editor-game.png"),
                    editor =>
                    {
                        editor.SelectSceneForPreview(OverlayScene.Game);
                        editor.SelectWidgetForPreview(OverlayWidgetIds.Players);
                        editor.SetAccordionsForPreview(displayExpanded: true, contentExpanded: true, resetExpanded: false);
                        editor.ScrollContentIntoViewForPreview();
                    });
                await RenderHudEditorAsync(
                    Path.Combine(directory, "hud-editor-game-dpi-150.png"),
                    editor =>
                    {
                        editor.SelectSceneForPreview(OverlayScene.Game);
                        editor.SelectWidgetForPreview(OverlayWidgetIds.Players);
                        editor.SetAccordionsForPreview(displayExpanded: true, contentExpanded: true, resetExpanded: false);
                        editor.ScrollContentIntoViewForPreview();
                    },
                    dpi: 144d);
                await RenderHudEditorAsync(
                    Path.Combine(directory, "hud-editor-game-content.png"),
                    editor =>
                    {
                        editor.SelectSceneForPreview(OverlayScene.Game);
                        editor.SelectWidgetForPreview(OverlayWidgetIds.Players);
                        editor.SetAccordionsForPreview(displayExpanded: false, contentExpanded: true, resetExpanded: false);
                    });
                await RenderHudEditorAsync(
                    Path.Combine(directory, "hud-editor-result.png"),
                    editor =>
                    {
                        editor.SelectSceneForPreview(OverlayScene.Result);
                        editor.SelectWidgetForPreview(OverlayWidgetIds.FinalResult);
                    });
                await RenderHudEditorAsync(
                    Path.Combine(directory, "hud-editor-transitions.png"),
                    editor =>
                    {
                        editor.SelectSceneForPreview(OverlayScene.Transitions);
                        editor.SelectWidgetForPreview(OverlayWidgetIds.StartCountdown);
                    });
                await RenderHudEditorAsync(
                    Path.Combine(directory, "hud-editor-overlap.png"),
                    editor =>
                    {
                        editor.SelectSceneForPreview(OverlayScene.Game);
                        editor.SelectWidgetForPreview(OverlayWidgetIds.DirectionIndicator);
                        editor.SetOverlapCountForPreview(2);
                    });
                await RenderHudEditorAsync(
                    Path.Combine(directory, "hud-editor-save-error.png"),
                    editor =>
                    {
                        editor.SelectSceneForPreview(OverlayScene.Game);
                        editor.SelectWidgetForPreview(OverlayWidgetIds.Leaderboard);
                        editor.ShowPersistenceErrorForPreview("The HUD layout could not be saved. Your draft is still open.");
                    });
                await RenderHudEditorAsync(
                    Path.Combine(directory, "hud-editor-reset.png"),
                    editor =>
                    {
                        editor.SelectSceneForPreview(OverlayScene.Result);
                        editor.SetAccordionsForPreview(displayExpanded: false, contentExpanded: false, resetExpanded: true);
                        editor.ShowResetConfirmationForPreview();
                    });

                var runningState = CreateOverlayState(MatchPhase.Running, OverlayMatchOutcome.Victory);
                var victoryState = CreateOverlayState(MatchPhase.Finished, OverlayMatchOutcome.Victory);
                await RenderOverlayAsync(
                    overlayRunningPath, runningState, OverlayLayout.Default,
                    directions: [CreateDirectionPreview(runningState.Players[1].ParticipantId, remoteX: -10f)]);
                await RenderOverlayAsync(
                    overlayCountdownPath,
                    runningState with
                    {
                        Phase = MatchPhase.Countdown,
                        CountdownRemaining = TimeSpan.FromSeconds(2.6d),
                    },
                    OverlayLayout.Default);

                var avatarsLayout = OverlayLayout.Default.WithWidget(
                    OverlayLayout.Default.GetWidget(OverlayWidgetIds.Players) with
                    {
                        Players = new OverlayPlayersOptions(OverlayPlayerListMode.AvatarsOnly),
                    });
                await RenderOverlayAsync(
                    overlayAvatarsPath, runningState, avatarsLayout,
                    directions: [CreateDirectionPreview(runningState.Players[1].ParticipantId, remoteX: 10f)]);

                var previousGapLayout = OverlayLayout.Default.WithWidget(
                    OverlayLayout.Default.GetWidget(OverlayWidgetIds.Leaderboard) with
                    {
                        Leaderboard = new OverlayLeaderboardOptions(GapReference: OverlayGapReference.Previous),
                    });
                await RenderOverlayAsync(overlayPreviousGapPath, runningState, previousGapLayout);
                var victoryLobby = CreateRematchLobbyState(victoryState);
                await RenderOverlayAsync(overlayVictoryPath, victoryState, OverlayLayout.Default, followUpState: victoryLobby);
                await RenderOverlayAsync(overlayVictoryReadyPath, victoryState, OverlayLayout.Default, followUpState: victoryLobby, localReady: true);
                await RenderOverlayAsync(
                    overlayVictoryProgressPath,
                    victoryState,
                    OverlayLayout.Default,
                    followUpState: victoryLobby,
                    autoReturnElapsed: TimeSpan.FromSeconds(5));
                await RenderOverlayAsync(overlayVictoryRainPath, victoryState, OverlayLayout.Default, celebrationTime: 5d, followUpState: victoryLobby);
                await RenderOverlayAsync(overlayVictoryAmbientPath, victoryState, OverlayLayout.Default, celebrationTime: 10d, followUpState: victoryLobby);
                var defeatState = CreateOverlayState(MatchPhase.Finished, OverlayMatchOutcome.Defeat);
                await RenderOverlayAsync(overlayDefeatPath, defeatState, OverlayLayout.Default, followUpState: CreateRematchLobbyState(defeatState));
                var drawState = CreateOverlayState(MatchPhase.Finished, OverlayMatchOutcome.Draw);
                await RenderOverlayAsync(overlayDrawPath, drawState, OverlayLayout.Default, followUpState: CreateRematchLobbyState(drawState));

                var topLeftEditLayout = OverlayLayout.Default.WithWidget(
                    OverlayLayout.Default.GetWidget(OverlayWidgetIds.Leaderboard) with
                    {
                        Position = new OverlayPosition(0d, 0d),
                    });
                await RenderOverlayAsync(
                    overlayEditTopLeftPath,
                    victoryState,
                    topLeftEditLayout,
                    editMode: true,
                    editorScene: OverlayScene.Game,
                    selectedWidgetId: OverlayWidgetIds.Leaderboard,
                    followUpState: victoryLobby);
                var bottomRightEditLayout = OverlayLayout.Default.WithWidget(
                    OverlayLayout.Default.GetWidget(OverlayWidgetIds.FinalResult) with
                    {
                        Position = new OverlayPosition(1d, 1d),
                    });
                await RenderOverlayAsync(
                    overlayEditBottomRightPath,
                    victoryState,
                    bottomRightEditLayout,
                    editMode: true,
                    editorScene: OverlayScene.Result,
                    selectedWidgetId: OverlayWidgetIds.FinalResult,
                    followUpState: victoryLobby);

                var hiddenSelectedLayout = OverlayLayout.Default.WithWidget(
                    OverlayLayout.Default.GetWidget(OverlayWidgetIds.Players) with { IsVisible = false });
                await RenderOverlayAsync(
                    Path.Combine(directory, "overlay-hud-edit-hidden-selected.png"),
                    runningState,
                    hiddenSelectedLayout,
                    editMode: true,
                    editorScene: OverlayScene.Game,
                    selectedWidgetId: OverlayWidgetIds.Players);
                await RenderOverlayAsync(
                    Path.Combine(directory, "overlay-hud-edit-transitions.png"),
                    runningState,
                    OverlayLayout.Default,
                    editMode: true,
                    editorScene: OverlayScene.Transitions,
                    selectedWidgetId: OverlayWidgetIds.StartCountdown);
                var overlapLayout = OverlayLayout.Default
                    .WithWidget(OverlayLayout.Default.GetWidget(OverlayWidgetIds.Leaderboard) with
                    {
                        Position = new OverlayPosition(0.42d, 0.24d),
                    })
                    .WithWidget(OverlayLayout.Default.GetWidget(OverlayWidgetIds.DirectionIndicator) with
                    {
                        Position = new OverlayPosition(0.42d, 0.24d),
                    });
                await RenderOverlayAsync(
                    Path.Combine(directory, "overlay-hud-edit-overlap.png"),
                    runningState,
                    overlapLayout,
                    editMode: true,
                    editorScene: OverlayScene.Game,
                    selectedWidgetId: OverlayWidgetIds.DirectionIndicator);
                await RenderOverlayAsync(
                    Path.Combine(directory, "overlay-hud-edit-guides.png"),
                    runningState,
                    OverlayLayout.Default,
                    editMode: true,
                    editorScene: OverlayScene.Game,
                    selectedWidgetId: OverlayWidgetIds.PersonalTimer,
                    verticalGuide: 800d,
                    horizontalGuide: 450d);

                var infectionHunter = CreateInfectionOverlayState(
                    playerCount: 3,
                    phase: MatchPhase.Running,
                    localState: InfectionPreviewLocalState.InitialHunter);
                var infectionEvader = CreateInfectionOverlayState(
                    playerCount: 3,
                    phase: MatchPhase.Running,
                    localState: InfectionPreviewLocalState.Evader);
                var infectionCaptured = CreateInfectionOverlayState(
                    playerCount: 3,
                    phase: MatchPhase.Running,
                    localState: InfectionPreviewLocalState.Captured);
                await RenderOverlayAsync(
                    Path.Combine(directory, "overlay-infection-hunter.png"),
                    infectionHunter,
                    OverlayLayout.Default);
                await RenderOverlayAsync(
                    Path.Combine(directory, "overlay-infection-evader.png"),
                    infectionEvader,
                    OverlayLayout.Default);
                await RenderOverlayAsync(
                    Path.Combine(directory, "overlay-infection-captured.png"),
                    infectionCaptured,
                    OverlayLayout.Default);

                var infectionIntermission = CreateInfectionOverlayState(
                    playerCount: 3,
                    phase: MatchPhase.Finished,
                    localState: InfectionPreviewLocalState.Evader,
                    intermissionRemaining: TimeSpan.FromSeconds(10));
                await RenderOverlayAsync(
                    Path.Combine(directory, "overlay-infection-intermission-0.png"),
                    infectionIntermission,
                    OverlayLayout.Default);
                await RenderOverlayAsync(
                    Path.Combine(directory, "overlay-infection-intermission-progress.png"),
                    infectionIntermission,
                    OverlayLayout.Default,
                    autoReturnElapsed: TimeSpan.FromSeconds(5));
                await RenderOverlayAsync(
                    Path.Combine(directory, "overlay-infection-intermission-preparing.png"),
                    infectionIntermission with
                    {
                        Phase = MatchPhase.Ready,
                        InfectionSeries = infectionIntermission.InfectionSeries! with
                        {
                            IntermissionRemainingTicks = 0,
                            PreparingNextRound = true,
                        },
                        Players = infectionIntermission.Players.Select(player => player with
                        {
                            Role = PlayerRole.Evader,
                            RoundEscape = TimeSpan.Zero,
                        }).ToArray(),
                    },
                    OverlayLayout.Default);

                foreach (var outcome in Enum.GetValues<OverlayMatchOutcome>())
                {
                    await RenderOverlayAsync(
                        Path.Combine(directory, $"overlay-infection-final-{outcome.ToString().ToLowerInvariant()}.png"),
                        CreateInfectionOverlayState(
                            playerCount: 3,
                            phase: MatchPhase.Finished,
                            localState: InfectionPreviewLocalState.Evader,
                            finalOutcome: outcome),
                        OverlayLayout.Default);
                }

                foreach (var playerCount in new[] { 2, 3, 8 })
                {
                    await RenderOverlayAsync(
                        Path.Combine(directory, $"overlay-infection-players-{playerCount}.png"),
                        CreateInfectionOverlayState(
                            playerCount,
                            MatchPhase.Running,
                            InfectionPreviewLocalState.Evader),
                        OverlayLayout.Default);
                }

                foreach (var (density, dpi) in new (int Density, double Dpi)[]
                         {
                             (125, 120d),
                             (150, 144d),
                             (175, 168d),
                             (200, 192d),
                             (250, 240d),
                             (300, 288d),
                             (400, 384d),
                         })
                {
                    await RenderOverlayAsync(
                        Path.Combine(directory, $"overlay-infection-intermission-dpi-{density}.png"),
                        infectionIntermission,
                        OverlayLayout.Default,
                        dpi: dpi);
                }

                File.Copy(overlayVictoryPath, overlayPath);
            }
        }
        catch (Exception exception)
        {
            try
            {
                var directory = Path.GetFullPath(outputDirectory);
                Directory.CreateDirectory(directory);
                var code = exception switch
                {
                    PreviewGeometryException geometry => geometry.Message,
                    IOException or UnauthorizedAccessException => "UI_RENDER_IO",
                    ArgumentException => "UI_RENDER_ARGUMENT",
                    InvalidOperationException => "UI_RENDER_STATE",
                    _ => "UI_RENDER_FAILED",
                };
                File.WriteAllText(Path.Combine(directory, "preview-error.txt"), code);
            }
            catch (Exception writeException) when (writeException is IOException or UnauthorizedAccessException)
            {
            }
            return false;
        }
    }

    public static async Task<bool> RenderLatencyVariantsAsync(string outputPath)
    {
        try
        {
            var path = Path.GetFullPath(outputPath);
            if (!path.EndsWith(".png", StringComparison.OrdinalIgnoreCase) ||
                File.Exists(path) ||
                Path.GetDirectoryName(path) is not { } directory)
            {
                return false;
            }

            Directory.CreateDirectory(directory);
            var window = new global::FPVChaseAndTag.UiPreview.LatencyVariantsPreviewWindow();
            window.Show();
            await window.Dispatcher.InvokeAsync(static () => { }, DispatcherPriority.ApplicationIdle);
            RenderElement((FrameworkElement)window.Content, path);
            window.Close();
            return true;
        }
        catch (Exception exception) when (exception is
            IOException or
            UnauthorizedAccessException or
            InvalidOperationException or
            ArgumentException)
        {
            return false;
        }
    }

    private static void ShowHudOffscreen(Window window)
    {
        window.WindowStartupLocation = WindowStartupLocation.Manual;
        window.ShowActivated = false;
        window.ShowInTaskbar = false;
        window.Topmost = false;
        window.Left = SystemParameters.VirtualScreenLeft - window.Width - 128;
        window.Top = SystemParameters.VirtualScreenTop - window.Height - 128;
        window.Show();
    }

    private static async Task RenderHudEditorAsync(
        string path,
        Action<HudEditorWindow> configure,
        double dpi = 96d)
    {
        using var mainViewModel = new MainViewModel(persistSettings: false, enableNetwork: false);
        var window = new HudEditorWindow(mainViewModel, previewMode: true);
        try
        {
            configure(window);
            ShowHudOffscreen(window);
            await window.Dispatcher.InvokeAsync(static () => { }, DispatcherPriority.ApplicationIdle);
            window.PreviewContent.UpdateLayout();
            var closeButton = window.CloseButtonForPreview;
            var closeBounds = closeButton.TransformToAncestor(window.PreviewContent).TransformBounds(
                new Rect(0d, 0d, closeButton.ActualWidth, closeButton.ActualHeight));
            if (Math.Abs(closeBounds.Top) > 1.01d ||
                Math.Abs(closeBounds.Right - window.PreviewContent.ActualWidth) > 1.01d)
            {
                throw new InvalidOperationException(
                    $"HUD Editor close button is inset: top={closeBounds.Top:F2}, right={closeBounds.Right:F2}, width={window.PreviewContent.ActualWidth:F2}.");
            }
            RenderElement(window.PreviewContent, path, dpi);
        }
        finally
        {
            window.Close();
        }
    }

    private static async Task RenderOverlayAsync(
        string path,
        PrivateMatchStateSnapshot state,
        OverlayLayout layout,
        bool editMode = false,
        OverlayScene editorScene = OverlayScene.Game,
        string? selectedWidgetId = null,
        double? verticalGuide = null,
        double? horizontalGuide = null,
        double celebrationTime = 1.2d,
        PrivateMatchStateSnapshot? followUpState = null,
        bool localReady = false,
        TimeSpan autoReturnElapsed = default,
        double dpi = 96d,
        IReadOnlyList<GroupDirectionIndicatorProjection>? directions = null,
        Size? viewport = null,
        Brush? backdrop = null,
        bool resetSession = false,
        bool highContrast = false,
        bool animateStart = false)
    {
        var clock = new PreviewMonotonicClock();
        using var viewModel = new OverlayViewModel(clock, enableTimer: false) { SuppressAnimations = !animateStart };
        if (state.Phase == MatchPhase.Finished && !state.IsInfectionIntermission)
        {
            viewModel.Apply(state with { Phase = MatchPhase.Running }, isHost: true);
        }
        viewModel.Apply(state, isHost: true);
        if (followUpState is not null)
        {
            viewModel.Apply(followUpState, isHost: true);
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
        var target = viewport ?? new Size(1600, 900);
        window.ConfigurePreview(target.Width, target.Height);
        // A hosted desktop can have a smaller native maximum tracking size than the test canvas.
        window.MinWidth = target.Width;
        window.MinHeight = target.Height;
        window.ConfigurePreviewLayout(layout);
        if (highContrast)
        {
            window.ApplyFlightPalette(true);
        }
        if (viewModel.IsVictory)
        {
            window.ConfigureVictoryPreview(celebrationTime);
        }
        ShowHudOffscreen(window);
        if (editMode)
        {
            window.BeginEditSession(layout, editorScene, selectedWidgetId);
            if (verticalGuide is not null || horizontalGuide is not null)
            {
                window.ConfigureSnapGuidesForPreview(verticalGuide, horizontalGuide);
            }
        }
        if (resetSession)
        {
            viewModel.ResetForNewSession();
        }
        if (backdrop is not null)
        {
            ((Canvas)window.Content).Background = backdrop;
        }
        await window.Dispatcher.InvokeAsync(static () => { }, DispatcherPriority.ApplicationIdle);
        try
        {
            var canvas = (FrameworkElement)window.Content;
            canvas.UpdateLayout();
            if (Math.Abs(canvas.ActualWidth - target.Width) > 0.01 ||
                Math.Abs(canvas.ActualHeight - target.Height) > 0.01)
            {
                throw new PreviewGeometryException("UI_HUD_VIEWPORT", window);
            }
            VerifyHudBounds(window, path);
            RenderElement(canvas, path, dpi);
        }
        finally
        {
            window.Close();
        }
    }

    private static GroupDirectionIndicatorProjection CreateDirectionPreview(string remoteParticipantId, float remoteX)
    {
        var local = new GroupTelemetryUpdateMessage(
            "11111111111111111111111111111111", PrivateMatchOptions.HostParticipantId,
            Sequence: 1, HostTimestampMicroseconds: 1, X: 0f, Y: 0f, Z: 0f,
            IsValid: true, MapId: "preview-map", SessionEpoch: 1,
            Boundary: PositionBoundary.None, OrientationValid: true, YawDegrees: 90f);
        var remote = local with
        {
            ParticipantId = remoteParticipantId,
            SessionEpoch = 2,
            X = remoteX,
            OrientationValid = false,
            YawDegrees = 0f,
        };
        if (!GroupDirectionIndicatorProjector.TryProjectAuthenticatedDirect(
                local, remote, PlayerRole.Hunter, currentHostTimestampMicroseconds: 1, out var projection))
        {
            throw new InvalidOperationException("The direction preview telemetry did not project.");
        }
        return projection;
    }

    private static PrivateMatchStateSnapshot CreateInfectionOverlayState(
        int playerCount,
        MatchPhase phase,
        InfectionPreviewLocalState localState,
        TimeSpan intermissionRemaining = default,
        OverlayMatchOutcome? finalOutcome = null)
    {
        playerCount = Math.Clamp(playerCount, 2, 8);
        var ids = Enumerable.Range(0, playerCount)
            .Select(index => index == 0 ? PrivateMatchOptions.HostParticipantId : $"preview-{index}")
            .ToArray();
        var order = localState == InfectionPreviewLocalState.InitialHunter
            ? ids
            : [.. ids.Skip(1), ids[0]];
        var final = finalOutcome is not null;
        var currentRound = final ? playerCount : 1;
        var completedRounds = final ? playerCount : intermissionRemaining > TimeSpan.Zero ? 1 : 0;
        var status = final
            ? InfectionSeriesStatus.Complete
            : InfectionSeriesStatus.InProgress;
        if (!final && phase is MatchPhase.Lobby or MatchPhase.Ready)
        {
            completedRounds = 1;
        }
        var initialHunterId = order[(currentRound - 1) % order.Length];
        var totals = Enumerable.Range(0, playerCount).Select(index => finalOutcome switch
        {
            OverlayMatchOutcome.Victory => index == 0 ? 248 : 196 - (index * 13),
            OverlayMatchOutcome.Defeat => index == 0 ? 128 : 244 - (index * 11),
            OverlayMatchOutcome.Draw => index < 2 ? 224 : 176 - (index * 9),
            _ => index == 0 ? 62 : 84 - (index * 7),
        }).Select(value => Math.Max(12, value)).ToArray();
        var players = ids.Select((id, index) =>
        {
            var isInitialHunter = string.Equals(id, initialHunterId, StringComparison.Ordinal);
            var isCapturedLocal = index == 0 && localState == InfectionPreviewLocalState.Captured;
            var role = phase is MatchPhase.Lobby or MatchPhase.Ready
                ? PlayerRole.Evader
                : isInitialHunter || isCapturedLocal
                    ? PlayerRole.Hunter
                    : PlayerRole.Evader;
            var roundSeconds = isInitialHunter
                ? 0
                : isCapturedLocal
                    ? 37
                    : Math.Max(12, 74 - (index * 9));
            var seriesSeconds = final ? totals[index] : roundSeconds;
            return new PrivateMatchPlayerSnapshot(
                id,
                index == 0 ? "Local pilot" : $"Rival pilot {index}",
                IsReady: true,
                role,
                CurrentEscape: role == PlayerRole.Evader ? TimeSpan.FromSeconds(roundSeconds) : TimeSpan.Zero,
                BestEscape: TimeSpan.FromSeconds(Math.Max(1, totals[index] - 20)),
                TotalEscape: TimeSpan.FromSeconds(400 - (index * 17)))
            {
                LastCompletedEscape = TimeSpan.FromSeconds(Math.Max(1, totals[index] - 30)),
                RoundEscape = phase is MatchPhase.Lobby or MatchPhase.Ready
                    ? TimeSpan.Zero
                    : TimeSpan.FromSeconds(roundSeconds),
                SeriesTotalEscape = TimeSpan.FromSeconds(seriesSeconds),
            };
        }).ToArray();
        return new PrivateMatchStateSnapshot(
            phase,
            players,
            TimeSpan.Zero,
            TimeSpan.FromMinutes(3),
            phase == MatchPhase.Finished ? TimeSpan.Zero : TimeSpan.FromMinutes(2),
            false,
            null)
        {
            GameMode = ChaseAndTagGameMode.Infection,
            Hunters = players.Where(player => player.Role == PlayerRole.Hunter)
                .Select(player => player.ParticipantId)
                .ToArray(),
            InfectionSeries = new AuthoritativeInfectionSeriesState(
                order,
                currentRound,
                completedRounds,
                TotalRounds: playerCount,
                Status: status,
                IntermissionRemainingTicks: intermissionRemaining.Ticks,
                PreparingNextRound: phase is MatchPhase.Lobby or MatchPhase.Ready),
        };
    }

    private enum InfectionPreviewLocalState
    {
        InitialHunter,
        Evader,
        Captured,
    }

    private static PrivateMatchStateSnapshot CreateOverlayState(
        MatchPhase phase,
        OverlayMatchOutcome outcome)
    {
        var totals = outcome switch
        {
            OverlayMatchOutcome.Defeat => new[] { 84, 172, 48 },
            OverlayMatchOutcome.Draw => new[] { 84, 84, 48 },
            _ => new[] { 84, 52 },
        };
        var names = new[] { "Local pilot", "Rival pilot", "Pilot 3", "Pilot 4", "Pilot 5" };
        var players = names.Take(totals.Length).Select((name, index) => new PrivateMatchPlayerSnapshot(
            index == 0 ? PrivateMatchOptions.HostParticipantId : $"preview-{index}",
            name,
            true,
            index == (outcome == OverlayMatchOutcome.Defeat ? 0 : 1) ? PlayerRole.Hunter : PlayerRole.Evader,
            index == 0 ? TimeSpan.FromSeconds(45) : TimeSpan.Zero,
            TimeSpan.FromSeconds(Math.Max(1, totals[index] - 10)),
            TimeSpan.FromSeconds(totals[index]))
        {
            LastCompletedEscape = TimeSpan.FromSeconds(Math.Max(1, totals[index] - 10)),
        }).ToArray();
        return new PrivateMatchStateSnapshot(
            phase,
            players,
            TimeSpan.Zero,
            TimeSpan.FromMinutes(5),
            phase == MatchPhase.Finished ? TimeSpan.Zero : TimeSpan.FromMinutes(2),
            false,
            null);
    }

    private static PrivateMatchStateSnapshot CreateRematchLobbyState(PrivateMatchStateSnapshot finished) => finished with
    {
        Phase = MatchPhase.Lobby,
        CountdownRemaining = TimeSpan.Zero,
        RunningElapsed = TimeSpan.Zero,
        MatchRemaining = TimeSpan.FromMinutes(5),
        CanStart = false,
        LastEvent = null,
        Players = finished.Players.Select((player, index) => player with
        {
            IsReady = index == 1,
            Role = PlayerRole.Evader,
            CurrentEscape = TimeSpan.Zero,
            BestEscape = TimeSpan.Zero,
            TotalEscape = TimeSpan.Zero,
            LastCompletedEscape = TimeSpan.Zero,
        }).ToArray(),
    };

    private static DroneThumbnailCaptureResult CreateCroppedDronePreview(bool alternateColor = false)
    {
        const int width = 1280;
        const int height = 720;
        const int stride = width * 4;
        const int left = 160;
        const int top = 48;
        const int size = 96;
        var pixels = new byte[stride * height];
        FillPreviewRectangle(pixels, stride, 0, 0, width, height, 24, 24, 27);
        FillPreviewRectangle(pixels, stride, left, top, size, size, 31, 34, 40);
        DrawPreviewBorder(pixels, stride, left, top, size, 2, 250, 250, 250);
        FillPreviewRectangle(pixels, stride, left + 8, top + 8, 9, 9, 238, 181, 35);
        DrawPreviewLine(pixels, stride, left + 28, top + 28, left + 68, top + 68, 5, 20, 130, 245);
        DrawPreviewLine(pixels, stride, left + 68, top + 28, left + 28, top + 68, 5, 45, 195, 255);
        foreach (var (motorX, motorY) in new[]
                 {
                     (left + 22, top + 22),
                     (left + 62, top + 22),
                     (left + 22, top + 62),
                     (left + 62, top + 62),
                 })
        {
            FillPreviewRectangle(pixels, stride, motorX, motorY, 12, 12, 20, 130, 245);
            FillPreviewRectangle(pixels, stride, motorX + 3, motorY + 3, 6, 6, 31, 34, 40);
        }
        FillPreviewRectangle(pixels, stride, left + 39, top + 42, 18, 12, 45, 195, 255);
        if (alternateColor)
        {
            for (var y = top + 22; y < top + 74; y++)
            {
                for (var x = left + 22; x < left + 74; x++)
                {
                    var offset = y * stride + x * 4;
                    (pixels[offset], pixels[offset + 2]) = (pixels[offset + 2], pixels[offset]);
                }
            }
        }
        return DroneCardThumbnailFixture.ExtractAndClear(new DroneThumbnailFrame(width, height, stride, pixels));
    }

    private static void DrawPreviewLine(
        byte[] pixels,
        int stride,
        int startX,
        int startY,
        int endX,
        int endY,
        int thickness,
        byte red,
        byte green,
        byte blue)
    {
        var steps = Math.Max(Math.Abs(endX - startX), Math.Abs(endY - startY));
        for (var step = 0; step <= steps; step++)
        {
            var fraction = steps == 0 ? 0d : (double)step / steps;
            var x = (int)Math.Round(startX + (endX - startX) * fraction);
            var y = (int)Math.Round(startY + (endY - startY) * fraction);
            FillPreviewRectangle(
                pixels,
                stride,
                x - thickness / 2,
                y - thickness / 2,
                thickness,
                thickness,
                red,
                green,
                blue);
        }
    }

    private static void DrawPreviewBorder(
        byte[] pixels,
        int stride,
        int left,
        int top,
        int size,
        int thickness,
        byte red,
        byte green,
        byte blue)
    {
        FillPreviewRectangle(pixels, stride, left, top, size, thickness, red, green, blue);
        FillPreviewRectangle(pixels, stride, left, top + size - thickness, size, thickness, red, green, blue);
        FillPreviewRectangle(pixels, stride, left, top, thickness, size, red, green, blue);
        FillPreviewRectangle(pixels, stride, left + size - thickness, top, thickness, size, red, green, blue);
    }

    private static void FillPreviewRectangle(
        byte[] pixels,
        int stride,
        int left,
        int top,
        int width,
        int height,
        byte red,
        byte green,
        byte blue)
    {
        for (var y = top; y < top + height; y++)
        {
            for (var x = left; x < left + width; x++)
            {
                var offset = y * stride + x * 4;
                pixels[offset] = blue;
                pixels[offset + 1] = green;
                pixels[offset + 2] = red;
                pixels[offset + 3] = 255;
            }
        }
    }

    // RenderTargetBitmap chooses the raster DPI only. Layout rounding has already
    // happened at the HWND's DPI, which can be different on each Windows runner.
    // Re-measure the real design tree at the requested DPI before taking both
    // the full-window image and its padded crop. Keep the live viewport intact.
    private static void RenderMainDesignAtDpi(MainWindow window, double dpi, Action<FrameworkElement> render, TextWriter? trace = null)
    {
        if (window.Content is not ScrollViewer { Content: FrameworkElement design } viewport)
        {
            throw new InvalidOperationException("Missing main window design surface.");
        }

        var transform = design.LayoutTransform;
        var originalDpi = VisualTreeHelper.GetDpi(design);
        var root = new Decorator
        {
            DataContext = window.DataContext,
            UseLayoutRounding = window.UseLayoutRounding,
            SnapsToDevicePixels = window.SnapsToDevicePixels,
        };
        try
        {
            viewport.Content = null;
            viewport.UpdateLayout();
            design.LayoutTransform = Transform.Identity;
            root.Child = design;
            VisualTreeHelper.SetRootDpi(root, new DpiScale(dpi / 96d, dpi / 96d));
            var size = new Size(design.Width, design.Height);
            root.Measure(size);
            root.Arrange(new Rect(size));
            root.UpdateLayout();
            if (VisualTreeHelper.GetDpi(window.SettingsButtonForPreview).PixelsPerInchX != dpi)
            {
                throw new InvalidOperationException("Settings layout DPI does not match the requested bitmap DPI.");
            }
            VerifyVerticalRhythm(window, trace);
            render(root);
        }
        finally
        {
            VisualTreeHelper.SetRootDpi(root, originalDpi);
            root.Child = null;
            design.LayoutTransform = transform;
            viewport.Content = design;
            viewport.UpdateLayout();
        }
        if (VisualTreeHelper.GetDpi(window.SettingsButtonForPreview).PixelsPerInchX != originalDpi.PixelsPerInchX)
        {
            throw new InvalidOperationException("The live viewport did not recover its original layout DPI.");
        }
    }

    private static void RenderElementRegion(
        FrameworkElement root,
        FrameworkElement element,
        string outputPath,
        double padding,
        double dpi)
    {
        if (!double.IsFinite(padding) || padding < 0d || padding > 100d ||
            !double.IsFinite(dpi) || dpi < 96d || dpi > 384d)
        {
            throw new ArgumentOutOfRangeException(nameof(padding));
        }

        root.UpdateLayout();
        var scale = dpi / 96d;
        var elementBounds = element.TransformToAncestor(root).TransformBounds(
            new Rect(0d, 0d, element.ActualWidth, element.ActualHeight));
        var fullWidth = Math.Max(1, (int)Math.Ceiling(root.ActualWidth * scale));
        var fullHeight = Math.Max(1, (int)Math.Ceiling(root.ActualHeight * scale));
        var bitmap = new RenderTargetBitmap(fullWidth, fullHeight, dpi, dpi, PixelFormats.Pbgra32);
        bitmap.Render(root);

        var x = Math.Max(0, (int)Math.Floor((elementBounds.X - padding) * scale));
        var y = Math.Max(0, (int)Math.Floor((elementBounds.Y - padding) * scale));
        var right = Math.Min(fullWidth, (int)Math.Ceiling((elementBounds.Right + padding) * scale));
        var bottom = Math.Min(fullHeight, (int)Math.Ceiling((elementBounds.Bottom + padding) * scale));
        if (right <= x || bottom <= y)
        {
            throw new InvalidOperationException("The requested UI preview region is empty.");
        }

        var cropped = new CroppedBitmap(bitmap, new Int32Rect(x, y, right - x, bottom - y));
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(cropped));
        using var stream = new FileStream(outputPath, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        encoder.Save(stream);
    }

    private static void RenderElement(FrameworkElement element, string outputPath, double dpi = 96d)
    {
        if (!double.IsFinite(dpi) || dpi < 96d || dpi > 384d)
        {
            throw new ArgumentOutOfRangeException(nameof(dpi));
        }

        element.UpdateLayout();
        var scale = dpi / 96d;
        var transformedBounds = element.LayoutTransform.TransformBounds(
            new Rect(0d, 0d, element.ActualWidth, element.ActualHeight));
        var width = Math.Max(1, (int)Math.Ceiling(transformedBounds.Width * scale));
        var height = Math.Max(1, (int)Math.Ceiling(transformedBounds.Height * scale));
        var bitmap = new RenderTargetBitmap(width, height, dpi, dpi, PixelFormats.Pbgra32);
        bitmap.Render(element);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var stream = new FileStream(outputPath, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        encoder.Save(stream);
    }

    private static IEnumerable<T> FindVisualDescendants<T>(DependencyObject root)
        where T : DependencyObject
    {
        for (var index = 0; index < VisualTreeHelper.GetChildrenCount(root); index++)
        {
            var child = VisualTreeHelper.GetChild(root, index);
            if (child is T match)
            {
                yield return match;
            }

            foreach (var descendant in FindVisualDescendants<T>(child))
            {
                yield return descendant;
            }
        }
    }

    private static void VerifyVerticalRhythm(MainWindow window, TextWriter? trace = null)
    {
        var root = RequireElement(window, "LayoutRoot");
        var pairs = new[]
        {
            ("InvitationRow", "InvitationPlayersDivider"),
            ("InvitationPlayersDivider", "PlayersSection"),
            ("PlayersSection", "PlayersSettingsDivider"),
            ("PlayersSettingsDivider", "MatchSettingsSection"),
            ("MatchSettingsSection", "SettingsFooterDivider"),
            ("SettingsFooterDivider", "FooterSection"),
        };

        var measurements = new List<(string Pair, double Gap)>();
        foreach (var (upperName, lowerName) in pairs)
        {
            var upper = RequireElement(window, upperName);
            var lower = RequireElement(window, lowerName);
            var upperOrigin = upper.TransformToAncestor(root).Transform(new Point());
            var lowerOrigin = lower.TransformToAncestor(root).Transform(new Point());
            var gap = lowerOrigin.Y - (upperOrigin.Y + upper.ActualHeight);
            measurements.Add(($"{upperName}->{lowerName}", gap));
        }

        var minimum = measurements.Min(measurement => measurement.Gap);
        var maximum = measurements.Max(measurement => measurement.Gap);
        var dpi = VisualTreeHelper.GetDpi(root);
        if (trace is not null)
        {
            var gaps = string.Join(", ", measurements.Select(m => FormattableString.Invariant($"{m.Gap * dpi.DpiScaleY:F2}")));
            trace.WriteLine(FormattableString.Invariant($"dpi={dpi.PixelsPerInchY:F0} vertical gaps in pixels [{gaps}]"));
        }
        var onePhysicalPixel = 1d / Math.Max(1d, dpi.DpiScaleY);
        if (minimum < 24d - onePhysicalPixel - 0.01d ||
            maximum > 24d + onePhysicalPixel + 0.01d ||
            maximum - minimum > onePhysicalPixel + 0.01d)
        {
            var detail = string.Join(", ", measurements.Select(measurement =>
                $"{measurement.Pair}={measurement.Gap:F2}px"));
            throw new InvalidOperationException($"Vertical rhythm mismatch: {detail}.");
        }
    }

    private static FrameworkElement RequireElement(MainWindow window, string name) =>
        window.FindName(name) as FrameworkElement
        ?? throw new InvalidOperationException($"Missing visual QA element: {name}.");

    private sealed class PreviewMonotonicClock : IMonotonicClock
    {
        private long _timestamp;

        public long GetTimestamp() => _timestamp;

        public TimeSpan GetElapsedTime(long startingTimestamp, long endingTimestamp) =>
            TimeSpan.FromTicks(endingTimestamp - startingTimestamp);

        public void Advance(TimeSpan elapsed) => _timestamp += elapsed.Ticks;
    }
}
