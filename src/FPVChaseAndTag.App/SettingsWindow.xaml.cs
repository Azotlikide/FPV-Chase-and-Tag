using System.IO;
using System.Diagnostics;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using FPVChaseAndTag.App.Infrastructure;
using FPVChaseAndTag.App.Services;
using FPVChaseAndTag.App.ViewModels;
using FPVChaseAndTag.Core.Gameplay;
using FPVChaseAndTag.Installation;
using Microsoft.Win32;
using FPVChaseAndTag.Updates;

namespace FPVChaseAndTag.App;

public partial class SettingsWindow : Window
{
    private readonly MainViewModel _mainViewModel;
    private readonly Action _openTelemetry;
    private readonly Func<Task<ApplicationUpdateCheckResult>> _checkForUpdates;
    private readonly Func<Task<GitHubDeviceChallenge?>> _beginGitHubSignIn;
    private readonly Func<GitHubDeviceChallenge, CancellationToken, Task<ApplicationUpdateCheckResult>> _completeGitHubSignIn;
    private readonly Action _disconnectGitHub;
    private readonly Func<bool> _hasGitHubAccess;
    private readonly bool _canConnectGitHub;
    private readonly Action _openHudEditor;
    private CancellationTokenSource? _signInCancellation;
    private readonly bool _updatesConfigured;
    private readonly string _currentApplicationVersion;
    private readonly bool _previewMode;
    private bool CanSavePreferences => !_previewMode && _mainViewModel.PersistsSettings;
    private bool _loading = true;
    private ApplicationUpdateCheckResult? _lastUpdateResult;

    public SettingsWindow(
        MainViewModel mainViewModel,
        Action openTelemetry,
        Func<Task<ApplicationUpdateCheckResult>>? checkForUpdates = null,
        bool updatesConfigured = false,
        string? currentApplicationVersion = null,
        ApplicationUpdateCheckResult? lastUpdateResult = null,
        bool previewMode = false,
        Func<Task<GitHubDeviceChallenge?>>? beginGitHubSignIn = null,
        Func<GitHubDeviceChallenge, CancellationToken, Task<ApplicationUpdateCheckResult>>? completeGitHubSignIn = null,
        Action? disconnectGitHub = null,
        Func<bool>? hasGitHubAccess = null,
        bool canConnectGitHub = false,
        Action? openHudEditor = null)
    {
        InitializeComponent();
        _mainViewModel = mainViewModel;
        _openTelemetry = openTelemetry;
        _checkForUpdates = checkForUpdates ?? (() => Task.FromResult(new ApplicationUpdateCheckResult(ApplicationUpdateState.NotConfigured)));
        _beginGitHubSignIn = beginGitHubSignIn ?? (() => Task.FromResult<GitHubDeviceChallenge?>(null));
        _completeGitHubSignIn = completeGitHubSignIn ?? ((_, _) => Task.FromResult(new ApplicationUpdateCheckResult(ApplicationUpdateState.AuthenticationRequired)));
        _disconnectGitHub = disconnectGitHub ?? (() => { });
        _hasGitHubAccess = hasGitHubAccess ?? (() => false);
        _canConnectGitHub = canConnectGitHub;
        _openHudEditor = openHudEditor ?? (() => { });
        _updatesConfigured = updatesConfigured;
        _lastUpdateResult = lastUpdateResult;
        _previewMode = previewMode;
        _currentApplicationVersion = string.IsNullOrWhiteSpace(currentApplicationVersion)
            ? "—"
            : currentApplicationVersion;
        ApplicationVersionFooterText.Text = _currentApplicationVersion == "—"
            ? _currentApplicationVersion
            : $"v{_currentApplicationVersion}";
        DataContext = mainViewModel;
        if (_previewMode)
        {
            // Preview rendering must not subscribe to DPI, placement or
            // persisted-scale callbacks. Those callbacks are correct for an
            // interactive window, but a late callback can otherwise race the
            // final screenshot in a headless packaging process.
            ShowActivated = false;
            IsHitTestVisible = false;
            AppearanceService.ApplyPreviewScale(this, 920, 680, 100);
        }
        else
        {
            AppearanceService.Register(this, 920, 680, Close);
        }
        LoadPreferences();
        ShowPage(GeneralNav);
        RefreshTelemetryStatus();
        if (_previewMode)
        {
            ClearRunReportsForPreview();
        }
        else
        {
            RefreshReports();
        }
        _loading = false;
    }

    internal void SelectPage(string page)
    {
        var button = page switch
        {
            "game-rules" => GameRulesNav,
            "interface" => InterfaceNav,
            "audio" => AudioNav,
            "telemetry" => TelemetryNav,
            "updates" => UpdatesNav,
            "diagnostics" => DiagnosticsNav,
            _ => GeneralNav,
        };
        ShowPage(button);
    }

    internal void SetScaleForPreview(int scale)
    {
        _loading = true;
        ScaleCombo.SelectedItem = ScaleCombo.Items.OfType<ComboBoxItem>()
            .First(item => Equals(item.Tag, scale.ToString(CultureInfo.InvariantCulture)));
        _loading = false;
        if (!CanSavePreferences)
        {
            AppearanceService.ApplyPreviewScale(this, 920, 680, scale);
        }
        else
        {
            var settings = LocalSettings.Load();
            AppearanceService.Apply(settings with { InterfaceScalePercent = scale });
        }
    }

    internal void ScrollAudioToBottomForPreview() => AudioScrollViewer.ScrollToEnd();

    internal void ScrollGameRulesToTopForPreview() => GameRulesScrollViewer.ScrollToTop();

    internal void ScrollGameRulesToBottomForPreview() => GameRulesScrollViewer.ScrollToEnd();

    protected override void OnClosed(EventArgs e)
    {
        _signInCancellation?.Cancel();
        base.OnClosed(e);
    }

    internal void ClearRunReportsForPreview()
    {
        RunReportList.ItemsSource = null;
        RunReportList.Items.Clear();
        RunReportList.ItemsSource = Array.Empty<RunReportEntry>();
        RunReportList.SelectedItem = null;
        ExportRunButton.IsEnabled = false;
        RunReportList.UpdateLayout();
    }

    private void LoadPreferences()
    {
        var settings = CanSavePreferences ? LocalSettings.Load() : new LocalSettings();
        ScaleCombo.SelectedItem = ScaleCombo.Items.OfType<ComboBoxItem>().First(item => Equals(item.Tag, settings.InterfaceScalePercent.ToString(CultureInfo.InvariantCulture)));
        LoadDisplayOptions(settings.OverlayDisplayId);
        MinimizeTrayToggle.IsChecked = settings.MinimizeToSystemTray;
        RememberModeToggle.IsChecked = settings.RememberLastSessionMode;
        ReduceMotionToggle.IsChecked = settings.ReduceMotion;
        _mainViewModel.RefreshHudVisibilitySummary();
        EvaderSoundCombo.ItemsSource = RoleSoundCatalog.Options;
        HunterSoundCombo.ItemsSource = RoleSoundCatalog.Options;
        VictorySoundCombo.ItemsSource = MatchResultSoundCatalog.VictoryOptions;
        DefeatSoundCombo.ItemsSource = MatchResultSoundCatalog.DefeatOptions;
        EvaderSoundCombo.SelectedValue = settings.EvaderRoleSoundId;
        HunterSoundCombo.SelectedValue = settings.HunterRoleSoundId;
        VictorySoundCombo.SelectedValue = settings.VictorySoundId;
        DefeatSoundCombo.SelectedValue = settings.DefeatSoundId;
        SoundSyncToggle.IsChecked = settings.SynchronizeRoleSounds;
        MasterVolumeSlider.Value = settings.MasterVolumePercent;
        EvaderSoundVolumeSlider.Value = settings.EvaderRoleSoundVolumePercent;
        HunterSoundVolumeSlider.Value = settings.HunterRoleSoundVolumePercent;
        VictorySoundVolumeSlider.Value = settings.VictorySoundVolumePercent;
        DefeatSoundVolumeSlider.Value = settings.DefeatSoundVolumePercent;
        UpdateAudioVolumeTexts();
        DetailedDiagnosticsToggle.IsChecked = settings.RecordDetailedDiagnostics;
        ShareSteamProfileToggle.IsChecked = settings.ShareSteamProfileWithPeers;
        SaveRunsToggle.IsChecked = settings.SaveRunReports;
        CheckForUpdatesToggle.IsChecked = settings.CheckForApplicationUpdates;
        RefreshApplicationUpdateStatus();
    }

    private void Navigate(object sender, RoutedEventArgs e) => ShowPage((Button)sender);

    private void ShowPage(Button selected)
    {
        var navigation = new[] { GeneralNav, GameRulesNav, InterfaceNav, AudioNav, TelemetryNav, UpdatesNav, DiagnosticsNav };
        foreach (var button in navigation)
        {
            var isSelected = ReferenceEquals(button, selected);
            button.Tag = isSelected ? "selected" : null;
            var background = (System.Windows.Media.Brush)FindResource(
                isSelected ? "SelectedSurfaceBrush" : "ActionSurfaceBrush");
            button.Background = background;
            button.ApplyTemplate();
            if (button.Template.FindName("ButtonSurface", button) is System.Windows.Shapes.Rectangle surface)
            {
                surface.Fill = background;
            }
        }
        GeneralPage.Visibility = ReferenceEquals(selected, GeneralNav) ? Visibility.Visible : Visibility.Collapsed;
        GameRulesPage.Visibility = ReferenceEquals(selected, GameRulesNav) ? Visibility.Visible : Visibility.Collapsed;
        InterfacePage.Visibility = ReferenceEquals(selected, InterfaceNav) ? Visibility.Visible : Visibility.Collapsed;
        AudioPage.Visibility = ReferenceEquals(selected, AudioNav) ? Visibility.Visible : Visibility.Collapsed;
        TelemetryPage.Visibility = ReferenceEquals(selected, TelemetryNav) ? Visibility.Visible : Visibility.Collapsed;
        UpdatesPage.Visibility = ReferenceEquals(selected, UpdatesNav) ? Visibility.Visible : Visibility.Collapsed;
        DiagnosticsPage.Visibility = ReferenceEquals(selected, DiagnosticsNav) ? Visibility.Visible : Visibility.Collapsed;
        if (ReferenceEquals(selected, TelemetryNav)) RefreshTelemetryStatus();
        if (ReferenceEquals(selected, DiagnosticsNav))
        {
            if (_previewMode)
            {
                ClearRunReportsForPreview();
            }
            else
            {
                RefreshReports();
            }
        }
        if (ReferenceEquals(selected, UpdatesNav))
        {
            RefreshApplicationUpdateStatus();
            if (_lastUpdateResult is null && !_previewMode)
                CheckForApplicationUpdates(this, new RoutedEventArgs());
        }
    }

    private void GeneralPreferenceChanged(object sender, RoutedEventArgs e)
    {
        if (_loading || !CanSavePreferences) return;
        var settings = LocalSettings.Load();
        LocalSettings.Save(settings with { MinimizeToSystemTray = MinimizeTrayToggle.IsChecked == true, RememberLastSessionMode = RememberModeToggle.IsChecked == true });
    }

    private void RematchAutoReturnChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loading || !CanSavePreferences || sender is not ComboBox { SelectedItem: int seconds } || !_mainViewModel.SettingsEditable)
        {
            return;
        }

        _mainViewModel.RematchAutoReturnSeconds = seconds;
        var settings = LocalSettings.Load();
        LocalSettings.Save(settings with
        {
            RematchAutoReturnSeconds = _mainViewModel.RematchAutoReturnSeconds,
        });
    }

    private void InterfacePreferenceChanged(object sender, RoutedEventArgs e)
    {
        if (_loading || !CanSavePreferences || ScaleCombo.SelectedItem is not ComboBoxItem { Tag: string scaleText } || !int.TryParse(scaleText, out var scale)) return;
        var settings = LocalSettings.Load() with
        {
            InterfaceScalePercent = scale,
            ReduceMotion = ReduceMotionToggle.IsChecked == true,
            OverlayDisplayId = OverlayDisplayCombo.SelectedValue as string ?? string.Empty,
        };
        LocalSettings.Save(settings);
        AppearanceService.Apply(settings);
        _mainViewModel.RefreshAnimationPreference();
        _mainViewModel.RefreshOverlayPlacement();
    }

    private void OpenHudEditor(object sender, RoutedEventArgs e)
    {
        if (!_previewMode)
        {
            _openHudEditor();
        }
    }

    private void AudioSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loading)
        {
            return;
        }

        if (ReferenceEquals(sender, EvaderSoundCombo) && SoundSyncToggle.IsChecked == true)
        {
            _loading = true;
            HunterSoundCombo.SelectedValue = EvaderSoundCombo.SelectedValue;
            _loading = false;
        }
        SaveAudioPreferences();
    }

    private void AudioSyncChanged(object sender, RoutedEventArgs e)
    {
        if (_loading)
        {
            return;
        }

        if (SoundSyncToggle.IsChecked == true)
        {
            _loading = true;
            HunterSoundCombo.SelectedValue = EvaderSoundCombo.SelectedValue;
            _loading = false;
        }
        SaveAudioPreferences();
    }

    private void AudioVolumeChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        UpdateAudioVolumeTexts();
        if (!_loading)
        {
            SaveAudioPreferences();
        }
    }

    private void PreviewEvaderSound(object sender, RoutedEventArgs e) =>
        _mainViewModel.PreviewRoleSound(PlayerRole.Evader, SaveAudioPreferences());

    private void PreviewHunterSound(object sender, RoutedEventArgs e) =>
        _mainViewModel.PreviewRoleSound(PlayerRole.Hunter, SaveAudioPreferences());

    private void PreviewVictorySound(object sender, RoutedEventArgs e) =>
        _mainViewModel.PreviewResultSound(MatchResultSoundCue.Victory, SaveAudioPreferences());

    private void PreviewDefeatSound(object sender, RoutedEventArgs e) =>
        _mainViewModel.PreviewResultSound(MatchResultSoundCue.Defeat, SaveAudioPreferences());

    private LocalSettings SaveAudioPreferences()
    {
        if (!CanSavePreferences)
        {
            return new LocalSettings();
        }
        var current = LocalSettings.Load();
        var evaderSoundId = EvaderSoundCombo.SelectedValue as string ?? RoleSoundCatalog.DefaultSoundId;
        var synchronized = SoundSyncToggle.IsChecked == true;
        var settings = current with
        {
            MasterVolumePercent = RoundedVolume(MasterVolumeSlider),
            EvaderRoleSoundVolumePercent = RoundedVolume(EvaderSoundVolumeSlider),
            HunterRoleSoundVolumePercent = RoundedVolume(HunterSoundVolumeSlider),
            VictorySoundVolumePercent = RoundedVolume(VictorySoundVolumeSlider),
            DefeatSoundVolumePercent = RoundedVolume(DefeatSoundVolumeSlider),
            EvaderRoleSoundId = evaderSoundId,
            HunterRoleSoundId = synchronized
                ? evaderSoundId
                : HunterSoundCombo.SelectedValue as string ?? RoleSoundCatalog.DefaultSoundId,
            VictorySoundId = VictorySoundCombo.SelectedValue as string ?? MatchResultSoundCatalog.DefaultVictorySoundId,
            DefeatSoundId = DefeatSoundCombo.SelectedValue as string ?? MatchResultSoundCatalog.DefaultDefeatSoundId,
            SynchronizeRoleSounds = synchronized,
        };
        LocalSettings.Save(settings);
        return settings;
    }

    private void UpdateAudioVolumeTexts()
    {
        if (MasterVolumeValue is null)
        {
            return;
        }

        MasterVolumeValue.Text = FormatVolume(MasterVolumeSlider);
        EvaderSoundVolumeValue.Text = FormatVolume(EvaderSoundVolumeSlider);
        HunterSoundVolumeValue.Text = FormatVolume(HunterSoundVolumeSlider);
        VictorySoundVolumeValue.Text = FormatVolume(VictorySoundVolumeSlider);
        DefeatSoundVolumeValue.Text = FormatVolume(DefeatSoundVolumeSlider);
    }

    private static int RoundedVolume(Slider slider) =>
        Math.Clamp((int)Math.Round(slider.Value, MidpointRounding.AwayFromZero), 0, 100);

    private static string FormatVolume(Slider slider) => $"{RoundedVolume(slider)}%";

    private void DiagnosticsPreferenceChanged(object sender, RoutedEventArgs e)
    {
        if (_loading || !CanSavePreferences) return;
        _mainViewModel.DiagnosticCaptureEnabled = DetailedDiagnosticsToggle.IsChecked == true;
        var settings = LocalSettings.Load();
        LocalSettings.Save(settings with { RecordDetailedDiagnostics = DetailedDiagnosticsToggle.IsChecked == true, SaveRunReports = SaveRunsToggle.IsChecked == true });
    }

    private void SteamProfileSharingChanged(object sender, RoutedEventArgs e)
    {
        if (_loading || !CanSavePreferences)
        {
            return;
        }

        var enabled = ShareSteamProfileToggle.IsChecked == true;
        _mainViewModel.ShareSteamProfileWithPeers = enabled;
        var settings = LocalSettings.Load();
        LocalSettings.Save(settings with { ShareSteamProfileWithPeers = enabled });
    }

    private void RefreshTelemetryStatus()
    {
        var status = _previewMode
            ? new TelemetryInstallationStatus(TelemetryInstallationState.NotInstalled, null, null, GameIsRunning: false)
            : TelemetryInstallationManager.GetStatus();
        TelemetryStateText.Text = LocalizationService.Get(status.State switch
        {
            TelemetryInstallationState.Ready => "TelemetryInstalled",
            TelemetryInstallationState.UpdateAvailable => "TelemetryUpdateAvailable",
            TelemetryInstallationState.NeedsRepair => "TelemetryNeedsRepair",
            TelemetryInstallationState.CompatibilityReviewRequired => "TelemetryCompatibilityReview",
            _ => "TelemetryNotInstalled",
        });
        TelemetryVersionText.Text = $"{LocalizationService.Get("SettingsVersionLabel")}: {status.InstalledVersion ?? TelemetryInstallationManager.CurrentInstallerVersion}";
    }

    private void OpenTelemetry(object sender, RoutedEventArgs e) => _openTelemetry();

    private void ApplicationUpdatePreferenceChanged(object sender, RoutedEventArgs e)
    {
        if (_loading || !CanSavePreferences)
        {
            return;
        }
        var settings = LocalSettings.Load();
        LocalSettings.Save(settings with
        {
            CheckForApplicationUpdates = CheckForUpdatesToggle.IsChecked == true,
        });
    }

    private void CheckForApplicationUpdates(object sender, RoutedEventArgs e) =>
        _ = AppExceptionBoundary.RunAsync(CheckForApplicationUpdatesAsync, AppExceptionOrigin.AsyncEvent);

    private async Task CheckForApplicationUpdatesAsync()
    {
        CheckForUpdatesButton.IsEnabled = false;
        ApplicationUpdateStatusText.Text = LocalizationService.Get("ApplicationUpdateChecking");
        try
        {
            _lastUpdateResult = await _checkForUpdates();
        }
        catch (Exception exception) when (exception is System.Net.Http.HttpRequestException or IOException or InvalidOperationException)
        {
            _lastUpdateResult = new(ApplicationUpdateState.Offline);
        }
        finally
        {
            CheckForUpdatesButton.IsEnabled = true;
            RefreshApplicationUpdateStatus();
        }
    }

    private void ConnectGitHub(object sender, RoutedEventArgs e) =>
        _ = AppExceptionBoundary.RunAsync(ConnectGitHubAsync, AppExceptionOrigin.AsyncEvent);

    private async Task ConnectGitHubAsync()
    {
        if (_signInCancellation is not null) return;
        var cancellation = new CancellationTokenSource();
        _signInCancellation = cancellation;
        ConnectGitHubButton.IsEnabled = false;
        ApplicationUpdateStatusText.Text = LocalizationService.Get("ApplicationUpdateChecking");
        try
        {
            var challenge = await _beginGitHubSignIn();
            if (challenge is null)
            {
                _lastUpdateResult = new(ApplicationUpdateState.AuthenticationRequired, TechnicalReason: "github-app-not-configured");
                return;
            }
            GitHubDeviceCodeText.Text = challenge.UserCode;
            GitHubDeviceCodeText.Visibility = Visibility.Visible;
            GitHubDeviceInstructionsText.Visibility = Visibility.Visible;
            ApplicationUpdateStatusText.Text = LocalizationService.Get("ApplicationUpdateWaitingForGitHub");
            try
            {
                _ = Process.Start(new ProcessStartInfo(challenge.VerificationUri.AbsoluteUri) { UseShellExecute = true });
            }
            catch (Exception exception) when (exception is System.ComponentModel.Win32Exception or InvalidOperationException)
            {
                // The verification URL remains visible for manual opening.
            }
            _lastUpdateResult = await _completeGitHubSignIn(challenge, cancellation.Token);
            if (_lastUpdateResult.State is ApplicationUpdateState.Available or ApplicationUpdateState.UpToDate)
                _lastUpdateResult = await _checkForUpdates();
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
        {
            _lastUpdateResult = new(ApplicationUpdateState.AuthenticationRequired);
        }
        catch (OperationCanceledException)
        {
            _lastUpdateResult = new(ApplicationUpdateState.Offline);
        }
        catch (Exception exception) when (exception is System.Net.Http.HttpRequestException or IOException or InvalidOperationException)
        {
            _lastUpdateResult = new(ApplicationUpdateState.Offline);
        }
        finally
        {
            GitHubDeviceCodeText.Visibility = Visibility.Collapsed;
            GitHubDeviceInstructionsText.Visibility = Visibility.Collapsed;
            _signInCancellation = null;
            cancellation.Dispose();
            RefreshApplicationUpdateStatus();
        }
    }

    private void DisconnectGitHub(object sender, RoutedEventArgs e)
    {
        _signInCancellation?.Cancel();
        _disconnectGitHub();
        _lastUpdateResult = new(ApplicationUpdateState.AuthenticationRequired);
        RefreshApplicationUpdateStatus();
    }

    private void RefreshApplicationUpdateStatus()
    {
        if (ApplicationUpdateVersionText is null)
        {
            return;
        }
        ApplicationUpdateVersionText.Text = $"{LocalizationService.Get("ApplicationUpdatesCurrentVersion")}: {_currentApplicationVersion}";
        GitHubAccessPanel.Visibility = _lastUpdateResult?.State == ApplicationUpdateState.AuthenticationRequired || _hasGitHubAccess()
            ? Visibility.Visible : Visibility.Collapsed;
        ConnectGitHubButton.IsEnabled = _canConnectGitHub && _signInCancellation is null;
        ConnectGitHubButton.Visibility = _hasGitHubAccess() && _lastUpdateResult?.State != ApplicationUpdateState.AuthenticationRequired
            ? Visibility.Collapsed : Visibility.Visible;
        if (_signInCancellation is not null) return;
        DisconnectGitHubButton.Visibility = _hasGitHubAccess() ? Visibility.Visible : Visibility.Collapsed;
        LatestReleaseButton.Visibility = _lastUpdateResult?.Release is null ? Visibility.Collapsed : Visibility.Visible;
        ApplicationUpdateLatestText.Text = _lastUpdateResult?.Release is { } release
            ? $"{LocalizationService.Get("ApplicationUpdatesLatestRelease")}: {release.Version} — {release.Title}"
            : LocalizationService.Get("ApplicationUpdatesLatestUnknown");
        var key = _lastUpdateResult?.State switch
        {
            _ when _lastUpdateResult?.TechnicalReason == "match-active" => "ApplicationUpdateMatchActive",
            ApplicationUpdateState.Available => "ApplicationUpdateAvailable",
            ApplicationUpdateState.UpToDate => "ApplicationUpdateUpToDate",
            ApplicationUpdateState.RateLimited => "ApplicationUpdateRateLimited",
            ApplicationUpdateState.InvalidRelease => "ApplicationUpdateInvalidRelease",
            ApplicationUpdateState.AuthenticationRequired => "ApplicationUpdateAuthenticationRequired",
            ApplicationUpdateState.Offline => "ApplicationUpdateOffline",
            ApplicationUpdateState.NotConfigured => "ApplicationUpdatesNotConfigured",
            _ => _updatesConfigured ? "ApplicationUpdatesConfigured" : "ApplicationUpdatesNotConfigured",
        };
        ApplicationUpdateStatusText.Text = LocalizationService.Get(key);
    }

    private void OpenLatestApplicationRelease(object sender, RoutedEventArgs e)
    {
        if (_lastUpdateResult?.Release is not { } release) return;
        try
        {
            _ = Process.Start(new ProcessStartInfo(release.ReleasePage.AbsoluteUri) { UseShellExecute = true });
        }
        catch (Exception exception) when (exception is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            ApplicationUpdateStatusText.Text = LocalizationService.Get("ApplicationUpdateOpenReleaseFailed");
        }
    }
    private void RefreshRunReports(object sender, RoutedEventArgs e) => RefreshReports();
    private void RefreshReports() => RunReportList.ItemsSource = RunReportArchiveService.List();
    private void RunReportSelected(object sender, SelectionChangedEventArgs e) => ExportRunButton.IsEnabled = RunReportList.SelectedItem is RunReportEntry;

    private void ExportSelectedRun(object sender, RoutedEventArgs e)
    {
        if (RunReportList.SelectedItem is not RunReportEntry report) return;
        var dialog = new SaveFileDialog { FileName = report.FileName, Filter = "JSON (*.json)|*.json", AddExtension = true, DefaultExt = ".json" };
        if (dialog.ShowDialog(this) != true) return;
        try { RunReportArchiveService.Export(report, dialog.FileName); }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidOperationException)
        { MessageBox.Show(this, LocalizationService.Get("SettingsExportRunFailed"), LocalizationService.Get("ApplicationSettings"), MessageBoxButton.OK, MessageBoxImage.Warning); }
    }

    private void LoadDisplayOptions(string selectedId)
    {
        var wasLoading = _loading;
        _loading = true;
        OverlayDisplayCombo.ItemsSource = OverlayDisplayService.GetOptions();
        OverlayDisplayCombo.SelectedValue = OverlayDisplayCombo.Items.Cast<OverlayDisplayOption>()
            .Any(option => string.Equals(option.Id, selectedId, StringComparison.OrdinalIgnoreCase))
            ? selectedId
            : string.Empty;
        _loading = wasLoading;
    }
    private void TitleBarMouseLeftButtonDown(object sender, MouseButtonEventArgs e) { if (e.LeftButton == MouseButtonState.Pressed) DragMove(); }
    private void CloseWindow(object sender, RoutedEventArgs e) => Close();
}
