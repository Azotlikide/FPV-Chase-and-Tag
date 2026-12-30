# ADR 0036: bounded local state, sensitive exports, and update launch

## Status

Accepted.

## Decision

User-writable local state is hostile input. `settings.json` is limited to
64 KiB and JSON depth 16. Invalid, oversized, unsafe, or over-depth settings
are moved to a uniquely named quarantine file when possible, safe defaults are
used, and the application displays a path-free warning. Settings, overlay
layout, and update-state saves use a random same-directory file opened with
`CreateNew`, flushed, and atomically renamed over the destination.

Archived run reports remain at most 2,000,000 bytes. The archive refuses
reparse points, opens a candidate with sharing that prevents replacement, and
compares the final handle path with the requested in-archive path before
reading. Exports are bounded and atomically published.

Detailed diagnostic traces remain explicit opt-in data and contain exact
trajectories. Export therefore shows a sensitivity preview and asks for a
second confirmation. Serialization/compression runs outside the UI thread,
reports progress, accepts cancellation, and publishes only a completed
temporary file.

Steam identity sharing is a separate setting. [ADR 0011](0011-local-steam-display-name.md)
defines the default for new profiles and the handling of existing preferences.
With sharing off, peers receive the neutral name `Pilot` and no image. With it
on, only the bounded display name and normalized avatar may be sent. Steam IDs
and local paths remain excluded.

Network avatars are accepted only as structurally valid baseline or progressive
JPEG with exactly 48 × 48 pixels, no more than 1 KiB of metadata, and the
existing 4 KiB wire bound. Local PNG/JPEG sources are limited to 1 MiB, 4096
pixels per dimension, and 16,777,216 pixels before decode.

Update downloads have a 15-minute deadline, at most five redirects, and an
explicit HTTPS host allowlist. They use random `CreateNew` partial files. A
failed Authenticode or signer-pin check deletes the downloaded installer, and
the same checks run again immediately before shell execution.

PowerShell setup output is drained without deadlock but retains at most 16 KiB
per stream. Drive, slash-normalized, UNC, and Windows device paths are redacted
before any failure text can reach the UI.
