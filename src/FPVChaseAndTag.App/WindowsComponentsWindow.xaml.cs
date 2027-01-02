using System.Windows;
using System.Windows.Input;
using FPVChaseAndTag.App.Services;

namespace FPVChaseAndTag.App;

internal partial class WindowsComponentsWindow : Window
{
    internal WindowsComponentsWindow()
    {
        InitializeComponent();
        TermsText.Text = WindowsComponentTerms.Text;
        AppearanceService.Register(this, 560, 496, Close);
        KeyboardNavigation.SetTabNavigation(this, KeyboardNavigationMode.Cycle);
    }

    private void Agree(object sender, RoutedEventArgs e) => DialogResult = true;

    private void Decline(object sender, RoutedEventArgs e) => DialogResult = false;
}
