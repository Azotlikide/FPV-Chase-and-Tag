using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;
using FPVChaseAndTag.App.Services;
using FPVChaseAndTag.App.ViewModels;

namespace FPVChaseAndTag.App;

public partial class OverlayWindow : Window
{
    private const int ExtendedStyleIndex = -20;
    private const long TransparentStyle = 0x00000020L;
    private const long ToolWindowStyle = 0x00000080L;
    private const long NoActivateStyle = 0x08000000L;
    private const uint MonitorDefaultToPrimary = 0x00000001;
    private const uint NoActivatePositionFlag = 0x0010;
    private const uint ShowWindowPositionFlag = 0x0040;
    private const int MouseActivateMessage = 0x0021;
    private const int NonClientHitTestMessage = 0x0084;
    private const int MouseActivateNoActivate = 3;
    private const int HitTestTransparent = -1;
    private const int HitTestClient = 1;
    internal const double SafeMargin = 12d;
    internal const double SnapThreshold = 8d;
    private const int SelectedZIndexOffset = 1000;
    private static readonly nint TopmostHandle = new(-1);

    public static readonly DependencyProperty ShowDirectionDistanceProperty = DependencyProperty.Register(
        nameof(ShowDirectionDistance),
        typeof(bool),
        typeof(OverlayWindow),
        new PropertyMetadata(false));

    private readonly Dictionary<string, WidgetElements> _widgets;
    private readonly OverlayEditPreviewViewModel _editPreview;
    private FrameworkElement? _draggedWidget;
    private Point _dragOrigin;
    private Point _widgetOrigin;
    private bool _dragMoved;
    private nint _windowHandle;
    private HwndSource? _windowSource;
    private bool _isEditMode;
    private bool _externalEditSession;
    private bool _previewMode;
    private OverlayLayout _layout = OverlayLayoutStore.Load();
    private OverlayLayout? _legacyEditBaseline;
    private OverlayScene _editorScene = OverlayScene.Game;
    private string? _selectedWidgetId;
    private INotifyPropertyChanged? _observedViewModel;
    private bool _displayEventsSubscribed;
    private bool _isPlacingWidgets;
    private bool _placementRefreshPending;
    private bool _visibilityRefreshPending;

    public OverlayWindow()
    {
        InitializeComponent();
        ApplyFlightPalette(SystemParameters.HighContrast);
        _editPreview = new OverlayEditPreviewViewModel();
        _widgets = new Dictionary<string, WidgetElements>(StringComparer.Ordinal)
        {
            [OverlayWidgetIds.Leaderboard] = new(LeaderboardWidget, LeaderboardBody, LeaderboardSelectionOutline),
            [OverlayWidgetIds.PersonalTimer] = new(PersonalTimerWidget, PersonalTimerBody, PersonalTimerSelectionOutline),
            [OverlayWidgetIds.LocalRole] = new(LocalRoleWidget, LocalRoleBody, LocalRoleSelectionOutline),
            [OverlayWidgetIds.Players] = new(PlayersWidget, PlayersBody, PlayersSelectionOutline),
            [OverlayWidgetIds.DirectionIndicator] = new(DirectionWidget, DirectionBar, DirectionSelectionOutline),
            [OverlayWidgetIds.FinalResult] = new(FinalResultWidget, FinalResultBody, FinalResultSelectionOutline),
            [OverlayWidgetIds.StartCountdown] = new(StartCountdownWidget, MatchStartCountdown, StartCountdownSelectionOutline),
        };
        foreach (var elements in _widgets.Values)
        {
            elements.Host.SizeChanged += WidgetHostSizeChanged;
        }
        SourceInitialized += WindowSourceInitialized;
        Loaded += WindowLoaded;
        SizeChanged += WindowSizeChanged;
        DataContextChanged += WindowDataContextChanged;
        Closed += WindowClosed;
    }

    internal static Dictionary<string, Color> FlightPalette(bool highContrast) => new(StringComparer.Ordinal)
    {
        ["FlightBase"] = highContrast ? SystemColors.WindowColor : Color.FromRgb(7, 11, 17),
        ["FlightAvatar"] = highContrast ? SystemColors.WindowColor : Color.FromRgb(16, 21, 28),
        ["FlightField"] = highContrast ? SystemColors.WindowColor : Color.FromRgb(28, 41, 58),
        ["FlightEvader"] = highContrast ? SystemColors.WindowTextColor : Color.FromRgb(8, 127, 245),
        ["FlightHunter"] = highContrast ? SystemColors.WindowTextColor : Color.FromRgb(255, 82, 99),
        ["FlightTrack"] = highContrast ? SystemColors.WindowTextColor : Color.FromRgb(149, 168, 189),
        ["FlightHeading"] = highContrast ? SystemColors.WindowTextColor : Colors.White,
        ["FlightHeadingHalo"] = highContrast ? SystemColors.WindowColor : Colors.Transparent,
        ["FlightPrimary"] = highContrast ? SystemColors.WindowTextColor : Color.FromRgb(244, 245, 247),
        ["FlightGold"] = highContrast ? SystemColors.WindowTextColor : Color.FromRgb(246, 201, 76),
        ["FlightLoss"] = highContrast ? SystemColors.WindowTextColor : Color.FromRgb(255, 82, 99),
        ["FlightReady"] = highContrast ? SystemColors.WindowTextColor : Color.FromRgb(0, 207, 101),
        ["FlightAction"] = highContrast ? SystemColors.ControlColor : Color.FromRgb(39, 41, 47),
        ["FlightSurface"] = highContrast ? SystemColors.WindowColor : Color.FromArgb(255, 20, 26, 35),
        ["FlightKeyline"] = highContrast ? SystemColors.WindowTextColor : Color.FromRgb(82, 96, 114),
        ["FlightSecondary"] = highContrast ? SystemColors.WindowTextColor : Color.FromRgb(185, 200, 215),
        ["FlightIce"] = highContrast ? SystemColors.WindowTextColor : Color.FromRgb(136, 206, 255),
        ["FlightCoral"] = highContrast ? SystemColors.WindowTextColor : Color.FromRgb(255, 156, 167),
        ["FlightLocal"] = highContrast ? SystemColors.WindowColor : Color.FromRgb(32, 45, 61),
        ["FlightRow"] = highContrast ? SystemColors.WindowColor : Color.FromRgb(32, 41, 55),
        ["FlightWinner"] = highContrast ? SystemColors.WindowColor : Color.FromRgb(41, 55, 72),
        ["FlightVictory"] = highContrast ? SystemColors.WindowColor : Color.FromRgb(56, 47, 31),
    };

    internal void ApplyFlightPalette(bool highContrast)
    {
        Resources["FlightHighContrast"] = highContrast;
        foreach (var (name, color) in FlightPalette(highContrast))
        {
            var brush = new SolidColorBrush(color);
            brush.Freeze();
            Resources[name] = brush;
        }
    }

    private void SystemAppearanceChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(SystemParameters.HighContrast) && !Dispatcher.HasShutdownStarted)
        {
            _ = Dispatcher.BeginInvoke(() => ApplyFlightPalette(SystemParameters.HighContrast));
        }
    }

    public event EventHandler? EditModeCompleted;

    internal event EventHandler<OverlayDraftLayoutChangedEventArgs>? DraftLayoutChanged;

    internal event EventHandler<OverlaySelectedWidgetChangedEventArgs>? SelectedWidgetChanged;

    internal event EventHandler<OverlayWidgetDragCompletedEventArgs>? WidgetDragCompleted;

    public bool ShowDirectionDistance
    {
        get => (bool)GetValue(ShowDirectionDistanceProperty);
        private set => SetValue(ShowDirectionDistanceProperty, value);
    }

    internal OverlayLayout DraftLayout => _layout;

    internal OverlayScene EditorScene => _editorScene;

    internal string? SelectedWidgetId => _selectedWidgetId;

    /// <summary>
    /// Compatibility entry point for the former in-overlay editor. New editor
    /// coordination should use BeginEditSession and EndEditSession so that the
    /// detached window owns apply/cancel and persistence.
    /// </summary>
    public void SetEditMode(bool enabled)
    {
        if (enabled)
        {
            _legacyEditBaseline ??= _layout;
            _externalEditSession = false;
            SetEditVisualState(true);
            return;
        }

        if (!_isEditMode)
        {
            return;
        }

        SetEditVisualState(false);
        if (!_previewMode && !_externalEditSession)
        {
            OverlayLayoutStore.Save(_layout);
        }
        _legacyEditBaseline = null;
        EditModeCompleted?.Invoke(this, EventArgs.Empty);
    }

    internal void BeginEditSession(
        OverlayLayout draft,
        OverlayScene scene,
        string? selectedWidgetId = null)
    {
        _externalEditSession = true;
        _legacyEditBaseline = null;
        _layout = OverlayLayoutStore.Normalize(draft);
        _editorScene = scene;
        var sceneWidgets = OverlayWidgetRegistry.ForScene(scene);
        _selectedWidgetId = IsWidgetInScene(selectedWidgetId, scene)
            ? selectedWidgetId
            : sceneWidgets.Count > 0 ? sceneWidgets[0].Id : null;
        SetEditVisualState(true);
        SelectedWidgetChanged?.Invoke(this, new OverlaySelectedWidgetChangedEventArgs(_selectedWidgetId, _editorScene));
    }

    internal void EndEditSession(OverlayLayout? restoredLayout = null)
    {
        if (restoredLayout is not null)
        {
            _layout = OverlayLayoutStore.Normalize(restoredLayout);
        }
        _externalEditSession = false;
        _legacyEditBaseline = null;
        _selectedWidgetId = null;
        SetEditVisualState(false);
    }

    internal void SetDraftLayout(OverlayLayout draft)
    {
        _layout = OverlayLayoutStore.Normalize(draft);
        ApplyLayoutToPresentation();
    }

    internal void SetEditorScene(OverlayScene scene)
    {
        if (_editorScene == scene)
        {
            return;
        }

        _editorScene = scene;
        var sceneWidgets = OverlayWidgetRegistry.ForScene(scene);
        var selected = IsWidgetInScene(_selectedWidgetId, scene)
            ? _selectedWidgetId
            : sceneWidgets.Count > 0 ? sceneWidgets[0].Id : null;
        SetSelectedWidget(selected, notify: true);
        ApplyWidgetVisibility();
        PlaceWidgets();
    }

    internal void SelectWidget(string? widgetId) => SetSelectedWidget(widgetId, notify: true);

    internal bool NudgeSelectedWidget(double horizontalDip, double verticalDip)
    {
        if (!_isEditMode || _selectedWidgetId is not { } id ||
            !double.IsFinite(horizontalDip) || !double.IsFinite(verticalDip) ||
            (Math.Abs(horizontalDip) < double.Epsilon && Math.Abs(verticalDip) < double.Epsilon) ||
            !_widgets.TryGetValue(id, out var elements) ||
            elements.Host.Visibility != Visibility.Visible)
        {
            return false;
        }

        var size = GetScaledSize(elements, _layout.GetWidget(id));
        var maxLeft = Math.Max(SafeMargin, ActualWidth - SafeMargin - size.Width);
        var maxTop = Math.Max(SafeMargin, ActualHeight - SafeMargin - size.Height);
        var currentLeft = ValueOrZero(Canvas.GetLeft(elements.Host));
        var currentTop = ValueOrZero(Canvas.GetTop(elements.Host));
        var left = Math.Clamp(currentLeft + horizontalDip, SafeMargin, maxLeft);
        var top = Math.Clamp(currentTop + verticalDip, SafeMargin, maxTop);
        if (Math.Abs(left - currentLeft) < 0.001d && Math.Abs(top - currentTop) < 0.001d)
        {
            return false;
        }

        Canvas.SetLeft(elements.Host, left);
        Canvas.SetTop(elements.Host, top);
        CompleteWidgetMove(id, elements.Host);
        return true;
    }

    internal IReadOnlyList<OverlayWidgetCanvasBounds> GetWidgetCanvasBounds()
    {
        var states = new List<OverlayWidgetCanvasBounds>();
        foreach (var definition in OverlayWidgetRegistry.All)
        {
            if (!_widgets.TryGetValue(definition.Id, out var elements) ||
                elements.Host.Visibility != Visibility.Visible)
            {
                continue;
            }

            states.Add(new OverlayWidgetCanvasBounds(
                definition.Id,
                GetCanvasBounds(elements),
                _layout.GetWidget(definition.Id).IsVisible,
                false));
        }

        for (var first = 0; first < states.Count; first++)
        {
            if (!states[first].IsConfiguredVisible)
            {
                continue;
            }
            for (var second = first + 1; second < states.Count; second++)
            {
                if (!states[second].IsConfiguredVisible ||
                    !HasAreaIntersection(states[first].Bounds, states[second].Bounds))
                {
                    continue;
                }
                states[first] = states[first] with { Overlaps = true };
                states[second] = states[second] with { Overlaps = true };
            }
        }
        return states;
    }

    public void ConfigurePreview(double width, double height)
    {
        _previewMode = true;
        _layout = OverlayLayout.Default;
        Topmost = false;
        Width = width;
        Height = height;
        OverlayCanvas.Background = new SolidColorBrush(Color.FromRgb(45, 50, 58));
        ApplyLayoutToPresentation();
    }

    internal void ConfigurePreviewLayout(OverlayLayout layout)
    {
        _layout = OverlayLayoutStore.Normalize(layout);
        ApplyLayoutToPresentation();
    }

    internal void ConfigureSnapGuidesForPreview(double? vertical, double? horizontal)
    {
        if (!_previewMode || !_isEditMode)
        {
            throw new InvalidOperationException(
                "Snap guides can be configured only for an active test preview edit session.");
        }

        HideSnapGuides();
        ShowSnapGuides(vertical, horizontal);
    }

    internal void ConfigureVictoryPreview(double elapsedSeconds)
    {
        VictoryEffects.PreviewElapsedSeconds = double.IsFinite(elapsedSeconds) && elapsedSeconds >= 0d
            ? elapsedSeconds
            : double.NaN;
    }

    public void RepositionToTarget()
    {
        if (_previewMode || _windowHandle == 0)
        {
            return;
        }

        var bounds = FindTargetBounds();
        _ = NativeMethods.SetWindowPos(
            _windowHandle,
            TopmostHandle,
            bounds.Left,
            bounds.Top,
            bounds.Width,
            bounds.Height,
            NoActivatePositionFlag | ShowWindowPositionFlag);
    }

    internal void ReloadLayout()
    {
        _layout = OverlayLayoutStore.Load();
        ApplyLayoutToPresentation();
    }

    private OverlayViewModel? ViewModel => DataContext as OverlayViewModel;

    private void WindowDataContextChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (_observedViewModel is not null)
        {
            _observedViewModel.PropertyChanged -= ViewModelPropertyChanged;
        }
        _observedViewModel = e.NewValue as INotifyPropertyChanged;
        if (_observedViewModel is not null)
        {
            _observedViewModel.PropertyChanged += ViewModelPropertyChanged;
        }
        ApplyLayoutToPresentation();
        ApplyExtendedStyle();
    }

    private void WindowClosed(object? sender, EventArgs e)
    {
        foreach (var elements in _widgets.Values)
        {
            elements.Host.SizeChanged -= WidgetHostSizeChanged;
        }
        if (_observedViewModel is not null)
        {
            _observedViewModel.PropertyChanged -= ViewModelPropertyChanged;
        }
        if (_displayEventsSubscribed)
        {
            SystemParameters.StaticPropertyChanged -= SystemAppearanceChanged;
            SystemEvents.DisplaySettingsChanged -= DisplaySettingsChanged;
            DpiChanged -= OverlayDpiChanged;
            _displayEventsSubscribed = false;
        }
        _windowSource?.RemoveHook(WindowMessageHook);
        _windowSource = null;
    }

    private void ViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (!_visibilityRefreshPending && e.PropertyName is nameof(OverlayViewModel.IsResultsVisible) or
            nameof(OverlayViewModel.HasLiveMatch) or
            nameof(OverlayViewModel.ShowPlayerNames) or
            nameof(OverlayViewModel.IsCountdownVisible) or
            nameof(OverlayViewModel.CountdownText) or
            nameof(OverlayViewModel.HasDirectionIndicators))
        {
            _visibilityRefreshPending = true;
            _ = Dispatcher.BeginInvoke(() =>
            {
                _visibilityRefreshPending = false;
                ApplyExtendedStyle();
                ApplyWidgetVisibility();
                PlaceWidgets();
            }, DispatcherPriority.Loaded);
        }
    }

    private void WindowSourceInitialized(object? sender, EventArgs e)
    {
        _windowHandle = new WindowInteropHelper(this).Handle;
        _windowSource = HwndSource.FromHwnd(_windowHandle);
        _windowSource?.AddHook(WindowMessageHook);
        ApplyExtendedStyle();
    }

    private void WindowLoaded(object sender, RoutedEventArgs e)
    {
        ApplyLayoutToPresentation();
        if (!_previewMode)
        {
            if (!_displayEventsSubscribed)
            {
                SystemParameters.StaticPropertyChanged += SystemAppearanceChanged;
                SystemEvents.DisplaySettingsChanged += DisplaySettingsChanged;
                DpiChanged += OverlayDpiChanged;
                _displayEventsSubscribed = true;
            }
            RepositionToTarget();
        }
        _ = Dispatcher.BeginInvoke(PlaceWidgets, DispatcherPriority.Loaded);
    }

    private void DisplaySettingsChanged(object? sender, EventArgs e) => ScheduleTargetRefresh();

    private void OverlayDpiChanged(object sender, DpiChangedEventArgs e) => ScheduleTargetRefresh();

    private void ScheduleTargetRefresh()
    {
        if (_previewMode || Dispatcher.HasShutdownStarted)
        {
            return;
        }

        _ = Dispatcher.BeginInvoke(() =>
        {
            RepositionToTarget();
            ApplyWidgetPresentation();
            PlaceWidgets();
        }, DispatcherPriority.ContextIdle);
    }

    private void WindowSizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (_draggedWidget is null && ActualWidth > 320 && ActualHeight > 240)
        {
            ApplyWidgetPresentation();
            PlaceWidgets();
        }
    }

    private void WidgetHostSizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (_isPlacingWidgets || _placementRefreshPending || _draggedWidget is not null ||
            !IsLoaded || (!e.WidthChanged && !e.HeightChanged))
        {
            return;
        }

        _placementRefreshPending = true;
        _ = Dispatcher.BeginInvoke(() =>
        {
            _placementRefreshPending = false;
            if (_draggedWidget is null && ActualWidth > 320 && ActualHeight > 240)
            {
                PlaceWidgets();
            }
        }, DispatcherPriority.Loaded);
    }

    private void BackToLobbySurfaceSizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (sender is FrameworkElement surface && surface.ActualWidth > 0 && surface.ActualHeight > 0)
        {
            surface.Clip = new RectangleGeometry(
                new Rect(0, 0, surface.ActualWidth, surface.ActualHeight),
                12,
                12);
        }
    }

    private void SetEditVisualState(bool enabled)
    {
        _isEditMode = enabled;
        if (ViewModel is { } viewModel)
        {
            viewModel.IsEditMode = enabled;
        }
        ApplyEditPreviewDataContext();
        Focusable = false;
        ShowActivated = false;
        OverlayCanvas.Background = enabled
            ? new SolidColorBrush(Color.FromArgb(89, 0, 0, 0))
            : _previewMode
                ? new SolidColorBrush(Color.FromRgb(45, 50, 58))
                : Brushes.Transparent;
        HideSnapGuides();
        ApplyExtendedStyle();
        ApplyLayoutToPresentation();
    }

    private void ApplyLayoutToPresentation()
    {
        ViewModel?.ApplyOptions(_layout);
        if (_isEditMode)
        {
            _editPreview.ApplyOptions(_layout);
        }
        ApplyRoleAndDirectionOptions();
        ApplyWidgetPresentation();
        ApplyWidgetVisibility();
        PlaceWidgets();
    }

    private void ApplyEditPreviewDataContext()
    {
        foreach (var elements in _widgets.Values)
        {
            if (_isEditMode)
            {
                elements.Body.DataContext = _editPreview;
            }
            else
            {
                elements.Body.ClearValue(DataContextProperty);
            }
        }
    }

    private void ApplyRoleAndDirectionOptions()
    {
        var roleIconOnly = _layout.GetWidget(OverlayWidgetIds.LocalRole).Role?.Mode == OverlayRoleDisplayMode.IconOnly;
        LocalRoleBody.MinWidth = roleIconOnly ? 64d : 168d;
        LocalRoleBody.Width = LocalRoleBody.MinWidth;
        LocalRoleIcon.CornerRadius = roleIconOnly ? new CornerRadius(8) : new CornerRadius(8, 0, 0, 8);
        LocalRoleCaption.Visibility = roleIconOnly ? Visibility.Collapsed : Visibility.Visible;
        ShowDirectionDistance = _layout.GetWidget(OverlayWidgetIds.DirectionIndicator).Direction?.ShowDistance == true;
    }

    private void ApplyWidgetPresentation()
    {
        foreach (var definition in OverlayWidgetRegistry.All)
        {
            var elements = _widgets[definition.Id];
            var settings = _layout.GetWidget(definition.Id);
            elements.Body.Visibility = Visibility.Visible;
            elements.Body.IsHitTestVisible = !_isEditMode;
            ApplyWidgetScale(elements, GetEffectiveScale(elements, settings));
            elements.Body.Opacity = !settings.IsVisible && definition.Id == _selectedWidgetId
                ? 0.30d
                : Math.Clamp(settings.OpacityPercent / 100d, 0.3d, 1d);
            elements.SelectionOutline.Visibility = _isEditMode && definition.Id == _selectedWidgetId
                ? Visibility.Visible
                : Visibility.Collapsed;
            Panel.SetZIndex(elements.Host, definition.ZIndex +
                (_isEditMode && definition.Id == _selectedWidgetId ? SelectedZIndexOffset : 0));
        }
    }

    private void PlaceWidgets()
    {
        if (_isPlacingWidgets || ActualWidth <= 320 || ActualHeight <= 240)
        {
            return;
        }

        _isPlacingWidgets = true;
        try
        {
            foreach (var definition in OverlayWidgetRegistry.All)
            {
                var elements = _widgets[definition.Id];
                PlaceWidget(elements, _layout.GetWidget(definition.Id));
            }
        }
        finally
        {
            _isPlacingWidgets = false;
        }
    }

    private void PlaceWidget(WidgetElements elements, OverlayWidgetSettings settings)
    {
        if (elements.Host.Visibility != Visibility.Visible)
        {
            return;
        }

        var raw = GetUnscaledPresentationSize(elements);
        var scale = GetEffectiveScale(raw, settings);
        ApplyWidgetScale(elements, scale);
        var size = new Size(raw.Width * scale, raw.Height * scale);
        var surface = new Size(ActualWidth, ActualHeight);
        var point = CalculateHudPosition(settings, size, surface, _layout);
        if (settings.Id == OverlayWidgetIds.PersonalTimer && !_isEditMode &&
            ViewModel?.HasLiveMatch != true && IsFactoryAnchor(settings))
        {
            point.X = Math.Round((surface.Width - size.Width) / 2);
        }
        Canvas.SetLeft(elements.Host, point.X);
        Canvas.SetTop(elements.Host, point.Y);
    }

    // Version 3 stores fractions of the remaining space. Only unchanged factory
    // anchors participate in the compact arrangement, never rewrite the draft.
    internal static Point CalculateHudPosition(
        OverlayWidgetSettings settings, Size size, Size surface, OverlayLayout layout)
    {
        if (!IsFactoryAnchor(settings))
        {
            return CalculateContainedPosition(settings.Position, size, surface);
        }

        if (settings.Id is OverlayWidgetIds.FinalResult or OverlayWidgetIds.StartCountdown)
        {
            return CalculateContainedPosition(new OverlayPosition(0.5, 0.5), size, surface);
        }

        const double inset = 16;
        const double gap = 12;
        var timer = layout.GetWidget(OverlayWidgetIds.PersonalTimer);
        var role = layout.GetWidget(OverlayWidgetIds.LocalRole);
        var timerScale = FlightScale(timer, surface);
        var roleScale = FlightScale(role, surface);
        var timerWidth = 240 * timerScale;
        var roleWidth = (role.Role?.Mode == OverlayRoleDisplayMode.IconOnly ? 64 : 168) * roleScale;
        var rowHeight = 64 * Math.Max(timerScale, roleScale);
        var start = (surface.Width - timerWidth - gap - roleWidth) / 2;
        var rowTop = inset + (rowHeight - size.Height) / 2;
        var (x, y) = settings.Id switch
        {
            OverlayWidgetIds.Leaderboard => (inset, inset),
            OverlayWidgetIds.Players => (surface.Width - inset - size.Width, inset),
            OverlayWidgetIds.PersonalTimer => (start, rowTop),
            OverlayWidgetIds.LocalRole => (start + timerWidth + gap, rowTop),
            _ => ((surface.Width - size.Width) / 2, inset + rowHeight + gap),
        };
        return new Point(Math.Round(x), Math.Round(y));
    }

    private static bool IsFactoryAnchor(OverlayWidgetSettings settings) =>
        settings.Position == OverlayWidgetRegistry.Get(settings.Id).DefaultSettings.Position;

    internal static double FlightScale(OverlayWidgetSettings settings, Size surface)
    {
        // Reserve both side lanes (340 each), the 420-DIP center strip,
        // outer insets and two gutters. Limit vertical use on wide monitors.
        var fit = Math.Min((surface.Width - 56) / 1100, (surface.Height - 32) / 544);
        return Math.Clamp(fit, 0.01, settings.ScalePercent / 100d);
    }

    internal static Point CalculateContainedPosition(
        OverlayPosition position,
        Size widgetSize,
        Size surfaceSize)
    {
        var availableWidth = Math.Max(0d, surfaceSize.Width - (SafeMargin * 2d) - widgetSize.Width);
        var availableHeight = Math.Max(0d, surfaceSize.Height - (SafeMargin * 2d) - widgetSize.Height);
        return new Point(
            SafeMargin + Math.Round(Math.Clamp(position.X, 0d, 1d) * availableWidth),
            SafeMargin + Math.Round(Math.Clamp(position.Y, 0d, 1d) * availableHeight));
    }

    private Size GetScaledSize(WidgetElements elements, OverlayWidgetSettings settings)
    {
        var rawSize = GetUnscaledPresentationSize(elements);
        var scale = GetEffectiveScale(rawSize, settings);
        return new Size(rawSize.Width * scale, rawSize.Height * scale);
    }

    private static Size GetUnscaledPresentationSize(WidgetElements elements)
    {
        var presentation = elements.Body;
        presentation.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        var rawWidth = Math.Max(presentation.ActualWidth, presentation.DesiredSize.Width);
        var rawHeight = Math.Max(presentation.ActualHeight, presentation.DesiredSize.Height);
        return new Size(rawWidth, rawHeight);
    }

    private double GetEffectiveScale(WidgetElements elements, OverlayWidgetSettings settings) =>
        GetEffectiveScale(GetUnscaledPresentationSize(elements), settings);

    private double GetEffectiveScale(Size rawSize, OverlayWidgetSettings settings)
    {
        var surface = new Size(ActualWidth, ActualHeight);
        var scale = CalculateEffectiveScale(rawSize, surface, settings.ScalePercent);
        if (!IsFactoryAnchor(settings))
        {
            return scale;
        }
        if (settings.Id == OverlayWidgetIds.StartCountdown)
        {
            return Math.Min(scale, Math.Max(0.01, Math.Min((surface.Width - 32) / 640, (surface.Height - 32) / 360)));
        }
        return OverlayWidgetRegistry.Get(settings.Id).Scene == OverlayScene.Game
            ? Math.Min(scale, FlightScale(settings, surface))
            : scale;
    }

    internal static double CalculateEffectiveScale(
        Size rawSize,
        Size surfaceSize,
        int requestedScalePercent)
    {
        var scale = Math.Clamp(requestedScalePercent / 100d, 0.5d, 1.5d);
        if (surfaceSize.Width <= SafeMargin * 2d || surfaceSize.Height <= SafeMargin * 2d ||
            rawSize.Width <= 0d || rawSize.Height <= 0d ||
            !double.IsFinite(rawSize.Width) || !double.IsFinite(rawSize.Height) ||
            !double.IsFinite(surfaceSize.Width) || !double.IsFinite(surfaceSize.Height))
        {
            return scale;
        }

        var fitWidth = (surfaceSize.Width - SafeMargin * 2d) / rawSize.Width;
        var fitHeight = (surfaceSize.Height - SafeMargin * 2d) / rawSize.Height;
        return Math.Max(0.01d, Math.Min(scale, Math.Min(fitWidth, fitHeight)));
    }

    private static void ApplyWidgetScale(WidgetElements elements, double scale)
    {
        if (Math.Abs(elements.Host.RenderTransform.Value.M11 - scale) < 0.0001d)
        {
            return;
        }
        elements.Host.RenderTransformOrigin = new Point(0, 0);
        elements.Host.RenderTransform = Math.Abs(scale - 1d) < 0.0001d
            ? Transform.Identity
            : new ScaleTransform(scale, scale);
    }

    private void ApplyWidgetVisibility()
    {
        var isResultsVisible = ViewModel?.IsResultsVisible == true;
        foreach (var definition in OverlayWidgetRegistry.All)
        {
            var settings = _layout.GetWidget(definition.Id);
            var elements = _widgets[definition.Id];
            bool visible;
            if (_isEditMode)
            {
                visible = definition.Scene == _editorScene &&
                    (settings.IsVisible || definition.Id == _selectedWidgetId);
            }
            else
            {
                visible = ShouldShowWidget(definition.Id, settings.IsVisible, false, isResultsVisible);
                if (definition.Scene == OverlayScene.Game && definition.Id != OverlayWidgetIds.PersonalTimer)
                {
                    visible &= ViewModel?.HasLiveMatch == true;
                }
                if (definition.Id == OverlayWidgetIds.DirectionIndicator)
                {
                    visible &= ViewModel?.HasDirectionIndicators == true;
                }
                else if (definition.Id == OverlayWidgetIds.StartCountdown)
                {
                    visible &= ViewModel?.IsCountdownVisible == true;
                }
            }
            elements.Host.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
            elements.Host.IsHitTestVisible = _isEditMode ||
                (definition.Id == OverlayWidgetIds.FinalResult && isResultsVisible);
        }
    }

    internal static bool ShouldShowWidget(
        string widgetId,
        bool configuredVisible,
        bool isEditMode,
        bool isResultsVisible)
    {
        if (isEditMode)
        {
            return true;
        }

        if (!configuredVisible)
        {
            return false;
        }

        return string.Equals(widgetId, OverlayWidgetIds.FinalResult, StringComparison.Ordinal)
            ? isResultsVisible
            : !isResultsVisible;
    }

    private void ApplyExtendedStyle()
    {
        if (_windowHandle == 0)
        {
            return;
        }

        var current = NativeMethods.GetWindowLongPtr(_windowHandle, ExtendedStyleIndex).ToInt64();
        var updated = current | ToolWindowStyle | NoActivateStyle;
        var resultInputEnabled = !_isEditMode && ViewModel?.IsResultsVisible == true;
        if (_isEditMode || resultInputEnabled)
        {
            updated &= ~TransparentStyle;
        }
        else
        {
            updated |= TransparentStyle;
        }
        _ = NativeMethods.SetWindowLongPtr(_windowHandle, ExtendedStyleIndex, new nint(updated));
    }

    private nint WindowMessageHook(
        nint windowHandle,
        int message,
        nint wParam,
        nint lParam,
        ref bool handled)
    {
        if (message == MouseActivateMessage && _isEditMode)
        {
            handled = true;
            return MouseActivateNoActivate;
        }

        if (message != NonClientHitTestMessage)
        {
            return 0;
        }

        var packed = lParam.ToInt64();
        var screenPoint = new Point(
            unchecked((short)(packed & 0xFFFF)),
            unchecked((short)((packed >> 16) & 0xFFFF)));
        if (_isEditMode)
        {
            var canvasPoint = OverlayCanvas.PointFromScreen(screenPoint);
            handled = true;
            return GetWidgetCanvasBounds()
                .OrderByDescending(item => Panel.GetZIndex(_widgets[item.WidgetId].Host))
                .Any(item => item.Bounds.Contains(canvasPoint))
                ? HitTestClient
                : HitTestTransparent;
        }

        if (ViewModel?.IsResultsVisible != true || FinalResultWidget.Visibility != Visibility.Visible)
        {
            return 0;
        }

        handled = true;
        var resultPoint = OverlayCanvas.PointFromScreen(screenPoint);
        return GetCanvasBounds(_widgets[OverlayWidgetIds.FinalResult]).Contains(resultPoint)
            ? HitTestClient
            : HitTestTransparent;
    }

    private void WidgetMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (!_isEditMode || sender is not FrameworkElement widget || widget.Tag is not string id)
        {
            return;
        }

        SetSelectedWidget(id, notify: true);
        _draggedWidget = widget;
        _dragOrigin = e.GetPosition(OverlayCanvas);
        _widgetOrigin = new Point(ValueOrZero(Canvas.GetLeft(widget)), ValueOrZero(Canvas.GetTop(widget)));
        _dragMoved = false;
        HideSnapGuides();
        _ = Mouse.Capture(widget, CaptureMode.Element);
        e.Handled = true;
    }

    private void WidgetMouseMove(object sender, MouseEventArgs e)
    {
        if (!_isEditMode || _draggedWidget is null || e.LeftButton != MouseButtonState.Pressed ||
            _draggedWidget.Tag is not string id)
        {
            return;
        }

        var current = e.GetPosition(OverlayCanvas);
        var requestedLeft = _widgetOrigin.X + current.X - _dragOrigin.X;
        var requestedTop = _widgetOrigin.Y + current.Y - _dragOrigin.Y;
        var size = GetScaledSize(_widgets[id], _layout.GetWidget(id));
        var maxLeft = Math.Max(SafeMargin, ActualWidth - SafeMargin - size.Width);
        var maxTop = Math.Max(SafeMargin, ActualHeight - SafeMargin - size.Height);
        var left = Math.Clamp(requestedLeft, SafeMargin, maxLeft);
        var top = Math.Clamp(requestedTop, SafeMargin, maxTop);

        HideSnapGuides();
        if (!Keyboard.Modifiers.HasFlag(ModifierKeys.Alt))
        {
            (left, var verticalGuide) = SnapAxis(
                left,
                size.Width,
                BuildSnapTargets(horizontalAxis: true, id));
            (top, var horizontalGuide) = SnapAxis(
                top,
                size.Height,
                BuildSnapTargets(horizontalAxis: false, id));
            left = Math.Clamp(left, SafeMargin, maxLeft);
            top = Math.Clamp(top, SafeMargin, maxTop);
            ShowSnapGuides(verticalGuide, horizontalGuide);
        }

        Canvas.SetLeft(_draggedWidget, left);
        Canvas.SetTop(_draggedWidget, top);
        _dragMoved |= Math.Abs(left - _widgetOrigin.X) > 0.5d || Math.Abs(top - _widgetOrigin.Y) > 0.5d;
        e.Handled = true;
    }

    private void WidgetMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (_draggedWidget is null || _draggedWidget.Tag is not string id)
        {
            return;
        }

        if (_dragMoved)
        {
            CompleteWidgetMove(id, _draggedWidget);
        }
        Mouse.Capture(null);
        _draggedWidget = null;
        _dragMoved = false;
        HideSnapGuides();
        e.Handled = true;
    }

    private void CompleteWidgetMove(string id, FrameworkElement widget)
    {
        UpdateSavedPosition(widget);
        var state = GetWidgetCanvasBounds().First(item => item.WidgetId == id);
        WidgetDragCompleted?.Invoke(this, new OverlayWidgetDragCompletedEventArgs(
            id,
            _layout.GetWidget(id).Position,
            state.Bounds,
            state.Overlaps));
    }

    private List<double> BuildSnapTargets(bool horizontalAxis, string excludedId)
    {
        var targets = new List<double>
        {
            SafeMargin,
            horizontalAxis ? ActualWidth / 2d : ActualHeight / 2d,
            (horizontalAxis ? ActualWidth : ActualHeight) - SafeMargin,
        };
        foreach (var state in GetWidgetCanvasBounds())
        {
            if (state.WidgetId == excludedId)
            {
                continue;
            }
            var bounds = state.Bounds;
            targets.Add(horizontalAxis ? bounds.Left : bounds.Top);
            targets.Add(horizontalAxis ? bounds.Left + (bounds.Width / 2d) : bounds.Top + (bounds.Height / 2d));
            targets.Add(horizontalAxis ? bounds.Right : bounds.Bottom);
        }
        return targets;
    }

    internal static (double Position, double? Guide) SnapAxis(
        double position,
        double length,
        IReadOnlyList<double> targets)
    {
        var anchors = new[] { position, position + (length / 2d), position + length };
        var bestDelta = double.PositiveInfinity;
        double? bestTarget = null;
        foreach (var target in targets)
        {
            foreach (var anchor in anchors)
            {
                var delta = target - anchor;
                if (Math.Abs(delta) <= SnapThreshold && Math.Abs(delta) < Math.Abs(bestDelta))
                {
                    bestDelta = delta;
                    bestTarget = target;
                }
            }
        }
        return bestTarget is null ? (position, null) : (position + bestDelta, bestTarget);
    }

    private void ShowSnapGuides(double? vertical, double? horizontal)
    {
        if (vertical is { } x)
        {
            VerticalSnapGuide.X1 = x;
            VerticalSnapGuide.X2 = x;
            VerticalSnapGuide.Y1 = SafeMargin;
            VerticalSnapGuide.Y2 = Math.Max(SafeMargin, ActualHeight - SafeMargin);
            VerticalSnapGuide.Visibility = Visibility.Visible;
        }
        if (horizontal is { } y)
        {
            HorizontalSnapGuide.X1 = SafeMargin;
            HorizontalSnapGuide.X2 = Math.Max(SafeMargin, ActualWidth - SafeMargin);
            HorizontalSnapGuide.Y1 = y;
            HorizontalSnapGuide.Y2 = y;
            HorizontalSnapGuide.Visibility = Visibility.Visible;
        }
    }

    private void HideSnapGuides()
    {
        VerticalSnapGuide.Visibility = Visibility.Collapsed;
        HorizontalSnapGuide.Visibility = Visibility.Collapsed;
    }

    private void UpdateSavedPosition(FrameworkElement widget)
    {
        var id = (string)widget.Tag;
        var settings = _layout.GetWidget(id);
        var size = GetScaledSize(_widgets[id], settings);
        var availableWidth = Math.Max(0d, ActualWidth - (SafeMargin * 2d) - size.Width);
        var availableHeight = Math.Max(0d, ActualHeight - (SafeMargin * 2d) - size.Height);
        var position = new OverlayPosition(
            availableWidth <= 0d
                ? 0.5d
                : Math.Clamp((ValueOrZero(Canvas.GetLeft(widget)) - SafeMargin) / availableWidth, 0d, 1d),
            availableHeight <= 0d
                ? 0.5d
                : Math.Clamp((ValueOrZero(Canvas.GetTop(widget)) - SafeMargin) / availableHeight, 0d, 1d));
        _layout = OverlayLayoutStore.Normalize(_layout.WithWidget(settings with { Position = position }));
        var bounds = GetCanvasBounds(_widgets[id]);
        DraftLayoutChanged?.Invoke(this, new OverlayDraftLayoutChangedEventArgs(_layout, id, bounds));
    }

    private void SetSelectedWidget(string? widgetId, bool notify)
    {
        var normalized = IsWidgetInScene(widgetId, _editorScene) ? widgetId : null;
        if (string.Equals(_selectedWidgetId, normalized, StringComparison.Ordinal))
        {
            return;
        }

        _selectedWidgetId = normalized;
        ApplyWidgetPresentation();
        ApplyWidgetVisibility();
        PlaceWidgets();
        if (notify)
        {
            SelectedWidgetChanged?.Invoke(this, new OverlaySelectedWidgetChangedEventArgs(_selectedWidgetId, _editorScene));
        }
    }

    private static bool IsWidgetInScene(string? widgetId, OverlayScene scene) =>
        widgetId is not null && OverlayWidgetRegistry.ForScene(scene).Any(item => item.Id == widgetId);

    private Rect GetCanvasBounds(WidgetElements elements)
    {
        var id = (string)elements.Host.Tag;
        var size = GetScaledSize(elements, _layout.GetWidget(id));
        return new Rect(
            ValueOrZero(Canvas.GetLeft(elements.Host)),
            ValueOrZero(Canvas.GetTop(elements.Host)),
            size.Width,
            size.Height);
    }

    internal static bool HasAreaIntersection(Rect first, Rect second)
    {
        var intersection = Rect.Intersect(first, second);
        return !intersection.IsEmpty && intersection.Width > 0.5d && intersection.Height > 0.5d;
    }

    private static double ValueOrZero(double value) => double.IsNaN(value) ? 0d : value;

    private static NativeRect FindTargetBounds()
    {
        if (OverlayDisplayService.TryGetSelectedBounds(out var selectedDisplay))
        {
            return new NativeRect(selectedDisplay.X, selectedDisplay.Y,
                selectedDisplay.X + selectedDisplay.Width, selectedDisplay.Y + selectedDisplay.Height);
        }

        foreach (var processName in new[] { "Uncrashed-Win64-Shipping", "Uncrashed" })
        {
            foreach (var process in Process.GetProcessesByName(processName))
            {
                using (process)
                {
                    var handle = process.MainWindowHandle;
                    if (handle != 0 && !NativeMethods.IsIconic(handle) && NativeMethods.IsWindowVisible(handle) &&
                        TryGetClientBounds(handle, out var gameBounds))
                    {
                        return gameBounds;
                    }
                }
            }
        }

        var referenceWindow = Application.Current?.MainWindow;
        var referenceHandle = referenceWindow is null ? 0 : new WindowInteropHelper(referenceWindow).Handle;
        if (referenceHandle == 0)
        {
            referenceHandle = NativeMethods.GetForegroundWindow();
        }
        var monitor = NativeMethods.MonitorFromWindow(referenceHandle, MonitorDefaultToPrimary);
        var info = new NativeMonitorInfo { Size = (uint)Marshal.SizeOf<NativeMonitorInfo>() };
        return monitor != 0 && NativeMethods.GetMonitorInfo(monitor, ref info)
            ? info.Monitor
            : new NativeRect(0, 0, 1920, 1080);
    }

    private static bool TryGetClientBounds(nint handle, out NativeRect bounds)
    {
        bounds = default;
        if (!NativeMethods.GetClientRect(handle, out var client))
        {
            return false;
        }
        var origin = new NativePoint(client.Left, client.Top);
        if (!NativeMethods.ClientToScreen(handle, ref origin))
        {
            return false;
        }
        bounds = new NativeRect(origin.X, origin.Y, origin.X + client.Width, origin.Y + client.Height);
        return bounds.Width >= 640 && bounds.Height >= 360;
    }

    private sealed record WidgetElements(
        FrameworkElement Host,
        FrameworkElement Body,
        Border SelectionOutline);

    [StructLayout(LayoutKind.Sequential)]
    private struct NativePoint
    {
        public int X;
        public int Y;
        public NativePoint(int x, int y) { X = x; Y = y; }
    }

    [StructLayout(LayoutKind.Sequential)]
    private readonly record struct NativeRect(int Left, int Top, int Right, int Bottom)
    {
        public int Width => Math.Max(1, Right - Left);
        public int Height => Math.Max(1, Bottom - Top);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeMonitorInfo
    {
        public uint Size;
        public NativeRect Monitor;
        public NativeRect WorkArea;
        public uint Flags;
    }

    private static partial class NativeMethods
    {
        [LibraryImport("user32.dll", EntryPoint = "GetWindowLongPtrW", SetLastError = true)]
        internal static partial nint GetWindowLongPtr(nint windowHandle, int index);
        [LibraryImport("user32.dll", EntryPoint = "SetWindowLongPtrW", SetLastError = true)]
        internal static partial nint SetWindowLongPtr(nint windowHandle, int index, nint newValue);
        [LibraryImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static partial bool SetWindowPos(nint windowHandle, nint insertAfter, int x, int y, int width, int height, uint flags);
        [LibraryImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static partial bool IsWindowVisible(nint windowHandle);
        [LibraryImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static partial bool IsIconic(nint windowHandle);
        [LibraryImport("user32.dll")]
        internal static partial nint GetForegroundWindow();
        [LibraryImport("user32.dll")]
        internal static partial nint MonitorFromWindow(nint windowHandle, uint flags);
        [LibraryImport("user32.dll", EntryPoint = "GetMonitorInfoW", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static partial bool GetMonitorInfo(nint monitor, ref NativeMonitorInfo info);
        [LibraryImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static partial bool GetClientRect(nint windowHandle, out NativeRect rect);
        [LibraryImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static partial bool ClientToScreen(nint windowHandle, ref NativePoint point);
    }
}

internal sealed class OverlayDraftLayoutChangedEventArgs(
    OverlayLayout layout,
    string widgetId,
    Rect bounds) : EventArgs
{
    internal OverlayLayout Layout { get; } = layout;
    internal string WidgetId { get; } = widgetId;
    internal Rect Bounds { get; } = bounds;
}

internal sealed class OverlaySelectedWidgetChangedEventArgs(
    string? widgetId,
    OverlayScene scene) : EventArgs
{
    internal string? WidgetId { get; } = widgetId;
    internal OverlayScene Scene { get; } = scene;
}

internal sealed class OverlayWidgetDragCompletedEventArgs(
    string widgetId,
    OverlayPosition position,
    Rect bounds,
    bool overlaps) : EventArgs
{
    internal string WidgetId { get; } = widgetId;
    internal OverlayPosition Position { get; } = position;
    internal Rect Bounds { get; } = bounds;
    internal bool Overlaps { get; } = overlaps;
}

internal sealed record OverlayWidgetCanvasBounds(
    string WidgetId,
    Rect Bounds,
    bool IsConfiguredVisible,
    bool Overlaps);
