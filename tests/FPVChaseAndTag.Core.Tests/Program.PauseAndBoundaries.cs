using System.Numerics;
using FPVChaseAndTag.Core.Gameplay;
using FPVChaseAndTag.Core.Timing;
using FPVChaseAndTag.Telemetry;

partial class Program
{
    static void PausePreservesRecaptureProtection()
    {
        var (engine, clock) = CaptureTwoPlayers();
        engine.Pause();
        Submit(engine, clock, 5_000, (5, 0, 0), (-5, 0, 0));
        engine.Resume();
        Submit(engine, clock, 100, (-5, 0, 0), (5, 0, 0));
        Assert.Equal(1, engine.CaptureEventCount);
        Assert.Equal(TimeSpan.FromMilliseconds(200), engine.GetSnapshot().RunningElapsed);
        Assert.Equal(0, engine.Events.Count(item => item.Kind == GameEventKind.ProtectionRearmed));

        Submit(engine, clock, 1_900, (-5, 0, 0), (5, 0, 0));
        Assert.Equal(1, engine.Events.Count(item => item.Kind == GameEventKind.ProtectionRearmed));
        Submit(engine, clock, 100, (5, 0, 0), (-5, 0, 0));
        Assert.Equal(2, engine.CaptureEventCount);
    }

    static void PausedBoundaryInterruptsOnce()
    {
        var (engine, clock) = RunningEngine(2);
        Submit(engine, clock, 100, (0, 0, 0), (10, 0, 0));
        engine.Pause();
        for (var index = 0; index < 2; index++)
        {
            SubmitWithBoundaries(engine, clock, 100, [PositionBoundary.SpatialJump, PositionBoundary.None],
                (0, 0, 0), (0, 0, 0));
        }
        Assert.Throws<InvalidOperationException>(engine.Resume);
        Submit(engine, clock, 100, (0, 0, 0), (0, 0, 0));
        engine.Resume();
        Submit(engine, clock, 100, (0, 0, 0), (0, 0, 0));
        Assert.Equal(0, engine.CaptureEventCount);
        Assert.Equal(1, engine.PauseEventCount);
        Assert.Equal(1, Player(engine, Ids.B).InterruptedAttempts);
        Assert.Equal(TimeSpan.FromMilliseconds(100), Player(engine, Ids.B).CurrentEscape);
        Assert.Equal(TimeSpan.FromMilliseconds(200), Player(engine, Ids.B).TotalActiveEscape);
    }

    static void PausedMapMismatchInterruptsAll()
    {
        var (engine, clock) = RunningEngine(3);
        clock.AdvanceMilliseconds(100);
        engine.SubmitFrame([]);
        Assert.Equal(MatchPhase.Paused, engine.Phase);
        clock.AdvanceMilliseconds(100);
        engine.SubmitFrame([
            Position(Ids.A, Vector3.Zero),
            Position(Ids.B, Vector3.Zero, map: "Other"),
            Position(Ids.C, Vector3.Zero),
        ]);
        Assert.Equal(1, Player(engine, Ids.B).InterruptedAttempts);
        Assert.Equal(1, Player(engine, Ids.C).InterruptedAttempts);
        Assert.Equal(1, engine.PauseEventCount);
        Assert.Equal(TimeSpan.Zero, engine.GetSnapshot().RunningElapsed);
    }

    static void ManualPauseFreezesClocks()
    {
        var (engine, clock) = RunningEngine(2);
        Submit(engine, clock, 1_000, (-10, 0, 0), (10, 0, 0));
        engine.Pause();
        Submit(engine, clock, 5_000, (-10, 0, 0), (10, 0, 0));
        engine.Resume();
        Submit(engine, clock, 1_000, (-10, 0, 0), (10, 0, 0));
        Assert.Near(TimeSpan.FromSeconds(2), Player(engine, Ids.B).TotalActiveEscape, TimeSpan.FromTicks(1));
        Assert.Near(TimeSpan.FromSeconds(2), Player(engine, Ids.A).HunterTime, TimeSpan.FromTicks(1));
    }

    static void InvalidTelemetryPausesAndResumeClearsHistory()
    {
        var (engine, clock) = RunningEngine(2, initial: [(-10, 0, 0), (10, 0, 0)]);
        clock.AdvanceMilliseconds(100);
        engine.SubmitFrame([Position(Ids.A, new Vector3(10, 0, 0))]);
        Assert.Equal(MatchPhase.Paused, engine.Phase);
        Submit(engine, clock, 100, (10, 0, 0), (-10, 0, 0));
        engine.Resume();
        Submit(engine, clock, 100, (10, 0, 0), (-10, 0, 0));
        Assert.Equal(0, engine.Events.Count(gameEvent => gameEvent.Kind == GameEventKind.Capture));
    }

    static void SpatialJumpInterruptsEvader()
    {
        var (engine, clock) = RunningEngine(2);
        Submit(engine, clock, 1_000, (-10, 0, 0), (10, 0, 0));
        SubmitWithBoundaries(engine, clock, 100, [PositionBoundary.None, PositionBoundary.SpatialJump], (-10, 0, 0), (0, 0, 0));
        Assert.Equal(MatchPhase.Paused, engine.Phase);
        Assert.Equal(1, Player(engine, Ids.B).InterruptedAttempts);
        Assert.Equal(0, Player(engine, Ids.A).InterruptedAttempts);
        Assert.True(engine.Events.Any(gameEvent => gameEvent.Detail.Contains("B:SpatialJump", StringComparison.Ordinal)));
    }

    static void HunterSpatialJumpInterruptsEveryEvader()
    {
        var (engine, clock) = RunningEngine(3);
        Submit(engine, clock, 1_000, (-10, 0, 0), (10, 0, 0), (0, 20, 0));
        SubmitWithBoundaries(
            engine,
            clock,
            100,
            [PositionBoundary.SpatialJump, PositionBoundary.None, PositionBoundary.None],
            (0, 0, 0),
            (10, 0, 0),
            (0, 20, 0));
        Assert.Equal(1, Player(engine, Ids.B).InterruptedAttempts);
        Assert.Equal(1, Player(engine, Ids.C).InterruptedAttempts);
    }

    static void BoundaryRequiresFreshSeparation()
    {
        var (engine, clock) = RunningEngine(2, initial: [(-5, 0, 0), (5, 0, 0)]);
        SubmitWithBoundaries(
            engine,
            clock,
            100,
            [PositionBoundary.SpatialJump, PositionBoundary.None],
            (0, 0, 0),
            (0, 0, 0));
        Submit(engine, clock, 100, (0, 0, 0), (0, 0, 0));
        engine.Resume();

        Submit(engine, clock, 100, (0, 0, 0), (0, 0, 0));
        Assert.Equal(0, engine.Events.Count(gameEvent => gameEvent.Kind == GameEventKind.Capture));
        Submit(engine, clock, 100, (-5, 0, 0), (5, 0, 0));
        Submit(engine, clock, 100, (0, 0, 0), (0, 0, 0));
        Assert.Equal(1, engine.Events.Count(gameEvent => gameEvent.Kind == GameEventKind.Capture));
    }

    static void MapMismatchPausesMatch()
    {
        var (engine, clock) = RunningEngine(2);
        clock.AdvanceMilliseconds(100);
        engine.SubmitFrame([
            Position(Ids.A, new Vector3(-10, 0, 0), map: "MapA"),
            Position(Ids.B, new Vector3(10, 0, 0), map: "MapB"),
        ]);
        Assert.Equal(MatchPhase.Paused, engine.Phase);
        Assert.Equal(PauseReason.MapMismatch, engine.GetSnapshot().PauseReason);
    }

    static void GapBoundaryFreezesAndInterrupts()
    {
        var (engine, clock) = RunningEngine(2);
        Submit(engine, clock, 1_000, (-10, 0, 0), (10, 0, 0));
        var scored = Player(engine, Ids.B).TotalActiveEscape;
        SubmitWithBoundaries(engine, clock, 5_000, [PositionBoundary.None, PositionBoundary.Gap], (-10, 0, 0), (10, 0, 0));
        Assert.Equal(MatchPhase.Paused, engine.Phase);
        Assert.Equal(scored, Player(engine, Ids.B).TotalActiveEscape);
        Assert.Equal(1, Player(engine, Ids.B).InterruptedAttempts);
    }

    static void TimeLimitFinishesExactly()
    {
        var rules = TestRules() with { MatchDuration = TimeSpan.FromSeconds(2) };
        var (engine, clock) = RunningEngine(2, rules: rules);
        Submit(engine, clock, 3_000, (-10, 0, 0), (10, 0, 0));
        var snapshot = engine.GetSnapshot();
        Assert.Equal(MatchPhase.Finished, snapshot.Phase);
        Assert.Equal(MatchFinishReason.TimeLimit, snapshot.FinishReason);
        Assert.Equal(TimeSpan.FromSeconds(2), snapshot.RunningElapsed);
        var evader = PlayerFromSnapshot(snapshot, Ids.B);
        Assert.Equal(TimeSpan.FromSeconds(2), evader.BestValidEscape);
        Assert.Equal(TimeSpan.FromSeconds(2), evader.TotalActiveEscape);
        Assert.True(evader.ActiveAttemptAtFinish);
        Assert.False(evader.HasActiveAttempt);
        Assert.Equal(Ids.B, snapshot.Ranking[0].PlayerId);
    }

}
