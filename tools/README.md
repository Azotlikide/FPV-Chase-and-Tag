# Repository tools

All scripts are non-admin by default. A script that installs or removes the telemetry module requires explicit user consent and keeps the game-closed, manifest-driven safety gates documented in the source.

| Script | Purpose |
|---|---|
| `bootstrap.ps1` | Verify the supported .NET SDK; optional repository-local SDK install |
| `build.ps1` | Deterministic single-node Release/Debug build |
| `test.ps1` | Aggregate deterministic tests; reports optional/physical scenarios separately |
| `audit-publication.ps1` | Scan the Git candidate for secrets, private paths, endpoints, and generated content |
| `fetch-package-dependencies.ps1` | Fetch only pinned, hash-verified package inputs; never installs them |
| `build-gns-ice.ps1` | Build the pinned native GNS/ICE runtime into ignored artifacts |
| `package-app.ps1` | Build the portable product package and manifest |
| `new-deterministic-zip.ps1` | Create the portable ZIP with ordinal entries, normalized metadata, and a fixed timestamp |
| `generate-release-sbom.ps1` | Download the size/hash-pinned Microsoft SBOM Tool and generate the release SPDX 2.2 manifest |
| `run-powershell-analysis.ps1` | Download the size/hash-pinned PSScriptAnalyzer package and scan every tracked PowerShell script |
| `build-installer.ps1` | Validate the portable package and create the exact Windows setup asset |
| `diagnose.ps1` | Share-safe local discovery and redacted diagnostics |
| `probe-telemetry.ps1` | Observe local telemetry for a bounded interval during an approved solo test. Keep the JSON under `artifacts/` private as it can contain positions and map identifiers. |
| `drone-profile-probe.ps1` | Developer-only, consent-gated selected-drone UI diagnostic; installs and removes an isolated UE4SS probe by manifest |
| `render-ui-previews.ps1` | Run the separate test-only UI renderer; waits for that harness and refuses to overwrite existing evidence. The primary application exposes no preview switch. |
| `deploy-cloudflare-signaling.ps1` | Consent-gated Cloudflare deployment for a maintainer |
| `install-telemetry-mod.ps1` / `uninstall-telemetry-mod.ps1` | Manifest-driven local telemetry setup/removal |

`package-network-test.ps1`, `package-private-match-test.ps1`, diagnostic harnesses, and probe/design utilities are maintainer tools. They are not application release products and must not be attached to a public V1 release.

## Selected-drone profile diagnostic

Run this only against the audited local Uncrashed build and UE4SS installation. `Install` and `Remove` require the game to be closed and explicit consent; `Capture` requires the game to be running with the **Current settings** card visible.

```powershell
.\tools\drone-profile-probe.ps1 -Action Status
.\tools\drone-profile-probe.ps1 -Action Install -ConsentToModifyGame
.\tools\drone-profile-probe.ps1 -Action Capture
.\tools\drone-profile-probe.ps1 -Action Remove -ConsentToModifyGame
```

The bounded JSON report and any supported local preview stay under ignored test artifacts. The command does not change the production telemetry module or protocol, and the probe must be removed after the diagnostic.
