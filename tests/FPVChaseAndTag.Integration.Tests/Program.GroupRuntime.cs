using System.Numerics;
using FPVChaseAndTag.Core.Gameplay;
using FPVChaseAndTag.Integration;
using FPVChaseAndTag.Networking.Protocol;
using FPVChaseAndTag.Networking.Timing;
using FPVChaseAndTag.Telemetry;

partial class Program
{
    static void GroupOptionsValidateRoster()
    {
        True(PrivateMatchGroupHostCoordinator.GroupRosterAssemblyTimeoutMicroseconds >
            PrivateMatchHostSession.ConnectionStageTimeoutMicroseconds);
        Equal(30L * 60L * 1_000_000L,
            PrivateMatchGroupHostCoordinator.GroupRosterAssemblyTimeoutMicroseconds);
        Equal(500_000L, PrivateMatchGroupHostCoordinator.GroupDiagnosticsIntervalMicroseconds);
        var three = GroupOptions(3, ChaseAndTagGameMode.Classic);
        var avatar = Convert.ToBase64String([0xFF, 0xD8, 0xFF, 0xD9]);
        three = three with
        {
            Participants =
            [
                three.Participants[0] with { AvatarBase64 = avatar },
                .. three.Participants.Skip(1),
            ],
            Rules = three.Rules with
            {
                ScoreGapEasyHunterEnabled = true,
                ScoreGapEasyHunterMaximumRadiusMeters = 4f,
                ScoreGapEasyHunterFullAssistGap = TimeSpan.FromSeconds(120),
                RearmDistanceMeters = 5f,
            },
        };
        three.Validate();
        Equal(2, three.RemoteParticipantIds.Count);
        Equal(avatar, three.ToConfiguration("P1").Participants[0].AvatarBase64);
        var roundTrip = PrivateMatchGroupOptions.FromConfiguration(three.ToConfiguration("P1"));
        Equal(avatar, roundTrip.Participants[0].AvatarBase64);
        Equal(true, roundTrip.Rules.ScoreGapEasyHunterEnabled);
        Equal(4f, roundTrip.Rules.ScoreGapEasyHunterMaximumRadiusMeters);
        Equal(TimeSpan.FromSeconds(120), roundTrip.Rules.ScoreGapEasyHunterFullAssistGap);

        GroupOptions(8, ChaseAndTagGameMode.Infection).Validate();
        Throws<ArgumentOutOfRangeException>(() => GroupOptions(1, ChaseAndTagGameMode.Classic).Validate());
        Throws<ArgumentOutOfRangeException>(() => GroupOptions(9, ChaseAndTagGameMode.Classic).Validate());

        var duplicate = GroupOptions(3, ChaseAndTagGameMode.Classic) with
        {
            Participants =
            [
                new("HOST", "Host"),
                new("P1", "One"),
                new("P1", "Two"),
            ],
        };
        Throws<ArgumentException>(duplicate.Validate);
    }

    static void GroupRuntimeRequiresEveryParticipant()
    {
        False(PrivateMatchGroupHostCoordinator.ShouldTerminateForParticipantLoss(
            rosterInitialized: false,
            authenticatedPlayers: 1,
            configuredPlayers: 2));
        False(PrivateMatchGroupHostCoordinator.ShouldTerminateForParticipantLoss(
            rosterInitialized: true,
            authenticatedPlayers: 2,
            configuredPlayers: 2));
        True(PrivateMatchGroupHostCoordinator.ShouldTerminateForParticipantLoss(
            rosterInitialized: true,
            authenticatedPlayers: 1,
            configuredPlayers: 2));
        var options = GroupOptions(3, ChaseAndTagGameMode.Classic);
        var clocks = GroupClocks(options);
        var runtime = new PrivateMatchGroupHostRuntime(options, clocks);
        runtime.SetParticipantConnected("P1", true);
        runtime.ReportHostReady(true);
        ReportGroupReady(runtime, "P1", true);

        Equal(false, runtime.AllParticipantsConnected);
        Equal(false, runtime.ReadyToStart);
        runtime.SetParticipantConnected("P2", true);
        ReportGroupReady(runtime, "P2", true);
        SubmitGroupFrame(runtime, 1, 1_000, [0f, 5f, 10f]);
        ReportGroupReady(runtime, "P1", true);
        ReportGroupReady(runtime, "P2", true);
        Equal(true, runtime.AllParticipantsConnected);
        Equal(true, runtime.ClocksSynchronized);
        Equal(true, runtime.ClockFairnessReady);
        Equal(true, runtime.ReadyToStart);

        runtime.RequestStart();
        SubmitGroupFrame(runtime, 2, 2_000, [0f, 5f, 10f]);
        Equal(MatchPhase.Running, runtime.Snapshot.Phase);
        Equal(3, runtime.CreateAuthoritativeState().Players.Count);

        runtime.SetParticipantConnected("P2", false);
        Equal(MatchPhase.Finished, runtime.Snapshot.Phase);
        Equal(false, runtime.AllParticipantsConnected);
    }

    static void GroupRuntimeAppliesInfectionImmediately()
    {
        var options = GroupOptions(3, ChaseAndTagGameMode.Infection);
        var runtime = new PrivateMatchGroupHostRuntime(options, GroupClocks(options));
        runtime.SetParticipantConnected("P1", true);
        runtime.SetParticipantConnected("P2", true);
        runtime.ReportHostReady(true);
        ReportGroupReady(runtime, "P1", true);
        ReportGroupReady(runtime, "P2", true);
        SubmitGroupFrame(runtime, 1, 1_000, [0f, 5f, 10f]);
        ReportGroupReady(runtime, "P1", true);
        ReportGroupReady(runtime, "P2", true);
        runtime.RequestStart();
        SubmitGroupFrame(runtime, 2, 2_000, [0f, 5f, 10f]);
        Equal(MatchPhase.Running, runtime.Snapshot.Phase);

        // One separated running frame arms the initial pair gates. Contact on
        // the next synchronized interval must mutate roles in that same call.
        SubmitGroupFrame(runtime, 3, 3_000, [0f, 5f, 10f]);
        SubmitGroupFrame(runtime, 4, 4_000, [5f, 5f, 10f]);
        var firstCapture = runtime.Snapshot;
        Equal(MatchPhase.Running, firstCapture.Phase);
        Equal(2, firstCapture.Hunters.Count);
        True(firstCapture.Hunters.Any(player => player.Value == "HOST"));
        True(firstCapture.Hunters.Any(player => player.Value == "P1"));

        SubmitGroupFrame(runtime, 5, 5_000, [5f, 10f, 10f]);
        var completed = runtime.Snapshot;
        Equal(MatchPhase.Finished, completed.Phase);
        Equal(3, completed.Hunters.Count);
        Equal(1, runtime.CreateAuthoritativeState().LastEvent?.CaptureCountDelta ?? 0);
    }

    static void GroupRuntimeWritesBoundedDiagnosticJournal()
    {
        using var scope = new TemporaryDiagnosticDirectory();
        using var trace = new PrivateMatchDiagnosticTrace(new PrivateMatchDiagnosticTraceOptions
        {
            Capacity = 128,
            MaximumSerializedBytes = 64 * 1024,
            JournalDirectory = scope.Path,
            MaximumJournalBytes = 2 * 1024 * 1024,
            JournalSegmentBytes = 64 * 1024,
        });
        trace.SetSessionContext("host", SessionId, "GROUP-MATCH");
        var options = GroupOptions(3, ChaseAndTagGameMode.Infection);
        var runtime = new PrivateMatchGroupHostRuntime(
            options,
            GroupClocks(options),
            diagnostics: trace);
        runtime.SetParticipantConnected("P1", true);
        runtime.SetParticipantConnected("P2", true);
        runtime.ReportHostReady(true);
        ReportGroupReady(runtime, "P1", true);
        ReportGroupReady(runtime, "P2", true);
        SubmitGroupFrame(runtime, 1, 1_000, [0f, 5f, 10f]);
        ReportGroupReady(runtime, "P1", true);
        ReportGroupReady(runtime, "P2", true);
        runtime.RequestStart();
        SubmitGroupFrame(runtime, 2, 2_000, [0f, 5f, 10f]);
        SubmitGroupFrame(runtime, 3, 3_000, [0f, 5f, 10f]);
        SubmitGroupFrame(runtime, 4, 4_000, [5f, 5f, 10f]);
        _ = runtime.CreateAuthoritativeState();

        var entries = trace.Snapshot();
        True(entries.Any(value => value.Category == PrivateMatchDiagnosticCategory.Telemetry));
        True(entries.Any(value => value.Category == PrivateMatchDiagnosticCategory.Synchronization));
        True(entries.Any(value => value.Category == PrivateMatchDiagnosticCategory.Capture));
        True(entries.Any(value => value.Category == PrivateMatchDiagnosticCategory.Match));
        True(trace.UsesTemporaryJournal);
        True(trace.ExportEntryCount >= entries.Count);
        var json = trace.ToJson();
        False(json.Contains(SessionId, StringComparison.Ordinal));
        False(json.Contains("Pilot 1", StringComparison.Ordinal));
        False(json.Contains("GROUP-MATCH", StringComparison.Ordinal));
    }

    static void GroupClientBindsRosterAndPeerIdentity()
    {
        var options = GroupOptions(3, ChaseAndTagGameMode.Classic);
        var configuration = options.ToConfiguration("P1");
        var roundTrip = PrivateMatchGroupOptions.FromConfiguration(configuration);
        Equal(3, roundTrip.Participants.Count);
        var client = new PrivateMatchGroupClientRuntime(configuration);
        Equal("P1", client.LocalParticipantId);
        var sample = GroupSample(1, 2) with
        {
            RotationDegrees = new Vector3(-12, 45, 8),
            OrientationValid = true,
        };
        var outbound = client.CreateTelemetry(sample, 1_000);
        Equal("P1", outbound.ParticipantId);
        Equal(true, outbound.OrientationValid);
        Equal(45f, outbound.YawDegrees);

        var remote = new GroupTelemetryUpdateMessage(
            SessionId,
            "P2",
            1,
            1_100,
            3,
            0,
            0,
            true,
            MapId,
            1,
            PositionBoundary.None,
            true,
            1,
            2,
            3);
        True(client.TryApplyRemoteTelemetry(remote));
        False(client.TryApplyRemoteTelemetry(remote));
        True(client.TryApplyRemoteTelemetry(remote with { ParticipantId = "P1", Sequence = 2 }));

        var profile = new DroneProfileUpdateMessage(
            SessionId,
            "P2",
            "drone-v1-0123456789abcdef01234567",
            "Air 75 II Racing",
            1);
        True(client.TryApplyDroneProfile(profile));
        False(client.TryApplyDroneProfile(profile));
        var enrichedProfile = profile with
        {
            ThumbnailPng = [1, 2, 3, 4],
            ThumbnailSha256 = new string('a', 64),
        };
        True(client.TryApplyDroneProfile(enrichedProfile));
        False(client.TryApplyDroneProfile(enrichedProfile));
        False(client.TryApplyDroneProfile(profile with
        {
            DisplayName = "Incoherent rename",
            ThumbnailPng = [5],
            ThumbnailSha256 = new string('b', 64),
        }));
        False(client.TryApplyDroneProfile(profile with { ProfileGeneration = 0 }));
        True(client.TryApplyDroneProfile(profile with
        {
            ProfileGeneration = 2,
            DroneId = "drone-v2-0123456789abcdef01234567",
            DisplayName = "Air 75 III Racing",
        }));
        True(PrivateMatchGroupHostCoordinator.CanAcceptDroneProfileUpdate(profile, enrichedProfile));
        False(PrivateMatchGroupHostCoordinator.CanAcceptDroneProfileUpdate(enrichedProfile, enrichedProfile));
        False(PrivateMatchGroupHostCoordinator.CanAcceptDroneProfileUpdate(
            profile,
            enrichedProfile with { DroneId = "different-0123456789abcdef01234567" }));
        True(PrivateMatchGroupHostCoordinator.IsMessageBoundToAuthenticatedPeer(
            "P2", SessionId, "GROUP-MATCH", profile));
        False(PrivateMatchGroupHostCoordinator.IsMessageBoundToAuthenticatedPeer(
            "P1",
            SessionId,
            "GROUP-MATCH",
            profile));
        False(PrivateMatchGroupHostCoordinator.IsMessageBoundToAuthenticatedPeer(
            "P2",
            SessionId,
            "GROUP-MATCH",
            new ReadyUpdateMessage(SessionId, "P1", true, true, MapId, 1)));
        True(PrivateMatchGroupHostCoordinator.IsMessageBoundToAuthenticatedPeer(
            "P2",
            SessionId,
            "GROUP-MATCH",
            new TimeSyncRequestMessage(1_000)));
        False(PrivateMatchGroupHostCoordinator.IsMessageBoundToAuthenticatedPeer(
            "P2",
            SessionId,
            "GROUP-MATCH",
            new ReadyUpdateMessage(
                "ffffffffffffffffffffffffffffffff",
                "P2",
                true,
                true,
                MapId,
                1)));
        False(PrivateMatchGroupHostCoordinator.IsMessageBoundToAuthenticatedPeer(
            "P2",
            SessionId,
            "GROUP-MATCH",
            profile with { SessionId = "ffffffffffffffffffffffffffffffff" }));

        var latency = PrivateMatchGroupHostCoordinator.BuildGroupLatencyUpdate(
            SessionId,
            5_000,
            "HOST",
            ["P1", "P2"],
            new Dictionary<string, int?>(StringComparer.Ordinal)
            {
                ["P1"] = 20,
                ["P2"] = 40,
            });
        Equal(30, latency.Participants.Single(value => value.ParticipantId == "HOST")
            .RoundTripToHostMilliseconds);
        True(client.TryApplyLatency(latency));
        False(client.TryApplyLatency(latency));
        False(client.TryApplyLatency(latency with
        {
            SessionId = "ffffffffffffffffffffffffffffffff",
            HostTimestampMicroseconds = 6_000,
        }));
        False(client.TryApplyLatency(latency with
        {
            HostTimestampMicroseconds = 6_000,
            Participants =
            [
                new("HOST", 30),
                new("P1", 20),
                new("P1", 40),
            ],
        }));
    }

    static void GroupClientKeepsSessionThroughCountdownPause()
    {
        var baseOptions = GroupOptions(2, ChaseAndTagGameMode.Classic);
        var options = baseOptions with
        {
            Rules = baseOptions.Rules with
            {
                InitialCountdown = TimeSpan.FromSeconds(3),
                MatchDuration = TimeSpan.FromMinutes(5),
            },
        };
        var client = new PrivateMatchGroupClientRuntime(options.ToConfiguration("P1"));
        AuthoritativePlayerState[] players =
        [
            new("HOST", "Host", PlayerRole.Hunter, 0, 0, 0, 0, 0),
            new("P1", "Pilot 1", PlayerRole.Evader, 0, 0, 0, 0, 0),
        ];
        var countdown = new AuthoritativeState(
            options.MatchId,
            1_182,
            MatchPhase.Countdown,
            "HOST",
            TimeSpan.FromSeconds(3).Ticks,
            0,
            TimeSpan.FromMinutes(5).Ticks,
            MapId,
            players,
            new AuthoritativeEvent(
                "countdown-1182",
                1_182,
                GameEventKind.CountdownStarted,
                "HOST",
                null),
            3_000_000);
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

        True(client.TryApply(new StateUpdateMessage(countdown, true), out var countdownError), countdownError);
        True(client.TryApply(new StateUpdateMessage(paused, false), out var pausedError), pausedError);
        True(client.TryApply(new StateUpdateMessage(running, false), out var runningError), runningError);
        Equal(MatchPhase.Running, client.CurrentState?.Phase);
    }

    static void GroupRematchRequiresFreshQuorum()
    {
        var options = GroupOptions(3, ChaseAndTagGameMode.Classic);
        var runtime = StartGroupRound(options);
        runtime.Finish();
        var finishedVersion = runtime.Snapshot.StateVersion;

        True(runtime.ResetForRematch());
        False(runtime.ResetForRematch());
        Equal(MatchPhase.Lobby, runtime.Snapshot.Phase);
        True(runtime.Snapshot.StateVersion > finishedVersion);
        True(runtime.AllParticipantsConnected);
        True(runtime.ClocksSynchronized);
        False(runtime.ReadyToStart);

        // Replay guards survive the buffer reset.
        False(runtime.SubmitRemoteTelemetry(new TelemetryMessage(
            SessionId,
            "P1",
            2,
            2_500,
            5,
            0,
            0,
            IsValid: true,
            MapId,
            SessionEpoch: 1,
            TrajectoryGeneration: 1,
            PositionBoundary.None), 2_500, out var replayError));
        True(replayError.Contains("duplicate", StringComparison.Ordinal));

        runtime.ReportHostReady(true);
        ReportGroupReady(runtime, "P1", true);
        ReportGroupReady(runtime, "P2", true);
        False(runtime.ReadyToStart);
        SubmitGroupFrame(runtime, 3, 3_000, [0f, 5f, 10f]);
        True(runtime.ReadyToStart);

        runtime.RequestStart();
        SubmitGroupFrame(runtime, 4, 4_000, [0f, 5f, 10f]);
        Equal(MatchPhase.Running, runtime.Snapshot.Phase);
    }

    static void GroupRematchAppliesSafeConfiguration()
    {
        var options = GroupOptions(3, ChaseAndTagGameMode.Classic);
        var runtime = StartGroupRound(options);
        runtime.Finish();
        True(runtime.ResetForRematch());

        var rematchRules = options.Rules with
        {
            GameMode = ChaseAndTagGameMode.Infection,
            CaptureRadiusMeters = 1.25f,
            PlayerCaptureRadii =
            [
                new(new PlayerId("HOST"), 1.5f),
                new(new PlayerId("P1"), 2f),
                new(new PlayerId("P2"), 2.5f),
            ],
            EasyHunterEnabled = true,
            EasyHunterMaximumRadiusMeters = 4f,
            EasyHunterRampDuration = TimeSpan.FromSeconds(12),
            RearmDistanceMeters = 5f,
        };
        True(runtime.UpdateConfiguration(rematchRules, "P2", 15));
        Equal(3, runtime.Configuration.Participants.Count);
        Equal(3, runtime.Configuration.Rules.MaximumPlayers);
        Equal(ChaseAndTagGameMode.Infection, runtime.Configuration.Rules.GameMode);
        Equal("P2", runtime.Configuration.InitialHunterId);
        Equal(15, runtime.Configuration.RematchAutoReturnSeconds);
        Equal(2.5f, runtime.Configuration.Rules.PlayerCaptureRadii.Single(value =>
            value.PlayerId.Value == "P2").CaptureRadiusMeters);

        runtime.ReportHostReady(true);
        ReportGroupReady(runtime, "P1", true);
        ReportGroupReady(runtime, "P2", true);
        SubmitGroupFrame(runtime, 3, 3_000, [0f, 5f, 10f]);
        ReportGroupReady(runtime, "P1", true);
        ReportGroupReady(runtime, "P2", true);
        runtime.RequestStart();
        SubmitGroupFrame(runtime, 4, 4_000, [0f, 5f, 10f]);
        Equal(MatchPhase.Running, runtime.Snapshot.Phase);
        True(runtime.Snapshot.Hunters.Any(value => value.Value == "P2"));
    }

    static void GroupClientPreservesRematchGuards()
    {
        var options = GroupOptions(3, ChaseAndTagGameMode.Classic);
        var host = StartGroupRound(options);
        var client = new PrivateMatchGroupClientRuntime(options.ToConfiguration("P1"));
        var profile = new DroneProfileUpdateMessage(
            SessionId,
            "P2",
            "drone-v1-0123456789abcdef01234567",
            "Air 75 II Racing",
            1);
        True(client.TryApplyDroneProfile(profile));
        var latency = PrivateMatchGroupHostCoordinator.BuildGroupLatencyUpdate(
            SessionId,
            9_000,
            "HOST",
            ["P1", "P2"],
            new Dictionary<string, int?>(StringComparer.Ordinal)
            {
                ["P1"] = 20,
                ["P2"] = 40,
            });
        True(client.TryApplyLatency(latency));
        var remote = new GroupTelemetryUpdateMessage(
            SessionId,
            "P2",
            10,
            10_000,
            3,
            0,
            0,
            true,
            MapId,
            1,
            PositionBoundary.None,
            true,
            0,
            90,
            0);
        True(client.TryApplyRemoteTelemetry(remote));

        host.Finish();
        var finished = host.CreateAuthoritativeState();
        True(client.TryApply(new StateUpdateMessage(finished, true), out var finishedError), finishedError);
        True(host.ResetForRematch());
        var rematchRules = options.Rules with
        {
            GameMode = ChaseAndTagGameMode.Infection,
            EasyHunterEnabled = true,
            EasyHunterMaximumRadiusMeters = 2f,
            RearmDistanceMeters = 3f,
        };
        True(host.UpdateConfiguration(rematchRules, "P2", 15));
        var lobby = host.CreateAuthoritativeState();

        // A state on the expiring channel may arrive before its reliable
        // personalized configuration; it must not advance the replica.
        False(client.TryApply(new StateUpdateMessage(lobby, false), out var prematureError));
        True(prematureError.Contains("game mode", StringComparison.Ordinal));
        True(client.TryApplyConfiguration(host.Configuration.ToConfiguration("P1"), out var configError), configError);
        Equal(ChaseAndTagGameMode.Infection, client.Configuration.Rules.GameMode);
        True(client.TryApply(new StateUpdateMessage(lobby, true), out var lobbyError), lobbyError);
        Equal(MatchPhase.Lobby, client.CurrentState?.Phase);
        True(client.DroneProfiles.ContainsKey("P2"));
        Equal(latency, client.Latency);
        Equal(0, client.RemoteTelemetry.Count);
        False(client.CreateReadyUpdate(true).TelemetryValid);
        False(client.TryApplyRemoteTelemetry(remote));
        True(client.TryApplyRemoteTelemetry(remote with
        {
            Sequence = 11,
            HostTimestampMicroseconds = 11_000,
        }));

        False(client.TryApply(new StateUpdateMessage(lobby, false), out var duplicateError));
        True(duplicateError.Contains("duplicate", StringComparison.Ordinal));

        var changedRoster = host.Configuration.ToConfiguration("P1") with
        {
            Participants =
            [
                new("HOST", "Host"),
                new("P1", "Pilot 1"),
                new("P3", "Hostile replacement"),
            ],
            InitialHunterId = "P1",
            PlayerCaptureRadii = [],
        };
        False(client.TryApplyConfiguration(changedRoster, out var rosterError));
        True(rosterError.Contains("roster", StringComparison.Ordinal));
    }

    static void GroupRematchInvalidatesStartAcknowledgement()
    {
        const ulong previousRequestId = 41;
        var nextRequestId = PrivateMatchGroupHostCoordinator.InvalidateStartRequestId(previousRequestId);
        Equal(42UL, nextRequestId);
        False(PrivateMatchGroupHostCoordinator.IsCurrentStartReadinessAcknowledgement(
            new StartReadinessAcknowledgementMessage("GROUP-MATCH", previousRequestId),
            "GROUP-MATCH",
            startRequested: true,
            nextRequestId));
        True(PrivateMatchGroupHostCoordinator.IsCurrentStartReadinessAcknowledgement(
            new StartReadinessAcknowledgementMessage("GROUP-MATCH", nextRequestId),
            "GROUP-MATCH",
            startRequested: true,
            nextRequestId));
        False(PrivateMatchGroupHostCoordinator.IsCurrentStartReadinessAcknowledgement(
            new StartReadinessAcknowledgementMessage("GROUP-MATCH", nextRequestId),
            "GROUP-MATCH",
            startRequested: false,
            nextRequestId));
    }

    static PrivateMatchGroupHostRuntime StartGroupRound(PrivateMatchGroupOptions options)
    {
        var runtime = new PrivateMatchGroupHostRuntime(options, GroupClocks(options));
        foreach (var participantId in options.RemoteParticipantIds)
        {
            runtime.SetParticipantConnected(participantId, true);
        }
        runtime.ReportHostReady(true);
        foreach (var participantId in options.RemoteParticipantIds)
        {
            ReportGroupReady(runtime, participantId, true);
        }
        SubmitGroupFrame(
            runtime,
            1,
            1_000,
            Enumerable.Range(0, options.Participants.Count).Select(index => index * 5f).ToArray());
        foreach (var participantId in options.RemoteParticipantIds)
        {
            ReportGroupReady(runtime, participantId, true);
        }
        runtime.RequestStart();
        SubmitGroupFrame(
            runtime,
            2,
            2_000,
            Enumerable.Range(0, options.Participants.Count).Select(index => index * 5f).ToArray());
        Equal(MatchPhase.Running, runtime.Snapshot.Phase);
        return runtime;
    }

    static PrivateMatchGroupOptions GroupOptions(int count, ChaseAndTagGameMode mode)
    {
        var participants = Enumerable.Range(0, count)
            .Select(index => index == 0
                ? new PrivateMatchGroupParticipant("HOST", "Host")
                : new PrivateMatchGroupParticipant($"P{index}", $"Pilot {index}"))
            .ToArray();
        return new PrivateMatchGroupOptions
        {
            SessionId = SessionId,
            MatchId = "GROUP-MATCH",
            HostParticipantId = "HOST",
            Participants = participants,
            InitialHunterId = "HOST",
            Rules = new ChaseAndTagRules
            {
                GameMode = mode,
                CaptureRadiusMeters = 0.5f,
                RecaptureProtection = TimeSpan.Zero,
                RearmDistanceMeters = 1f,
                InitialCountdown = TimeSpan.Zero,
                MatchDuration = TimeSpan.FromMinutes(1),
                MaximumPlayers = count,
            },
        };
    }

    static Dictionary<string, ClockSyncEstimator> GroupClocks(PrivateMatchGroupOptions options) =>
        options.RemoteParticipantIds.ToDictionary(
            participantId => participantId,
            _ => SynchronizedClock(),
            StringComparer.Ordinal);

    static void ReportGroupReady(
        PrivateMatchGroupHostRuntime runtime,
        string participantId,
        bool isReady) => runtime.ReportParticipantReady(new ReadyUpdateMessage(
            SessionId,
            participantId,
            isReady,
            TelemetryValid: true,
            MapId,
            SessionEpoch: 1));

    static void SubmitGroupFrame(
        PrivateMatchGroupHostRuntime runtime,
        ulong sequence,
        long timestamp,
        float[] positions)
    {
        True(runtime.SubmitLocalTelemetry(
            GroupSample((uint)sequence, positions[0]),
            timestamp,
            out var hostError), hostError);
        for (var index = 1; index < positions.Length; index++)
        {
            True(runtime.SubmitRemoteTelemetry(new TelemetryMessage(
                SessionId,
                $"P{index}",
                sequence,
                timestamp,
                positions[index],
                0,
                0,
                IsValid: true,
                MapId,
                SessionEpoch: 1,
                TrajectoryGeneration: 1,
                PositionBoundary.None), timestamp, out var remoteError), remoteError);
        }
        Equal(SynchronizedFrameStatus.Ready, runtime.Advance(timestamp));
    }

    static TelemetrySample GroupSample(uint sequence, float x) => new(
        SessionEpoch: 1,
        Sequence: sequence,
        SpawnGeneration: 1,
        ReceivedTimestamp: (long)sequence * 1_000,
        PositionMeters: new Vector3(x, 0, 0),
        VelocityMetersPerSecond: Vector3.Zero,
        MapId,
        PositionValid: true,
        IsSimulation: false,
        TelemetryDiscontinuity.None);
}
