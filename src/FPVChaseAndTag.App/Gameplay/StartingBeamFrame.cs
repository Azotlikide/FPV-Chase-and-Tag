namespace FPVChaseAndTag.App.Gameplay;

/// <summary>A visual sample on the local start timeline. Only the match may release the lights.</summary>
internal readonly record struct StartingBeamFrame(double Milliseconds)
{
    private const int Release = 3000;
    private const int Blackout = Release - 350;
    internal static readonly TimeSpan GoDuration = TimeSpan.FromMilliseconds(800);

    // Never infer GO from a depleted countdown snapshot. A late running update holds the beam dark.
    public static StartingBeamFrame Countdown(TimeSpan remaining) =>
        new(Math.Clamp(Release - remaining.TotalMilliseconds, 0, Blackout));

    public static StartingBeamFrame? Running(TimeSpan age) =>
        age >= TimeSpan.Zero && age < GoDuration ? new(Release + age.TotalMilliseconds) : null;

    public bool Go => Milliseconds >= Release;
    public bool Dark => Milliseconds is >= Blackout and < Release;
    public int Beat => (int)(Milliseconds / 1000);
    public double Age => Milliseconds - 1000 * Beat;
    public int LitCount => Go ? 3 : Dark ? 0 : 3 - Beat;
    public double Exit => Go ? Smooth((Age - 640) / 160) : 0;

    public StartingBeamFrame WithoutMotion() =>
        new(Go ? 3300 : Dark ? Blackout : Beat * 1000 + 450);

    public (double Scale, double Shift, double Opacity) Caption()
    {
        var arrival = 1 - Smooth(Age / 133);
        if (Go)
        {
            return (1 - 0.19 * arrival + 0.092 * Pulse(Age - 128, 76), 2 * arrival, 1);
        }

        var left = Math.Min(Blackout, (Beat + 1) * 1000) - Milliseconds;
        var depart = Smooth((105 - left) / 105);
        return (
            1 - 0.08 * arrival - 0.075 * depart + 0.062 * Pulse(Age - 108, 60),
            4 * (arrival - depart),
            (1 - depart) * (Beat == 0 ? 1 : Smooth(Age / 74)));
    }

    public (double Power, double Flash, double Remaining) Lamp(int index)
    {
        var remaining = (index == 0 ? Blackout : 3000 - index * 1000) - Milliseconds;
        if (Go)
        {
            return (0.89 + 0.11 * Smooth(Age / 55), Pulse(Age - 85, 106), remaining);
        }

        var power = Smooth(remaining / 115) * (0.78 + 0.22 * Smooth((Milliseconds - index * 18) / 90));
        var flash = Pulse(Age - 80 - index * 22, 145) * (Beat == 0 ? 1 : Smooth(Age / 76));
        return (power, flash, remaining);
    }

    internal static double Smooth(double x)
    {
        var t = Math.Clamp(x, 0, 1);
        return t * t * (3 - 2 * t);
    }

    internal static double Pulse(double age, double width)
    {
        var t = age / width;
        return Math.Exp(-t * t);
    }
}
