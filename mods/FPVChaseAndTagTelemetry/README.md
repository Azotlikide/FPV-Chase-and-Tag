# FPVChaseAndTagTelemetry

This experimental UE4SS module gives **FPV Chase & Tag** read-only access to
the locally controlled drone in Uncrashed. The approved integration scope is
a private solo test on the audited build. Keep it out of multiplayer and
public sessions.

## What the module reads

On the game thread, the sampler checks the local PlayerController and its
possessed `BP_FPVDrone_Pawn_C`. It reads position, pitch, yaw, roll and map
identity. Diagnostic records can describe up to seven other player-controlled
Pawns using process-local tokens. Native addresses, player names and account
identifiers stay out of these records. The module has no network transport,
flight control, widget scans, screen capture or map-loading hooks.

An asynchronous loop writes alternating 512-byte frames to the existing
1,024-byte `Scripts/uncrashed-v2.bin` file. Component 0.8.10 waits if the
file is missing or its size is wrong. Only the installer initializes it.

The Lua producer leaves the legacy profile fields empty. The companion reads
the saved `Current.drone` and matching `Thumbnail.jpg` after checking the
game build. It can show the confirmed name while artwork is pending. The
separate authenticated direct profile protocol uses a bounded PNG and a
display name. See [ADR 0063](../../docs/decisions/0063-keep-profile-discovery-outside-the-game.md).

## Installation and removal

Use the companion's manifest-driven setup with explicit consent and
Uncrashed and UE4SS closed. A fresh installation or full repair can reuse
a verified staged copy of UE4SS 3.0.1 or download the pinned archive from
GitHub. Status checks, a module-only update and removal need no download.
See [ADR 0071](../../docs/decisions/0071-separate-ue4ss-download.md).

For removal, close the game and use **Uninstall** in Telemetry settings.
The manifest distinguishes owned files from pre-existing content. Preserve
other mods and review warnings about changed files. The archived manifest
and any local recovery data remain private.

See the [protocol and solo validation prerequisites](../../docs/telemetry-protocol.md).
