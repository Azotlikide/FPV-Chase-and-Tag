using System.Windows;
using FPVChaseAndTag.App.Services;

namespace FPVChaseAndTag.App;

internal partial class TelemetryConsentWindow : Window
{
    internal TelemetryConsentWindow(bool repair)
    {
        InitializeComponent();
        ConsentTitle.Text = LocalizationService.Get(repair ? "TelemetryRepairTitle" : "TelemetryInstallTitle");
        ActionDescription.Text = LocalizationService.Get(repair ? "TelemetryRepairConfirm" : "TelemetryInstallConfirm");
        AllowButton.Content = LocalizationService.Get(repair ? "TelemetryAuthorizeRepair" : "TelemetryAuthorizeInstall");
        AppearanceService.Register(this, 520, 320, Close);
        System.Windows.Input.KeyboardNavigation.SetTabNavigation(this, System.Windows.Input.KeyboardNavigationMode.Cycle);
    }

    private void Allow(object sender, RoutedEventArgs e) => DialogResult = true;

    private void Decline(object sender, RoutedEventArgs e) => DialogResult = false;
}
