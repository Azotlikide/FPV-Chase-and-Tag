# ADR 0033 — Isolated drone-profile diagnostic

> Superseded for product architecture by [ADR 0047](0047-telemetry-v2-drone-profile-and-orientation.md); retained as historical diagnostic evidence.

Date: 3 November 2026

Status: accepted

## Context

Telemetry IPC v1 intentionally carries only bounded flight state and a map identifier. It has no selected-drone identity or image field. The Uncrashed **Current settings** card may expose both a display label and an Unreal image resource, but neither has been validated as a stable product interface. Extracted game artwork may also be proprietary and must not enter the application package or peer protocol without separate provenance and permission.

## Decision

- Investigate the selected profile with a separate developer-only UE4SS Lua mod named `FPVChaseAndTagDroneProfileProbe`.
- Keep the probe outside the application project and primary release package. It is not product functionality and does not alter the production telemetry module or protocol.
- Require explicit consent, the audited Uncrashed build fingerprint, a closed game for installation and removal, an independent manifest, and exact restoration of the UE4SS mod registry.
- Inspect reflected UMG objects only on the game thread. Subscribe to new `UserWidget` and `TextBlock` objects, retain bounded candidate queues, and inspect them in fair bounded batches. Correlate an exact **Current settings** anchor through a bounded UMG parent walk and owner-local `WidgetTree` traversal using a closed panel-class allowlist and strict node, depth, child, attempt, and output caps. Do not use global object enumeration or UObject ownership-chain probing. Persist only the selected model label, correlated widget class, virtual Unreal asset path when available, resource class, dimensions, and export status. Never persist native addresses, account identifiers, user names, or personal paths.
- Permit an optional local-only preview export when the reflected resource and export function are available. Never send that image to a peer or include it in source or release artifacts.
- Treat any future lobby integration as a separate decision. Its default wire representation is a bounded canonical drone identifier over authenticated reliable control, with an application-owned image or generic fallback on each peer.

## Consequences

- A diagnostic run can establish whether the current card exposes a label, resource reference, or exportable image without expanding the trusted production surface.
- A runtime resource class and dimensions without a virtual asset path or successful export prove metadata access only; they are not evidence that the pixels were recovered or that the resource is a stable cross-session identifier.
- On the audited cooked build, reflected `ExportTexture2D` access produced only a 45-byte Radiance header declaring zero width and height for the observed transient texture. Such header-only or zero-dimension output is an export failure and must never be retained or presented as an image.
- Loose Workshop thumbnails and manufacturer product photos have separate provenance. Their local availability can support a future identifier-to-image catalogue, but public visibility is not automatic permission to redistribute them.
- One screen and one selected model do not validate in-flight availability, respawn stability, localization, other models, or multiplayer behavior.
- The probe must fail closed on unknown builds, hostile paths, stale or oversized reports, installation drift, or unavailable reflection/export functions.
- Cleanup and original-file hash verification are part of every real validation record.
