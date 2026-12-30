using FPVChaseAndTag.App.ViewModels;
using FPVChaseAndTag.Integration;
using FPVChaseAndTag.Networking.Transport;
using System.Windows;

partial class Program
{
    static void LatencyQualityThresholdsAreDeterministic()
    {
        var cases = new (int Milliseconds, LatencyQuality Quality, int Bars)[]
        {
            (0, LatencyQuality.Excellent, 3),
            (29, LatencyQuality.Excellent, 3),
            (30, LatencyQuality.Good, 3),
            (79, LatencyQuality.Good, 3),
            (80, LatencyQuality.Fair, 2),
            (149, LatencyQuality.Fair, 2),
            (150, LatencyQuality.Poor, 1),
            (249, LatencyQuality.Poor, 1),
            (250, LatencyQuality.Critical, 1),
            (ParticipantLatencyTracker.MaximumRoundTripMilliseconds, LatencyQuality.Critical, 1),
        };

        foreach (var item in cases)
        {
            Equal(item.Quality, ParticipantLatencyTracker.Classify(item.Milliseconds));
            Equal(item.Bars, new ParticipantLatencyPresentation(
                item.Milliseconds,
                item.Quality).ActiveBarCount);
        }

        RunOnSta(() =>
        {
            AddLatencyResources();
            var participant = new ParticipantViewModel(
                "Pilot",
                isLocal: false,
                isHost: false,
                isReady: false,
                PrivateMatchOptions.ClientParticipantId);

            Equal("—", participant.LatencyDisplayText);
            participant.ApplyLatency(new ParticipantLatencyPresentation(
                RoundTripMilliseconds: 999,
                LatencyQuality.Critical));
            Equal("999 ms", participant.LatencyDisplayText);
            participant.ApplyLatency(new ParticipantLatencyPresentation(
                RoundTripMilliseconds: 1_000,
                LatencyQuality.Critical));
            Equal("999+ ms", participant.LatencyDisplayText);
            if (!participant.LatencyAccessibilityText.Contains("1000 milliseconds", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("The accessible latency text must retain the exact bounded RTT.");
            }

            var host = new ParticipantViewModel(
                "HostPilot",
                isLocal: true,
                isHost: true,
                isReady: false,
                PrivateMatchOptions.HostParticipantId);
            Equal("—", host.LatencyDisplayText);
            Equal("Average ping to connected players unavailable.", host.LatencyAccessibilityText);
            host.ApplyLatency(new ParticipantLatencyPresentation(
                RoundTripMilliseconds: 24,
                LatencyQuality.Excellent));
            Equal("24 ms", host.LatencyDisplayText);
            Equal(
                "Average ping to connected players: 24 milliseconds, excellent.",
                host.LatencyAccessibilityText);
        });
    }

    static void LatencyPresentationIsStable()
    {
        var clock = new AppManualClock();
        var tracker = new ParticipantLatencyTracker(clock);
        var participantId = PrivateMatchOptions.ClientParticipantId;

        Equal(true, tracker.TryObserve(participantId, 29, out var first));
        Equal(LatencyQuality.Excellent, first.Quality);
        Equal(29, first.RoundTripMilliseconds);

        clock.Advance(TimeSpan.FromMilliseconds(499));
        Equal(false, tracker.TryObserve(participantId, 30, out var throttled));
        Equal(29, throttled.RoundTripMilliseconds);

        clock.Advance(TimeSpan.FromMilliseconds(1));
        Equal(true, tracker.TryObserve(participantId, 30, out var pending));
        Equal(30, pending.RoundTripMilliseconds);
        Equal(LatencyQuality.Excellent, pending.Quality);

        clock.Advance(TimeSpan.FromMilliseconds(500));
        Equal(true, tracker.TryObserve(participantId, 30, out var stabilized));
        Equal(LatencyQuality.Good, stabilized.Quality);

        clock.Advance(TimeSpan.FromMilliseconds(500));
        Equal(true, tracker.TryObserve(participantId, -20, out var boundedLow));
        Equal(0, boundedLow.RoundTripMilliseconds);
        clock.Advance(TimeSpan.FromMilliseconds(500));
        tracker.TryObserve(participantId, int.MaxValue, out _);
        clock.Advance(TimeSpan.FromMilliseconds(500));
        tracker.TryObserve(participantId, int.MaxValue, out var boundedHigh);
        Equal(ParticipantLatencyTracker.MaximumRoundTripMilliseconds, boundedHigh.RoundTripMilliseconds);
        Equal(LatencyQuality.Critical, boundedHigh.Quality);

        var reset = tracker.Reset(participantId);
        Equal(LatencyQuality.Unknown, reset.Quality);
        Equal(null, reset.RoundTripMilliseconds);
        Equal(true, tracker.TryObserve(participantId, 80, out var reconnected));
        Equal(LatencyQuality.Fair, reconnected.Quality);

        var diagnosticsProgress = new PrivateMatchProgress(
            "connection",
            "connection-diagnostics",
            ConnectedDiagnostics(24));
        Equal(true, MainViewModel.CanCoalesceSessionProgress(
            diagnosticsProgress,
            diagnosticsProgress with { Diagnostics = ConnectedDiagnostics(25) }));
        Equal(false, MainViewModel.CanCoalesceSessionProgress(
            diagnosticsProgress,
            new PrivateMatchProgress("connection", "secure-peer-connected", ConnectedDiagnostics(25))));
    }

    static void SessionLatencyTargetsBothCurrentRows()
    {
        RunOnSta(() =>
        {
            AddLatencyResources();
            using var hostViewModel = new MainViewModel(
                persistSettings: false,
                enableNetwork: false,
                new AppManualClock());
            hostViewModel.Participants.Clear();
            hostViewModel.Participants.Add(new ParticipantViewModel(
                "HostPilot",
                isLocal: true,
                isHost: true,
                isReady: false,
                PrivateMatchOptions.HostParticipantId));
            hostViewModel.Participants.Add(new ParticipantViewModel(
                "ClientPilot",
                isLocal: false,
                isHost: false,
                isReady: false,
                PrivateMatchOptions.ClientParticipantId));
            hostViewModel.ApplyParticipantLatency(ConnectedDiagnostics(24));
            Equal("24 ms", hostViewModel.Participants[0].LatencyDisplayText);
            Equal("24 ms", hostViewModel.Participants[1].LatencyDisplayText);

            using var clientViewModel = new MainViewModel(
                persistSettings: false,
                enableNetwork: false,
                new AppManualClock());
            clientViewModel.Participants.Clear();
            clientViewModel.Participants.Add(new ParticipantViewModel(
                "HostPilot",
                isLocal: false,
                isHost: true,
                isReady: false,
                PrivateMatchOptions.HostParticipantId));
            clientViewModel.Participants.Add(new ParticipantViewModel(
                "ClientPilot",
                isLocal: true,
                isHost: false,
                isReady: false,
                PrivateMatchOptions.ClientParticipantId));
            clientViewModel.ApplyParticipantLatency(ConnectedDiagnostics(37));
            Equal("37 ms", clientViewModel.Participants[0].LatencyDisplayText);
            Equal("37 ms", clientViewModel.Participants[1].LatencyDisplayText);

            clientViewModel.ApplyParticipantLatency(null);
            Equal("—", clientViewModel.Participants[0].LatencyDisplayText);
            Equal("—", clientViewModel.Participants[1].LatencyDisplayText);
        });
    }

    private static AssistedConnectionDiagnostics ConnectedDiagnostics(int roundTripMilliseconds) => new(
        Connected: true,
        ConnectionPath.DirectInternet,
        roundTripMilliseconds,
        LocalQualityPercent: 100,
        RemoteQualityPercent: 100,
        MaximumJitterMicroseconds: 0,
        PendingReliableBytes: 0,
        PendingUnreliableBytes: 0,
        Traffic: default);

    private static void AddLatencyResources()
    {
        Application.Current.Resources["LatencyUnknownText"] = "—";
        Application.Current.Resources["LatencyOver999Text"] = "999+ ms";
        Application.Current.Resources["LatencyUnknownAccessibility"] = "Ping to host unavailable.";
        Application.Current.Resources["LatencyAccessibilityFormat"] = "Ping to host: {0} milliseconds, {1}.";
        Application.Current.Resources["LatencyHostUnknownAccessibility"] = "Average ping to connected players unavailable.";
        Application.Current.Resources["LatencyHostAccessibilityFormat"] = "Average ping to connected players: {0} milliseconds, {1}.";
        Application.Current.Resources["LatencyExcellent"] = "excellent";
        Application.Current.Resources["LatencyGood"] = "good";
        Application.Current.Resources["LatencyFair"] = "fair";
        Application.Current.Resources["LatencyPoor"] = "poor";
        Application.Current.Resources["LatencyCritical"] = "critical";
        Application.Current.Resources["LatencyUnknown"] = "unknown";
    }
}
