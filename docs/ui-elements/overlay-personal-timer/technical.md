# Overlay personal timer — technical specification

## Sources

- [`OverlayHudWindow.xaml`](../../../src/FPVChaseAndTag.App/OverlayHudWindow.xaml)
- [`OverlayHudViewModel.cs`](../../../src/FPVChaseAndTag.App/ViewModels/OverlayHudViewModel.cs)
- [`OverlayLayoutStore.cs`](../../../src/FPVChaseAndTag.App/Services/OverlayLayoutStore.cs)
- [Shared technical foundation](../shared/technical-foundation.md)

## Geometry and typography

The 240 × 64 DIP panel reserves a 64-DIP column for a 28 × 28 DIP
stopwatch. The main time uses 39-DIP tabular digits and a 14-DIP caption.
In combined mode the main size drops to 30 DIP and a second 84-DIP column
shows the attempt in 26-DIP digits. Long hours and tenths shrink to fit.

## Modes and computation

| Mode | Main value | Secondary |
|---|---|---|
| Total escape (default) | Local `TotalEscape` | Hidden |
| Current attempt | Current if Evader/finished-current; otherwise last completed attempt | Hidden |
| Total with attempt | `TotalEscape` | Attempt value |

In Classic, the stopwatch runs for an active Evader. In Infection the host’s
remaining round time and round index replace the selected timer and attempt.
The round clock runs for both roles. The stopwatch glyph appears during
countdown and while timing. An idle timer uses the paused glyph.
Missing or reset state shows a standby label. Durations clamp
at zero and use `mm:ss` or `hh:mm:ss` with optional tenths.

## State and persistence

Mode defaults to Total escape; tenths default off. Unknown enum values normalize to default. Options and normalized position persist in the bounded layout file. Missing local state clears/resets on new session rather than retaining a previous participant's time.

## Verification checklist

The icon is redundant with changing time semantics; accessible text should identify primary/secondary meaning, running/paused state, and full duration. Color is not used as the only running signal.

- Render all three modes, tenths on/off, role/phase combinations, zero, 59:59, one hour, and negative input.
- Verify tabular digits do not shift card content.
- Measure 240 × 64, padding, columns, icons, and font sizes.
- Verify session reset and missing-local behavior.
- Confirm the timer uses authoritative monotonic duration state and never compares monotonic clocks across PCs.
