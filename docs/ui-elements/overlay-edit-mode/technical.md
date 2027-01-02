# Overlay edit mode — technical specification

## Sources

- [`OverlayHudWindow.xaml`](../../../src/FPVChaseAndTag.App/OverlayHudWindow.xaml)
- [`OverlayHudWindow.xaml.cs`](../../../src/FPVChaseAndTag.App/OverlayHudWindow.xaml.cs)
- [`OverlayEditPreviewViewModel.cs`](../../../src/FPVChaseAndTag.App/ViewModels/OverlayEditPreviewViewModel.cs)
- [`HudEditorWindow.xaml`](../../../src/FPVChaseAndTag.App/HudEditorWindow.xaml)
- [`HudEditorWindow.xaml.cs`](../../../src/FPVChaseAndTag.App/HudEditorWindow.xaml.cs)
- [`OverlayEditorSession.cs`](../../../src/FPVChaseAndTag.App/Services/OverlayEditorSession.cs)
- [`OverlayLayoutStore.cs`](../../../src/FPVChaseAndTag.App/Services/OverlayLayoutStore.cs)
- [Shared technical foundation](../shared/technical-foundation.md)

## Edit-state lifecycle

Entering edit mode creates an `OverlayEditorSession` with a persisted baseline
and a mutable draft. It temporarily shows a hidden master HUD, opens one
detached editor instance, and binds the real widget bodies to a deterministic
fictional presentation model. The preview contains eight pilots named Player A through Player H, local
vector avatars, roles, ranks, times, gaps, distances, readiness, a complete
result and a countdown. It never reads or mutates match, telemetry, network or
persistence state. Leaving edit mode clears the local body data contexts so
the widgets immediately resume inheriting the authoritative runtime model.
Hidden selected widgets remain recoverable at 30% opacity. The session owns a
bounded 100-entry undo/redo history and coalesces continuous slider/drag
changes.

Apply atomically saves the normalized draft, establishes it as the new
baseline and clears history without closing. Done applies then closes. Cancel,
Escape and the caption close action restore the latest applied baseline. A
save failure keeps the draft and editor open with an inline status message.
Normal transparent/no-activate click-through styles and prior master
visibility are reinstated after exit. A pending automatic return may be
deferred until the editor closes so the canvas cannot disappear mid-session.

## Editor and canvas geometry

The detached editor is 360 × 720 DIP with a 320 × 600 DIP minimum. Its fixed
scene tabs are Game, Result and Transitions. A fixed element list uses one eye
button per widget; Display, Content and Reset are independent accordions. Enum
choices use persistent segmented single-choice controls. Undo, redo, Cancel,
Apply and Done stay in the footer. The effective application scale is reduced
when necessary to keep the complete editor inside the selected monitor work
area at high DPI.

One transparent, non-hit-testable rectangle spans all four editor rows and
draws the complete 1-DIP `BorderBrush` outer frame with a 10-DIP radius. The
title, body and footer all use `WindowBrush`; neither the title nor footer
draws an independent border. Undo and Redo remain fixed 36-DIP controls,
followed by an 8-DIP gap and three equal stretch columns for Cancel, Apply and
Done. The 8-DIP footer inset leaves three 82-DIP action widths at the
default window size. The two center guides use a 2-DIP centered stroke
with a 4-DIP dash and a 3-DIP gap.

Every row pairs an original 17-DIP glyph with a visible name and an accessible
selection button. Scale and opacity each use a 24-DIP value row and a separate
slider row with 4 DIP of clearance. Long mode labels wrap within their segments.
A polite live region identifies save failures and successful in-memory changes
with distinct text and color.

The editor explicitly says that the canvas uses fictional sample data. The
selected element also exposes one concise purpose description. These labels
belong to the editor window only; the representative values use the exact
runtime widget templates and therefore do not add preview-only decoration to
the HUD cards.

Dragging begins on the selected widget body, captures the pointer, and updates
only the draft. Placement clamps to a 12-DIP safe margin. Edge/center snapping
uses a bounded tolerance, draws noninteractive guides, and can be disabled
with Alt. Overlap detection is draft/scene-aware. The selected widget is
raised above its peers only while editing. Requested scale remains persisted;
render scale may be reduced only enough to keep a large widget recoverable on
a small canvas. Live content size changes trigger a fresh contained placement.

## Options

Leaderboard: show rank/name/total/gap, gap vs leader/previous, tenths. Timer:
total/current/combined and tenths. Players: avatars-only or avatars+names.
Local role: icon and text or icon only. Direction indicator: show distance.
Final result: show best attempt. Every choice updates the fictional values
immediately, including recalculated gap text and timer content. Exclusive
modes are visible segmented controls; normalization remains the final guard.

## Persistence and failure behavior

Positions clamp to [0,1]; scale clamps to 50–150%; opacity clamps to 30–100%;
non-finite values fall back. Apply writes atomically to the 64-KiB layout
file; write denial does not make the overlay unusable. Display changes
remeasure/reclamp widgets. Cancel never persists partial drag/options. Reset
uses registry defaults for one widget, the active scene, or all scenes.

## Verification checklist

- Every icon-only action has a localized automation name; fields are labelled
  and segmented choices expose one selected value.
- Verify normal mode is click-through, the editor canvas is selectively
  interactive but nonactivating, and exit restores no-activate behavior.
- Drag each widget to all four corners on small/large/mixed-DPI targets.
- Verify safe margins after live list growth, effective editor fit, snap
  guides, Alt bypass and overlap warnings.
- Change every option, undo/redo, Apply/continue, restart, then change and use
  Cancel/Escape/caption close to compare the restored baseline semantically.
- Switch scenes and confirm each scene restores its previous selection.
- Hide every widget and recover it in edit/settings mode.
- Confirm all seven widgets show representative names, avatars, roles, times,
  statuses or countdown content and that none of those values remain after
  leaving edit mode.
- Corrupt/read-only layout storage and verify safe defaults/nonfatal behavior.
