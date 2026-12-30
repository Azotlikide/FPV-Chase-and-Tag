# Main window shell and title bar — technical specification

## Scope

This specification covers `MainWindow` geometry, frame, title area, drag region, caption controls, top-level row allocation, scaling, and transient-UI dismissal. It does not redefine the child components hosted in those rows.

## Sources of truth

- [`MainWindow.xaml`](../../../src/FPVChaseAndTag.App/MainWindow.xaml)
- [`MainWindow.xaml.cs`](../../../src/FPVChaseAndTag.App/MainWindow.xaml.cs)
- [`AppearanceService.cs`](../../../src/FPVChaseAndTag.App/Services/AppearanceService.cs)
- [Shared technical foundation](../shared/technical-foundation.md)

## Window contract

| Property | Authored value |
|---|---:|
| Nominal width | 760 DIP |
| Nominal height | 780 DIP |
| XAML minimum | 760 × 780 DIP |
| XAML maximum | 760 × 780 DIP |
| Resize mode | `NoResize` |
| Window style | `None` |
| Transparency | `AllowsTransparency=True`; outer background transparent |
| Startup placement | Center of screen |
| Taskbar | Visible while shown normally |
| Window icon | `Assets/AppMarkWhite.ico` |
| WindowChrome caption height | 32 DIP × effective application scale |
| WindowChrome corner radius | 10 DIP |
| Resize border / glass frame | 0 DIP |

`AppearanceService.Register(this, 760, 780, CloseTransientUi)` replaces the initial min/max after load with the scaled viewport dimensions. Effective physical size follows the formula in the shared foundation and can be capped to the work area minus 16 DIP per edge.

## Frame geometry

- The base frame is a `WindowBrush` rectangle with `BorderBrush`, 1-DIP stroke, 10-DIP radii, and a 0.5-DIP inset.
- An identical transparent stroked rectangle at Z-index 20 redraws the structural edge above child content and is never hit-testable.
- `LayoutRoot` has margins `40,0,40,36`; its authored content width is therefore 680 DIP.
- Rounded rectangles disable device-pixel snapping locally to avoid stair-stepped corners; the window otherwise enables layout rounding and device snapping.

## Vertical allocation

| Row | Height | Owner |
|---:|---:|---|
| 0 | 91 DIP | Product/title and settings shortcut |
| 1 | 58 DIP | Create/Join selector |
| 2 | 96 DIP | Invitation controls, including their 14-DIP top and 24-DIP bottom margins |
| 3 | 1 DIP | Invitation/players divider |
| 4 | 262 DIP | Players section allocation; child uses 24-DIP top and bottom margins |
| 5 | 1 DIP | Players/settings divider |
| 6 | 158 DIP | Match settings allocation; child uses 24-DIP top and bottom margins |
| 7 | 1 DIP | Settings/footer divider |
| 8 | Remainder | Footer; starts with a 24-DIP top margin |

The fixed row sum before the final row is 668 DIP. Combined with the root's 36-DIP bottom margin, the footer receives the remaining layout space. Child component files define their internal sizes.

## Title area

- Product mark: 46 × 46 DIP, uniform stretch, 20-DIP right margin.
- Product title: 39-DIP Segoe UI Variable Display/Segoe UI, bold.
- Title group: horizontal, bottom aligned, 13-DIP bottom margin.
- Caption action strip: 32-DIP row, shifted 40 DIP beyond `LayoutRoot` to align with the outer right edge.
- Minimize and Close hit targets: 40 × 32 DIP each. The Close template rounds only the outer top-right corner (`0,9,0,0`) and keeps a 1-DIP top/right inset.
- No Maximize button or resize grip exists.

## Input and lifecycle

| Input/event | Result |
|---|---|
| Left drag on title grid | Calls `DragMove()` while the left button is pressed. |
| Minimize | Sets `WindowState=Minimized`; the tray service may then hide it if configured. |
| Close | Calls `Close()`, which ends the main-window lifetime and disposes owned services. |
| Window deactivation | Closes the transient settings popup. |
| Appearance scale change | Recalculates layout transform, outer size, caption height, and on-screen placement. |

The shared pointer-first focus policy applies. Caption icon buttons expose localized `AutomationProperties.Name` values.

## Colors and states

- Background: `WindowBrush` (`#111214`).
- Structural edge and section dividers: `BorderBrush` (`#353840`).
- Product text and mark: primary white presentation.
- Caption normal foreground: `MutedBrush`; hover changes the caption surface to `SurfaceHoverBrush` and foreground to `TextBrush`; pressed opacity is 0.65.
- There is no selected or error state on the shell itself.

## Content and overflow rules

- The title is a fixed localized resource and does not wrap or trim; current English copy fits the allocated row.
- Variable roster content must scroll within the roster. It must not resize the shell.
- Auxiliary windows are nonmodal in ownership terms unless their own implementation temporarily disables the owner during an operation.
- Work-area capping can produce a viewport smaller than the desired scaled dimensions; pages with variable height must provide their own scrolling.

## Verification checklist

- Measure 760 × 780 DIP at 100% application scale before work-area capping.
- Verify the 40-DIP horizontal root inset and 36-DIP bottom inset.
- Verify the title group baseline and 46-DIP mark at every supported application scale.
- Verify the Close hover remains inside the outer 10-DIP corner.
- Verify no Maximize affordance or resize cursor appears.
- Verify all three 1-DIP section dividers span the 680-DIP root width.
- Verify minimize-to-tray enabled and disabled states separately.
- Verify popup dismissal on deactivation does not close the main window.
- Verify 100–400% monitor DPI and a constrained work area.

Deterministic screenshots demonstrate layout only; they do not validate telemetry, networking, or a real game session.
