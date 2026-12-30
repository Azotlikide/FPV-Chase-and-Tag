# ADR 0060 — Avoid UE4SS 3.0.1 LoadMap hooks

Date: 16 November 2026

Status: accepted from live startup-crash evidence and pinned upstream source;
owner-directed publication before post-fix physical revalidation

Supersedes: the LoadMap-hook portions of ADR 0058

## Context

After telemetry component 0.8.5 was installed, Uncrashed crashed immediately
three times before reaching its first screen. The supplied native stack reports
MSVC exception `0xe06d7363` through `VCRUNTIME140.dll` and four UE4SS frames.
The local UE4SS log ends after the module loads and opens IPC, without a Lua
error.

Version 0.8.5 introduced `RegisterLoadMapPreHook` and
`RegisterLoadMapPostHook` in production and probe code. In the pinned UE4SS
3.0.1 source, the pre-hook dispatcher pushes five arguments but calls
`lua.call_function(4, 1)`, corrupting the Lua call boundary. The post-hook also
converts the native `FString& Error` value before the callback; UE4SS issue
1391 documents a reproducible crash at that conversion.

References:

- [UE4SS 3.0.1 LoadMap pre-hook implementation](https://github.com/UE4SS-RE/RE-UE4SS/blob/v3.0.1/UE4SS/src/Mod/LuaMod.cpp#L3289-L3305)
- [UE4SS 3.0.1 LoadMap post-hook implementation](https://github.com/UE4SS-RE/RE-UE4SS/blob/v3.0.1/UE4SS/src/Mod/LuaMod.cpp#L3325-L3341)
- [UE4SS issue 1391, reproducible post-hook crash](https://github.com/UE4SS-RE/RE-UE4SS/issues/1391)
- [UE4SS pull request 776, upstream pre-hook crash fix](https://github.com/UE4SS-RE/RE-UE4SS/pull/776)

## Decision

- Remove both LoadMap hooks and `map_load_in_progress` from the production
  telemetry module and diagnostic probe. Do not substitute another lifecycle
  hook in the emergency hotfix.
- Keep discovery inside the existing `ExecuteInGameThread` sampler, bound
  every enumeration and revalidate cached Unreal objects before use.
- Start `profile_scan_ticks` at zero so the first `FindAllOf("TextBlock")`
  pass occurs after 30 samples, approximately 1.5 seconds, instead of during
  module startup. Continue periodic scans so menu selections refresh without
  construction callbacks.
- Add contract tests that reject either LoadMap wrapper and the former map
  state variable in both Lua modules.
- Advance the manifest-owned telemetry component to 0.8.6 and recognize the
  exact 0.8.5 module hash as an owned prior payload.
- Permit uninstalling the exact allowlisted mutable IPC file when an update
  reused a pre-existing Scripts directory. Preserve all exact-path, hash,
  reparse-point, size and unrelated-file safeguards. Check the file metadata
  before allocation and read at most the protocol's exact 256 or 1,024 bytes;
  preserve any reparse point, size mismatch, partial read or changing file.

## Consequences

The module no longer enters the two UE4SS 3.0.1 wrappers known to corrupt or
misread the native/Lua call boundary. Polling still updates selected-drone
identity in base, solo and multiplayer menus, with a short startup delay.
World-object caches are not proactively cleared by a map callback; their
existing validity and address checks remain the safety boundary at every
sample.

Static tests cannot execute the module inside UE4SS or launch Uncrashed. On
17 November 2026 the owner explicitly directed publication before the pending
physical revalidation. Release notes and public validation must retain that
limitation: no clean post-fix startup, live solo telemetry or multiplayer
compatibility result may be claimed until it is observed. The solo retest
remains required follow-up, but is no longer a publication barrier by the
owner's explicit decision.
