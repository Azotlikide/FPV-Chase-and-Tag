# ADR 0065 — Group live flight information along the upper edge

Date: 28 December 2026

Status: proposed for V1. Physical flight review pending.

## Context

The timer, role and direction widgets used independent vertical anchors.
Their separation occupied the center of the flight view even when the
information fitted into two rows. A new arrangement must retain saved
placements, support an eight-player match and remain editable on a
smaller display. Closely aligned bearings can obscure each other.

## Decision

Keep the version 3 layout and widget identifiers. Recognize the factory
anchor pair for each widget at presentation time. Place the leaderboard
and player list near the upper corners. Center the timer and role together,
with a 12 DIP gutter, and place the direction bar 12 DIP below the taller
of the two. Use a common fit limit for default live widgets. Center the
start signal and result independently. Compute effective scale in memory
without writing it back to disk.

Place a moved widget using the existing fractions of available travel.
Allow the user to overlap widgets and show collisions in the editor.
Returning both coordinates to their factory values restores responsive
placement. Keep the detached editor and the nonactivating flight window.

Retain the heading convention in [ADR 0064](0064-hud-forward-heading-correction.md).
Consider up to seven remote contacts. Where markers intersect, keep the
nearest visible bearing and indicate the group size. Suppress distance
labels that would overlap a nearer label. Keep rank, role and outcome
legible through text or symbols as well as color. Use Windows system
colors in high contrast.

## Consequences

No migration or protocol change is required. An old manually chosen
position exactly equal to the factory pair is indistinguishable from
the default. Small surfaces can reduce effective text size. Explicit
opacity and custom positioning can still limit legibility. Grouped
contacts do not show every individual distance.

Use deterministic placement and projection tests plus Release WPF renders
to check spacing, outcomes, editor actions and accessibility. These checks
do not establish in-flight visibility, physical DPI transitions or
multiplayer behavior.
