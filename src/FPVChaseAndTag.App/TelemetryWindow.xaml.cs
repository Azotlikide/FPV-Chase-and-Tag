using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Numerics;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using FPVChaseAndTag.App.Infrastructure;
using FPVChaseAndTag.App.Services;
using FPVChaseAndTag.App.ViewModels;
using FPVChaseAndTag.Core.Profiles;
using FPVChaseAndTag.Installation;
using FPVChaseAndTag.Telemetry;

namespace FPVChaseAndTag.App;

public partial class TelemetryWindow : Window, IDisposable
{
    private readonly TelemetryInstallationManager _manager = new();
    private readonly DroneThumbnailCache _droneThumbnailCache = new();
    private readonly DispatcherTimer _telemetryTimer;
    private readonly bool _requiredSetup;
    private readonly bool _previewMode;
    private readonly Func<ParticipantViewModel?>? _readCurrentDrone;
    private CancellationTokenSource? _operationCancellation;
    private TelemetryFrame? _previousFrame;
    private string? _loadedDroneImageId;
    private long _lastNewFrameTimestamp;
    private bool _operationInProgress;
    private bool _cancelRequestedByUser;
    private bool _closeAfterCancellation;
    private TelemetryInstallationState? _displayedState;

    public TelemetryWindow(bool requiredSetup) : this(
        requiredSetup,
        displayNameOverride: null,
        previewMode: false)
    {
    }

    internal TelemetryWindow(
        bool requiredSetup,
        string? displayNameOverride,
        bool previewMode,
        Func<ParticipantViewModel?>? readCurrentDrone = null)
    {
        InitializeComponent();
        AuthorizeButton.IsEnabled = UpdateButton.IsEnabled = RepairButton.IsEnabled = false;
        _requiredSetup = requiredSetup;
        _previewMode = previewMode;
        _readCurrentDrone = readCurrentDrone;
        if (_previewMode)
        {
            // A preview must not subscribe to interactive DPI, placement or
            // persisted-scale callbacks. A late callback would make two
            // byte-identical executables render different package evidence.
            ShowActivated = false;
            IsHitTestVisible = false;
            AppearanceService.ApplyPreviewScale(this, 780, 720, 100);
        }
        else
        {
            AppearanceService.Register(this, 780, 720, Close);
        }
        if (requiredSetup)
        {
            Height = 720;
        }
        OnboardingPanel.Visibility = requiredSetup ? Visibility.Visible : Visibility.Collapsed;
        OnboardingButtons.Visibility = requiredSetup ? Visibility.Visible : Visibility.Collapsed;
        OperationPanel.Visibility = requiredSetup ? Visibility.Visible : Visibility.Collapsed;
        ManagementPanel.Visibility = requiredSetup ? Visibility.Collapsed : Visibility.Visible;
        PilotNameText.Text = !string.IsNullOrWhiteSpace(displayNameOverride)
            ? displayNameOverride
            : SteamDisplayNameProvider.TryGetDisplayName(out var displayName) ? displayName : "—";
        _telemetryTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
        _telemetryTimer.Tick += TelemetryTick;
        if (_previewMode)
        {
            ApplyPreviewState();
        }
        else
        {
            if (!requiredSetup)
            {
                _telemetryTimer.Start();
            }
            Loaded += WindowLoaded;
        }
        Closing += WindowClosing;
        Closed += WindowClosed;
    }

    private void ApplyPreviewState()
    {
        ApplyInstallationStatus(new TelemetryInstallationStatus(
            TelemetryInstallationState.NotInstalled,
            InstalledVersion: null,
            GameBuildId: null,
            GameIsRunning: false));
        ClearLiveData();
        GameStateText.Text = LocalizationService.Get("TelemetryGameClosed");
    }

    internal void SetLiveDataForPreview(
        TelemetryFrame previousFrame,
        TelemetryFrame currentFrame,
        ImageSource? droneImage)
    {
        if (!_previewMode)
        {
            return;
        }

        ApplyInstallationStatus(new TelemetryInstallationStatus(
            TelemetryInstallationState.Ready,
            InstalledVersion: TelemetryInstallationManager.CurrentInstallerVersion,
            GameBuildId: "SIMULATION-DEMO",
            GameIsRunning: true));
        var observedAt = Stopwatch.GetTimestamp();
        UpdateLiveData(previousFrame, observedAt);
        UpdateLiveData(currentFrame, observedAt);
        _lastNewFrameTimestamp = observedAt;
        GameStateText.Text = LocalizationService.Get("TelemetryGameRunning");
        StreamStateText.Text = LocalizationService.Get("TelemetryLive");
        if (droneImage is not null)
        {
            DroneImage.Source = droneImage;
            DroneProfileStatusText.Text = LocalizationService.Get("TelemetryDroneCached");
        }
    }

    internal void ScrollLiveDataToTopForPreview() => TelemetryDataScrollViewer.ScrollToTop();

    internal void ScrollLiveDataToBottomForPreview() => TelemetryDataScrollViewer.ScrollToBottom();

    private void WindowLoaded(object sender, RoutedEventArgs e) =>
        _ = AppExceptionBoundary.RunAsync(WindowLoadedAsync, AppExceptionOrigin.AsyncEvent);

    private async Task WindowLoadedAsync()
    {
        await RefreshStatusAsync();
        TelemetryTick(null, EventArgs.Empty);
    }

    private async Task RefreshStatusAsync(CancellationToken cancellationToken = default)
    {
        var status = await TelemetryInstallationManager.GetStableStartupStatusAsync(cancellationToken);
        ApplyInstallationStatus(status);
    }

    internal void ApplyInstallationStatus(TelemetryInstallationStatus status)
    {
        _displayedState = status.State;
        InstallationStateText.Text = LocalizationService.Get(status.State switch
        {
            TelemetryInstallationState.Ready => "TelemetryInstalled",
            TelemetryInstallationState.UpdateAvailable => "TelemetryUpdateAvailable",
            TelemetryInstallationState.NeedsRepair => "TelemetryNeedsRepair",
            TelemetryInstallationState.CompatibilityReviewRequired => "TelemetryCompatibilityReview",
            _ => "TelemetryNotInstalled",
        });
        InstallationDetailText.Text = LocalizationService.Get(status.State switch
        {
            TelemetryInstallationState.Ready => "TelemetryInstalledDetail",
            TelemetryInstallationState.UpdateAvailable => "TelemetryUpdateDetail",
            TelemetryInstallationState.NeedsRepair => "TelemetryRepairDetail",
            TelemetryInstallationState.CompatibilityReviewRequired => "TelemetryCompatibilityReviewDetail",
            _ => "TelemetryNotInstalledDetail",
        });
        InstallationVersionText.Text = status.InstalledVersion ?? TelemetryInstallationManager.CurrentInstallerVersion;
        UpdateButton.Content = LocalizationService.Get(status.State switch
        {
            TelemetryInstallationState.NotInstalled => "TelemetryInstall",
            TelemetryInstallationState.NeedsRepair => "TelemetryRepair",
            _ => "TelemetryUpdate",
        });
        var compatibilityReviewRequired = status.State == TelemetryInstallationState.CompatibilityReviewRequired;
        var repairRequired = status.State == TelemetryInstallationState.NeedsRepair;
        UpdateButton.IsEnabled = !_operationInProgress && status.State != TelemetryInstallationState.Ready &&
            !compatibilityReviewRequired;
        RepairButton.IsEnabled = !_operationInProgress &&
            status.State is TelemetryInstallationState.Ready or TelemetryInstallationState.UpdateAvailable;
        RepairButton.Visibility = repairRequired ? Visibility.Collapsed : Visibility.Visible;
        System.Windows.Controls.Grid.SetColumnSpan(UpdateButton, repairRequired ? 3 : 1);
        AuthorizeButton.IsEnabled = !_operationInProgress && status.State == TelemetryInstallationState.NotInstalled;
        if (_requiredSetup)
        {
            var needsExistingInstallationAction = status.State is TelemetryInstallationState.UpdateAvailable or
                TelemetryInstallationState.NeedsRepair or TelemetryInstallationState.CompatibilityReviewRequired;
            OnboardingPanel.Visibility = status.State == TelemetryInstallationState.NotInstalled
                ? Visibility.Visible
                : Visibility.Collapsed;
            OnboardingButtons.Visibility = status.State == TelemetryInstallationState.NotInstalled
                ? Visibility.Visible
                : Visibility.Collapsed;
            ManagementPanel.Visibility = needsExistingInstallationAction ? Visibility.Visible : Visibility.Collapsed;
            if (!_previewMode && status.State == TelemetryInstallationState.Ready)
            {
                _ = Dispatcher.BeginInvoke(new Action(() =>
                {
                    if (IsVisible)
                    {
                        Close();
                    }
                }));
            }
        }
    }

    private void AuthorizeAndInstall(object sender, RoutedEventArgs e) =>
        _ = AppExceptionBoundary.RunAsync(AuthorizeAndInstallAsync, AppExceptionOrigin.AsyncEvent);

    private async Task AuthorizeAndInstallAsync()
    {
        if (_previewMode || _operationInProgress || !IsVisible)
        {
            return;
        }
        var status = await TelemetryInstallationManager.GetStableStartupStatusAsync();
        if (!IsVisible)
        {
            return;
        }
        if (status.State == TelemetryInstallationState.Ready)
        {
            Close();
            return;
        }
        if (status.State != TelemetryInstallationState.NotInstalled)
        {
            ApplyInstallationStatus(status);
            return;
        }
        var succeeded = await RunOperationAsync(
            (progress, token) => _manager.InstallAsync(true, progress, token));
        if (succeeded)
        {
            await Task.Delay(350);
            if (IsVisible)
            {
                Close();
            }
        }
    }

    private void UpdateTelemetry(object sender, RoutedEventArgs e) =>
        _ = AppExceptionBoundary.RunAsync(UpdateTelemetryAsync, AppExceptionOrigin.AsyncEvent);

    private async Task UpdateTelemetryAsync()
    {
        if (_previewMode || _operationInProgress || !IsVisible)
        {
            return;
        }
        var status = await TelemetryInstallationManager.GetStatusAsync();
        if (!IsVisible || _operationInProgress)
        {
            return;
        }
        if (status.State != _displayedState)
        {
            ApplyInstallationStatus(status);
            return;
        }
        if (status.State is TelemetryInstallationState.Ready or
            TelemetryInstallationState.CompatibilityReviewRequired)
        {
            return;
        }
        if (status.State == TelemetryInstallationState.NeedsRepair)
        {
            if (!ConfirmPackageChange(repair: true))
            {
                return;
            }
            _ = await RunOperationAsync((progress, token) => _manager.RepairAsync(true, progress, token));
            return;
        }
        if (status.State == TelemetryInstallationState.NotInstalled)
        {
            if (ConfirmPackageChange(repair: false))
            {
                _ = await RunOperationAsync((progress, token) => _manager.InstallAsync(true, progress, token));
            }
            return;
        }
        if (status.State == TelemetryInstallationState.UpdateAvailable)
        {
            _ = await RunOperationAsync((progress, token) => _manager.UpdateAsync(true, progress, token));
        }
    }

    private void RepairTelemetry(object sender, RoutedEventArgs e) =>
        _ = AppExceptionBoundary.RunAsync(RepairTelemetryAsync, AppExceptionOrigin.AsyncEvent);

    private async Task RepairTelemetryAsync()
    {
        if (_previewMode || _operationInProgress || !IsVisible)
        {
            return;
        }
        var status = await TelemetryInstallationManager.GetStatusAsync();
        if (status.State != _displayedState ||
            status.State is not (TelemetryInstallationState.Ready or TelemetryInstallationState.UpdateAvailable))
        {
            ApplyInstallationStatus(status);
            return;
        }
        if (!ConfirmPackageChange(repair: true))
        {
            return;
        }
        _ = await RunOperationAsync((progress, token) => _manager.RepairAsync(true, progress, token));
    }

    private bool ConfirmPackageChange(bool repair) =>
        IsVisible && !_operationInProgress && new TelemetryConsentWindow(repair) { Owner = this }.ShowDialog() == true;

    private void UninstallTelemetry(object sender, RoutedEventArgs e) =>
        _ = AppExceptionBoundary.RunAsync(UninstallTelemetryAsync, AppExceptionOrigin.AsyncEvent);

    private async Task UninstallTelemetryAsync()
    {
        if (_previewMode || !Confirm("TelemetryUninstallConfirm"))
        {
            return;
        }
        if (await RunOperationAsync((progress, token) => _manager.RemoveAsync(true, progress, token)))
        {
            ClearLiveData();
        }
    }

    private bool Confirm(string resourceKey) => MessageBox.Show(
        this,
        LocalizationService.Get(resourceKey),
        LocalizationService.Get("Telemetry"),
        MessageBoxButton.YesNo,
        MessageBoxImage.Warning,
        MessageBoxResult.No) == MessageBoxResult.Yes;

    private async Task<bool> RunOperationAsync(
        Func<IProgress<TelemetrySetupProgress>, CancellationToken, Task> operation)
    {
        if (_operationInProgress)
        {
            return false;
        }
        _operationInProgress = true;
        _cancelRequestedByUser = false;
        _closeAfterCancellation = false;
        OperationPanel.Visibility = Visibility.Visible;
        SetControlsEnabled(false);
        OperationProgress.Visibility = Visibility.Visible;
        OperationProgress.Value = 0;
        OperationText.Text = LocalizationService.Get("TelemetryPreparing");
        _operationCancellation = new CancellationTokenSource(TimeSpan.FromMinutes(5));
        var progress = new Progress<TelemetrySetupProgress>(value =>
        {
            OperationProgress.Value = value.Percent;
            OperationText.Text = LocalizationService.Get("TelemetryProgress_" + value.Step);
        });
        try
        {
            await operation(progress, _operationCancellation.Token);
            OperationProgress.Value = 100;
            OperationText.Text = LocalizationService.Get("TelemetryOperationComplete");
            return true;
        }
        catch (OperationCanceledException)
        {
            OperationText.Text = LocalizationService.Get(_cancelRequestedByUser
                ? "TelemetryOperationCancelled"
                : "TelemetryOperationTimedOut");
            return false;
        }
        catch (Exception exception) when (exception is InvalidOperationException or IOException or
                                           UnauthorizedAccessException or System.Security.Cryptography.CryptographicException)
        {
            OperationText.Text = FriendlyFailure(exception);
            return false;
        }
        finally
        {
            _operationCancellation.Dispose();
            _operationCancellation = null;
            _operationInProgress = false;
            SetControlsEnabled(true);
            if (_closeAfterCancellation)
            {
                await Dispatcher.InvokeAsync(Close);
            }
            else
            {
                await RefreshStatusAsync();
            }
        }
    }

    internal static string FriendlyFailure(Exception exception)
    {
        var presentation = TelemetrySetupFailurePresenter.FromMessage(exception.Message);
        var friendlyMessage = LocalizationService.Get(presentation.MessageResourceKey);
        return presentation.TechnicalCode is null
            ? friendlyMessage
            : $"{friendlyMessage} {LocalizationService.Get("TelemetryErrorTechnicalDetails")} " +
              presentation.TechnicalCode;
    }

    private void SetControlsEnabled(bool enabled)
    {
        AuthorizeButton.IsEnabled = enabled && _displayedState == TelemetryInstallationState.NotInstalled;
        ManagementPanel.IsEnabled = enabled;
        QuitButton.Content = LocalizationService.Get(enabled ? "Quit" : "CancelOperation");
    }

    private void TelemetryTick(object? sender, EventArgs e)
    {
        var gameRunning = TelemetryInstallationManager.IsGameRunning();
        GameStateText.Text = LocalizationService.Get(gameRunning
            ? "TelemetryGameRunning"
            : "TelemetryGameClosed");

        if (!gameRunning)
        {
            ClearLiveData();
            return;
        }
        if (_readCurrentDrone is not null)
        {
            var selected = _readCurrentDrone();
            DroneNameText.Text = selected?.DroneDisplayText ?? LocalizationService.Get("TelemetryDroneUnknown");
            DroneImage.Source = selected?.DroneImageSource;
            DroneProfileStatusText.Text = LocalizationService.Get(DroneImage.Source is null
                ? "TelemetryDroneAutomatic"
                : "TelemetryDroneCached");
        }

        if (!UncrashedTelemetryFileReader.TryReadLatest(TelemetryPaths.GetUncrashedTelemetryFile(), out var frame, out _))
        {
            StreamStateText.Text = LocalizationService.Get("TelemetryWaiting");
            return;
        }

        var now = Stopwatch.GetTimestamp();
        if (_previousFrame is null || frame!.SessionEpoch != _previousFrame.SessionEpoch || frame.Sequence != _previousFrame.Sequence)
        {
            UpdateLiveData(frame!, now);
            _lastNewFrameTimestamp = now;
        }
        var age = _lastNewFrameTimestamp == 0
            ? TimeSpan.MaxValue
            : Stopwatch.GetElapsedTime(_lastNewFrameTimestamp, now);
        StreamStateText.Text = LocalizationService.Get(age <= TimeSpan.FromSeconds(1)
            ? "TelemetryLive"
            : "TelemetryWaiting");
    }

    private void UpdateLiveData(TelemetryFrame frame, long observedTimestamp)
    {
        MapText.Text = frame.State.HasFlag(TelemetryState.MapKnown) && !string.IsNullOrWhiteSpace(frame.MapId)
            ? frame.MapId
            : "—";
        SequenceText.Text = frame.Sequence.ToString(CultureInfo.CurrentCulture);
        if (frame.State.HasFlag(TelemetryState.PositionValid))
        {
            var positionMeters = frame.PositionCentimeters / 100f;
            PositionXText.Text = FormatMeters(positionMeters.X);
            PositionYText.Text = FormatMeters(positionMeters.Y);
            PositionZText.Text = FormatMeters(positionMeters.Z);
            SpeedText.Text = CalculateSpeed(frame, positionMeters);
        }
        else
        {
            PositionXText.Text = "—";
            PositionYText.Text = "—";
            PositionZText.Text = "—";
            SpeedText.Text = "—";
        }
        OrientationText.Text = frame.State.HasFlag(TelemetryState.OrientationValid)
            ? string.Format(
                CultureInfo.CurrentCulture,
                "Pitch {0:0.0}°  ·  Yaw {1:0.0}°  ·  Roll {2:0.0}°",
                frame.RotationDegrees.X,
                frame.RotationDegrees.Y,
                frame.RotationDegrees.Z)
            : "—";
        if (_readCurrentDrone is null)
        {
            UpdateDroneProfile(frame);
        }
        UpdateRemoteActors(frame.State.HasFlag(TelemetryState.RemoteActorsObserved)
            ? frame.RemoteActors
            : null);
        _ = observedTimestamp;
        _previousFrame = frame;
    }

    private void UpdateDroneProfile(TelemetryFrame frame)
    {
        if (!frame.State.HasFlag(TelemetryState.DroneIdentityKnown) ||
            string.IsNullOrWhiteSpace(frame.DroneId) ||
            !DroneProfileDisplayName.IsPlausible(frame.DroneDisplayName))
        {
            DroneNameText.Text = LocalizationService.Get("TelemetryDroneUnknown");
            DroneImage.Source = null;
            DroneProfileStatusText.Text = LocalizationService.Get("TelemetryDroneAutomatic");
            _loadedDroneImageId = null;
            return;
        }

        DroneNameText.Text = frame.DroneDisplayName;
        if (string.Equals(_loadedDroneImageId, frame.DroneId, StringComparison.Ordinal))
        {
            return;
        }
        _loadedDroneImageId = frame.DroneId;
        DroneImage.Source = null;
        DroneProfileStatusText.Text = LocalizationService.Get("TelemetryDroneAutomatic");
        if (_droneThumbnailCache.TryLoad(frame, out var cached) && cached is not null)
        {
            DroneImage.Source = DroneThumbnailCache.TryDecode(cached);
            if (DroneImage.Source is not null)
            {
                DroneProfileStatusText.Text = LocalizationService.Get("TelemetryDroneCached");
            }
        }
    }

    private void UpdateRemoteActors(TelemetryActorSet? actors)
    {
        var lines = FormatRemoteActorLines(actors);
        RemoteActorList.ItemsSource = lines;
        RemoteActorCountText.Text = string.Format(
            CultureInfo.InvariantCulture,
            "{0} / {1}",
            lines.Count,
            TelemetryActorSet.MaximumActors);
        RemoteActorEmptyText.Visibility = lines.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    internal static IReadOnlyList<string> FormatRemoteActorLines(TelemetryActorSet? actors)
    {
        if (actors is null)
        {
            return [];
        }
        var result = new List<string>(TelemetryActorSet.MaximumActors);
        for (var index = 0; index < Math.Min(actors.Count, TelemetryActorSet.MaximumActors); index++)
        {
            var actor = actors[index];
            if (actor is null)
            {
                break;
            }
            var position = actor.State.HasFlag(TelemetryActorState.PositionValid)
                ? string.Format(
                    CultureInfo.InvariantCulture,
                    "XYZ {0:0.00} / {1:0.00} / {2:0.00} m",
                    actor.PositionCentimeters.X / 100f,
                    actor.PositionCentimeters.Y / 100f,
                    actor.PositionCentimeters.Z / 100f)
                : "XYZ —";
            var orientation = actor.State.HasFlag(TelemetryActorState.OrientationValid)
                ? string.Format(
                    CultureInfo.InvariantCulture,
                    "P/Y/R {0:0.0}° / {1:0.0}° / {2:0.0}°",
                    actor.RotationDegrees.X,
                    actor.RotationDegrees.Y,
                    actor.RotationDegrees.Z)
                : "P/Y/R —";
            result.Add(string.Format(
                CultureInfo.InvariantCulture,
                "Token {0:X8}  ·  {1}  ·  {2}",
                actor.Token,
                position,
                orientation));
        }
        return result;
    }

    private string CalculateSpeed(TelemetryFrame frame, Vector3 currentPositionMeters)
    {
        if (_previousFrame is null || _previousFrame.SessionEpoch != frame.SessionEpoch ||
            _previousFrame.SpawnGeneration != frame.SpawnGeneration ||
            !_previousFrame.State.HasFlag(TelemetryState.PositionValid) ||
            frame.SourceTimestampMicroseconds <= _previousFrame.SourceTimestampMicroseconds)
        {
            return "—";
        }
        var seconds = (frame.SourceTimestampMicroseconds - _previousFrame.SourceTimestampMicroseconds) / 1_000_000d;
        if (seconds is <= 0 or > 2)
        {
            return "—";
        }
        var previousPositionMeters = _previousFrame.PositionCentimeters / 100f;
        var metersPerSecond = Vector3.Distance(previousPositionMeters, currentPositionMeters) / seconds;
        if (!double.IsFinite(metersPerSecond) || metersPerSecond > 250)
        {
            return "—";
        }
        return string.Format(CultureInfo.CurrentCulture, "{0:0.0} m/s  ·  {1:0} km/h", metersPerSecond, metersPerSecond * 3.6d);
    }

    private static string FormatMeters(float value) =>
        string.Format(CultureInfo.CurrentCulture, "{0:0.00} m", value);

    private void ClearLiveData()
    {
        _previousFrame = null;
        _lastNewFrameTimestamp = 0;
        MapText.Text = "—";
        PositionXText.Text = "—";
        PositionYText.Text = "—";
        PositionZText.Text = "—";
        SpeedText.Text = "—";
        SequenceText.Text = "—";
        OrientationText.Text = "—";
        DroneNameText.Text = LocalizationService.Get("TelemetryDroneUnknown");
        DroneImage.Source = null;
        DroneProfileStatusText.Text = LocalizationService.Get("TelemetryDroneAutomatic");
        _loadedDroneImageId = null;
        UpdateRemoteActors(null);
        StreamStateText.Text = LocalizationService.Get("TelemetryWaiting");
    }

    private void TitleBarMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.LeftButton == MouseButtonState.Pressed)
        {
            DragMove();
        }
    }

    private void CloseWindow(object sender, RoutedEventArgs e)
    {
        if (_operationInProgress)
        {
            RequestCancellation(closeAfterCancellation: true);
            return;
        }
        Close();
    }

    private void WindowClosing(object? sender, CancelEventArgs e)
    {
        if (_operationInProgress)
        {
            e.Cancel = true;
            RequestCancellation(closeAfterCancellation: true);
            return;
        }
    }

    private void RequestCancellation(bool closeAfterCancellation)
    {
        _cancelRequestedByUser = true;
        _closeAfterCancellation |= closeAfterCancellation;
        OperationText.Text = LocalizationService.Get("TelemetryOperationCancelling");
        _operationCancellation?.Cancel();
    }

    private void WindowClosed(object? sender, EventArgs e) => Dispose();

    public void Dispose()
    {
        _telemetryTimer.Stop();
        _operationCancellation?.Cancel();
        _operationCancellation?.Dispose();
        _operationCancellation = null;
        GC.SuppressFinalize(this);
    }
}
