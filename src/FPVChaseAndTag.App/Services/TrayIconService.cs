using System.Drawing;
using System.Windows;
using Forms = System.Windows.Forms;

namespace FPVChaseAndTag.App.Services;

internal sealed class TrayIconService : IDisposable
{
    private readonly Window _window;
    private readonly Forms.NotifyIcon _icon;

    public TrayIconService(Window window)
    {
        _window = window;
        var menu = new Forms.ContextMenuStrip();
        menu.Items.Add("Open FPV Chase & Tag", null, (_, _) => Restore());
        menu.Items.Add("Exit", null, (_, _) => Application.Current.Shutdown());
        _icon = new Forms.NotifyIcon
        {
            Text = "FPV Chase & Tag",
            Icon = Icon.ExtractAssociatedIcon(Environment.ProcessPath!),
            ContextMenuStrip = menu,
        };
        _icon.DoubleClick += (_, _) => Restore();
    }

    public bool HideOnMinimize()
    {
        if (!LocalSettings.Load().MinimizeToSystemTray)
        {
            return false;
        }
        _icon.Visible = true;
        _window.Hide();
        return true;
    }

    private void Restore()
    {
        _window.Show();
        _window.WindowState = WindowState.Normal;
        _window.Activate();
        _icon.Visible = false;
    }

    public void Dispose()
    {
        _icon.Visible = false;
        _icon.Dispose();
    }
}
