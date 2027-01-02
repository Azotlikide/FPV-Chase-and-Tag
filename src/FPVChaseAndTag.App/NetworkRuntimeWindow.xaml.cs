using System.Windows;
using FPVChaseAndTag.App.Services;

namespace FPVChaseAndTag.App;

internal partial class NetworkRuntimeWindow : Window
{
    private readonly Func<bool> _isPresent;
    private readonly Func<bool> _openDownload;

    internal static bool EnsureAvailable(Window owner)
    {
        if (NetworkRuntime.IsPresent())
        {
            return true;
        }

        var prompt = new NetworkRuntimeWindow(NetworkRuntime.IsPresent, NetworkRuntime.OpenDownload) { Owner = owner };
        return prompt.ShowDialog() == true;
    }

    internal NetworkRuntimeWindow(Func<bool> isPresent, Func<bool> openDownload)
    {
        InitializeComponent();
        _isPresent = isPresent;
        _openDownload = openDownload;
        Address.Text = NetworkRuntime.DownloadUrl;
        AppearanceService.Register(this, 550, 266, Close);
    }

    private void Cancel(object sender, RoutedEventArgs e) => DialogResult = false;

    private void Download(object sender, RoutedEventArgs e)
    {
        var opened = _openDownload();
        Address.Visibility = opened ? Visibility.Collapsed : Visibility.Visible;
        Hint.Text = LocalizationService.Get(opened ? "NetworkRuntimeOpened" : "NetworkRuntimeBrowserError");
    }

    private void CheckAgain(object sender, RoutedEventArgs e)
    {
        if (_isPresent())
        {
            DialogResult = true;
            return;
        }
        Address.Visibility = Visibility.Collapsed;
        Hint.Text = LocalizationService.Get("NetworkRuntimeMissing");
    }
}
