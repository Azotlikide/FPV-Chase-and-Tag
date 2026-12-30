using System.Numerics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using FPVChaseAndTag.Core.Gameplay;
using FPVChaseAndTag.Integration;
using FPVChaseAndTag.Networking.Protocol;
using FPVChaseAndTag.Networking.Security;
using FPVChaseAndTag.Networking.Timing;
using FPVChaseAndTag.Networking.Transport;
using FPVChaseAndTag.Telemetry;
using Valve.Sockets;

partial class Program
{
    static void ReadyIntentSynchronizesWithoutTelemetry()
    {
        var runtime = new PrivateMatchHostRuntime(Options(), SynchronizedClock());
        runtime.ReportHostReady(true);
        runtime.ReportClientReady(new ReadyUpdateMessage(SessionId, "CLIENT", true, false, null, 0));

        Equal(MatchPhase.Ready, runtime.Snapshot.Phase);
        Equal(true, runtime.Snapshot.Players.All(player => player.IsReady));
        Equal(false, runtime.ReadyToStart);

        var client = new PrivateMatchClientRuntime(Options());
        var update = client.CreateReadyUpdate(true);
        Equal(true, update.IsReady);
        Equal(false, update.TelemetryValid);
        Equal(null, update.MapId);
    }

    static void SecureJoinWaitsForHostSecurityVerification()
    {
        const string matchId = "match-0123456789abcdef";
        var join = new SecureJoinRequestMessage(
            SessionId,
            matchId,
            PrivateMatchOptions.ClientParticipantId,
            "Friend",
            ValidAvatar());
        var gate = new SecureJoinGate(SessionId, matchId);

        gate.Queue(join);
        False(gate.TryTake(securityVerified: false, out _));
        True(gate.TryTake(securityVerified: true, out var accepted));
        Equal(join, accepted);
        False(gate.TryTake(securityVerified: true, out _));

        var invalid = new SecureJoinRequestMessage(
            "abcdef0123456789abcdef0123456789",
            matchId,
            PrivateMatchOptions.ClientParticipantId,
            "Friend");
        Throws<InvalidOperationException>(() => gate.Queue(invalid));
    }

    static void LobbyConfigurationUpdatesBeforeStart()
    {
        var runtime = new PrivateMatchHostRuntime(Options(), SynchronizedClock());
        var updatedRules = Options().Rules with
        {
            CaptureRadiusMeters = 1.25f,
            RecaptureProtection = TimeSpan.FromSeconds(5),
            MatchDuration = TimeSpan.FromMinutes(3),
        };

        Equal(true, runtime.UpdateConfiguration(updatedRules, PrivateMatchOptions.ClientParticipantId, 25));
        Equal(1.25f, runtime.Snapshot.Rules.CaptureRadiusMeters);
        Equal(PrivateMatchOptions.ClientParticipantId, runtime.Configuration.InitialHunterId);
        Equal(25, runtime.Configuration.RematchAutoReturnSeconds);

        var client = new PrivateMatchClientRuntime(Options());
        client.UpdateConfiguration(runtime.Configuration);
        Equal(1.25f, client.Configuration.CaptureRadiusMeters);
        Equal(PrivateMatchOptions.ClientParticipantId, client.Configuration.InitialHunterId);
        Equal(25, client.Configuration.RematchAutoReturnSeconds);

        runtime.ReportHostReady(true);
        runtime.ReportClientReady(new ReadyUpdateMessage(SessionId, "CLIENT", true, false, null, 0));
        runtime.ReportClientReady(new ReadyUpdateMessage(SessionId, "CLIENT", true, true, MapId, 1));
        runtime.RequestStart();
        SubmitPair(runtime, 1, 1_000, -5, 5);
        Equal(MatchPhase.Running, runtime.Snapshot.Phase);
        Equal(false, runtime.UpdateConfiguration(updatedRules with { CaptureRadiusMeters = 1.5f }, PrivateMatchOptions.HostParticipantId));
    }

    static void HostResolvesRandomHunterAuthoritatively()
    {
        var selector = new FixedInitialHunterSelector(PrivateMatchOptions.ClientParticipantId);
        var runtime = new PrivateMatchHostRuntime(
            Options() with { InitialHunterId = PrivateMatchOptions.RandomHunterId },
            SynchronizedClock(),
            initialHunterSelector: selector);
        Equal(PrivateMatchOptions.RandomHunterId, runtime.Configuration.InitialHunterId);

        runtime.ReportHostReady(true);
        runtime.ReportClientReady(new ReadyUpdateMessage(SessionId, "CLIENT", true, true, MapId, 1));
        runtime.RequestStart();
        SubmitPair(runtime, 1, 1_000, -5, 5);

        Equal(new PlayerId(PrivateMatchOptions.ClientParticipantId), runtime.Snapshot.Hunter);
        Equal(1, selector.CallCount);
        Equal(
            string.Join('|', PrivateMatchOptions.HostParticipantId, PrivateMatchOptions.ClientParticipantId),
            string.Join('|', selector.LastCandidates));
        Throws<ArgumentException>(() => (Options() with { InitialHunterId = "Friend" }).Validate());
    }

    static void HostReadinessIsExplicit()
    {
        var runtime = new PrivateMatchHostRuntime(Options(), SynchronizedClock());
        runtime.ReportClientReady(new ReadyUpdateMessage(SessionId, "CLIENT", true, true, MapId, 1));
        runtime.RequestStart();
        SubmitPair(runtime, 1, 1_000, -5, 5);
        Equal(MatchPhase.Lobby, runtime.Snapshot.Phase);
        runtime.ReportHostReady(true);
        SubmitPair(runtime, 2, 2_000, -5, 5);
        Equal(MatchPhase.Running, runtime.Snapshot.Phase);
    }

    static void StartHandshakeRequiresScheduleAcknowledgement()
    {
        var synchronizer = new HostStartSynchronizer();
        Equal<StartReadinessProbeMessage?>(null, synchronizer.Tick("MATCH", 1_000, true, false));
        var probe = synchronizer.Tick("MATCH", 2_000, true, true);
        True(probe is not null);
        Equal<StartReadinessProbeMessage?>(null, synchronizer.Tick("MATCH", 2_500, true, true));

        var acknowledgement = new StartReadinessAcknowledgementMessage("MATCH", probe!.RequestId);
        True(synchronizer.TryCommit(
            acknowledgement,
            "MATCH",
            50_000,
            readyToStart: true,
            TimeSpan.FromSeconds(3),
            roundTripMilliseconds: 20,
            maximumJitterMicroseconds: 2_000,
            out var schedule));
        True(schedule.CountdownStartHostMicroseconds >=
            50_000 + HostStartSynchronizer.MinimumScheduleLeadMicroseconds);
        Equal(3_000_000L, schedule.RunningStartHostMicroseconds - schedule.CountdownStartHostMicroseconds);
        Equal<ulong?>(null, synchronizer.PendingRequestId);
        Equal<StartReadinessProbeMessage?>(null, synchronizer.Tick("MATCH", 60_000, true, true));

        False(synchronizer.TryConfirmSchedule(
            new StartScheduleAcknowledgementMessage("MATCH", schedule.RequestId + 1, schedule.CountdownStartHostMicroseconds),
            "MATCH",
            70_000,
            readyToStart: true,
            out _));
        True(synchronizer.TryConfirmSchedule(
            new StartScheduleAcknowledgementMessage("MATCH", schedule.RequestId, schedule.CountdownStartHostMicroseconds),
            "MATCH",
            80_000,
            readyToStart: true,
            out var committedStart));
        Equal(schedule.CountdownStartHostMicroseconds, committedStart);
        Equal<StartReadinessProbeMessage?>(null, synchronizer.Tick("MATCH", 90_000, true, true));

        synchronizer.Reset();
        var retryProbe = synchronizer.Tick("MATCH", 100_000, true, true);
        True(retryProbe is not null);
        True(synchronizer.TryCommit(
            new StartReadinessAcknowledgementMessage("MATCH", retryProbe!.RequestId),
            "MATCH",
            110_000,
            readyToStart: true,
            TimeSpan.FromSeconds(3),
            roundTripMilliseconds: 20,
            maximumJitterMicroseconds: 2_000,
            out var unconfirmedSchedule));
        var replacementProbe = synchronizer.Tick(
            "MATCH",
            unconfirmedSchedule.CountdownStartHostMicroseconds -
                HostStartSynchronizer.MinimumScheduleAcknowledgementLeadMicroseconds,
            true,
            true);
        True(replacementProbe is not null);
        True(replacementProbe!.RequestId > retryProbe.RequestId);
    }

    static void ClientValidatesAcknowledgedSchedule()
    {
        var synchronizer = new ClientStartSynchronizer();
        var probe = new StartReadinessProbeMessage("MATCH", 7);
        True(synchronizer.TryAcknowledge(probe, "MATCH", locallyReady: true, out var acknowledgement));
        Equal(7UL, acknowledgement.RequestId);

        var wrong = new StartScheduleMessage("MATCH", 8, 3_000_000, 6_000_000);
        False(synchronizer.TryAcceptSchedule(
            wrong,
            "MATCH",
            2_000_000,
            TimeSpan.FromSeconds(3),
            locallyReady: true,
            out _,
            out _));

        var expected = wrong with { RequestId = 7 };
        True(synchronizer.TryAcceptSchedule(
            expected,
            "MATCH",
            2_000_000,
            TimeSpan.FromSeconds(3),
            locallyReady: true,
            out var scheduleAcknowledgement,
            out var error), error);
        Equal(7UL, scheduleAcknowledgement.RequestId);
        Equal(expected.CountdownStartHostMicroseconds, scheduleAcknowledgement.CountdownStartHostMicroseconds);
    }

    static void RuntimeWaitsForScheduledStart()
    {
        var options = Options() with
        {
            Rules = Options().Rules with { InitialCountdown = TimeSpan.FromSeconds(3) },
        };
        var runtime = new PrivateMatchHostRuntime(options, SynchronizedClock());
        runtime.ReportHostReady(true);
        runtime.ReportClientReady(new ReadyUpdateMessage(SessionId, "CLIENT", true, true, MapId, 1));
        SubmitPair(runtime, 1, 1_000, -5, 5);
        Equal(MatchPhase.Ready, runtime.Snapshot.Phase);
        True(runtime.ScheduleStart(1_001_000));

        ulong sequence = 2;
        for (var timestamp = 101_000L; timestamp <= 901_000; timestamp += 100_000)
        {
            SubmitPair(runtime, sequence++, timestamp, -5, 5);
        }
        Equal(MatchPhase.Ready, runtime.Snapshot.Phase);
        SubmitPair(runtime, sequence++, 1_000_000, -5, 5);
        Equal(MatchPhase.Ready, runtime.Snapshot.Phase);
        SubmitPair(runtime, sequence++, 1_001_000, -5, 5);
        Equal(MatchPhase.Countdown, runtime.Snapshot.Phase);
        Equal(TimeSpan.FromSeconds(3), runtime.Snapshot.CountdownRemaining);
        for (var timestamp = 1_101_000L; timestamp <= 4_001_000; timestamp += 100_000)
        {
            SubmitPair(runtime, sequence++, timestamp, -5, 5);
        }
        Equal(MatchPhase.Running, runtime.Snapshot.Phase);
    }

    static void RuntimeCancelsScheduledStartWhenTelemetryStales()
    {
        var runtime = new PrivateMatchHostRuntime(Options(), SynchronizedClock());
        runtime.ReportHostReady(true);
        runtime.ReportClientReady(new ReadyUpdateMessage(SessionId, "CLIENT", true, true, MapId, 1));
        SubmitPair(runtime, 1, 1_000, -5, 5);
        Equal(MatchPhase.Ready, runtime.Snapshot.Phase);
        True(runtime.ScheduleStart(1_001_000));

        Equal(SynchronizedFrameStatus.Stale, runtime.Advance(600_001));
        SubmitPair(runtime, 2, 1_200_000, -5, 5);
        Equal(MatchPhase.Ready, runtime.Snapshot.Phase);
    }

}
