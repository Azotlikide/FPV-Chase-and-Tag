using FPVChaseAndTag.App.Gameplay;
using FPVChaseAndTag.App.ViewModels;
using FPVChaseAndTag.Core.Gameplay;
using FPVChaseAndTag.Integration;

partial class Program
{
    static void StartingBeamTracksAuthoritativeClock()
    {
        var clock = new AppManualClock();
        using var model = new OverlayViewModel(clock, enableTimer: false, TestLocalize);
        Equal(true, model.TryArmStartPresentation(new PrivateMatchStartPresentation(
            TimeSpan.FromMilliseconds(300).Ticks, TimeSpan.FromMilliseconds(3300).Ticks)));
        Equal(true, model.SampleStartingBeam() is null);
        clock.Advance(TimeSpan.FromMilliseconds(300));

        // No dispatcher updates between samples. The projected deadline drives every frame.
        var darkSamples = 0;
        for (var ms = 0; ms < 3800; ms++)
        {
            var frame = model.SampleStartingBeam() ?? throw new InvalidOperationException("Missing starting beam.");
            var expected = ms switch { < 1000 => 3, < 2000 => 2, < 2650 => 1, < 3000 => 0, _ => 3 };
            Equal(expected, frame.LitCount);
            Equal(ms is >= 2650 and < 3000, frame.Dark);
            Equal(ms >= 3000, frame.Go);
            Equal(expected, frame.WithoutMotion().LitCount);
            Equal(frame.Go, frame.WithoutMotion().Go);
            Equal(0d, frame.WithoutMotion().Exit);
            Equal(ms > 3640, frame.Exit > 0);
            for (var index = 0; index < 3; index++)
            {
                var lamp = frame.Lamp(index);
                Equal(index < expected, lamp.Power > 0);
                Equal(true, lamp.Power is >= 0 and <= 1 && lamp.Flash is >= 0 and <= 1);
            }
            if (frame.Dark)
            {
                darkSamples++;
            }
            clock.Advance(TimeSpan.FromMilliseconds(1));
        }
        Equal(350, darkSamples);
        Equal(true, model.SampleStartingBeam() is null);
        model.AdvanceTimedStatesForTest();
        Equal(false, model.IsCountdownVisible);

        var countdown = FinishedState(TimeSpan.Zero, TimeSpan.Zero) with
        {
            Phase = MatchPhase.Countdown,
            CountdownRemaining = TimeSpan.FromMilliseconds(400),
        };
        model.Apply(countdown, isHost: true);
        Equal(true, model.SampleStartingBeam() is { Dark: false, LitCount: 1 });
        clock.Advance(TimeSpan.FromMilliseconds(50));
        Equal(true, model.SampleStartingBeam() is { Dark: true, LitCount: 0 });
        clock.Advance(TimeSpan.FromSeconds(3));
        Equal(true, model.SampleStartingBeam() is { Dark: true, Go: false });
        model.Apply(countdown with { Phase = MatchPhase.Running }, isHost: true);
        Equal(true, model.SampleStartingBeam() is { Go: true, LitCount: 3 });
        model.CancelStartPresentation();
        Equal(true, model.SampleStartingBeam() is null);

        var fadingLamp = StartingBeamFrame.Countdown(TimeSpan.FromMilliseconds(410));
        Equal(true, fadingLamp.Lamp(0).Power is > 0 and < 1);
        Equal(true, StartingBeamFrame.Running(TimeSpan.FromMilliseconds(720)) is { Exit: 0.5 });
    }
}
