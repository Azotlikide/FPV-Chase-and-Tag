# Latency indicator — technical specification

## Sources

- [`LatencyIndicatorView.xaml`](../../../src/FPVChaseAndTag.App/Views/LatencyIndicatorView.xaml)
- [`LatencyIndicatorView.xaml.cs`](../../../src/FPVChaseAndTag.App/Views/LatencyIndicatorView.xaml.cs)
- [`ParticipantListView.xaml`](../../../src/FPVChaseAndTag.App/Views/ParticipantListView.xaml)
- [`ParticipantLatencyTracker.cs`](../../../src/FPVChaseAndTag.App/ViewModels/ParticipantLatencyTracker.cs)
- [`ParticipantViewModel.cs`](../../../src/FPVChaseAndTag.App/ViewModels/ParticipantViewModel.cs)
- [Shared technical foundation](../shared/technical-foundation.md)

## Geometry

The control occupies a 42 × 40 DIP internal box inside the row's 44-DIP slot. The signal grid is 19 × 16 DIP and is translated 3 DIP downward for optical centering. It contains three 5-DIP-wide rounded bars with 2-DIP gaps; heights are 7, 11, and 15 DIP, each with 2-DIP corner radius. Numeric text uses 9-DIP type with a 3-DIP top margin.

Inactive bars use opacity 0.22. The number is horizontally bounded by the control and never affects the participant row columns.

## Thresholds and active bars

| RTT | Quality | Active bars | Semantic color |
|---:|---|---:|---|
| Unknown/invalid/stale | Unknown | 0 | `FaintBrush` (`#686E7C`) |
| 0–29 ms | Excellent | 3 | `LatencyExcellentBrush` (`#00CF65`) |
| 30–79 ms | Good | 3 | `LatencyGoodBrush` (`#F6C94C`) |
| 80–149 ms | Fair | 2 | `LatencyFairBrush` (`#FF9F43`) |
| 150–249 ms | Poor | 1 | `LatencyPoorBrush` (`#FF6470`) |
| 250–120,000 ms | Critical | 1 | `LatencyCriticalBrush` (`#C53145`) |

Values beyond the validated maximum or non-finite/incoherent samples are not presented as legitimate latency. Values over 999 ms use localized `>999 ms` copy.

## Stabilization and lifecycle

Publishing is rate-limited to no more than one visual update per 500 ms. After the initial quality, a band transition requires two consecutive samples in the candidate band; this prevents one boundary-crossing sample from changing color immediately. Stale or disconnected sources eventually reset to unknown according to session telemetry lifecycle. Monotonic timing is used locally; timestamps from different PCs are never compared directly.

## Accessibility

The tooltip/automation description includes the numeric value when known, the localized quality label, and the fact that the measurement is host-relative. Color and bar count are redundant signals. Unknown is explicit rather than represented as zero latency.

## Security and failure handling

Network samples are hostile input. Non-finite, negative, oversized, stale, or incoherent data is rejected before display. The element does not reveal addresses, topology, identifiers, or packet details. It never infers Internet reachability from a preview value.

## Verification checklist

- Test exact boundaries 29/30, 79/80, 149/150, 249/250, 999/1000, and 120,000 ms.
- Test unknown, negative, non-finite, oversized, and stale inputs.
- Confirm two-sample hysteresis and 500-ms publication limit with an injectable monotonic clock.
- Measure bar widths, gaps, heights, opacity, and control bounds.
- Confirm `>999 ms` does not resize the row.
- Verify high-contrast and color-independent bar-count semantics.
- Confirm tooltip wording identifies host-relative latency.

Synthetic values are deterministic presentation evidence only, not recorded network validation.
