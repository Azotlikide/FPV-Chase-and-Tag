FPV Chase & Tag — Private Match Test
MAINTAINER HARNESS | APPROVED SOLO TELEMETRY ONLY

This unsigned tool is separate from the public application. Only the audited
Uncrashed build is eligible for a solo telemetry check. Do not run the module
in a private multiplayer lobby or public session. Host, client and preflight
commands can change the installation or start the game and are outside the
approved scope. This tool does not control a drone or change flight physics.

SOLO SETUP
1. Verify the SHA-256 I supplied with the test build. Extract the complete ZIP
   into a new directory. Keep Defender and Windows Firewall enabled.
2. Close Uncrashed. Run FPVChaseAndTag-PrivateMatchTest.exe status to check
   the existing installation. Stop on any ownership or compatibility issue.
3. For an approved solo test, run FPVChaseAndTag-PrivateMatchTest.exe setup
   and review the consent prompt. Type INSTALL only to authorize local setup.
   If Steam finds several installations, use --game-dir with the full path
   to the audited installation's Uncrashed\Binaries\Win64 directory.

The ZIP contains the read-only telemetry module and its installer scripts.
UE4SS 3.0.1 is an external dependency. Setup reuses an exact verified staged
archive or downloads it from the upstream GitHub release after consent.
The installer checks the archive size and SHA-256 before changing game files.
Without a verified local archive, offline setup cannot proceed.

REMOVAL
Close Uncrashed. Run FPVChaseAndTag-PrivateMatchTest.exe remove and type
REMOVE to confirm. Removal checks the ownership manifest and preserves
unrelated mods. If a check fails, keep the manifest for manual review.

SIMULATION / DEMO — CONNECTION PROBES
The separate network probes use synthetic data. A probe host requires an
approved signaling endpoint through --endpoint or FPVCT_SIGNALING_ENDPOINT.
Use HTTPS. The connection probe alone also supports HTTP on numeric loopback.
A client uses the endpoint in the private invitation. No public endpoint or
organizer key is supplied. Never publish invitations or credentials.
Signaling carries rendezvous data. Direct peers learn each other's network
address. No TURN relay is included. Probe results do not verify gameplay.

LICENSES
See Documentation for GPL-3.0-only, copyright and third-party notices.
