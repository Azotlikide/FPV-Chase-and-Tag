# Match-start countdown — technical specification

## Sources

- [`OverlayHudWindow.xaml`](../../../src/FPVChaseAndTag.App/OverlayHudWindow.xaml)
- [`OverlayHudViewModel.cs`](../../../src/FPVChaseAndTag.App/ViewModels/OverlayHudViewModel.cs)
- [`StartingBeam.cs`](../../../src/FPVChaseAndTag.App/Controls/StartingBeam.cs)
- [`StartingBeamFrame.cs`](../../../src/FPVChaseAndTag.App/Gameplay/StartingBeamFrame.cs)
- [Shared technical foundation](../shared/technical-foundation.md)

## Geometry and visual hierarchy

The 264 × 168 DIP control centers three lamps at X=58, 132 and 206,
all at Y=63. The 242 × 95 DIP housing has 14-DIP corners. The countdown
uses 45-DIP bold digits and a 36-DIP localized GO caption, fitted to
80 × 36 DIP before animation. The centered signal never intercepts input.

Amber lamps use `#F6C94C` and green lamps use `#00CF65`. High contrast
uses system window and text colors with filled or empty circles.

## Timing model

The view model samples the local monotonic clock against a validated
schedule projected onto that PC. With no schedule, the last authoritative
countdown and its local receipt time drive the lamps. An expired countdown
alone leaves them dark until the transition to Running arrives.

Cancellation clears the signal. The presentation never compares monotonic timestamps from different PCs.

## States

| Time relative to start | Lights | Caption |
| --- | --- | --- |
| 3 to 2 seconds before | Three amber | **3** |
| 2 to 1 second before | Two amber | **2** |
| 1 second to 350 ms before | One amber | **1** |
| Last 350 ms | All dark | Hidden |
| First 800 ms of Running | Three green | **GO!** |
| After 800 ms, cancellation or reset | Hidden | Hidden |

Reduced motion uses a fixed sample for each step and still advances at the same boundaries.

## Verification checklist

- Test schedule validation, early/late dispatcher ticks, cancel, phase skip, and new-session reset.
- Verify boundary transitions around each whole second and 799/800/801 ms GO duration.
- Verify all three lamp centers, the 350 ms dark interval and a delayed Running update.
- Verify localization of GO and high-contrast readability.
- Confirm countdown content is authoritative presentation and does not itself start/control the game.
