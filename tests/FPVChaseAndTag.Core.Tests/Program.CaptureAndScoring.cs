using System.Numerics;
using FPVChaseAndTag.Core.Gameplay;
using FPVChaseAndTag.Core.Timing;
using FPVChaseAndTag.Telemetry;

partial class Program
{
    static void ConfiguredRadiusCapturesAtBoundary()
    {
        var rules = TestRules() with { CaptureRadiusMeters = 1.5f };
        var (engine, clock) = RunningEngine(2, rules: rules, initial: [(0, 0, 0), (3, 0, 0)]);
        Submit(engine, clock, 100, (0, 0, 0), (1.5f, 0, 0));
        Assert.Equal(Ids.B, engine.GetSnapshot().Hunter);
        Assert.Equal(1, engine.Events.Count(gameEvent => gameEvent.Kind == GameEventKind.Capture));
    }

    static void OutsideRadiusDoesNotCapture()
    {
        var rules = TestRules() with { CaptureRadiusMeters = 1.5f };
        var (engine, clock) = RunningEngine(2, rules: rules, initial: [(0, 0, 0), (3, 0, 0)]);
        Submit(engine, clock, 100, (0, 0, 0), (1.51f, 0, 0));
        Assert.Equal(Ids.A, engine.GetSnapshot().Hunter);
        Assert.Equal(0, engine.Events.Count(gameEvent => gameEvent.Kind == GameEventKind.Capture));
    }

    static void HighSpeedCrossingCaptures()
    {
        var (engine, clock) = RunningEngine(2, initial: [(-5, 0, 0), (5, 0, 0)]);
        Submit(engine, clock, 100, (5, 0, 0), (-5, 0, 0));
        Assert.Equal(Ids.B, engine.GetSnapshot().Hunter);
        Assert.Equal(1, engine.Events.Count(gameEvent => gameEvent.Kind == GameEventKind.Capture));
    }

    static void CoincidentStartRequiresSeparation()
    {
        var (engine, clock) = RunningEngine(2, initial: [(0, 0, 0), (0, 0, 0)]);
        Submit(engine, clock, 100, (0, 0, 0), (0, 0, 0));
        Assert.Equal(0, engine.Events.Count(gameEvent => gameEvent.Kind == GameEventKind.Capture));

        Submit(engine, clock, 100, (-5, 0, 0), (5, 0, 0));
        Assert.Equal(0, engine.Events.Count(gameEvent => gameEvent.Kind == GameEventKind.Capture));

        Submit(engine, clock, 100, (0, 0, 0), (0, 0, 0));
        Assert.Equal(1, engine.Events.Count(gameEvent => gameEvent.Kind == GameEventKind.Capture));
    }

    static void DifferentTimesDoNotCapture()
    {
        var first = new MotionSegment(0, 100, new Vector3(-1, 0, 0), new Vector3(1, 0, 0));
        var second = new MotionSegment(50, 150, new Vector3(0, -1, 0), new Vector3(0, 1, 0));
        Assert.False(SynchronizedCaptureDetector.TryDetect(first, second, 0.1f, out _));
    }

    static void AsynchronousSegmentsUseCommonInterval()
    {
        var first = new MotionSegment(0, 100, new Vector3(-2, 0, 0), new Vector3(2, 0, 0));
        var second = new MotionSegment(20, 120, new Vector3(0, 1, 0), new Vector3(0, -1, 0));
        Assert.True(SynchronizedCaptureDetector.TryDetect(first, second, 1f, out var detection));
        Assert.True(detection.ClosestTimestamp is >= 20 and <= 100);
    }

    static void CaptureDetectionIsCommutativeUnderUncertainty()
    {
        var first = new MotionSegment(0, 100_000, Vector3.Zero, Vector3.Zero, 5_000);
        var second = new MotionSegment(
            0,
            100_000,
            new Vector3(0.25f, 0, 0),
            new Vector3(0.25f, 0, 0),
            7_000);

        Assert.True(SynchronizedCaptureDetector.TryDetect(first, second, 0.5f, out var forward));
        Assert.True(SynchronizedCaptureDetector.TryDetect(second, first, 0.5f, out var reverse));
        Assert.Equal(forward.ClosestTimestamp, reverse.ClosestTimestamp);
        Assert.Near(forward.DistanceMeters, reverse.DistanceMeters, 0.0001f);
    }

    static void AmbiguousClockAlignmentRejectsCapture()
    {
        var host = new MotionSegment(0, 100_000, new Vector3(-5, 0, 0), new Vector3(5, 0, 0));
        var client = new MotionSegment(
            0,
            100_000,
            new Vector3(5, 0, 0),
            new Vector3(-5, 0, 0),
            70_000);

        Assert.False(SynchronizedCaptureDetector.TryDetect(host, client, 1.5f, out _));
        Assert.False(SynchronizedCaptureDetector.TryDetect(client, host, 1.5f, out _));
        Assert.Equal(
            CaptureDetectionOutcome.TimingAmbiguous,
            SynchronizedCaptureDetector.Evaluate(host, client, 1.5f, out _));
    }

    static void CaptureDetectorDistinguishesMarginOutcomes()
    {
        var first = new MotionSegment(
            0,
            100_000,
            Vector3.Zero,
            new Vector3(1, 0, 0),
            10_000);

        static MotionSegment ParallelAt(float distance) => new(
            0,
            100_000,
            new Vector3(0, distance, 0),
            new Vector3(1, distance, 0));

        Assert.Equal(
            CaptureDetectionOutcome.Captured,
            SynchronizedCaptureDetector.Evaluate(first, ParallelAt(1.25f), 1.5f, out _));
        Assert.Equal(
            CaptureDetectionOutcome.TimingAmbiguous,
            SynchronizedCaptureDetector.Evaluate(first, ParallelAt(1.45f), 1.5f, out _));
        Assert.Equal(
            CaptureDetectionOutcome.OutsideRadius,
            SynchronizedCaptureDetector.Evaluate(first, ParallelAt(1.75f), 1.5f, out _));
    }

    static void CaptureDetectorRejectsUnsafeTimingWindows()
    {
        var safe = new MotionSegment(0, 100, Vector3.Zero, new Vector3(1, 0, 0), 49);
        var exhausted = safe with { TimingUncertaintyMicroseconds = 50 };
        var remote = new MotionSegment(0, 100, new Vector3(10, 0, 0), new Vector3(11, 0, 0));

        Assert.Equal(
            CaptureDetectionOutcome.OutsideRadius,
            SynchronizedCaptureDetector.Evaluate(safe, remote, 1.5f, out _));
        Assert.Equal(
            CaptureDetectionOutcome.OutsideRadius,
            SynchronizedCaptureDetector.Evaluate(exhausted, remote, 1.5f, out _));
        var nearby = new MotionSegment(0, 100, new Vector3(1, 0, 0), new Vector3(2, 0, 0));
        Assert.Equal(
            CaptureDetectionOutcome.Captured,
            SynchronizedCaptureDetector.Evaluate(exhausted, nearby, 1.5f, out var nearbyDetection));
        Assert.True(nearbyDetection.DistanceMeters <= 1.5f);

        var overflowing = safe with { TimingUncertaintyMicroseconds = long.MaxValue };
        var oneMicrosecond = remote with { TimingUncertaintyMicroseconds = 1 };
        Assert.Equal(
            CaptureDetectionOutcome.TimingAmbiguous,
            SynchronizedCaptureDetector.Evaluate(overflowing, oneMicrosecond, 1.5f, out _));

        var extreme = new MotionSegment(
            0,
            100,
            new Vector3(float.MaxValue, 0, 0),
            new Vector3(-float.MaxValue, 0, 0),
            1);
        Assert.Equal(
            CaptureDetectionOutcome.TimingAmbiguous,
            SynchronizedCaptureDetector.Evaluate(extreme, remote, 1.5f, out _));

        var noGuaranteedOverlap = new MotionSegment(
            0,
            100_000,
            Vector3.Zero,
            Vector3.Zero,
            1_000_000);
        var coincident = new MotionSegment(0, 100_000, Vector3.Zero, Vector3.Zero);
        Assert.Equal(
            CaptureDetectionOutcome.TimingAmbiguous,
            SynchronizedCaptureDetector.Evaluate(noGuaranteedOverlap, coincident, 1.5f, out _));
        var provablyFar = coincident with
        {
            StartPositionMeters = new Vector3(10, 0, 0),
            EndPositionMeters = new Vector3(10, 0, 0),
        };
        Assert.Equal(
            CaptureDetectionOutcome.OutsideRadius,
            SynchronizedCaptureDetector.Evaluate(noGuaranteedOverlap, provablyFar, 1.5f, out _));
    }

    static void TimingAmbiguityPausesWithoutScoring()
    {
        var (engine, clock) = RunningEngine(2, initial: [(-5, 0, 0), (5, 0, 0)]);
        clock.AdvanceMilliseconds(100);
        engine.SubmitFrame([
            Position(Ids.A, new Vector3(5, 0, 0)),
            Position(Ids.B, new Vector3(-5, 0, 0)) with
            {
                TimingUncertaintyMicroseconds = 70_000,
            },
        ]);

        var snapshot = engine.GetSnapshot();
        Assert.Equal(MatchPhase.Paused, snapshot.Phase);
        Assert.Equal(PauseReason.TelemetryUnavailable, snapshot.PauseReason);
        Assert.Equal(TimeSpan.Zero, snapshot.RunningElapsed);
        Assert.Equal(TimeSpan.Zero, PlayerFromSnapshot(snapshot, Ids.B).TotalActiveEscape);
        Assert.Equal(0, engine.Events.Count(gameEvent => gameEvent.Kind == GameEventKind.Capture));
        Assert.True(engine.Events.Any(gameEvent =>
            gameEvent.Kind == GameEventKind.Paused &&
            gameEvent.Detail.Contains("timing uncertainty", StringComparison.Ordinal)));
    }

    static void EdgeBandContactIsTimingAmbiguous()
    {
        var first = new MotionSegment(
            0,
            100_000,
            Vector3.Zero,
            new Vector3(100, 0, 0));
        var second = new MotionSegment(
            0,
            100_000,
            new Vector3(2, 0, 0),
            new Vector3(-98, 0, 0),
            10_000);

        Assert.Equal(
            CaptureDetectionOutcome.TimingAmbiguous,
            SynchronizedCaptureDetector.Evaluate(first, second, 1.5f, out _));
        Assert.Equal(
            CaptureDetectionOutcome.TimingAmbiguous,
            SynchronizedCaptureDetector.Evaluate(second, first, 1.5f, out _));
    }

    static void CaptureEntryTimeSurvivesPartitioning()
    {
        var first = new MotionSegment(0, 100_000, new Vector3(-5, 0, 0), new Vector3(5, 0, 0));
        var second = new MotionSegment(0, 100_000, new Vector3(5, 0, 0), new Vector3(-5, 0, 0));
        Assert.True(SynchronizedCaptureDetector.TryDetect(first, second, 1.5f, out var whole));

        var firstHalf = new MotionSegment(0, 50_000, new Vector3(-5, 0, 0), Vector3.Zero);
        var secondHalf = new MotionSegment(0, 50_000, new Vector3(5, 0, 0), Vector3.Zero);
        Assert.True(SynchronizedCaptureDetector.TryDetect(firstHalf, secondHalf, 1.5f, out var partitioned));

        Assert.Equal(42_500L, whole.ClosestTimestamp);
        Assert.Equal(whole.ClosestTimestamp, partitioned.ClosestTimestamp);

        // The observed private-match traces have a roughly 19 ms median union
        // grid interval and 9-14 ms of pairwise clock uncertainty. The former
        // endpoint-trimming algorithm exhausted this complete interval and
        // rejected even a deep crossing. The spatial uncertainty envelope is
        // conservative without creating a blind band at every grid knot.
        var shortFirst = new MotionSegment(
            0,
            19_000,
            new Vector3(-1.25f, 0, 0),
            new Vector3(1.25f, 0, 0),
            5_500);
        var shortSecond = new MotionSegment(
            0,
            19_000,
            new Vector3(1.25f, 0, 0),
            new Vector3(-1.25f, 0, 0),
            5_500);
        Assert.Equal(
            CaptureDetectionOutcome.Captured,
            SynchronizedCaptureDetector.Evaluate(shortFirst, shortSecond, 2f, out var shortForward));
        Assert.Equal(
            CaptureDetectionOutcome.Captured,
            SynchronizedCaptureDetector.Evaluate(shortSecond, shortFirst, 2f, out var shortReverse));
        Assert.Equal(shortForward.ClosestTimestamp, shortReverse.ClosestTimestamp);
        Assert.True(shortForward.DistanceMeters <= 2f);
    }

    static void NearStaticRelativeMotionIsHandled()
    {
        var first = new MotionSegment(0, 100, Vector3.Zero, new Vector3(10, 0, 0));
        var second = new MotionSegment(0, 100, new Vector3(0, 0.5f, 0), new Vector3(10, 0.5f, 0));
        Assert.True(SynchronizedCaptureDetector.TryDetect(first, second, 1f, out var detection));
        Assert.Equal(0L, detection.ClosestTimestamp);
        Assert.Near(0.5f, detection.DistanceMeters, 0.0001f);
    }

    static void CaptureSwapsRolesAndRecordsStatistics()
    {
        var (engine, clock) = CaptureTwoPlayers();
        var snapshot = engine.GetSnapshot();
        var oldHunter = PlayerFromSnapshot(snapshot, Ids.A);
        var captured = PlayerFromSnapshot(snapshot, Ids.B);
        Assert.Equal(PlayerRole.Evader, oldHunter.Role);
        Assert.Equal(PlayerRole.Hunter, captured.Role);
        Assert.Equal(1, oldHunter.CapturesMade);
        Assert.Equal(1, captured.CapturesSuffered);
        Assert.Equal(1, captured.CompletedAttempts);
        Assert.Near(TimeSpan.FromMilliseconds(42.5), captured.BestValidEscape, TimeSpan.FromMilliseconds(1));
        Assert.Near(TimeSpan.FromMilliseconds(42.5), oldHunter.HunterTime, TimeSpan.FromMilliseconds(1));
        Assert.Near(TimeSpan.FromMilliseconds(57.5), captured.HunterTime, TimeSpan.FromMilliseconds(1));
        _ = clock;
    }

    static void SimultaneousCapturesResolveDeterministically()
    {
        var (engine, clock) = RunningEngine(3, initial: [(-5, 0, 0), (5, 0, 0), (5, 0, 0)]);
        Submit(engine, clock, 100, (5, 0, 0), (-5, 0, 0), (-5, 0, 0));
        var capture = engine.Events.Single(gameEvent => gameEvent.Kind == GameEventKind.Capture);
        Assert.Equal(Ids.B, capture.Target);
        Assert.Equal(1, engine.Events.Count(gameEvent => gameEvent.Kind == GameEventKind.Capture));
    }

    static void OtherEvadersKeepEscape()
    {
        var (engine, clock) = RunningEngine(3, initial: [(-5, 0, 0), (5, 0, 0), (0, 20, 0)]);
        Submit(engine, clock, 100, (5, 0, 0), (-5, 0, 0), (0, 20, 0));
        var other = Player(engine, Ids.C);
        Assert.True(other.HasActiveAttempt);
        Assert.Near(TimeSpan.FromMilliseconds(100), other.CurrentEscape, TimeSpan.FromTicks(1));
    }

    static void RecaptureRequiresCooldownAndSeparation()
    {
        var (engine, clock) = RunningEngine(2, initial: [(-5, 0, 0), (5, 0, 0)]);
        Submit(engine, clock, 100, (0, 0, 0), (0, 0, 0));
        Submit(engine, clock, 3_000, (0, 0, 0), (0, 0, 0));
        Assert.Equal(1, engine.Events.Count(gameEvent => gameEvent.Kind == GameEventKind.Capture));
        Submit(engine, clock, 100, (5, 0, 0), (-5, 0, 0));
        Assert.Equal(1, engine.Events.Count(gameEvent => gameEvent.Kind == GameEventKind.Capture));
        Submit(engine, clock, 100, (0, 0, 0), (0, 0, 0));
        Assert.Equal(2, engine.Events.Count(gameEvent => gameEvent.Kind == GameEventKind.Capture));
    }

    static void ProtectedEvaderTimeCounts()
    {
        var (engine, clock) = CaptureTwoPlayers();
        Submit(engine, clock, 2_900, (0, 0, 0), (0, 0, 0));
        var evader = Player(engine, Ids.A);
        Assert.True(evader.CurrentEscape > TimeSpan.FromSeconds(2.9));
        Assert.Equal(evader.CurrentEscape, evader.TotalActiveEscape);
    }

    static void RankingUsesCumulativeEscape()
    {
        var rules = TestRules() with
        {
            CaptureRadiusMeters = 1.5f,
            RearmDistanceMeters = 2f,
            RecaptureProtection = TimeSpan.Zero,
        };
        var (engine, clock) = RunningEngine(2, rules: rules, initial: [(-5, 0, 0), (5, 0, 0)]);

        Submit(engine, clock, 60_000, (-5, 0, 0), (5, 0, 0));
        Submit(engine, clock, 100, (5, 0, 0), (-5, 0, 0));
        Submit(engine, clock, 60_000, (5, 0, 0), (-5, 0, 0));
        Submit(engine, clock, 100, (-5, 0, 0), (5, 0, 0));
        Submit(engine, clock, 2_000, (-5, 0, 0), (5, 0, 0));
        engine.Finish();

        var snapshot = engine.GetSnapshot();
        var playerA = PlayerFromSnapshot(snapshot, Ids.A);
        var playerB = PlayerFromSnapshot(snapshot, Ids.B);
        Assert.True(playerA.BestValidEscape > playerB.BestValidEscape);
        Assert.True(playerB.TotalActiveEscape > playerA.TotalActiveEscape);
        Assert.Equal(Ids.B, snapshot.Ranking[0].PlayerId);
        Assert.True(playerB.ActiveAttemptAtFinish);
        Assert.False(playerB.HasActiveAttempt);
    }

    static void CumulativeRankingIncludesEveryRun()
    {
        var rules = TestRules() with
        {
            CaptureRadiusMeters = 1.5f,
            RearmDistanceMeters = 2f,
            RecaptureProtection = TimeSpan.Zero,
        };
        var (engine, clock) = RunningEngine(2, rules: rules, initial: [(-1, 0, 0), (1, 0, 0)]);

        CaptureAfterExactEscape(engine, clock, 80_000, firstRun: true); // B: 80 s
        CaptureAfterExactEscape(engine, clock, 40_000);                 // A: 40 s
        CaptureAfterExactEscape(engine, clock, 10_000);                 // B: 10 s
        CaptureAfterExactEscape(engine, clock, 50_000);                 // A: 50 s
        CaptureAfterExactEscape(engine, clock, 5_000);                  // B: 5 s

        // The match ends while A is still Evader. That active 20-second run must
        // be preserved in the official cumulative score before ranking.
        Submit(engine, clock, 1, (-1, 0, 0), (1, 0, 0));
        Submit(engine, clock, 19_999, (-1, 0, 0), (1, 0, 0));
        engine.Finish();

        var snapshot = engine.GetSnapshot();
        var playerA = PlayerFromSnapshot(snapshot, Ids.A);
        var playerB = PlayerFromSnapshot(snapshot, Ids.B);
        Assert.Near(TimeSpan.FromSeconds(110), playerA.TotalActiveEscape, TimeSpan.FromTicks(1));
        Assert.Near(TimeSpan.FromSeconds(95), playerB.TotalActiveEscape, TimeSpan.FromTicks(1));
        Assert.Near(TimeSpan.FromSeconds(50), playerA.BestValidEscape, TimeSpan.FromTicks(1));
        Assert.Near(TimeSpan.FromSeconds(80), playerB.BestValidEscape, TimeSpan.FromTicks(1));
        Assert.Near(TimeSpan.FromSeconds(50), playerA.LastCompletedEscape, TimeSpan.FromTicks(1));
        Assert.Near(TimeSpan.FromSeconds(5), playerB.LastCompletedEscape, TimeSpan.FromTicks(1));
        Assert.True(playerA.ActiveAttemptAtFinish);
        Assert.Equal(Ids.A, snapshot.Ranking[0].PlayerId);
    }

    static void CaptureAfterExactEscape(
        ChaseAndTagEngine engine,
        ManualClock clock,
        int escapeMilliseconds,
        bool firstRun = false)
    {
        // The 2.0 m -> 1.5 m segment reaches the inclusive capture radius exactly
        // at its end, so every millisecond belongs unambiguously to one role.
        if (!firstRun)
        {
            Submit(engine, clock, 1, (-1, 0, 0), (1, 0, 0));
        }
        Submit(engine, clock, escapeMilliseconds - (firstRun ? 1 : 2), (-1, 0, 0), (1, 0, 0));
        Submit(engine, clock, 1, (-0.75f, 0, 0), (0.75f, 0, 0));
    }

}
