// SIMULATION / DEMO. Offline rules and protocol fixtures only.
using FPVChaseAndTag.Core.Gameplay;
using FPVChaseAndTag.Integration;
using FPVChaseAndTag.Networking.Protocol;
using FPVChaseAndTag.Networking.Timing;

partial class Program
{
    private const long TraceOrigin = 1_000_000;
    private const long TraceInterval = 40_000;

    private static void GroupCaptureMatrix()
    {
        var hostDelays = new List<long>();
        var replicaDelays = new List<long>();
        var previous = new TrafficCounts();
        var current = new TrafficCounts();
        var remotePairDeltas = new List<long>();
        var runs = 0;
        for (var count = 2; count <= 8; count++)
        {
            for (var seed = 0; seed < 4; seed++)
            {
                CaptureTrace? reference = null;
                for (var host = 0; host < 2; host++)
                {
                    for (var hunter = 0; hunter < 2; hunter++)
                    {
                        var trace = RunCrossing(count, seed, host, hunter, previous, current, replicaDelays);
                        reference ??= trace;
                        Equal(reference, trace);
                        hostDelays.Add(trace.HostDelay);
                        runs++;
                    }
                }
                if (count > 2)
                {
                    // Both colliding pilots are remote. Two independent
                    // uncertainty bounds now contribute to their safe entry.
                    var otherHost = RunCrossing(count, seed, 2, 0, new TrafficCounts(), new TrafficCounts(), []);
                    var delta = otherHost.Contact - reference!.Contact;
                    True(delta is > 0 and < 5_000);
                    remotePairDeltas.Add(delta);
                }
            }
        }
        Equal(112, runs);
        Equal(448, replicaDelays.Count);
        Equal(24, remotePairDeltas.Count);
        Equal(6_272, previous.Reliable);
        Equal(1_344, current.Reliable);
        True(current.Reliable < previous.Reliable);
        True(current.Bytes < previous.Bytes);
        True(current.QueueWait.Max() < previous.QueueWait.Max());
        Console.WriteLine($"SIMULATION / DEMO | crossings={runs} replicas={replicaDelays.Count} " +
            $"max paired contact/score delta=0 us | contact to host us {Percentiles(hostDelays)} | " +
            $"contact to replica us {Percentiles(replicaDelays)}");
        Console.WriteLine($"SIMULATION / DEMO | state fanout ca62c8e model {previous} | measured policy {current}");
        Console.WriteLine($"SIMULATION / DEMO | other host={remotePairDeltas.Count} remote pair extra margin us " +
            $"{Percentiles(remotePairDeltas)} | 64000 B/s FIFO wait before capture us " +
            $"old {Percentiles(previous.QueueWait)} new {Percentiles(current.QueueWait)}");
    }

    private static CaptureTrace RunCrossing(
        int count,
        int seed,
        int host,
        int hunter,
        TrafficCounts previous,
        TrafficCounts current,
        List<long> replicaDelays)
    {
        var options = TraceOptions(count, host, hunter);
        var remotes = options.RemoteParticipantIds;
        var mappings = remotes.ToDictionary(id => id, id => TraceClock(id, seed), StringComparer.Ordinal);
        var runtime = new PrivateMatchGroupHostRuntime(options, mappings);
        var clients = remotes.ToDictionary(id => id,
            id => new PrivateMatchGroupClientRuntime(options.ToConfiguration(id)), StringComparer.Ordinal);
        ReadyGroup(runtime);
        var scheduler = new GroupStateBroadcastPolicy();
        long lastRoutine = -1;
        long? contact = null;
        long hostDelay = -1;
        for (uint step = 1; step <= 14; step++)
        {
            if (step == 2)
            {
                True(runtime.ReadyToStart);
                runtime.RequestStart();
            }
            var source = TraceOrigin + step * TraceInterval;
            var x = step < 6 ? -3f : step == 6 ? 0f : 3f;
            float PositionOf(string id) => id switch
            {
                "HOST" => x,
                "P1" => -x,
                _ => (id[1] - '0') * 10f,
            };
            True(runtime.SubmitLocalTelemetry(GroupSample(step, PositionOf(options.HostParticipantId)),
                source, out var localError), localError);
            var latest = source;
            foreach (var (id, slot) in remotes.Select((id, index) => (id, index)))
            {
                var sent = clients[id].CreateTelemetry(GroupSample(step, PositionOf(id)), source + ClockOrigin(id));
                var packet = ProtocolCodec.Encode(sent, step, ProtocolChannel.ExpiringTelemetry);
                True(ProtocolCodec.TryDecode(packet, out var decoded, out var decodeError), decodeError);
                var arrival = source + Transit(seed, slot, step);
                latest = Math.Max(latest, arrival);
                True(runtime.SubmitRemoteTelemetry((TelemetryMessage)decoded.Message, arrival, out var error), error);
            }
            var poll = NextPoll(latest);
            Equal(SynchronizedFrameStatus.Ready, runtime.Advance(poll));
            var snapshot = runtime.Snapshot;
            var lastEvent = runtime.LastEvent;
            var state = runtime.CreateAuthoritativeState();

            // Counterfactual from ca62c8e: every step changes the version,
            // plus a separate periodic copy on the expiring channel.
            previous.Record(state, step, ProtocolChannel.ReliableControl, remotes.Count, poll);
            if (lastRoutine < 0 || poll - lastRoutine >= 100_000)
            {
                previous.Record(state, step, ProtocolChannel.ExpiringState, remotes.Count, poll);
                lastRoutine = poll;
            }

            var channel = scheduler.SelectChannel(snapshot, lastEvent, poll);
            if (step == 6)
            {
                Equal(GameEventKind.Capture, lastEvent!.Kind);
                Equal(ProtocolChannel.ReliableControl, channel);
                contact = lastEvent.HostTimestamp;
                hostDelay = poll - contact.Value;
                True(hostDelay is >= 0 and <= TraceInterval);
                Equal(options.Participants[1 - hunter].ParticipantId, state.Hunter);
            }
            if (channel is null)
            {
                continue;
            }
            var bytes = current.Record(state, step, channel.Value, remotes.Count, poll);
            True(ProtocolCodec.TryDecode(bytes, out var envelope, out var stateError), stateError);
            var update = (StateUpdateMessage)envelope.Message;
            foreach (var (id, slot) in remotes.Select((id, index) => (id, index)))
            {
                var client = clients[id];
                True(client.TryApply(update, out var error), error);
                if (step == 6)
                {
                    var receipt = NextPoll(poll + Transit(seed + 1, slot, step));
                    var mapped = mappings[id].ToHostMicroseconds(receipt + ClockOrigin(id));
                    var projection = PrivateMatchStateSnapshot.FromClient(client.CurrentState!, mapped);
                    Equal(snapshot.Hunter!.Value.Value, projection.Hunters.Single());
                    Equal(snapshot.Players.Single(player => player.PlayerId.Value == id).Role,
                        projection.Players.Single(player => player.ParticipantId == id).Role);
                    Equal(GameEventKind.Capture, projection.LastEvent!.Kind);
                    Equal(snapshot.RunningElapsed + TimeSpan.FromMicroseconds(mapped - source),
                        projection.RunningElapsed);
                    replicaDelays.Add(mapped - contact!.Value);
                }
            }
        }

        var final = runtime.Snapshot;
        Equal(1, runtime.Events.Count(value => value.Kind == GameEventKind.Capture));
        Equal(0, runtime.Events.Count(value => value.Kind == GameEventKind.Paused));
        Equal(TimeSpan.FromMicroseconds(12 * TraceInterval), final.RunningElapsed);
        var first = final.Players.Single(value => value.PlayerId.Value == options.InitialHunterId);
        var second = final.Players.Single(value => value.Role == PlayerRole.Hunter);
        Equal(1, first.CapturesMade);
        Equal(1, second.CapturesSuffered);
        Equal(TimeSpan.FromMicroseconds(contact!.Value - TraceOrigin - 2 * TraceInterval), second.TotalActiveEscape);
        Equal(final.RunningElapsed, first.TotalActiveEscape + second.TotalActiveEscape);
        True(final.Players.All(player => player.HunterTime + player.TotalActiveEscape == final.RunningElapsed));
        return new CaptureTrace(contact.Value, hostDelay, first.TotalActiveEscape, second.TotalActiveEscape);
    }

    private static void GroupCollisionMatrix()
    {
        var runs = 0;
        for (var count = 2; count <= 8; count++)
        {
            foreach (var mode in new[] { ChaseAndTagGameMode.Classic, ChaseAndTagGameMode.Infection })
            {
                for (var host = 0; host < 2; host++)
                {
                    for (var hunter = 0; hunter < 2; hunter++)
                    {
                        var options = TraceOptions(count, host, hunter);
                        RunCoincidentContact(options with { Rules = options.Rules with { GameMode = mode } });
                        runs++;
                    }
                }
            }
        }
        Equal(56, runs);
        Console.WriteLine($"SIMULATION / DEMO | simultaneous collisions={runs} classic=28 infection=28");
    }

    private static void RunCoincidentContact(PrivateMatchGroupOptions options)
    {
        var runtime = new PrivateMatchGroupHostRuntime(options, GroupClocks(options));
        ReadyGroup(runtime);
        for (uint step = 1; step <= 3; step++)
        {
            if (step == 2)
            {
                runtime.RequestStart();
            }
            var timestamp = step == 3 ? 10_000 : step * 1_000L;
            float X(string id) => step == 3 || id == options.InitialHunterId ? 0f : 4f;
            True(runtime.SubmitLocalTelemetry(GroupSample(step, X(options.HostParticipantId)), timestamp,
                out var localError), localError);
            foreach (var id in options.RemoteParticipantIds.Reverse())
            {
                True(runtime.SubmitRemoteTelemetry(new TelemetryMessage(SessionId, id, step, timestamp,
                    X(id), 0, 0, true, MapId, 1, 1, PositionBoundary.None), timestamp, out var error), error);
            }
            Equal(SynchronizedFrameStatus.Ready, runtime.Advance(timestamp));
        }
        var capture = runtime.Events.Single(item => item.Kind == GameEventKind.Capture);
        Equal(7_000L, capture.HostTimestamp);
        var state = runtime.CreateAuthoritativeState();
        var infection = options.Rules.GameMode == ChaseAndTagGameMode.Infection;
        Equal(infection ? options.Participants.Count - 1 : 1, capture.CaptureCountDelta);
        Equal(infection ? MatchPhase.Finished : MatchPhase.Running, state.Phase);
        Equal(infection ? options.Participants.Count : 1, state.Hunters.Count);
        if (!infection)
        {
            var first = options.Participants.Select(item => item.ParticipantId)
                .Where(id => id != options.InitialHunterId).Order(StringComparer.Ordinal).First();
            Equal(first, state.Hunter);
            Equal(first, capture.Target!.Value.Value);
        }
        var client = new PrivateMatchGroupClientRuntime(options.ToConfiguration(options.RemoteParticipantIds[0]));
        True(client.TryApply(new StateUpdateMessage(state), out var stateError), stateError);
        Equal(capture.CaptureCountDelta, client.CurrentState!.LastEvent!.CaptureCountDelta);
    }

    private static PrivateMatchGroupOptions TraceOptions(int count, int host, int hunter)
    {
        var basis = GroupOptions(count, ChaseAndTagGameMode.Classic);
        return basis with
        {
            HostParticipantId = basis.Participants[host].ParticipantId,
            InitialHunterId = basis.Participants[hunter].ParticipantId,
            Rules = basis.Rules with
            {
                CaptureRadiusMeters = 1.5f,
                RecaptureProtection = TimeSpan.FromSeconds(2),
                RearmDistanceMeters = 2f,
            },
        };
    }

    private static void ReadyGroup(PrivateMatchGroupHostRuntime runtime)
    {
        runtime.ReportHostReady(true);
        foreach (var id in runtime.Configuration.RemoteParticipantIds)
        {
            runtime.SetParticipantConnected(id, true);
            ReportGroupReady(runtime, id, true);
        }
    }

    private static long ClockOrigin(string id) => id == "HOST" ? 500_000 : (id[1] - '0') * 100_000L;

    private static ClockSyncEstimator TraceClock(string id, int seed)
    {
        var clock = new ClockSyncEstimator();
        var halfRtt = (seed + 1) * 2_000L;
        for (var index = 4; index > 0; index--)
        {
            var midpoint = TraceOrigin - index * 50_000;
            var remote = midpoint + ClockOrigin(id);
            True(clock.TryAddSample(remote - halfRtt, midpoint, midpoint, remote + halfRtt, out _));
        }
        return clock;
    }

    private static long Transit(int seed, int slot, uint step) =>
        (seed + 1) * 2_000L + (step * 701 + slot * 823 + seed * 601) % 3_001 - 1_500;

    private static long NextPoll(long arrival) => (arrival + 3_999) / 4_000 * 4_000;

    private static string Percentiles(List<long> values)
    {
        values.Sort();
        long At(int percentile) => values[(values.Count * percentile + 99) / 100 - 1];
        return $"p50={At(50)} p95={At(95)} max={values[^1]}";
    }

    private sealed record CaptureTrace(long Contact, long HostDelay, TimeSpan HunterEscape, TimeSpan TargetEscape);

    private sealed class TrafficCounts
    {
        private long _availableAt;

        public List<long> QueueWait { get; } = [];
        public int Reliable { get; private set; }
        public int Expiring { get; private set; }
        public long Bytes { get; private set; }

        public byte[] Record(AuthoritativeState state, ulong step, ProtocolChannel channel, int peers, long poll)
        {
            var reliable = channel == ProtocolChannel.ReliableControl;
            Reliable += reliable ? peers : 0;
            Expiring += reliable ? 0 : peers;
            var encoded = ProtocolCodec.Encode(new StateUpdateMessage(state, reliable), step, channel);
            Bytes += encoded.Length * peers;
            if (reliable)
            {
                // Sensitivity model only. Serialize one peer's reliable state
                // envelopes at 64,000 bytes/s. Exclude other traffic and GNS.
                if (step == 1)
                {
                    _availableAt = 0;
                }
                if (step == 6)
                {
                    QueueWait.Add(Math.Max(0, _availableAt - poll));
                }
                _availableAt = Math.Max(poll, _availableAt) + (encoded.Length * 1_000_000L + 63_999) / 64_000;
            }
            return encoded;
        }

        public override string ToString() => $"reliable={Reliable} expiring={Expiring} bytes={Bytes}";
    }
}
