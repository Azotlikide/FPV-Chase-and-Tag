# FPV Chase & Tag documentation

FPV Chase & Tag is an unofficial Windows x64 companion for Uncrashed: FPV Drone Simulator.
Start with the task you want to complete. The [project overview](../README.md) introduces the app and the [changelog](../CHANGELOG.md) lists changes by version.

> [!WARNING]
> The owner reports permission for [free public distribution of the companion for private play among friends](decisions/0008-real-two-player-integration-boundary.md#distribution-and-play). The current procedure covers consented **private solo telemetry tests** on an audited build. Keep the module out of public and multiplayer sessions. Compatibility with shared Uncrashed lobbies remains unverified.

## For players

Find packaged builds in [Releases](https://github.com/Azotlikide/FPV-Chase-and-Tag/releases). For a source checkout, see [build instructions](../CONTRIBUTING.md#build-from-source) or the [AI build guide](ai/README.md).

| I want to… | Start here |
| --- | --- |
| Download and run the Windows app | [First launch](../SUPPORT.md#first-launch) |
| See the HUD, rules and victory screen | [Visual tour](tour.md) |
| Check current support and future plans | [Compatibility](../README.md#compatibility) and [roadmap](roadmap.md) |
| Remove the companion and telemetry | [Uninstall](../SUPPORT.md#uninstall) |
| Choose what other pilots can see | [Profile sharing and local data](../PRIVACY.md) |
| Check compatibility or remove the module | [Manage telemetry](ui.md#manage-telemetry) |
| Understand invitations, readiness and results | [Lobby and HUD guide](ui.md) |
| Move a HUD element or recover a hidden one | [Edit the HUD](ui.md#edit-the-hud) |
| Update the app | [Application updates](application-updates.md) and [earlier beta guidance](private-updates.md) |
| Troubleshoot a symptom or report a bug | [Support](../SUPPORT.md) |
| Report a vulnerability or an exposed secret | [Private reporting instructions](../SECURITY.md#reporting-a-vulnerability) |
| Check what was actually tested | [Evidence and limitations](validation.md) |

## For contributors

[Build and test from source](../CONTRIBUTING.md) · [Code of conduct](../CODE_OF_CONDUCT.md) · [Architecture decisions](decisions/)

| Task | References |
| --- | --- |
| Trace a capture, role change or score | [Rules engine](rules-engine.md) and [Infection rotations](decisions/0050-authoritative-infection-rotation-series.md) |
| Follow data from the game to a participant | [Local telemetry](telemetry-protocol.md), [drone profiles](decisions/0063-keep-profile-discovery-outside-the-game.md) and [networking](networking.md) |
| Review room creation and peer authentication | [Signaling service](signaling-service.md), [group sessions](decisions/0049-authenticated-three-to-eight-participant-session.md) and [threat model](security/threat-model.md) |
| Change the Windows interface | [Design system](ui-design-system.md), [component catalog](ui-elements/README.md) and [validation workflow](../skills/fpv-change-validation/SKILL.md) |
| Prepare a release | [Release checklist](release-readiness.md), [toolchain](toolchain-policy.md), [signing policy](code-signing-policy.md) and [distribution options](windows-code-signing.md) |
| Check redistribution requirements | [License](../LICENSE), [copyright](../COPYRIGHT.md), [third-party notices](../THIRD_PARTY_NOTICES.md) and [asset provenance](legal/asset-provenance.md) |

## Earlier investigations

These records explain decisions made against earlier builds. Use the guides above for current procedures.

- [Initial game audit and Physics 3.0 recheck](feasibility.md)
- [Internet transport selection](internet-p2p-preparation.md) and [two-PC test evidence](network-test-guide.md)
- [Runtime footprint and Rust feasibility](rust-rebuild-feasibility.md)
