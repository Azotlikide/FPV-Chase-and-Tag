using System.Numerics;
using FPVChaseAndTag.Core.Gameplay;
using FPVChaseAndTag.Core.Timing;
using FPVChaseAndTag.Telemetry;

partial class Program
{
    static (ChaseAndTagEngine Engine, ManualClock Clock) CaptureTwoPlayers()
    {
        var pair = RunningEngine(2, initial: [(-5, 0, 0), (5, 0, 0)]);
        Submit(pair.Engine, pair.Clock, 100, (5, 0, 0), (-5, 0, 0));
        return pair;
    }

    static (ChaseAndTagEngine Engine, ManualClock Clock) RunningEngine(
        int playerCount,
        TimeSpan? countdown = null,
        ChaseAndTagRules? rules = null,
        (float X, float Y, float Z)[]? initial = null)
    {
        rules ??= TestRules() with { InitialCountdown = countdown ?? TimeSpan.Zero };
        var (engine, clock) = PreparedEngine(playerCount, rules: rules, submitInitialFrame: false);
        var positions = initial ?? Enumerable.Range(0, playerCount).Select(index => (index * 10f, 0f, 0f)).ToArray();
        engine.SubmitFrame(Frame(playerCount, positions));
        engine.Start(Ids.A);
        return (engine, clock);
    }

    static (ChaseAndTagEngine Engine, ManualClock Clock) PreparedEngine(
        int playerCount,
        TimeSpan? countdown = null,
        ChaseAndTagRules? rules = null,
        bool submitInitialFrame = true)
    {
        var clock = new ManualClock();
        rules ??= TestRules() with { InitialCountdown = countdown ?? TimeSpan.Zero };
        var engine = NewEngine(clock, rules);
        for (var index = 0; index < playerCount; index++)
        {
            var id = Ids.All[index];
            engine.AddPlayer(id, $"Player {id}");
        }

        if (submitInitialFrame)
        {
            engine.SubmitFrame(Frame(playerCount, Enumerable.Range(0, playerCount).Select(index => (index * 10f, 0f, 0f)).ToArray()));
        }

        foreach (var id in Ids.All.Take(playerCount))
        {
            engine.SetReady(id, true);
        }

        return (engine, clock);
    }

    static ChaseAndTagEngine NewEngine(ManualClock clock, ChaseAndTagRules? rules = null) =>
        new("TEST-MATCH", Ids.A, rules ?? TestRules(), clock);

    static ChaseAndTagRules TestRules() => new()
    {
        InitialCountdown = TimeSpan.Zero,
        MatchDuration = null,
    };

    static PlayerStatisticsSnapshot Player(ChaseAndTagEngine engine, PlayerId id) =>
        PlayerFromSnapshot(engine.GetSnapshot(), id);

    static PlayerStatisticsSnapshot PlayerFromSnapshot(MatchSnapshot snapshot, PlayerId id) =>
        snapshot.Players.Single(player => player.PlayerId == id);

    static void Submit(
        ChaseAndTagEngine engine,
        ManualClock clock,
        int milliseconds,
        params (float X, float Y, float Z)[] positions)
    {
        clock.AdvanceMilliseconds(milliseconds);
        engine.SubmitFrame(Frame(positions.Length, positions));
    }

    static void SubmitWithBoundaries(
        ChaseAndTagEngine engine,
        ManualClock clock,
        int milliseconds,
        PositionBoundary[] boundaries,
        params (float X, float Y, float Z)[] positions)
    {
        clock.AdvanceMilliseconds(milliseconds);
        engine.SubmitFrame(positions.Select((position, index) =>
            Position(Ids.All[index], new Vector3(position.X, position.Y, position.Z), boundaries[index])));
    }

    static PlayerPositionUpdate[] Frame(int playerCount, params (float X, float Y, float Z)[] positions)
    {
        Assert.Equal(playerCount, positions.Length);
        return positions.Select((position, index) =>
            Position(Ids.All[index], new Vector3(position.X, position.Y, position.Z))).ToArray();
    }

    static PlayerPositionUpdate Position(
        PlayerId id,
        Vector3 position,
        PositionBoundary boundary = PositionBoundary.None,
        string map = "SIMULATION / DEMO MAP") => new(id, position, true, map, 1, boundary);

    private static class Ids
    {
        public static readonly PlayerId A = new("A");
        public static readonly PlayerId B = new("B");
        public static readonly PlayerId C = new("C");
        public static readonly PlayerId D = new("D");
        public static readonly PlayerId E = new("E");
        public static readonly PlayerId F = new("F");
        public static readonly PlayerId G = new("G");
        public static readonly PlayerId H = new("H");
        public static readonly PlayerId[] All = [A, B, C, D, E, F, G, H];
    }

}
