# ADR 0009 — Application-managed local telemetry lifecycle

- Date: 20 October 2026
- Status: implemented; first-run UX and isolated install/remove fixture validated

## Decision

Move UE4SS and telemetry lifecycle logic into the shared `FPVChaseAndTag.Installation` boundary. Both the private-match harness and `FPVChaseAndTag.exe` consume this one manager.

On normal application startup, a missing, outdated or inconsistent manifest opens a blocking permission surface. Nothing is written until the local user selects the explicit install action. Installation discovers the audited Steam build, refuses to operate while Uncrashed or UE4SS is running, stages only hash-pinned embedded payloads under local application data, and delegates file mutation to the existing manifest-driven PowerShell scripts. The application never installs a firewall rule, opens a permanent port, controls a drone or disables Windows protections.

Settings exposes a separate Telemetry surface with install/update, repair/reinstall and uninstall actions. Removal remains manifest-driven and preserves unrelated mods. Repair removes only recorded owned files before reinstalling; unexpected modified files are preserved and can therefore cause a safe conflict instead of being overwritten.

Telemetry readiness is derived from the audited game fingerprint and the actual managed file hashes, not from the informational installer-version string alone. A recognized immediately previous telemetry-module hash is an explicit update candidate. When the UE4SS core remains verified, that update replaces only the telemetry module and its manifest record; it does not remove or reinstall UE4SS, rewrite the mod registry or recreate the mutable IPC file. If the process stops after the module replacement but before the manifest replacement, the combination of the current approved module with the recognized prior manifest record is a recoverable update state. The next explicit update completes the manifest transition instead of falling through to full repair.

Every install, update, repair and removal is serialized first inside the application process and then through an exclusive lock file below the bounded installation-state directory. Lock acquisition is cancellable, times out, and rejects a reparse-point lock or state directory. The game-closed check is repeated immediately before each game-file or active-manifest mutation. These controls reduce races between two application instances and between payload verification and mutation; they do not claim control over unrelated external tools.

The selected action is also revalidated after acquiring that lock without broadening consent. A stale install request may become a no-op when another process has already completed installation, but it cannot become an update or repair. A stale update likewise cannot become a repair. The operation stops with a stable state-changed result, refreshes the UI and requires the user to select and, for repair, reconfirm the newly applicable action. The explicit Repair / reinstall action always performs the advertised manifest-driven removal and verified reinstall when the current state still has an active managed installation.

The original surface read protocol-v1 data only. [ADR 0047](0047-telemetry-v2-drone-profile-and-orientation.md) moves current installations to a v2 IPC exposing bounded local orientation and selected-drone identity while retaining v1 only for migration. Captured drone pixels remain outside IPC in a separate consented local cache; [ADR 0048](0048-user-triggered-drone-thumbnail-and-direct-profile.md) governs their optional bounded transfer over authenticated direct GNS.

## Consequences

- A friend receives one extracted ZIP and interacts only with the graphical application for telemetry setup.
- A one-time local consent and a closed game during file changes remain unavoidable safety gates.
- The embedded UE4SS archive and module are verified against hard-coded SHA-256 values before staging and again after copying.
- A telemetry-module migration preserves the verified UE4SS core, unrelated manifest properties, the enabled mod registry and the legacy 256-byte IPC file unchanged while creating the separate 1,024-byte v2 IPC file. Isolated fixtures cover the normal migration, an interrupted module/manifest transition and exclusive lock behavior.
- A current manifest is not trusted by name alone: paths must remain inside the recorded game binary directory, mutable telemetry size must be exact, managed files must exist with recorded hashes, and the module registry entry must remain enabled.
- Removal performs a complete fail-closed preflight before its first mutation. Every manifest path is canonicalized and checked against an exact file/directory allowlist; traversal, external absolute paths, reparse points, duplicated records, partial UE4SS ownership and external backups are rejected. Deterministic fixtures prove these rejections leave external sentinels and the managed installation untouched.
- If the payload remains but the active manifest has disappeared, ordinary removal deliberately does nothing. Recovery requires a separately validated, hash-derived recovery manifest and a fresh isolated-fixture pass; neither the application nor the maintainer may infer broad ownership and delete files ad hoc.
- Automatic telemetry setup does not imply a validated two-game match; real runtime behavior still requires separately recorded two-PC evidence.
- The serialization and recovery fixtures are filesystem tests only. They are not evidence of a real-game installation, UE4SS runtime behavior or multiplayer validation.
