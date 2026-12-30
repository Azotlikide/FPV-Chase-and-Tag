# Runtime footprint and Rust rebuild feasibility

**Historical engineering study · 7 November 2026**

The measurements below describe the v0.7.17 baseline. For later decisions see
[temporary diagnostic journals](decisions/0045-bounded-temporary-diagnostic-journal.md),
[telemetry v2](decisions/0047-telemetry-v2-drone-profile-and-orientation.md),
[group sessions](decisions/0049-authenticated-three-to-eight-participant-session.md)
and [saved drone profiles](decisions/0063-keep-profile-discovery-outside-the-game.md).
Use the [documentation index](README.md) for current procedures.

## Executive decision

The study recommended retaining .NET 10 and WPF and measuring the largest
resource costs before considering a Rust rewrite.

The investigation included no Rust implementation. It predates the changes
linked above. Its measurements cannot establish the current client's CPU,
RAM or GPU usage or its behavior in a multiplayer game.

The repository contains a mature Windows-specific WPF surface, a deterministic
rules engine, a bounded telemetry pipeline, authenticated GameNetworkingSockets
transport, an updater, installation safeguards, and extensive deterministic
tests. Replacing all of those at once would trade known behavior for a long
parity and security project before producing evidence that CPU, RAM, or GPU use
is materially lower.

The study proposed five steps in order.

1. Replace the large in-memory detailed-diagnostic trace with a bounded,
   append-only temporary spool and measure the result.
2. Establish repeatable idle, lobby, active-match, overlay and diagnostic
   export performance baselines.
3. Optimize measured .NET/WPF hot spots without weakening validation or
   packaging safety.
4. Prototype one isolated Rust component, preferably a non-UI helper, and
   compare it against the same workload.
5. Consider a full rewrite only if the prototype demonstrates a material
   improvement that cannot be obtained safely in the existing architecture.

Rust can reduce managed-runtime overhead in code that is actually rewritten,
but it does not remove UE4SS, the Lua telemetry module, the native
GameNetworkingSockets stack, cryptographic libraries, the signaling service,
or the need for a Windows UI renderer. A language change also does not reduce
wire traffic unless the protocol and serialization change.

## What was and was not measured

This report uses read-only inspection of the current source tree, the existing
v0.7.17 portable ZIP, the normal Release build output, and the two private
detailed-diagnostic exports supplied for this investigation. It did not launch
Uncrashed, install or update UE4SS, start a service, create a network session,
or run a real multiplayer match.

No representative process trace was supplied for `FPVChaseAndTag.exe`.
Consequently, this report does **not** claim a measured steady-state RAM, CPU,
GPU, disk-I/O, or network-bandwidth value. Package size and diagnostic export
size are measured; live resource behavior is not. Serialized JSON size must
not be presented as process working set: Windows working set includes both
private and shared resident pages and is only a momentary view.

### Observed static footprint

| Item | Observed size | Meaning |
|---|---:|---|
| v0.7.17 portable ZIP | 112,271,341 bytes (107.07 MiB) | Download artifact |
| ZIP contents | 223,067,348 bytes (212.73 MiB) | Extracted files, summed |
| Main self-contained WPF executable | 143.44 MiB | Includes the .NET/Windows Desktop runtime and managed application bundle |
| Dedicated self-contained updater | 35.89 MiB | Separately runnable update helper |
| GNS/protobuf/crypto native DLLs | 18.94 MiB | Remain native even after an application-language rewrite unless the transport build changes |
| Pinned UE4SS archive | 5.27 MiB | Installer payload, independent of the desktop language |
| Audio assets | 1.26 MiB | Product content, independent of the desktop language |
| Framework-dependent Release build directory | 31,063,430 bytes (29.62 MiB) | Developer build that relies on an installed .NET Desktop runtime; not the supported portable package |
| Product C# source | 186 files, 31,074 lines | Static line count under `src` |
| Product XAML | 16 files, 3,258 lines | UI and overlay surface that a rebuild must replace |

The package deliberately uses a self-contained, single-file, untrimmed WPF
publish. Microsoft documents that self-contained single-file deployments are
larger because they include the runtime. WPF is currently not trim-compatible,
so enabling trimming is not a safe package-size shortcut. Native AOT requires
trimming and therefore is not a drop-in option for this WPF application.

### Diagnostic footprint observed in the supplied exports

Both supplied traces retained the configured maximum of 131,072 entries.

| Side | Compressed export | Decompressed JSON | Dropped entries |
|---|---:|---:|---:|
| Host | 2,591,622 bytes | 42,719,138 bytes | 242,491 |
| Client | 2,674,545 bytes | 45,623,551 bytes | 62,168 |

This proves capacity loss and a material serialization workload. It does not
measure the exact live heap cost, but the current trace stores each entry as a
managed record in one of two queues before serializing a second representation
to JSON. That object graph can reasonably be expected to be a significant RAM
and allocation contributor while detailed diagnostics are enabled. The fix
should be architectural (bounded disk spool plus small in-memory indexes), not
a language rewrite.

## Resource-by-resource assessment

### RAM

Known bounded runtime structures outside detailed diagnostics are small: the
synchronized telemetry buffer holds 64 samples per participant, the telemetry
pump holds four samples, the native receive inbox is capped at 256 packets,
and signaling queues are capped. The 131,072-record diagnostic trace is the
obvious first target because its scale is orders of magnitude larger.

Required measurement before any rewrite decision:

- working set, private working set, committed bytes, GC heap, allocation rate,
  Gen 0/1/2 collections, and large-object-heap size;
- cold start, five-minute idle lobby, five-minute connected lobby, a complete
  match, overlay-only, and detailed-diagnostics export;
- the same scenarios with detailed diagnostics disabled and with the proposed
  disk spool enabled.

`dotnet-counters` exposes CPU, working set, GC heap, allocation, exception,
thread-pool, timer, and lock-contention counters. For a scenario-level memory
view, Windows Performance Recorder reference sets are more reliable than a
single working-set snapshot.

### CPU

Static inspection shows moderate fixed-rate work rather than an intrinsically
CPU-heavy workload: telemetry is sampled at about 30 Hz, the active overlay
clock advances at 20 Hz, game-process discovery is every two seconds, and the
invitation countdown is once per second. Networking and telemetry queues are
bounded.

Potential costs to measure are:

- allocating one diagnostic record per telemetry/transport/frame event;
- repeated JSON serialization and gzip export of tens of megabytes;
- WPF binding/layout invalidations caused by high-frequency state projection;
- protocol JSON encoding and decoding;
- image normalization and decode when identities change.

Rust may reduce allocation and GC work in a rewritten hot loop, but there is no
evidence yet that managed execution is the limiting cost. Coalescing events,
using append-only binary or newline-delimited records, source-generated JSON,
and reducing unnecessary UI invalidations are lower-risk experiments.

### GPU

WPF is a vector, retained-mode renderer that can use hardware acceleration.
The application has transparent overlay surfaces, animations, images, and
frequent timer text updates, so GPU and desktop-composition cost must be
measured rather than inferred from language.

Windows Performance Recorder provides GPU activity, desktop composition, XAML,
CPU, heap, and resident-set profiles; GPUView can inspect CPU/GPU scheduling.
A Tauri rewrite would move rendering to WebView2, which is also a hardware-
accelerated Chromium-based renderer. A native Win32/DirectComposition Rust UI
could be leaner, but only after recreating layout, accessibility, DPI, text,
animation, transparent overlay, high-contrast, and screenshot-test behavior.

### Disk, startup, and distribution

The supported package prioritizes a no-prerequisite portable launch. Three
safe alternatives should be benchmarked before changing language:

1. keep the current self-contained package and optimize runtime behavior;
2. offer a clearly separate framework-dependent package for users who already
   have the exact .NET 10 Desktop Runtime, while preserving the portable build;
3. evaluate single-file compression only as a distribution/startup trade-off.

The outer ZIP already compresses the 143.44 MiB application bundle to about
61.97 MiB. Internal single-file compression may shift work to startup without
substantially changing the final ZIP. ReadyToRun can improve startup but usually
increases size. Neither option should be accepted without measured cold/warm
startup and package comparisons.

### Network data

The current diagnostics record message counts but not a trustworthy total byte
count for the supplied session. GNS already exposes per-connection inbound and
outbound bytes per second. Capture those counters for the same benchmark
scenarios before deciding the application consumes excessive network data.

A Rust rewrite with the same JSON messages sends essentially the same bytes.
Reducing traffic requires a protocol-version change such as a bounded binary
schema, delta state, or lower redundant state cadence, followed by hostile-
input and compatibility tests. Signaling must continue to carry rendezvous
messages only, never trajectories or scores.

## Rust implementation options

### Option A — keep .NET/WPF and optimize measured hot spots (recommended)

Benefits:

- preserves the validated UI, DPI, overlay, installer, updater, protocol, and
  deterministic test investment;
- directly addresses the demonstrated diagnostic capacity/RAM problem;
- keeps the smallest change surface for security-sensitive networking;
- allows a performance baseline to be created before choosing a replacement.

Risks are limited to the components changed. This is the only option that can
produce near-term resource improvements without first rebuilding feature
parity.

### Option B — Rust helper for one isolated component (recommended experiment)

A useful prototype must have a narrow C ABI, deterministic input/output
vectors, no UI, and no authority expansion. Possible candidates are a
diagnostic compactor or an offline report analyzer. The authoritative rules
engine and live transport are poor first candidates because an FFI failure
there affects gameplay correctness and connection security.

The prototype should be accepted only if it demonstrates, on identical input:

- byte-for-byte or semantically identical bounded output;
- lower peak private memory and allocation rate;
- lower CPU time at the same throughput;
- safe cancellation and crash behavior;
- no sensitive data in logs or panic output;
- a reproducible, pinned Rust toolchain and dependency audit.

### Option C — Tauri/WebView2 UI with Rust backend

Tauri can produce a small application-specific binary by relying on the system
WebView2 runtime. On Windows 10/11 that runtime is commonly distributed by the
OS, but offline/fixed WebView2 packaging adds roughly 127–180 MiB according to
Tauri's official documentation. This makes its apparent small binary size a
deployment choice, not proof of a smaller total runtime footprint.

Advantages are rapid CSS-based UI work and a native Rust backend. Costs include
rebuilding all XAML/data-binding/accessibility/high-DPI/overlay behavior,
hardening the webview command bridge, and redoing deterministic visual tests.
Transparent click-through overlays and consistent WebView2 availability need a
prototype on the supported Windows matrix.

### Option D — native Windows UI in Rust

Microsoft's `windows` crate exposes Win32, Direct3D, and Windows Composition to
Rust. It does not provide a drop-in WPF equivalent. This option offers the most
control over process footprint and overlay rendering, but also the largest UI
engineering burden: control styling, focus/accessibility, localization,
per-monitor DPI, high contrast, text rendering, animation, input, tray,
dialogs, and screenshot infrastructure all become product code.

This is feasible, but a full parity rewrite should be treated as a new client,
not an optimization patch.

### Native networking and UE4SS boundaries

Valve documents that GameNetworkingSockets is C++ with a plain C interface for
language bindings and lists its Rust binding as third-party. Rust can therefore
call the existing native library through a reviewed C ABI or community
binding, but unsafe FFI declarations, callback lifetime, thread affinity,
certificate ownership, and shutdown ordering become the application's
responsibility. Rust's own FFI guidance notes that declarations are unchecked
and calls are unsafe.

Keeping the current GNS library means retaining most of the 18.94 MiB native
transport/crypto footprint. Replacing GNS would be a separate network and
security redesign, not a consequence of using Rust.

The UE4SS integration is a Lua module writing a fixed local IPC file. A Rust
desktop client can read that format, but Rust does not remove UE4SS or grant new
access to Uncrashed. Installation/removal must remain pinned, manifest-driven,
idempotent, and consent-gated.

## Invitation-code length and security

The former repeated `FPVCT-MATCH5.` prefix was intentional and public. The
candidate now displays `FPVCT-<8-character fingerprint>-MATCH7.`: the verified
non-secret 48-bit fingerprint makes a newly generated room visually different
with overwhelming probability, so normal Copy/Paste or Refresh use is easy to
distinguish. It is neither a unique identifier nor an authenticator and does
not replace invitation entropy; the complete self-contained bearer payload
remains long.

The current invitation is long because it is self-contained. It wraps:

- a 128-bit random session identifier;
- a 64-bit random match identifier;
- the signaling WebSocket room endpoint and two ephemeral GNS identities;
- a root certificate;
- the invited client's short-lived certificate **including its private key**;
- a 256-bit signaling access token;
- expiry and direct-ICE settings;
- JSON and nested Base64/Base64url encoding.

The code is a temporary bearer secret. Removing visible characters without
changing the representation cannot remove the certificate and token material.
Two safe product improvements are available:

1. keep the full secret but show a creation time and a short, non-secret
   fingerprint (for example the final six characters) beside Copy/Paste so a
   player can distinguish new from old invitations;
2. define a new protocol generation using a compact, strictly bounded binary
   document before Base64url. This can reduce encoding overhead, but the result
   will still be too long to type comfortably.

A truly short code requires a server-side lookup. The user-visible code would
be an opaque random reference; the service would temporarily hold or return
the full invitation after one-time, authenticated, rate-limited redemption.
That expands server trust, storage, abuse handling, availability requirements,
and sensitive-secret retention. It also changes the current signaling-only
threat model and therefore requires a separate ADR and protocol version.

For comparison, six decimal digits provide only about 20 bits and eight digits
about 26.6 bits of search space. They are unsuitable as an unthrottled bearer
room secret. NIST's current lookup-secret guidance uses 112 bits as the
security-strength boundary below which hashing and rate limiting are required;
RFC 4086 likewise emphasizes cryptographically unpredictable values. A
128-bit random reference encodes to 22 unpadded Base64url characters and is a
reasonable design target if a lookup service is ever approved. Shorter
human-entered codes would require strict attempt limits, very short expiry,
single use, monitoring, and a conscious reduction in security.

Recommendation: do not shorten the current self-contained secret in place.
First solve the user's uncertainty with clear Copy/Paste confirmation, age,
and fingerprint. Evaluate a 128-bit one-time reference only as a separately
approved service design.

## More than two participants, infection, and per-player capture radii

### Existing reusable pieces

- the deterministic Core rules enforce a maximum from 2 to 8 and already have
  an eight-player progression test;
- authoritative state validation accepts 2 to 8 participants;
- signaling contracts allow rooms containing 2 to 8 peer identities;
- buffers and queues are explicitly bounded.

### Baseline two-player assumptions

The following inventory describes the pre-candidate product path inspected for
this feasibility report. ADR 0049 records the subsequently implemented group
transport/runtime and its remaining physical-validation boundary.

A static search finds at least 16 production files with explicit `HOST` /
`CLIENT`, `MaximumPlayers = 2`, or singular host/client configuration fields.
The important architectural assumptions are:

- `GnsAssistedPeer` owns one native connection and one expected remote identity;
- host room creation requests exactly two credentials and rejects any other
  response count;
- `PrivateMatchOptions` and `MatchConfigurationMessage` contain singular host
  and client names/avatars;
- `SecureJoinGate`, telemetry ingress, clock synchronization, readiness, start
  handshake, scheduled role transition, disconnect, and rematch logic each
  track one client;
- the WPF lobby and overlay project the same fixed participant identifiers;
- the authoritative protocol exposes one `Hunter` and validates exactly one
  Hunter role.

Signaling's eight-peer capacity is therefore preparation, not a working group
transport. No 3+ player claim is justified by the current code.

### Required architecture for 3–8 participants

Use a host-centered star with one authenticated GNS connection and one clock
estimator per guest. Replace host/client fields with a bounded participant
collection and stable random participant IDs. The participant host remains the
only rules authority.

The implementation needs, in order:

1. a new invitation/configuration protocol generation with a roster and one
   credential per invited participant;
2. a host session manager owning a bounded dictionary of peer connections,
   ingress validators, clocks, queues, diagnostics, and reconnect state;
3. a common-time watermark across all active participants with explicit policy
   for one stale peer;
4. fan-out of configuration and authoritative state over each direct encrypted
   peer connection;
5. quorum/barrier versions of Ready, start scheduling, role-transition reveal,
   acknowledgement, cancellation, and resume;
6. deterministic join, leave, abandonment, host shutdown, rematch, and roster
   freeze semantics;
7. UI virtualization/ellipsis for 2–8 participants and per-peer latency;
8. hostile-input, loss, reorder, duplicate, late-join, slow-peer, and bounded-
   memory soak tests, followed by consented physical evidence.

No trajectory or score may be placed in signaling while making this change.

### Infection mode

Infection is not a UI toggle over the current Classic rules. It requires a
mode-discriminated rules contract and a set of Hunters rather than one Hunter.
A capture converts an Evader into an additional Hunter; the original Hunter
does not become an Evader. The match ends when time expires or no Evaders
remain.

Deterministic decisions are needed for simultaneous captures, two Hunters
reaching the same Evader, multiple Evaders captured in one frame, protection,
score attribution, abandonment, and the last-Evader result. The current
"at most one capture per frame" and singular scheduled role transition must be
reworked as one atomic batch with a future reveal barrier acknowledged by every
connected participant.

Implement Classic multiplayer first. Add Infection only after group transport,
roster, clock, and transition barriers are stable.

### Per-player and progressive capture radius

The current rules carry one global constant radius. A safe extension would
carry a bounded host-owned map of Evader ID to base radius, plus an optional
progressive-assist policy. Every participant must receive the same immutable
configuration; only the host evaluates it.

A simple policy is a continuous clamp from minimum to maximum over an explicit
Hunter-tenure duration. It must use the injected host monotonic clock and freeze
during countdown, pause, role-transition, or telemetry loss. The continuous
segment detector currently solves contact against a constant radius; a radius
that changes during the segment needs an exact deterministic first-contact
solution or a conservative bound. Sampling the radius only at UI ticks would
make captures frame-rate dependent and is not acceptable.

Per-Evader values, progressive assist, and game mode belong in the versioned
authoritative configuration and require deterministic validation before UI.

## Direction compass feasibility

The proposed horizontal direction bar needs, at minimum:

- the local player's world position;
- the local view or drone yaw on the same world coordinate frame;
- every other participant's position at a known local presentation time;
- role and, optionally, an independently validated game leaderboard color.

At the time of the initial inventory, production telemetry exported only the
locally possessed drone's flight state. Telemetry IPC v2 and the candidate
group presentation path now add bounded local yaw and expiring host-normalized
remote positions while retaining the deliberate local-controller check. The
data remains presentation-only and travels over direct authenticated GNS,
never signaling or authoritative state.

Therefore the compass cannot be implemented correctly from the current product
contract. There are two possible future sources:

1. add bounded local heading and use an authenticated, expiring direct-session
   presentation message from the host containing remote bearing/distance (or
   bounded remote positions); or
2. validate that the local UE4SS process can identify replicated remote Pawns
   and their stable participant/color mapping without confusing them with the
   local Pawn.

Option 1 obeys the architecture if the message travels only over direct GNS,
never signaling, is presentation-only, stale-bounded, finite, map/epoch-bound,
and cannot enter capture/scoring. It necessarily contains network delay;
bounded interpolation can smooth the dot, but cannot honestly make it zero-
latency. Sending bearing/distance tiers rather than raw trajectories minimizes
disclosure.

Option 2 could be lower latency, but remote Pawn identity, leaderboard color,
world-origin alignment, lifecycle, and multiplayer compatibility are not
validated. The current integration gate does not authorize using the module in
public or multiplayer sessions. It requires a separate consented, developer-
safe diagnostic before product implementation.

Role colors are already authoritative and are the safer first design: red for
Hunters and blue for Evaders. Native leaderboard colors remain unavailable
until their mapping is validated. The compass should be optional, stale-hide
rather than stale-display, ignore Z for bearing as requested, expose a bounded
distance-size curve, and never affect rules.

## Drone name, icon, and cache feasibility

ADR 0033 established the original limitation: telemetry IPC v1 had no drone
identity/image field, and the isolated probe did not recover usable pixels from
the observed transient texture. ADRs 0047 and 0048 record the subsequent
canonical identity, automatically coordinated rendered crop, bounded cache and optional
direct peer thumbnail candidate. A future build or layout can still fail
closed, and redistribution provenance remains relevant for any separate art
catalogue.

Recommended staged design:

1. validate a bounded canonical drone identifier and display label across
   built-in, Workshop, menu, flight, respawn, and restart scenarios;
2. transmit only that identifier and a bounded label over authenticated reliable
   control after join;
3. render an application-owned, provenance-recorded catalogue image or a
   generic fallback on every peer;
4. add optional peer image transfer only if catalogue coverage is insufficient.

Any optional peer image is hostile input. Apply limits before decoding: one
allowlisted raster format, encoded and decoded byte caps, dimension and total-
pixel caps, no metadata/animation/external references, decode timeout, local
re-encode, and content hash. The existing 4 KiB normalized JPEG avatar design
is a useful upper-bound precedent, not automatic authorization for drone art.

Persist only content-addressed, validated outputs in a versioned bounded LRU
cache with atomic writes, a manifest, maximum entries/bytes, last-use time, and
a clear-cache action. Never persist a peer path or URL. A blank-border crop can
be computed after safe local decode by finding non-transparent/non-background
content, retaining a fixed margin, clamping to the image, and falling back to
the uncropped image when confidence is low. UI names should use a hard protocol
bound and visual ellipsis; row geometry must not depend on the full label.

## Decision gates

A full Rust rebuild should not begin until all of these are true:

- representative CPU/RAM/GPU/network baselines exist for the current client;
- the disk-backed diagnostic design has been measured;
- a written target states the required improvement (for example peak private
  memory, idle CPU, package size, or startup time) and the supported Windows
  matrix;
- a Rust spike proves GNS callback/lifetime handling and one transparent
  overlay path without weakening identity, encryption, or hostile-input bounds;
- the installer/updater/signing/provenance plan is at least as strict as the
  current one;
- deterministic protocol, rules, UI, and package tests have a parity plan;
- the team accepts that WPF parity is a product rebuild rather than a mechanical
  translation.

Until then, the recommended architectural decision is **retain .NET 10/WPF,
fix diagnostics, profile, and prototype selectively**.

## Reproducible read-only observations

The following classes of commands produced the local measurements above:

- enumerate `src/**/*.cs`, `src/**/*.xaml`, and their line counts;
- sum the existing Release application directory;
- open `dist/FPVChaseAndTag-0.7.17-win-x64.zip` with
  `System.IO.Compression.ZipFile` and sum entry lengths without extraction;
- search production source for explicit two-player contracts and bounded queue
  capacities;
- read only the metadata and aggregate counts of the supplied gzip diagnostics.

No product file, game file, installation, service, port, firewall rule, or
network room was changed for this report.

## Primary sources

- Microsoft, [Known trimming incompatibilities — WPF](https://learn.microsoft.com/en-us/dotnet/core/deploying/trimming/incompatibilities#wpf)
- Microsoft, [.NET single-file deployment](https://learn.microsoft.com/en-us/dotnet/core/deploying/single-file/overview)
- Microsoft, [.NET Native AOT limitations](https://learn.microsoft.com/en-us/dotnet/core/deploying/native-aot/)
- Microsoft, [`dotnet-counters`](https://learn.microsoft.com/en-us/dotnet/core/diagnostics/dotnet-counters)
- Microsoft, [Windows Performance Recorder](https://learn.microsoft.com/en-us/windows-hardware/test/wpt/introduction-to-wpr)
- Microsoft, [WPR built-in CPU, GPU, heap, XAML, and resident-set profiles](https://learn.microsoft.com/en-us/windows-hardware/test/wpt/built-in-recording-profiles)
- Microsoft, [WPF rendering and hardware tiers](https://learn.microsoft.com/en-us/dotnet/desktop/wpf/advanced/optimizing-performance-taking-advantage-of-hardware)
- Microsoft, [Rust for Windows and the `windows` crate](https://learn.microsoft.com/en-us/windows/dev-environment/rust/rust-for-windows)
- Tauri, [architecture](https://v2.tauri.app/concept/architecture/) and [Windows WebView2 packaging](https://v2.tauri.app/distribute/windows-installer/#webview2-installation-options)
- Valve, [GameNetworkingSockets](https://github.com/ValveSoftware/GameNetworkingSockets)
- Rust project, [Foreign Function Interface guidance](https://doc.rust-lang.org/stable/nomicon/ffi.html)
- IETF, [RFC 4086 — Randomness Requirements for Security](https://datatracker.ietf.org/doc/html/rfc4086)
- IETF, [RFC 4648 — Base64url](https://datatracker.ietf.org/doc/html/rfc4648)
- NIST, [SP 800-63B lookup-secret and rate-limit guidance](https://pages.nist.gov/800-63-4/sp800-63b.html#lookup-secrets)
