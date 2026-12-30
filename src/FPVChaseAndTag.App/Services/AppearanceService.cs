using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shell;
using System.Windows.Threading;
using Microsoft.Win32;

namespace FPVChaseAndTag.App.Services;

internal static partial class AppearanceService
{
    private const double ScreenInset = 16d;
    private const double MinimumApplicationScale = 0.8d;
    private const double MaximumApplicationScale = 1.5d;

    private sealed record Registration(
        Window Window,
        FrameworkElement Content,
        double Width,
        double Height,
        Action? EscapeAction);

    private static readonly List<Registration> s_windows = [];
    private static bool s_initialized;

    private static readonly IReadOnlyDictionary<string, Color> s_standardPalette =
        new Dictionary<string, Color>(StringComparer.Ordinal)
        {
            ["WindowColor"] = Color.FromRgb(0x11, 0x12, 0x14),
            ["SurfaceColor"] = Color.FromRgb(0x17, 0x18, 0x1B),
            ["SurfaceRaisedColor"] = Color.FromRgb(0x1D, 0x1F, 0x24),
            ["ActionSurfaceColor"] = Color.FromRgb(0x27, 0x29, 0x2F),
            ["SurfaceHoverColor"] = Color.FromRgb(0x30, 0x33, 0x3A),
            ["AutoReturnProgressColor"] = Color.FromRgb(0x55, 0x5A, 0x65),
            ["SelectedSurfaceColor"] = Color.FromRgb(0x26, 0x34, 0x48),
            ["BorderColor"] = Color.FromRgb(0x35, 0x38, 0x40),
            ["InteractiveBorderColor"] = Color.FromRgb(0x4A, 0x4E, 0x59),
            ["FocusColor"] = Color.FromRgb(0x7A, 0x82, 0x92),
            ["TextColor"] = Color.FromRgb(0xF4, 0xF5, 0xF7),
            ["OnAccentColor"] = Colors.White,
            ["MutedColor"] = Color.FromRgb(0xA8, 0xAE, 0xBD),
            ["FaintColor"] = Color.FromRgb(0x68, 0x6E, 0x7C),
            ["AccentColor"] = Color.FromRgb(0x08, 0x7F, 0xF5),
            ["EvaderColor"] = Color.FromRgb(0x08, 0x7F, 0xF5),
            ["HunterColor"] = Color.FromRgb(0xFF, 0x52, 0x63),
            ["VictoryColor"] = Color.FromRgb(0xF6, 0xC9, 0x4C),
            ["AccentHoverColor"] = Color.FromRgb(0x1D, 0x8D, 0xFA),
            ["SuccessColor"] = Color.FromRgb(0x00, 0xCF, 0x65),
            ["SuccessHoverColor"] = Color.FromRgb(0x12, 0xDD, 0x75),
            ["DangerColor"] = Color.FromRgb(0xFF, 0x64, 0x70),
            ["DangerBorderColor"] = Color.FromRgb(0x8D, 0x39, 0x42),
            ["DangerSurfaceColor"] = Color.FromRgb(0x2A, 0x19, 0x1D),
            ["WarningColor"] = Color.FromRgb(0xA8, 0xAE, 0xBD),
            ["LatencyExcellentColor"] = Color.FromRgb(0x00, 0xCF, 0x65),
            ["LatencyGoodColor"] = Color.FromRgb(0xF6, 0xC9, 0x4C),
            ["LatencyFairColor"] = Color.FromRgb(0xFF, 0x9F, 0x43),
            ["LatencyPoorColor"] = Color.FromRgb(0xFF, 0x64, 0x70),
            ["LatencyCriticalColor"] = Color.FromRgb(0xC5, 0x31, 0x45),
            ["LatencyUnknownColor"] = Color.FromRgb(0x68, 0x6E, 0x7C),
            ["ScrollThumbColor"] = Color.FromRgb(0x69, 0x6E, 0x7A),
            ["OverlaySurfaceColor"] = Color.FromArgb(0xE8, 0x17, 0x18, 0x1B),
            ["OverlayBorderColor"] = Color.FromArgb(0x70, 0x40, 0x44, 0x4D),
            ["OverlayEditBackgroundColor"] = Color.FromArgb(0x30, 0x0A, 0x0C, 0x10),
        };

    public static bool AnimationsEnabled => !LocalSettings.Load().ReduceMotion;

    public static void Initialize()
    {
        if (!s_initialized)
        {
            SystemParameters.StaticPropertyChanged += SystemParametersChanged;
            SystemEvents.DisplaySettingsChanged += DisplaySettingsChanged;
            s_initialized = true;
        }

        ApplySystemPalette();
        Apply(LocalSettings.Load());
    }

    public static void Register(
        Window window,
        double width,
        double height,
        Action? escapeAction = null)
    {
        s_windows.RemoveAll(item => !item.Window.IsLoaded && item.Window != window);
        if (!s_windows.Any(item => ReferenceEquals(item.Window, window)))
        {
            var content = WrapContentInViewport(window);
            s_windows.Add(new Registration(window, content, width, height, escapeAction));
            window.SourceInitialized += (_, _) => ScheduleScale(window, width, height);
            window.DpiChanged += (_, _) => ScheduleScale(window, width, height);
            window.LocationChanged += (_, _) => ScheduleScale(window, width, height);
            window.PreviewKeyDown += RegisteredWindowPreviewKeyDown;
            window.Closed += (_, _) => s_windows.RemoveAll(item => ReferenceEquals(item.Window, window));
            KeyboardNavigation.SetTabNavigation(window, KeyboardNavigationMode.None);
        }
        var registration = s_windows.First(item => ReferenceEquals(item.Window, window));
        ApplyScale(registration, LocalSettings.Load().InterfaceScalePercent);
    }

    public static void ApplyPreviewScale(Window window, double width, double height, int percent)
    {
        ArgumentNullException.ThrowIfNull(window);
        if (window.Content is FrameworkElement content)
        {
            ApplyScale(window, content, width, height, percent, constrainToWorkArea: false, schedulePlacement: false);
        }
    }

    public static void Apply(LocalSettings settings)
    {
        if (Application.Current is null)
        {
            return;
        }

        foreach (var registration in s_windows.ToArray())
        {
            ApplyScale(registration, settings.InterfaceScalePercent);
        }
    }

    private static void ScheduleScale(Window window, double width, double height)
    {
        if (window.Dispatcher.HasShutdownStarted)
        {
            return;
        }

        _ = window.Dispatcher.BeginInvoke(
            () =>
            {
                var registration = s_windows.FirstOrDefault(item => ReferenceEquals(item.Window, window));
                if (registration is not null)
                {
                    ApplyScale(registration, LocalSettings.Load().InterfaceScalePercent);
                }
            },
            DispatcherPriority.Loaded);
    }

    private static FrameworkElement WrapContentInViewport(Window window)
    {
        if (window.Content is not FrameworkElement content)
        {
            throw new InvalidOperationException("A registered window must have framework content.");
        }

        window.Content = null;
        var viewport = new ScrollViewer
        {
            Content = content,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            CanContentScroll = false,
            Focusable = false,
            PanningMode = PanningMode.Both,
            Background = Brushes.Transparent,
        };
        window.Content = viewport;
        return content;
    }

    private static void ApplyScale(Registration registration, int percent) =>
        ApplyScale(
            registration.Window,
            registration.Content,
            registration.Width,
            registration.Height,
            percent,
            constrainToWorkArea: true,
            schedulePlacement: true);

    private static void ApplyScale(
        Window window,
        FrameworkElement content,
        double width,
        double height,
        int percent,
        bool constrainToWorkArea,
        bool schedulePlacement = true)
    {
        var available = GetAvailableSize(window);
        var dpi = VisualTreeHelper.GetDpi(window);
        var scrollBars = new Size(
            Math.Ceiling(SystemParameters.VerticalScrollBarWidth * dpi.DpiScaleX) / dpi.DpiScaleX,
            Math.Ceiling(SystemParameters.HorizontalScrollBarHeight * dpi.DpiScaleY) / dpi.DpiScaleY);
        var viewport = CalculateViewport(available, width, height, percent, constrainToWorkArea, scrollBars);
        content.LayoutTransform = new ScaleTransform(viewport.Scale, viewport.Scale);
        content.Width = width;
        content.Height = height;
        window.MinWidth = 0d;
        window.MinHeight = 0d;
        window.MaxWidth = double.PositiveInfinity;
        window.MaxHeight = double.PositiveInfinity;
        window.Width = viewport.Width;
        window.Height = viewport.Height;
        window.MinWidth = window.MaxWidth = window.Width;
        window.MinHeight = window.MaxHeight = window.Height;
        if (WindowChrome.GetWindowChrome(window) is { } chrome)
        {
            chrome.CaptionHeight = 32d * viewport.Scale;
        }
        content.InvalidateMeasure();
        content.InvalidateArrange();
        content.InvalidateVisual();
        if (schedulePlacement)
        {
            ScheduleOnScreenPlacement(window);
        }
    }

    internal static WindowViewport CalculateViewport(
        Size available,
        double width,
        double height,
        int percent,
        bool constrainToWorkArea = true,
        Size scrollBars = default)
    {
        if (!double.IsFinite(width) || !double.IsFinite(height) || width <= 0d || height <= 0d)
        {
            throw new ArgumentOutOfRangeException(nameof(width));
        }

        var scale = Math.Clamp(percent / 100d, MinimumApplicationScale, MaximumApplicationScale);
        var desiredWidth = Math.Round(width * scale, 2);
        var desiredHeight = Math.Round(height * scale, 2);
        if (!constrainToWorkArea)
        {
            return new WindowViewport(scale, desiredWidth, desiredHeight, IsScrollable: false);
        }

        var usableWidth = Math.Max(1d, available.Width - ScreenInset * 2d);
        var usableHeight = Math.Max(1d, available.Height - ScreenInset * 2d);
        // Reserve room for a single scrollbar so it cannot hide the caption or force a second one.
        var widthWithBar = desiredWidth + (desiredHeight > usableHeight ? scrollBars.Width : 0d);
        var heightWithBar = desiredHeight + (desiredWidth > usableWidth ? scrollBars.Height : 0d);
        var viewportWidth = Math.Floor(Math.Min(widthWithBar, usableWidth) * 100d) / 100d;
        var viewportHeight = Math.Floor(Math.Min(heightWithBar, usableHeight) * 100d) / 100d;
        return new WindowViewport(
            scale,
            viewportWidth,
            viewportHeight,
            viewportWidth < desiredWidth || viewportHeight < desiredHeight);
    }

    internal readonly record struct WindowViewport(
        double Scale,
        double Width,
        double Height,
        bool IsScrollable);

    internal static IReadOnlyDictionary<string, Color> PaletteFor(bool highContrast)
    {
        if (!highContrast)
        {
            return s_standardPalette;
        }

        return new Dictionary<string, Color>(StringComparer.Ordinal)
        {
            ["WindowColor"] = SystemColors.WindowColor,
            ["SurfaceColor"] = SystemColors.WindowColor,
            ["SurfaceRaisedColor"] = SystemColors.ControlColor,
            ["ActionSurfaceColor"] = SystemColors.ControlColor,
            ["SurfaceHoverColor"] = SystemColors.HighlightColor,
            ["AutoReturnProgressColor"] = SystemColors.GrayTextColor,
            ["SelectedSurfaceColor"] = SystemColors.HighlightColor,
            ["BorderColor"] = SystemColors.WindowTextColor,
            ["InteractiveBorderColor"] = SystemColors.WindowTextColor,
            ["FocusColor"] = SystemColors.HighlightColor,
            ["TextColor"] = SystemColors.WindowTextColor,
            ["OnAccentColor"] = SystemColors.HighlightTextColor,
            ["MutedColor"] = SystemColors.WindowTextColor,
            ["FaintColor"] = SystemColors.GrayTextColor,
            ["AccentColor"] = SystemColors.HighlightColor,
            ["EvaderColor"] = SystemColors.HighlightColor,
            ["HunterColor"] = SystemColors.HotTrackColor,
            ["VictoryColor"] = SystemColors.HighlightColor,
            ["AccentHoverColor"] = SystemColors.HighlightColor,
            ["SuccessColor"] = SystemColors.HighlightColor,
            ["SuccessHoverColor"] = SystemColors.HighlightColor,
            ["DangerColor"] = SystemColors.HotTrackColor,
            ["DangerBorderColor"] = SystemColors.WindowTextColor,
            ["DangerSurfaceColor"] = SystemColors.WindowColor,
            ["WarningColor"] = SystemColors.WindowTextColor,
            ["LatencyExcellentColor"] = SystemColors.HighlightColor,
            ["LatencyGoodColor"] = SystemColors.HighlightColor,
            ["LatencyFairColor"] = SystemColors.HighlightColor,
            ["LatencyPoorColor"] = SystemColors.HighlightColor,
            ["LatencyCriticalColor"] = SystemColors.HighlightColor,
            ["LatencyUnknownColor"] = SystemColors.GrayTextColor,
            ["ScrollThumbColor"] = SystemColors.WindowTextColor,
            ["OverlaySurfaceColor"] = SystemColors.WindowColor,
            ["OverlayBorderColor"] = SystemColors.WindowTextColor,
            ["OverlayEditBackgroundColor"] = SystemColors.WindowColor,
        };
    }

    private static void ApplySystemPalette()
    {
        if (Application.Current?.Resources is not { } resources)
        {
            return;
        }

        foreach (var (key, color) in PaletteFor(SystemParameters.HighContrast))
        {
            if (FindResourceDictionary(resources, key) is { } dictionary)
            {
                dictionary[key] = color;
            }
        }
    }

    private static ResourceDictionary? FindResourceDictionary(ResourceDictionary dictionary, string key)
    {
        if (dictionary.Contains(key))
        {
            return dictionary;
        }

        foreach (var merged in dictionary.MergedDictionaries)
        {
            if (FindResourceDictionary(merged, key) is { } match)
            {
                return match;
            }
        }

        return null;
    }

    private static void SystemParametersChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (!string.Equals(e.PropertyName, nameof(SystemParameters.HighContrast), StringComparison.Ordinal))
        {
            return;
        }

        RunOnApplicationDispatcher(ApplySystemPalette);
    }

    private static void DisplaySettingsChanged(object? sender, EventArgs e) =>
        RunOnApplicationDispatcher(RefreshRegisteredWindows);

    private static void RunOnApplicationDispatcher(Action action)
    {
        if (Application.Current?.Dispatcher is not { HasShutdownStarted: false } dispatcher)
        {
            return;
        }

        if (dispatcher.CheckAccess())
        {
            action();
        }
        else
        {
            _ = dispatcher.BeginInvoke(action, DispatcherPriority.Normal);
        }
    }

    private static void RefreshRegisteredWindows()
    {
        foreach (var registration in s_windows.ToArray())
        {
            ScheduleScale(registration.Window, registration.Width, registration.Height);
        }
    }

    private static void RegisteredWindowPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (sender is not Window window)
        {
            return;
        }

        if (e.Key == Key.System && e.SystemKey == Key.Space)
        {
            var menuPoint = window.PointToScreen(new Point(0d, 32d));
            SystemCommands.ShowSystemMenu(window, menuPoint);
            e.Handled = true;
            return;
        }

        if (e.Key != Key.Escape || e.IsRepeat)
        {
            return;
        }

        var registration = s_windows.FirstOrDefault(item => ReferenceEquals(item.Window, window));
        if (registration?.EscapeAction is not null)
        {
            registration.EscapeAction();
            e.Handled = true;
        }
    }

    private static void ScheduleOnScreenPlacement(Window window)
    {
        if (window.Dispatcher.HasShutdownStarted)
        {
            return;
        }

        _ = window.Dispatcher.BeginInvoke(() => KeepOnCurrentScreen(window), DispatcherPriority.ContextIdle);
    }

    private static void KeepOnCurrentScreen(Window window)
    {
        var handle = new WindowInteropHelper(window).Handle;
        if (handle == 0 || !NativeMethods.GetWindowRect(handle, out var rect))
        {
            return;
        }

        var workArea = System.Windows.Forms.Screen.FromHandle(handle).WorkingArea;
        var dpi = VisualTreeHelper.GetDpi(window);
        var insetX = (int)Math.Round(ScreenInset * dpi.DpiScaleX);
        var insetY = (int)Math.Round(ScreenInset * dpi.DpiScaleY);
        var width = rect.Right - rect.Left;
        var height = rect.Bottom - rect.Top;
        var maximumLeft = Math.Max(workArea.Left + insetX, workArea.Right - insetX - width);
        var maximumTop = Math.Max(workArea.Top + insetY, workArea.Bottom - insetY - height);
        var left = Math.Clamp(rect.Left, workArea.Left + insetX, maximumLeft);
        var top = Math.Clamp(rect.Top, workArea.Top + insetY, maximumTop);
        if (left != rect.Left || top != rect.Top)
        {
            _ = NativeMethods.SetWindowPos(
                handle,
                IntPtr.Zero,
                left,
                top,
                0,
                0,
                NativeMethods.SwpNoSize | NativeMethods.SwpNoZOrder | NativeMethods.SwpNoActivate);
        }
    }

    private static Size GetAvailableSize(Window window)
    {
        var handle = new WindowInteropHelper(window).Handle;
        if (handle == 0)
        {
            return new Size(SystemParameters.WorkArea.Width, SystemParameters.WorkArea.Height);
        }

        var area = System.Windows.Forms.Screen.FromHandle(handle).WorkingArea;
        var dpi = VisualTreeHelper.GetDpi(window);
        return new Size(area.Width / dpi.DpiScaleX, area.Height / dpi.DpiScaleY);
    }

    private static partial class NativeMethods
    {
        internal const uint SwpNoSize = 0x0001;
        internal const uint SwpNoZOrder = 0x0004;
        internal const uint SwpNoActivate = 0x0010;

        [System.Runtime.InteropServices.LibraryImport("user32.dll")]
        [return: System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.Bool)]
        internal static partial bool GetWindowRect(IntPtr window, out NativeRect rect);

        [System.Runtime.InteropServices.LibraryImport("user32.dll")]
        [return: System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.Bool)]
        internal static partial bool SetWindowPos(
            IntPtr window,
            IntPtr insertAfter,
            int x,
            int y,
            int width,
            int height,
            uint flags);
    }

    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
    private struct NativeRect
    {
        internal int Left;
        internal int Top;
        internal int Right;
        internal int Bottom;
    }

}
