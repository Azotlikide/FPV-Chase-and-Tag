using System.Globalization;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Media;
using FPVChaseAndTag.App.Gameplay;
using FPVChaseAndTag.App.Services;
using FPVChaseAndTag.App.ViewModels;

namespace FPVChaseAndTag.App.Controls;

/// <summary>Three LED lenses on a fixed 264 × 168 DIP plate, sampled from the match timeline.</summary>
public sealed class StartingBeam : Control
{
    public static readonly DependencyProperty TextProperty = DependencyProperty.Register(
        nameof(Text), typeof(string), typeof(StartingBeam),
        new FrameworkPropertyMetadata(string.Empty, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty IsHighContrastProperty = DependencyProperty.Register(
        nameof(IsHighContrast), typeof(bool), typeof(StartingBeam),
        new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.AffectsRender));

    private static readonly Brush Housing = Solid(0x0C121B);
    private static readonly Brush Face = Solid(0x202937);
    private static readonly Brush Bezel = Solid(0x394553);
    private static readonly Brush Socket = Solid(0x0A0E15);
    private static readonly Brush DarkLens = Solid(0x121922);
    private static readonly Brush Unlit = Solid(0x263141);
    private static readonly Brush Label = Solid(0xF4F5F7);
    private static readonly Brush Glass = Freeze(new LinearGradientBrush(
        new GradientStopCollection
        {
            new(Colors.Transparent, 0), new(Colors.White, 0.5), new(Colors.Transparent, 1),
        }, new Point(0, 0.31), new Point(1, 0.69)));
    private static readonly LampPaint Amber = new(0xF6C94C, 0xFFE28C, 0xD08905, 0xB1750D, 0xFFDD68, 0xFFFCE1);
    private static readonly LampPaint Green = new(0x00CF65, 0x34ED8F, 0x009742, 0x009D44, 0x21F582, 0xC1FFE0);
    private static readonly RectangleGeometry Plate = Freeze(new RectangleGeometry(new Rect(11, 16, 242, 95), 14, 14));
    private static readonly EllipseGeometry LensClip = Freeze(new EllipseGeometry(default(Point), 27.3, 27.3));
    private static readonly TranslateTransform[] Slots =
        [Freeze(new TranslateTransform(58, 63)), Freeze(new TranslateTransform(132, 63)), Freeze(new TranslateTransform(206, 63))];
    private static readonly LedRing[] Rings = BuildRings();

    private bool _subscribed;
    private bool _animate;
    private StartingBeamFrame? _lastFrame;
    private string? _caption;
    private Geometry? _glyph;

    public StartingBeam()
    {
        Focusable = false;
        Loaded += (_, _) => UpdateClock();
        IsVisibleChanged += (_, _) => UpdateClock();
        DataContextChanged += (_, _) => UpdateClock();
        Unloaded += (_, _) => StopClock();
    }

    public string Text
    {
        get => (string)GetValue(TextProperty);
        set => SetValue(TextProperty, value);
    }

    public bool IsHighContrast
    {
        get => (bool)GetValue(IsHighContrastProperty);
        set => SetValue(IsHighContrastProperty, value);
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new FrameworkElementAutomationPeer(this);

    private void UpdateClock()
    {
        StopClock();
        if (!IsLoaded || !IsVisible)
        {
            return;
        }
        if (DataContext is OverlayViewModel model && !model.SuppressAnimations)
        {
            _animate = !LocalSettings.Load().ReduceMotion;
            // Even with motion disabled the discrete changes must respect the 350 ms interval.
            CompositionTarget.Rendering += RenderFrame;
            _subscribed = true;
        }
        InvalidateVisual();
    }

    private void StopClock()
    {
        if (_subscribed)
        {
            CompositionTarget.Rendering -= RenderFrame;
            _subscribed = false;
        }
        _animate = false;
    }

    private StartingBeamFrame? CurrentFrame()
    {
        if (DataContext is not OverlayViewModel model)
        {
            return Text == "3" ? new StartingBeamFrame(450) : null;
        }
        var frame = model.SampleStartingBeam();
        return _animate && !IsHighContrast && SystemParameters.ClientAreaAnimation
            ? frame
            : frame?.WithoutMotion();
    }

    private void RenderFrame(object? sender, EventArgs e)
    {
        if (_lastFrame != CurrentFrame())
        {
            InvalidateVisual();
        }
    }

    protected override void OnRender(DrawingContext drawingContext)
    {
        base.OnRender(drawingContext);
        _lastFrame = CurrentFrame();
        if (_lastFrame is not { } frame)
        {
            return;
        }

        var contrast = IsHighContrast;
        var housing = contrast ? SystemColors.WindowBrush : Housing;
        var outline = contrast ? new Pen(SystemColors.WindowTextBrush, 2) : null;
        if (frame.Exit > 0)
        {
            drawingContext.PushOpacity(1 - frame.Exit);
            drawingContext.PushTransform(new TranslateTransform(0, -7 * frame.Exit));
        }
        drawingContext.DrawRoundedRectangle(housing, outline, new Rect(82, 94, 100, 60), 10, 10);
        drawingContext.DrawGeometry(housing, outline, Plate);
        drawingContext.PushClip(Plate);
        if (!contrast)
        {
            drawingContext.DrawRoundedRectangle(Face, null, new Rect(15, 20, 234, 86), 10, 10);
        }
        for (var i = 0; i < Slots.Length; i++)
        {
            drawingContext.PushTransform(Slots[i]);
            if (contrast)
            {
                drawingContext.DrawEllipse(i < frame.LitCount ? SystemColors.WindowTextBrush : housing,
                    outline, default, 28, 28);
            }
            else
            {
                DrawLamp(drawingContext, frame, i);
            }
            drawingContext.Pop();
        }
        drawingContext.Pop();
        if (!frame.Dark)
        {
            DrawCaption(drawingContext, frame);
        }
        if (frame.Exit > 0)
        {
            drawingContext.Pop();
            drawingContext.Pop();
        }
    }

    private static void DrawLamp(DrawingContext dc, StartingBeamFrame frame, int index)
    {
        var (power, flash, remaining) = frame.Lamp(index);
        var paint = frame.Go ? Green : Amber;
        dc.DrawEllipse(Bezel, null, default, 33.5, 33.5);
        dc.DrawEllipse(Socket, null, default, 32.5, 32.5);
        Glow(dc, paint.Glow, 42 + flash * 7, power * (0.61 + 0.3 * flash));
        dc.DrawEllipse(DarkLens, null, default, 28.5, 28.5);
        if (power > 0)
        {
            dc.PushOpacity(power);
            dc.DrawEllipse(paint.Rim, null, default, 28.5, 28.5);
            dc.DrawEllipse(paint.Edge, null, default, 28, 28);
            dc.DrawEllipse(paint.Base, null, default, 27.2, 27.2);
            dc.Pop();
        }

        var wave = frame.Age / (frame.Go ? 295 : 410);
        foreach (var ring in Rings)
        {
            var level = power * (frame.Go ? 1 : StartingBeamFrame.Smooth((remaining - ring.Radius * 61) / 54));
            if (level < 1)
            {
                dc.DrawGeometry(Unlit, null, ring.Dots);
            }
            if (level <= 0)
            {
                continue;
            }
            var lift = StartingBeamFrame.Pulse(wave - ring.Radius, 0.235);
            if (level < 1)
            {
                dc.PushOpacity(level);
            }
            dc.DrawGeometry(paint.Led, null, lift > 0.5 ? ring.BrightDots : ring.Dots);
            if (lift > 0.005)
            {
                dc.PushOpacity(0.7 * lift);
                dc.DrawGeometry(paint.Flash, null, ring.Dots);
                dc.Pop();
            }
            if (level < 1)
            {
                dc.Pop();
            }
        }

        if (power <= 0)
        {
            return;
        }
        var scan = -48 + 96 * Math.Clamp((frame.Age - 60) / (frame.Go ? 605 : 725), 0, 1);
        dc.PushClip(LensClip);
        dc.PushOpacity(power * 0.19);
        dc.DrawRectangle(Glass, null, new Rect(scan - 13, -28, 26, 56));
        dc.Pop();
        dc.Pop();
        Glow(dc, paint.Highlight, 36 + 7 * flash,
            power * (0.035 + 0.31 * flash + 0.045 * Math.Sin(Math.PI * frame.Age / 750)));
    }

    private void DrawCaption(DrawingContext dc, StartingBeamFrame frame)
    {
        var text = frame.Go && DataContext is OverlayViewModel model
            ? model.GoSignal
            : frame.LitCount switch { 3 => "3", 2 => "2", _ => "1" };
        if (_caption != text || _glyph is null)
        {
            _caption = text;
            var typeface = new Typeface(FontFamily, FontStyles.Normal, FontWeights.Bold, FontStretches.Normal);
            var formatted = new FormattedText(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                typeface, frame.Go ? 36 : 45, Label, VisualTreeHelper.GetDpi(this).PixelsPerDip);
            _glyph = Freeze(formatted.BuildGeometry(default));
        }
        var bounds = _glyph.Bounds;
        if (bounds.IsEmpty)
        {
            return;
        }
        var (scale, shift, opacity) = frame.Caption();
        scale *= Math.Min(1, Math.Min(80 / bounds.Width, 36 / bounds.Height));
        dc.PushTransform(new TranslateTransform(132, 131 + shift));
        dc.PushTransform(new ScaleTransform(scale, scale));
        if (frame.Go && !IsHighContrast)
        {
            Glow(dc, Green.Glow, 38, 0.25 * StartingBeamFrame.Pulse(frame.Age - 112, 78));
        }
        dc.PushOpacity(opacity);
        dc.PushTransform(new TranslateTransform(-bounds.X - bounds.Width / 2, -bounds.Y - bounds.Height / 2));
        dc.DrawGeometry(IsHighContrast ? SystemColors.WindowTextBrush : frame.Go ? Green.Rim : Label, null, _glyph);
        dc.Pop();
        dc.Pop();
        dc.Pop();
        dc.Pop();
    }

    private static void Glow(DrawingContext dc, Brush brush, double radius, double opacity)
    {
        if (opacity >= 0.001)
        {
            dc.PushOpacity(opacity);
            dc.DrawEllipse(brush, null, default, radius, radius);
            dc.Pop();
        }
    }

    // Dots on the same radius share both pulse and fade. Keep the geometry out of the render loop.
    private static LedRing[] BuildRings()
    {
        var dots = from j in Enumerable.Range(-6, 13)
                   from k in Enumerable.Range(-6, 13)
                   let distance = j * j + k * k
                   where distance <= 37
                   group new Point(j * 28 / 6.8, k * 28 / 6.8) by distance;
        return dots.Select(g => new LedRing(Math.Sqrt(g.Key) / 6.1, CircleSet(g, 1.684), CircleSet(g, 1.894))).ToArray();

        static Geometry CircleSet(IEnumerable<Point> centers, double radius)
        {
            var geometry = new GeometryGroup();
            foreach (var center in centers)
            {
                geometry.Children.Add(new EllipseGeometry(center, radius, radius));
            }
            return Freeze(geometry);
        }
    }

    private sealed record LedRing(double Radius, Geometry Dots, Geometry BrightDots);

    private sealed class LampPaint(int rim, int hot, int edge, int fill, int led, int flash)
    {
        public Brush Rim { get; } = Solid(rim);
        public Brush Base { get; } = Solid(fill);
        public Brush Led { get; } = Solid(led);
        public Brush Flash { get; } = Solid(flash);
        public Brush Glow { get; } = Halo(rim);
        public Brush Highlight { get; } = Halo(hot);
        public Brush Edge { get; } = Freeze(new RadialGradientBrush(
            new GradientStopCollection { new(Rgb(hot), 0), new(Rgb(rim), 0.73), new(Rgb(edge), 1) })
        { GradientOrigin = new Point(0.5, 0.375) });
    }

    private static RadialGradientBrush Halo(int value)
    {
        var color = Rgb(value);
        return Freeze(new RadialGradientBrush(new GradientStopCollection
        {
            new(color, 0), new(Color.FromArgb(160, color.R, color.G, color.B), 0.57),
            new(Color.FromArgb(0, color.R, color.G, color.B), 1),
        }));
    }

    private static Color Rgb(int value) => Color.FromRgb((byte)(value >> 16), (byte)(value >> 8), (byte)value);
    private static SolidColorBrush Solid(int value) => Freeze(new SolidColorBrush(Rgb(value)));

    private static T Freeze<T>(T value) where T : Freezable
    {
        value.Freeze();
        return value;
    }
}
