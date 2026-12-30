# Victory celebration layer — technical specification

## Sources

- [`VictoryCelebrationLayer.cs`](../../../src/FPVChaseAndTag.App/Controls/VictoryCelebrationLayer.cs)
- [`VictoryCelebrationModel.cs`](../../../src/FPVChaseAndTag.App/Gameplay/VictoryCelebrationModel.cs)
- [`OverlayHudWindow.xaml`](../../../src/FPVChaseAndTag.App/OverlayHudWindow.xaml)
- [Final result panel](../overlay-final-result/technical.md)
- [Shared technical foundation](../shared/technical-foundation.md)

## Rendering contract

A 640 × 158 DIP layer sits at the top of the result panel, behind the
standings. It clips to the upper 18-DIP corners, ignores input and cannot
receive focus. Rendering requires an active victory, positive bounds and
a trophy image.

The renderer draws the cup and each laurel separately from the same
207 × 138 DIP image area. The model samples the trophy, highlights,
rays and a reusable buffer of up to 290 particles. Elapsed time determines
each sample independently of the monitor refresh rate.

## Timing and lifecycle

Activation starts a local monotonic clock. The cup rises over the first
550 ms. The branches appear with moving highlights. Confetti, ribbons
and gold lights stay above the outcome title. At eight seconds the
timeline holds its final sample and detaches from composition rendering.

The layer also detaches when hidden, unloaded or inactive. A fixed preview
time selects a deterministic frame without subscribing to the display clock.

## Reduced motion

Outside fixed previews, disabling animations in the app or Windows, or
enabling high contrast, leaves a still trophy and laurels. The layer
omits particles, rays and moving highlights. The standings, readiness
and actions remain available throughout.

## Verification checklist

- Check deterministic frames at launch, 550 ms, two seconds and eight seconds.
- Confirm that later samples match the eight-second frame and updates stop.
- Test hidden, unloaded and reactivated states and the 290-particle bound.
- Compare pixels below the celebration with a fixed result across several frames.
- Check still mode, high contrast, clipping and immediate use of the actions.
