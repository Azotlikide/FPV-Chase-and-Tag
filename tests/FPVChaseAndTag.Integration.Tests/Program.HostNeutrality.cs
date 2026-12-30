using FPVChaseAndTag.Core.Gameplay;
using FPVChaseAndTag.Integration;
using FPVChaseAndTag.Networking.Protocol;
using FPVChaseAndTag.Networking.Timing;

partial class Program
{
    static void BufferGridIsHostAssignmentNeutral()
    {
        var first = ReplayUnionGrid(physicalAIsHost: true);
        var swapped = ReplayUnionGrid(physicalAIsHost: false);

        Equal(4, first.Count);
        Equal(first.Count, swapped.Count);
        var expected = new[]
        {
            (Timestamp: 30_000L, PhysicalAX: 6f, PhysicalBX: 7f),
            (Timestamp: 40_000L, PhysicalAX: 8f, PhysicalBX: 6f),
            (Timestamp: 60_000L, PhysicalAX: 4f, PhysicalBX: 4f),
            (Timestamp: 80_000L, PhysicalAX: 0f, PhysicalBX: 8f),
        };
        for (var index = 0; index < first.Count; index++)
        {
            Equal(expected[index], first[index]);
            Equal(first[index].Timestamp, swapped[index].Timestamp);
            Equal(first[index].PhysicalAX, swapped[index].PhysicalAX);
            Equal(first[index].PhysicalBX, swapped[index].PhysicalBX);
        }
    }

    static void BufferRejectsOverlongInterpolation()
    {
        var exact = Buffer();
        Add(exact, "HOST", 1, 0, -5);
        Add(exact, "CLIENT", 1, 0, 5);
        Equal(SynchronizedFrameStatus.Ready, exact.TryBuildFrame(0, out _));
        Add(exact, "HOST", 2, SynchronizedTelemetryBuffer.MaximumInterpolationSpanMicroseconds, -4);
        Add(exact, "CLIENT", 2, SynchronizedTelemetryBuffer.MaximumInterpolationSpanMicroseconds, 4);
        Equal(SynchronizedFrameStatus.Ready, exact.TryBuildFrame(
            SynchronizedTelemetryBuffer.MaximumInterpolationSpanMicroseconds,
            out var exactFrame));
        True(exactFrame.Positions.All(position => position.Boundary == PositionBoundary.None));

        var over = Buffer();
        Add(over, "HOST", 1, 0, -5);
        Add(over, "CLIENT", 1, 0, 5);
        Equal(SynchronizedFrameStatus.Ready, over.TryBuildFrame(0, out _));
        Add(over, "HOST", 2, SynchronizedTelemetryBuffer.MaximumInterpolationSpanMicroseconds + 1, -4);
        Add(over, "CLIENT", 2, SynchronizedTelemetryBuffer.MaximumInterpolationSpanMicroseconds + 1, 4);
        Equal(SynchronizedFrameStatus.Ready, over.TryBuildFrame(
            SynchronizedTelemetryBuffer.MaximumInterpolationSpanMicroseconds + 1,
            out var frame));
        True(frame.Positions.All(position => position.Boundary == PositionBoundary.Gap));
    }

    static void BufferRejectsNormalizedSequenceHole()
    {
        var buffer = Buffer();
        Add(buffer, "HOST", 1, 0, -5);
        Add(buffer, "CLIENT", 1, 0, 5);
        Equal(SynchronizedFrameStatus.Ready, buffer.TryBuildFrame(0, out _));

        Add(buffer, "HOST", 3, 10_000, -4);
        Add(buffer, "CLIENT", 2, 10_000, 4);
        Equal(SynchronizedFrameStatus.Ready, buffer.TryBuildFrame(10_000, out var frame));
        Equal(PositionBoundary.Gap,
            frame.Positions.Single(position => position.PlayerId.Value == "HOST").Boundary);
    }

    static void RuntimeCaptureIsHostAssignmentNeutral()
    {
        var hostHunter = ReplayCapture(
            physicalAIsHost: true,
            initialHunterId: PrivateMatchOptions.HostParticipantId,
            hostStart: -5,
            clientStart: 5,
            hostEnd: 5,
            clientEnd: -5);
        var clientHunter = ReplayCapture(
            physicalAIsHost: false,
            initialHunterId: PrivateMatchOptions.ClientParticipantId,
            hostStart: 5,
            clientStart: -5,
            hostEnd: -5,
            clientEnd: 5);

        Equal(hostHunter, clientHunter);

        var asymmetricHost = ReplayAsymmetricCapture(physicalAIsHost: true);
        var asymmetricClient = ReplayAsymmetricCapture(physicalAIsHost: false);
        Equal(asymmetricHost, asymmetricClient);

        var shortCadenceHost = ReplayShortCadenceCapture(physicalAIsHost: true);
        var shortCadenceClient = ReplayShortCadenceCapture(physicalAIsHost: false);
        Equal(shortCadenceHost, shortCadenceClient);
    }

    static void RuntimeRejectsStaleClockMapping()
    {
        var runtime = Runtime(out _);
        runtime.ReportClientReady(new ReadyUpdateMessage(SessionId, "CLIENT", true, true, MapId, 1));
        runtime.RequestStart();
        SubmitPair(runtime, 1, 1_000, -5, 5);
        Equal(MatchPhase.Running, runtime.Snapshot.Phase);

        var exactBoundary = 1_000 + PrivateMatchHostRuntime.MaximumClockMappingAgeMicroseconds;
        Equal(SynchronizedFrameStatus.Stale, runtime.Advance(exactBoundary));
        Equal(true, runtime.ClockFairnessReady);
        Equal(SynchronizedFrameStatus.FairnessGateClosed, runtime.Advance(exactBoundary + 1));
        Equal(MatchPhase.Paused, runtime.Snapshot.Phase);
        Equal(false, runtime.ClockFairnessReady);
    }

    static void RuntimeRejectsCriticalClockRoundTrip()
    {
        var clock = new ClockSyncEstimator();
        for (var index = 0; index < 4; index++)
        {
            True(clock.TryAddSample(0, 125_000, 125_000, 250_000, out _));
        }
        var runtime = new PrivateMatchHostRuntime(Options(), clock);
        runtime.ReportHostReady(true);
        True(runtime.SubmitLocalTelemetry(Sample(1, -5), 125_000, out var localError), localError);
        False(runtime.SubmitClientTelemetry(Remote(1, 125_000, 5, MapId), 125_000, out _));
        Equal(SynchronizedFrameStatus.FairnessGateClosed, runtime.Advance(125_000));
        Equal(false, runtime.ReadyToStart);
    }

    static void RuntimeBoundsClockUncertaintyAndRecovers()
    {
        var poisoned = new ClockSyncEstimator();
        for (var index = 0; index < 3; index++)
        {
            var shift = index * 1_000_000L;
            True(poisoned.TryAddSample(shift, shift + 200_000, shift + 200_000, shift + 200_000, out _));
        }
        True(poisoned.TryAddSample(3_000_000, 3_005_000, 3_005_000, 3_010_000, out _));
        True(poisoned.LatestOffsetUncertaintyMicroseconds >
            PrivateMatchHostRuntime.MaximumFairOffsetUncertaintyMicroseconds);
        var poisonedRuntime = new PrivateMatchHostRuntime(Options(), poisoned);
        Equal(SynchronizedFrameStatus.FairnessGateClosed, poisonedRuntime.Advance(3_005_000));

        var acceptedBoundary = SymmetricClock(200_000);
        var acceptedRuntime = new PrivateMatchHostRuntime(Options(), acceptedBoundary);
        acceptedRuntime.ReportHostReady(true);
        acceptedRuntime.ReportClientReady(
            new ReadyUpdateMessage(SessionId, "CLIENT", true, true, MapId, 1));
        True(acceptedRuntime.SubmitLocalTelemetry(Sample(1, -5), 100_000, out var localError), localError);
        True(acceptedRuntime.SubmitClientTelemetry(Remote(1, 0, 5, MapId), 100_000, out var remoteError), remoteError);
        Equal(true, acceptedRuntime.ClockFairnessReady);

        var rejectedBoundary = SymmetricClock(200_002);
        var rejectedRuntime = new PrivateMatchHostRuntime(Options(), rejectedBoundary);
        rejectedRuntime.ReportHostReady(true);
        rejectedRuntime.ReportClientReady(
            new ReadyUpdateMessage(SessionId, "CLIENT", true, true, MapId, 1));
        True(rejectedRuntime.SubmitLocalTelemetry(Sample(1, -5), 100_001, out localError), localError);
        False(rejectedRuntime.SubmitClientTelemetry(Remote(1, 0, 5, MapId), 100_001, out _));
        Equal(false, rejectedRuntime.ClockFairnessReady);

        var runtime = Runtime(out var clock);
        runtime.ReportClientReady(new ReadyUpdateMessage(SessionId, "CLIENT", true, true, MapId, 1));
        runtime.RequestStart();
        SubmitPair(runtime, 1, 1_000, -5, 5);
        var staleAt = 1_000 + PrivateMatchHostRuntime.MaximumClockMappingAgeMicroseconds + 1;
        Equal(SynchronizedFrameStatus.FairnessGateClosed, runtime.Advance(staleAt));
        True(clock.TryAddSample(staleAt, staleAt, staleAt, staleAt, out _));
        Equal(SynchronizedFrameStatus.Stale, runtime.Advance(staleAt));
        Equal(true, runtime.ClockFairnessReady);
    }

    static void RuntimeDrainsUnionGridInOneAdvance()
    {
        var runtime = Runtime(out _);
        runtime.ReportClientReady(new ReadyUpdateMessage(SessionId, "CLIENT", true, true, MapId, 1));
        runtime.RequestStart();
        SubmitPair(runtime, 1, 1_000, -5, 5);

        const int sampleCount = 60;
        long lastHostTimestamp = 0;
        long lastClientTimestamp = 0;
        for (var index = 1; index <= sampleCount; index++)
        {
            lastHostTimestamp = 1_000 + index * 16_000L;
            lastClientTimestamp = lastHostTimestamp + 8_000;
            True(runtime.SubmitLocalTelemetry(
                Sample((uint)(index + 1), -5),
                lastHostTimestamp,
                out var localError), localError);
            True(runtime.SubmitClientTelemetry(
                Remote((ulong)(index + 1), lastClientTimestamp, 5, MapId),
                lastClientTimestamp,
                out var remoteError), remoteError);
        }

        Equal(SynchronizedFrameStatus.Ready, runtime.Advance(lastClientTimestamp));
        Equal(lastHostTimestamp, runtime.CreateAuthoritativeState().HostTimelineTimestampMicroseconds);
    }

    static void RuntimeStopsDrainWhenMatchFinishes()
    {
        var options = Options();
        var runtime = new PrivateMatchHostRuntime(
            options with
            {
                Rules = options.Rules with { MatchDuration = TimeSpan.FromSeconds(1) },
            },
            SynchronizedClock());
        runtime.ReportHostReady(true);
        runtime.ReportClientReady(new ReadyUpdateMessage(SessionId, "CLIENT", true, true, MapId, 1));
        runtime.RequestStart();
        SubmitPair(runtime, 1, 1_000, -5, 5);

        const int bufferedFrameCount = 11;
        for (var index = 1; index <= bufferedFrameCount; index++)
        {
            var timestamp = 1_000 + index * 100_000L;
            True(runtime.SubmitLocalTelemetry(
                Sample((uint)(index + 1), -5),
                timestamp,
                out var localError), localError);
            True(runtime.SubmitClientTelemetry(
                Remote((ulong)(index + 1), timestamp, 5, MapId),
                timestamp,
                out var remoteError), remoteError);
        }

        const long finalBufferedTimestamp = 1_101_000;
        const long finishTimestamp = 1_001_000;
        Equal(SynchronizedFrameStatus.Ready, runtime.Advance(finalBufferedTimestamp));
        Equal(MatchPhase.Finished, runtime.Snapshot.Phase);
        Equal(MatchFinishReason.TimeLimit, runtime.Snapshot.FinishReason);
        Equal(finishTimestamp, runtime.CreateAuthoritativeState().HostTimelineTimestampMicroseconds);

        // The post-finish frame remains buffered until ResetForRematch clears
        // it, so a later caller tick must also remain non-throwing.
        Equal(SynchronizedFrameStatus.Ready, runtime.Advance(finalBufferedTimestamp));
        Equal(finishTimestamp, runtime.CreateAuthoritativeState().HostTimelineTimestampMicroseconds);
    }

    static void ClientAvailabilityCannotReviveStaleTelemetry()
    {
        var runtime = Runtime(out _);
        runtime.ReportClientReady(new ReadyUpdateMessage(SessionId, "CLIENT", true, true, MapId, 1));
        Equal(false, runtime.ReadyToStart);

        runtime.RequestStart();
        SubmitPair(runtime, 1, 1_000, -5, 5);
        Equal(MatchPhase.Running, runtime.Snapshot.Phase);

        runtime.ReportClientReady(
            new ReadyUpdateMessage(SessionId, "CLIENT", true, true, MapId + "/Other", 2),
            hostNowMicroseconds: 2_000);
        Equal(MatchPhase.Paused, runtime.Snapshot.Phase);
        Equal(false, runtime.ReadyToStart);
    }

    static void RuntimeRejectsSourceSequenceHoles()
    {
        foreach (var hostHasHole in new[] { true, false })
        {
            var runtime = Runtime(out _);
            runtime.ReportClientReady(new ReadyUpdateMessage(SessionId, "CLIENT", true, true, MapId, 1));
            runtime.RequestStart();
            SubmitPair(runtime, 1, 1_000, -5, 5);

            var hostSequence = hostHasHole ? 3u : 2u;
            var clientSequence = hostHasHole ? 2UL : 3UL;
            True(runtime.SubmitLocalTelemetry(
                Sample(hostSequence, 5),
                101_000,
                out var localError), localError);
            True(runtime.SubmitClientTelemetry(
                Remote(clientSequence, 101_000, -5, MapId),
                101_000,
                out var remoteError), remoteError);
            Equal(SynchronizedFrameStatus.Ready, runtime.Advance(101_000));
            Equal(MatchPhase.Paused, runtime.Snapshot.Phase);
            Equal(0, runtime.CaptureCount);
        }
    }

    static void RuntimeKeepsTimingAmbiguityPaused()
    {
        var runtime = new PrivateMatchHostRuntime(Options(), SymmetricClock(100_000));
        runtime.ReportHostReady(true);
        runtime.ReportClientReady(new ReadyUpdateMessage(SessionId, "CLIENT", true, true, MapId, 1));
        runtime.RequestStart();
        SubmitPair(runtime, 1, 100_000, -5, 5);
        Equal(MatchPhase.Running, runtime.Snapshot.Phase);

        SubmitPair(runtime, 2, 200_000, 5, -5);
        Equal(MatchPhase.Paused, runtime.Snapshot.Phase);
        Equal(TimeSpan.Zero, runtime.Snapshot.RunningElapsed);
        Equal(0, runtime.CaptureCount);
    }

    static void ClockRefreshCannotEraseBufferedUncertainty()
    {
        var clock = SymmetricClock(100_000);
        var runtime = new PrivateMatchHostRuntime(Options(), clock);
        runtime.ReportHostReady(true);
        runtime.ReportClientReady(new ReadyUpdateMessage(SessionId, "CLIENT", true, true, MapId, 1));
        runtime.RequestStart();
        SubmitPair(runtime, 1, 100_000, -5, 5);
        Equal(MatchPhase.Running, runtime.Snapshot.Phase);

        True(runtime.SubmitLocalTelemetry(Sample(2, 5), 200_000, out var localError), localError);
        True(runtime.SubmitClientTelemetry(
            Remote(2, 200_000, -5, MapId),
            200_000,
            out var remoteError), remoteError);
        True(clock.TryAddSample(200_000, 200_000, 200_000, 200_000, out _));
        Equal(0L, clock.LatestOffsetUncertaintyMicroseconds);

        Equal(SynchronizedFrameStatus.Ready, runtime.Advance(200_000));
        Equal(MatchPhase.Paused, runtime.Snapshot.Phase);
        Equal(0, runtime.CaptureCount);
    }

    static void ClientUnavailabilityPausesImmediately()
    {
        var runtime = Runtime(out _);
        runtime.ReportClientReady(new ReadyUpdateMessage(SessionId, "CLIENT", true, true, MapId, 1));
        runtime.RequestStart();
        SubmitPair(runtime, 1, 1_000, -5, 5);
        Equal(MatchPhase.Running, runtime.Snapshot.Phase);

        runtime.ReportClientReady(
            new ReadyUpdateMessage(SessionId, "CLIENT", true, false, null, 0),
            hostNowMicroseconds: 2_000);
        Equal(MatchPhase.Paused, runtime.Snapshot.Phase);
        Equal(false, runtime.ReadyToStart);

        False(runtime.SubmitClientTelemetry(
            Remote(2, 3_000, 5, MapId),
            3_000,
            out var lateError));
        Equal("telemetry availability is closed", lateError);
        True(runtime.SubmitLocalTelemetry(Sample(2, -5), 3_000, out var localError), localError);
        _ = runtime.Advance(3_000);
        Equal(MatchPhase.Paused, runtime.Snapshot.Phase);
        Equal(0, runtime.CaptureCount);

        runtime.ReportClientReady(
            new ReadyUpdateMessage(SessionId, "CLIENT", true, true, MapId, 1),
            hostNowMicroseconds: 4_000);
        True(runtime.SubmitLocalTelemetry(Sample(3, -5), 4_000, out localError), localError);
        True(runtime.SubmitClientTelemetry(
            Remote(3, 4_000, 5, MapId),
            4_000,
            out var remoteError), remoteError);
        _ = runtime.Advance(4_000);
        Equal(MatchPhase.Paused, runtime.Snapshot.Phase);

        True(runtime.SubmitLocalTelemetry(Sample(4, -5), 5_000, out localError), localError);
        True(runtime.SubmitClientTelemetry(
            Remote(4, 5_000, 5, MapId),
            5_000,
            out remoteError), remoteError);
        _ = runtime.Advance(5_000);
        Equal(MatchPhase.Running, runtime.Snapshot.Phase);

        var mappedAhead = Runtime(out _);
        mappedAhead.ReportClientReady(new ReadyUpdateMessage(SessionId, "CLIENT", true, true, MapId, 1));
        mappedAhead.RequestStart();
        SubmitPair(mappedAhead, 1, 101_000, -5, 5);
        Equal(MatchPhase.Running, mappedAhead.Snapshot.Phase);
        mappedAhead.ReportClientReady(
            new ReadyUpdateMessage(SessionId, "CLIENT", true, false, null, 0),
            hostNowMicroseconds: 100_000);
        Equal(MatchPhase.Paused, mappedAhead.Snapshot.Phase);
    }

    private static List<(long Timestamp, float PhysicalAX, float PhysicalBX)> ReplayUnionGrid(
        bool physicalAIsHost)
    {
        var buffer = Buffer();
        AddPhysical(buffer, physicalAIsHost, "A", 1, 0, 0);
        AddPhysical(buffer, physicalAIsHost, "B", 1, 0, 10);
        Equal(SynchronizedFrameStatus.Ready, buffer.TryBuildFrame(0, out _));

        AddPhysical(buffer, physicalAIsHost, "A", 2, 40_000, 8);
        AddPhysical(buffer, physicalAIsHost, "A", 3, 80_000, 0);
        AddPhysical(buffer, physicalAIsHost, "B", 2, 30_000, 7);
        AddPhysical(buffer, physicalAIsHost, "B", 3, 60_000, 4);
        AddPhysical(buffer, physicalAIsHost, "B", 4, 90_000, 10);

        var frames = new List<(long, float, float)>();
        while (buffer.TryBuildFrame(90_000, out var frame) == SynchronizedFrameStatus.Ready)
        {
            var hostX = frame.Positions.Single(position => position.PlayerId.Value == "HOST").PositionMeters.X;
            var clientX = frame.Positions.Single(position => position.PlayerId.Value == "CLIENT").PositionMeters.X;
            frames.Add(physicalAIsHost
                ? (frame.HostTimestampMicroseconds, hostX, clientX)
                : (frame.HostTimestampMicroseconds, clientX, hostX));
        }
        return frames;
    }

    private static void AddPhysical(
        SynchronizedTelemetryBuffer buffer,
        bool physicalAIsHost,
        string physical,
        ulong sequence,
        long timestamp,
        float x)
    {
        var isA = string.Equals(physical, "A", StringComparison.Ordinal);
        var player = isA == physicalAIsHost ? "HOST" : "CLIENT";
        Add(buffer, player, sequence, timestamp, x);
    }

    private static NeutralReplayResult ReplayCapture(
        bool physicalAIsHost,
        string initialHunterId,
        float hostStart,
        float clientStart,
        float hostEnd,
        float clientEnd)
    {
        var runtime = new PrivateMatchHostRuntime(
            Options() with { InitialHunterId = initialHunterId },
            SymmetricClock(2_000));
        runtime.ReportHostReady(true);
        runtime.ReportClientReady(new ReadyUpdateMessage(SessionId, "CLIENT", true, true, MapId, 1));
        runtime.RequestStart();
        SubmitPair(runtime, 1, 20_000, hostStart, clientStart);
        SubmitPair(runtime, 2, 120_000, hostEnd, clientEnd);
        return ProjectNeutralResult(runtime, physicalAIsHost);
    }

    private static NeutralReplayResult ReplayAsymmetricCapture(bool physicalAIsHost)
    {
        var initialHunter = physicalAIsHost
            ? PrivateMatchOptions.HostParticipantId
            : PrivateMatchOptions.ClientParticipantId;
        var runtime = new PrivateMatchHostRuntime(
            Options() with { InitialHunterId = initialHunter },
            SymmetricClock(2_000));
        runtime.ReportHostReady(true);
        runtime.ReportClientReady(new ReadyUpdateMessage(SessionId, "CLIENT", true, true, MapId, 1));
        runtime.RequestStart();
        SubmitPhysical(runtime, physicalAIsHost, physicalA: true, 1, 20_000, -5);
        SubmitPhysical(runtime, physicalAIsHost, physicalA: false, 1, 20_000, 5);
        Equal(SynchronizedFrameStatus.Ready, runtime.Advance(20_000));

        SubmitPhysical(runtime, physicalAIsHost, physicalA: true, 2, 50_000, -2);
        SubmitPhysical(runtime, physicalAIsHost, physicalA: true, 3, 90_000, 2);
        SubmitPhysical(runtime, physicalAIsHost, physicalA: true, 4, 120_000, 5);
        SubmitPhysical(runtime, physicalAIsHost, physicalA: false, 2, 60_000, 3);
        SubmitPhysical(runtime, physicalAIsHost, physicalA: false, 3, 120_000, -1);
        Equal(SynchronizedFrameStatus.Ready, runtime.Advance(120_000));
        return ProjectNeutralResult(runtime, physicalAIsHost);
    }

    private static NeutralReplayResult ReplayShortCadenceCapture(bool physicalAIsHost)
    {
        var initialHunter = physicalAIsHost
            ? PrivateMatchOptions.HostParticipantId
            : PrivateMatchOptions.ClientParticipantId;
        var options = Options();
        var runtime = new PrivateMatchHostRuntime(
            options with
            {
                InitialHunterId = initialHunter,
                Rules = options.Rules with
                {
                    CaptureRadiusMeters = 2f,
                    RearmDistanceMeters = 2.5f,
                },
            },
            SymmetricClock(22_000));
        runtime.ReportHostReady(true);
        runtime.ReportClientReady(new ReadyUpdateMessage(SessionId, "CLIENT", true, true, MapId, 1));
        runtime.RequestStart();

        SubmitPhysical(runtime, physicalAIsHost, physicalA: true, 1, 101_000, -5);
        SubmitPhysical(runtime, physicalAIsHost, physicalA: false, 1, 101_000, 5);
        Equal(SynchronizedFrameStatus.Ready, runtime.Advance(101_000));

        // Reproduce the measured approximately 32 ms source cadence with the
        // streams staggered by 16 ms. The resulting union-grid intervals are
        // shorter than the measured 11 ms pairwise clock uncertainty doubled,
        // but the crossing is still well inside the conservative 2 m radius.
        SubmitPhysical(runtime, physicalAIsHost, physicalA: true, 2, 133_000, -2);
        SubmitPhysical(runtime, physicalAIsHost, physicalA: true, 3, 165_000, 2);
        SubmitPhysical(runtime, physicalAIsHost, physicalA: false, 2, 117_000, 4);
        SubmitPhysical(runtime, physicalAIsHost, physicalA: false, 3, 149_000, 0);
        SubmitPhysical(runtime, physicalAIsHost, physicalA: false, 4, 181_000, -4);
        Equal(SynchronizedFrameStatus.Ready, runtime.Advance(181_000));

        return ProjectNeutralResult(runtime, physicalAIsHost);
    }

    private static void SubmitPhysical(
        PrivateMatchHostRuntime runtime,
        bool physicalAIsHost,
        bool physicalA,
        ulong sequence,
        long timestamp,
        float x)
    {
        if (physicalA == physicalAIsHost)
        {
            True(runtime.SubmitLocalTelemetry(Sample((uint)sequence, x), timestamp, out var error), error);
        }
        else
        {
            True(runtime.SubmitClientTelemetry(Remote(sequence, timestamp, x, MapId), timestamp, out var error), error);
        }
    }

    private static NeutralReplayResult ProjectNeutralResult(
        PrivateMatchHostRuntime runtime,
        bool physicalAIsHost)
    {
        var capture = runtime.Events.Single(gameEvent => gameEvent.Kind == GameEventKind.Capture);
        var distance = float.Parse(
            capture.Detail.Split('=', 'm')[1],
            System.Globalization.CultureInfo.InvariantCulture);
        var snapshot = runtime.Snapshot;
        var physicalAId = physicalAIsHost
            ? PrivateMatchOptions.HostParticipantId
            : PrivateMatchOptions.ClientParticipantId;
        var physicalBId = physicalAIsHost
            ? PrivateMatchOptions.ClientParticipantId
            : PrivateMatchOptions.HostParticipantId;
        return new NeutralReplayResult(
            capture.HostTimestamp,
            distance,
            snapshot.Phase,
            ProjectStatistics(snapshot, physicalAId),
            ProjectStatistics(snapshot, physicalBId),
            string.Join('|', runtime.Events
                .Where(gameEvent => gameEvent.Kind is GameEventKind.MatchStarted or GameEventKind.Capture)
                .Select(gameEvent => string.Join(':',
                    gameEvent.Kind,
                    NormalizePhysicalId(gameEvent.Actor?.Value, physicalAId, physicalBId),
                    NormalizePhysicalId(gameEvent.Target?.Value, physicalAId, physicalBId),
                    gameEvent.HostTimestamp))));
    }

    private static NeutralStatistics ProjectStatistics(MatchSnapshot snapshot, string participantId)
    {
        var player = snapshot.Players.Single(item => item.PlayerId.Value == participantId);
        return new NeutralStatistics(
            player.Role,
            player.CurrentEscape,
            player.TotalActiveEscape,
            player.HunterTime,
            player.CapturesMade,
            player.CapturesSuffered,
            player.CompletedAttempts,
            player.InterruptedAttempts);
    }

    private static string NormalizePhysicalId(string? participantId, string physicalAId, string physicalBId) =>
        string.Equals(participantId, physicalAId, StringComparison.Ordinal)
            ? "A"
            : string.Equals(participantId, physicalBId, StringComparison.Ordinal)
                ? "B"
                : "-";

    private sealed record NeutralReplayResult(
        long CaptureTimestamp,
        float Distance,
        MatchPhase Phase,
        NeutralStatistics PhysicalA,
        NeutralStatistics PhysicalB,
        string Events);

    private sealed record NeutralStatistics(
        PlayerRole Role,
        TimeSpan CurrentEscape,
        TimeSpan TotalEscape,
        TimeSpan HunterTime,
        int CapturesMade,
        int CapturesSuffered,
        int CompletedAttempts,
        int InterruptedAttempts);

    private static ClockSyncEstimator SymmetricClock(long roundTripMicroseconds)
    {
        var clock = new ClockSyncEstimator();
        var half = roundTripMicroseconds / 2;
        for (var index = 0; index < 4; index++)
        {
            True(clock.TryAddSample(
                0,
                half,
                half,
                roundTripMicroseconds,
                out _));
        }
        return clock;
    }
}
