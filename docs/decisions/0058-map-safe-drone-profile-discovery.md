# ADR 0058 — Map-safe selected-drone discovery

Date: 16 November 2026

Status: superseded in its LoadMap-hook decision by ADR 0060 after a repeatable
startup crash exposed defects in the pinned UE4SS 3.0.1 wrappers

Supersedes: the construction-callback discovery portions of ADR 0053 and ADR
0057

## Context

I reported that starting any solo or multiplayer flight crashed
Uncrashed on two different PCs, while changing the selected drone in base,
solo and multiplayer menus no longer refreshed FPV Chase & Tag. With the game
closed, the launcher also presented the Blueprint designer value `Rookie` as
if it were a selected model.

The production `0.8.4` module registered `NotifyOnNewObject` callbacks for Pawn
and UMG TextBlock construction. The pinned UE4SS 3.0.1 implementation invokes
these Lua callbacks synchronously from the thread calling
`StaticConstructObject`, which can be an async loading thread. The module
mutated shared Lua queues there and retained UObject wrappers while menu UMG
objects were destroyed during map travel. The reported crash boundary matches
that unsafe lifetime and threading combination.

## Decision

- Remove every production and probe `NotifyOnNewObject` callback. No Lua state
  or UObject wrapper may be touched from a construction callback.
- Discover the visible exact `Current settings` anchor with a bounded
  `FindAllOf("TextBlock")` pass inside the existing `ExecuteInGameThread`
  sample. Inspect no more than 1,024 current TextBlocks and 128 matching
  anchors, and retain no UMG wrapper after that pass.
- Register map pre- and post-hooks. Suspend all telemetry UObject discovery
  while travel is active, clear cached Pawn, controller, remote-drone and
  token state on both boundaries, then restart profile and ownership discovery
  from a clean state.
- Apply the same current-object, game-thread-only lifetime to the dedicated
  read-only drone-profile probe. Its bounded round-robin cursors may persist as
  integers, but every enumerated UObject wrapper is released before the
  game-thread callback returns.
- Treat `Rookie` as a Blueprint designer fallback, never as a valid selected
  drone. Continue through later resolved-text accessors when one accessor
  returns it, and enforce the rejection again in Core and presentation code.
- Make the local placeholder process-aware. Show `—` while Uncrashed is
  closed, `Detecting drone…` while it is running without a validated identity,
  and the selected name only after a current telemetry frame supplies one.
  Clear stale identity and liveness state whenever the process stops.
- Advance the manifest-owned telemetry component to `0.8.5`, recognize the
  owned `0.8.4` payload for replacement and preserve the pinned UE4SS and game
  integrity boundaries.

## Consequences

Selected-drone refresh is periodic rather than construction-event-driven, but
remains automatic in every menu and normally settles within one telemetry scan
interval. Map travel no longer carries menu or world UObject wrappers across
destruction, and the telemetry loop can continue writing a neutral frame
without touching Unreal objects until the destination map is ready.

Deterministic validation must reject `Rookie` at each boundary, exercise the
closed, detecting and identified presentation states, prove that both modules
contain no construction callback, and verify bounded cleanup around map hooks.
The isolated environment cannot launch Uncrashed. I still need evidence of a
physical solo transition and, if separately authorized, a two-PC multiplayer
transition before I can report those results.
