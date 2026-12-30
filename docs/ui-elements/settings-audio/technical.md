# Audio settings page — technical specification

## Sources

- [`SettingsWindow.xaml`](../../../src/FPVChaseAndTag.App/SettingsWindow.xaml)
- [`SettingsWindow.xaml.cs`](../../../src/FPVChaseAndTag.App/SettingsWindow.xaml.cs)
- [`RoleAudioService.cs`](../../../src/FPVChaseAndTag.App/Services/RoleAudioService.cs)
- [`LocalSettings.cs`](../../../src/FPVChaseAndTag.App/Services/LocalSettings.cs)
- [Shared technical foundation](../shared/technical-foundation.md)

## Layout

The page scrolls vertically. Role selectors occupy two equal columns separated by a 68-DIP synchronization column. Labels use role colors, selectors use shared ComboBoxes, the center sync control is a 44 × 44 DIP icon toggle, and each Preview button has an 11-DIP top margin. Result selectors use two equal columns with an 18-DIP gap. Section dividers have 27-DIP vertical margins.

Volume cards show label, current percentage, and slider. The master card spans full width; the four category cards form a two-by-two grid with a 14-DIP column gap. Slider track height is 6 DIP, radius 3, and thumb diameter is 18 DIP. Small/large keyboard changes are 5/10 percentage points.

## Catalog and value bounds

| Value | Default | Range/catalog |
|---|---:|---|
| Master volume | 100% | Integer 0–100 |
| Evader role volume | 70% | Integer 0–100 |
| Hunter role volume | 70% | Integer 0–100 |
| Victory volume | 80% | Integer 0–100 |
| Defeat volume | 80% | Integer 0–100 |
| Role sound | ID `001` | 13 validated paired IDs in `RoleSoundCatalog.Options` |
| Result sounds | Built-in defaults | Validated victory/defeat catalog IDs |
| Synchronize role sounds | True | Boolean |

Unknown sound IDs normalize to the catalog default. While synchronized, Hunter selection is set from Evader selection and persists the same ID; disabling sync permits independent choices. Volume slider values are rounded to integers before saving and displayed as `N%`.

## Playback behavior

Preview actions first persist the current UI values, then request a local role/result sample. Effective category gain is combined with master gain by the audio service. Missing/corrupt/unavailable assets must fail safely without blocking the UI or exposing file paths. Rapid previews are bounded/replaced by service behavior rather than creating an unbounded mixer queue.

Role/result cues are local presentation. They do not authorize a role change and are triggered from authoritative state transitions elsewhere. Audio is never transmitted as gameplay data.

## Persistence and accessibility

All values use normalized `LocalSettings`. A legacy single role-volume setting migrates independently to Evader/Hunter volumes when newer fields are absent. ComboBox items use human-readable labels and ellipsis; sync has a localized tooltip/automation name. Sliders expose min, max, and current percentage through standard automation peers.

## Verification checklist

- Enumerate every role and result catalog item, missing assets, and unknown persisted IDs.
- Test volumes 0, 1, 5, 50, 99, 100 and keyboard small/large changes.
- Verify master/category gain composition and mute behavior.
- Toggle synchronization in both directions and verify no unintended selector overwrite after unlinking.
- Verify Preview never changes match state and repeated preview remains bounded.
- Verify layout at every scale and all labels/values through automation.
