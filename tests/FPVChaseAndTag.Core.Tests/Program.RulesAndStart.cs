using System.Numerics;
using FPVChaseAndTag.Core.Gameplay;
using FPVChaseAndTag.Core.Timing;
using FPVChaseAndTag.Telemetry;

partial class Program
{
    static Func<Task> Run(Action action) => () =>
    {
        action();
        return Task.CompletedTask;
    };

    static void DefaultRulesMatchSpecification()
    {
        var rules = new ChaseAndTagRules();
        Assert.Equal(1.5f, rules.CaptureRadiusMeters);
        Assert.Equal(ChaseAndTagGameMode.Classic, rules.GameMode);
        Assert.False(rules.EasyHunterEnabled);
        Assert.Equal(1.5f, rules.EasyHunterMaximumRadiusMeters);
        Assert.Equal(TimeSpan.FromSeconds(30), rules.EasyHunterRampDuration);
        Assert.False(rules.ScoreGapEasyHunterEnabled);
        Assert.Equal(4f, rules.ScoreGapEasyHunterMaximumRadiusMeters);
        Assert.Equal(TimeSpan.FromSeconds(120), rules.ScoreGapEasyHunterFullAssistGap);
        Assert.Equal(0, rules.PlayerCaptureRadii.Count);
        Assert.Equal(TimeSpan.FromSeconds(2), rules.RecaptureProtection);
        Assert.Equal(2f, rules.RearmDistanceMeters);
        Assert.Equal(TimeSpan.FromSeconds(5), rules.InitialCountdown);
        Assert.Equal(TimeSpan.FromMinutes(5), rules.MatchDuration);
        Assert.Equal(1, rules.InfectionRotationCount);
        Assert.Equal(8, rules.MaximumPlayers);
        rules.Validate();
    }

    static void RulesRejectUnsafeValues()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new ChaseAndTagRules { CaptureRadiusMeters = 0 }.Validate());
        Assert.Throws<ArgumentOutOfRangeException>(() => new ChaseAndTagRules { RearmDistanceMeters = 1 }.Validate());
        Assert.Throws<ArgumentOutOfRangeException>(() => new ChaseAndTagRules { MaximumPlayers = 9 }.Validate());
        Assert.Throws<ArgumentOutOfRangeException>(() => new ChaseAndTagRules { MatchDuration = TimeSpan.Zero }.Validate());
        Assert.Throws<ArgumentOutOfRangeException>(() => new ChaseAndTagRules { InfectionRotationCount = 0 }.Validate());
        Assert.Throws<ArgumentOutOfRangeException>(() => new ChaseAndTagRules { InfectionRotationCount = 4 }.Validate());
        Assert.Throws<ArgumentException>(() => new ChaseAndTagRules
        {
            GameMode = ChaseAndTagGameMode.Infection,
            MatchDuration = null,
        }.Validate());
        Assert.Throws<ArgumentOutOfRangeException>(() => new ChaseAndTagRules
        {
            EasyHunterEnabled = true,
            EasyHunterMaximumRadiusMeters = 1f,
        }.Validate());
        Assert.Throws<ArgumentOutOfRangeException>(() => new ChaseAndTagRules
        {
            ScoreGapEasyHunterMaximumRadiusMeters = float.NaN,
        }.Validate());
        Assert.Throws<ArgumentOutOfRangeException>(() => new ChaseAndTagRules
        {
            ScoreGapEasyHunterFullAssistGap = TimeSpan.Zero,
        }.Validate());
        Assert.Throws<ArgumentOutOfRangeException>(() => new ChaseAndTagRules
        {
            ScoreGapEasyHunterEnabled = true,
            ScoreGapEasyHunterMaximumRadiusMeters = 1f,
        }.Validate());
        Assert.Throws<ArgumentOutOfRangeException>(() => new ChaseAndTagRules
        {
            PlayerCaptureRadii = [
                new PlayerCaptureRadius(Ids.A, 1f),
                new PlayerCaptureRadius(Ids.A, 2f),
            ],
        }.Validate());
    }

    static void StartRequiresTwoReadyPlayers()
    {
        var clock = new ManualClock();
        var engine = NewEngine(clock);
        engine.AddPlayer(Ids.A, "Alpha");
        engine.SetReady(Ids.A, true);
        Assert.Throws<InvalidOperationException>(() => engine.Start(Ids.A));
    }

    static void StartRequiresValidTelemetry()
    {
        var (engine, _) = PreparedEngine(2, countdown: TimeSpan.Zero, submitInitialFrame: false);
        Assert.Throws<InvalidOperationException>(() => engine.Start(Ids.A));
    }

    static void ReadyPhaseExposesSettings()
    {
        var rules = TestRules() with { CaptureRadiusMeters = 1.5f };
        var (engine, _) = PreparedEngine(2, rules: rules);
        var snapshot = engine.GetSnapshot();
        Assert.Equal(MatchPhase.Ready, snapshot.Phase);
        Assert.Equal(1.5f, snapshot.Rules.CaptureRadiusMeters);
        Assert.Equal(TimeSpan.FromSeconds(2), snapshot.Rules.RecaptureProtection);
    }

    static void CountdownExcludesScore()
    {
        var (engine, clock) = RunningEngine(2, countdown: TimeSpan.FromSeconds(1));
        Assert.Equal(MatchPhase.Countdown, engine.Phase);
        Submit(engine, clock, 500, (-10, 0, 0), (10, 0, 0));
        Assert.Equal(TimeSpan.Zero, Player(engine, Ids.B).TotalActiveEscape);
        Submit(engine, clock, 600, (-10, 0, 0), (10, 0, 0));
        Assert.Equal(MatchPhase.Running, engine.Phase);
        Assert.Near(TimeSpan.FromMilliseconds(100), Player(engine, Ids.B).TotalActiveEscape, TimeSpan.FromTicks(1));
    }

}
