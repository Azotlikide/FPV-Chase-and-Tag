using System.ComponentModel;
using System.Windows;
using System.Windows.Input;
using FPVChaseAndTag.App.Infrastructure;
using FPVChaseAndTag.App.Services;
using FPVChaseAndTag.Updates;

namespace FPVChaseAndTag.App;

public partial class ApplicationUpdateWindow : Window, IDisposable
{
    private readonly ApplicationUpdateService _service;
    private readonly ApplicationReleaseInfo _release;
    private readonly Func<bool> _isMatchActive;
    private CancellationTokenSource? _operationCancellation;
    private bool _operationInProgress;
    private bool _installerStarted;
    private bool _cancelRequestedByUser;
    private bool _closeAfterCancellation;
    private bool _dismissVersionOnClose;

    internal ApplicationUpdateWindow(
        ApplicationUpdateService service,
        ApplicationReleaseInfo release,
        Func<bool> isMatchActive,
        bool previewMode = false)
    {
        InitializeComponent();
        _service = service;
        _release = release;
        _isMatchActive = isMatchActive;
        if (previewMode)
        {
            ShowActivated = false;
            IsHitTestVisible = false;
            AppearanceService.ApplyPreviewScale(this, 680, 510, 100);
        }
        else
        {
            AppearanceService.Register(this, 680, 510, Close);
        }
        VersionSummaryText.Text = $"{service.CurrentVersion}  →  {release.Version}";
        ReleaseTitleText.Text = release.Title;
        ApplyReleaseNotes(release.ReleaseNotes);
        Closing += WindowClosing;
        Closed += (_, _) => Dispose();
    }

    internal void SetDownloadingForPreview(double progressPercent)
    {
        OperationPanel.Visibility = Visibility.Visible;
        OperationText.Text = LocalizationService.Get("ApplicationUpdateDownloading");
        OperationProgress.Value = Math.Clamp(progressPercent, 0d, 100d);
        CancelButton.Visibility = Visibility.Visible;
        InstallButton.IsEnabled = false;
        LaterButton.IsEnabled = false;
    }

    internal void SetMatchActiveForPreview()
    {
        OperationPanel.Visibility = Visibility.Visible;
        OperationText.Text = LocalizationService.Get("ApplicationUpdateMatchActive");
        OperationProgress.Value = 0d;
        CancelButton.Visibility = Visibility.Collapsed;
    }

    private void DownloadAndInstall(object sender, RoutedEventArgs e) =>
        _ = AppExceptionBoundary.RunAsync(DownloadAndInstallAsync, AppExceptionOrigin.AsyncEvent);

    private async Task DownloadAndInstallAsync()
    {
        if (_operationInProgress)
        {
            return;
        }
        if (_isMatchActive())
        {
            OperationPanel.Visibility = Visibility.Visible;
            OperationText.Text = LocalizationService.Get("ApplicationUpdateMatchActive");
            return;
        }

        _operationInProgress = true;
        if (Owner is not null) Owner.IsEnabled = false;
        _cancelRequestedByUser = false;
        _closeAfterCancellation = false;
        InstallButton.IsEnabled = false;
        LaterButton.IsEnabled = false;
        CancelButton.IsEnabled = true;
        CancelButton.Visibility = Visibility.Visible;
        OperationPanel.Visibility = Visibility.Visible;
        OperationText.Text = LocalizationService.Get("ApplicationUpdateDownloading");
        OperationProgress.Value = 0;
        using var operationCancellation = new CancellationTokenSource(TimeSpan.FromMinutes(15));
        _operationCancellation = operationCancellation;
        var progress = new Progress<double>(value => OperationProgress.Value = Math.Clamp(value * 100d, 0d, 100d));
        try
        {
            var result = await _service.DownloadAndLaunchAsync(
                _release,
                progress,
                operationCancellation.Token);
            if (!result.Succeeded)
            {
                var errorKey = result.TechnicalReason switch
                {
                    "portable-installation-required" => "ApplicationUpdatePortableRequired",
                    { } reason when reason.Contains("launch-failed", StringComparison.Ordinal) => "ApplicationUpdateLaunchFailed",
                    _ => "ApplicationUpdateDownloadFailed",
                };
                OperationText.Text = LocalizationService.Get(errorKey);
                return;
            }

            if (_release.AssetName.EndsWith(".zip", StringComparison.Ordinal))
            {
                _ = PendingApplicationUpdateStore.Save(_release);
            }
            _installerStarted = true;
            OperationProgress.Value = 100;
            OperationText.Text = LocalizationService.Get("ApplicationUpdateInstallerStarted");
            await Task.Delay(300);
            Application.Current.Shutdown();
        }
        catch (OperationCanceledException)
        {
            OperationText.Text = LocalizationService.Get(
                _cancelRequestedByUser
                    ? "ApplicationUpdateCancelled"
                    : "ApplicationUpdateDownloadFailed");
        }
        finally
        {
            if (ReferenceEquals(_operationCancellation, operationCancellation))
            {
                _operationCancellation = null;
            }
            _operationInProgress = false;
            if (Owner is not null && !_installerStarted) Owner.IsEnabled = true;
            CancelButton.Visibility = Visibility.Collapsed;
            if (!_installerStarted)
            {
                InstallButton.IsEnabled = true;
                LaterButton.IsEnabled = true;
            }
            if (_closeAfterCancellation && !_installerStarted)
            {
                _closeAfterCancellation = false;
                _ = Dispatcher.BeginInvoke(new Action(Close));
            }
        }
    }

    private void CancelDownload(object sender, RoutedEventArgs e) => RequestCancellation(closeAfter: false);

    private void RequestCancellation(bool closeAfter)
    {
        if (!_operationInProgress || _operationCancellation is null)
        {
            return;
        }

        _cancelRequestedByUser = true;
        _closeAfterCancellation |= closeAfter;
        CancelButton.IsEnabled = false;
        OperationText.Text = LocalizationService.Get("ApplicationUpdateCancelling");
        _operationCancellation.Cancel();
    }

    private void ApplyReleaseNotes(ApplicationReleaseNotes? notes)
    {
        if (notes is not { HasContent: true } || notes.Changes.Count == 0)
        {
            ReleaseChangesText.Text = LocalizationService.Get("ApplicationUpdateNoReleaseNotes");
            ReleaseCurrentStatusText.Text = string.Empty;
            CurrentStatusPanel.Visibility = Visibility.Collapsed;
            return;
        }

        ReleaseChangesText.Text = FormatReleaseNotes(notes.Changes);
        ReleaseCurrentStatusText.Text = FormatReleaseNotes(notes.CurrentStatus);
        CurrentStatusPanel.Visibility = notes.CurrentStatus.Count == 0
            ? Visibility.Collapsed
            : Visibility.Visible;
    }

    private static string FormatReleaseNotes(IReadOnlyList<string> items) => string.Join(
        Environment.NewLine,
        items.Select(item => $"• {item}"));

    private void CloseWindow(object sender, RoutedEventArgs e)
    {
        if (_operationInProgress)
        {
            RequestCancellation(closeAfter: true);
            return;
        }
        Close();
    }

    private void DeferUpdate(object sender, RoutedEventArgs e)
    {
        if (_operationInProgress)
        {
            return;
        }

        _dismissVersionOnClose = true;
        Close();
    }

    private void TitleBarMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.LeftButton == MouseButtonState.Pressed)
        {
            DragMove();
        }
    }

    private void WindowClosing(object? sender, CancelEventArgs e)
    {
        if (_operationInProgress)
        {
            e.Cancel = true;
            RequestCancellation(closeAfter: true);
            return;
        }

        if (_dismissVersionOnClose && !_installerStarted)
        {
            var settings = LocalSettings.Load();
            LocalSettings.Save(settings with
            {
                DismissedApplicationUpdateVersion = _release.Version.ToString(),
            });
        }
    }

    public void Dispose()
    {
        _operationCancellation?.Cancel();
        _operationCancellation?.Dispose();
        _operationCancellation = null;
        GC.SuppressFinalize(this);
    }
}
