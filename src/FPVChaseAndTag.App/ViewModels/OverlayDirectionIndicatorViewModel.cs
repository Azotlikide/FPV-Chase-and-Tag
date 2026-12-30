namespace FPVChaseAndTag.App.ViewModels;

public sealed record OverlayDirectionIndicatorViewModel(
    string ParticipantId,
    double OffsetDip,
    double DiameterDip,
    string AccentHex,
    string DistanceText)
{
    public double GlyphSizeDip => DiameterDip * 0.64d;
    public double LabelWidth => DistanceText.Length switch { <= 6 => 52, <= 7 => 62, <= 8 => 72, _ => 92 };
    public int ClusterSize { get; init; } = 1;
    public bool IsSingle => ClusterSize == 1;
    public string ClusterText => IsSingle ? string.Empty : ClusterSize.ToString(System.Globalization.CultureInfo.InvariantCulture);
    public double LabelLeft => Math.Clamp(
        OffsetDip + DiameterDip / 2 - LabelWidth / 2, 0, OverlayViewModel.DirectionBarCanvasWidthDip - LabelWidth);
    public bool IsHunter => AccentHex == GroupDirectionIndicatorProjection.HunterAccentHex;
    public bool ShowMarker { get; init; } = true;
    public bool ShowLabel { get; init; } = true;

    internal static List<OverlayDirectionIndicatorViewModel> Arrange(
        IReadOnlyList<GroupDirectionIndicatorProjection> projections)
    {
        var rows = new List<OverlayDirectionIndicatorViewModel>(7);
        // Priority affects visibility only. Never move a bearing to make room for a label.
        foreach (var item in projections.Take(7).OrderBy(p => p.DistanceMeters)
                     .ThenBy(p => p.ParticipantId, StringComparer.Ordinal))
        {
            if (!double.IsFinite(item.RelativeBearingDegrees) || !double.IsFinite(item.DistanceMeters) ||
                item.DistanceMeters < 0 || !double.IsFinite(item.DiameterDip) ||
                item.DiameterDip is < GroupDirectionIndicatorProjector.MinimumDiameterDip or > GroupDirectionIndicatorProjector.MaximumDiameterDip)
            {
                continue;
            }

            var row = new OverlayDirectionIndicatorViewModel(
                item.ParticipantId,
                OverlayViewModel.CalculateDirectionIndicatorLeft(item.RelativeBearingDegrees, item.DiameterDip),
                item.DiameterDip,
                item.AccentHex,
                $"{item.DistanceMeters:0.0} m");
            var blockingIndex = rows.FindIndex(previous => previous.ShowMarker &&
                row.OffsetDip < previous.OffsetDip + previous.DiameterDip + 2 &&
                previous.OffsetDip < row.OffsetDip + row.DiameterDip + 2);
            if (blockingIndex >= 0)
            {
                var nearest = rows[blockingIndex];
                rows[blockingIndex] = nearest with { ClusterSize = nearest.ClusterSize + 1 };
                rows.Add(row with { ShowMarker = false, ShowLabel = false });
                continue;
            }

            var label = !rows.Exists(previous => previous.ShowLabel &&
                row.LabelLeft < previous.LabelLeft + previous.LabelWidth + 2 &&
                previous.LabelLeft < row.LabelLeft + row.LabelWidth + 2);
            rows.Add(row with { ShowLabel = label });
        }
        return rows;
    }
}
