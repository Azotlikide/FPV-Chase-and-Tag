# Help window — technical specification

## Sources

- [`HelpWindow.xaml`](../../../src/FPVChaseAndTag.App/HelpWindow.xaml)
- [`HelpWindow.xaml.cs`](../../../src/FPVChaseAndTag.App/HelpWindow.xaml.cs)
- [Shared technical foundation](../shared/technical-foundation.md)

## Window contract

The window is 760 × 620 DIP, fixed (`NoResize`), center-owner, custom transparent chrome, 10-DIP frame radius, 1-DIP border, 32-DIP caption row, taskbar-visible. Layout rounding/device snapping are enabled. The caption contains only the standard top-right Close target and a draggable transparent region.

## Content geometry

The content root uses `36,12,36,32` margins beneath the caption. Vertical rows are header Auto, 16-DIP gap, notice Auto, 18-DIP gap, and flexible cards.

- Header icon tile: 54 × 54 DIP, 14-DIP radius, `SelectedSurfaceBrush`, 24-DIP Fluent `E897`; 16-DIP gap to text.
- Title: 30-DIP bold display font; subtitle after 3 DIP.
- Preview notice: `SelectedSurfaceBrush`, 12-DIP radius, `16,13` padding; Fluent `E946` at 17 DIP in accent color, 12-DIP icon/text gap.
- Topic grid: two equal columns and two equal rows, with 14-DIP horizontal and vertical gaps.
- Topic cards: `SurfaceRaisedBrush`, 12-DIP radius, 18-DIP padding; title 17-DIP semibold and wrapping caption after 7 DIP.

## Interaction, overflow, and accessibility

The content is read-only. Close has a localized automation name; topic headings establish a visual reading order left-to-right/top-to-bottom. Body copy wraps but the window has no page scroll viewer, so localization review must ensure maximum supported strings fit the flexible card rows at each scale/work-area cap. Text must not be ellipsized if doing so would hide safety/privacy meaning.

## Truthfulness contract

The notice and copy must not claim real-game, multiplayer, Internet, relay, installer, or update validation without recorded evidence. Help must clearly describe this as an unofficial community companion and maintain the solo/multiplayer telemetry boundary. It must never advertise simulation/demo switches as product features.

## Verification checklist

- Measure the fixed window, caption, root margins, header, notice, 2×2 grid, and gaps.
- Review all supported localizations for wrap/collision at 80–150% app scale.
- Verify draggable caption and top-right Close alignment.
- Verify high contrast and automation reading order.
- Audit every claim against `docs/test-results.md` and repository safety policy.
