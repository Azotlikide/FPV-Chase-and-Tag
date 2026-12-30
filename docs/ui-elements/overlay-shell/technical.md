# Overlay shell and visibility policy — technical specification

## Sources

- [`OverlayHudWindow.xaml`](../../../src/FPVChaseAndTag.App/OverlayHudWindow.xaml)
- [`OverlayHudWindow.xaml.cs`](../../../src/FPVChaseAndTag.App/OverlayHudWindow.xaml.cs)
- [`OverlayService.cs`](../../../src/FPVChaseAndTag.App/Services/OverlayService.cs)
- [`OverlayLayoutStore.cs`](../../../src/FPVChaseAndTag.App/Services/OverlayLayoutStore.cs)
- [`OverlayDisplayService.cs`](../../../src/FPVChaseAndTag.App/Services/OverlayDisplayService.cs)
- [Shared technical foundation](../shared/technical-foundation.md)

## Native window contract

The WPF window is borderless, transparent, non-resizable, focus-disabled, taskbar-hidden, `ShowActivated=False`, and topmost. Native extended styles add tool-window/no-activate and transparent click-through behavior. Non-client hit testing returns transparent outside edit/interactive regions. Positioning uses `SetWindowPos` with no-activate flags.

Target bounds precedence is: explicitly selected display; visible non-minimized Uncrashed client bounds (minimum 640 × 360 physical pixels); monitor of the reference/foreground window; final 1920 × 1080 fallback. The overlay covers the selected target rectangle in screen coordinates and does not inject into the game process.

## Stored factory anchors

| ID | Visible by default | X | Y |
|---|---:|---:|---:|
| `leaderboard` | Yes | 0.025 | 0.045 |
| `personal-timer` | Yes | 0.500 | 0.045 |
| `local-role` | Yes | 0.500 | 0.240 |
| `players` | Yes | 0.975 | 0.045 |
| `direction-indicator` | Yes | 0.500 | 0.120 |
| `final-result` | Yes | 0.025 | 0.880 |
| `start-countdown` | Yes | 0.500 | 0.500 |

[ADR 0065](../../decisions/0065-responsive-flight-hud.md) defines how the
unchanged factory anchors select a responsive arrangement. At normal scale,
the two lists start 16 DIP from their top corners. Timer and role share a
centered 420-DIP span with a 12-DIP gap. The bearing strip sits 12 DIP below
the taller element. The result and countdown use the center of the surface.
Scaling caps the game widgets against both axes and keeps each requested
percentage intact. Custom layouts remain editable, including deliberate
overlap. The editor reports intersections without moving other elements.

For manually moved widgets, X/Y express a proportion of travel after subtracting each widget's
measured dimensions and the 12-DIP safe margin. Placement clamps to the
overlay. Direction and countdown runtime content remains data/phase-driven,
but their visibility, position, scale and opacity are persistent widget
settings.

## Persistence

Layout schema version is 3. `overlay-layout.json` is capped at 64 KiB and JSON
depth 16. Only registered IDs survive normalization; non-finite positions fall
back and finite positions clamp to [0,1]. Scale and opacity are bounded and
invalid enum options return to defaults. If all leaderboard columns are
disabled, Name and Total are restored so the widget cannot become meaningless.
Version-1 positions and all five schema-2 widgets migrate; direction and
countdown receive schema-3 defaults. I/O or parse failure yields the complete
default layout.

## Visibility lifecycle

Global overlay enabled state, widget preference, match phase, and required data
jointly control visibility. Final result replaces live match widgets. Direction
indicators collapse when absent/stale; countdown is phase-driven. Edit mode
shows scene-specific real widget bodies bound to an isolated fictional
presentation model and may ghost the hidden selected widget for recovery.
Without local match data the enabled timer carries the connection or waiting
message. Role, lists and bearings stay hidden. Session reset clears the prior
timer, result, direction, identity and countdown data. Exiting edit
mode removes every preview data context before normal presentation resumes.

## Input, scaling, and accessibility

Normal overlay is mouse-transparent and non-focus-stealing. Edit mode retains
the nonactivating window contract and accepts input only over editable widget
regions; the detached editor owns options and keyboard commands. WPF DIP is
mapped onto the target's DPI-aware surface. The default near-opaque surface uses `#F5141A23`, a `#526072` keyline,
white primary text and `#B9C8D7` secondary labels. High contrast follows
Windows window and text colors. User opacity still applies to the entire
body, including text. Extremely small canvases reduce effective type sizes.

## Verification checklist

- Test selected display, game client, monitor, and fallback target precedence.
- Verify normal click-through/no activation/topmost/taskbar behavior.
- Render 640 × 360 through 4K/ultrawide targets at mixed DPI.
- Corrupt/oversize/version-1/schema-2 layouts and test all normalization
  rules.
- Verify phase visibility, final-result replacement, and reset lifecycle.
- Verify no overlay code injects into or controls the game.

Synthetic overlay states are `SIMULATION / DEMO` and do not validate real-game telemetry or multiplayer.
