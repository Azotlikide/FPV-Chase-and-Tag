# Game integration feasibility

This historical record covers the initial read-only audit on **19 October
2026** and subsequent solo probes. The initial inspection used repository,
Windows and Steam registry data, Steam-declared libraries and the Uncrashed
installation directory. It did not modify or launch the game.

For current behavior see [telemetry management](ui.md#manage-telemetry),
the [telemetry protocol](telemetry-protocol.md) and [validation limits](validation.md#open-limitations-before-v1).

## Conclusion

The initial audit found a plausible way to read the local drone's position.
A subsequent solo flight produced 1,100/1,100 positions over 40 seconds at
27.52 Hz, normalized to metres, followed by a spatial discontinuity during a
reset. The audit found no official public external telemetry API. The result
applies to the tested build and solo flight only.

Keep the module out of public and multiplayer sessions.

## Physics 3.0 recheck — 24 October 2026

Steam build `26145167`, displayed as `3.0.1.0`, still used Unreal Engine
**4.27** and `.pak` archives. Its 86,072,336-byte executable had SHA-256
`7ADECB40BA7D89829B5B280343C8BE0BBD27C29F6C6249EEE39975D14060A38C`.
Changes to flight physics, collisions, PID tuning, Turtle/Auto-Turtle and
multiplayer made it necessary to recheck resets, discontinuities and capture.

UE4SS 3.0.1 loaded `FPVChaseAndTagTelemetry` on this build. Menu output
remained deliberately invalid in that version. In a stationary Mobula8 solo
flight on Warehouse, 552/552 positions were valid over 20.01 seconds at
27.64 Hz. The probe recorded no gap, non-finite value or spatial jump.
It covered local pawn acquisition, rate, session, map and format. High-speed
crossings, Turtle/Auto-Turtle, respawn and two-PC captures were outside this
observation.

Installer `0.6.0-preview.8` pinned this fingerprint. Application `0.6.0-preview.25` recognized migration from the previous build and offered an update only when the executable matched it. An unknown version blocks installation and repair with **Game update detected**. See the [compatibility decision](decisions/0013-game-build-compatibility-gate.md).

## Initial audit environment

The following snapshot predates both the solo probes and the Physics 3.0 recheck. It describes one PC in October 2026. Use the [toolchain policy](toolchain-policy.md) for current build requirements.

| Item | Observed result | Meaning |
|---|---|---|
| System | NT `10.0.26200.9711`, `25H2`, AMD64 | The legacy registry product field reported “Windows 10 Pro”. |
| PowerShell | `7.6.5` | Sufficient for milestone 1 tooling. |
| Git | `2.53.0.windows.3` | The initial repository had no commits or remote. |
| GitHub CLI | absent | Repository creation was deferred at the time. |
| .NET | repository-local SDK `10.0.402`, local runtime `10.0.13` | Non-admin installation under ignored `.dotnet/`. |
| Steam | 2 declared libraries | Discovery used Steam's library list. |
| Uncrashed | AppID `1682970`, Steam build `25207393`, 20,441,853,688 bytes | The local target is reproducibly identified. |
| Shipping executable | 83,906,064 bytes, SHA-256 `D006459DD1D12CC64134D0AB349AEF29C2BE388684B2BD24AE9E8839FE94D782` | Fingerprint applies only to the audited local build. |
| Unreal Engine | UE `4.27` source paths in the audited executable and `4.27.2-18319896` in an older local log | Live loading had yet to be tested at this point. |
| UE4SS | no UE4SS DLL, proxy DLL or `Mods/mods.txt` marker | The inspected copy had no detected installation. |
| Other modifications | ReShade/DLSS-related items detected | Installation must preserve them and detect proxy-DLL conflicts. |

Run the redacted audit with `./tools/diagnose.ps1`. It writes `artifacts/diagnostics/local-audit.json`, which is ignored by Git. Paths, Steam owner data and account identifiers are omitted by default.

## Official interfaces and map editor

- The [official Steam store page](https://store.steampowered.com/app/1682970/Uncrashed__FPV_Drone_Simulator/) confirms the AppID, Windows x64, multiplayer, Workshop and environment/track editor.
- The [official Workshop page](https://steamcommunity.com/workshop/about/?appid=1682970) documents ready-to-use environments and races, not a telemetry API, rules language or access to player positions.
- In a [developer-marked reply dated November 17, 2024](https://steamcommunity.com/app/1682970/discussions/0/4635986990492354275/), the developer says there was no API and mentions only `Ctrl+Shift+I` for an in-game orientation, position and angular-speed display.

Map-editor support alone cannot establish that Chase & Tag rules can be embedded in a map.

## `drone-swarm-rs` lead

The audit reviewed `uncrashed-telemetry-mod` in the [drone-swarm-rs repository](https://github.com/laanwj/drone-swarm-rs) on `main`. See its [MIT license](https://raw.githubusercontent.com/laanwj/drone-swarm-rs/main/LICENSE.md).

The reviewed UE4SS Lua script located `BP_FPVDrone_Pawn_C`, called
`K2_GetActorLocation()`, emitted Unreal coordinates in centimetres and
reacquired a newly created pawn. Several constraints prevented direct reuse.

- Installation and IPC targeted Linux/Wine. The README specified UCFV v1 at 132 bytes while the reviewed script emitted v2 at 140 bytes.
- A constant file size cannot make concurrent regular-file reads atomic. The process CPU clock, `os.clock()`, is unsuitable for game durations or cross-PC synchronization.
- Map identity, session epochs and reliable teleport or respawn boundaries were missing. Reflected fields were build-specific and crash state was unavailable.
- The author recommended offline use and warned about multiplayer risk.

The project used these observations to form test hypotheses without copying code or protocol. The [initial IPC decision](decisions/0002-local-telemetry-ipc.md) defined the first packet format. [ADR 0047](decisions/0047-telemetry-v2-drone-profile-and-orientation.md) records the subsequent protocol revision.

## UE4SS and permission gate

[RE-UE4SS](https://github.com/UE4SS-RE/RE-UE4SS) exposes UObject reflection and Lua scripting. Its [documentation](https://docs.ue4ss.com/) describes game-specific compatibility requirements. The audit used `v3.0.1`. Consult the [third-party notices](../THIRD_PARTY_NOTICES.md) for licensing and redistribution details.

The owner approved the milestone 2 solo test on 19 October 2026 and reports permission for [free public distribution of the companion for private play among friends](decisions/0008-real-two-player-integration-boundary.md#distribution-and-play). The project currently limits game integration to solo tests on the audited build. Shared-lobby compatibility remains unverified. Deployment requires a closed game, local player consent, pinned provenance and hashes, a manifest, backups, reversible validation and collision checks. These integration limits do not change the [project license](../LICENSE).

The official 5,523,402-byte `UE4SS_v3.0.1.zip` asset is pinned at SHA-256 `4B47D4BCEDDD2F561A4E395BFA00924CCFC945AF576A2D0C613E6537846C57EC`. Its two DLLs lacked Authenticode signatures at inspection. The hash verifies bytes independently of publisher identity. For the current consented upstream download, see [telemetry management](ui.md#manage-telemetry).

## Platform and networking

The [Windows desktop decision](decisions/0001-dotnet-10-wpf.md) selected WPF and [.NET 10 LTS](https://dotnet.microsoft.com/en-us/platform/support/policy/dotnet-core).

Milestone 1 left transport selection open. The [later investigation](internet-p2p-preparation.md) chose [GameNetworkingSockets](https://github.com/ValveSoftware/GameNetworkingSockets/blob/master/README_P2P.md) with ICE and custom signaling. Restrictive NAT pairs can fail without a relay. The [Steam Datagram Relay documentation](https://partner.steamgames.com/doc/features/multiplayer/steamdatagramrelay) ties certificates and tickets to an AppID and Steam PKI. This project cannot use Uncrashed's AppID as authorization.

## Milestone 2 exit gates

The solo investigation covered local positions, normalization, IPC, a map
identifier, reset and gap boundaries and removal from the tested game folder.
It did not observe a transition between two maps or establish comparable CPU
use with the module disabled. Milestone 2 closed with those limitations. The
[validation summary](validation.md) distinguishes these observations from later
builds and from the outstanding multiplayer review.
