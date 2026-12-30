using FPVChaseAndTag.App.ViewModels;
using System.Windows;

namespace FPVChaseAndTag.UiPreview;

public partial class LatencyVariantsPreviewWindow : Window
{
    public LatencyVariantsPreviewWindow()
    {
        InitializeComponent();
        Variants =
        [
            Create("Excellent — very low", "under 30 ms", 10),
            Create("Excellent — low", "under 30 ms", 20),
            Create("Good", "30–79 ms", 50),
            Create("Fair", "80–149 ms", 100),
            Create("Poor", "150–249 ms", 200),
            Create("Critical", "250 ms and above", 500),
            CreateUnknown(),
        ];
        DataContext = this;
    }

    public IReadOnlyList<LatencyVariantItem> Variants { get; }

    private static LatencyVariantItem Create(
        string qualityLabel,
        string rangeLabel,
        int milliseconds)
    {
        var participant = new ParticipantViewModel(
            qualityLabel,
            isLocal: false,
            isHost: false,
            isReady: false,
            $"latency-preview-{milliseconds}");
        participant.ApplyLatency(new ParticipantLatencyPresentation(
            milliseconds,
            ParticipantLatencyTracker.Classify(milliseconds)));
        return new LatencyVariantItem(qualityLabel, rangeLabel, participant);
    }

    private static LatencyVariantItem CreateUnknown() => new(
        "Unknown",
        "measurement unavailable",
        new ParticipantViewModel(
            "Unknown",
            isLocal: false,
            isHost: false,
            isReady: false,
            "latency-preview-unknown"));
}

public sealed record LatencyVariantItem(
    string QualityLabel,
    string RangeLabel,
    ParticipantViewModel Participant);
