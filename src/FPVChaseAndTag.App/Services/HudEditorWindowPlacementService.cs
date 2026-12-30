using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shell;

namespace FPVChaseAndTag.App.Services;

internal sealed partial class HudEditorWindowPlacementService : IDisposable
{
    private const double DefaultWidth = 360d;
    private const double DefaultHeight = 720d;
    private const double MinimumWidth = 320d;
    private const double MinimumHeight = 600d;
    private const double WorkAreaInset = 12d;
    private const int WindowMessageSystemCommand = 0x0112;
    private const int SystemCommandMaximize = 0xF030;
    private const uint SetWindowPositionNoActivate = 0x0010;
    private const uint SetWindowPositionNoZOrder = 0x0004;

    private readonly Window _window;
    private readonly Window _anchor;
    private readonly FrameworkElement _scaleRoot;
    private HwndSource? _source;
    private PixelBounds? _lastNormalBounds;
    private bool _disposed;

    public HudEditorWindowPlacementService(Window window, Window anchor, FrameworkElement scaleRoot)
    {
        _window = window;
        _anchor = anchor;
        _scaleRoot = scaleRoot;

        ApplyApplicationScale();
        _window.SourceInitialized += WindowSourceInitialized;
        _window.LocationChanged += WindowBoundsChanged;
        _window.SizeChanged += WindowBoundsChanged;
        _window.StateChanged += WindowBoundsChanged;
    }

    public void Save()
    {
        CaptureNormalBounds();
        if (_lastNormalBounds is not { } bounds)
        {
            return;
        }

        var center = new System.Drawing.Point(
            bounds.Left + bounds.Width / 2,
            bounds.Top + bounds.Height / 2);
        var display = System.Windows.Forms.Screen.FromPoint(center);
        var settings = LocalSettings.Load();
        LocalSettings.Save(settings with
        {
            HudEditorPlacement = new HudEditorWindowPlacement(
                display.DeviceName,
                bounds.Left,
                bounds.Top,
                bounds.Width,
                bounds.Height),
        });
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _window.SourceInitialized -= WindowSourceInitialized;
        _window.LocationChanged -= WindowBoundsChanged;
        _window.SizeChanged -= WindowBoundsChanged;
        _window.StateChanged -= WindowBoundsChanged;
        if (_source is not null)
        {
            _source.RemoveHook(WindowProcedure);
            _source = null;
        }
    }

    private void ApplyApplicationScale(double? effectiveScale = null)
    {
        var scale = effectiveScale ?? LocalSettings.Load().InterfaceScalePercent / 100d;
        _scaleRoot.LayoutTransform = new ScaleTransform(scale, scale);
        _window.MinWidth = MinimumWidth * scale;
        _window.MinHeight = MinimumHeight * scale;
        _window.Width = DefaultWidth * scale;
        _window.Height = DefaultHeight * scale;
        if (WindowChrome.GetWindowChrome(_window) is { } chrome)
        {
            chrome.CaptionHeight = 44d * scale;
            chrome.ResizeBorderThickness = new Thickness(7d * scale);
        }
    }

    private void WindowSourceInitialized(object? sender, EventArgs e)
    {
        var helper = new WindowInteropHelper(_window);
        _source = HwndSource.FromHwnd(helper.Handle);
        _source?.AddHook(WindowProcedure);
        Restore(helper.Handle);
        CaptureNormalBounds();
    }

    private void Restore(IntPtr handle)
    {
        var settings = LocalSettings.Load();
        var saved = settings.HudEditorPlacement;
        var savedDisplay = saved is null
            ? null
            : System.Windows.Forms.Screen.AllScreens.FirstOrDefault(screen =>
                string.Equals(screen.DeviceName, saved.DisplayId, StringComparison.OrdinalIgnoreCase));
        var target = savedDisplay ?? ScreenForAnchor();
        if (saved is not null && savedDisplay is null)
        {
            target = System.Windows.Forms.Screen.PrimaryScreen ?? target;
        }

        var dpi = GetEffectiveDpi(target);
        var applicationScale = CalculateEffectiveApplicationScale(
            settings.InterfaceScalePercent / 100d,
            target.WorkingArea.Width,
            target.WorkingArea.Height,
            dpi.X,
            dpi.Y);
        ApplyApplicationScale(applicationScale);
        var minimumWidth = (int)Math.Ceiling(MinimumWidth * applicationScale * dpi.X / 96d);
        var minimumHeight = (int)Math.Ceiling(MinimumHeight * applicationScale * dpi.Y / 96d);
        var defaultWidth = (int)Math.Round(DefaultWidth * applicationScale * dpi.X / 96d);
        var defaultHeight = (int)Math.Round(DefaultHeight * applicationScale * dpi.Y / 96d);
        var insetX = (int)Math.Round(WorkAreaInset * dpi.X / 96d);
        var insetY = (int)Math.Round(WorkAreaInset * dpi.Y / 96d);
        var workArea = target.WorkingArea;
        var availableWidth = Math.Max(1, workArea.Width - insetX * 2);
        var availableHeight = Math.Max(1, workArea.Height - insetY * 2);
        var width = Math.Clamp(saved?.WidthPixels ?? defaultWidth, Math.Min(minimumWidth, availableWidth), availableWidth);
        var height = Math.Clamp(saved?.HeightPixels ?? defaultHeight, Math.Min(minimumHeight, availableHeight), availableHeight);

        var restoreSavedPosition = saved is not null && savedDisplay is not null;
        var left = restoreSavedPosition
            ? saved!.LeftPixels
            : workArea.Left + (workArea.Width - width) / 2;
        var top = restoreSavedPosition
            ? saved!.TopPixels
            : workArea.Top + (workArea.Height - height) / 2;
        left = Math.Clamp(left, workArea.Left + insetX, workArea.Right - insetX - width);
        top = Math.Clamp(top, workArea.Top + insetY, workArea.Bottom - insetY - height);

        _ = NativeMethods.SetWindowPos(
            handle,
            IntPtr.Zero,
            left,
            top,
            width,
            height,
            SetWindowPositionNoActivate | SetWindowPositionNoZOrder);
        _lastNormalBounds = new PixelBounds(left, top, width, height);
    }

    internal static double CalculateEffectiveApplicationScale(
        double requestedScale,
        int workAreaWidthPixels,
        int workAreaHeightPixels,
        double dpiX,
        double dpiY)
    {
        var normalizedRequested = double.IsFinite(requestedScale)
            ? Math.Clamp(requestedScale, 0.25d, 2d)
            : 1d;
        var normalizedDpiX = double.IsFinite(dpiX) && dpiX > 0d ? dpiX : 96d;
        var normalizedDpiY = double.IsFinite(dpiY) && dpiY > 0d ? dpiY : 96d;
        var availableWidthDip = Math.Max(
            1d,
            (Math.Max(1, workAreaWidthPixels) * 96d / normalizedDpiX) - (WorkAreaInset * 2d));
        var availableHeightDip = Math.Max(
            1d,
            (Math.Max(1, workAreaHeightPixels) * 96d / normalizedDpiY) - (WorkAreaInset * 2d));
        var fitScale = Math.Min(
            availableWidthDip / DefaultWidth,
            availableHeightDip / DefaultHeight);
        return Math.Max(0.01d, Math.Min(normalizedRequested, fitScale));
    }

    private System.Windows.Forms.Screen ScreenForAnchor()
    {
        var anchorHandle = new WindowInteropHelper(_anchor).Handle;
        return anchorHandle == IntPtr.Zero
            ? System.Windows.Forms.Screen.PrimaryScreen ?? System.Windows.Forms.Screen.AllScreens[0]
            : System.Windows.Forms.Screen.FromHandle(anchorHandle);
    }

    private void WindowBoundsChanged(object? sender, EventArgs e) => CaptureNormalBounds();

    private void WindowBoundsChanged(object? sender, SizeChangedEventArgs e) => CaptureNormalBounds();

    private void CaptureNormalBounds()
    {
        if (_window.WindowState != WindowState.Normal)
        {
            return;
        }

        var handle = new WindowInteropHelper(_window).Handle;
        if (handle == IntPtr.Zero || !NativeMethods.GetWindowRect(handle, out var rect))
        {
            return;
        }

        var width = rect.Right - rect.Left;
        var height = rect.Bottom - rect.Top;
        if (width > 0 && height > 0)
        {
            _lastNormalBounds = new PixelBounds(rect.Left, rect.Top, width, height);
        }
    }

    private IntPtr WindowProcedure(IntPtr window, int message, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (message == WindowMessageSystemCommand && (checked((int)wParam) & 0xFFF0) == SystemCommandMaximize)
        {
            handled = true;
        }

        return IntPtr.Zero;
    }

    private static EffectiveDpi GetEffectiveDpi(System.Windows.Forms.Screen screen)
    {
        var center = new NativePoint(
            screen.Bounds.Left + screen.Bounds.Width / 2,
            screen.Bounds.Top + screen.Bounds.Height / 2);
        var monitor = NativeMethods.MonitorFromPoint(center, 2);
        if (monitor != IntPtr.Zero &&
            NativeMethods.GetDpiForMonitor(monitor, 0, out var dpiX, out var dpiY) == 0 &&
            dpiX is >= 72 and <= 768 && dpiY is >= 72 and <= 768)
        {
            return new EffectiveDpi(dpiX, dpiY);
        }

        return new EffectiveDpi(96, 96);
    }

    private readonly record struct PixelBounds(int Left, int Top, int Width, int Height);

    private readonly record struct EffectiveDpi(uint X, uint Y);

    [StructLayout(LayoutKind.Sequential)]
    private readonly struct NativePoint(int x, int y)
    {
        public readonly int X = x;
        public readonly int Y = y;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeRect
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    private static partial class NativeMethods
    {
        [LibraryImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static partial bool GetWindowRect(IntPtr window, out NativeRect rect);

        [LibraryImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static partial bool SetWindowPos(
            IntPtr window,
            IntPtr insertAfter,
            int x,
            int y,
            int width,
            int height,
            uint flags);

        [LibraryImport("user32.dll")]
        internal static partial IntPtr MonitorFromPoint(NativePoint point, uint flags);

        [LibraryImport("shcore.dll")]
        internal static partial int GetDpiForMonitor(
            IntPtr monitor,
            int dpiType,
            out uint dpiX,
            out uint dpiY);
    }
}
