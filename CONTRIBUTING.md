# Contributing to FPV Chase & Tag

You can help by reporting a reproducible problem, improving a guide, adding a regression test or changing the app. Search [existing issues](https://github.com/Azotlikide/FPV-Chase-and-Tag/issues) before opening a new one. Use [Support](SUPPORT.md) for ordinary problems and [Security](SECURITY.md) for private reports.

Read the [code of conduct](CODE_OF_CONDUCT.md), [privacy notice](PRIVACY.md) and relevant [architecture decisions](docs/decisions/). Keep each change focused on one outcome.

## Build from source

Working with an AI assistant? Start with [AGENTS.md](AGENTS.md) and the [build walkthrough](docs/ai/README.md).

Use Windows x64, Git, PowerShell 7.4 or later and a supported .NET 10 SDK compatible with [global.json](global.json). From the repository root, run each command separately and stop on failure.

```powershell
./tools/bootstrap.ps1
./tools/build.ps1
```

Bootstrap checks the SDK. If you need a repository-local SDK, the explicit `./tools/bootstrap.ps1 -InstallLocalSdk` option downloads it into `.dotnet/`. The default build restores locked dependencies and builds the solution in Release mode. A source build alone does not provision service configuration or generate the native ICE runtime. See [configuration](config/README.md) and [toolchain policy](docs/toolchain-policy.md).

## Choose the right checks

| Change | Checks and limits |
| --- | --- |
| Documentation or community files | Preview the changed Markdown, check links and form fields, and run `git diff --check` and `./tools/audit-publication.ps1 -Scope Candidate`. |
| Managed code on a clean checkout | On a test machine authorized for local listeners, use `./tools/test.ps1 -SkipNativeProcessTests`. It still runs the local signaling service test. Record the explicit native exclusions. |
| Native transport | The default `./tools/test.ps1` needs the pinned [GNS build](tools/build-gns-ice.ps1). The private LAN listener additionally requires explicit consent and `-IncludePrivateLanTest`. See [ADR 0022](docs/decisions/0022-explicit-native-process-test-gate.md). |
| WPF or interaction behavior | Follow the [change validation workflow](skills/fpv-change-validation/SKILL.md) before editing. Render the affected Release states, compare them with the baseline at the relevant scales and measure the requested geometry. Update the [component reference](docs/ui-elements/README.md). |

The clean-checkout exclusion covers native networking, GNS security and the private-LAN-interface process scenarios. It cannot be combined with `-IncludeNativeIce` or `-IncludePrivateLanTest`. A skipped scenario supplies no evidence for that path.

For the [Cloudflare signaling service](docs/signaling-service.md), use the Node.js version in [.node-version](.node-version). The following checks start a **local** test runtime and build a deployment dry run. Use an environment authorized for local test listeners.

```powershell
Push-Location deploy/cloudflare-signaling
try {
    npm ci
    if ($LASTEXITCODE -ne 0) { throw 'Dependency installation failed.' }
    npm run check
    if ($LASTEXITCODE -ne 0) { throw 'Signaling checks failed.' }
}
finally {
    Pop-Location
}
```

## Keep the boundaries intact

- Use English for code identifiers, interface text and technical documentation. Keep localized player guides in [docs/i18n](docs/i18n/). Respect the boundaries between Core, Telemetry, Networking, Integration, Persistence, Installation, Updates, App and Signaling.
- Add deterministic tests for behavior changes. Use injectable monotonic clocks and map timestamps into the host's time base before comparing them.
- The participant host decides captures and scores. Signaling carries only rendezvous data. Bound all inputs, queues, downloads and archives. Reject stale, oversized, non-finite and incoherent data.
- Keep synthetic scenarios in isolated test harnesses permanently labeled `SIMULATION / DEMO` and outside the primary package. Use fictional data in tests and review images.
- Keep automated checks and preview renders silent. Only desktop startup may enable the audio player. Test cue selection with [a recording test double](tests/FPVChaseAndTag.App.Tests/RecordingRoleAudio.cs) and leave system volume and player preferences untouched.
- Keep the UE4SS archive and runtime out of distributed packages. Preserve its notices and the [verified upstream download](src/FPVChaseAndTag.Installation/TelemetryInstallationManager.Archive.cs) for consented installation or full repair. Use isolated fixtures for setup tests.
- Obtain explicit authorization before changing game files, installing UE4SS, starting a public service, opening a port, adding a firewall rule or registering a URI scheme. Installation and removal must preserve third-party files and follow an idempotent manifest. The approved game test is limited to private solo telemetry on an audited build. Do not use the module in public or multiplayer sessions.
- Never control a drone, change flight physics, impersonate Steam or bypass anti-cheat protections.

## Open a pull request

Use the [pull request template](.github/PULL_REQUEST_TEMPLATE.md). Explain the user-visible outcome, link the issue if applicable, list commands and observed results, and call out skipped checks, privacy implications and migration steps. Include redacted before-and-after images for visual changes. Update relevant guides and the [changelog](CHANGELOG.md) when behavior changes. Record architectural decisions in [docs/decisions](docs/decisions/).

Review the diff and any new files. Exclude secrets, local credentials, personal paths, identifiers, raw traces, reports, crash dumps, downloaded game files, UE4SS archives and build artifacts. Use `./tools/diagnose.ps1` for local discovery with its redacted defaults. Review all output before sharing it.

Only report physical, multiplayer, Internet, relay, installer or update results supported by recorded evidence. Maintainers retain the detailed local record and publish a [redacted summary](docs/validation.md). See the [release checklist](docs/release-readiness.md) for publication requirements.

## Licensing

By contributing, you confirm that you have the right to submit the work under [GPL-3.0-only](LICENSE). Document the source, license, modifications and required notices for third-party components and assets. Check the [notices](THIRD_PARTY_NOTICES.md) and [asset register](docs/legal/asset-provenance.md) before adding material. Do not include incompatible work.
