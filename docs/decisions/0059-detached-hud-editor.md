# ADR 0059: Detached HUD editor and transactional layout sessions

Date: 16 November 2026

## Status

Accepted. The neutral-skeleton preview decision is superseded by
[ADR 0060](0060-representative-hud-editor-preview.md); the detached editor,
transaction and placement decisions remain current.

## Context

The original HUD editing surface repeated a drag handle, visibility button and
settings menu on every live widget. Those floating controls obscured the HUD,
used inconsistent option layouts and closed after individual choices. The
Interface settings page also duplicated part of the same state. Editing was
therefore difficult to scan, difficult to operate repeatedly and coupled the
layout canvas to persistence.

The live HUD must continue to cover the selected game display without becoming
an ordinary activating application window. Editing must remain local and must
not modify game, telemetry, networking, rules or score state.

## Decision

FPV Chase & Tag uses a detached `HUD Editor` window and keeps the selected
display as the full-size layout canvas.

- A stable registry owns seven widgets across `Game`, `Result` and
  `Transitions` scenes. Each entry has a persistent identifier, default
  settings and a fixed scene z-order.
- Layout schema 3 stores normalized position, visibility, scale and opacity for
  every widget. It adds persistent direction-indicator and start-countdown
  entries while preserving the five schema-2 entries during migration.
- An `OverlayEditorSession` owns a baseline and a draft plus a bounded
  100-entry undo/redo history. Canvas gestures update only the draft.
- `Apply` saves the draft atomically, makes it the new session baseline and
  clears history. `Done` applies and closes. `Cancel` and the window close
  action restore the last successfully applied baseline.
- A save failure leaves the editor open, preserves its draft and presents an
  inline error. No canvas action writes the layout implicitly.
- During editing, the target overlay presents isolated editing content instead
  of live participant or match state. Hidden selected widgets remain visible
  only as a low-opacity editing aid. ADR 0060 defines the current
  representative-content policy.
- The detached window owns selection and settings. The overlay owns bounded
  dragging, snapping, guides, safe margins, hit testing and overlap detection.
  Empty overlay pixels remain click-through and nonactivating.
- Main-window and Interface-settings entry points open the same single editor
  instance. If Settings launched it, Settings is hidden and restored to the
  same page when editing ends.
- Editor placement is persisted independently and recovered onto the primary
  display if its previous display is no longer available.

Master HUD visibility remains session-only. Opening the editor may temporarily
show a hidden HUD, but closing it restores the prior master visibility state.

## Consequences

The live HUD no longer carries repeated editing chrome or per-widget context
menus. All widget options remain visible and repeatable in one list-first
window, while the game display retains a faithful full-size placement canvas.

Persistence failures and cancellation become explicit transactional outcomes.
The stable registry also gives migration, reset, keyboard navigation and
deterministic preview tests one authoritative inventory.

The editor adds coordination between two windows and per-monitor placement
state. Deterministic Release renders and session tests are required for each
affected editor scene and state; physical multi-monitor behavior remains a
separate validation boundary.
