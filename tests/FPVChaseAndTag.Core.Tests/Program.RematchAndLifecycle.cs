using System.Numerics;
using FPVChaseAndTag.Core.Gameplay;
using FPVChaseAndTag.Core.Timing;
using FPVChaseAndTag.Telemetry;

partial class Program
{
    static void FinishedMatchResetsIntoCleanLobby()
    {
        var rules = TestRules() with
        {
            CaptureRadiusMeters = 1.5f,
            InitialCountdown = TimeSpan.Zero,
        };
        var (engine, clock) = RunningEngine(2, rules: rules, initial: [(-5, 0, 0), (5, 0, 0)]);
        Submit(engine, clock, 500, (5, 0, 0), (-5, 0, 0));
        Submit(engine, clock, 500, (8, 0, 0), (-8, 0, 0));
        engine.Finish();

        var finished = engine.GetSnapshot();
        var finishedEventIds = engine.Events.Select(gameEvent => gameEvent.EventId).ToHashSet(StringComparer.Ordinal);
        Assert.Equal(MatchPhase.Finished, finished.Phase);
        Assert.True(finished.Players.Any(player =>
            player.TotalActiveEscape > TimeSpan.Zero ||
            player.HunterTime > TimeSpan.Zero ||
            player.CapturesMade > 0));

        engine.ResetForRematch();
        var lobby = engine.GetSnapshot();
        Assert.Equal(finished.MatchId, lobby.MatchId);
        Assert.Equal(finished.Rules, lobby.Rules);
        Assert.True(lobby.StateVersion > finished.StateVersion);
        Assert.Equal(MatchPhase.Lobby, lobby.Phase);
        Assert.Equal(MatchFinishReason.None, lobby.FinishReason);
        Assert.Equal(PauseReason.None, lobby.PauseReason);
        Assert.Equal(TimeSpan.Zero, lobby.RunningElapsed);
        Assert.Equal(rules.InitialCountdown, lobby.CountdownRemaining);
        Assert.Equal(null, lobby.Hunter);
        Assert.Equal(null, lobby.MapId);
        Assert.Equal(0, engine.Events.Count);
        foreach (var player in lobby.Players)
        {
            Assert.Equal(PlayerRole.Evader, player.Role);
            Assert.False(player.IsReady);
            Assert.Equal(TimeSpan.Zero, player.CurrentEscape);
            Assert.Equal(TimeSpan.Zero, player.BestValidEscape);
            Assert.Equal(TimeSpan.Zero, player.LastCompletedEscape);
            Assert.Equal(TimeSpan.Zero, player.TotalActiveEscape);
            Assert.Equal(TimeSpan.Zero, player.HunterTime);
            Assert.Equal(0, player.CapturesMade);
            Assert.Equal(0, player.CapturesSuffered);
            Assert.Equal(0, player.CompletedAttempts);
            Assert.Equal(0, player.InterruptedAttempts);
            Assert.False(player.HasActiveAttempt);
            Assert.False(player.ActiveAttemptAtFinish);
        }

        Assert.True(engine.UpdateRules(rules with { CaptureRadiusMeters = 1.25f }));
        engine.SetReady(Ids.A, true);
        engine.SetReady(Ids.B, true);
        engine.SubmitFrame(Frame(2, (-10, 0, 0), (10, 0, 0)));
        engine.Start(Ids.B);
        var secondMatch = engine.GetSnapshot();
        Assert.Equal(MatchPhase.Running, secondMatch.Phase);
        Assert.Equal(Ids.B, secondMatch.Hunter);
        Assert.True(engine.Events.All(gameEvent => !finishedEventIds.Contains(gameEvent.EventId)));
    }

    static void RematchResetRequiresFinishedMatch()
    {
        var (engine, _) = PreparedEngine(2);
        Assert.Throws<InvalidOperationException>(engine.ResetForRematch);
    }

    static void HostDeparturePreservesResults()
    {
        var (engine, clock) = RunningEngine(2);
        Submit(engine, clock, 1_000, (-10, 0, 0), (10, 0, 0));
        var before = Player(engine, Ids.B).TotalActiveEscape;
        engine.HostLeft();
        Assert.Equal(MatchFinishReason.HostLeft, engine.GetSnapshot().FinishReason);
        Assert.Equal(before, Player(engine, Ids.B).TotalActiveEscape);
    }

    static void ParticipantAbandonmentIsExplicit()
    {
        var (engine, clock) = RunningEngine(3);
        Submit(engine, clock, 1_000, (-10, 0, 0), (10, 0, 0), (20, 0, 0));
        var abandonedTotal = Player(engine, Ids.B).TotalActiveEscape;
        var continuingTotal = Player(engine, Ids.C).TotalActiveEscape;
        engine.Pause();
        engine.ParticipantAbandoned(Ids.B);
        var snapshot = engine.GetSnapshot();
        Assert.Equal(MatchPhase.Finished, snapshot.Phase);
        Assert.Equal(MatchFinishReason.ParticipantAbandoned, snapshot.FinishReason);
        Assert.Equal(abandonedTotal, PlayerFromSnapshot(snapshot, Ids.B).TotalActiveEscape);
        Assert.Equal(1, PlayerFromSnapshot(snapshot, Ids.B).InterruptedAttempts);
        Assert.False(PlayerFromSnapshot(snapshot, Ids.B).ActiveAttemptAtFinish);
        Assert.Equal(continuingTotal, PlayerFromSnapshot(snapshot, Ids.C).TotalActiveEscape);
        Assert.True(PlayerFromSnapshot(snapshot, Ids.C).ActiveAttemptAtFinish);
        Assert.True(engine.Events.Any(gameEvent => gameEvent.Kind == GameEventKind.ParticipantAbandoned));
    }

    static void EventIdsAndVersionsAreMonotonic()
    {
        var (engine, clock) = CaptureTwoPlayers();
        Submit(engine, clock, 10, (5, 0, 0), (-5, 0, 0));
        var events = engine.Events;
        Assert.Equal(events.Count, events.Select(gameEvent => gameEvent.EventId).Distinct(StringComparer.Ordinal).Count());
        for (var index = 1; index < events.Count; index++)
        {
            Assert.True(events[index].StateVersion > events[index - 1].StateVersion);
        }
    }

    static void NonIncreasingTimestampsAreRejected()
    {
        var (engine, _) = RunningEngine(2);
        Assert.Throws<InvalidOperationException>(() => engine.SubmitFrame(Frame(2, (-10, 0, 0), (10, 0, 0))));
    }

    static void PlayerLimitIsEnforced()
    {
        var clock = new ManualClock();
        var engine = NewEngine(clock);
        for (var index = 0; index < 8; index++)
        {
            engine.AddPlayer(new PlayerId($"P{index}"), $"Player {index}");
        }

        Assert.Throws<InvalidOperationException>(() => engine.AddPlayer(new PlayerId("P8"), "Player 8"));
    }

    static void EightPlayerMatchAdvancesEveryRoleClock()
    {
        var initial = Enumerable.Range(0, 8).Select(index => (index * 10f, 0f, 0f)).ToArray();
        var (engine, clock) = RunningEngine(8, initial: initial);
        Submit(engine, clock, 250, initial);
        var snapshot = engine.GetSnapshot();
        Assert.Equal(8, snapshot.Players.Count);
        Assert.Equal(TimeSpan.FromMilliseconds(250), PlayerFromSnapshot(snapshot, Ids.A).HunterTime);
        foreach (var evader in snapshot.Players.Where(player => player.PlayerId != Ids.A))
        {
            Assert.Equal(TimeSpan.FromMilliseconds(250), evader.TotalActiveEscape);
        }
    }

}
