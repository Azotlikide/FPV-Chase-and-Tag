# ADR 0018 — Versioned overlay widget registry

- Status: superseded by [ADR 0059](0059-detached-hud-editor.md); this record
  describes the schema-2 migration input
- Date: October 26, 2026

## Context

The former overlay tied its layout directly to historical panels for role, capture toast, and connection state. That structure made composition hard to recover or customize, mixed gameplay with transport status, and could not reliably restore a hidden or off-screen widget. Final ranking also had to remain strictly derived from authoritative cumulative scoring.

## Decision

The overlay contains exactly five widgets registered under stable identifiers: `leaderboard`, `personal-timer`, `local-role`, `players`, and `final-result`. Each entry owns visibility, normalized position, and typed options. `overlay-layout.json` uses schema 2, clamps hostile values, migrates useful schema-1 positions, and is atomically replaced only when a change is applied.

The view model projects one authoritative snapshot. Ranking and match outcome use `TotalActiveEscape`; `BestValidEscape` and the last completed attempt remain secondary information. The engine also closes the active attempt at match end and preserves it in the cumulative total before ranking.

Edit mode keeps hidden widgets selectable and dimmed, exposes move/visibility/options tools, keeps toolbars on-screen, and performs no write during dragging. Apply persists; Cancel or Escape restores the initial snapshot. Synthetic preview fixtures remain internal, local, and isolated from release packages. Real transport remains limited to two players.

## Consequences

- The former capture toast and connection widget are removed visually without removing existing events, diagnostics, or audio behavior.
- All five widgets can be restored individually or together from Settings › Interface.
- Future options require an explicit schema migration and deterministic tests.
- WPF checks and local renders do not prove physical multi-monitor behavior or a real two-PC match.
