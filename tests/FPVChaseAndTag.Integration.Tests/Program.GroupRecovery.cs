// SIMULATION / DEMO. Deterministic impairment schedules, no transport or game.
using FPVChaseAndTag.Core.Gameplay;
using FPVChaseAndTag.Integration;
using FPVChaseAndTag.Networking.Protocol;

partial class Program
{
    private static void GroupRecoveryMatrix()
    {
        var runs = 0;
        var active = new List<long>();
        for (var count = 2; count <= 8; count++)
        {
            foreach (var drift in new[] { -80, 80 })
            {
                long? reference = null;
                for (var host = 0; host < 2; host++)
                {
                    for (var hunter = 0; hunter < 2; hunter++)
                    {
                        var scored = RunRecovery(TraceOptions(count, host, hunter), drift);
                        reference ??= scored;
                        Equal(reference.Value, scored);
                        active.Add(scored);
                        runs++;
                    }
                }
            }
        }
        Equal(56, runs);
        Console.WriteLine($"SIMULATION / DEMO | recovery={runs} drift=+/-80ppm pauses={runs * 2} " +
            $"false captures=0 rematches={runs} active us range={active.Min()}..{active.Max()}");
    }

    private static long RunRecovery(PrivateMatchGroupOptions options, int drift)
    {
        var remotes = options.RemoteParticipantIds;
        var clocks = remotes.ToDictionary(id => id, id => TraceClock(id, 2), StringComparer.Ordinal);
        var runtime = new PrivateMatchGroupHostRuntime(options, clocks);
        ReadyGroup(runtime);
        var delayed = default(TelemetryMessage);
        long elapsed = 0;
        for (uint step = 1; step <= 18; step++)
        {
            var source = TraceOrigin + (step - 1) * TraceInterval;
            var now = source + 12_000;
            if (step is 2 or 17)
            {
                True(runtime.ReadyToStart);
                runtime.RequestStart();
            }

            // Only the remote path jumps across the stationary host. Its
            // middle point is missing. A delayed copy cannot repair the gap.
            True(runtime.SubmitLocalTelemetry(GroupSample(step, 0), source, out var localError), localError);
            for (var slot = 0; slot < remotes.Count; slot++)
            {
                var id = remotes[slot];
                var remoteTime = source + ClockOrigin(id) + (source - TraceOrigin) * drift / 1_000_000;
                var x = slot == 0 ? step < 5 ? 4 : step == 5 ? 0 : -4 : 10 * (slot + 1);
                var message = new TelemetryMessage(SessionId, id, step, remoteTime, x, 0, 0,
                    true, MapId, 1, 1, PositionBoundary.None);
                if (step == 5 && slot == 0)
                {
                    delayed = message;
                    continue;
                }
                True(runtime.SubmitRemoteTelemetry(message, source + Transit(2, slot, step), out var error), error);
            }
            if (step == 6 && drift > 0)
            {
                False(runtime.SubmitRemoteTelemetry(delayed!, now, out var replay));
                True(replay.Contains("order", StringComparison.Ordinal));
            }
            _ = runtime.Advance(now);
            if (step == 9)
            {
                Equal(MatchPhase.Running, runtime.Snapshot.Phase);
                var before = runtime.Snapshot.RunningElapsed;
                runtime.ReportParticipantReady(new ReadyUpdateMessage(
                    SessionId, remotes[0], true, false, null, 0), now);
                Equal(MatchPhase.Paused, runtime.Snapshot.Phase);
                ReportGroupReady(runtime, remotes[0], true);
                Equal(MatchPhase.Paused, runtime.Snapshot.Phase);
                Equal(before, runtime.Snapshot.RunningElapsed);
            }
            if (step == 14)
            {
                Equal(MatchPhase.Running, runtime.Snapshot.Phase);
                Equal(2, runtime.Events.Count(item => item.Kind == GameEventKind.Paused));
                Equal(2, runtime.Events.Count(item => item.Kind == GameEventKind.Resumed));
                Equal(0, runtime.Events.Count(item => item.Kind == GameEventKind.Capture));
                runtime.Finish();
                var final = runtime.Snapshot;
                elapsed = final.RunningElapsed.Ticks / 10;
                True(elapsed > 0 && elapsed < 12 * TraceInterval);
                var tied = final.Ranking.Where(item => item.Role == PlayerRole.Evader).ToArray();
                True(tied.All(item => item.TotalActiveEscape == final.RunningElapsed));
                True(tied.Select(item => item.PlayerId.Value).SequenceEqual(
                    tied.Select(item => item.PlayerId.Value).Order(StringComparer.Ordinal)));
                True(runtime.ResetForRematch());
                False(runtime.ReadyToStart);
                Equal(0, runtime.Events.Count);
                Equal(TimeSpan.Zero, runtime.Snapshot.RunningElapsed);
                False(runtime.SubmitRemoteTelemetry(delayed!, now, out var error));
                True(error.Contains("order", StringComparison.Ordinal));
                True(runtime.AllParticipantsConnected && runtime.ClocksSynchronized);
                ReadyGroup(runtime);
                False(runtime.ReadyToStart);
            }
        }
        Equal(MatchPhase.Running, runtime.Snapshot.Phase);
        Equal(new PlayerId(options.InitialHunterId), runtime.Snapshot.Hunter);
        True(runtime.Snapshot.Players.All(item => item.InterruptedAttempts == 0 && item.CapturesMade == 0));
        Equal(SynchronizedFrameStatus.FairnessGateClosed,
            runtime.Advance(TraceOrigin + PrivateMatchGroupHostRuntime.MaximumClockMappingAgeMicroseconds));
        Equal(MatchPhase.Paused, runtime.Snapshot.Phase);
        return elapsed;
    }

    private static void GroupEnvelopeReordering()
    {
        var guard = new ProtocolSequenceGuard();
        ProtocolSequenceDecision Inspect(ulong sequence, string id = "P1", string session = SessionId)
        {
            var packet = new TelemetryMessage(session, id, sequence, 100_000, 0, 0, 0,
                true, MapId, 1, 1, PositionBoundary.None);
            var encoded = ProtocolCodec.Encode(packet, sequence, ProtocolChannel.ExpiringTelemetry);
            True(ProtocolCodec.TryDecode(encoded, out var envelope, out var error), error);
            return PrivateMatchGroupHostCoordinator.CheckClientEnvelope(
                envelope, guard, "P1", SessionId, "GROUP-MATCH");
        }

        for (ulong sequence = 2; sequence <= 64; sequence += 2)
        {
            Equal(ProtocolSequenceDecision.Accept, Inspect(sequence));
            Equal(ProtocolSequenceDecision.DropLateTelemetry, Inspect(sequence - 1));
        }
        Equal(ProtocolSequenceDecision.Reject, Inspect(63));
        Equal(ProtocolSequenceDecision.Reject, Inspect(64));
        Equal(ProtocolSequenceDecision.Reject, Inspect(99, "P2"));
        Equal(ProtocolSequenceDecision.Reject, Inspect(99, session: new string('f', 32)));
        Equal(ProtocolSequenceDecision.Accept, Inspect(66));
        Equal(ProtocolSequenceDecision.Reject, Inspect(65, "P2"));
        Equal(ProtocolSequenceDecision.DropLateTelemetry, Inspect(65));
        Equal(ProtocolSequenceDecision.Reject, Inspect(65));
        Equal(ProtocolSequenceDecision.Accept, Inspect(67));

        var independent = new ProtocolSequenceGuard();
        var second = new TelemetryMessage(SessionId, "P2", 1, 100_000, 4, 0, 0,
            true, MapId, 1, 1, PositionBoundary.None);
        var encoded = ProtocolCodec.Encode(second, 67, ProtocolChannel.ExpiringTelemetry);
        True(ProtocolCodec.TryDecode(encoded, out var envelope, out var error), error);
        Equal(ProtocolSequenceDecision.Accept, PrivateMatchGroupHostCoordinator.CheckClientEnvelope(
            envelope, independent, "P2", SessionId, "GROUP-MATCH"));
        Equal(ProtocolSequenceDecision.Reject, Inspect(67));
    }

    private static void GroupBroadcastCadence()
    {
        var runtime = StartGroupRound(GroupOptions(2, ChaseAndTagGameMode.Classic));
        var policy = new GroupStateBroadcastPolicy();
        ProtocolChannel? Poll(long now) => policy.SelectChannel(runtime.Snapshot, runtime.LastEvent, now);
        Equal(ProtocolChannel.ReliableControl, Poll(2_000));
        SubmitGroupFrame(runtime, 3, 52_000, [0, 5]);
        Equal(null, Poll(52_000));
        Equal(null, Poll(101_999));
        Equal(ProtocolChannel.ExpiringState, Poll(102_000));
        Equal(null, Poll(102_001));
        SubmitGroupFrame(runtime, 4, 103_000, [0, 0]);
        Equal(ProtocolChannel.ReliableControl, Poll(103_000));
        runtime.ReportParticipantReady(new ReadyUpdateMessage(SessionId, "P1", true, false, null, 0), 104_000);
        Equal(ProtocolChannel.ReliableControl, Poll(104_000));
        ReportGroupReady(runtime, "P1", true);
        SubmitGroupFrame(runtime, 5, 105_000, [0, 5]);
        Equal(ProtocolChannel.ReliableControl, Poll(105_000));
        var client = new PrivateMatchGroupClientRuntime(runtime.Configuration.ToConfiguration("P1"));
        var running = new StateUpdateMessage(runtime.CreateAuthoritativeState());
        True(client.TryApply(running, out var error), error);
        runtime.Finish();
        Equal(ProtocolChannel.ReliableControl, Poll(105_001));
        var finish = new StateUpdateMessage(runtime.CreateAuthoritativeState());
        True(runtime.ResetForRematch());
        Equal(ProtocolChannel.ReliableControl, Poll(105_002));
        Equal(null, Poll(205_002));

        // Withhold the first final-state delivery. No local finish or
        // rematch is inferred, even if a later expiring lobby overtakes it.
        var lobby = new StateUpdateMessage(runtime.CreateAuthoritativeState());
        False(client.TryApply(lobby with { RequiresAcknowledgement = false }, out _));
        Equal(MatchPhase.Running, client.CurrentState!.Phase);
        True(client.TryApply(finish, out error), error);
        Equal(MatchPhase.Finished, client.CurrentState!.Phase);
        False(client.TryApply(finish, out _));
        True(client.TryApply(lobby, out error), error);
        False(client.TryApply(finish, out _));
        False(client.TryApply(running, out _));
        Equal(MatchPhase.Lobby, client.CurrentState!.Phase);
    }

    private static void DirectDelayedBoundary()
    {
        var runtime = Runtime(out _);
        var ready = new ReadyUpdateMessage(SessionId, "CLIENT", true, true, MapId, 1);
        runtime.ReportClientReady(ready);
        runtime.RequestStart();
        SubmitPair(runtime, 1, 2_000, 0, 5);
        SubmitPair(runtime, 2, 10_000, 0, 5);
        runtime.ReportClientReady(new ReadyUpdateMessage(SessionId, "CLIENT", true, false, null, 0), 30_000);
        runtime.ReportClientReady(ready);
        True(runtime.SubmitLocalTelemetry(Sample(3, 0), 20_000, out var local), local);
        True(runtime.SubmitClientTelemetry(Remote(4, 20_000, -5, MapId), 31_000, out var remote), remote);
        Equal(SynchronizedFrameStatus.Ready, runtime.Advance(31_000));
        Equal(MatchPhase.Paused, runtime.Snapshot.Phase);
        Equal(30_000L, runtime.CreateAuthoritativeState().HostTimelineTimestampMicroseconds);
        Equal(1, runtime.Snapshot.Players.Single(item => item.Role == PlayerRole.Evader).InterruptedAttempts);
        True(runtime.SubmitLocalTelemetry(Sample(4, 0), 40_000, out local), local);
        True(runtime.SubmitClientTelemetry(Remote(5, 40_000, -5, MapId), 41_000, out remote), remote);
        Equal(SynchronizedFrameStatus.Ready, runtime.Advance(41_000));
        Equal(MatchPhase.Running, runtime.Snapshot.Phase);
        Equal(TimeSpan.FromMilliseconds(8), runtime.Snapshot.RunningElapsed);
        Equal(0, runtime.CaptureCount);
    }

    private static void DelayedBoundaryAfterUnavailability()
    {
        var runtime = StartGroupRound(GroupOptions(2, ChaseAndTagGameMode.Classic));
        SubmitGroupFrame(runtime, 3, 10_000, [0, 5]);
        runtime.ReportParticipantReady(new ReadyUpdateMessage(SessionId, "P1", true, false, null, 0), 30_000);
        ReportGroupReady(runtime, "P1", true);
        True(runtime.SubmitLocalTelemetry(GroupSample(4, 0), 20_000, out var localError), localError);
        True(runtime.SubmitRemoteTelemetry(new TelemetryMessage(SessionId, "P1", 5, 20_000, -5, 0, 0,
            true, MapId, 1, 1, PositionBoundary.None), 31_000, out var remoteError), remoteError);
        Equal(SynchronizedFrameStatus.Ready, runtime.Advance(31_000));
        Equal(MatchPhase.Paused, runtime.Snapshot.Phase);
        Equal(30_000L, runtime.CreateAuthoritativeState().HostTimelineTimestampMicroseconds);
        True(runtime.SubmitLocalTelemetry(GroupSample(5, 0), 40_000, out localError), localError);
        SubmitRemoteGroupTelemetry(runtime, 6, 40_000, -5);
        Equal(SynchronizedFrameStatus.Ready, runtime.Advance(40_000));
        Equal(MatchPhase.Running, runtime.Snapshot.Phase);
        var evader = runtime.Snapshot.Players.Single(item => item.Role == PlayerRole.Evader);
        Equal(1, evader.InterruptedAttempts);
        Equal(TimeSpan.Zero, evader.CurrentEscape);
        Equal(TimeSpan.FromMilliseconds(8), evader.TotalActiveEscape);
        Equal(0, runtime.Events.Count(item => item.Kind == GameEventKind.Capture));
    }
}
