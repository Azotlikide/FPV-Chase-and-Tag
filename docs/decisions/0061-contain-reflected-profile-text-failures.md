# ADR 0061 — Contain reflected profile-text failures

Date: 18 November 2026

Status: accepted for telemetry 0.8.7; post-fix physical validation pending

## Context

The first physical solo run after v0.9.13 publication showed that telemetry
0.8.6 acquired the locally controlled Pawn and published valid position,
orientation, map and in-flight data. Selected-drone identity remained empty.
The UE4SS log and IPC sequence established one failed sample every 30 ticks,
exactly matching the bounded UMG profile scan interval.

The scanner enumerates current `TextBlock` objects on the game thread. Its
reader calls were protected, but their returned reflected values were converted
after that boundary. `reflected_name_to_string` accessed and invoked
`value:ToString()` without protection and used `tostring(value)` as a fallback.
One incompatible reflected value could therefore abort the scan and the whole
frame, or turn a callable representation into candidate text.

The diagnostic profile probe already used the safer policy: protect reflected
conversion and accept only an actual string.

## Decision

- Protect both lookup and invocation of reflected `ToString` and accept the
  result only when it is a Lua string. Return `nil` for every other value and
  do not use a generic `tostring` fallback.
- Protect `FindAllOf("TextBlock")`, retain its short class name and accept only
  the documented table result.
- Add a second error boundary around the complete profile scan. A UMG failure
  must never cancel local-Pawn or remote-Pawn sampling in the same frame.
- Keep diagnostics share-safe by logging only a bounded failure count, never a
  reflected error object or process-local address.
- Retain the delayed initial scan from ADR 0060 and do not restore LoadMap or
  object-construction hooks.
- Advance the manifest-owned component to 0.8.7 and recognize the exact 0.8.6
  module as its immediately prior payload.

## Consequences

An incompatible UMG value fails closed and allows later text readers and later
widgets to be considered. If another unforeseen profile-scan exception occurs,
identity may remain unavailable, but valid flight telemetry continues without
the former periodic frame hole. The fix does not change flight physics, control
the drone, add network access or retain transient UObjects.

Static parsing and source contracts cannot prove UE4SS runtime behavior. The
release gate therefore requires a physical solo rerun showing at least one
profile observation, nonzero profile generation, `DroneIdentityKnown`, and no
30-tick sequence-gap pattern. Remote observation still requires a separate
real second-drone scenario and is not inferred from the solo test.
