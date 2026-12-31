# FPV Chase & Tag contributor guide

Start with the [AI build guide](docs/ai/README.md) and [contribution guide](CONTRIBUTING.md). Run commands from the repository root in PowerShell 7.4+ on Windows x64. Use the .NET 10 SDK selected by [global.json](global.json).

- Check `git status --short` first. Preserve existing work. Use `./tools/bootstrap.ps1` and `./tools/build.ps1`. Report each check that actually ran and any exclusions.
- Use English in code and the app. Keep the [localized README files](docs/i18n/) consistent with [English](README.md). Never claim a release, installation, real flight or multiplayer result without evidence.
- Follow the [validation workflow](skills/fpv-change-validation/SKILL.md) for product changes. Keep tests, previews and packages silent. Isolate synthetic data in the labelled test harness. Keep private evidence and credentials out of Git and release assets.
- Keep scoring on the participating host. Reject malformed and stale input. Keep flight data out of signaling. Never log personal identifiers, addresses, invitation codes or keys.
- Do not change a game installation, open ports, alter firewall rules, register protocols, deploy services or publish releases as part of a build. Obtain separate approval for those operations. Keep telemetry out of public and multiplayer sessions. Preserve third-party mods and never change flight physics.
- Add deterministic tests for changed behavior. Check `git diff --check` and `./tools/audit-publication.ps1 -Scope Candidate` before proposing the patch.
