using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using FPVChaseAndTag.App.Services;
using FPVChaseAndTag.App.ViewModels;

namespace FPVChaseAndTag.App;

public partial class HudEditorWindow : Window, IDisposable
{
    private readonly HudEditorViewModel _viewModel;
    private readonly bool _previewMode;
    private HudEditorWindowPlacementService? _placement;
    private bool _closeRequested;
    private bool _disposed;
    private bool _scrollContentForPreview;

    internal HudEditorWindow(MainViewModel mainViewModel, bool previewMode = false)
    {
        InitializeComponent();
        _previewMode = previewMode;
        _viewModel = new HudEditorViewModel(mainViewModel, previewMode);
        DataContext = _viewModel;

        if (previewMode)
        {
            Topmost = false;
            ShowActivated = false;
            WindowStartupLocation = WindowStartupLocation.Manual;
        }
        else
        {
            var anchor = Application.Current?.MainWindow ?? this;
            _placement = new HudEditorWindowPlacementService(this, anchor, ScaleRoot);
        }

        Loaded += WindowLoaded;
        Closing += WindowClosing;
        Closed += WindowClosed;
        PreviewKeyDown += WindowPreviewKeyDown;
    }

    internal FrameworkElement PreviewContent => ScaleRoot;

    internal FrameworkElement CloseButtonForPreview => HudEditorCloseCaptionButton;

    internal void SelectSceneForPreview(OverlayScene scene) => _viewModel.SelectScene(scene);

    internal void SelectWidgetForPreview(string widgetId) => _viewModel.SelectWidget(widgetId);

    internal void SetOverlapCountForPreview(int overlapCount) => _viewModel.OverlapCount = overlapCount;

    internal void ShowPersistenceErrorForPreview(string message) => _viewModel.ShowPersistenceError(message);

    internal void ShowResetConfirmationForPreview()
    {
        ResetExpander.IsExpanded = true;
        _viewModel.ShowResetConfirmation();
    }

    internal void ScrollContentIntoViewForPreview() => _scrollContentForPreview = true;

    internal void SetAccordionsForPreview(bool displayExpanded, bool contentExpanded, bool resetExpanded)
    {
        DisplayExpander.IsExpanded = displayExpanded;
        ContentExpander.IsExpanded = contentExpanded;
        ResetExpander.IsExpanded = resetExpanded;
    }

    private void WindowLoaded(object sender, RoutedEventArgs e)
    {
        Loaded -= WindowLoaded;
        _viewModel.Start();
        if (_scrollContentForPreview)
        {
            _ = Dispatcher.BeginInvoke(
                () => ContentExpander.BringIntoView(),
                DispatcherPriority.Loaded);
        }
    }

    private void WindowClosing(object? sender, CancelEventArgs e)
    {
        if (!_closeRequested)
        {
            _viewModel.Cancel();
            _closeRequested = true;
        }

        if (!_previewMode)
        {
            _placement?.Save();
        }
    }

    private void WindowClosed(object? sender, EventArgs e)
    {
        Dispose();
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _placement?.Dispose();
        _placement = null;
        _viewModel.Dispose();
        GC.SuppressFinalize(this);
    }

    private void TitleBarMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.LeftButton == MouseButtonState.Pressed && e.ClickCount == 1)
        {
            DragMove();
        }
    }

    private void MinimizeWindow(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;

    private void CloseWindow(object sender, RoutedEventArgs e) => CancelAndClose();

    private void CancelEditing(object sender, RoutedEventArgs e) => CancelAndClose();

    private void ApplyEditing(object sender, RoutedEventArgs e) => _viewModel.Apply();

    private void DoneEditing(object sender, RoutedEventArgs e)
    {
        if (!_viewModel.Done())
        {
            return;
        }

        _closeRequested = true;
        Close();
    }

    private void ResetElement(object sender, RoutedEventArgs e) => _viewModel.ResetSelectedElement();

    private void ResetScene(object sender, RoutedEventArgs e) => _viewModel.ResetScene();

    private void ResetAll(object sender, RoutedEventArgs e)
    {
        ResetExpander.IsExpanded = true;
        _viewModel.ShowResetConfirmation();
    }

    private void CancelResetConfirmation(object sender, RoutedEventArgs e) =>
        _viewModel.HideResetConfirmation();

    private void ConfirmResetAll(object sender, RoutedEventArgs e) =>
        _viewModel.ConfirmResetAll();

    private void SliderInteractionCompleted(object sender, MouseButtonEventArgs e) => _viewModel.EndSliderChange();

    private void WindowPreviewKeyDown(object sender, KeyEventArgs e)
    {
        var modifiers = Keyboard.Modifiers;
        if ((modifiers & ModifierKeys.Control) != 0 && e.Key is Key.Enter or Key.Return)
        {
            _viewModel.Apply();
            e.Handled = true;
        }
        else if ((modifiers & ModifierKeys.Control) != 0 && e.Key == Key.Z)
        {
            _viewModel.Undo();
            e.Handled = true;
        }
        else if ((Keyboard.Modifiers & ModifierKeys.Control) != 0 && e.Key == Key.Y)
        {
            _viewModel.Redo();
            e.Handled = true;
        }
        else if (e.Key == Key.Escape && !e.IsRepeat)
        {
            CancelAndClose();
            e.Handled = true;
        }
        else if (e.Key is Key.Left or Key.Right or Key.Up or Key.Down)
        {
            if (FindVisualParent<Slider>(Keyboard.FocusedElement as DependencyObject) is { } slider)
            {
                var amount = (modifiers & ModifierKeys.Shift) != 0 ? 5d : 1d;
                var direction = e.Key is Key.Left or Key.Down ? -1d : 1d;
                slider.Value = Math.Clamp(slider.Value + direction * amount, slider.Minimum, slider.Maximum);
                _viewModel.EndSliderChange();
            }
            else if (FindVisualParent<ListBox>(Keyboard.FocusedElement as DependencyObject) is not null ||
                     FindVisualParent<ListBoxItem>(Keyboard.FocusedElement as DependencyObject) is not null)
            {
                return;
            }
            else
            {
                var amount = (modifiers & ModifierKeys.Shift) != 0 ? 10d : 1d;
                var horizontal = e.Key switch
                {
                    Key.Left => -amount,
                    Key.Right => amount,
                    _ => 0d,
                };
                var vertical = e.Key switch
                {
                    Key.Up => -amount,
                    Key.Down => amount,
                    _ => 0d,
                };
                _viewModel.NudgeSelectedWidget(horizontal, vertical);
            }
            e.Handled = true;
        }
    }

    private static T? FindVisualParent<T>(DependencyObject? element) where T : DependencyObject
    {
        while (element is not null)
        {
            if (element is T match)
            {
                return match;
            }
            element = VisualTreeHelper.GetParent(element);
        }
        return null;
    }

    private void CancelAndClose()
    {
        if (_closeRequested)
        {
            return;
        }

        _viewModel.Cancel();
        _closeRequested = true;
        Close();
    }
}
