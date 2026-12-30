# Participant roster — technical specification

## Sources

- [`ParticipantListView.xaml`](../../../src/FPVChaseAndTag.App/Views/ParticipantListView.xaml)
- [`ParticipantListView.xaml.cs`](../../../src/FPVChaseAndTag.App/Views/ParticipantListView.xaml.cs)
- [`ParticipantViewModel.cs`](../../../src/FPVChaseAndTag.App/ViewModels/ParticipantViewModel.cs)
- [`MainViewModel.GroupSession.cs`](../../../src/FPVChaseAndTag.App/ViewModels/MainViewModel.GroupSession.cs)
- [Participant row](../participant-row/technical.md)
- [Shared technical foundation](../shared/technical-foundation.md)

## Layout contract

The main grid allocates 262 DIP to this section. The child has 24-DIP top and bottom margins, leaving 214 DIP of nominal internal height. The section header is 34 DIP high; the scroll viewer begins after an 8-DIP gap. Each participant item is 64 DIP high, so a fully populated 6- or 8-player room necessarily relies on vertical scrolling at the nominal window size.

The header contains the localized Players label and an occupied/capacity count. The list uses an automatic vertical scrollbar and does not request horizontal scrolling. The fixed main-window width is preserved.

## Data, order, and bounds

- Configurable participant capacity: minimum 2, maximum 8.
- Occupied entries are bounded by configured capacity and protocol validation.
- Host is stable at index 0; non-host entries retain authoritative session order.
- This roster does not sort by result time, score, display name, or latency.
- Vacant slots are represented by at most one waiting placeholder when any vacancy exists.
- Unexpected surplus or duplicate session entries must be rejected or normalized before presentation, never rendered unboundedly.

## State matrix

| Session state | Rows | Placeholder | Status column |
|---|---|---|---|
| Host only | Host | One waiting row | Readiness |
| Partially occupied | All occupied in stable order | One waiting row | Readiness or role, depending on phase |
| Full | Exactly configured capacity | None | Readiness or role |
| Active match | Same identity order | None unless the model explicitly has vacancies | Role replaces readiness |
| Disconnected/removed participant | Entry removed on authoritative update | Reappears if capacity becomes vacant | Remaining rows reflow |

## Scrolling and clipping

The viewer clips row content to its viewport. Wheel and scrollbar input change the visible slice only; selection is not a roster concept. Row separators are part of each item and follow it while scrolling. The header remains outside the scrolling region. Focus/keyboard scrolling follows WPF ScrollViewer behavior, while the application's global pointer-first policy prevents decorative buttons from accumulating focus.

## Security, privacy, and resilience

Display names, avatars, drone data, role, readiness, and latency are untrusted session input. View models enforce count and content bounds before binding. The roster must not expose Steam IDs, full IP addresses, invitation secrets, or raw packet content. Invalid image data uses a local fallback; malformed participants do not crash layout.

## Verification checklist

- Render capacities 2, 3, 4, 6, and 8 with occupancy from 1 to full.
- Confirm the host is first and ordering is unaffected by latency or result time.
- Confirm exactly one waiting placeholder while any slot is free and none when full.
- Confirm the 34-DIP header, 8-DIP list gap, 64-DIP rows, and fixed section allocation.
- Confirm all eight players are reachable through scrolling and no horizontal scrollbar appears.
- Stress long names, missing images, duplicate-looking names, and every readiness/role state.
- Confirm participant removal and capacity changes do not leave stale rows.

Synthetic rosters in the preview harness are `SIMULATION / DEMO` presentation data and do not validate multiplayer.
