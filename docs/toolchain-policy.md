# Toolchain policy

Release inputs are either pinned to an immutable version/revision or recorded in generated provenance. A moving major-version label is not release evidence.

## Pinned inputs

- .NET uses the baseline SDK in `global.json`, the `net10.0` LTS target, locked NuGet graphs and locked restore. The exact SDK that produced a package is also written to `MANIFEST.json`. Run `./tools/assert-release-licenses.ps1 -VerifySdk` before building the native dependencies. A new runtime requires a review of its notices against the exact Microsoft source and runtime packs. Update the reviewed version and notice digests in the [release inventory](legal/release-inventory.json) together.
- Node.js is pinned to `22.23.4` in `.node-version` and every workflow that executes the Cloudflare project. npm dependencies remain locked by `package-lock.json`.
- Inno Setup is pinned to `6.7.4`, exact byte length and SHA-256 in `tools/install-pinned-inno.ps1`; its Authenticode publisher is verified before use.
- GameNetworkingSockets.Net and GameNetworkingSockets use immutable Git commits in `tools/build-gns-ice.ps1`. vcpkg requires an explicit reviewed 40-character commit.
- CI can fetch the pinned UE4SS archive as an external test fixture. The Windows package excludes that archive and the UE4SS binaries. A fresh installation or full repair requires consent before fetching a missing dependency from its reviewed upstream release. Verify the pinned byte count and SHA-256 before staging.
- GitHub Actions use full commit SHAs. Container image tags and every installed runner tool must still be reviewed when the release runner image changes.

## Recorded rather than globally pinned

MSVC, Windows SDK, CMake, PowerShell and SignTool can be supplied by a GitHub runner image or a controlled native build host. Compiler updates can legitimately change native output bytes. The package therefore binds every shipped native DLL by name, byte length and SHA-256, while the release workflow binds the exact source commit to `SHA256SUMS.txt` and the public provenance attestation.

This is not a claim that two builds made by different compiler images are byte-identical. Reproducibility is required for repeated builds within the same reviewed toolchain; provenance identifies the exact output that was approved.

## Validation and maintenance

### Dependency decisions for the first release

On 30 December 2026 the project kept the .NET 10 container pair and deferred the Node 26 type definitions while the Worker CI uses Node 22. The Actions refresh includes the cache revision checked in both package workflows. The Worker update changes development dependencies only.

Miniflare 5.20261217.1 requests a nested `ws` 8.23.1 affected by [GHSA-rx28-c24h-x234](https://github.com/advisories/GHSA-rx28-c24h-x234) and [GHSA-w7p6-25gg-jppr](https://github.com/advisories/GHSA-w7p6-25gg-jppr). The [Worker manifest](../deploy/cloudflare-signaling/package.json) makes Miniflare share the reviewed direct dependency, 8.23.4. Remove this override when the upstream pin is patched. Verify the resulting tree with `npm ci --ignore-scripts`, `npm ls ws --all`, the audit and signaling checks. The deployed Worker uses Cloudflare's WebSocket API.

Keep GameNetworkingSockets.Net and its Certificates companion at 0.3.1 for this candidate. NuGet lists MIT for both packages in 0.3.1 and 0.3.3, but their source commits differ. The proposed [0.3.3 update](https://github.com/Azotlikide/FPV-Chase-and-Tag/pull/7) omitted the network harness lock and reviewed package inventory. A coordinated upgrade must account for both locks, the native build, callback layout, version reporting, notices and [package hashes](legal/release-inventory.json). Leave automated security updates enabled.

### Automated checks

| Workflow | Trigger and purpose |
| --- | --- |
| CI | Pushes to `main` or `master`, pull requests and manual runs. The Windows package preflight uses a disposable local tag. The signaling job checks the locked project without deploying it. |
| Source quality | Pushes to `main`, pull requests and manual runs. Verify the .NET security profile, locked package advisories, formatting, pinned PSScriptAnalyzer, measured coverage and locked Lua parsing. |
| CodeQL | Pushes and pull requests targeting `main` or `master`, Monday 04:23 UTC and manual runs. Analyze C#, JavaScript/TypeScript and GitHub Actions workflows when available. |
| Dependency vulnerability audit | Monday 05:17 UTC and manual runs. Check the locked NuGet solution and both npm projects. |
| UI compatibility | Every push to `main`, selected UI pull requests, Tuesday 03:17 UTC and manual runs. Keep both hosted Windows images. |

Scheduled jobs run on the default branch and can be delayed. Push evidence
for a release must identify the approved commit. A manual or scheduled run
cannot replace or cancel a required push run. Superseded work for the same
workflow, trigger and ref can be cancelled. The source quality checks already
run on changes. Only checks with time-dependent inputs get a weekly rerun.
See GitHub's [event reference](https://docs.github.com/en/actions/reference/workflows-and-actions/events-that-trigger-workflows#schedule)
and [concurrency guide](https://docs.github.com/en/actions/how-tos/write-workflows/choose-when-workflows-run/control-workflow-concurrency).

### Security checks on a private repository

The required Source quality run includes the [security rules in the .NET SDK](https://learn.microsoft.com/en-us/dotnet/core/project-sdk/msbuild-props#analysislevelcategory).
After a locked restore, run `./tools/check-security-profile.ps1` on Windows.
It rebuilds the solution with `AnalysisLevelSecurity=10.0-all`, treats warnings
as errors and verifies the compiler inputs for every solution project. The
check fails if a project skips analysis or lacks either SDK analyzer or the
requested configuration. No GitHub Code Security license is needed for this
step. CI also checks the Worker with strict TypeScript settings, parses its
JavaScript tests and enforces the repository's workflow policies.

These checks do not provide CodeQL data-flow analysis. The CodeQL workflow
reports its availability separately. A skipped job supplies no analysis
evidence. GitHub Actions usage and package registry access still apply.

The NuGet job treats audit source failures and all advisory levels as errors.
It reads the version 1 JSON report without restoring a second time. Each npm
lockfile gets one explicit audit with a high severity failure threshold.
Dependabot checks Actions, NuGet, Docker and both npm directories weekly.
Routine minor and patch updates for Actions, NuGet and signaling are grouped
by ecosystem. Major upgrades and security updates remain outside these groups.
Review [NuGet audit codes](https://learn.microsoft.com/en-us/nuget/concepts/auditing-packages),
[npm audit thresholds](https://docs.npmjs.com/cli/v10/commands/npm-audit/)
and [Dependabot groups](https://docs.github.com/en/code-security/reference/supply-chain-security/dependabot-options-reference#groups).

Allow only reviewed full action commit SHAs. Review each upstream commit,
the requested scopes and the action runtime before merging a pin update.
Public workflows check out only this repository and discard credentials.
Private validation runs separately against an immutable revision.
CodeQL's explanatory skip job has no repository
permissions. Only the analysis job can upload security events. A private
repository requires actual service availability and the explicit
`CODEQL_PRIVATE_GHAS_ENABLED` declaration from [ADR 0023](decisions/0023-explicit-codeql-availability-gate.md).
A skip does not establish scan coverage. See GitHub's
[secure use reference](https://docs.github.com/en/actions/reference/security/secure-use)
and [CodeQL workflow configuration](https://docs.github.com/en/code-security/reference/code-scanning/workflow-configuration-options).

## Release inputs

Dispatch `release-draft.yml` with the existing exact stable `tag`, a short
plain-text `summary` and a `kind`. Both publication paths use the tag alone
as the title. The build reads the matching changelog section and the verified
ZIP from its approved checkout. The summary, download and checksum links,
ZIP SHA-256 and tagged validation reference stay outside the launcher markers.
The publisher verifies the separate notes artifact without checkout.
See [ADR 0069](decisions/0069-release-identity-and-validation.md) for the gates.
