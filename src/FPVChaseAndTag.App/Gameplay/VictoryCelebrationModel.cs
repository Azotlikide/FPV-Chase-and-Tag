namespace FPVChaseAndTag.App.Gameplay;

internal enum VictoryParticleLayer
{
    Far,
    Main,
    Near,
    Sparkle,
}

internal enum VictoryParticleShape
{
    Dot,
    Paper,
    Ribbon,
    Star,
}

internal readonly record struct VictoryParticleFrame(
    VictoryParticleLayer Layer,
    VictoryParticleShape Shape,
    double X,
    double Y,
    double Radius,
    double Opacity,
    double Rotation = 0,
    double Width = 0,
    double Curl = 0,
    int PaletteIndex = 0,
    double TrailX = 0,
    double TrailY = 0,
    double TrailOpacity = 0);

internal readonly record struct VictoryMedalFrame(
    double Jump, double Opacity, double Reveal, double Shine, double Glow,
    double FlareRadius, double LaurelX, double LaurelY, double LaurelRadius);

/// <summary>Sample the result header in its own 640 by 158 DIP coordinate space.</summary>
internal sealed class VictoryCelebrationModel
{
    // 67 rising motes, 12 extra flashes, 160 pieces of paper and three rings of 17 lights.
    internal const int ParticleCapacity = 290;
    internal const double BurstDurationSeconds = 2d;
    internal const double RainDurationSeconds = 8d;
    internal const double Width = 640d;
    internal const double Height = 158d;

    private static readonly (double X, double Y)[] LaurelStem =
        [(30, 119), (48, 107), (64, 93), (73, 77), (78, 55), (77, 40), (72, 26)];

    internal static readonly (double X, double Y)[] Highlights =
        [(255, 105), (386, 99), (308, 38), (275, 79), (355, 114), (403, 66), (336, 139)];

    // Stable positions independent of monitor refresh rate and the number of skipped frames.
    private static readonly double[] Noise = Enumerable.Range(0, 2365)
        .Select(i => Fraction(Math.Sin((i + 417.123) * 77.8912) * 14212.567)).ToArray();

    private readonly VictoryParticleFrame[] _particles = new VictoryParticleFrame[ParticleCapacity];
    private int _count;

    internal static VictoryMedalFrame SampleMedal(double seconds, bool reduceMotion)
    {
        if (reduceMotion || !double.IsFinite(seconds) || seconds < 0)
        {
            return new(0, 1, 1, 0, .16, 0, 0, 0, 0);
        }

        var t = Math.Min(seconds, RainDurationSeconds);
        var launch = Math.Min(1, t / .55);
        var jump = 93 * Math.Pow(1 - launch, 3) - 6 * Math.Pow(Math.Sin(launch * Math.PI), 2);
        var glow = .18 + .44 * Math.Exp(-Math.Pow((t - .38) * 5.1, 2)) + .04 * Math.Sin(t * 2);
        var flare = 11 * Math.Exp(-Math.Pow((t - 1.01) * 8, 2));
        var step = Smooth((t - .345) / .47) * (LaurelStem.Length - 1);
        var index = Math.Min(LaurelStem.Length - 2, (int)step);
        var a = LaurelStem[index];
        var b = LaurelStem[index + 1];
        return new(
            jump, Smooth(t / .18), Smooth((t - .24) / .6), Math.Clamp((t - .59) / .83, 0, 1), glow, flare,
            a.X + (b.X - a.X) * (step - index), 19 + a.Y + (b.Y - a.Y) * (step - index),
            9 * Smooth((t - .28) / .12) * Smooth((1.08 - t) / .29));
    }

    internal static (double Reach, double Spread, double Angle, double Alpha) SampleRay(int i, double seconds)
    {
        var t = seconds + .37;
        var reveal = Smooth((t - .64) / .76);
        return ((110 + Noise[i] * 160) * reveal, 5 + Noise[i + 11] * 13,
            i * Math.Tau / 16 + Math.Sin(t * .51) * .21,
            (.34 + .41 * Math.Pow(Math.Sin(i * .33 + t * .78), 2)) * reveal);
    }

    // A sample is consumed synchronously by the renderer before the next sample reuses its storage.
    internal ReadOnlySpan<VictoryParticleFrame> Sample(double seconds, bool reduceMotion)
    {
        _count = 0;
        if (!reduceMotion && double.IsFinite(seconds) && seconds >= 0)
        {
            var t = Math.Min(seconds, RainDurationSeconds);
            AddMotes(t);
            AddShower(t);
            AddScatter(t);
        }
        return _particles.AsSpan(0, _count);
    }

    private void AddMotes(double t)
    {
        for (var i = 0; i < 67; i++)
        {
            var v = Fraction(Noise[i] + t * (.065 + .13 * Noise[i + 55]));
            var x = 23 + 594 * Noise[i + 177] + 8 * Math.Sin(t * 1.8 + i);
            var y = 165 - 167 * v;
            var alpha = (.15 + .72 * Noise[i + 130]) * Math.Pow(Math.Sin(v * Math.PI), 2);
            _particles[_count++] = new(VictoryParticleLayer.Far, VictoryParticleShape.Dot, x, y,
                2 * (.7 + Noise[88 + i] * 1.6), alpha);
            if (i % 6 == 0)
            {
                _particles[_count++] = new(VictoryParticleLayer.Sparkle, VictoryParticleShape.Star, x, y,
                    (1 + Math.Sin(2.67 * t + i)) * 2.7, alpha);
            }
        }
    }

    private void AddShower(double t)
    {
        for (var i = 0; i < 160; i++)
        {
            var side = i % 2 == 0 ? -1 : 1;
            var late = i >= 112;
            var delay = late ? BurstDurationSeconds + Noise[600 + i] * 4.8 : .16 + .26 * Noise[i];
            var age = t - delay;
            if (age < 0 || age > 4)
            {
                continue;
            }

            // The paired launchers use linear drag. Late paper falls in from above.
            var flight = (1 - Math.Exp(-1.13 * age)) / 1.13;
            var vx = late ? Noise[i + 111] * 40 : 113 + Noise[211 + i] * 303;
            var vy = late ? 60 : 151 + 174 * Noise[56 + i];
            var x = 320 + side * ((late ? 95 + 204 * Noise[i + 441] : 54) + vx * flight)
                + 12 * Math.Sin(5.1 * age + i);
            var y = late ? -6 + age * vy + 21 * age * age : 143 - (vy + 172) * flight + 172 * age;
            if (y is < -16 or > 171 || x is < -18 or > 658)
            {
                continue;
            }

            var radius = (late ? 3 : 4 + Noise[i + 27] * 3.6) / (1 + (Noise[i + 41] - .5) * .7);
            var alpha = Smooth(age / .1) * Smooth((165 - y) / 32) * (late ? .65 : .9);
            if (i % 11 == 0)
            {
                _particles[_count++] = new(VictoryParticleLayer.Sparkle, VictoryParticleShape.Star,
                    x, y, radius * .79, alpha);
                continue;
            }

            var rotation = Noise[i + 121] * Math.Tau + (Noise[i + 862] - .5) * 9 * age;
            var face = Math.Cos(age * (4 + Noise[i + 18] * 6) + i);
            var shape = i % 8 < 2 ? VictoryParticleShape.Ribbon : VictoryParticleShape.Paper;
            _particles[_count++] = new(VictoryParticleLayer.Main, shape, x, y, radius, alpha, rotation,
                radius * (.08 + .9 * Math.Abs(face)), i + age * 6, face < 0 ? 5 : i % 5);
        }
    }

    private void AddScatter(double t)
    {
        for (var i = 0; i < 51; i++)
        {
            var ring = i / 17;
            var start = (ring switch { 0 => .31, 1 => .78, _ => 1.34 }) + .21 * Noise[i + 2122];
            var p = (t - start) / (1.12 + Noise[i + 2314] * .76);
            if (p <= 0 || p >= 1)
            {
                continue;
            }

            var angle = (i % 17 + .23 * ring + .24 * Noise[i + 198]) * Math.Tau / 17 + .085 * Math.Sin(p * 4 + i);
            var f = 1 - Math.Pow(1 - p, 2.4);
            var length = .68 + .34 * Noise[i + 1200];
            var x = 320 + (27 + (233 + ring * 28) * f * length) * Math.Cos(angle);
            var y = 81 + (13 + 70 * f * length) * Math.Sin(angle) + 5 * p * p;
            var flicker = .66 + .34 * Math.Cos(12 * p + i);
            var alpha = Smooth(p / .15) * Smooth((1 - p) / .48);
            var radius = (2.1 + 3.8 * Noise[i + 909]) * (.48 + .67 * flicker) * alpha;
            var trail = Math.Max(0, 1 - p / .72) * (7 + 26 * length);
            _particles[_count++] = new(VictoryParticleLayer.Near, VictoryParticleShape.Star, x, y,
                radius, alpha * (.5 + .47 * flicker), .35 * Math.Sin(p * 6 + i),
                TrailX: trail * Math.Cos(angle), TrailY: .35 * trail * Math.Sin(angle), TrailOpacity: .78 * alpha);
        }
    }

    private static double Smooth(double x)
    {
        var v = Math.Clamp(x, 0, 1);
        return v * v * (3 - 2 * v);
    }

    private static double Fraction(double value) => value - Math.Floor(value);
}
