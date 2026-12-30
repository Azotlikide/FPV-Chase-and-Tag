# ADR 0013 — Exact game-build compatibility gate

- Date: 24 October 2026
- Status: accepted after the Uncrashed Physics 3.0 reaudit

## Context

`FPVChaseAndTagTelemetry` relies on reflected Unreal objects and methods inside the locally installed Uncrashed process. A game update can keep the same Unreal major/minor version while changing executable code, object lifetimes, Pawn classes or reset behavior. Treating every UE 4.27 build as compatible would therefore turn an unreviewed update into an implicit authorization to install or repair injected files.

The Physics 3.0 update changed the Steam build from `25207393` to `26145167` and the executable fingerprint from `D006459DD1D12CC64134D0AB349AEF29C2BE388684B2BD24AE9E8839FE94D782` to `7ADECB40BA7D89829B5B280343C8BE0BBD27C29F6C6249EEE39975D14060A38C`. A read-only static audit and real solo runtime probe established that the new build remains UE 4.27, loads UE4SS 3.0.1 and produces continuous local telemetry with the new Mobula8. This does not establish two-PC capture correctness.

## Decision

The installer and application maintain one currently audited executable SHA-256 and Steam build ID.

- A clean installation or repair is permitted only when the actual executable exactly matches the currently audited fingerprint.
- When an existing manifest records the previous audited fingerprint and the actual executable exactly matches the current audited fingerprint, the application reports **Update available**. The update remains an explicit user action and still requires Uncrashed to be closed.
- When the executable matches neither the installed manifest nor the currently audited fingerprint, the application reports **Game update detected** and disables install, update and repair.
- Manifest-driven uninstall remains available so the user can remove only managed files even when the game build is unknown.
- No fuzzy version, file-size-only or Unreal-version-only acceptance is permitted.

For this revision, installer `0.6.0-preview.8` pins Steam build `26145167` and executable SHA-256 `7ADECB40BA7D89829B5B280343C8BE0BBD27C29F6C6249EEE39975D14060A38C`.

## Consequences

- Every future Uncrashed executable update fails closed until a new audit deliberately changes the pinned fingerprint.
- A compatible migration can be offered without misclassifying the existing managed installation as foreign drift.
- Installation remains explicit, reversible, manifest-driven and blocked while the game is running.
- A local solo probe can authorize the telemetry payload for that exact build, but cannot by itself validate multiplayer rules, high-speed captures, reset semantics, Turtle/Auto-Turtle or every drone/map.
- The accepted build, runtime evidence, automated results and outstanding real tests must be recorded in the private maintainer log before release, with a redacted scope-accurate summary added to [`docs/validation.md`](../validation.md).
