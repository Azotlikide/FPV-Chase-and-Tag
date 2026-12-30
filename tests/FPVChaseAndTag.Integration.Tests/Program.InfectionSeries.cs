using FPVChaseAndTag.Core.Gameplay;
using FPVChaseAndTag.Integration;
using FPVChaseAndTag.Networking.Protocol;

partial class Program
{
    static void InfectionPermutationRepeatsAcrossRotations()
    {
        var rules = new ChaseAndTagRules
        {
            GameMode = ChaseAndTagGameMode.Infection,
            CaptureRadiusMeters = 0.5f,
            RearmDistanceMeters = 1f,
            RecaptureProtection = TimeSpan.Zero,
            InitialCountdown = TimeSpan.Zero,
            MatchDuration = TimeSpan.FromSeconds(30),
            MaximumPlayers = 3,
            InfectionRotationCount = 2,
        };
        var selector = new FixedInfectionHunterOrderSelector(["P2", "HOST", "P1"]);
        var runtime = new InfectionSeriesRuntime(
            rules,
            ["HOST", "P1", "P2"],
            PrivateMatchOptions.RandomHunterId,
            intermissionSeconds: 10,
            selector);

        var expected = new[] { "P2", "HOST", "P1", "P2", "HOST", "P1" };
        long hostNow = 1_000;
        for (var index = 0; index < expected.Length; index++)
        {
            Equal(expected[index], runtime.CurrentInitialHunter.Value);
            runtime.Observe(
                InfectionRoundSnapshot(
                    rules,
                    ["HOST", "P1", "P2"],
                    runtime.CurrentInitialHunter,
                    TimeSpan.FromSeconds(index + 1)),
                hostNow);
            var completed = runtime.GetSnapshot(hostNow);
            Equal(index + 1, completed.CompletedRounds);
            if (index == expected.Length - 1)
            {
                Equal(InfectionSeriesStatus.Complete, completed.Status);
                Equal(TimeSpan.Zero, completed.IntermissionRemaining);
                break;
            }

            Equal(TimeSpan.FromSeconds(10), completed.IntermissionRemaining);
            False(runtime.ShouldPrepareNextRound(hostNow + 9_999_999));
            True(runtime.ShouldPrepareNextRound(hostNow + 10_000_000));
            runtime.MarkPreparingNextRound();
            Equal(true, runtime.AutomaticStartRequested);
            Equal(TimeSpan.Zero, runtime.GetSnapshot(hostNow + 10_000_000).IntermissionRemaining);
            runtime.BeginNextRound();
            True(runtime.GetSnapshot(hostNow + 10_000_000).Players.All(player =>
                player.RoundEscape == TimeSpan.Zero));
            hostNow += 11_000_000;
        }
        Equal(1, selector.CallCount);
        True(runtime.GetSnapshot(hostNow).HunterOrder.Select(player => player.Value)
            .SequenceEqual(["P2", "HOST", "P1"]));

        var explicitRuntime = new InfectionSeriesRuntime(
            rules,
            ["HOST", "P1", "P2"],
            "P1",
            intermissionSeconds: 10,
            selector);
        True(explicitRuntime.GetSnapshot(0).HunterOrder.Select(player => player.Value)
            .SequenceEqual(["P1", "P2", "HOST"]));
        Equal(1, selector.CallCount);
    }

    static void DirectInfectionRoundsAdvanceAutomatically()
    {
        var options = Options() with
        {
            RematchAutoReturnSeconds = 5,
            Rules = Options().Rules with
            {
                GameMode = ChaseAndTagGameMode.Infection,
                MatchDuration = TimeSpan.FromSeconds(1),
                InfectionRotationCount = 1,
            },
        };
        var runtime = new PrivateMatchHostRuntime(options, SynchronizedClock());
        runtime.ReportHostReady(true);
        runtime.ReportClientReady(new ReadyUpdateMessage(SessionId, "CLIENT", true, true, MapId, 1));
        SubmitPair(runtime, 1, 1_000, -5, 5);
        runtime.ReportClientReady(new ReadyUpdateMessage(SessionId, "CLIENT", true, true, MapId, 1));
        runtime.RequestStart();
        SubmitPair(runtime, 2, 2_000, -5, 5);
        Equal(MatchPhase.Running, runtime.Snapshot.Phase);
        ulong directSequence = 3;
        for (var timestamp = 102_000L; timestamp <= 1_002_000; timestamp += 100_000)
        {
            SubmitPair(runtime, directSequence++, timestamp, -5, 5);
        }

        Equal(MatchPhase.Finished, runtime.Snapshot.Phase);
        var firstRound = runtime.CurrentInfectionSeries!;
        Equal(1, firstRound.CompletedRounds);
        Equal(2, firstRound.TotalRounds);
        Equal(InfectionSeriesStatus.InProgress, firstRound.Status);
        Equal(false, runtime.UpdateConfiguration(
            options.Rules with { InfectionRotationCount = 2 },
            PrivateMatchOptions.HostParticipantId));

        _ = runtime.Advance(6_001_999);
        Equal(MatchPhase.Finished, runtime.Snapshot.Phase);
        Equal(false, runtime.AutomaticSeriesStartRequested);
        _ = runtime.Advance(6_002_000);
        Equal(MatchPhase.Ready, runtime.Snapshot.Phase);
        Equal(true, runtime.AutomaticSeriesStartRequested);
        Equal(false, runtime.ReadyToStart);

        runtime.ReportClientReady(new ReadyUpdateMessage(SessionId, "CLIENT", true, true, MapId, 1));
        SubmitPair(runtime, directSequence++, 6_102_000, -5, 5);
        Equal(MatchPhase.Ready, runtime.Snapshot.Phase);
        runtime.ReportClientReady(new ReadyUpdateMessage(SessionId, "CLIENT", true, true, MapId, 1));
        runtime.RequestStart();
        SubmitPair(runtime, directSequence, 6_103_000, -5, 5);
        Equal(MatchPhase.Running, runtime.Snapshot.Phase);
        Equal(new PlayerId(PrivateMatchOptions.ClientParticipantId), runtime.Snapshot.Hunter);
        Equal(2, runtime.CurrentInfectionSeries!.CurrentRound);
        Equal(1, runtime.CurrentInfectionSeries.CompletedRounds);

        runtime.ClientDisconnected();
        Equal(MatchPhase.Finished, runtime.Snapshot.Phase);
        Equal(InfectionSeriesStatus.Aborted, runtime.CurrentInfectionSeries!.Status);
        Equal(1, runtime.CurrentInfectionSeries.CompletedRounds);
    }

    static void GroupInfectionRoundsAdvanceAutomatically()
    {
        var original = GroupOptions(3, ChaseAndTagGameMode.Infection);
        var options = original with
        {
            RematchAutoReturnSeconds = 5,
            Rules = original.Rules with
            {
                MatchDuration = TimeSpan.FromSeconds(1),
                InfectionRotationCount = 1,
            },
        };
        var runtime = new PrivateMatchGroupHostRuntime(options, GroupClocks(options));
        runtime.SetParticipantConnected("P1", true);
        runtime.SetParticipantConnected("P2", true);
        runtime.ReportHostReady(true);
        ReportGroupReady(runtime, "P1", true);
        ReportGroupReady(runtime, "P2", true);
        SubmitGroupFrame(runtime, 1, 1_000, [0, 5, 10]);
        ReportGroupReady(runtime, "P1", true);
        ReportGroupReady(runtime, "P2", true);
        runtime.RequestStart();
        SubmitGroupFrame(runtime, 2, 2_000, [0, 5, 10]);
        ulong groupSequence = 3;
        for (var timestamp = 102_000L; timestamp <= 1_002_000; timestamp += 100_000)
        {
            SubmitGroupFrame(runtime, groupSequence++, timestamp, [0, 5, 10]);
        }

        Equal(MatchPhase.Finished, runtime.Snapshot.Phase);
        Equal(1, runtime.CurrentInfectionSeries!.CompletedRounds);
        Equal(3, runtime.CurrentInfectionSeries.TotalRounds);
        var client = new PrivateMatchGroupClientRuntime(options.ToConfiguration("P1"));
        var finishedState = runtime.CreateAuthoritativeState();
        True(finishedState.Players.Any(player => player.RoundEscapeTicks > 0));
        True(client.TryApply(
            new StateUpdateMessage(finishedState, RequiresAcknowledgement: true),
            out var finishedError), finishedError);
        _ = runtime.Advance(6_001_999);
        Equal(MatchPhase.Finished, runtime.Snapshot.Phase);
        _ = runtime.Advance(6_002_000);
        Equal(MatchPhase.Ready, runtime.Snapshot.Phase);
        Equal(true, runtime.AutomaticSeriesStartRequested);
        Equal(false, runtime.ReadyToStart);
        var preparingState = runtime.CreateAuthoritativeState();
        True(preparingState.InfectionSeries?.PreparingNextRound == true);
        True(preparingState.Players.All(player => player.RoundEscapeTicks == 0));
        True(client.TryApply(
            new StateUpdateMessage(preparingState, RequiresAcknowledgement: true),
            out var preparingError), preparingError);
        Equal(MatchPhase.Ready, client.CurrentState?.Phase);

        ReportGroupReady(runtime, "P1", true);
        ReportGroupReady(runtime, "P2", true);
        SubmitGroupFrame(runtime, groupSequence++, 6_102_000, [0, 5, 10]);
        Equal(MatchPhase.Ready, runtime.Snapshot.Phase);
        ReportGroupReady(runtime, "P1", true);
        ReportGroupReady(runtime, "P2", true);
        runtime.RequestStart();
        SubmitGroupFrame(runtime, groupSequence, 6_103_000, [0, 5, 10]);
        Equal(MatchPhase.Running, runtime.Snapshot.Phase);
        Equal(new PlayerId("P1"), runtime.Snapshot.Hunter);
        Equal(2, runtime.CurrentInfectionSeries!.CurrentRound);

        runtime.SetParticipantConnected("P2", false);
        Equal(MatchPhase.Finished, runtime.Snapshot.Phase);
        Equal(InfectionSeriesStatus.Aborted, runtime.CurrentInfectionSeries!.Status);
        Equal(1, runtime.CurrentInfectionSeries.CompletedRounds);
    }

    private static MatchSnapshot InfectionRoundSnapshot(
        ChaseAndTagRules rules,
        IReadOnlyList<string> roster,
        PlayerId initialHunter,
        TimeSpan score)
    {
        var players = roster.Select(participantId =>
        {
            var playerId = new PlayerId(participantId);
            var playerScore = playerId == initialHunter ? TimeSpan.Zero : score;
            return new PlayerStatisticsSnapshot(
                playerId,
                participantId,
                playerId == initialHunter ? PlayerRole.Hunter : PlayerRole.Evader,
                true,
                playerScore,
                playerScore,
                playerScore,
                TimeSpan.Zero,
                0,
                0,
                0,
                0,
                false,
                true);
        }).ToArray();
        return new MatchSnapshot(
            "INFECTION-SERIES",
            rules,
            MatchPhase.Finished,
            1,
            initialHunter,
            TimeSpan.Zero,
            score,
            rules.MatchDuration - score,
            PauseReason.None,
            MatchFinishReason.TimeLimit,
            MapId,
            players,
            players.OrderByDescending(player => player.TotalActiveEscape).ToArray())
        {
            Hunters = [initialHunter],
        };
    }

    private sealed class FixedInfectionHunterOrderSelector(IReadOnlyList<string> order)
        : IInfectionHunterOrderSelector
    {
        public int CallCount { get; private set; }

        public IReadOnlyList<string> SelectOrder(IReadOnlyList<string> participantIds)
        {
            CallCount++;
            return order.ToArray();
        }
    }
}
