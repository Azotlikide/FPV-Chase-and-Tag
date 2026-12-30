# ADR 0011 — Local Steam display-name discovery

## Status

Accepted on 20 October 2026.

## Context

The real lobby must identify each participant with the name the player already recognizes instead of the placeholders `Host` and `Friend`. Telemetry protocol v1 does not expose a player name, and Steam identities, account identifiers and personal paths must not enter logs or diagnostic reports.

## Decision

The Windows application reads only Steam's local `config/loginusers.vdf`, selects the valid profile marked `MostRecent` (then the newest timestamp as a deterministic fallback), and extracts only its bounded `PersonaName`. The input is capped at 1 MiB, reparse-point files are rejected, regex execution is timed out, unknown escapes and control characters are rejected, and the network protocol's existing 64-character display-name validation remains authoritative. The discovered identity is always used for the owner's local presentation. A separate, default-on preference controls transmission to the authenticated peer; while it is off, the wire identity is `Pilot` without an avatar. Settings created under the former default-off policy are migrated once to enabled, and subsequent explicit opt-out remains persistent.

The provider never returns or records the numeric Steam account key. It does not call Steam services, impersonate Steam, write Steam configuration or include names in exported reports. If discovery fails, the UI uses the neutral `Pilot` fallback. Telemetry diagnostics label the value as a local Steam display name, not as protocol-v1 game telemetry.

## Consequences

- The visible participant name follows the active local Steam profile without requiring manual entry.
- The local name and avatar remain visible to their owner even when profile sharing is disabled.
- The name and normalized avatar are shared with the authenticated peer by default and only after authentication; an explicit opt-out makes the peer see `Pilot` without an avatar. Neither identity is included in diagnostics or persistent reports.
- A Steam configuration format change fails closed to `Pilot` rather than weakening validation.
- Automated tests cover profile selection, local-versus-wire presentation, and malformed or oversized input.
