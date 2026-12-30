# Relative direction bar — technical specification

## Sources

- [`OverlayHudWindow.xaml`](../../../src/FPVChaseAndTag.App/OverlayHudWindow.xaml)
- [`OverlayHudViewModel.cs`](../../../src/FPVChaseAndTag.App/ViewModels/OverlayHudViewModel.cs)
- [`GroupDirectionIndicatorProjection.cs`](../../../src/FPVChaseAndTag.App/ViewModels/GroupDirectionIndicatorProjection.cs)
- [`OverlayDirectionIndicatorViewModel.cs`](../../../src/FPVChaseAndTag.App/ViewModels/OverlayDirectionIndicatorViewModel.cs)
- [Shared technical foundation](../shared/technical-foundation.md)

## Geometry and placement

The noninteractive 420 × 64 DIP container reserves space for an optional
distance row. Its visible track has 8-DIP corners and measures 48 DIP
high by default or 64 DIP with **Show distance** enabled. Explicit saved
preferences persist. The 400-DIP bearing canvas starts 10 DIP from the
left. The heading dot is drawn last at (210, 24) so a passing marker
cannot obscure it. The strip follows the scaled timer and role row.

Single markers show the wing or target on an 18–34 DIP role circle with a
1.8-DIP outline. Distances use a 15-DIP semibold face. Each 52–92 DIP range
slot starts at Y=42, centers below its marker and clamps to the bar independently.

## Projection and bounds

- Maximum remote markers: 7.
- World bearing is `atan2(remoteY − localY, remoteX − localX)` in degrees.
- The observed Uncrashed drone-body/camera forward heading is
  `normalized actor yaw + 90°`; actor yaw alone points 90° away from the
  crosshair direction for this Pawn. See [ADR 0064](../../decisions/0064-hud-forward-heading-correction.md).
- Relative bearing is the normalized world bearing minus that body-forward
  heading. Straight ahead is 0°, the right side is +90°, the left side is
  -90°, and directly behind normalizes to -180°.
- Relative bearing clamps to -180°…+180°.
- Canvas center mapping: `((bearing + 180) / 360) × 400`.
- Left offset: center minus half diameter, clamped to `0…(400 - diameter)`.
- Full marker diameter: 34 DIP at distance ≤4 m.
- Minimum diameter: 18 DIP at distance ≥100 m.
- Between 4 and 100 m, diameter interpolates linearly.
- Distance label: one decimal metre (`0.0 m`).
- Minimum directional separation for projection: 0.01 m; coordinate magnitude maximum: 100,000 m.
- Accepted telemetry age maximum: 750,000 microseconds (750 ms).
- Session epoch and source sequence are participant-scoped continuity values.
  Each must be valid for its authenticated source, but values from different
  PCs are never compared for equality.

Hunter accent is `#FF5263`; Evader accent is `#087FF5`. Missing/non-finite coordinates, heading, bearing, distance, role, local participant, or stale samples remove that projection. No extrapolation manufactures a current marker.

## Lifecycle and overlap

The view model takes up to seven projected bearings, prioritizes smaller
distances and resolves equal distances by participant ID. Intersecting
markers share one circle at the nearest member’s true bearing with the
cluster size inside. Its color and distance belong to that nearest member.
Remaining markers can lose their optional distance if the label slots
would collide. The 2-DIP clearance is independent of the bearing calculation.
Fresh snapshots reuse equal rows. The local monotonic clock expires stale
markers. There is no prediction or network feedback.

## Security and privacy

Positions and orientations are hostile telemetry. Validation occurs before projection; no full trajectory history, coordinate dump, participant identifier, or network address is displayed. Signaling is prohibited from carrying trajectory data; the participant host remains authoritative for rules.

## Verification checklist

- Test the observed cardinal basis: actor yaw 90° with a world −X target is
  centered. World −Y is +90° right, world +Y is −90° left and world +X is
  directly behind. Repeat a centered case with actor yaw 0° and world +Y.
- Test bearings -180, -90, 0, +90, +180 and out-of-range/non-finite values.
- Test distances 0.01, 4, midrange, 100, above 100, and invalid coordinates.
- Test ages 749/750/751 ms with an injectable monotonic clock.
- Test a local and remote participant with deliberately different non-zero
  session epochs; equality across PCs would make the bar permanently empty.
- Render 0–7 markers, exact overlaps, edge clamps, both roles, and long distance labels.
- Measure both track heights and check the heading dot as a contact crosses the center.
- Confirm stale data disappears and no network trajectory data is introduced.

Preview markers are `SIMULATION / DEMO` presentation values.
