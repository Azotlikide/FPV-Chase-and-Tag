using FPVChaseAndTag.Core.Gameplay;
using FPVChaseAndTag.Integration;
using FPVChaseAndTag.Networking.Protocol;
using FPVChaseAndTag.Networking.Timing;

partial class Program
{
    static void GroupOverflowBlocksFirstCrossing()
    {
        foreach (var overrunAtHost in new[] { false, true })
        {
            var runtime = StartGroupRound(GroupOptions(2, ChaseAndTagGameMode.Classic));
            const uint last = SynchronizedTelemetryBuffer.CapacityPerParticipant + 4;
            for (uint index = 3; index <= last; index++)
            {
                if (overrunAtHost)
                {
                    True(runtime.SubmitLocalTelemetry(GroupSample(index, 10), index * 1_000L, out var error), error);
                }
                else
                {
                    SubmitRemoteGroupTelemetry(runtime, index, index * 1_000L, -5);
                }
            }
            if (overrunAtHost)
            {
                SubmitRemoteGroupTelemetry(runtime, 3, last * 1_000L, 5);
            }
            else
            {
                True(runtime.SubmitLocalTelemetry(GroupSample(3, 0), last * 1_000L, out var error), error);
            }
            Equal(SynchronizedFrameStatus.Ready, runtime.Advance(last * 1_000L));
            Equal(0, runtime.Events.Count(item => item.Kind == GameEventKind.Capture));
            Equal(1, runtime.Events.Count(item => item.Kind == GameEventKind.Paused));
            Equal(MatchPhase.Running, runtime.Snapshot.Phase);
            Equal(new PlayerId("HOST"), runtime.Snapshot.Hunter);
        }
    }

    static void GroupRuntimeAdvancesMeasuredStaggeredCadence()
    {
        var baseOptions = GroupOptions(2, ChaseAndTagGameMode.Classic);
        var options = baseOptions with
        {
            Rules = baseOptions.Rules with
            {
                CaptureRadiusMeters = 2f,
                RearmDistanceMeters = 2.5f,
            },
        };
        var runtime = new PrivateMatchGroupHostRuntime(
            options,
            new Dictionary<string, ClockSyncEstimator>(StringComparer.Ordinal)
            {
                ["P1"] = SymmetricClock(23_862),
            });
        runtime.SetParticipantConnected("P1", true);
        runtime.ReportHostReady(true);
        ReportGroupReady(runtime, "P1", true);

        True(runtime.SubmitLocalTelemetry(GroupSample(1, -5), 101_000, out var baselineHostError),
            baselineHostError);
        True(runtime.SubmitRemoteTelemetry(new TelemetryMessage(
            SessionId,
            "P1",
            1,
            101_000,
            5,
            0,
            0,
            IsValid: true,
            MapId,
            SessionEpoch: 1,
            TrajectoryGeneration: 1,
            PositionBoundary.None), 101_000, out var baselineRemoteError), baselineRemoteError);
        Equal(SynchronizedFrameStatus.Ready, runtime.Advance(101_000));
        ReportGroupReady(runtime, "P1", true);
        Equal(true, runtime.ReadyToStart);
        runtime.RequestStart();

        True(runtime.SubmitLocalTelemetry(GroupSample(2, -2), 133_000, out var hostTwoError), hostTwoError);
        True(runtime.SubmitLocalTelemetry(GroupSample(3, 2), 165_000, out var hostThreeError), hostThreeError);
        SubmitRemoteGroupTelemetry(runtime, 2, 117_000, 4);
        SubmitRemoteGroupTelemetry(runtime, 3, 149_000, 0);
        SubmitRemoteGroupTelemetry(runtime, 4, 181_000, -4);
        Equal(SynchronizedFrameStatus.Ready, runtime.Advance(181_000));

        var snapshot = runtime.Snapshot;
        Equal(MatchPhase.Running, snapshot.Phase);
        Equal(TimeSpan.FromMilliseconds(48), snapshot.RunningElapsed);
        Equal(0, runtime.Events.Count(gameEvent => gameEvent.Kind == GameEventKind.Paused));
        Equal(1, runtime.Events.Count(gameEvent => gameEvent.Kind == GameEventKind.Capture));
        Equal(new PlayerId("P1"), snapshot.Hunter);
    }

    static void SubmitRemoteGroupTelemetry(
        PrivateMatchGroupHostRuntime runtime,
        ulong sequence,
        long timestamp,
        float x) => True(runtime.SubmitRemoteTelemetry(new TelemetryMessage(
            SessionId,
            "P1",
            sequence,
            timestamp,
            x,
            0,
            0,
            IsValid: true,
            MapId,
            SessionEpoch: 1,
            TrajectoryGeneration: 1,
            PositionBoundary.None), timestamp, out var error), error);
}
