# ADR 0017 — Local audio for authoritative role transitions

- Status: accepted
- Date: October 26, 2026

## Context

Each participant needs a distinct cue when a retag makes them the Evader or Hunter. Authoritative snapshots may be delivered more than once, and initial state already assigns a role without being a retag. Playing audio on every role refresh would therefore create duplicates or a false cue at startup.

The supplied bank contains thirteen paired families, each with Evader and Hunter variants in WAV and MP3.

## Decision

Audio remains a local presentation consequence and does not become a network message. A cue is played only when all of these conditions hold:

- the previous local role is known and differs from the new role;
- the latest authoritative event is a `Capture`;
- that event's state version is strictly newer than the last version that produced audio.

Under the historical protocol V5, receiving a role-transition schedule or
commit did not publish the new role or play a cue; eligibility waited for the
common reveal deadline from
[ADR 0043](0043-scheduled-role-transition-protocol-v5.md). Production MATCH6
supersedes that presentation delay through
[ADR 0046](0046-immediate-role-commit-and-game-modes.md): the first accepted
authoritative `Capture` state makes the changed role eligible for UI and audio
immediately, subject only to normal delivery and rendering. V5 messages remain
decodable for compatibility and hostile-input tests.

The catalogue accepts only the thirteen known IDs and their twenty-six bundled WAV files. Paths are constructed from this allowlist under `Assets/Audio`; a settings value cannot select an arbitrary file. Evader selection, Hunter selection, optional pairing, and a shared 0–100% volume are persisted locally. An audio-device or decoder failure never interrupts the match.

## Consequences

- Initial role assignment and repeated snapshots stay silent.
- An authoritative retag produces at most one cue per client and state version.
- Each player can select and preview cues without changing the protocol or the other PC.
- The package carries only the original WAV assets, not duplicate MP3 files.
- Deterministic tests cover the catalogue, transition filter, and deduplication; physical listening on each audio device remains a manual check.
