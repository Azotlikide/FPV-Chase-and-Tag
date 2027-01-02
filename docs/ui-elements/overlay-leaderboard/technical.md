# Overlay leaderboard — technical specification

## Sources

- [`OverlayHudWindow.xaml`](../../../src/FPVChaseAndTag.App/OverlayHudWindow.xaml)
- [`OverlayHudViewModel.cs`](../../../src/FPVChaseAndTag.App/ViewModels/OverlayHudViewModel.cs)
- [`OverlayLayoutStore.cs`](../../../src/FPVChaseAndTag.App/Services/OverlayLayoutStore.cs)
- [Overlay edit mode](../overlay-edit-mode/technical.md)
- [Shared technical foundation](../shared/technical-foundation.md)

## Geometry

The 340-DIP panel has a 32-DIP header and 40-DIP rows. Content starts
8 DIP from the left and ends 12 DIP from the right. Rank uses 48 DIP.
Time and gap use 72 and 96 DIP with centered tabular values.
Ranks, names, times, gaps and roles share a 16-DIP Segoe UI semibold baseline with 2 DIP of bottom padding. Only long numeric values shrink to fit. Names use an ellipsis. The outline identifies the local pilot.
The header names the selected gap reference. The remaining space belongs
to the ellipsized player name. Hidden fields also hide their column header.

The local row has a 2-DIP outline inset 8 DIP horizontally and 4 DIP vertically. Hunter uses `#FF5263` and Evader uses `#087FF5`. The first rank appears in gold. Eight participants occupy 352 DIP including the header.

## Sorting, ranks, and formatting

Rows sort by `TotalEscape` in Classic and `RoundEscape` in Infection, descending, then stable `ParticipantId` ordinal. Equal totals reuse the previous rank, producing competition ranks (for example 1, 1, 3). Ranks 1–3 format as `1st`, `2nd`, `3rd`; later ranks are invariant integers.

Time clamps negative input to zero. Under one hour it is `mm:ss`; at/over one hour `hh:mm:ss`; optional tenths append `.t`. Gap is blank for the leader, otherwise signed with Unicode minus or plus and referenced to leader by default or previous row by option. A zero nonleader gap formats as zero without a sign.

## Options and normalization

Defaults: show rank, name, total, gap; reference leader; hide tenths. Each visibility boolean is independent. If all four become false, normalization restores Name and Total. Unknown gap enum defaults safely. Options and position persist in schema-v3 bounded layout storage.

## Data trust and states

Leaderboard state is derived from authoritative participant-host match snapshots. Display names are bounded/presented through participant policy; IDs never appear. Empty/no state collapses or produces no rows. Finished-phase ranking is captured by the final-result component. Network messages cannot directly supply arbitrary UI geometry.

## Verification checklist

- Render 2, 3, 4, 6, and 8 participants, long/short/duplicate names, and every role/local row.
- Test strict ordering, exact ties, competition-rank skips, and stable tie order.
- Test 00:00, 59:59, 01:00:00, negative, large, tenths, leader/previous gaps.
- Toggle every column combination, including all false normalization.
- Measure header, row and column widths and the local 2-DIP outline.
- Confirm no identity, trajectory, or score is accepted from signaling outside authoritative state.
