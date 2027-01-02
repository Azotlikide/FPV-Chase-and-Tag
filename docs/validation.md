# Public validation summary

Use this record to check the evidence for a particular version. Each entry
describes the build, environment and scope observed at that time. Detailed
release logs and participant diagnostics stay private.

[Open limitations](#open-limitations) · [Release checklist](release-readiness.md) · [Changelog](../CHANGELOG.md) · [Documentation](README.md)

## How to read the results

| Evidence | What it establishes |
| --- | --- |
| Published release | A named release and its recorded assets. Check the entry for the exact build, checksums and any failed or skipped jobs. |
| Candidate or unpublished tag | Work evaluated before publication. A pending checksum or a tag alone supplies no download verification. |
| Deterministic tests and isolated WPF renders | Reproducible logic or visual behavior for the listed inputs and scales. These tests cannot establish physical display, game or network behavior. |
| Local processes or an earlier two-PC run | Only the stated transport, network pair, version and scenario. The [two-PC report](network-test-guide.md) explains the distinction. |
| Firsthand report or physical observation | What was seen on the named build and setup. A symptom alone cannot identify its cause. |

Historical references to older protocols, release titles, installation steps
and repository settings describe the original experiment. For current
instructions use the [player guide](ui.md), [update guide](application-updates.md)
and [release rule](release-readiness.md#release-rule).

## `1.0.0` candidate — 2 January 2027

**At build time** · Package checksum pending the verified release workflow.

For the published ZIP, see the [release and asset sizes](https://github.com/Azotlikide/FPV-Chase-and-Tag/releases/tag/v1.0.0) and [SHA256SUMS.txt](https://github.com/Azotlikide/FPV-Chase-and-Tag/releases/download/v1.0.0/SHA256SUMS.txt).
The [source tag](https://github.com/Azotlikide/FPV-Chase-and-Tag/tree/v1.0.0) identifies the exact build.

I chose to release the portable ZIP with the [Windows component terms](legal/windows-distribution.md).
I deferred the [physical and two-PC checks](#open-limitations).
Telemetry remains limited to approved solo tests on the audited build.

## Infection loop

All eleven README files use the same 960 × 376 GIF. All 384 decoded frames
matched the rendered sequence at 20 ms per frame. Player B turns red at
the tag, then joins Player A in pursuit of Player C. The loop resets while
Player B is off screen. This check covers the illustration only.

## Classic loop and player labels

The local Release build passed 121 desktop tests. The isolated WPF harness
rendered 109 views, including the lobby, HUD editor and results. The two HUD
lists share a text baseline for each row. All eleven player guides reference
the same 384-frame Classic animation. These checks cover the presentation
and example names only.

## `0.9.23` candidate — 2 January 2027

Package checksum pending the verified release workflow.

Local dependency inspection of the preceding Windows x64 ZIP identified three external Visual C++ imports. See the [runtime decision](decisions/0073-system-visual-cpp-runtime.md). A presence check does not establish compatibility with every Windows installation. The [open limitations](#open-limitations) still apply.

The Release build passed 121 desktop tests. Isolated dialog checks covered cancellation, the requested download, a browser failure, a missing runtime after retry and resuming when the prerequisite becomes available. The tests used an injected browser action and did not run a real installer.

## `0.9.22` candidate — 2 January 2027

Package checksum pending the verified release workflow.

The Release build passed 120 desktop tests including local agreement storage, rejection, stale receipts and storage failures. The isolated WPF harness exercised agreement, refusal and closing the Windows component dialog. It rendered the dialog at 100% and 150%. Both HUD lists now share one text baseline across columns. These checks use test inputs. The [game and hardware limitations](#open-limitations) still apply.

## `0.9.21` candidate — 30 December 2026

Package checksum pending the verified release workflow.

This public source tree has no published Windows binary yet. Its first commit starts a new history. The update client, package metadata and release notes target [the public repository](https://github.com/Azotlikide/FPV-Chase-and-Tag). The [release checklist](release-readiness.md) applies before a version can be tagged.

On public commit [5b33b9d](https://github.com/Azotlikide/FPV-Chase-and-Tag/commit/5b33b9da5b991cc6953e4f1566699e87d81612b8), [CodeQL](https://github.com/Azotlikide/FPV-Chase-and-Tag/actions/runs/52676670664) completed C#, JavaScript/TypeScript and GitHub Actions analysis. [Windows CI](https://github.com/Azotlikide/FPV-Chase-and-Tag/actions/runs/52676670722), [source quality](https://github.com/Azotlikide/FPV-Chase-and-Tag/actions/runs/52676670790) and [UI compatibility](https://github.com/Azotlikide/FPV-Chase-and-Tag/actions/runs/52676670662) also passed. Recheck each later candidate on its own commit.

On 30 December the old service answered the protocol 1 health check but returned HTTP 404 for readiness. On 31 December (local time), the updated service passed both HTTPS probes, including storage, server configuration and available room capacity. See [room service operations](signaling-operations.md).

**SIMULATION / DEMO** · Two test clients on one PC used the deployed service. The first revision exchanged signals but reported abnormal WebSocket closures. After adding explicit close acknowledgments, the final run created one 45-second room (HTTP 201), verified both directions over WSS, reconnected a client, observed three normal closures (1000), and confirmed expiry and readiness. No game, drone telemetry, second PC, direct gameplay transport or shared Uncrashed lobby was involved.

The clean-checkout command `tools/test.ps1 -SkipNativeProcessTests` excludes the generated native networking, GNS security and private-LAN-interface fixtures. Separate isolated runs are needed to cover those paths. The CI package uses an example signaling origin and no private update client. It never deploys a service.

### Historical evidence from the private beta

All results below refer to earlier private builds. Their commits, tags, archives and workflow logs are outside this public repository. They do not validate the current source revision or establish that a public download exists.

On 30 December 2026 the private 0.9.21 baseline passed 500 managed tests and the SDK security profile for 26 projects. The two npm lockfiles and NuGet advisory check reported no known vulnerabilities. The separate HUD review matched 131 approved reference images using isolated test inputs. No flight or cross-machine test ran.

## Published `0.9.20` — 29 December 2026

The private release contains a 107,352,173-byte ZIP with SHA-256 `9ecfe525caa2a2d8c30ed84ad11f0abd5fa0b7474491d2b12d591748e8a980a5`.

- The release workflow built the unsigned, self-contained Windows x64 ZIP from clean commit `8dd0029`. GitHub marked `v0.9.20` as Latest. The private workflow skipped the separate build provenance attestation.
- The ZIP, SPDX inventory and `SHA256SUMS.txt` matched the published digests. Both checksum entries matched. All 71 payload files matched the manifest. The SPDX inventory covered all 72 files including the manifest. The package excludes the UE4SS runtime.
- CI passed 500 managed tests. The release runner passed 501, including the additional two-process LAN test on one host. Eight local Worker tests, the disposable installer lifecycle and 102 packaged WPF comparisons passed. No game session or two-PC round was tested.
- Source quality verified the SDK security profile on all 26 .NET projects with no warnings or errors. Locked NuGet and npm checks passed. A local actionlint check covered all seven workflows. CodeQL analysis was skipped. The [private checks](toolchain-policy.md#security-checks-on-a-private-repository) provide narrower coverage.

### Signed release record

The read-only check confirmed the annotated tag, commit and immutable release. GitHub CLI 2.107.0 verified GitHub's signed release record and the ZIP, SPDX document and checksum list individually. A repeat check rejected a changed local copy of the checksum list and accepted the original again. See [download verification](windows-code-signing.md#verify-a-portable-download-with-github). The executables remain unsigned under Windows Authenticode.

### Multiplayer on disposable Windows VMs

**SIMULATION / DEMO.** On Windows Server 2022 and Windows Server 2025, each VM ran a host and a client built from the release commit with four native libraries from the verified ZIP. Both passed all 102 integration preparation checks and six peer scenarios. Each host recorded a direct LAN connection with 8 reliable and 100 unreliable acknowledgments.

The scenarios covered exchanging drone profiles, rejecting an unexpected peer identity, encrypted LAN communication, local ICE signaling, clock synchronization, an authoritative capture, a role change and reconnection. Each pair used synthetic data within a single VM. No traffic crossed between VMs. Internet traversal, actual game sessions and play on separate PCs remain unverified for this version.

In an extended run, both pairs maintained encrypted lobbies for more than 105 seconds with 14 clock samples on each side. The Windows Server 2022 client recorded 930 of 931 host states and the 2025 client recorded 939 of 939. These totals include shutdown and cannot establish a packet loss rate. Both tests removed the temporary invitation. Only a separate copy of the test harness selected local transport. Production source stayed unchanged.

### Portable upgrade from 0.9.19

Two unmodified Windows copies of 0.9.19 used an existing GitHub connection. In **Settings → Application updates**, selecting **Download and update** for **0.9.19 → 0.9.20** downloaded the private ZIP and restarted the application automatically. The first run started with an empty target cache. The second downloaded the ZIP again with the previous download present.

Both downloads matched the size and hash above. All 72 installed files matched the independent release archive. The new process displayed **Update completed** and **Version 0.9.20 was installed successfully.** A fresh check from 0.9.20 showed the installed and latest versions as 0.9.20. Settings and HUD layout were unchanged. No pending result, staging folder or backup remained.

The first test confirmed closure but could not confirm the restarted process's exit code. The repeat test kept a process handle open and verified exit code 0 after normal closure. Neither test exercised a fresh GitHub sign-in.

### Recovery checks on Windows Server 2022 and 2025

The six hosted tests checked both published ZIPs before handing the installation to the 0.9.19 helper. Each test used a new profile and separate volume roots for the application and cache.

| Scenario on each Windows version | Helper exit | Relaunched version | Message |
| --- | ---: | --- | --- |
| Complete ZIP | 0 | 0.9.20 | Update completed |
| Locked local file | 4 | 0.9.19 | Update not installed |
| Cached copy shortened to 1 MiB before replacement | 4 | 0.9.19 | Update not installed |

All six runs verified the 72 expected files, a local note, an empty directory, privacy preferences and a HUD setting. No pending result or staging folder remained. These tests did not simulate a power loss during a folder move.

### Telemetry installation and status

With the game closed, checks matched the approved Steam build, the five expected file hashes and one enabled module entry. The published app displayed **Telemetry ready** and **Version: 0.8.10** in Settings. The installation manifest, settings and HUD layout were unchanged after normal closure. This verifies installation status only.

The released installer scripts ran against a disposable copy of the approved game executable. Setup, retry, replacement of a missing UE4SS library, removal and adoption of an identical orphaned module passed. The checks preserved the existing mod entry and backup. The real game installation stayed untouched. A separate 20-case suite covered migration from telemetry 0.8.9, recovery after an interrupted module write and preservation of unknown files.

### Modeled match behavior

**SIMULATION / DEMO.** Two offline runs of the tagged code produced identical traces. The checks covered 94 integration tests and all 203 host and initial Hunter assignments across groups of two through eight. The additional cases included 406 simultaneous contacts and 812 recovery and rematch sequences. With one, three or fifteen missing 25 Hz samples and modeled round trips of 10 to 180 ms, all 840 loss cases paused and resumed with no false captures.

In a separate model with 280 crossings and round trips of 4 to 16 ms, the 95th percentile from contact to host decision was 17.985 ms. Projected arrival at a replica took 29.985 ms at the 95th percentile. Switching which crossing pilot hosted between runs preserved contact time and scores. This model did not measure Internet or display latency, migrate a live host or run the game.

## Published `0.9.19` — 29 December 2026

The private release contains a 107,352,426-byte ZIP with SHA-256 `85f857059ab08095634dec8b52fc007cf63eb774aa1ed690a800bc7d73f2e9cd`.

- The release workflow built the unsigned, self-contained Windows x64 ZIP from the clean tagged commit `e86bc05`. GitHub marked `v0.9.19` as Latest. The separate build provenance attestation job was skipped for this private repository.
- The ZIP, SPDX inventory and `SHA256SUMS.txt` from the workflow matched the three hashes on the release page. Both checksum entries matched. The manifest verified 71 payload files. The SPDX inventory covered all 72 files including the manifest. The [license checks](legal/component-provenance.md) covered 24 documents, 28 audio files and nine visual assets. The package excludes the UE4SS runtime.
- The release runner passed 500 managed tests and exchanged authenticated data between two local processes on one private network interface. A disposable Windows runner installed the same unpublished installer twice, then verified removal and user-state preservation. The check requiring a local copy of the game was skipped.
- All 102 packaged preview images passed the visual checks. The two- and eight-pilot flight views left the central 40% of the screen width and 50% of its height clear at 1600 × 900.
- The HUD integration passed 117 desktop tests and two sets of 102 off-screen Windows renders. Tests covered the 350 ms dark interval, delayed starts, pause, capture, role changes, intermissions, reduced motion, results and rematches. Four- and eight-pilot comparisons used synthetic inputs at 1280 × 720 and 3840 × 2160.
- No physical flight, independent two-PC round or end-user update was observed for this HUD change. The previous solo evidence applies to telemetry 0.8.10. It does not establish multiplayer authorization.

### Portable upgrade from 0.9.18

The published ZIP tests passed on disposable Windows Server 2022 and 2025 runners. Both runs started the real 0.9.18 application, handed the verified ZIP to its original updater and confirmed a new 0.9.19 process. The application consumed the update journal and displayed the success message for 0.9.19. The download cache and application used different volume roots.

All 72 files matched a fresh extraction of 0.9.19. A local note and an empty directory survived. The saved HUD distance option, reduced motion, disabled Steam sharing, disabled diagnostics, disabled reports and disabled startup checks remained in the test profile.

In a separate locked-file test on Windows Server 2025, a local note was held open exclusively. The helper reported failure, reopened 0.9.18 and the app displayed **Update not installed**. All 72 original files and the added data were intact. Neither outcome left a staging or backup directory.

The workflow downloaded both releases before the test started the app. The hosted runs cover the portable helper and restart.

A separate Windows check used an unmodified 0.9.18 copy with an existing GitHub connection and an empty cache for the target ZIP. In **Settings → Application updates**, the application offered **0.9.18 → 0.9.19**. Selecting **Download and update** triggered the private download, replacement and automatic restart. The new process displayed **Update completed** and **Version 0.9.19 was installed successfully.** The downloaded archive matched the release size and SHA-256 above. All 72 installed files matched a separate copy of the official ZIP. The saved settings and HUD layout were unchanged. No pending update result remained.

This check used a separate application folder on the same PC. It did not exercise a new GitHub sign-in, interrupted replacement, separate physical drives or the game.

### Dependency checks

The 29 December dependency checks used the same dependency inputs as the release. The direct and transitive NuGet check passed for 26 projects. npm reported zero known vulnerabilities for both the signaling and Lua tooling lockfiles. The private CodeQL run skipped analysis. Package advisory results alone cannot establish application security.

## Open limitations

**Game integration remains limited to approved private solo telemetry tests on
an audited build.** Keep the module out of public and multiplayer sessions.
See [what I can distribute and how the companion is intended to be used](decisions/0008-real-two-player-integration-boundary.md#distribution-and-play).
Shared-lobby compatibility remains unverified.

- **Gameplay.** A historical host report marked a direct Internet session as
  passed, with two telemetry streams, the same map and 15 captures. It does
  not identify the application versions or prove a shared Uncrashed lobby.
  A future shared-lobby test would need the same map, two
  PCs on separate networks and the candidate's actual invitation protocol.
  It would need to measure visible capture timing, reverse host and initial
  Hunter assignments and check orientation, drone profiles and direction
  markers. Group and retained-rematch claims need separate evidence from
  three to eight PCs.
- **Connectivity.** Earlier direct Internet results cover a particular pair
  of networks. Broader NAT coverage, failures on restrictive networks and
  reconnect behavior remain open for the candidate. No TURN relay is configured.
- **Hardware.** Physical speaker output, cross-monitor movement, DPI changes
  and the behavior of the current HUD over the game need hardware evidence.
- **Distribution.** The [upgrade from 0.9.19](#portable-upgrade-from-0919)
  covers the in-app download with my existing GitHub connection. The [hosted
  checks](#recovery-checks-on-windows-server-2022-and-2025) cover a locked
  local file and an incomplete cache. Fresh sign-in, physical installation,
  power loss during replacement and physical removal still need verification.
  The portable ZIP is unsigned. Trusted installer signing remains optional
  for portable distribution.
- **Repository controls.** Recheck protection, scanning, private reporting,
  actual CodeQL results and artifact provenance against the
  [release checklist](release-readiness.md#public-release-checks). A skipped
  analysis or an unenforced rule leaves that check open.

For each new observation, record the version, date, command or report,
environment, exact scope, outcome and limitations. I keep the detailed evidence in
my private test log. Use the [asset register](legal/asset-provenance.md)
and [third-party notices](../THIRD_PARTY_NOTICES.md) for licensing evidence.
