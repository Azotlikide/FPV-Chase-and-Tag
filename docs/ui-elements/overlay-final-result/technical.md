# Final result panel — technical specification

## Sources

- [`OverlayHudWindow.xaml`](../../../src/FPVChaseAndTag.App/OverlayHudWindow.xaml)
- [`OverlayHudViewModel.cs`](../../../src/FPVChaseAndTag.App/ViewModels/OverlayHudViewModel.cs)
- [`OverlayResultPlayerViewModel.cs`](../../../src/FPVChaseAndTag.App/ViewModels/OverlayResultPlayerViewModel.cs)
- [`MainViewModel.Overlay.cs`](../../../src/FPVChaseAndTag.App/ViewModels/MainViewModel.Overlay.cs)
- [`OverlayLayoutStore.cs`](../../../src/FPVChaseAndTag.App/Services/OverlayLayoutStore.cs)
- [Victory celebration](../overlay-victory-celebration/technical.md)
- [Shared technical foundation](../shared/technical-foundation.md)

## Panel geometry

The centered 640-DIP panel has 18-DIP rounded corners and clips its content. The inner stack margin is `24,19,24,22`. It reserves 138 DIP for the outcome.

- The 207 × 138 DIP victory trophy and laurels sit inside the 640 × 158 DIP celebration layer.
- Defeat uses a 190 × 138 DIP halo with an 82 × 82 DIP skull.
- A 66 × 66 DIP draw mark has a 4-DIP ring and two centered equal bars.
- The 32-DIP title uses Segoe UI Black and a `0,-2,0,14` margin for final outcomes.

The title and intermediate round label use 40 and 18 DIP line boxes.
The panel avoids per-child rounding so the 52-DIP progress track keeps
its full height across layout densities.

Rows use 9-DIP corners, 3-DIP vertical margins, 12 × 8 DIP padding and a
50-DIP height. Columns are 40, 34, flexible, 100 and 90 DIP. Rank
uses 17-DIP bold, the avatar uses 34 DIP and the ellipsized name uses
16-DIP semibold or bold for the local pilot. The local marker follows
by 9 DIP. Status uses 14-DIP bold, time uses 21-DIP tabular digits in
11-DIP cells and best attempt uses 12 DIP.

A divider follows with 16-DIP vertical margins. Three equal action columns are separated by 12-DIP gaps; buttons are 52 DIP high. Match details is currently disabled. Back-to-lobby progress is drawn beneath/within its button without changing geometry.

## Outcome and ordering

Result capture occurs only on transition from Countdown/Running/Paused into Finished. Classic ranks total escape. Infection intermissions show cumulative series time with a neutral progress action. Only the completed series ranks winners by `SeriesTotalEscape`. More than one highest total yields Draw; one winner equal to local ID yields Victory, otherwise Defeat. Rows sort total descending then participant ID ordinal. Exact ties share competition rank. Times show whole seconds using `mm:ss` or `hh:mm:ss`; negative clamps to zero.

The result snapshot is cached so subsequent lobby/readiness updates do not rewrite the completed scores. New session clears it.

## Rematch and return states

Rematch button toggles local readiness through authoritative command state. Ready presentation uses success semantics. While rematch preparation is active and local is not ready, the refresh glyph rotates 360° every 1.8 seconds; reduced motion keeps a static glyph. Back-to-lobby auto-return duration is configurable 5–30 seconds (default 10), exposed as normalized 0–1 progress. User activation returns immediately through the command.

Guests/host receive state-appropriate labels; no button fabricates host authority. Match Details stays disabled until a real detail view exists.

## Maximum-content behavior

The body grows to eight rows. The effective scale fits the complete panel inside the safety inset while retaining the requested scale for larger displays. On a 640 × 360 surface this can make text very small. Long names yield to readiness and time.

## Privacy, input, and accessibility

Names/avatars are bounded participant presentations; IDs and network data are not shown. Result snapshots are authoritative host-derived state, not signaling scores. During result interaction the overlay permits hit testing on action regions without broadly stealing game focus. Automation must identify outcome, row rank/name/time/readiness, and action state.

## Verification checklist

- Render victory/defeat/draw with 2,3,4,6,8 participants and exact ties.
- Verify ordering, shared ranks, local marker, winner styling, best-attempt option, and long names.
- Measure all hero/row/column/action dimensions and fixed 640-DIP width.
- Exercise rematch ready/unready, host/guest waiting, preparing spin, reduced motion, auto-return 5/10/30, and manual return.
- Verify result capture once, persistence through readiness changes, and reset for new session.
- Test constrained targets and document any unavoidable vertical overflow.

Synthetic result screenshots do not prove a real match was played.
