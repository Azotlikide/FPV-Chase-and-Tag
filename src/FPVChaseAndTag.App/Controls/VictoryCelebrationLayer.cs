using System.Windows;
using System.Windows.Media;
using FPVChaseAndTag.App.Gameplay;
using FPVChaseAndTag.Core.Timing;

namespace FPVChaseAndTag.App.Controls;

public sealed class VictoryCelebrationLayer : FrameworkElement
{
    public static readonly DependencyProperty IsActiveProperty = DependencyProperty.Register(
        nameof(IsActive), typeof(bool), typeof(VictoryCelebrationLayer),
        new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.AffectsRender, OnAnimationPropertyChanged));

    public static readonly DependencyProperty IsAnimationEnabledProperty = DependencyProperty.Register(
        nameof(IsAnimationEnabled), typeof(bool), typeof(VictoryCelebrationLayer),
        new FrameworkPropertyMetadata(true, FrameworkPropertyMetadataOptions.AffectsRender, OnAnimationPropertyChanged));

    public static readonly DependencyProperty PreviewElapsedSecondsProperty = DependencyProperty.Register(
        nameof(PreviewElapsedSeconds), typeof(double), typeof(VictoryCelebrationLayer),
        new FrameworkPropertyMetadata(double.NaN, FrameworkPropertyMetadataOptions.AffectsRender, OnAnimationPropertyChanged));

    public static readonly DependencyProperty TrophySourceProperty = DependencyProperty.Register(
        nameof(TrophySource), typeof(ImageSource), typeof(VictoryCelebrationLayer),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    private static readonly SolidColorBrush[] PaperBrushes =
    [
        FrozenBrush(255, 218, 105), FrozenBrush(255, 241, 191), FrozenBrush(255, 179, 34),
        FrozenBrush(255, 247, 217), FrozenBrush(246, 201, 76), FrozenBrush(183, 118, 26),
    ];

    private static readonly SolidColorBrush LightRibbon = FrozenBrush(255, 229, 113);
    private static readonly SolidColorBrush DarkRibbon = FrozenBrush(201, 128, 25);
    private static readonly SolidColorBrush StarBrush = FrozenBrush(255, 251, 218);
    private static readonly RadialGradientBrush StarGlow = Glow(255, 188, 39);
    private static readonly RadialGradientBrush MoteGlow = Glow(255, 198, 83);
    private static readonly RadialGradientBrush TrophyGlow = Glow(255, 193, 68);
    private static readonly LinearGradientBrush Mask = Freeze(new LinearGradientBrush(
        [new(Colors.Transparent, 0), new(Colors.Black, .12), new(Colors.Black, .81), new(Colors.Transparent, 1)],
        new Point(0, 0), new Point(0, VictoryCelebrationModel.Height))
    { MappingMode = BrushMappingMode.Absolute });
    private static readonly LinearGradientBrush Rays = Freeze(new LinearGradientBrush(
        Color.FromArgb(48, 255, 213, 96), Color.FromArgb(0, 255, 213, 96), new Point(.05, 0), new Point(1, 0)));
    private static readonly LinearGradientBrush Trail = Freeze(new LinearGradientBrush(
        Color.FromArgb(0, 251, 195, 65), Color.FromRgb(255, 234, 166), new Point(0, 0), new Point(1, 0)));
    private static readonly Geometry Beam = Freeze(Geometry.Parse("M0,0 L1,1 1,-1 Z"));
    private static readonly Geometry Star = Freeze(Geometry.Parse(
        "M0,-1 Q.065,-.09 .84,0 Q.065,.09 0,1 Q-.065,.09 -.84,0 Q-.065,-.09 0,-1 Z"));

    // The seams pass through transparent spaces between the two handles and the leaves.
    private static readonly Rect MedalBounds = new(0, 0, 207, 138);
    private static readonly Geometry LeftBranch = MedalPart("M0,0 H270 L305,305 329,442 410,590 540,714 545,925 545,1024 H0Z");
    private static readonly Geometry RightBranch = MedalPart("M1536,0 H1266 L1231,305 1207,442 1126,590 996,714 991,925 991,1024 H1536Z");
    private static readonly Geometry Cup = MedalPart(
        "M270,0 L305,305 329,442 410,590 540,714 545,925 545,1024 H991 L991,925 996,714 1126,590 1207,442 1231,305 1266,0 Z");

    private readonly IMonotonicClock _clock;
    private readonly VictoryCelebrationModel _model = new();
    private long _startedAt;
    private bool _renderingSubscribed;

    public VictoryCelebrationLayer() : this(StopwatchClock.Instance) { }

    internal VictoryCelebrationLayer(IMonotonicClock clock)
    {
        _clock = clock;
        IsHitTestVisible = false;
        Focusable = false;
        Loaded += (_, _) => UpdateRenderingSubscription();
        IsVisibleChanged += (_, _) => UpdateRenderingSubscription();
        Unloaded += (_, _) => DetachRendering();
    }

    public bool IsActive
    {
        get => (bool)GetValue(IsActiveProperty);
        set => SetValue(IsActiveProperty, value);
    }

    public bool IsAnimationEnabled
    {
        get => (bool)GetValue(IsAnimationEnabledProperty);
        set => SetValue(IsAnimationEnabledProperty, value);
    }

    public double PreviewElapsedSeconds
    {
        get => (double)GetValue(PreviewElapsedSecondsProperty);
        set => SetValue(PreviewElapsedSecondsProperty, value);
    }

    public ImageSource? TrophySource
    {
        get => (ImageSource?)GetValue(TrophySourceProperty);
        set => SetValue(TrophySourceProperty, value);
    }

    private bool HasPreviewTime => double.IsFinite(PreviewElapsedSeconds) && PreviewElapsedSeconds >= 0;
    private double Elapsed => _clock.GetElapsedTime(_startedAt, _clock.GetTimestamp()).TotalSeconds;

    protected override void OnRender(DrawingContext drawingContext)
    {
        base.OnRender(drawingContext);
        var dc = drawingContext;
        if (!IsActive || TrophySource is not { } image || ActualWidth <= 0 || ActualHeight <= 0)
        {
            return;
        }

        var still = !HasPreviewTime && (!IsAnimationEnabled || SystemParameters.HighContrast || !SystemParameters.ClientAreaAnimation);
        var t = Math.Clamp(HasPreviewTime ? PreviewElapsedSeconds : Elapsed, 0, VictoryCelebrationModel.RainDurationSeconds);
        var medal = VictoryCelebrationModel.SampleMedal(t, still);
        dc.PushTransform(new ScaleTransform(ActualWidth / VictoryCelebrationModel.Width, ActualHeight / VictoryCelebrationModel.Height));
        // Round the top corners only, keeping every particle above the outcome title.
        dc.PushClip(new RectangleGeometry(new Rect(0, 0, VictoryCelebrationModel.Width, 196), 18d, 18d));
        dc.PushClip(new RectangleGeometry(new Rect(0, 0, VictoryCelebrationModel.Width, VictoryCelebrationModel.Height)));
        dc.PushOpacityMask(Mask);
        if (!still)
        {
            DrawRays(dc, t);
        }
        dc.PushOpacity(medal.Glow);
        dc.DrawEllipse(TrophyGlow, null, new Point(320, 86), 172, 98);
        dc.Pop();
        foreach (var particle in _model.Sample(t, still))
        {
            switch (particle.Shape)
            {
                case VictoryParticleShape.Dot:
                    dc.PushOpacity(particle.Opacity);
                    dc.DrawEllipse(MoteGlow, null, new Point(particle.X, particle.Y), particle.Radius, particle.Radius);
                    dc.Pop();
                    break;
                case VictoryParticleShape.Star:
                    DrawScatter(dc, particle);
                    break;
                case VictoryParticleShape.Paper:
                case VictoryParticleShape.Ribbon:
                    DrawPaper(dc, particle);
                    break;
            }
        }
        dc.Pop();
        DrawMedal(dc, image, medal);
        if (!still)
        {
            DrawHighlights(dc, t, medal);
        }
        dc.Pop();
        dc.Pop();
        dc.Pop();
    }

    private static void OnAnimationPropertyChanged(DependencyObject sender, DependencyPropertyChangedEventArgs args)
    {
        var layer = (VictoryCelebrationLayer)sender;
        if (args.Property == IsActiveProperty && layer.IsActive)
        {
            layer._startedAt = layer._clock.GetTimestamp();
        }
        layer.UpdateRenderingSubscription();
    }

    private void UpdateRenderingSubscription()
    {
        if (!IsLoaded || !IsVisible || !IsActive || !IsAnimationEnabled || HasPreviewTime ||
            SystemParameters.HighContrast || !SystemParameters.ClientAreaAnimation || Elapsed >= VictoryCelebrationModel.RainDurationSeconds)
        {
            DetachRendering();
        }
        else if (!_renderingSubscribed)
        {
            CompositionTarget.Rendering += CompositionTargetRendering;
            _renderingSubscribed = true;
        }
    }

    private void DetachRendering()
    {
        if (!_renderingSubscribed)
        {
            return;
        }
        CompositionTarget.Rendering -= CompositionTargetRendering;
        _renderingSubscribed = false;
    }

    private void CompositionTargetRendering(object? sender, EventArgs args)
    {
        if (Elapsed >= VictoryCelebrationModel.RainDurationSeconds || SystemParameters.HighContrast || !SystemParameters.ClientAreaAnimation)
        {
            DetachRendering();
        }
        InvalidateVisual();
    }

    private static void DrawRays(DrawingContext dc, double t)
    {
        for (var i = 0; i < 16; i++)
        {
            var ray = VictoryCelebrationModel.SampleRay(i, t);
            if (ray.Reach <= 0)
            {
                continue;
            }
            dc.PushOpacity(ray.Alpha);
            dc.PushTransform(TransformAt(320, 97, ray.Angle, ray.Reach, ray.Spread));
            dc.DrawGeometry(Rays, null, Beam);
            dc.Pop();
            dc.Pop();
        }
    }

    private static void DrawPaper(DrawingContext dc, in VictoryParticleFrame p)
    {
        dc.PushOpacity(p.Opacity);
        dc.PushTransform(TransformAt(p.X, p.Y, p.Rotation));
        if (p.Shape == VictoryParticleShape.Ribbon)
        {
            for (var j = 0; j < 8; j++)
            {
                var curl = Math.Sin(p.Curl + j * .8);
                dc.DrawRectangle(curl > 0 ? LightRibbon : DarkRibbon, null, new Rect(
                    curl * p.Radius * .42 - p.Width * .23, (j - 4) * p.Radius * .54, p.Width * .55, p.Radius * .6));
            }
        }
        else
        {
            dc.DrawRectangle(PaperBrushes[p.PaletteIndex], null, new Rect(-p.Width / 2, -p.Radius * .79, p.Width, p.Radius * 1.58));
        }
        dc.Pop();
        dc.Pop();
    }

    private static void DrawScatter(DrawingContext dc, in VictoryParticleFrame p)
    {
        if (p.TrailX != 0 || p.TrailY != 0)
        {
            var length = Math.Sqrt(p.TrailX * p.TrailX + p.TrailY * p.TrailY);
            dc.PushOpacity(p.TrailOpacity);
            dc.PushTransform(TransformAt(p.X, p.Y, Math.Atan2(p.TrailY, p.TrailX)));
            dc.DrawRectangle(Trail, null, new Rect(-length, -.425, length, .85));
            dc.Pop();
            dc.Pop();
        }
        DrawStar(dc, p.X, p.Y, p.Radius, p.Opacity, p.Rotation);
    }

    private static void DrawStar(DrawingContext dc, double x, double y, double radius, double opacity = 1, double angle = 0)
    {
        if (radius < .2 || opacity <= 0)
        {
            return;
        }
        dc.PushOpacity(opacity);
        dc.PushTransform(TransformAt(x, y, angle, radius, radius));
        dc.PushOpacity(.43);
        dc.DrawEllipse(StarGlow, null, new Point(0, 0), 3, 3);
        dc.Pop();
        dc.DrawGeometry(StarBrush, null, Star);
        dc.Pop();
        dc.Pop();
    }

    private static void DrawMedal(DrawingContext dc, ImageSource image, in VictoryMedalFrame m)
    {
        dc.PushTransform(new TranslateTransform(216.5, 19));
        dc.PushClip(new RectangleGeometry(MedalBounds));
        if (m.Reveal >= 1)
        {
            dc.DrawImage(image, MedalBounds);
        }
        else
        {
            dc.PushClip(new RectangleGeometry(new Rect(0, 144 - 153 * m.Reveal, 207, 150)));
            DrawLaurels(dc, image, m.Reveal, -1);
            DrawLaurels(dc, image, m.Reveal, 1);
            dc.Pop();
            dc.PushOpacity(m.Opacity);
            dc.PushTransform(new TranslateTransform(0, m.Jump));
            dc.PushClip(Cup);
            dc.DrawImage(image, MedalBounds);
            dc.Pop();
            dc.Pop();
            dc.Pop();
        }
        if (m.Shine is > 0 and < 1)
        {
            var x = -42 + m.Shine * 291;
            var clear = Color.FromArgb(0, 255, 253, 240);
            var sweep = new LinearGradientBrush(
                [new(clear, 0), new(Color.FromArgb(188, 255, 254, 222), .5), new(clear, 1)],
                new Point(x - 21, 50), new Point(x + 21, 65))
            { MappingMode = BrushMappingMode.Absolute };
            dc.PushOpacityMask(new ImageBrush(image));
            dc.DrawRectangle(sweep, null, MedalBounds);
            dc.Pop();
        }
        dc.Pop();
        dc.Pop();
    }

    private static void DrawLaurels(DrawingContext dc, ImageSource image, double reveal, int sign)
    {
        dc.PushTransform(new RotateTransform(-sign * (1 - reveal) * .18 * 180 / Math.PI, 103.5 + sign * 30, 120));
        dc.PushClip(sign < 0 ? LeftBranch : RightBranch);
        dc.DrawImage(image, MedalBounds);
        dc.Pop();
        dc.Pop();
    }

    private static void DrawHighlights(DrawingContext dc, double t, in VictoryMedalFrame m)
    {
        DrawStar(dc, 355, 31, m.FlareRadius);
        DrawStar(dc, 320 - m.LaurelX, m.LaurelY, m.LaurelRadius);
        DrawStar(dc, 320 + m.LaurelX, m.LaurelY, m.LaurelRadius);
        for (var i = 0; i < VictoryCelebrationModel.Highlights.Length; i++)
        {
            var (x, y) = VictoryCelebrationModel.Highlights[i];
            var pulse = Math.Max(0, 1 - Math.Abs(t - 2.5 - .72 * i) / .36);
            DrawStar(dc, x, y, 6 * pulse * pulse, .85);
        }
    }

    private static MatrixTransform TransformAt(double x, double y, double rotation, double sx = 1, double sy = 1)
    {
        var (sin, cos) = Math.SinCos(rotation);
        return Freeze(new MatrixTransform(cos * sx, sin * sx, -sin * sy, cos * sy, x, y));
    }

    private static Geometry MedalPart(string path)
    {
        var geometry = Geometry.Parse(path).Clone();
        geometry.Transform = new ScaleTransform(207d / 1536, 138d / 1024);
        return Freeze(geometry);
    }

    private static SolidColorBrush FrozenBrush(byte r, byte g, byte b) => Freeze(new SolidColorBrush(Color.FromRgb(r, g, b)));

    private static RadialGradientBrush Glow(byte r, byte g, byte b) => Freeze(new RadialGradientBrush
    {
        GradientStops = [new(Color.FromRgb(r, g, b), 0), new(Color.FromArgb(114, r, g, b), .33), new(Color.FromArgb(0, r, g, b), 1)],
    });

    private static T Freeze<T>(T value) where T : Freezable
    {
        value.Freeze();
        return value;
    }
}
