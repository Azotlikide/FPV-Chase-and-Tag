using FPVChaseAndTag.App.Infrastructure;
using FPVChaseAndTag.App.ViewModels;
using FPVChaseAndTag.Core.Gameplay;
using FPVChaseAndTag.Integration;
using FPVChaseAndTag.Networking.Protocol;

partial class Program
{
    static void InterleavedGroupProgressCannotSaturateDispatcherQueue()
    {
        var context = new QueuedSynchronizationContext();
        var observed = new List<PrivateMatchGroupProgress>();
        var progress = new CoalescingProgress<PrivateMatchGroupProgress>(
            observed.Add,
            MainViewModel.CanCoalesceGroupSessionProgress,
            context,
            maximumPendingItems: 5,
            maximumItemsPerDispatch: 2);
        var baseline = FinishedState(TimeSpan.FromSeconds(15), TimeSpan.FromSeconds(7));
        var telemetry = new GroupTelemetryUpdateMessage(
            "0123456789abcdef0123456789abcdef",
            "CLIENT-1",
            1,
            1_000,
            1,
            2,
            3,
            true,
            "map",
            1,
            PositionBoundary.None,
            true,
            0,
            0,
            0);

        progress.Report(new PrivateMatchGroupProgress(
            "match",
            "group-state-updated",
            State: baseline with { Phase = MatchPhase.Countdown, StateVersion = 1 }));
        progress.Report(new PrivateMatchGroupProgress(
            "telemetry",
            "remote-telemetry-updated",
            RemoteTelemetry: telemetry));
        progress.Report(new PrivateMatchGroupProgress(
            "connection",
            "connection-diagnostics",
            SourceParticipantId: "CLIENT-1"));
        progress.Report(new PrivateMatchGroupProgress(
            "connection",
            "group-latency-updated",
            Latency: new GroupLatencyUpdateMessage(
                "0123456789abcdef0123456789abcdef",
                1_000,
                [new("HOST", 20), new("CLIENT-1", 20)])));
        progress.Report(new PrivateMatchGroupProgress(
            "match",
            "group-state-updated",
            State: baseline with { Phase = MatchPhase.Running, StateVersion = 2 }));

        for (ulong sequence = 2; sequence <= 100; sequence++)
        {
            progress.Report(new PrivateMatchGroupProgress(
                "telemetry",
                "remote-telemetry-updated",
                RemoteTelemetry: telemetry with
                {
                    Sequence = sequence,
                    HostTimestampMicroseconds = 1_000 + (long)sequence,
                }));
            progress.Report(new PrivateMatchGroupProgress(
                "connection",
                "connection-diagnostics",
                SourceParticipantId: "CLIENT-1"));
            progress.Report(new PrivateMatchGroupProgress(
                "connection",
                "group-latency-updated",
                Latency: new GroupLatencyUpdateMessage(
                    "0123456789abcdef0123456789abcdef",
                    1_000 + (long)sequence,
                    [new("HOST", 20), new("CLIENT-1", 20)])));
            progress.Report(new PrivateMatchGroupProgress(
                "match",
                "group-state-updated",
                State: baseline with
                {
                    Phase = MatchPhase.Running,
                    StateVersion = sequence + 1,
                }));
        }

        Equal(1, context.PendingCallbacks);
        context.Drain();
        Equal(5, observed.Count);
        Equal(1, observed.Count(item => item.State?.Phase == MatchPhase.Countdown));
        Equal(1, observed.Count(item => item.State?.Phase == MatchPhase.Running));
        Equal((ulong)101, observed.Single(item => item.State?.Phase == MatchPhase.Running).State!.StateVersion);
        Equal((ulong)100, observed.Single(item => item.RemoteTelemetry is not null).RemoteTelemetry!.Sequence);
        Equal(1_100L, observed.Single(item => item.Latency is not null).Latency!.HostTimestampMicroseconds);
        Equal(
            true,
            observed.FindIndex(item => item.State?.Phase == MatchPhase.Countdown) <
                observed.FindIndex(item => item.State?.Phase == MatchPhase.Running));
    }
}
