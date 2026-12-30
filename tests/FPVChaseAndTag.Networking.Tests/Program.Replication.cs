using System.Buffers.Binary;
using System.Net;
using System.Net.Sockets;
using System.Numerics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using FPVChaseAndTag.Core.Gameplay;
using FPVChaseAndTag.Networking.Protocol;
using FPVChaseAndTag.Networking.Replication;
using FPVChaseAndTag.Networking.Security;
using FPVChaseAndTag.Networking.Telemetry;
using FPVChaseAndTag.Networking.Testing;
using FPVChaseAndTag.Networking.Timing;
using FPVChaseAndTag.Networking.Transport;
using Valve.Sockets;

partial class Program
{
    static void ReplicaRejectsOldVersions()
    {
        var replica = new AuthoritativeStateReplica("MATCH");
        Assert.True(replica.TryApply(NewState(2), out _));
        Assert.False(replica.TryApply(NewState(2), out _));
        Assert.False(replica.TryApply(NewState(1), out _));
    }

    static void ReplicaRejectsAnotherMatch()
    {
        var replica = new AuthoritativeStateReplica("MATCH");
        Assert.False(replica.TryApply(NewState(1) with { MatchId = "OTHER" }, out _));
    }

    static void IncoherentHunterRolesAreRejected()
    {
        var state = NewState(1) with
        {
            Players =
            [
                new("HOST", "Host", PlayerRole.Evader, 0, 0, 100, 0, 0),
                new("CLIENT", "Client", PlayerRole.Evader, 100, 0, 0, 0, 0),
            ],
        };
        var encoded = ProtocolCodec.Encode(new StateUpdateMessage(state), 1, ProtocolChannel.ReliableControl);
        Assert.False(ProtocolCodec.TryDecode(encoded, out _, out _));

        var replica = new AuthoritativeStateReplica("MATCH");
        Assert.False(replica.TryApply(state, out _));

        var infection = NewState(2) with
        {
            GameMode = ChaseAndTagGameMode.Infection,
            Hunter = "CLIENT",
            Players =
            [
                new AuthoritativePlayerState("HOST", "Host", PlayerRole.Hunter, 0, 0, 100, 1, 0)
                {
                    RoundEscapeTicks = 0,
                    SeriesTotalEscapeTicks = 0,
                },
                new AuthoritativePlayerState("CLIENT", "Client", PlayerRole.Hunter, 100, 0, 0, 0, 1)
                {
                    RoundEscapeTicks = 100,
                    SeriesTotalEscapeTicks = 100,
                },
            ],
            Hunters = ["HOST", "CLIENT"],
            InfectionSeries = new AuthoritativeInfectionSeriesState(
                ["HOST", "CLIENT"],
                CurrentRound: 1,
                CompletedRounds: 0,
                TotalRounds: 2,
                Status: InfectionSeriesStatus.InProgress,
                IntermissionRemainingTicks: 0,
                PreparingNextRound: false),
            LastEvent = new AuthoritativeEvent(
                "infection-batch-2",
                2,
                GameEventKind.Capture,
                null,
                null)
            {
                CaptureCountDelta = 2,
            },
        };
        Assert.True(ProtocolCodec.TryDecode(
            ProtocolCodec.Encode(
                new StateUpdateMessage(infection),
                2,
                ProtocolChannel.ReliableControl),
            out _,
            out var infectionError), infectionError);
        Assert.True(replica.TryApply(infection, out infectionError), infectionError);
        Assert.Equal(2, replica.CaptureCount);

        var mismatched = infection with { Hunters = ["HOST"] };
        Assert.False(ProtocolCodec.TryDecode(
            ProtocolCodec.Encode(
                new StateUpdateMessage(mismatched),
                3,
                ProtocolChannel.ReliableControl),
            out _,
            out _));
    }

    static void ReplicaDeduplicatesEvents()
    {
        var replica = new AuthoritativeStateReplica("MATCH");
        var gameEvent = new AuthoritativeEvent("event-1", 1, GameEventKind.Capture, "HOST", "CLIENT");
        Assert.True(replica.TryApply(NewState(1) with { LastEvent = gameEvent }, out _));
        Assert.True(replica.TryApply(NewState(2) with { LastEvent = gameEvent }, out _));
        Assert.Equal(1, replica.Events.Count);
    }

    static void InfectionSeriesProtocolAndReplicaAreStrict()
    {
        var active = InfectionState(
            version: 10,
            phase: MatchPhase.Running,
            currentRound: 1,
            completedRounds: 0,
            hostRoundTicks: 0,
            clientRoundTicks: 100,
            hostTotalTicks: 0,
            clientTotalTicks: 100);
        Assert.True(Decodes(active, 10));

        Assert.False(Decodes(active with
        {
            InfectionSeries = active.InfectionSeries! with { HunterOrder = ["HOST", "HOST"] },
        }, 11));
        Assert.False(Decodes(active with
        {
            InfectionSeries = active.InfectionSeries! with { HunterOrder = ["HOST", "UNKNOWN"] },
        }, 12));
        Assert.False(Decodes(active with
        {
            InfectionSeries = active.InfectionSeries! with { TotalRounds = 8 },
        }, 13));
        Assert.False(Decodes(active with
        {
            InfectionSeries = active.InfectionSeries! with
            {
                CompletedRounds = 1,
                IntermissionRemainingTicks = TimeSpan.FromSeconds(3).Ticks,
                PreparingNextRound = true,
            },
            Phase = MatchPhase.Finished,
        }, 14));
        Assert.False(Decodes(active with
        {
            InfectionSeries = active.InfectionSeries! with
            {
                CompletedRounds = 1,
                IntermissionRemainingTicks = TimeSpan.FromSeconds(31).Ticks,
            },
            Phase = MatchPhase.Finished,
        }, 15));
        Assert.False(Decodes(active with
        {
            GameMode = ChaseAndTagGameMode.Classic,
        }, 16));

        var replica = new AuthoritativeStateReplica("MATCH");
        Assert.True(replica.TryApply(active, out var error), $"active: {error}");
        Assert.False(replica.TryApply(InfectionState(
            version: 11,
            phase: MatchPhase.Running,
            currentRound: 1,
            completedRounds: 0,
            hostRoundTicks: 0,
            clientRoundTicks: 90,
            hostTotalTicks: 0,
            clientTotalTicks: 90), out _));

        var intermission = InfectionState(
            version: 11,
            phase: MatchPhase.Finished,
            currentRound: 1,
            completedRounds: 1,
            hostRoundTicks: 0,
            clientRoundTicks: 100,
            hostTotalTicks: 0,
            clientTotalTicks: 100,
            intermissionTicks: TimeSpan.FromSeconds(10).Ticks);
        Assert.True(replica.TryApply(intermission, out error), $"intermission: {error}");
        Assert.True(replica.TryApply(intermission with
        {
            StateVersion = 12,
            InfectionSeries = intermission.InfectionSeries! with
            {
                IntermissionRemainingTicks = TimeSpan.FromSeconds(9).Ticks,
            },
        }, out error), $"intermission countdown: {error}");
        Assert.False(replica.TryApply(intermission with
        {
            StateVersion = 13,
            InfectionSeries = intermission.InfectionSeries! with
            {
                IntermissionRemainingTicks = TimeSpan.FromSeconds(10).Ticks,
            },
        }, out _));

        var preparing = InfectionState(
            version: 13,
            phase: MatchPhase.Ready,
            currentRound: 1,
            completedRounds: 1,
            hostRoundTicks: 0,
            clientRoundTicks: 0,
            hostTotalTicks: 0,
            clientTotalTicks: 100,
            preparing: true);
        Assert.True(replica.TryApply(preparing, out error), $"preparing: {error}");
        Assert.False(replica.TryApply(preparing with
        {
            StateVersion = 14,
            InfectionSeries = preparing.InfectionSeries! with { PreparingNextRound = false },
        }, out _));

        var roundTwo = InfectionState(
            version: 14,
            phase: MatchPhase.Running,
            currentRound: 2,
            completedRounds: 1,
            hostRoundTicks: 50,
            clientRoundTicks: 0,
            hostTotalTicks: 50,
            clientTotalTicks: 100);
        Assert.True(replica.TryApply(roundTwo, out error), $"round two: {error}");

        var jumpReplica = new AuthoritativeStateReplica("MATCH");
        Assert.True(jumpReplica.TryApply(active, out error), $"jump baseline: {error}");
        var jumped = InfectionState(
            version: 11,
            phase: MatchPhase.Running,
            currentRound: 3,
            completedRounds: 2,
            hostRoundTicks: 0,
            clientRoundTicks: 40,
            hostTotalTicks: 50,
            clientTotalTicks: 140);
        Assert.False(jumpReplica.TryApply(jumped, out _));

        static bool Decodes(AuthoritativeState state, ulong sequence) =>
            ProtocolCodec.TryDecode(
                ProtocolCodec.Encode(
                    new StateUpdateMessage(state),
                    sequence,
                    ProtocolChannel.ReliableControl),
                out _,
                out _);
    }

    private static AuthoritativeState InfectionState(
        ulong version,
        MatchPhase phase,
        int currentRound,
        int completedRounds,
        long hostRoundTicks,
        long clientRoundTicks,
        long hostTotalTicks,
        long clientTotalTicks,
        long intermissionTicks = 0,
        bool preparing = false)
    {
        var currentHunter = currentRound % 2 == 1 ? "HOST" : "CLIENT";
        var assignsRoles = phase is not (MatchPhase.Lobby or MatchPhase.Ready);
        return NewState(version) with
        {
            Phase = phase,
            GameMode = ChaseAndTagGameMode.Infection,
            Hunter = assignsRoles ? currentHunter : null,
            Hunters = assignsRoles ? [currentHunter] : [],
            Players =
            [
                new AuthoritativePlayerState(
                    "HOST",
                    "Host",
                    assignsRoles && currentHunter == "HOST" ? PlayerRole.Hunter : PlayerRole.Evader,
                    0,
                    0,
                    0,
                    0,
                    0)
                {
                    RoundEscapeTicks = hostRoundTicks,
                    SeriesTotalEscapeTicks = hostTotalTicks,
                },
                new AuthoritativePlayerState(
                    "CLIENT",
                    "Client",
                    assignsRoles && currentHunter == "CLIENT" ? PlayerRole.Hunter : PlayerRole.Evader,
                    0,
                    0,
                    0,
                    0,
                    0)
                {
                    RoundEscapeTicks = clientRoundTicks,
                    SeriesTotalEscapeTicks = clientTotalTicks,
                },
            ],
            InfectionSeries = new AuthoritativeInfectionSeriesState(
                ["HOST", "CLIENT"],
                currentRound,
                completedRounds,
                TotalRounds: 4,
                Status: InfectionSeriesStatus.InProgress,
                IntermissionRemainingTicks: intermissionTicks,
                PreparingNextRound: preparing),
            LastEvent = null,
            HostTimelineTimestampMicroseconds = checked((long)version * 1_000),
        };
    }

    static void ReplicaStartsRematchWithFreshEventHistory()
    {
        var replica = new AuthoritativeStateReplica("MATCH");
        var finishedEvent = new AuthoritativeEvent("event-9", 9, GameEventKind.Finished, null, null);
        var finished = NewState(9) with
        {
            Phase = MatchPhase.Finished,
            LastEvent = finishedEvent,
        };
        Assert.True(replica.TryApply(finished, out var finishedError), finishedError);
        Assert.Equal(1, replica.Events.Count);

        var lobby = NewState(10) with
        {
            Phase = MatchPhase.Lobby,
            Hunter = null,
            MapId = null,
            Players =
            [
                new("HOST", "Host", PlayerRole.Evader, 0, 0, 0, 0, 0),
                new("CLIENT", "Client", PlayerRole.Evader, 0, 0, 0, 0, 0),
            ],
            LastEvent = null,
        };
        Assert.True(replica.TryApply(lobby, out var lobbyError), lobbyError);
        Assert.Equal(0, replica.Events.Count);
        Assert.Equal(MatchPhase.Lobby, replica.Current!.Phase);
        Assert.Equal(10UL, replica.Current.StateVersion);
    }

    static void ReplicaAcceptsCountdownPauseRecovery()
    {
        var replica = new AuthoritativeStateReplica("MATCH");
        var countdown = NewState(1_182) with
        {
            Phase = MatchPhase.Countdown,
            CountdownRemainingTicks = TimeSpan.FromSeconds(3).Ticks,
            RunningElapsedTicks = 0,
            MatchRemainingTicks = TimeSpan.FromMinutes(5).Ticks,
            LastEvent = new AuthoritativeEvent(
                "countdown-1182",
                1_182,
                GameEventKind.CountdownStarted,
                "HOST",
                null),
            HostTimelineTimestampMicroseconds = 3_000_000,
        };
        var paused = countdown with
        {
            StateVersion = 1_184,
            Phase = MatchPhase.Paused,
            LastEvent = new AuthoritativeEvent(
                "paused-1184",
                1_184,
                GameEventKind.Paused,
                null,
                null),
            HostTimelineTimestampMicroseconds = 6_000_001,
        };
        var running = paused with
        {
            StateVersion = 1_186,
            Phase = MatchPhase.Running,
            CountdownRemainingTicks = 0,
            LastEvent = new AuthoritativeEvent(
                "resumed-1186",
                1_186,
                GameEventKind.Resumed,
                null,
                null),
            HostTimelineTimestampMicroseconds = 6_001_000,
        };

        Assert.True(replica.TryApply(countdown, out var countdownError), countdownError);
        Assert.True(replica.TryApply(paused, out var pausedError), pausedError);
        Assert.True(replica.TryApply(running, out var runningError), runningError);

        var countdownResumeReplica = new AuthoritativeStateReplica("MATCH");
        Assert.True(countdownResumeReplica.TryApply(countdown, out countdownError), countdownError);
        Assert.True(countdownResumeReplica.TryApply(paused, out pausedError), pausedError);
        Assert.True(countdownResumeReplica.TryApply(countdown with
        {
            StateVersion = 1_185,
            CountdownRemainingTicks = TimeSpan.FromSeconds(2).Ticks,
            LastEvent = new AuthoritativeEvent(
                "resumed-countdown-1185",
                1_185,
                GameEventKind.Resumed,
                null,
                null),
            HostTimelineTimestampMicroseconds = 6_000_500,
        }, out var countdownResumeError), countdownResumeError);

        var lobbyReplica = new AuthoritativeStateReplica("MATCH");
        var lobby = NewState(1) with
        {
            Phase = MatchPhase.Lobby,
            Hunter = null,
            MapId = null,
            Players =
            [
                new("HOST", "Host", PlayerRole.Evader, 0, 0, 0, 0, 0),
                new("CLIENT", "Client", PlayerRole.Evader, 0, 0, 0, 0, 0),
            ],
            LastEvent = null,
        };
        Assert.True(lobbyReplica.TryApply(lobby, out var lobbyError), lobbyError);
        Assert.False(lobbyReplica.TryApply(paused with { StateVersion = 2 }, out _));

        var runningPauseReplica = new AuthoritativeStateReplica("MATCH");
        Assert.True(runningPauseReplica.TryApply(NewState(1), out runningError), runningError);
        Assert.True(runningPauseReplica.TryApply(paused with
        {
            StateVersion = 2,
            CountdownRemainingTicks = 0,
        }, out pausedError), pausedError);
        Assert.False(runningPauseReplica.TryApply(countdown with
        {
            StateVersion = 3,
            CountdownRemainingTicks = TimeSpan.FromSeconds(2).Ticks,
            HostTimelineTimestampMicroseconds = 6_000_500,
        }, out _));
    }

}
