using System.Windows;
using FPVChaseAndTag.App.ViewModels;

namespace FPVChaseAndTag.App.Services;

internal sealed class HudEditorCoordinator(MainViewModel mainViewModel) : IDisposable
{
    private readonly MainViewModel _mainViewModel = mainViewModel;
    private HudEditorWindow? _window;
    private SettingsWindow? _returnToSettings;
    private bool _disposed;

    public void Open(SettingsWindow? returnToSettings = null)
    {
        if (_disposed)
        {
            return;
        }

        if (returnToSettings is { IsLoaded: true })
        {
            _returnToSettings = returnToSettings;
            returnToSettings.Hide();
        }

        if (_window is { IsLoaded: true } existing)
        {
            if (existing.WindowState == WindowState.Minimized)
            {
                existing.WindowState = WindowState.Normal;
            }
            existing.Show();
            existing.Activate();
            return;
        }

        _window = new HudEditorWindow(_mainViewModel);
        _window.Closed += EditorClosed;
        _window.Show();
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _returnToSettings = null;
        if (_window is not null)
        {
            _window.Closed -= EditorClosed;
            _window.Close();
            _window = null;
        }
    }

    private void EditorClosed(object? sender, EventArgs e)
    {
        if (_window is not null)
        {
            _window.Closed -= EditorClosed;
            _window = null;
        }

        _mainViewModel.RefreshHudVisibilitySummary();
        var settings = _returnToSettings;
        _returnToSettings = null;
        if (!_disposed && settings is { IsLoaded: true })
        {
            settings.SelectPage("interface");
            settings.Show();
            settings.Activate();
        }
    }
}
