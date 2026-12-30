# ADR-0015 — Cumulative escape-time ranking

- Status: accepted
- Date: October 25, 2026
- Supersedes the ranking and protected-time rule in ADR-0003

## Context

The engine already retained cumulative escape time, but ranking preferred the best completed attempt and recapture-protection time did not score. That did not match the product rule: match time is global. A player who evades for one minute, becomes hunter, then evades for another minute must finish with two minutes.

## Decision

A player's official score is the sum of every authoritative interval during which their role is `Evader`. Capture closes the current attempt, retains its best time for diagnostics and never resets the cumulative total. Recapture protection blocks capture, not the evader clock. Countdown, pauses and intervals without valid common telemetry remain excluded.

At every match finish, the engine first accrues the allowed interval through the exact finish instant, then closes each active attempt while retaining `ActiveAttemptAtFinish`. Ranking and result use cumulative total only. Equal totals are a draw; stable identity only makes list ordering deterministic.

Final closure also updates `BestValidEscape` when the active attempt is the best one. `LastCompletedEscape` is replicated as secondary data so the “current attempt” timer remains useful immediately after a role change; it never affects ranking.

## Consequences

Core, replicated network state, private-match reports and the overlay consume the same cumulative value. `BestValidEscape` and `LastCompletedEscape` remain secondary and never select the winner. Tests cover repeated evader/hunter periods, protected time, and finishing during an active escape, including the exact 40+50+20 versus 80+10+5 acceptance case.
