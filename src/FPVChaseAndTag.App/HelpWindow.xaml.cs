using System.Windows;
using System.Windows.Input;
using FPVChaseAndTag.App.Services;

namespace FPVChaseAndTag.App;

public partial class HelpWindow : Window
{
    public HelpWindow()
    {
        InitializeComponent();
        AppearanceService.Register(this, 760, 620, Close);
    }

    private void CloseClicked(object sender, RoutedEventArgs e) => Close();
    private void TitleBarMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.LeftButton == MouseButtonState.Pressed) DragMove();
    }
}
