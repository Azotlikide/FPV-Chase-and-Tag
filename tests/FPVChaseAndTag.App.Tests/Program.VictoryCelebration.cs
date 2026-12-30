using FPVChaseAndTag.App.Gameplay;

partial class Program
{
    static void VictoryCelebrationStaysDeterministic()
    {
        var model = new VictoryCelebrationModel();
        var repeat = new VictoryCelebrationModel();
        var start = VictoryCelebrationModel.SampleMedal(0, false);
        Equal(93d, start.Jump);
        Equal(0d, start.Opacity);
        Equal(0d, start.Reveal);
        Equal(0d, start.LaurelRadius);
        var rising = VictoryCelebrationModel.SampleMedal(.18, false);
        Equal(1d, rising.Opacity);
        Equal(true, rising.Jump is > 0 and < 93);
        Equal(0d, rising.Reveal);
        var unfurl = VictoryCelebrationModel.SampleMedal(.54, false);
        Equal(true, Math.Abs(unfurl.Reveal - .5) < 1e-9);
        Equal(9d, unfurl.LaurelRadius);
        var peak = VictoryCelebrationModel.SampleMedal(.81, false);
        Equal(true, peak.LaurelY < unfurl.LaurelY);
        Equal(true, peak.Shine is > 0 and < 1);
        var glint = VictoryCelebrationModel.SampleMedal(1.01, false);
        Equal(true, Math.Abs(glint.Jump) < 1e-9);
        Equal(1d, glint.Reveal);
        Equal(11d, glint.FlareRadius);
        Equal(0d, VictoryCelebrationModel.SampleMedal(1.2, false).LaurelRadius);
        Equal(1d, VictoryCelebrationModel.SampleMedal(1.5, false).Shine);

        var opening = model.Sample(.15, false).ToArray();
        Equal(false, opening.Any(p => p.Layer is VictoryParticleLayer.Main or VictoryParticleLayer.Near));
        var burst = model.Sample(1.2, false).ToArray();
        var rain = model.Sample(5, false).ToArray();
        Equal(true, burst.SequenceEqual(repeat.Sample(1.2, false).ToArray()));
        Equal(false, burst.SequenceEqual(model.Sample(1.25, false).ToArray()));
        Equal(true, burst.Length > rain.Length);
        Equal(true, burst.Any(p => p.Shape == VictoryParticleShape.Ribbon));
        Equal(true, burst.Any(p => p.Shape == VictoryParticleShape.Paper && p.X < 200));
        Equal(true, burst.Any(p => p.Shape == VictoryParticleShape.Paper && p.X > 440));
        Equal(true, rain.Any(p => p.Layer == VictoryParticleLayer.Main));
        Equal(false, rain.Any(p => p.Layer == VictoryParticleLayer.Near));
        Equal(true, burst.Any(p => p.Layer == VictoryParticleLayer.Sparkle));
        Equal(17, model.Sample(.77, false).ToArray().Count(p => p.Layer == VictoryParticleLayer.Near));
        Equal(34, burst.Count(p => p.Layer == VictoryParticleLayer.Near));
        Equal(true, burst.Any(p => p.TrailX < 0));
        Equal(true, burst.Any(p => p.TrailX > 0));
        Equal(true, burst.Any(p => p.TrailY < 0));
        Equal(true, burst.Any(p => p.TrailY > 0));

        // Compare every frame of the eight-second sequence, including samples after nonsequential seeks.
        for (var frame = 0; frame <= 480; frame++)
        {
            var seconds = frame / 60d;
            var particles = model.Sample(seconds, false);
            Equal(true, particles.SequenceEqual(repeat.Sample(seconds, false)));
            Equal(true, particles.Length <= VictoryCelebrationModel.ParticleCapacity);
            foreach (var p in particles)
            {
                Equal(true, p.X is >= -30 and <= VictoryCelebrationModel.Width + 30);
                Equal(true, p.Y is >= -16 and <= VictoryCelebrationModel.Height + 16);
                Equal(true, double.IsFinite(p.Rotation) && double.IsFinite(p.Curl));
                Equal(true, double.IsFinite(p.TrailX) && double.IsFinite(p.TrailY));
                Equal(true, p.Opacity is >= 0 and <= 1 && p.TrailOpacity is >= 0 and <= 1);
                Equal(true, p.PaletteIndex is >= 0 and < 6);
                Equal(true, p.Radius is >= 0 and < 12);
                if (p.Layer == VictoryParticleLayer.Main)
                {
                    Equal(true, p.Width > 0 && p.Width <= p.Radius);
                }
            }
        }

        var end = model.Sample(8, false).ToArray();
        Equal(true, end.SequenceEqual(model.Sample(30, false).ToArray()));
        Equal(VictoryCelebrationModel.SampleMedal(8, false), VictoryCelebrationModel.SampleMedal(30, false));
        Equal(0, model.Sample(1.2, true).Length);
        var still = VictoryCelebrationModel.SampleMedal(0, true);
        Equal(still, VictoryCelebrationModel.SampleMedal(30, true));
        Equal(1d, still.Reveal);
        Equal(1d, still.Opacity);
        Equal(0d, still.Jump);
        Equal(0d, still.Shine);
        Equal(0d, still.LaurelRadius);
        foreach (var invalid in new[] { double.NaN, double.PositiveInfinity, double.NegativeInfinity, -.01 })
        {
            Equal(0, model.Sample(invalid, false).Length);
            Equal(still, VictoryCelebrationModel.SampleMedal(invalid, false));
        }
    }
}
