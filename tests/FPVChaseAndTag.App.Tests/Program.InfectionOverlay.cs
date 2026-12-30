using FPVChaseAndTag.App.ViewModels;
using FPVChaseAndTag.Core.Gameplay;
using FPVChaseAndTag.Integration;
using FPVChaseAndTag.Networking.Protocol;

partial class Program
{
    static void InfectionOverlaySeriesPresentationIsDeterministic()
    {
        var clock = new AppManualClock();
        using var viewModel = new OverlayViewModel(clock, enableTimer: false, TestLocalize);
        var lobbyReturns = 0;
        var readyRequests = 0;
        viewModel.BackToLobbyRequested += (_, _) => lobbyReturns++;
        viewModel.RematchReadyRequested += (_, _) => readyRequests++;

        var running = InfectionOverlayState(
            MatchPhase.Running,
            currentRound: 1,
            completedRounds: 0,
            InfectionSeriesStatus.InProgress,
            hostRoundSeconds: 0,
            clientRoundSeconds: 25,
            hostTotalSeconds: 0,
            clientTotalSeconds: 25,
            remainingSeconds: 150);
        viewModel.Apply(running, isHost: true, autoReturnSeconds: 10);
        Equal("02:30", viewModel.PersonalTime);
        Equal(string.Empty, viewModel.SecondaryTime);
        Equal("Round 1 / 2", viewModel.RoundText);
        Equal(true, viewModel.HasRoundIndicator);
        Equal("CLIENT", viewModel.Leaderboard[0].ParticipantId);
        Equal("00:25", viewModel.Leaderboard[0].TotalText);
        Equal("00:00", viewModel.Leaderboard[1].TotalText);

        var captured = running with
        {
            Players =
            [
                running.Players[0],
                running.Players[1] with
                {
                    Role = PlayerRole.Hunter,
                    RoundEscape = TimeSpan.FromSeconds(12),
                    SeriesTotalEscape = TimeSpan.FromSeconds(12),
                },
            ],
            MatchRemaining = TimeSpan.FromSeconds(120),
        };
        using var client = new OverlayViewModel(clock, enableTimer: false, TestLocalize);
        client.Apply(running, isHost: false);
        Equal(false, client.WasCaptured);
        client.Apply(captured, isHost: false);
        Equal(true, client.WasCaptured);
        viewModel.Apply(captured, isHost: true, autoReturnSeconds: 10);
        Equal(false, viewModel.WasCaptured);
        Equal("02:00", viewModel.PersonalTime);
        Equal("00:12", viewModel.Leaderboard[0].TotalText);
        Equal("#FF5263", viewModel.Leaderboard[0].LocalAccent);

        var intermission = InfectionOverlayState(
            MatchPhase.Finished,
            currentRound: 1,
            completedRounds: 1,
            InfectionSeriesStatus.InProgress,
            hostRoundSeconds: 0,
            clientRoundSeconds: 12,
            hostTotalSeconds: 0,
            clientTotalSeconds: 12,
            intermissionSeconds: 10);
        viewModel.Apply(intermission, isHost: true, autoReturnSeconds: 10);
        Equal(true, viewModel.IsResultsVisible);
        Equal(true, viewModel.IsIntermediateRound);
        Equal(false, viewModel.IsVictory || viewModel.IsDefeat || viewModel.IsDraw);
        Equal("Round complete", viewModel.ResultTitle);
        Equal("Round 1 of 2", viewModel.ResultRoundText);
        Equal("Continue", viewModel.ContinueText);
        Equal(false, viewModel.ShowFinalActions);
        Equal(true, viewModel.ShowIntermediateAction);
        Equal(false, viewModel.ShowResultReadiness);
        Equal(false, viewModel.RematchReadyCommand.CanExecute(null));
        Equal(false, viewModel.BackToLobbyCommand.CanExecute(null));
        Equal(0d, viewModel.AutoReturnProgress);
        Equal("CLIENT", viewModel.Results[0].ParticipantId);
        Equal("00:12", viewModel.Results[0].TimeText);

        clock.Advance(TimeSpan.FromSeconds(5));
        viewModel.AdvanceTimedStatesForTest();
        Equal(true, Math.Abs(0.5d - viewModel.AutoReturnProgress) < 0.001d);
        clock.Advance(TimeSpan.FromSeconds(5));
        viewModel.AdvanceTimedStatesForTest();
        Equal(1d, viewModel.AutoReturnProgress);
        Equal("Preparing next round…", viewModel.ContinueText);
        Equal(true, viewModel.IsResultsVisible);
        Equal(0, lobbyReturns);
        Equal(0, readyRequests);

        var preparing = intermission with
        {
            Phase = MatchPhase.Ready,
            InfectionSeries = intermission.InfectionSeries! with
            {
                IntermissionRemainingTicks = 0,
                PreparingNextRound = true,
            },
            Players = intermission.Players.Select(player => player with
            {
                Role = PlayerRole.Evader,
                RoundEscape = TimeSpan.Zero,
            }).ToArray(),
        };
        viewModel.Apply(preparing, isHost: true, autoReturnSeconds: 10);
        Equal("Preparing next round…", viewModel.ContinueText);
        Equal(true, viewModel.IsResultsVisible);

        var secondRound = InfectionOverlayState(
            MatchPhase.Running,
            currentRound: 2,
            completedRounds: 1,
            InfectionSeriesStatus.InProgress,
            hostRoundSeconds: 3,
            clientRoundSeconds: 0,
            hostTotalSeconds: 3,
            clientTotalSeconds: 12,
            remainingSeconds: 297);
        viewModel.Apply(secondRound, isHost: true, autoReturnSeconds: 10);
        Equal(false, viewModel.IsResultsVisible);
        Equal(false, viewModel.IsIntermediateRound);
        Equal("Round 2 / 2", viewModel.RoundText);

        var final = InfectionOverlayState(
            MatchPhase.Finished,
            currentRound: 2,
            completedRounds: 2,
            InfectionSeriesStatus.Complete,
            hostRoundSeconds: 30,
            clientRoundSeconds: 0,
            hostTotalSeconds: 30,
            clientTotalSeconds: 12);
        viewModel.Apply(final, isHost: true, autoReturnSeconds: 10);
        Equal(true, viewModel.IsResultsVisible);
        Equal(false, viewModel.IsIntermediateRound);
        Equal(true, viewModel.IsVictory);
        Equal(false, viewModel.IsDefeat || viewModel.IsDraw);
        Equal(true, viewModel.ShowFinalActions);
        Equal("00:30", viewModel.Results[0].TimeText);

        var draw = InfectionOverlayState(
            MatchPhase.Finished,
            currentRound: 2,
            completedRounds: 2,
            InfectionSeriesStatus.Complete,
            hostRoundSeconds: 12,
            clientRoundSeconds: 0,
            hostTotalSeconds: 12,
            clientTotalSeconds: 12);
        var drawSummary = OverlayViewModel.CreateResultSummary(draw, PrivateMatchOptions.HostParticipantId)
            ?? throw new InvalidOperationException("Expected final Infection draw.");
        Equal(OverlayMatchOutcome.Draw, drawSummary.Outcome);
    }

    static PrivateMatchStateSnapshot InfectionOverlayState(
        MatchPhase phase,
        int currentRound,
        int completedRounds,
        InfectionSeriesStatus status,
        double hostRoundSeconds,
        double clientRoundSeconds,
        double hostTotalSeconds,
        double clientTotalSeconds,
        double intermissionSeconds = 0,
        double remainingSeconds = 0)
    {
        var currentHunter = currentRound % 2 == 1
            ? PrivateMatchOptions.HostParticipantId
            : PrivateMatchOptions.ClientParticipantId;
        var assignsRoles = phase is not (MatchPhase.Lobby or MatchPhase.Ready);
        return new PrivateMatchStateSnapshot(
            phase,
            [
                new PrivateMatchPlayerSnapshot(
                    PrivateMatchOptions.HostParticipantId,
                    "Host",
                    true,
                    assignsRoles && currentHunter == PrivateMatchOptions.HostParticipantId
                        ? PlayerRole.Hunter
                        : PlayerRole.Evader,
                    TimeSpan.Zero,
                    TimeSpan.Zero,
                    TimeSpan.FromSeconds(999))
                {
                    RoundEscape = TimeSpan.FromSeconds(hostRoundSeconds),
                    SeriesTotalEscape = TimeSpan.FromSeconds(hostTotalSeconds),
                },
                new PrivateMatchPlayerSnapshot(
                    PrivateMatchOptions.ClientParticipantId,
                    "Client",
                    true,
                    assignsRoles && currentHunter == PrivateMatchOptions.ClientParticipantId
                        ? PlayerRole.Hunter
                        : PlayerRole.Evader,
                    TimeSpan.Zero,
                    TimeSpan.Zero,
                    TimeSpan.Zero)
                {
                    RoundEscape = TimeSpan.FromSeconds(clientRoundSeconds),
                    SeriesTotalEscape = TimeSpan.FromSeconds(clientTotalSeconds),
                },
            ],
            TimeSpan.Zero,
            TimeSpan.FromSeconds(300 - remainingSeconds),
            TimeSpan.FromSeconds(remainingSeconds),
            false,
            null)
        {
            GameMode = ChaseAndTagGameMode.Infection,
            Hunters = assignsRoles ? [currentHunter] : [],
            InfectionSeries = new AuthoritativeInfectionSeriesState(
                [PrivateMatchOptions.HostParticipantId, PrivateMatchOptions.ClientParticipantId],
                currentRound,
                completedRounds,
                TotalRounds: 2,
                Status: status,
                IntermissionRemainingTicks: TimeSpan.FromSeconds(intermissionSeconds).Ticks,
                PreparingNextRound: false),
        };
    }
}
