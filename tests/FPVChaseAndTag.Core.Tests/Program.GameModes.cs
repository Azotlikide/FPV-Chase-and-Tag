using FPVChaseAndTag.Core.Gameplay;

partial class Program
{
    static void PlayerSpecificRadiusTargetsOnlyConfiguredEvader()
    {
        var rules = TestRules() with
        {
            CaptureRadiusMeters = 1f,
            RearmDistanceMeters = 5f,
            PlayerCaptureRadii = [new PlayerCaptureRadius(Ids.B, 4f)],
        };
        var (engine, clock) = RunningEngine(
            3,
            rules: rules,
            initial: [(0, 0, 0), (10, 0, 0), (-10, 0, 0)]);

        Submit(engine, clock, 100, (0, 0, 0), (3.5f, 0, 0), (-3.5f, 0, 0));

        var capture = engine.Events.Single(gameEvent => gameEvent.Kind == GameEventKind.Capture);
        Assert.Equal(Ids.B, capture.Target);
        Assert.Equal(PlayerRole.Hunter, Player(engine, Ids.B).Role);
        Assert.Equal(PlayerRole.Evader, Player(engine, Ids.C).Role);
    }

    static void EasyHunterRadiusIsContinuousAndPartitionIndependent()
    {
        static (ChaseAndTagEngine Engine, ManualClock Clock) Create()
        {
            var rules = TestRules() with
            {
                CaptureRadiusMeters = 1f,
                RearmDistanceMeters = 6f,
                EasyHunterEnabled = true,
                EasyHunterMaximumRadiusMeters = 5f,
                EasyHunterRampDuration = TimeSpan.FromSeconds(10),
            };
            var pair = RunningEngine(2, rules: rules, initial: [(0, 0, 0), (10, 0, 0)]);
            Submit(pair.Engine, pair.Clock, 1, (0, 0, 0), (4, 0, 0));
            return pair;
        }

        var single = Create();
        Submit(single.Engine, single.Clock, 9_999, (0, 0, 0), (4, 0, 0));
        var singleCapture = single.Engine.Events.Single(gameEvent => gameEvent.Kind == GameEventKind.Capture);

        var partitioned = Create();
        for (var index = 0; index < 10; index++)
        {
            Submit(partitioned.Engine, partitioned.Clock, 1_000, (0, 0, 0), (4, 0, 0));
            if (partitioned.Engine.Events.Any(gameEvent => gameEvent.Kind == GameEventKind.Capture))
            {
                break;
            }
        }
        var partitionedCapture = partitioned.Engine.Events.Single(
            gameEvent => gameEvent.Kind == GameEventKind.Capture);

        Assert.Equal(7_500L, singleCapture.HostTimestamp);
        Assert.Equal(singleCapture.HostTimestamp, partitionedCapture.HostTimestamp);
    }

    static void ScoreGapEasyHunterIsPairwiseAndNeverAdditive()
    {
        var rules = TestRules() with
        {
            CaptureRadiusMeters = 1f,
            PlayerCaptureRadii = [new PlayerCaptureRadius(Ids.B, 2f)],
            RearmDistanceMeters = 8f,
            EasyHunterEnabled = true,
            EasyHunterMaximumRadiusMeters = 5f,
            EasyHunterRampDuration = TimeSpan.FromSeconds(120),
            ScoreGapEasyHunterEnabled = true,
            ScoreGapEasyHunterMaximumRadiusMeters = 6f,
            ScoreGapEasyHunterFullAssistGap = TimeSpan.FromSeconds(120),
        };
        rules.Validate();

        float Radius(
            TimeSpan hunterTenure,
            TimeSpan hunterScore,
            TimeSpan evaderScore) => rules.GetCaptureRadius(new CaptureRadiusContext(
                Ids.B,
                hunterTenure,
                hunterScore,
                evaderScore));

        Assert.Equal(2f, Radius(TimeSpan.Zero, TimeSpan.Zero, TimeSpan.Zero));
        Assert.Equal(2f, Radius(TimeSpan.Zero, TimeSpan.FromSeconds(60), TimeSpan.FromSeconds(60)));
        Assert.Equal(2f, Radius(TimeSpan.Zero, TimeSpan.FromSeconds(61), TimeSpan.FromSeconds(60)));
        Assert.Near(4f, Radius(TimeSpan.Zero, TimeSpan.Zero, TimeSpan.FromSeconds(60)), 0.0001f);
        Assert.Equal(6f, Radius(TimeSpan.Zero, TimeSpan.Zero, TimeSpan.FromSeconds(120)));
        Assert.Equal(6f, Radius(TimeSpan.Zero, TimeSpan.Zero, TimeSpan.FromSeconds(240)));

        // At 60 seconds each mode yields 3.5 m and 4 m respectively. The result is their maximum,
        // never their sum, and the player-specific 2 m base is used for this target.
        Assert.Near(
            4f,
            Radius(TimeSpan.FromSeconds(60), TimeSpan.Zero, TimeSpan.FromSeconds(60)),
            0.0001f);
        Assert.Equal(6f, rules.MaximumEffectiveCaptureRadiusMeters);
    }

    static void ScoreGapEasyHunterIsContinuousAndPartitionIndependent()
    {
        static (ChaseAndTagEngine Engine, ManualClock Clock) Create(ChaseAndTagGameMode mode)
        {
            var rules = TestRules() with
            {
                GameMode = mode,
                CaptureRadiusMeters = 1f,
                RearmDistanceMeters = 6f,
                MatchDuration = mode == ChaseAndTagGameMode.Infection
                    ? TimeSpan.FromMinutes(5)
                    : null,
                ScoreGapEasyHunterEnabled = true,
                ScoreGapEasyHunterMaximumRadiusMeters = 5f,
                ScoreGapEasyHunterFullAssistGap = TimeSpan.FromSeconds(10),
            };
            var pair = RunningEngine(2, rules: rules, initial: [(0, 0, 0), (10, 0, 0)]);
            Submit(pair.Engine, pair.Clock, 1, (0, 0, 0), (4, 0, 0));
            return pair;
        }

        foreach (var mode in new[] { ChaseAndTagGameMode.Classic, ChaseAndTagGameMode.Infection })
        {
            var single = Create(mode);
            Submit(single.Engine, single.Clock, 9_999, (0, 0, 0), (4, 0, 0));
            var singleCapture = single.Engine.Events.Single(gameEvent => gameEvent.Kind == GameEventKind.Capture);

            var partitioned = Create(mode);
            for (var index = 0; index < 10; index++)
            {
                Submit(partitioned.Engine, partitioned.Clock, 1_000, (0, 0, 0), (4, 0, 0));
                if (partitioned.Engine.Events.Any(gameEvent => gameEvent.Kind == GameEventKind.Capture))
                {
                    break;
                }
            }
            var partitionedCapture = partitioned.Engine.Events.Single(
                gameEvent => gameEvent.Kind == GameEventKind.Capture);

            Assert.Equal(7_500L, singleCapture.HostTimestamp);
            Assert.Equal(singleCapture.HostTimestamp, partitionedCapture.HostTimestamp);
        }
    }

    static void InfectionAppliesSimultaneousCapturesAtomically()
    {
        var rules = TestRules() with
        {
            GameMode = ChaseAndTagGameMode.Infection,
            CaptureRadiusMeters = 1.5f,
            RearmDistanceMeters = 2f,
            MatchDuration = TimeSpan.FromMinutes(5),
        };
        var (engine, clock) = RunningEngine(
            4,
            rules: rules,
            initial: [(0, 0, 0), (10, 0, 0), (-10, 0, 0), (20, 0, 0)]);

        Submit(engine, clock, 100, (0, 0, 0), (1, 0, 0), (-1, 0, 0), (20, 0, 0));
        var afterBatch = engine.GetSnapshot();
        Assert.Equal(MatchPhase.Running, afterBatch.Phase);
        var batch = engine.Events.Single(gameEvent => gameEvent.Kind == GameEventKind.Capture);
        Assert.Equal(2, batch.CaptureCountDelta);
        Assert.Equal(2, engine.CaptureEventCount);
        Assert.Equal(3, afterBatch.Hunters.Count);
        Assert.True(afterBatch.Hunters.SequenceEqual([Ids.A, Ids.B, Ids.C]));
        Assert.Equal(PlayerRole.Evader, PlayerFromSnapshot(afterBatch, Ids.D).Role);

        Submit(engine, clock, 100, (0, 0, 0), (20, 0, 0), (-10, 0, 0), (20, 0, 0));
        var finished = engine.GetSnapshot();
        Assert.Equal(MatchPhase.Finished, finished.Phase);
        Assert.Equal(MatchFinishReason.AllPlayersInfected, finished.FinishReason);
        Assert.Equal(4, finished.Hunters.Count);
        Assert.Equal(2, engine.Events.Count(gameEvent => gameEvent.Kind == GameEventKind.Capture));
        Assert.Equal(3, engine.CaptureEventCount);
    }

    static void InfectionChainedContactsArePartitionIndependent()
    {
        var whole = LinearChainEngine(ChaseAndTagGameMode.Infection);
        Submit(whole.Engine, whole.Clock, 8, (0, 0, 0), (-4, 0, 0), (-4, 0, 0));

        var partitioned = LinearChainEngine(ChaseAndTagGameMode.Infection);
        Submit(partitioned.Engine, partitioned.Clock, 3, (0, 0, 0), (1, 0, 0), (-4, 0, 0));
        Submit(partitioned.Engine, partitioned.Clock, 4, (0, 0, 0), (-3, 0, 0), (-4, 0, 0));

        var wholeCaptures = whole.Engine.Events
            .Where(gameEvent => gameEvent.Kind == GameEventKind.Capture)
            .ToArray();
        var partitionedCaptures = partitioned.Engine.Events
            .Where(gameEvent => gameEvent.Kind == GameEventKind.Capture)
            .ToArray();
        Assert.Equal(2, wholeCaptures.Length);
        Assert.Equal(wholeCaptures.Length, partitionedCaptures.Length);
        Assert.True(wholeCaptures.Select(gameEvent => gameEvent.HostTimestamp)
            .SequenceEqual([3L, 7L]));
        Assert.True(wholeCaptures.Select(gameEvent => gameEvent.HostTimestamp)
            .SequenceEqual(partitionedCaptures.Select(gameEvent => gameEvent.HostTimestamp)));
        Assert.True(wholeCaptures.Select(gameEvent => (gameEvent.Actor, gameEvent.Target))
            .SequenceEqual(partitionedCaptures.Select(gameEvent => (gameEvent.Actor, gameEvent.Target))));

        var wholeSnapshot = whole.Engine.GetSnapshot();
        var partitionedSnapshot = partitioned.Engine.GetSnapshot();
        Assert.Equal(MatchPhase.Finished, wholeSnapshot.Phase);
        Assert.Equal(MatchFinishReason.AllPlayersInfected, wholeSnapshot.FinishReason);
        Assert.Equal(TimeSpan.FromMilliseconds(7), wholeSnapshot.RunningElapsed);
        Assert.Equal(wholeSnapshot.RunningElapsed, partitionedSnapshot.RunningElapsed);
        Assert.True(wholeSnapshot.Hunters.SequenceEqual([Ids.A, Ids.B, Ids.C]));
        Assert.True(wholeSnapshot.Hunters.SequenceEqual(partitionedSnapshot.Hunters));
        foreach (var playerId in Ids.All.Take(3))
        {
            Assert.Equal(
                PlayerFromSnapshot(wholeSnapshot, playerId),
                PlayerFromSnapshot(partitionedSnapshot, playerId));
        }
    }

    static void ClassicSameFrameChainHonorsPairProtection()
    {
        var (engine, clock) = LinearChainEngine(ChaseAndTagGameMode.Classic);

        Submit(engine, clock, 8, (0, 0, 0), (-4, 0, 0), (-4, 0, 0));

        var captures = engine.Events
            .Where(gameEvent => gameEvent.Kind == GameEventKind.Capture)
            .ToArray();
        Assert.Equal(2, captures.Length);
        Assert.True(captures.Select(gameEvent => gameEvent.HostTimestamp).SequenceEqual([3L, 7L]));
        Assert.Equal(Ids.A, captures[0].Actor);
        Assert.Equal(Ids.B, captures[0].Target);
        Assert.Equal(Ids.B, captures[1].Actor);
        Assert.Equal(Ids.C, captures[1].Target);
        Assert.Equal(PlayerRole.Evader, Player(engine, Ids.A).Role);
        Assert.Equal(PlayerRole.Evader, Player(engine, Ids.B).Role);
        Assert.Equal(PlayerRole.Hunter, Player(engine, Ids.C).Role);
        Assert.Equal(TimeSpan.FromMilliseconds(8), engine.GetSnapshot().RunningElapsed);
    }

    static void SameFrameChainStopsAtMatchDuration()
    {
        var (engine, clock) = LinearChainEngine(
            ChaseAndTagGameMode.Infection,
            matchDuration: TimeSpan.FromSeconds(5));

        Submit(engine, clock, 8_000, (0, 0, 0), (-4, 0, 0), (-4, 0, 0));

        var snapshot = engine.GetSnapshot();
        var capture = engine.Events.Single(gameEvent => gameEvent.Kind == GameEventKind.Capture);
        Assert.Equal(3_000L, capture.HostTimestamp);
        Assert.Equal(MatchPhase.Finished, snapshot.Phase);
        Assert.Equal(MatchFinishReason.TimeLimit, snapshot.FinishReason);
        Assert.Equal(TimeSpan.FromSeconds(5), snapshot.RunningElapsed);
        Assert.True(snapshot.Hunters.SequenceEqual([Ids.A, Ids.B]));
        Assert.Equal(PlayerRole.Evader, PlayerFromSnapshot(snapshot, Ids.C).Role);
        Assert.Equal(TimeSpan.FromSeconds(5), PlayerFromSnapshot(snapshot, Ids.C).TotalActiveEscape);
    }

    static void PostCaptureAmbiguityFreezesUnresolvedRemainder()
    {
        var (engine, clock) = LinearChainEngine(ChaseAndTagGameMode.Infection);
        var end = Frame(3, (0, 0, 0), (-4, 0, 0), (-4, 0, 0));
        end[2] = end[2] with { TimingUncertaintyMicroseconds = 4 };

        clock.AdvanceMilliseconds(8);
        engine.SubmitFrame(end);

        var snapshot = engine.GetSnapshot();
        var capture = engine.Events.Single(gameEvent => gameEvent.Kind == GameEventKind.Capture);
        Assert.Equal(3L, capture.HostTimestamp);
        Assert.Equal(MatchPhase.Paused, snapshot.Phase);
        Assert.Equal(PauseReason.TelemetryUnavailable, snapshot.PauseReason);
        Assert.Equal(TimeSpan.FromMilliseconds(3), snapshot.RunningElapsed);
        Assert.Equal(TimeSpan.FromMilliseconds(3), PlayerFromSnapshot(snapshot, Ids.C).TotalActiveEscape);
        Assert.True(engine.Events.Any(gameEvent =>
            gameEvent.Kind == GameEventKind.Paused &&
            gameEvent.Detail.Contains("timing uncertainty", StringComparison.Ordinal)));
    }

    static void SynchronizedRoleTransitionStopsSameFrameChain()
    {
        var (engine, clock) = LinearChainEngine(
            ChaseAndTagGameMode.Infection,
            synchronizeRoleTransitions: true);

        Submit(engine, clock, 8, (0, 0, 0), (-4, 0, 0), (-4, 0, 0));

        var snapshot = engine.GetSnapshot();
        var capture = engine.Events.Single(gameEvent => gameEvent.Kind == GameEventKind.Capture);
        Assert.Equal(3L, capture.HostTimestamp);
        Assert.Equal(MatchPhase.Paused, snapshot.Phase);
        Assert.Equal(PauseReason.RoleTransition, snapshot.PauseReason);
        Assert.Equal(TimeSpan.FromMilliseconds(3), snapshot.RunningElapsed);
        Assert.True(snapshot.Hunters.SequenceEqual([Ids.A, Ids.B]));
        Assert.Equal(PlayerRole.Evader, PlayerFromSnapshot(snapshot, Ids.C).Role);
    }

    private static (ChaseAndTagEngine Engine, ManualClock Clock) LinearChainEngine(
        ChaseAndTagGameMode mode,
        TimeSpan? matchDuration = null,
        bool synchronizeRoleTransitions = false)
    {
        var rules = TestRules() with
        {
            GameMode = mode,
            CaptureRadiusMeters = 1f,
            RearmDistanceMeters = 2f,
            RecaptureProtection = TimeSpan.FromSeconds(10),
            MatchDuration = matchDuration ?? (mode == ChaseAndTagGameMode.Infection
                ? TimeSpan.FromMinutes(5)
                : null),
        };
        var clock = new ManualClock();
        var engine = new ChaseAndTagEngine(
            "CHAIN-TEST",
            Ids.A,
            rules,
            clock,
            synchronizeRoleTransitions: synchronizeRoleTransitions);
        foreach (var playerId in Ids.All.Take(3))
        {
            engine.AddPlayer(playerId, $"Player {playerId}");
        }
        engine.SubmitFrame(Frame(3, (0, 0, 0), (4, 0, 0), (-4, 0, 0)));
        foreach (var playerId in Ids.All.Take(3))
        {
            engine.SetReady(playerId, true);
        }
        engine.Start(Ids.A);
        return (engine, clock);
    }

    static void InfectionSeriesRepeatsCompleteHunterCycles()
    {
        for (var playerCount = 2; playerCount <= 8; playerCount++)
        {
            var roster = Ids.All.Take(playerCount).ToArray();
            for (var rotations = 1; rotations <= 3; rotations++)
            {
                var order = roster.Reverse().ToArray();
                var series = new InfectionSeries(order, rotations);
                Assert.Equal(playerCount * rotations, series.TotalRounds);

                for (var round = 1; round <= series.TotalRounds; round++)
                {
                    Assert.Equal(order[(round - 1) % playerCount], series.CurrentInitialHunter);
                    series.CompleteRound(InfectionSeriesRound(
                        roster,
                        series.CurrentInitialHunter,
                        TimeSpan.FromSeconds(round)));

                    if (round < series.TotalRounds)
                    {
                        Assert.True(series.IsBetweenRounds);
                        Assert.Equal(order[round % playerCount], series.NextInitialHunter);
                        series.BeginNextRound();
                    }
                }

                var final = series.GetSnapshot();
                Assert.Equal(InfectionSeriesStatus.Complete, final.Status);
                Assert.Equal(series.TotalRounds, final.CompletedRounds);
                Assert.True(final.HunterOrder.SequenceEqual(order));
                foreach (var player in final.Players)
                {
                    var expected = Enumerable.Range(1, series.TotalRounds)
                        .Where(round => order[(round - 1) % playerCount] != player.PlayerId)
                        .Aggregate(TimeSpan.Zero, (total, round) => total + TimeSpan.FromSeconds(round));
                    Assert.Equal(expected, player.SeriesTotalEscape);
                }
            }
        }
    }

    static void InfectionSeriesAccumulatesOnceAndAbortsSafely()
    {
        var roster = Ids.All.Take(3).ToArray();
        var series = new InfectionSeries(roster, rotationCount: 1);
        var first = InfectionSeriesRound(roster, Ids.A, TimeSpan.FromSeconds(7));
        series.CompleteRound(first);
        series.CompleteRound(first);
        var intermission = series.GetSnapshot(TimeSpan.FromSeconds(5));
        Assert.Equal(1, intermission.CompletedRounds);
        Assert.Equal(TimeSpan.FromSeconds(7), intermission.Players.Single(player => player.PlayerId == Ids.B).SeriesTotalEscape);
        Assert.Equal(TimeSpan.FromSeconds(7), intermission.Players.Single(player => player.PlayerId == Ids.C).SeriesTotalEscape);
        var preparing = series.GetSnapshot(preparingNextRound: true);
        Assert.True(preparing.PreparingNextRound);
        Assert.True(preparing.Players.All(player => player.RoundEscape == TimeSpan.Zero));
        Assert.Equal(TimeSpan.FromSeconds(7), preparing.Players.Single(
            player => player.PlayerId == Ids.B).SeriesTotalEscape);

        series.BeginNextRound();
        var reset = series.GetSnapshot();
        Assert.True(reset.Players.All(player => player.RoundEscape == TimeSpan.Zero));
        series.ObserveRound(InfectionSeriesRound(
            roster,
            Ids.B,
            TimeSpan.FromSeconds(13),
            MatchPhase.Running,
            MatchFinishReason.None));
        series.Abort();
        var aborted = series.GetSnapshot();
        Assert.Equal(InfectionSeriesStatus.Aborted, aborted.Status);
        Assert.Equal(1, aborted.CompletedRounds);
        Assert.Equal(TimeSpan.FromSeconds(7), aborted.Players.Single(player => player.PlayerId == Ids.C).SeriesTotalEscape);
    }

    private static MatchSnapshot InfectionSeriesRound(
        PlayerId[] roster,
        PlayerId initialHunter,
        TimeSpan survivorScore,
        MatchPhase phase = MatchPhase.Finished,
        MatchFinishReason finishReason = MatchFinishReason.TimeLimit)
    {
        var rules = TestRules() with
        {
            GameMode = ChaseAndTagGameMode.Infection,
            MatchDuration = TimeSpan.FromMinutes(5),
            MaximumPlayers = roster.Length,
        };
        var players = roster.Select(player => new PlayerStatisticsSnapshot(
            player,
            player.Value,
            player == initialHunter ? PlayerRole.Hunter : PlayerRole.Evader,
            true,
            player == initialHunter ? TimeSpan.Zero : survivorScore,
            player == initialHunter ? TimeSpan.Zero : survivorScore,
            player == initialHunter ? TimeSpan.Zero : survivorScore,
            player == initialHunter ? survivorScore : TimeSpan.Zero,
            0,
            0,
            0,
            0,
            phase == MatchPhase.Running && player != initialHunter,
            phase == MatchPhase.Finished && player != initialHunter)).ToArray();
        return new MatchSnapshot(
            "SERIES",
            rules,
            phase,
            1,
            initialHunter,
            TimeSpan.Zero,
            survivorScore,
            rules.MatchDuration - survivorScore,
            PauseReason.None,
            finishReason,
            "Map",
            players,
            players.OrderByDescending(player => player.TotalActiveEscape).ToArray())
        {
            Hunters = [initialHunter],
        };
    }
}
