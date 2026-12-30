# Shared technical foundation

This file defines the global implementation contract inherited by every component-specific `technical.md`. Component files list only their overrides and local details; this document prevents the same palette, DPI formula, and base-control behavior from being copied into 38 places and drifting independently.

## Source of truth

- [`App.xaml`](../../../src/FPVChaseAndTag.App/App.xaml): application-level resource composition, converters, startup resources, and theme dictionaries.
- [`Resources/Theme.xaml`](../../../src/FPVChaseAndTag.App/Resources/Theme.xaml): semantic colors, spacing, typography, control templates, common states, overlay cards, and scrollbars.
- [`Resources/Icons.xaml`](../../../src/FPVChaseAndTag.App/Resources/Icons.xaml): vector geometry owned by or attributed in the repository.
- [`Services/AppearanceService.cs`](../../../src/FPVChaseAndTag.App/Services/AppearanceService.cs): application scaling, work-area constraints, high-contrast substitution, Tab-navigation policy, placement, and animation preference.
- [`Resources/Strings.en.xaml`](../../../src/FPVChaseAndTag.App/Resources/Strings.en.xaml): the only bundled product language.
- [`docs/ui-design-system.md`](../../ui-design-system.md): human-readable design-system policy.

## Units, DPI, and application scale

All XAML geometry is authored in WPF device-independent pixels (DIP). At 96 DPI and 100% application scale, 1 authored DIP maps to 1 physical pixel before raster rounding.

The ideal physical size of an authored length is:

```text
physical pixels = authored DIP × (interface scale / 100) × (monitor DPI / 96)
```

WPF can round individual edges to device pixels because windows set `UseLayoutRounding=True` and `SnapsToDevicePixels=True`; vector rectangles that intentionally set `SnapsToDevicePixels=False` preserve smooth rounded edges. Therefore the formula predicts size, while an actual edge may differ by one physical pixel.

Supported interface-scale choices are 80%, 90%, 100%, 110%, 125%, and 150%. `AppearanceService` clamps any persisted or programmatic value to 80–150%. It assigns a `LayoutTransform`, multiplies the nominal window width/height by the application scale, and then caps the viewport to the monitor work area minus a 16-DIP inset on each side. A capped window is reported internally as scrollable even when a specific fixed page provides its own scroll viewer.

| Interface scale | 96 DPI | 120 DPI (125%) | 144 DPI (150%) | 192 DPI (200%) |
|---:|---:|---:|---:|---:|
| 80% | 0.80 px/DIP | 1.00 px/DIP | 1.20 px/DIP | 1.60 px/DIP |
| 90% | 0.90 px/DIP | 1.125 px/DIP | 1.35 px/DIP | 1.80 px/DIP |
| 100% | 1.00 px/DIP | 1.25 px/DIP | 1.50 px/DIP | 2.00 px/DIP |
| 110% | 1.10 px/DIP | 1.375 px/DIP | 1.65 px/DIP | 2.20 px/DIP |
| 125% | 1.25 px/DIP | 1.5625 px/DIP | 1.875 px/DIP | 2.50 px/DIP |
| 150% | 1.50 px/DIP | 1.875 px/DIP | 2.25 px/DIP | 3.00 px/DIP |

Never relabel a DIP value as a guaranteed physical-pixel count. Component files use `DIP` explicitly; a screenshot's PNG dimensions are physical output pixels at that preview scale.

## Semantic palette

| Resource | Normal value | Intended use |
|---|---:|---|
| `WindowColor` / `WindowBrush` | `#111214` | Window background and dark outline contrast. |
| `SurfaceColor` / `SurfaceBrush` | `#17181B` | Section and countdown surfaces. |
| `SurfaceRaisedColor` / `SurfaceRaisedBrush` | `#1D1F24` | Fields, cards, fallback avatar surfaces. |
| `ActionSurfaceColor` / `ActionSurfaceBrush` | `#27292F` | Neutral buttons and action tracks. |
| `SurfaceHoverColor` / `SurfaceHoverBrush` | `#30333A` | Hover/focus fill. |
| `AutoReturnProgressColor` | `#555A65` | Result auto-return fill. |
| `SelectedSurfaceColor` / `SelectedSurfaceBrush` | `#263448` | Selected and informational surfaces. |
| `BorderColor` / `BorderBrush` | `#353840` | Structural borders and dividers. |
| `InteractiveBorderColor` | `#4A4E59` | Strong overlay/countdown border. |
| `FocusColor` | `#7A8292` | Reserved semantic focus color. |
| `TextColor` / `TextBrush` | `#F4F5F7` | Primary text. |
| `OnAccentColor` / `OnAccentBrush` | `#FFFFFF` | Text/icons on accent, success, or danger fills. |
| `MutedColor` / `MutedBrush` | `#A8AEBD` | Secondary text. |
| `FaintColor` / `FaintBrush` | `#686E7C` | Placeholders and least-prominent text. |
| `AccentColor` / `AccentBrush` | `#087FF5` | Selection, host, update availability, Evader. |
| `EvaderColor` / `EvaderBrush` | `#087FF5` | Evader role. |
| `HunterColor` / `HunterBrush` | `#FF5263` | Hunter role. |
| `VictoryColor` / `VictoryBrush` | `#F6C94C` | Winner, countdown, trophy. |
| `AccentHoverColor` | `#1D8DFA` | Accent hover when a component opts into it. |
| `SuccessColor` / `SuccessBrush` | `#00CF65` | Ready, completed, GO, positive action. |
| `SuccessHoverColor` | `#12DD75` | Positive hover. |
| `DangerColor` / `DangerBrush` | `#FF6470` | Error, destructive action, failure. |
| `DangerBorderColor` | `#8D3942` | Error border. |
| `DangerSurfaceColor` | `#2A191D` | Invalid invitation background. |
| `WarningColor` | `#A8AEBD` | Neutral warning in current dark theme. |
| `LatencyExcellentColor` | `#00CF65` | RTT below 30 ms. |
| `LatencyGoodColor` | `#F6C94C` | RTT from 30 through 79 ms. |
| `LatencyFairColor` | `#FF9F43` | RTT from 80 through 149 ms. |
| `LatencyPoorColor` | `#FF6470` | RTT from 150 through 249 ms. |
| `LatencyCriticalColor` | `#C53145` | RTT of 250 ms or more. |
| `LatencyUnknownColor` | `#686E7C` | Missing RTT. |
| `ScrollThumbColor` | `#696E7A` | Scroll thumb. |
| `OverlaySurfaceColor` | `#E817181B` | Translucent overlay card (alpha `E8`). |
| `OverlayBorderColor` | `#7040444D` | Translucent overlay border (alpha `70`). |
| `OverlayEditBackgroundColor` | `#300A0C10` | Edit-mode screen tint (alpha `30`). |

In Windows high-contrast mode, `AppearanceService.PaletteFor(true)` replaces these values with `SystemColors` equivalents. Technical screenshots rendered with the normal palette must not be treated as the only valid colors.

## Spacing and geometry primitives

- Base spacing scale: 2, 4, 8, 12, 16, 20, 24, 32, and 40 DIP.
- `ShellPadding`: 40 left/right and 32 top/bottom.
- `SectionPadding`: 24 top/bottom.
- `ControlPadding`: 16 horizontal and 10 vertical.
- `FieldPadding`: 13 horizontal and 9 vertical.
- Standalone controls: 12-DIP corner radius.
- Nested controls: 8-DIP corner radius.
- Product window frame: usually 10-DIP radius with a 1-DIP structural border.
- Standard action minimum height: 44 DIP.
- Standard square action: 52 × 52 DIP.
- Overlay accent border/stroke: 2 DIP.
- Standard scrollbar: 10 DIP total width; its template uses 2-DIP horizontal inset and a 3-DIP thumb radius.

## Typography

| Role | Family | Size/weight |
|---|---|---|
| Product hero | Segoe UI Variable Display, fallback Segoe UI | 42 DIP resource; main title locally uses 39 DIP bold. |
| Section title | Segoe UI Variable Display, fallback Segoe UI | 26 DIP bold. |
| Action/value | Segoe UI Variable Text, fallback Segoe UI | 15 DIP, generally semibold. |
| Body | Segoe UI Variable Text, fallback Segoe UI | 14 DIP. |
| Field label | Same text family | 14 DIP semibold, muted. |
| Caption | Same text family | 13 DIP, muted. |
| HUD timer | Bahnschrift SemiCondensed, Bahnschrift, fallback Segoe UI Variable Display | Component-specific, tabular lining numerals. |
| Fixed-width HUD values | Cascadia Mono, fallback Consolas | Leaderboard totals and gaps. |

Text that can originate from names, maps, releases, errors, or external state must either wrap, trim with character ellipsis, or be bounded before presentation. The owning component file specifies which policy applies.

## Base control behavior

### Buttons

`BaseButtonStyle` uses a 12-DIP rounded rectangle, no stroke, `TextBrush`, 15-DIP semibold text, 16×10 padding, and a 44-DIP minimum height. State opacities are:

| State | Presentation |
|---|---|
| Normal | Opacity 1.00. |
| Mouse hover | Whole button opacity 0.90. |
| Pressed | Whole button opacity 0.76. |
| Keyboard focused | Surface opacity 0.82; no separate focus outline. |
| Disabled | Whole button opacity 0.40. |

`QuietButtonStyle` uses `ActionSurfaceBrush`; `PrimaryButtonStyle` uses blue `AccentBrush`; `SuccessButtonStyle` uses green `SuccessBrush`; `SquareIconButtonStyle` is exactly 52 × 52 DIP.

### Toggle switches

`SettingsToggleStyle` reserves a 36 × 20 DIP track and a 14-DIP knob with 3-DIP inset. Off uses `BorderBrush`; on uses `AccentBrush` and moves the knob from left to right. Disabled opacity is 0.45.

### Text fields and combo boxes

Text boxes and combo boxes use `SurfaceRaisedBrush`, a 12-DIP radius, no visible stroke, 15-DIP content, and selected/focused fill where applicable. Combo boxes have a 46-DIP minimum height; items are 38 DIP high with 12×9 padding and 2-DIP outer margin.

### Tooltips

Tooltips use a raised surface, 10×7 DIP padding, 12-DIP text, a maximum width of 360 DIP, wrapped content at 336 DIP, 17-DIP line height, drop shadow, and a 15-second maximum show duration.

## Input and focus model

Registered product windows set `KeyboardNavigation.TabNavigation=None`, suppress the default focus visual, and intentionally prioritize pointer interaction. Escape, native Alt+F4, and Alt+Space remain available where Windows provides them. `AutomationProperties.Name` and `LiveSetting=Polite` are added to important icon-only actions and status changes, but this is not a claim of full keyboard accessibility.

The locked overlay is topmost, non-activating, and click-through. Edit mode temporarily makes it focusable and interactive. The final result panel is the sole locked-overlay region that can accept pointer input while it is visible.

## Motion and reduced motion

The `Reduce animations` preference makes `AppearanceService.AnimationsEnabled` false. Components must then jump directly to their target state or disable non-essential movement. Component files record any animation that is not covered by this shared switch.

Standard state changes do not change geometry unless the component explicitly documents it. Hover and press effects use fill or opacity so they cannot draw outside the parent radius.

## Persistence and hostile input

- Local settings are bounded to 64 KiB and JSON depth 16 before use.
- Persisted numeric and enum values are normalized before presentation.
- Invitation strings, release text, telemetry text, names, image bytes, layout files, and update metadata are treated as hostile input and must be bounded by their owning subsystem.
- UI documentation never turns preview data into a claim of real connectivity, a real participant, a real telemetry stream, or a successful updater/installer run.
- No UI should display invitation secrets in logs, full public IP addresses, Steam identifiers, or personal paths.

## Global verification matrix

Every component change should be checked at:

- 100%, 125%, 150%, 175%, 200%, 250%, 300%, and 400% monitor DPI where the deterministic harness supports it;
- all six application scales (80, 90, 100, 110, 125, 150%);
- normal, hover, pressed, focused, disabled, empty, error, stale, and maximum-content states that apply;
- short and maximum-length English text, long names, absent images, and maximum participant count;
- normal and high-contrast palettes;
- motion enabled and reduced motion;
- a work area smaller than the desired scaled window;
- clean launch and persisted/migrated settings.

Deterministic previews verify layout and presentation only. Real-game, multiplayer, Internet, relay, telemetry installation, application installation, and update claims require separately recorded evidence in `docs/test-results.md`.
