# Settings shortcut and popup menu — technical specification

## Scope

This component owns the settings button, gear glyph, update notification dot, popup placement and content, open/close behavior, and gear motion. The separate Settings, Telemetry, Help, and Update windows have their own component specifications.

## Sources of truth

- [`MainWindow.xaml`](../../../src/FPVChaseAndTag.App/MainWindow.xaml)
- [`MainWindow.xaml.cs`](../../../src/FPVChaseAndTag.App/MainWindow.xaml.cs)
- [`Resources/Theme.xaml`](../../../src/FPVChaseAndTag.App/Resources/Theme.xaml)
- [Shared technical foundation](../shared/technical-foundation.md)

## Button and badge geometry

| Part | Geometry |
|---|---|
| Non-clipping host | 53 × 53 DIP, `ClipToBounds=False` |
| Clickable button | 46 × 46 DIP, left/bottom aligned |
| Neutral surface radius | 12 DIP through `IconButtonStyle` / base button template |
| Gear | Segoe Fluent Icons `E713`, 19 DIP, centered in a 46 × 46 grid |
| Gear correction | `TranslateTransform Y=0.75 DIP` after rotation |
| Notification dot | 13 × 13 DIP ellipse, `AccentBrush` |
| Dot placement | left/top aligned with margin `36,4,0,0`; its center is `(42.5,10.5)` in the 53-DIP host |

The host is deliberately larger than the button so the badge may overlap the button boundary without being clipped. The dot is non-interactive and sits at Z-index 1.

## Popup geometry

- Placement target: settings button.
- Placement: below target.
- Offsets: horizontal −254 DIP, vertical +6 DIP.
- Popup animation: WPF `Fade`.
- `StaysOpen=True`; custom pointer/deactivation handling performs dismissal.
- Card width: 300 DIP.
- Card padding: 12 DIP.
- Card background: `SurfaceRaisedBrush`; 1-DIP `BorderBrush`; 8-DIP radius.
- Settings and Telemetry buttons have 8-DIP bottom margins. Help has no ordinary bottom margin.
- Update separator: 1 DIP high, 2-DIP horizontal margins, 12-DIP top/bottom margins.
- Every menu action inherits the 44-DIP minimum button height. The update action uses `PrimaryButtonStyle`, blue fill, and white `OnAccentBrush` text.

## Visibility state table

| State | Dot | Separator | Update button |
|---|---|---|---|
| No known candidate / check not completed / up to date / error | Collapsed | Collapsed | Collapsed |
| Available update candidate | Visible | Visible | Visible |

Availability is supplied by `SetAvailableUpdateVisibility`. The UI must not synthesize availability from version text or a preview state in the primary package.

## Open/close interactions

| Event | Behavior |
|---|---|
| Gear click while closed | Opens popup. |
| Pointer press on gear while open | Preview handler closes popup and consumes the subsequent click, producing a true toggle without close/reopen flicker. |
| Pointer press elsewhere in main window | Closes popup; the underlying target may continue to receive the pointer event. |
| Main window deactivated | Closes popup. |
| Select Settings/Telemetry/Help/Update | Closes popup, then opens or activates the single corresponding owned window. |

Only one instance of each auxiliary window is retained; selecting an already-loaded window activates it rather than creating another.

## Gear motion

| Parameter | Value |
|---|---:|
| Closed angle | 0° |
| Open angle | 120° (two teeth on a six-tooth conceptual gear) |
| Duration | 240 ms |
| Easing | Quadratic, ease-out |
| Close motion | Current angle back to 0° |
| Reduced motion | Animation removed; target angle applied immediately |

The glyph does not fade. A new animation starts from the current rendered angle so a rapid reversal does not jump to the previous endpoint. The popup's WPF fade is declared separately; it is not currently conditional on the reduced-motion preference.

## Colors and icon semantics

- Button normal: `ActionSurfaceBrush`; gear `TextBrush`.
- Button hover/press/disabled: shared base-button opacity states.
- Notification: `AccentBrush` (`#087FF5`).
- Regular menu actions: neutral `ActionSurfaceBrush`.
- Update action: full `AccentBrush` surface and `OnAccentBrush` text.
- No green is used for update availability.

## Accessibility

- Gear button has localized automation name `ApplicationSettings`.
- Dot is not hit-testable and has no independent accessible node; update availability is also exposed by the visible menu action after opening.
- Close-on-deactivation and pointer-first focus behavior follow the shared contract.
- Popup button labels are text, not icon-only controls.

## Edge cases

- If update availability changes while the popup is closed, the dot updates and the menu entry is shown the next time the popup renders.
- The popup remains 300 DIP wide; long localized labels would rely on button content presentation and require explicit regression testing because no trimming is declared.
- The dot must remain partly over the button but inside the 53-DIP non-clipping host at all supported scales.
- The update entry is an entry point only; installation failure states belong to the update windows.

## Verification checklist

- Measure the 46-DIP button inside the 53-DIP host; confirm no bottom crop.
- Verify the gear's visual center after the 0.75-DIP Y correction.
- Verify badge center `(42.5,10.5)` and 13-DIP diameter at 100% scale.
- Verify closed → 120° and open → 0° transitions last 240 ms with no fade on the gear.
- Verify reduced motion jumps to the endpoints.
- Verify second click closes without reopening or flashing.
- Verify outside click and window deactivation close the popup.
- Verify the update separator is present only with the update button and is centered between Help and Update.
- Verify regular entries remain neutral and only `Update available` is fully blue.
- Verify all popup edges and badge placement at 100–400% monitor DPI.

The notification and preview state do not prove a real update download or installation.
