using FPVChaseAndTag.Core.Timing;

namespace FPVChaseAndTag.App.ViewModels;

internal enum LatencyQuality
{
    Unknown,
    Excellent,
    Good,
    Fair,
    Poor,
    Critical,
}

internal readonly record struct ParticipantLatencyPresentation(
    int? RoundTripMilliseconds,
    LatencyQuality Quality)
{
    public static ParticipantLatencyPresentation Unknown { get; } = new(
        RoundTripMilliseconds: null,
        LatencyQuality.Unknown);

    public int ActiveBarCount => Quality switch
    {
        LatencyQuality.Excellent or LatencyQuality.Good => 3,
        LatencyQuality.Fair => 2,
        LatencyQuality.Poor or LatencyQuality.Critical => 1,
        _ => 0,
    };
}

/// <summary>
/// Converts bounded native RTT samples into a stable, host-relative UI value.
/// It never generates network traffic and compares only timestamps from this process.
/// </summary>
internal sealed class ParticipantLatencyTracker(IMonotonicClock clock)
{
    internal const int MaximumRoundTripMilliseconds = 120_000;
    internal static readonly TimeSpan MinimumPresentationInterval = TimeSpan.FromMilliseconds(500);

    private readonly Dictionary<string, TrackedLatency> _tracked = new(StringComparer.Ordinal);

    public ParticipantLatencyPresentation Current(string participantId) =>
        _tracked.TryGetValue(participantId, out var tracked)
            ? tracked.Presentation
            : ParticipantLatencyPresentation.Unknown;

    public bool TryObserve(
        string participantId,
        int roundTripMilliseconds,
        out ParticipantLatencyPresentation presentation)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(participantId);
        var now = clock.GetTimestamp();
        if (_tracked.TryGetValue(participantId, out var tracked) &&
            tracked.HasPublished &&
            clock.GetElapsedTime(tracked.LastPublishedTimestamp, now) < MinimumPresentationInterval)
        {
            presentation = tracked.Presentation;
            return false;
        }

        var boundedRoundTrip = Math.Clamp(
            roundTripMilliseconds,
            0,
            MaximumRoundTripMilliseconds);
        var observedQuality = Classify(boundedRoundTrip);
        tracked ??= new TrackedLatency();

        var presentedQuality = tracked.Presentation.Quality;
        if (!tracked.HasPublished || presentedQuality == LatencyQuality.Unknown)
        {
            presentedQuality = observedQuality;
            tracked.PendingQuality = LatencyQuality.Unknown;
            tracked.PendingQualitySamples = 0;
        }
        else if (observedQuality == presentedQuality)
        {
            tracked.PendingQuality = LatencyQuality.Unknown;
            tracked.PendingQualitySamples = 0;
        }
        else if (tracked.PendingQuality != observedQuality)
        {
            tracked.PendingQuality = observedQuality;
            tracked.PendingQualitySamples = 1;
        }
        else if (++tracked.PendingQualitySamples >= 2)
        {
            presentedQuality = observedQuality;
            tracked.PendingQuality = LatencyQuality.Unknown;
            tracked.PendingQualitySamples = 0;
        }

        tracked.Presentation = new ParticipantLatencyPresentation(
            boundedRoundTrip,
            presentedQuality);
        tracked.LastPublishedTimestamp = now;
        tracked.HasPublished = true;
        _tracked[participantId] = tracked;
        presentation = tracked.Presentation;
        return true;
    }

    public ParticipantLatencyPresentation Reset(string participantId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(participantId);
        _tracked.Remove(participantId);
        return ParticipantLatencyPresentation.Unknown;
    }

    public void Clear() => _tracked.Clear();

    internal static LatencyQuality Classify(int roundTripMilliseconds)
    {
        var boundedRoundTrip = Math.Clamp(
            roundTripMilliseconds,
            0,
            MaximumRoundTripMilliseconds);
        return boundedRoundTrip switch
        {
            < 30 => LatencyQuality.Excellent,
            < 80 => LatencyQuality.Good,
            < 150 => LatencyQuality.Fair,
            < 250 => LatencyQuality.Poor,
            _ => LatencyQuality.Critical,
        };
    }

    private sealed class TrackedLatency
    {
        public ParticipantLatencyPresentation Presentation { get; set; } =
            ParticipantLatencyPresentation.Unknown;
        public LatencyQuality PendingQuality { get; set; }
        public int PendingQualitySamples { get; set; }
        public long LastPublishedTimestamp { get; set; }
        public bool HasPublished { get; set; }
    }
}
