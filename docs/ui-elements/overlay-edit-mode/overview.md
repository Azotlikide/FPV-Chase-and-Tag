# Overlay edit mode — overview

## Purpose

Edit mode pairs a detached HUD Editor with the full-size overlay canvas. The
editor keeps scene selection, visibility, scale, opacity, content choices,
reset actions and undo/redo in one consistent window. The canvas shows the real
HUD components populated with clearly identified fictional sample names,
avatars, roles, times, statuses and results. This makes each element readable
before a real match exists. The user can drag an entire selected card without
placing controls over it.

The detached editor is enclosed by one continuous rounded outer frame across
its title, central content and footer. All three regions use one uniform dark
background, with no internal footer separator. Undo and Redo remain compact;
Cancel, Apply and Done divide the remaining footer width equally.

The editor states that sample data is being shown and gives the selected
element a short purpose description. Sample values exist only during editing;
normal HUD content remains authoritative runtime data.

Widgets remain inside a 12-DIP safe margin. Snapping, center guides and overlap
feedback make placement predictable; holding Alt disables snapping. Apply
saves the draft without closing, Done saves and closes, and Cancel or Escape
restores the last successfully applied baseline.

The canvas remains nonactivating and accepts input only on editable widget
regions. Leaving edit mode restores the normal click-through policy and the
master HUD visibility that existed before editing.
