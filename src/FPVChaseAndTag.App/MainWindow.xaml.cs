using System.Windows;
using System.Windows.Input;
using System.Windows.Media.Animation;
using FPVChaseAndTag.App.Infrastructure;
using FPVChaseAndTag.App.Services;
using FPVChaseAndTag.App.ViewModels;
using FPVChaseAndTag.Installation;
using FPVChaseAndTag.Updates;

namespace FPVChaseAndTag.App;

public partial class MainWindow : Window, IDisposable
{
    private const double SettingsGearOpenAngle = 120d;
    private static readonly TimeSpan SettingsGearAnimationDuration = TimeSpan.FromMilliseconds(240);
    private readonly MainViewModel _viewModel;
    private readonly bool _enforceTelemetrySetup;
    private readonly TrayIconService _trayIcon;
    private readonly ApplicationUpdateService _applicationUpdateService;
    private readonly HudEditorCoordinator _hudEditorCoordinator;
    private SettingsWindow? _settingsWindow;
    private TelemetryWindow? _telemetryWindow;
    private ApplicationUpdateWindow? _applicationUpdateWindow;
    private HelpWindow? _helpWindow;
    private ApplicationReleaseInfo? _availableUpdate;

    public MainWindow() : this(persistSettings: true)
    {
    }

    internal MainWindow(
        bool persistSettings,
        bool enforceTelemetrySetup = true,
        IRoleAudio? roleAudio = null)
    {
        InitializeComponent();
        _enforceTelemetrySetup = enforceTelemetrySetup;
        _applicationUpdateService = new ApplicationUpdateService();
        _viewModel = new MainViewModel(
            persistSettings,
            enableNetwork: enforceTelemetrySetup,
            clock: null,
            roleAudio: roleAudio,
            ensureNetworkRuntime: () => NetworkRuntimeWindow.EnsureAvailable(this));
        _hudEditorCoordinator = new HudEditorCoordinator(_viewModel);
        _trayIcon = new TrayIconService(this);
        DataContext = _viewModel;
        SettingsPopup.DataContext = _viewModel;
        Closed += WindowClosed;
        Loaded += WindowLoaded;
        StateChanged += WindowStateChanged;
        AppearanceService.Register(this, 760, 780, CloseTransientUi);
    }

    private void WindowLoaded(object sender, RoutedEventArgs e) =>
        _ = AppExceptionBoundary.RunAsync(WindowLoadedAsync, AppExceptionOrigin.AsyncEvent);

    private async Task WindowLoadedAsync()
    {
        Loaded -= WindowLoaded;
        if (_enforceTelemetrySetup)
        {
            var status = await TelemetryInstallationManager.GetStableStartupStatusAsync();
            if (status.State != TelemetryInstallationState.Ready)
            {
                ShowTelemetryWindow(requiredSetup: true);
            }
        }
        await _viewModel.InitializeAsync();
        if (_enforceTelemetrySetup &&
            _telemetryWindow is null &&
            LocalSettings.Load().CheckForApplicationUpdates)
        {
            await CheckForApplicationUpdatesAsync(manual: false);
        }
    }

    private void WindowClosed(object? sender, EventArgs e) => Dispose();

    private void TitleBarMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.LeftButton == MouseButtonState.Pressed)
        {
            DragMove();
        }
    }

    private void MinimizeWindow(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;

    private void CloseWindow(object sender, RoutedEventArgs e) => Close();

    private void CloseTransientUi()
    {
        if (SettingsPopup.IsOpen)
        {
            SettingsPopup.IsOpen = false;
        }
    }

    private void SessionModeTabsSizeChanged(object sender, SizeChangedEventArgs e)
    {
        SessionModeIndicator.Width = Math.Max(0, SessionModeSurface.ActualWidth / 2d);
        SessionModeIndicator.Height = Math.Max(0, SessionModeSurface.ActualHeight);
        SessionModeTransform.X = _viewModel.IsJoinMode ? SessionModeSurface.ActualWidth / 2d : 0d;
    }

    private void SessionModeChecked(object sender, RoutedEventArgs e)
    {
        if (!IsLoaded || SessionModeTabs.ActualWidth <= 0)
        {
            return;
        }
        var target = ReferenceEquals(sender, JoinTab) ? SessionModeSurface.ActualWidth / 2d : 0d;
        if (!AppearanceService.AnimationsEnabled)
        {
            SessionModeTransform.BeginAnimation(System.Windows.Media.TranslateTransform.XProperty, null);
            SessionModeTransform.X = target;
            return;
        }
        var animation = new DoubleAnimation
        {
            To = target,
            Duration = TimeSpan.FromMilliseconds(170),
            EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut },
        };
        SessionModeTransform.BeginAnimation(System.Windows.Media.TranslateTransform.XProperty, animation);
    }

    private void ToggleSettings(object sender, RoutedEventArgs e) => SettingsPopup.IsOpen = true;

    private void MainWindowPreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (!SettingsPopup.IsOpen)
        {
            return;
        }

        e.Handled = DismissSettingsPopupForPointer(SettingsButton.IsMouseOver);
    }

    private void MainWindowDeactivated(object? sender, EventArgs e) => CloseTransientUi();

    internal bool DismissSettingsPopupForPointer(bool settingsButtonPressed)
    {
        if (!SettingsPopup.IsOpen)
        {
            return false;
        }

        SettingsPopup.IsOpen = false;
        return settingsButtonPressed;
    }

    internal FrameworkElement SettingsButtonForPreview => SettingsButton;

    internal FrameworkElement SettingsPopupContentForPreview => (FrameworkElement)SettingsPopup.Child;

    internal bool IsSettingsPopupOpenForPreview => SettingsPopup.IsOpen;

    internal void OpenSettingsPopupForPreview() => SettingsPopup.IsOpen = true;

    internal void ShowAvailableUpdateForPreview() => SetAvailableUpdateVisibility(isVisible: true);

    internal void ScrollParticipantsToTopForPreview()
    {
        ParticipantList.ScrollToTopForPreview();
        ResetPreviewViewport();
    }

    internal void ScrollParticipantsToBottomForPreview()
    {
        ParticipantList.ScrollToBottomForPreview();
        ResetPreviewViewport();
    }

    private void ResetPreviewViewport()
    {
        if (Content is System.Windows.Controls.ScrollViewer viewport)
        {
            viewport.ScrollToTop();
        }
    }

    private void SettingsPopupOpened(object? sender, EventArgs e) => AnimateSettingsGear(SettingsGearOpenAngle);

    private void SettingsPopupClosed(object? sender, EventArgs e) => AnimateSettingsGear(0d);

    private void AnimateSettingsGear(double targetAngle)
    {
        var startAngle = SettingsGearRotation.Angle;
        SettingsGearRotation.BeginAnimation(System.Windows.Media.RotateTransform.AngleProperty, null);
        SettingsGearRotation.Angle = startAngle;
        if (!AppearanceService.AnimationsEnabled)
        {
            SettingsGearRotation.Angle = targetAngle;
            return;
        }

        SettingsGearRotation.BeginAnimation(
            System.Windows.Media.RotateTransform.AngleProperty,
            new DoubleAnimation
            {
                From = startAngle,
                To = targetAngle,
                Duration = SettingsGearAnimationDuration,
                EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut },
            });
    }

    private void ShowSettings(object sender, RoutedEventArgs e)
    {
        SettingsPopup.IsOpen = false;
        if (_settingsWindow is { IsLoaded: true }) { _settingsWindow.Activate(); return; }
        _settingsWindow = new SettingsWindow(
            _viewModel,
            () => ShowTelemetryWindow(requiredSetup: false),
            () => CheckForApplicationUpdatesAsync(manual: true),
            _applicationUpdateService.IsConfigured,
            _applicationUpdateService.CurrentVersion.ToString(),
            _applicationUpdateService.LastResult,
            beginGitHubSignIn: () => _applicationUpdateService.BeginGitHubSignInAsync(),
            completeGitHubSignIn: (challenge, cancellationToken) => _applicationUpdateService.CompleteGitHubSignInAsync(challenge, cancellationToken),
            disconnectGitHub: () => _applicationUpdateService.DisconnectGitHub(),
            hasGitHubAccess: () => _applicationUpdateService.HasGitHubAccess,
            canConnectGitHub: _applicationUpdateService.CanConnectGitHub,
            openHudEditor: OpenHudEditorFromSettings)
        {
            Owner = this,
        };
        _settingsWindow.Closed += (_, _) => _settingsWindow = null;
        _settingsWindow.Show();
    }

    private void ShowHudEditor(object sender, RoutedEventArgs e)
    {
        SettingsPopup.IsOpen = false;
        _hudEditorCoordinator.Open();
    }

    private void OpenHudEditorFromSettings() => _hudEditorCoordinator.Open(_settingsWindow);

    private void ShowTelemetry(object sender, RoutedEventArgs e)
    {
        SettingsPopup.IsOpen = false;
        ShowTelemetryWindow(requiredSetup: false);
    }

    private void ShowTelemetryWindow(bool requiredSetup)
    {
        if (_telemetryWindow is { IsLoaded: true }) { _telemetryWindow.Activate(); return; }
        _telemetryWindow = new TelemetryWindow(
            requiredSetup,
            displayNameOverride: null,
            previewMode: false,
            readCurrentDrone: () => _viewModel.Participants.FirstOrDefault(participant => participant.IsLocal))
        {
            Owner = this,
        };
        _telemetryWindow.Closed += (_, _) => _telemetryWindow = null;
        _telemetryWindow.Show();
    }

    private async Task<ApplicationUpdateCheckResult> CheckForApplicationUpdatesAsync(bool manual)
    {
        if (_viewModel.IsMatchActive)
        {
            if (manual)
            {
                MessageBox.Show(
                    this,
                    LocalizationService.Get("ApplicationUpdateMatchActive"),
                    LocalizationService.Get("ApplicationUpdates"),
                    MessageBoxButton.OK,
                    MessageBoxImage.Information);
            }
            return new(ApplicationUpdateState.Offline, TechnicalReason: "match-active");
        }

        var result = await _applicationUpdateService.CheckAsync(manual);
        if (result.State == ApplicationUpdateState.Available && result.Release is { } release)
        {
            SetAvailableUpdate(release);
            var settings = LocalSettings.Load();
            if (!manual && string.Equals(
                    settings.DismissedApplicationUpdateVersion,
                    release.Version.ToString(),
                    StringComparison.Ordinal))
            {
                return result;
            }

            ShowApplicationUpdateWindow(release);
            return result;
        }

        if (result.State == ApplicationUpdateState.UpToDate)
        {
            SetAvailableUpdate(null);
        }

        return result;
    }

    private void SetAvailableUpdate(ApplicationReleaseInfo? release)
    {
        _availableUpdate = release;
        SetAvailableUpdateVisibility(release is not null);
    }

    private void SetAvailableUpdateVisibility(bool isVisible)
    {
        var visibility = isVisible ? Visibility.Visible : Visibility.Collapsed;
        UpdateNotificationDot.Visibility = visibility;
        UpdateMenuSeparator.Visibility = visibility;
        UpdateMenuButton.Visibility = visibility;
    }

    private void ShowAvailableUpdate(object sender, RoutedEventArgs e)
    {
        SettingsPopup.IsOpen = false;
        if (_availableUpdate is { } release)
        {
            ShowApplicationUpdateWindow(release);
        }
    }

    private void ShowApplicationUpdateWindow(ApplicationReleaseInfo release)
    {
        if (_applicationUpdateWindow is { IsLoaded: true })
        {
            _applicationUpdateWindow.Activate();
            return;
        }

        _applicationUpdateWindow = new ApplicationUpdateWindow(_applicationUpdateService, release, () => _viewModel.IsMatchActive)
        {
            Owner = this,
        };
        _applicationUpdateWindow.Closed += (_, _) => _applicationUpdateWindow = null;
        _applicationUpdateWindow.Show();
    }

    private void ShowHelp(object sender, RoutedEventArgs e)
    {
        SettingsPopup.IsOpen = false;
        if (_helpWindow is { IsLoaded: true }) { _helpWindow.Activate(); return; }
        _helpWindow = new HelpWindow { Owner = this };
        _helpWindow.Closed += (_, _) => _helpWindow = null;
        _helpWindow.Show();
    }

    private void WindowStateChanged(object? sender, EventArgs e)
    {
        if (WindowState == WindowState.Minimized) _trayIcon.HideOnMinimize();
    }

    public void Dispose()
    {
        _hudEditorCoordinator.Dispose();
        _viewModel.Dispose();
        _trayIcon.Dispose();
        GC.SuppressFinalize(this);
    }
}
