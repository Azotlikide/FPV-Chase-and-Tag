using System.Windows;
using FPVChaseAndTag.App.Infrastructure;
using FPVChaseAndTag.App.Services;

namespace FPVChaseAndTag.App;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        AppExceptionBoundary.Initialize(this);
        LocalizationService.Initialize();
        AppearanceService.Initialize();
        if (e.Args.Length != 0)
        {
            // The primary product intentionally exposes no development,
            // simulation or validation command-line entry points.
            Shutdown(2);
            return;
        }
#if BUNDLED_WINDOWS_COMPONENTS
        // The first modal can be the only open window during startup.
        ShutdownMode = ShutdownMode.OnExplicitShutdown;
        var receipt = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "FPVChaseAndTag", "windows-components.json");
        if (!WindowsComponentTerms.Confirm(receipt, () => new WindowsComponentsWindow().ShowDialog() == true))
        {
            Shutdown();
            return;
        }
#endif
        var mainWindow = new MainWindow(persistSettings: true, roleAudio: new RoleAudioService());
        MainWindow = mainWindow;
        ShutdownMode = ShutdownMode.OnLastWindowClose;
        mainWindow.Show();
        if (ApplicationUpdateService.TryConsumeLatestPortableUpdateResult(out var updateResult) &&
            updateResult is not null)
        {
            _ = PendingApplicationUpdateStore.TryConsume(
                updateResult.TargetVersion,
                out var updateDetails);
            var resultWindow = new ApplicationUpdateResultWindow(updateResult, updateDetails)
            {
                Owner = mainWindow,
            };
            _ = resultWindow.ShowDialog();
        }
        if (LocalSettings.ConsumePendingLoadNotice() is { } notice)
        {
            var messageKey = notice.QuarantinePath is null
                ? "SettingsUnreadableMessage"
                : "SettingsQuarantinedMessage";
            _ = MessageBox.Show(
                mainWindow,
                LocalizationService.Get(messageKey),
                LocalizationService.Get("SettingsRecoveryTitle"),
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
        }
    }

}
