using FPVChaseAndTag.App.ViewModels;

namespace FPVChaseAndTag.App.Services;

public sealed class OverlayService : IDisposable
{
    private OverlayWindow? _window;
    private bool _externalEditSessionActive;

    public OverlayViewModel ViewModel { get; } = new();

    public event EventHandler? EditModeCompleted;

    internal event EventHandler<OverlayDraftLayoutChangedEventArgs>? DraftLayoutChanged;

    internal event EventHandler<OverlaySelectedWidgetChangedEventArgs>? SelectedWidgetChanged;

    internal event EventHandler<OverlayWidgetDragCompletedEventArgs>? WidgetDragCompleted;

    public bool IsVisible => _window?.IsVisible == true;

    public void Show()
    {
        if (_window is null)
        {
            _window = new OverlayWindow
            {
                DataContext = ViewModel,
            };
            _window.EditModeCompleted += WindowEditModeCompleted;
            _window.DraftLayoutChanged += WindowDraftLayoutChanged;
            _window.SelectedWidgetChanged += WindowSelectedWidgetChanged;
            _window.WidgetDragCompleted += WindowWidgetDragCompleted;
            _window.Closed += WindowClosed;
        }

        _window.Show();
        _window.RepositionToTarget();
        if (!_externalEditSessionActive)
        {
            _window.SetEditMode(ViewModel.IsEditMode);
        }
    }

    public void Hide() => _window?.Hide();

    public void Reposition() => _window?.RepositionToTarget();

    public void ReloadLayout() => _window?.ReloadLayout();

    public void SetEditMode(bool enabled)
    {
        ViewModel.IsEditMode = enabled;
        _window?.SetEditMode(enabled);
    }

    internal void BeginEditSession(OverlayLayout draft, OverlayScene scene, string? selectedWidgetId = null)
    {
        _externalEditSessionActive = true;
        ViewModel.IsEditMode = true;
        _window?.BeginEditSession(draft, scene, selectedWidgetId);
    }

    internal void SetDraftLayout(OverlayLayout draft) => _window?.SetDraftLayout(draft);

    internal void SetEditorScene(OverlayScene scene) => _window?.SetEditorScene(scene);

    internal void SelectWidget(string? widgetId) => _window?.SelectWidget(widgetId);

    internal void EndEditSession(OverlayLayout? restoredLayout = null)
    {
        _externalEditSessionActive = false;
        ViewModel.IsEditMode = false;
        _window?.EndEditSession(restoredLayout);
    }

    internal IReadOnlyList<OverlayWidgetCanvasBounds> GetWidgetCanvasBounds() =>
        _window?.GetWidgetCanvasBounds() ?? [];

    internal bool NudgeSelectedWidget(double horizontalDip, double verticalDip) =>
        _window?.NudgeSelectedWidget(horizontalDip, verticalDip) == true;

    public void Dispose()
    {
        if (_window is not null)
        {
            _window.EditModeCompleted -= WindowEditModeCompleted;
            _window.DraftLayoutChanged -= WindowDraftLayoutChanged;
            _window.SelectedWidgetChanged -= WindowSelectedWidgetChanged;
            _window.WidgetDragCompleted -= WindowWidgetDragCompleted;
            _window.Closed -= WindowClosed;
        }
        _window?.Close();
        _window = null;
        _externalEditSessionActive = false;
        ViewModel.Dispose();
        GC.SuppressFinalize(this);
    }

    private void WindowEditModeCompleted(object? sender, EventArgs e)
    {
        ViewModel.IsEditMode = false;
        EditModeCompleted?.Invoke(this, EventArgs.Empty);
    }

    private void WindowDraftLayoutChanged(object? sender, OverlayDraftLayoutChangedEventArgs e) =>
        DraftLayoutChanged?.Invoke(this, e);

    private void WindowSelectedWidgetChanged(object? sender, OverlaySelectedWidgetChangedEventArgs e) =>
        SelectedWidgetChanged?.Invoke(this, e);

    private void WindowWidgetDragCompleted(object? sender, OverlayWidgetDragCompletedEventArgs e) =>
        WidgetDragCompleted?.Invoke(this, e);

    private void WindowClosed(object? sender, EventArgs e)
    {
        if (_window is not null)
        {
            _window.EditModeCompleted -= WindowEditModeCompleted;
            _window.DraftLayoutChanged -= WindowDraftLayoutChanged;
            _window.SelectedWidgetChanged -= WindowSelectedWidgetChanged;
            _window.WidgetDragCompleted -= WindowWidgetDragCompleted;
            _window.Closed -= WindowClosed;
            _window = null;
        }
    }
}
