using FPVChaseAndTag.App.Infrastructure;
using FPVChaseAndTag.App.ViewModels;
using FPVChaseAndTag.Core.Gameplay;
using FPVChaseAndTag.Integration;

partial class Program
{
    static void SessionProgressCoalescesObsoleteSnapshots()
    {
        var context = new QueuedSynchronizationContext();
        var observed = new List<PrivateMatchProgress>();
        var progress = new CoalescingProgress<PrivateMatchProgress>(
            observed.Add,
            MainViewModel.CanCoalesceSessionProgress,
            context);
        var baseline = FinishedState(TimeSpan.FromSeconds(15), TimeSpan.FromSeconds(7));

        progress.Report(new PrivateMatchProgress(
            "connected",
            "authoritative-state",
            State: baseline with { Phase = MatchPhase.Countdown, StateVersion = 1 }));
        progress.Report(new PrivateMatchProgress(
            "connected",
            "authoritative-state",
            State: baseline with { Phase = MatchPhase.Countdown, StateVersion = 2 }));
        progress.Report(new PrivateMatchProgress(
            "connected",
            "authoritative-state",
            State: baseline with { Phase = MatchPhase.Running, StateVersion = 3 }));
        progress.Report(new PrivateMatchProgress(
            "connected",
            "authoritative-state",
            State: baseline with { Phase = MatchPhase.Running, StateVersion = 4 }));
        progress.Report(new PrivateMatchProgress(
            "connected",
            "authoritative-state",
            State: baseline with { Phase = MatchPhase.Finished, StateVersion = 5 }));

        Equal(1, context.PendingCallbacks);
        context.Drain();
        Equal(3, observed.Count);
        Equal((ulong)2, observed[0].State!.StateVersion);
        Equal(MatchPhase.Countdown, observed[0].State!.Phase);
        Equal((ulong)4, observed[1].State!.StateVersion);
        Equal(MatchPhase.Running, observed[1].State!.Phase);
        Equal(MatchPhase.Finished, observed[2].State!.Phase);
    }

    static void SessionProgressRemainsBoundedWithoutBreakingProducer()
    {
        var context = new QueuedSynchronizationContext();
        var observed = new List<int>();
        var progress = new CoalescingProgress<int>(
            observed.Add,
            static (_, _) => false,
            context,
            maximumPendingItems: 9,
            maximumItemsPerDispatch: 4);

        for (var value = 1; value <= 9; value++)
        {
            progress.Report(value);
        }

        progress.Report(10);
        Equal(1, context.PendingCallbacks);
        context.DrainOne();
        Equal(true, observed.SequenceEqual([2, 3, 4, 5]));
        Equal(1, context.PendingCallbacks);
        context.Drain();
        Equal(true, observed.SequenceEqual(Enumerable.Range(2, 9)));
    }

    static void SessionProgressSurvivesHandlerException()
    {
        var context = new QueuedSynchronizationContext();
        var observed = new List<int>();
        var progress = new CoalescingProgress<int>(
            value =>
            {
                if (value == 1)
                {
                    throw new InvalidOperationException("synthetic-handler-failure");
                }
                observed.Add(value);
            },
            static (_, _) => false,
            context,
            maximumPendingItems: 8,
            maximumItemsPerDispatch: 4);

        progress.Report(1);
        progress.Report(2);
        progress.Report(3);
        Throws<InvalidOperationException>(context.DrainOne);
        Equal(1, context.PendingCallbacks);

        context.Drain();
        Equal(true, observed.SequenceEqual([2, 3]));

        progress.Report(4);
        context.Drain();
        Equal(true, observed.SequenceEqual([2, 3, 4]));
    }
}
