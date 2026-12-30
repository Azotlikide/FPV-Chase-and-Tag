# ADR 0041: session-relative lobby latency

## Status

Accepted.

## Context

The transport already exposes a bounded GameNetworkingSockets round-trip
measurement for its authenticated peer. The lobby previously showed that value
only in the global connection summary, which made it difficult to associate the
measurement with a participant. The current real transport remains limited to
one host and one client; the rules engine's larger capacity is not multiplayer
transport evidence.

## Decision

Each client latency is defined as round-trip time to the authoritative host. The
host row displays the average round-trip time of the host's connections to the
participants in the room. In the current two-player transport there is exactly
one peer path, so the host average and client value represent the same pair RTT
and both rows use the existing local native measurement. This is a session-path
quality indicator, not a general Internet speed test. It deliberately does not
probe Google, a signaling endpoint, or any unrelated external service.
It is diagnostic presentation only: the displayed RTT, quality class and color
never enter capture, role or scoring decisions. The indicator neither proves
nor corrects host advantage; the separate fail-closed rules envelope is
defined in [ADR 0042](0042-participant-neutral-capture-envelope.md).

A future multi-client transport must preserve this meaning: each client row
receives its own host-relative RTT and the host row receives their bounded
average. Participant identifiers remain the association key, so adding those
per-client measurements does not require a visual-semantic change.

The application reads the existing native diagnostic snapshot and emits an
in-process, coalescible presentation update every 500 milliseconds. It sends no
new transport or signaling message. The first sample is visible immediately on
both current participant rows; later numeric updates are limited to two per
second, and a quality transition requires two consecutive presented samples.
Disconnect resets both current participant rows to an unknown value immediately.

The five quality classes are: Excellent below 30 ms, Good from 30 through 79
ms, Fair from 80 through 149 ms, Poor from 150 through 249 ms, and Critical at
250 ms or above. The compact lobby value is exact through 999 ms and becomes
`999+ ms` above that, while the accessible description retains the exact value
after the existing 120,000 ms hostile-input clamp. Three compact, evenly spaced
WPF bars encode signal strength while the five classes retain distinct colors.
The small numeric value appears below the bars. High-contrast mode uses system
colors, so bar count and numeric text remain available without color alone.

## Consequences

- The participant list gains a compact fixed latency column to the right of the
  readiness or role status; avatars keep their original alignment and the
  in-game overlay is unchanged.
- Ready/Not ready becomes informational text in every participant row. The
  local readiness action moves to the footer: a guest toggles readiness there,
  while a host sees Ready first and Start match after becoming ready.
- No CurseForge or Minecraft asset is copied into the repository or package.
- No wire-protocol version changes and no public multiplayer claim are created.
- Deterministic tests can prove classification, throttling, association and
  layout, but a two-PC observation is still required before claiming physical
  multiplayer validation for the feature.
