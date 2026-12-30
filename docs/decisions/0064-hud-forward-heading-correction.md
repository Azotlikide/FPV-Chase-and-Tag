# ADR 0064 — Correct the HUD forward heading

Date: 24 November 2026

Status: accepted for the 0.9.17 candidate. Physical retest pending.

## Context

The owner reported that a participant directly ahead appeared at the rear
edge of the direction bar, and a participant directly behind appeared at
the center. The current HUD used an actor-yaw offset of minus 90 degrees
from ADR 0054. A half-turn corrects both reported positions.

## Decision

Compute the HUD forward heading as actor yaw plus 90 degrees. Keep the
existing remote-minus-local world bearing and signed angle normalization so
the center represents straight ahead and the bar edge represents directly
behind. The raw actor yaw, positions, IPC, wire messages, and match rules
continue to use their existing values.

This supersedes the HUD heading offset in ADR 0054. Deterministic projection
and rendered overlay evidence use fixed world positions and a known yaw.
