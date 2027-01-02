# Changelog

All notable product changes are recorded here. Releases use `vMAJOR.MINOR.PATCH` without a suffix. Every version below `v1.0.0` is a beta by convention; a minor increment adds substantial functionality, while a patch increment covers smaller fixes.

## [Unreleased]

## [1.0.0] - 2027-01-02

### Added

- FPV Chase & Tag brings two ways to play tag to Uncrashed. In Classic, a tag swaps the two roles. In Infection, every pilot you catch joins the hunt.
- Move the HUD panels, track escape time and see the standings after each round.
- Download one portable Windows x64 ZIP with .NET included. Extract it and open FPVChaseAndTag.exe. Review the Windows component terms on first launch.
- Choose from eleven player guides with animated examples of both modes. The app interface is in English.

### Changed

- The lobby and HUD examples now use Player A, Player B and Player C. Connected pilots keep their own names.
- Public updates work without a GitHub account. Private builds explain who can sign in.

### Validation status

- The ZIP is unsigned. If Visual C++ is missing, the app offers the Microsoft download when you create or join a room.
- Use telemetry only for approved solo tests on the audited build. Keep the module out of multiplayer and public sessions.
- I have not verified shared Uncrashed lobbies, a two-PC match, physical HUD behavior or a complete Windows update and removal with this version.

## [0.9.23] - 2027-01-02

### Changed

- See who chases whom after a tag in Classic and Infection. All eleven guides now link directly to the launch steps.

### Fixed

- If Visual C++ is missing when you create or join a room, get it directly from Microsoft and check again without spending your invitation.

### Validation status

- The ZIP includes .NET. Visual C++ is a separate Windows dependency. The app opens the official download only on request.
- This test build remains limited to approved solo telemetry use. Shared lobbies and installation on a fresh PC remain unverified.

## [0.9.22] - 2027-01-02

### Changed

- Follow a two-pilot Classic match and see how escape time adds up in eleven languages. Source builds have a dedicated guide for AI assistants.
- Review the bundled Windows component terms once per Windows profile. The self-contained app needs no separate .NET installation.
- Use the visual tour to compare Classic and Infection, read the HUD and find the rematch controls. The player guide now covers Windows compatibility and uninstalling the companion.
- Keep manual download checks in the help section. The portable app still starts from a single extracted ZIP.

### Fixed

- Align ranks, names, times, gaps and roles on the same text baseline. A colored outline identifies your leaderboard row.
- Preserve a saved Steam profile sharing choice when upgrading from older settings. If existing settings are incomplete or unreadable, sharing stays off. New profiles still start with sharing on.

### Validation status

- This is a pre-1.0 build. Game integration remains limited to approved solo tests. Shared lobbies have not been verified.
- Before connecting, check your sharing choice under Settings → Diagnostics & privacy. An older build may already have overwritten an earlier preference.

### Release checks

- Require successful CodeQL analysis of all three languages on the release commit. Check the configured signaling service before building a public ZIP.
- Verify GitHub's signed release record against the original ZIP, software inventory and checksum list after portable publication.
- Report the correct count when the publication audit checks zero files or one file.

## [0.9.20] - 2026-12-29

### Security

- Checks certificate revocation when connecting to GitHub for updates. The updater uses no cookies and checks each redirect before following it.
- Restricts Windows library searches to system locations. Both networking bindings load the packaged runtime through the same file verification step.

### Validation status

- The private integration run passed 42 update tests, 91 networking tests and 118 desktop tests. A separate Windows check loaded the four verified networking libraries and registered a callback without starting a match.
- The HUD, scoring, telemetry module and network protocol are unchanged. No new flight or two-PC session was recorded.

## [0.9.19] - 2026-12-29

### Changed

- Aligns the leaderboard and role list by score so each pilot appears on the same row in both panels. The HUD uses solid dark rows and highlights your own position.
- Groups the timer, role and direction bar around a fixed white heading mark. New layouts hide distance labels by default. Existing distance settings remain available in the HUD editor.
- Adds a three-light start with a 350 ms dark interval before GO. The signal follows the match clock and respects reduced motion.
- Updates the victory animation, results and rematch views while keeping the desktop controls in place.

### Validation status

- Desktop tests and off-screen Windows renders covered starts, pauses, captures, results and rematches. No changes to the network protocol, scoring rules or telemetry module.
- The new overlay still needs an in-flight check. The approved telemetry scope remains solo only. No new two-PC session was recorded for this version.

## [0.9.18] - 2026-12-28

### Changed

- Groups the timer and role above the direction bar. The HUD editor shows each element's icon and keeps custom positions as the display changes.
- Sends reliable group snapshots for important transitions and expiring snapshots for routine updates. One participant remains the host across role changes.
- Requests approval before a first installation or full repair can retrieve UE4SS 3.0.1 from GitHub. A verified staged copy works offline.
- Uses the version alone for release titles. Download information, validation and checksums stay in the release body.

### Fixed

- Prevents scoring across interrupted tracking, map changes and gaps at pause boundaries. Delayed telemetry no longer counts as repeated peer misconduct.
- Corrects the Settings notification at 150% scaling, the HUD editor guides and the Infection progress bar across display densities.
- Rejects stale telemetry after a restart and preserves unrelated mods and local changes during setup and recovery.

### Security

- Checks the archive size, origin and SHA-256 before setup, excludes the loader from the portable ZIP and verifies the notices shipped with the app.
- Redacts local diagnostics, checks staged invitations before publication and updates the development dependencies for Cloudflare signaling.

### Validation status

- Local Windows checks passed for rules, networking, updates and desktop rendering. The solo telemetry module update from 0.8.9 to 0.8.10 produced valid positions in Meadow.
- Previous versions ran on two PCs. The new timing and recovery logic has passed local tests. A repeat two-PC test and in-flight HUD check remain open for this version. Use the telemetry module only in approved solo sessions.

## [0.9.17] - 2026-11-24

### Fixed

- Shares the already detected drone name and thumbnail when you create or join
  a private room. The profile is available to peers as soon as the authenticated
  roster is ready, even if the local selection has stayed the same.
- Corrects the reversed HUD direction marker. A pilot directly ahead appears
  at the center of the bar and a pilot directly behind appears at the edge.

### Validation status

- I stopped seeing the recurring gameplay spikes on
  v0.9.16. The remote row still showed `Waiting for drone` while the local
  drone was already visible.
- I also saw the marker point backward when the other pilot was directly
  ahead. The candidate uses telemetry 0.8.9 and `MATCH8`
  invitations. Physical verification of both corrections is pending.
- 458 managed checks, 102 WPF renders, and the same-model profile exchange
  between two local test processes passed.

## [0.9.16] - 2026-11-23

### Changed

- Removes recurring Unreal menu scans and synchronous game-window thumbnail
  requests. Selected-drone names and cropped previews use the game's saved
  files and the existing thumbnail cache.
- Telemetry 0.8.9 reuses a validated local controller while waiting for a
  drone. The in-app telemetry update applies the change with Uncrashed closed.

### Validation status

- Four collected crash dumps share a native resource-ownership error. The
  dumps do not establish the native caller or the cause of every crash.
- Verified a physical solo startup and menu telemetry with 0.8.9, along with
  the saved drone name and cached artwork. Flight frame pacing and physical
  multiplayer compatibility remain unverified.
- The Release test suite and 102 WPF renders passed. Two local processes
  verified profile exchange using fixture data.

## [0.9.15] - 2026-11-21

### Added

- Reads the current drone and its rendered thumbnail from the audited
  Uncrashed profile when a coherent selection is available. The local catalogue
  remembers verified profiles even while a thumbnail is pending.
- Displays `Waiting for drone` when the current selection is unavailable and
  restores the matching cached thumbnail when the same drone returns.

### Fixed

- Prevents an incompatible reflected Unreal `FText` value from aborting the
  selected-drone profile scan and leaving the current drone name, identifier
  and thumbnail permanently empty.
- Contains profile-discovery failures inside their bounded game-thread scan so
  they can no longer cancel an otherwise valid local or remote telemetry frame.
- Keeps valid position and orientation readable when the selected drone is
  unknown. Offers the manifest-driven update to telemetry 0.8.8 from the
  recognized 0.8.6 release and 0.8.7 candidate payloads.
- Shares drone names, thumbnail updates and explicit clears in both directions
  over authenticated direct transport. Restarting Uncrashed no longer resets
  the generation peers use to order profiles. Create new `MATCH8` invitations
  with all participants on v0.9.15.
- Crops saved thumbnails around the actual drone before encoding the local
  preview and the shared PNG. Small drones fill the image with a thin margin.
  Already-full renders keep propellers that reach the original image edges.

### Validation status

- A physical v0.9.13 trace isolated one failed profile scan every 30 sampler
  ticks while local position, orientation, map and in-flight state remained
  valid. The installed module matched the released 0.8.6 bytes exactly.
- In v0.9.14 with telemetry 0.8.8, I saw the current drone in solo flight and
  the display updated immediately when I switched drones. The final framing is
  checked on saved game images separately from the in-game test.
- The Release build, 461 managed tests, local authenticated profile exchange
  and 102 WPF renders pass. The smaller saved drone fills nearly 88% of the
  thumbnail width, with its propellers fully visible.

## [0.9.13] - 2026-11-17

### Fixed

- Restores telemetry component 0.8.6, which was installed from the locally
  installed crash-hotfix candidate but was not integrated into the later v0.9.10–v0.9.12
  application releases. A matching 0.8.6 manifest is now recognized as Ready
  instead of being misclassified as manifest drift.
- Removes `RegisterLoadMapPreHook` and `RegisterLoadMapPostHook` from the
  production telemetry module and diagnostic probe. The pinned UE4SS 3.0.1
  wrappers have known native/Lua call-boundary defects.
- Allows the exact manifest-owned IPC file to be uninstalled after an in-place
  update reused a pre-existing `Scripts` directory, instead of failing at the
  removal step with `setup-script-failed`.

### Validation status

- The zero-warning Release build, complete 449-test aggregate, exact installer
  fixtures, locked formatting, PowerShell analysis, Lua parsing, critical
  coverage and 102-render WPF matrix pass. The uninstaller also preserves a
  hostile 16 MiB IPC file and a hashed third-party sentinel without reading
  more than the protocol's fixed 256/1,024-byte size.
- I chose to publish before repeating the solo startup and live telemetry
  tests on a physical PC. This release therefore makes no
  physical-game, multiplayer or Internet-path validation claim.

## [0.9.12] - 2026-11-17

### Changed

- Expands Cancel, Apply and Done into three equal columns that consume all
  available footer space after the fixed Undo and Redo actions.

### Fixed

- Uses the same `WindowBrush` background across the HUD Editor title, body and
  footer, and removes the footer's internal separator so the window no longer
  appears divided into stacked bars.

### Validation status

- The Release application build passes with zero warnings and zero errors. A
  102-render WPF pass records action widths of at least 78 DIP at 100 percent
  and 78.67 DIP at 150 percent, with physical width spreads of one and zero
  pixels respectively.
- The outer frame retains 100 percent coverage. The strongest remaining
  structural-border row covers 88.66 percent at 100 percent and 90.12 percent
  at 150 percent, below the full-width separator rejection threshold.
- Deterministic renders do not constitute physical Uncrashed, multiplayer or
  multi-monitor validation.

## [0.9.11] - 2026-11-17

### Fixed

- Replaces the separate title and footer outlines of the detached HUD Editor
  with one continuous 1-DIP rounded frame around the complete window.
- Keeps only the footer's internal top separator and removes the obsolete
  negative caption offset, preserving aligned minimize and close actions
  without doubled side borders.

### Validation status

- The Release application build passes with zero warnings and zero errors.
  The 102-render deterministic WPF matrix covers every HUD Editor state and
  records 100 percent minimum outer-frame coverage at both 100 and 150
  percent scale.
- Deterministic renders do not constitute physical Uncrashed, multiplayer or
  multi-monitor validation.

## [0.9.10] - 2026-11-17

### Changed

- Replaces HUD Editor loading-style geometry with the real seven HUD widgets
  populated by clearly identified fictional names, vector avatars, roles,
  ranks, times, gaps, distances, readiness states, result content and a start
  countdown.
- Adds a concise purpose description for the selected HUD element and makes
  every content option update its representative values immediately.

### Validation status

- The Release application build passes with zero warnings and zero errors.
  App tests pass 110/110, UI structure checks pass, and the complete 102-render
  deterministic WPF matrix passes with no P0/P1/P2 visual finding.
- Representative values remain isolated from match, telemetry, networking and
  persistence state. Deterministic renders do not constitute physical
  Uncrashed, multiplayer or multi-monitor validation.

## [0.9.9] - 2026-11-16

### Added

- Adds one detached HUD Editor with Game, Result and Transitions scenes,
  persistent visibility/scale/opacity/content controls, per-element and
  per-scene reset, bounded undo/redo, Apply, Done and Cancel semantics.
- Adds full-size neutral layout skeletons, whole-card dragging, a 12-DIP safe
  margin, optional snapping and guides, overlap feedback, hidden-element
  recovery and persisted editor placement.
- Makes the direction indicator and start countdown first-class persistent
  widgets, bringing the versioned registry to seven elements.

### Changed

- Replaces repeated floating drag/settings toolbars and closing context menus
  with one consistent list-and-inspector workflow opened from quick settings
  or Settings → Interface.
- Advances overlay layout persistence to schema 3 while preserving and
  normalizing all five schema-2 widget settings.

### Fixed

- Keeps the editing canvas visible through automatic result return, restores
  the previous selection for each scene and re-clamps live widgets when their
  content grows.
- Fits the complete editor into the current monitor work area at high DPI and
  application scale, and provides visible keyboard-focus states throughout.

### Validation status

- The complete local Release aggregate passes 448/448 managed checks: 35
  Telemetry, 58 Core, 109 App, 33 Updates, 91 Networking, 93 Integration, 24
  Signaling and 5 adversarial. The final 102-render WPF matrix passes at
  100–400 percent DPI with no P0/P1/P2 visual finding.
- Release validation is recorded in `docs/test-results.md`; deterministic
  renders do not constitute physical Uncrashed, multiplayer or multi-monitor
  validation.

## [0.9.8] - 2026-11-16

### Changed

- Advances the manifest-owned telemetry component to `0.8.5` and discovers
  the selected drone from a bounded, current-object scan performed only by the
  existing game-thread sampler.
- Shows `—` while Uncrashed is closed and `Detecting drone…` while the running
  game has not yet exposed a valid Current settings selection.

### Fixed

- Removes the UE4SS 3.0.1 construction callbacks that retained UMG and Pawn
  wrappers across map travel and could crash Uncrashed whenever a solo or
  multiplayer flight was launched.
- Clears every cached world object before and after map loading, suspends
  telemetry UObject access during travel and resumes discovery from a clean
  state after the new map is ready.
- Refreshes the selected drone automatically from any visible base, solo or
  multiplayer menu and rejects the Blueprint designer fallback `Rookie` at
  telemetry, core and presentation boundaries.

### Validation status

- The Release solution builds with zero warnings and zero errors. The complete
  local aggregate passes all 445 managed checks: 35 Telemetry, 58 Core, 106
  App, 33 Updates, 91 Networking, 93 Integration, 24 Signaling and 5
  adversarial. Both Lua syntax and module contracts pass, as do the native GNS
  direct-IP, wrong-peer-identity and signaling process scenarios.
- The final 90-render WPF matrix passes at 100–400 percent DPI and confirms the
  closed-game `—`, running-game `Detecting drone…` and identified-drone states.
  I still need to launch Uncrashed on a physical PC because the game is
  unavailable in the isolated build environment.

## [0.9.7] - 2026-11-16

### Changed

- Advances the manifest-owned telemetry component to `0.8.4` while preserving
  the existing UE4SS, game-file and bounded menu-only capture boundaries.

### Fixed

- Reads the selected-drone text resolved by Uncrashed's UMG binding instead of
  accepting the Blueprint designer fallback `Rookie` when the visible Current
  settings card shows another model.
- Evaluates every bounded visible ancestor of the exact Current settings anchor
  and prefers the audited full card, so a nearby fallback label cannot stop the
  search before `Air 75 II Racing`, `Air 65 II Champion` or another displayed
  model.
- Accepts legitimate alphanumeric selected-drone names such as the observed
  model name `1` while continuing to reject punctuation-only captions such as
  `*`, `-` and `•` at telemetry, cache, MATCH7 and presentation boundaries.
- Lets a freshly observed visible settings card preempt the previously cached
  widget root, preventing a stale hidden card from holding an old identity.

### Validation status

- The complete local Release aggregate passes 444/444 managed checks: 35
  Telemetry, 58 Core, 105 App, 33 Updates, 91 Networking, 93 Integration, 24
  Signaling and 5 adversarial. The final 90-render WPF matrix passes at
  100–400 percent DPI with no P0/P1/P2 visual finding. The screenshots
  and installed `0.8.3` frame remain pre-fix evidence; this does not validate a
  post-fix physical Uncrashed selection, distinct-PC profile transfer or
  successful in-application update.

## [0.9.6] - 2026-11-15

### Added

- Adds one shared semantic validator for selected-drone labels across
  telemetry, MATCH7, automatic capture, persistent cache and presentation
  boundaries.

### Changed

- Advances the telemetry component to `0.8.3` and recognizes the owned `0.8.2`
  module for replacement without modifying UE4SS or unrelated game files.

### Fixed

- Rejects punctuation-only and numeric-only widget captions such as `*` as
  selected-drone names, then continues the bounded Current settings parent
  search until it reaches the real model label such as `Air 65 II Champion`.
- Keeps invalid drone identities out of the launcher row, persistent cache and
  authenticated direct profile channel instead of displaying or sharing them.
- Moves a confident content crop just beyond the bounded top-left card badge
  without discarding detected model pixels, so thumbnails and click-open
  previews show the drone without the decorative badge.

### Validation status

- The complete local Release aggregate built with 0 warnings and 0 errors and
  passed 443/443 deterministic managed tests: 35 Telemetry, 58 Core, 105 App,
  33 Updates, 91 Networking, 93 Integration, 24 Signaling and 5 adversarial.
  Native GNS direct-IP, peer-identity rejection and signaling-service process
  scenarios also passed on one PC.
- The final WPF compatibility matrix passed 89/89 isolated renders across
  eight DPI densities with no remaining P0/P1/P2 finding. The exact crop
  fixture verifies zero badge-colored pixels in the decoded local preview.
- The screenshot and installed `0.8.2` frame are pre-fix evidence.
  Installer mutation was safely skipped because Uncrashed remained open; no
  post-fix physical selection, distinct-PC profile transfer, Internet/NAT path
  or published-update result is inferred from deterministic tests.

## [0.9.5] - 2026-11-15

### Fixed

- Binds every canonical selected-drone identity to the compact model name even
  when Uncrashed reuses the same render target or image asset for multiple
  Current settings cards. Different models can no longer alias one persistent
  thumbnail entry.
- Rejects a cached thumbnail when its stored model name differs from the fresh
  telemetry name, then automatically captures the visible selected drone. This
  repairs legacy identity collisions instead of displaying an old drone under
  a new name.
- Advances the telemetry component to `0.8.2` and recognizes the preceding
  `0.8.1` module as an updateable owned version without replacing UE4SS.

### Validation status

- Deterministic coverage reproduces the reported `Meteor 75 Pro II` failure by
  giving two model names the same legacy identity and shared card resource. It
  proves the stale entry is rejected, a fresh crop replaces it, identical
  model/asset observations remain stable, and distinct models now produce
  distinct identities.
- Release compilation, complete aggregate, packaged-render verification and
  final WPF review results are recorded in `docs/test-results.md`.
- The screenshot is pre-fix evidence. No post-fix physical Uncrashed
  selection, distinct-PC transfer, Internet/NAT path or published-update result
  is inferred from deterministic tests.

## [0.9.4] - 2026-11-15

### Fixed

- Corrects the live direction bar's Uncrashed heading basis by projecting from
  the drone body's observed `actor yaw − 90°` forward direction. A participant
  in the crosshair now projects to the center instead of 90 degrees left.
- Rejects localized numeric progress and unlock instructions as selected-drone
  names, then continues the bounded Current settings parent search for the real
  model label and artwork. The telemetry component advances to `0.8.1` and can
  update the preceding `0.8.0` module without replacing UE4SS.

### Validation status

- The complete local Release aggregate built with 0 warnings and 0 errors and
  passed 442/442 deterministic managed tests: 34 Telemetry, 57 Core, 105 App,
  33 Updates, 91 Networking, 93 Integration, 24 Signaling and 5 adversarial.
  Native GNS, encrypted private-interface LAN, signaling, ICE and portable
  Network Test scenarios also passed on one PC.
- Critical coverage remained above every aggregate and class threshold. The
  final WPF evidence contains 88/88 compatibility renders and a 131-image
  labelled display report with no remaining P0/P1/P2 finding; the centered
  marker is within one physical pixel.
- The screenshots establish the pre-fix two-PC symptoms. No post-fix
  physical direction-bar session, localized menu capture, distinct-PC match,
  Internet/NAT path or published-update result is claimed by the local tests.

## [0.9.2] - 2026-11-13

### Added

- Adds a click-open drone preview that presents the saved local crop at higher
  resolution and reuses the authenticated bounded thumbnail for remote players
  without sending preview data through signaling. The open window follows live
  identity changes and closes when a session-only profile is cleared.
- Adds one capture cue for a fresh Infection catch even when the listener's
  role does not change, without duplicating an ordinary role-transition cue.

### Changed

- Detects selected-drone identity from fresh menu telemetry without requiring a
  pawn or map, wakes the bounded Current settings scan immediately, and checks
  for the first usable identity every 250 ms.
- Expands the persistent per-player drone bank from 16 to 128 canonical
  profiles with a 32 MiB total budget and least-recently-used eviction.
- Produces a content-focused wire thumbnail and a separate 256 × 256 local
  preview from the visible Current settings card, while retaining at most one
  capture frame and never sending the local preview through signaling.
- Keeps automatic capture alive with bounded backoff until an approved visible
  card becomes available, while cancelling stale identities and reusing a
  successful capture when only persistent storage needs to be retried.

### Fixed

- Makes the live overlay direction bar accept independently generated,
  participant-scoped telemetry session epochs. The previous cross-PC equality
  check rejected every otherwise valid relative-direction projection when the
  two Uncrashed processes had different epochs.
- Keeps the authenticated group state coherent when a peer disconnects by
  clearing stale readiness, latency, role, avatar, drone profile and rematch
  presentation on both sides instead of leaving one player looking connected.
- Resets only the current-round Infection scores during intermission while
  preserving cumulative standings, so the legitimate Finished-to-Ready reset
  is accepted without weakening rollback rejection.
- Rejects generic Current settings status captions as drone identities and
  continues the bounded parent search for the actual selected model name.
- Protects freshly written profile entries against hostile future timestamps,
  rejects late capture results after cancellation or shutdown and guarantees
  that real screenshot captures never overlap.

### Validation status

- The final local Release aggregate built with 0 warnings and 0 errors and
  passed 442/442 deterministic managed tests: 34 Telemetry, 57 Core, 105 App,
  33 Updates, 91 Networking, 93 Integration, 24 Signaling and 5 adversarial.
  Native two-process GNS, encrypted private-interface LAN, signaling, ICE and
  portable Network Test scenarios also passed on one PC.
- Critical coverage passed every aggregate and class threshold. The final WPF
  compatibility run passed 88/88 isolated renders with no remaining P0/P1/P2
  finding. On the audited Uncrashed build, menu telemetry identified Air 75 II
  Racing before a map loaded and produced a persistent content crop. A real
  post-fix Infection round, direction-bar session between two PCs, Internet/NAT
  path and physical published update remain unvalidated.

## [0.9.1] - 2026-11-13

### Changed

- Advances the stable package identity from 0.9.0 to 0.9.1 without changing product behavior, so an installation of v0.9.0 can exercise the portable update path with a genuinely versioned package.
- Prefixes GitHub release display titles with the exact version tag followed by the short descriptive title.

### Validation status

- The version-only candidate completed the local Release aggregate with 0 warnings, 0 errors and all 438 deterministic managed tests passing: 34 Telemetry, 57 Core, 102 App, 33 Updates, 90 Networking, 93 Integration, 24 Signaling and 5 adversarial. The 127-image WPF report and separate 84-image compatibility matrix passed with no P0/P1/P2 finding and zero-pixel update-close deltas at 100%, 125% and 150%. Three generated-fixture native process scenarios were explicitly excluded. I still need to test the published package on a physical PC before reporting an in-app update result.

## [0.9.0] - 2026-11-12

### Added

- Adds a host-authoritative Infection rotation series in which every participant starts as Hunter once per configured rotation, with bounded intermissions, cumulative survival standings and MATCH7 protocol validation.
- Adds an independent Easy Hunter score-gap mode that linearly assists a hunter who trails a target's host-authoritative cumulative escape score, with a 4 m default maximum at a 120-second gap.
- Adds versioned structured launcher release notes generated from the exact CHANGELOG version section and bounded as inert What changed and Current status lists.

### Changed

- Replaces the manual drone-image action with automatic, stale-safe selected-drone coordination, immediate persistent-cache reuse and at most one 500 ms retry when the approved visible settings card is not yet available.
- Flattens the Update available window around a prominent version transition, specific release title and scrollable structured notes while retaining install, defer, download, cancellation, failure and active-match states.
- Renames the existing assistance to Easy Hunter — time in role and combines simultaneous time-in-role and score-gap radii by maximum rather than addition.
- Keeps Infection connections and readiness across authoritative intermissions while requiring fresh telemetry and a fresh synchronized start before every round.

### Removed

- Removes the Telemetry capture button and callback, the nested update card, application mark, What's new heading, Release page action and portable-ZIP paragraph from the update prompt.

### Validation status

- The complete local Release aggregate passed with 0 warnings and 0 errors and 438/438 deterministic managed tests: 34 Telemetry, 57 Core, 102 App, 33 Updates, 90 Networking, 93 Integration, 24 Signaling and 5 adversarial. The final 127-image WPF review passed with zero P0/P1/P2 findings and exact close-button alignment at 100%, 125% and 150%. Generated-fixture native process scenarios were explicitly excluded; this does not validate Uncrashed capture, a distinct-PC session, Internet/NAT, physical installation or a published update.

## [0.8.8] - 2026-11-09

### Fixed

- Keeps the client connected when the countdown opens the overlay while telemetry, authoritative states, latency and diagnostics arrive concurrently. Equivalent UI notifications are now compacted across interleaved lanes, and bounded presentation backpressure can no longer throw into and terminate the healthy network loop.
- Ends an immutable group room cleanly if an authenticated participant really disconnects, before the abandonment state can be presented as an instant `Draw 00:00` or retained as a phantom rematch lobby.
- Keeps the host's player count, readiness and rematch decisions tied to the live authenticated roster instead of overwriting them with the immutable historical match roster. Distinct capture events remain ordered while routine state and latency presentation are compacted.

### Validation status

- The real-session 0.8.6 host trace records a valid countdown and client acknowledgement through state version 4805, followed by a silent client close and the exact two-version `ParticipantAbandoned -> Finished` sequence at version 4807. In the 0.834 seconds around that close, the host sent 46 telemetry updates, 32 state updates and 2 latency updates—more than the former 64-item UI queue could retain while the overlay blocked its dispatcher.
- A deterministic blocked-dispatcher regression drives more than 100 interleaved telemetry, state, latency and diagnostics cycles through a five-item queue without throwing, preserves the Countdown-to-Running edge and retains each latest routine value. Separate regressions keep a disconnected host roster at `1/2`, revoke start/rematch authority and terminate an initialized fixed room on participant loss.
- The Release build completed with zero warnings and zero errors. All 424 managed tests passed across the verified suites, including 98/98 desktop application and 90/90 real-integration preparation tests. The native two-process networking demo, direct-IP authentication, wrong-server-identity rejection, signaling-service process integration and Cloudflare worker checks also passed; consent-gated private-LAN and separate native ICE/app scenarios were not requested.
- The v0.8.7 source tag was superseded before a usable release after an empty immutable GitHub entry prevented asset upload. Version 0.8.8 carries the same verified product correction on a fresh immutable tag.
- The exact stable package from annotated tag `v0.8.8` and commit `b07051956109cc6f1efdcba9f30862788898507b` passed the 52-file portable manifest and all 58 extracted-versus-local WPF render checks. GitHub reports a non-draft, non-prerelease release with exactly three assets whose sizes and SHA-256 digests match the verified local files.
- A fresh physical two-PC v0.8.8 match is still required before claiming end-to-end real-session validation.

## [0.8.6] - 2026-11-09

### Fixed

- Stops the host-authoritative match clock from oscillating between Paused and Running on ordinary staggered telemetry. Short synchronized intervals are no longer treated as capture ambiguity when the complete spatial uncertainty envelope still proves that the pilots are outside the tag radius.
- Preserves each participant's own clock uncertainty in group matches instead of copying the largest peer uncertainty onto every trajectory and counting the same uncertainty twice for a two-player comparison.

### Validation status

- The real-session 0.8.5 diagnostic records 750 `Running -> Paused -> Running` cycles, 2,660 timing-ambiguous capture decisions and only about 7.5 seconds of scored time across roughly 102 seconds of connected play. Live observation independently showed the HUD frozen at `00:04` across consecutive captures while the authenticated connection remained healthy at about 23–24 ms.
- A regression reproduces the measured 32 ms source cadence, 16 ms stagger and 11.931 ms clock uncertainty. The corrected group runtime stays Running, advances the exact authoritative clock and accepts the deep synchronized tag without emitting a pause.
- The complete local Release aggregate built with 0 warnings and 0 errors and passed all 423/423 managed tests, including 53/53 Core and 90/90 Integration tests. The native two-process networking demo, direct-IP authentication, wrong-server-identity rejection and signaling-service process integration also passed; consent-gated private-LAN and separate native ICE/app scenarios were not requested.

## [0.8.5] - 2026-11-08

### Fixed

- Includes the match-start replication and explicit-Join corrections prepared in the unpublished 0.8.4 candidate.
- Makes the test-only visual-evidence gate accept the legitimate one-pixel envelope produced when conservative WPF cropping begins on a fractional physical-pixel phase, while continuing to enforce the button, badge and corner-arc geometry; no renderer enters the product package.

### Validation status

- The exact product correction passed the complete local Release aggregate: 422/422 deterministic managed tests, the native two-process networking demo, direct-IP GameNetworkingSockets authentication, wrong-server-identity rejection and signaling-service process integration.
- The 0.8.4 tag remains immutable and unpublished. Its first package gate exposed the overly strict test-only one-pixel crop assertion before any asset was uploaded; 0.8.5 advances the candidate instead of moving that tag.
- I still need to test the published 0.8.5 build on two PCs, including a portable update, a direct Internet connection across NAT and a separately authorized Uncrashed multiplayer session.

## [0.8.4] - 2026-11-08

### Fixed

- Keeps a joined client connected when authoritative replication coalesces a countdown start, a telemetry-safety pause and the subsequent recovery across consecutive snapshots. The valid `Countdown -> Paused -> Running` sequence no longer becomes a client-side `state-rejected` disconnect and an immediate zero-time draw.
- Keeps a pasted invitation in the Join field without starting a connection. Only an explicit activation of the Join action consumes the invitation and begins the connection attempt.

### Validation status

- The redacted 0.8.3 diagnostics record a joined client accepting the authoritative countdown at state version 1182, then rejecting the next coalesced pause as `state-rejected`; the matching host trace records pause state 1184 and recovery state 1186. This explains the disconnect and immediate `Draw 00:00` symptom without exposing invitation material, identities or endpoints.
- Deterministic replica and group-runtime regressions reproduce the exact 1182/1184/1186 phase sequence, retain the client through recovery, and continue to reject unrelated invalid phase changes. A desktop regression proves that Paste alone leaves the app idle and that only Join changes the connection state.
- I still need to test the published 0.8.4 build on two PCs, including a portable update, a direct Internet connection across NAT and a separately authorized Uncrashed multiplayer session.

## [0.8.3] - 2026-11-07

### Changed

- Highlights an available update with the application accent color and anchors its notification badge across the Settings button's top-right corner without clipping the button.
- Replaces the post-update summary with compact, content-fitted completed, relaunch-failed and failed dialogs that keep the standard top-right close control and only show the result, installed version and Close action.
- Uses source-attributed vector status marks and adds a repeatable measured visual-change workflow for alignment, spacing, clipping and affected-state evidence.

### Fixed

- Centers the Settings glyph, keeps the menu spacing and divider symmetric, and closes the menu directly when the Settings button is pressed a second time or focus moves away.
- Removes the redundant What's new and technical-detail panels after an update and prevents short result messages from leaving a large empty area to their right.

## [0.8.1] - 2026-11-07

### Changed

- Simplifies Copy confirmation to a one-second check on the button's normal neutral surface, without the green success fill or decorative rays.
- Simplifies Paste confirmation to the same one-second neutral check without changing the button surface or adding another animation.
- Aligns the six-tooth settings gear animation to an exact 120-degree rotation and removes its opacity pulse.

## [0.8.0] - 2026-11-07

### Fixed

- Makes the Create tab an actual room-creation action. Selecting it now requests a fresh temporary signaling room and produces the invitation instead of leaving the lobby on an empty invitation prompt.
- Evaluates synchronized capture across each complete common telemetry interval and applies clock uncertainty once as a temporal-overlap gate plus spatial margin. This removes the former two-ended timestamp blind bands while keeping intervals without provable simultaneous telemetry and near-boundary contacts fail-closed.
- Commits a proven capture and its role changes immediately at the exact authoritative contact timestamp, continues scoring the same telemetry interval, and keeps reliable acknowledgement solely for delivery recovery. The former scheduled reveal floor and one-second resume pause remain compatibility-only and are no longer used by the production host runtime.
- Re-evaluates the remainder of a telemetry interval after every atomic capture batch, so Classic and Infection chains are independent of frame partitioning and stop exactly at ambiguity, transition or duration boundaries.
- Clips the result screen's Back to lobby progress fill with the button's runtime rounded geometry so the fill follows the control at every supported size and DPI.

### Changed

- Advances private invitations to `FPVCT-<8-character fingerprint>-MATCH6`, so a newly generated room has a visually different beginning with overwhelming probability while the complete self-contained bearer secret remains long and cryptographically bounded; the fingerprint is verified during parsing, is not an authenticator or unique identifier, and each group slot carries its own participant identity.
- Adds telemetry IPC v2 with local Pitch/Yaw/Roll, a canonical selected-drone identity/name and up to seven bounded process-local remote-Pawn observations. A user-triggered audited-window crop can seed a 16-entry local thumbnail cache and share an optional strictly validated 11 KiB PNG over authenticated direct GNS, never signaling.
- Adds a locally wired, bounded authenticated two-to-eight-participant lifecycle: unique invitation slots with vacant/connected/consumed state, independent per-peer clocks and replay guards, host-authoritative group readiness/scoring and rematch reset, direct-GNS avatar and drone-profile propagation, Classic/Infection and Easy Hunter controls, persisted per-slot radii, partial-roster and host-relative latency fanout, opt-in redacted group diagnostics, and an expiring host-normalized direction HUD. No real multiplayer validation is claimed.
- Enables Steam display-name and normalized-avatar sharing by default while retaining the Settings opt-out. Existing settings created under the former default-off behavior migrate once to enabled; after that, an explicit opt-out persists across restarts.
- Stores opt-in detailed private-match diagnostics in bounded, segmented, process-owned temporary journals with an 8,192-entry memory window, hostile-content revalidation on export, and deletion on normal shutdown. Up to four consecutive sessions can be exported in one compressed bundle.
- Adds bounded process snapshots and identifier-free authoritative lifecycle records to detailed diagnostics without recording invitation material, addresses, Steam identifiers, display names, personal paths, match identifiers or scores.
- Adds one-second monotonic Copy/Paste confirmation, a real-session Join activity indicator, a compact latency placeholder, restrained gear motion and a simplified menu that surfaces Update only when an update is actually available.
- Rewords the start checklist around launching Uncrashed and loading a solo session, disables Tab traversal and focus outlines while retaining Escape/system shortcuts, and harmonizes lobby spacing at the existing fixed window size.

### Validation status

- The final local Release solution build completed with 0 warnings and 0 errors, and all 419/419 deterministic managed tests passed: 34 Telemetry, 53 Core, 96 App, 30 Updates, 89 Networking, 88 Integration, 24 Signaling and 5 adversarial. The native direct-IP process and wrong-identity rejection scenarios also passed; the consent-gated private-LAN and separate native ICE/app scenarios were not requested.
- The structural UI suite passed 14/14 groups, all 53 deterministic WPF states rendered, the telemetry-module guard and disposable installer fixture passed, and the exact extracted portable package passed its 51-file manifest and pixel-equivalence checks.
- A bounded public HTTPS room request returned 201/protocol 1, then the dedicated `SIMULATION / DEMO` harness used the same group coordinator and pinned ICE runtime as the application to create one public eight-player room with seven distinct invitation slots. No invitation or credential was printed or retained.
- The immutable `v0.8.0` tag resolves to merged `main` commit `afe817d9082ca8b2edb24ca3faf4e2438f23e5b1`. The published unsigned portable ZIP is exactly 114,026,987 bytes with SHA-256 `2F5152D71E78C7301A7D14C134A78A30864B02D70F3605E2546883DDAA503215`; the release SBOM and checksum manifest were also uploaded and their GitHub digests matched the local files. GitHub-hosted jobs were rejected before runner startup because the account billing or Actions spending limit requires attention, so publication used the recorded local gate rather than claiming hosted execution. Real telemetry-v2 reflection, image capture, other-Pawn enumeration, peer connection/NAT traversal, a distinct-PC MATCH6 session, a real three-to-eight-player match/rematch, a physical update, and visible capture latency remain unvalidated.

## [0.7.17] - 2026-11-05

### Fixed

- Keeps a protocol-V5 client connected when a native packet waited in the GNS receive queue. The packet-arrival timestamp remains the source for round-trip estimation, while the refresh scheduler now uses the current managed monotonic time and can no longer mistake normal queueing for a local clock rollback.
- Serializes outbound signaling sequence assignment in the single send loop, preventing concurrent native callbacks from reaching the signaling service out of order and being rejected as replayed signals.
- Treats a pre-match disconnect as a lost lobby member instead of a completed match, so it no longer opens a zero-time `Draw` result or leaves a stale `2/2` participant list.
- Keeps missing telemetry non-fatal while players are still in the lobby, while preserving the fail-closed timeout during countdown or an active match.
- Cancels a pending Start request when readiness is lost and requires a new explicit Start action after the lobby becomes ready again.

### Changed

- Creates and renews host invitations only after an explicit action. An expired, failed or consumed room is not recreated in the background, avoiding accidental signaling rate-limit exhaustion.
- Treats each pasted invitation as a single attempt for the current application run and asks for a fresh host invitation instead of retrying signaling material that can legitimately be rejected as a replay.

### Validation status

- I saw the published `v0.7.16` fail between two physical PCs. The lobby briefly reached `2/2`, then closed, later retries were rejected or rate-limited, and one pre-match closure produced a false `Draw 00:00` result.
- A local two-process reproduction authenticated and encrypted both peers, delivered one clock sample and one authoritative lobby state, then failed the client in under one second. This isolated the receive-timestamp versus scheduler-time defect without using Uncrashed or synthetic trajectories.
- After the correction, a strict local loopback soak held the encrypted lobby for 60.323 seconds on the client and 61.006 seconds on the host, accepted nine clock samples on both sides, retained the authoritative `Lobby` phase, and ended only at the probe's intentional cancellation. This is not evidence of a distinct-PC Internet/NAT or in-game match; that physical `v0.7.17` check remains required after publication.
- The complete local Release aggregate built with 0 warnings and 0 errors and passed 368/368 deterministic managed tests: 27 Telemetry, 45 Core, 79 App, 30 Updates, 82 Networking, 76 Integration, 24 Signaling and 5 adversarial tests. The portable-updater lifecycle and signaling-service process scenario passed; the three generated-fixture native process scenarios were explicitly excluded and native ICE/app scenarios were not requested.

## [0.7.16] - 2026-11-05

### Fixed

- Prevents a protocol-V5 client from closing immediately after joining while the first clock-synchronization exchange is still pending. The client now waits for an accepted clock sample before converting its monotonic timestamp onto the host timeline.
- Presents the first authoritative lobby state without time projection until that mapping exists, then resumes the normal host-timeline projection. Start and role-transition scheduling continue to fail closed when a trustworthy mapping is unavailable.
- Preserves bounded, share-safe internal failure codes instead of collapsing recognized session-validation failures into the generic `private-match-failed` result.

### Validation status

- I saw the published `v0.7.15` close the connection when both physical PCs were running that same version. The client report established successful direct authentication and encryption followed by zero accepted clock samples and zero authoritative states.
- A two-process loopback reproduction produced the same post-configuration failure. After the correction, the same isolated probe stayed connected for ten seconds, authenticated and encrypted both peers, accepted four clock samples on each side, delivered the first authoritative state, and ended only when the bounded probe cancelled itself.
- The complete local Release aggregate built with 0 warnings and 0 errors and passed 358/358 deterministic managed tests, including 81/81 Networking and 73/73 Integration. Native direct-IP authentication, wrong-identity rejection and the signaling-service process scenario passed; the consent-gated private-interface listener and native ICE/app scenarios were not requested. The separate loopback probe does not use Uncrashed or synthetic trajectories and is not evidence of a real two-PC, Internet, NAT, or in-game match; that physical `v0.7.16` check remains required after publication.

## [0.7.15] - 2026-11-05

### Fixed

- Accepts a byte-exact empty `mods.txt` pre-installation backup as a valid regular file. Empty mod registries are legitimate, and their recorded SHA-256 still has to match; missing, unsafe, oversized or altered backups remain rejected.
- Rechecks telemetry through the stable-status path before acting on a setup prompt and closes a stale prompt when the installation is already verified instead of running installation again.

### Validation status

- A read-only audit found five archived production manifests that all recorded the same legitimate zero-byte pre-install registry backup and its exact empty-file SHA-256, proving the repeated false `managed-file-drift` classification.
- The local Release aggregate built with 0 warnings and 0 errors and passed 355/355 deterministic managed tests. The dedicated regression accepts the exact empty backup, then changes it and confirms that genuine drift still fails closed.
- The external portable-updater lifecycle, signaling-service process check, UI structural checks and format verification passed. The three generated-fixture native process scenarios were explicitly excluded.
- This local evidence does not claim a physical `v0.7.13` to `v0.7.15` update; that observation remains required after publication.

## [0.7.13] - 2026-11-05

### Fixed

- Replaces the native Windows portable-update result message box with a branded FPV Chase & Tag result window that shows the installed version and bounded release highlights after relaunch.
- Carries one-use, path-free release details across future portable updates and provides an embedded summary for the first update from a version that predates that state.
- Retries only transient telemetry-manifest startup reads for a bounded 240 milliseconds, keeps genuine integrity or compatibility failures immediate, and automatically dismisses a required setup window when the verified installation is found.

### Changed

- Removes the temporary blue version badge from the normal main header now that the corrected portable updater has been physically verified.

### Validation status

- I updated the published `v0.7.11` portable application to `v0.7.12`. The application closed, replaced itself, relaunched, and displayed the compiled `v0.7.12` badge. The same observation exposed the native update-result dialog, missing release summary, and a telemetry setup prompt addressed by this release.
- A later read-only audit found the installed telemetry manifest and all five managed-file hashes intact, and five production status reads plus an exact-application restart classified the installation as ready without reopening setup. This establishes the current healthy state, not the unobserved reason for the earlier prompt.
- The local Release aggregate built with 0 warnings and 0 errors and passed 354/354 deterministic managed tests, the external portable-updater lifecycle, the signaling-service process check, and all structural policy groups. The three generated-fixture native listener scenarios were explicitly excluded.
- A disposable unsigned `0.7.13-preview.1` development package verified its 51-file manifest and all 52 extracted/local WPF renders, including the branded update-completion window. It was not uploaded or published.

## [0.7.12] - 2026-11-05

### Changed

- Adds a prominent version badge beside the application title, sourced from the compiled assembly version, so a completed portable update is immediately visible after relaunch.

### Validation status

- I updated the published `v0.7.11` portable application to this release and observed the compiled `v0.7.12` badge after automatic relaunch. The update succeeded, while its native result dialog, absent release summary, and unexpected telemetry setup prompt motivated the `v0.7.13` corrections.

## [0.7.11] - 2026-11-05

### Fixed

- Retries only transient Windows `IOException` and `UnauthorizedAccessException` directory-move failures for a bounded interval after the old application exits, including the rollback move, instead of abandoning an otherwise valid portable update on the first short-lived file lock.
- Extends the external updater-process regression with a real exclusive file handle held across the first replacement attempt, and reports the updater's bounded path-free reason code when the helper exits unexpectedly.

### Validation status

- Immutable `v0.7.10` release workflow run `#34` (`42038689608`) passed the exact-source release gate, publication audit, pinned dependency acquisition, and native ICE build. Its deterministic updater-process success scenario then returned updater exit code `4`; packaging, checksums, SBOM, payload upload, and publication were skipped. No `v0.7.10` GitHub Release or release asset exists, and that tag is not moved or reused.
- The same source and helper process regression had passed before tagging in pull-request and post-merge package preflights, so the hosted failure is consistent with a timing-dependent failure and did not reproduce as a stable package-input error. The failed harness did not surface its bounded journal reason, so the exact Windows exception was not recorded. A transient executable or scanner handle is the supported inference, not a claimed observation; the new regression reproduces that class with an exclusive handle before accepting the bounded retry correction.
- The corrected local Release aggregate built with 0 warnings and 0 errors, passed the real exclusive-lock updater process regression, 30/30 Updates, 70/70 App, 79/79 Networking, 72/72 Integration, 24/24 Signaling, and 5/5 adversarial tests. Critical coverage passed with Updates at 83.65 percent line and 70.42 percent branch coverage against required 75 / 60 percent thresholds. Its three generated-fixture GNS process scenarios were explicitly skipped; exact-package and hosted validation remain required before tagging.

## [0.7.10] - 2026-11-05

### Fixed

- Replaces the copied WPF application update helper with a dedicated non-WPF, self-contained updater so the helper can start outside the application directory without missing `PresentationNative` and related WPF runtime files.
- Requires an explicit updater-readiness handshake before the running application closes, and keeps a bounded redacted result record so a later failure can reopen the previous application with an actionable technical code.
- Adds an external-process portable-update regression that exercises isolated helper startup, parent exit, manifest replacement, user-file preservation, rollback, and relaunch instead of calling only the in-process file-replacement method.

### Validation status

- On 5 November 2026, the actual `0.7.1` helper downloaded the published `0.7.9` ZIP completely and verified its GitHub digest, then crashed twice before replacement. Windows recorded `.NET Runtime` event 1026 with `System.DllNotFoundException` in WPF `HwndSubclass`; the update directory contained only the ZIP and copied application EXE, while the copied executable required external WPF native files. The original `0.7.1` directory remained unchanged.
- The complete local deterministic aggregate, isolated helper-process regression, source formatting, PowerShell analysis, and critical coverage gate passed before packaging. Exact-package and hosted checks remain mandatory before publication. Existing `0.7.1` through `0.7.9` installations require one manual update because their old helper fails before it can read a corrected package; a later corrected-to-corrected release is still required for physical automatic-update validation.

## [0.7.9] - 2026-11-05

### Fixed

- Corrects every 100-percent packaged-UI semantic probe for a cropped hosted viewport, including Ready, the unboxed white application mark, and invalid Join input. The previous checks incorrectly rescaled design coordinates when WPF kept the content at 100% and reduced only the window viewport, so they inspected different pixels on the GitHub runner even though the approved visuals were intact.
- Replaces the renderer-specific exact-pixel assumption with a bounded semantic green assertion that still rejects white, gray, yellow, red, or missing status text.
- Separates the real cropped viewport matrix from a complete deterministic 760 x 780 design-surface matrix. Borderless fills, outlines, and segmented accents now use the explicit requested rendering DPI and reject out-of-frame scanlines instead of deriving scale from or clamping into the viewport.

### Changed

- Shares the Ready and complete borderless-geometry assertions with the Windows 2022 and Windows 2025 hosted UI-compatibility lanes, including deterministic cropped-viewport and 100–400-percent full-design regressions.
- Extends the required `Windows application tests` check to fetch the pinned payload, build the pinned native ICE runtime, create an exact unpublished package under a disposable local tag, verify public-asset licenses, and run the complete packaged-application test before any real release tag is created. The disposable tag is never pushed and the package is never published.
- Makes the release gate reject a tag before any native build unless its exact commit already has successful `main` push runs for the complete CI package preflight, source-quality checks, and hosted Windows 2022/2025 UI compatibility.
- Retains bounded `SIMULATION-DEMO` preview evidence from pre-tag CI failures so a renderer regression can be inspected without rerunning a publication workflow.

### Validation status

- GitHub release workflow run `#32` (`41950807231`) for immutable tag `v0.7.8` and commit `0e9b681eb50205666e92561f36e3dc29a17e6653` passed the publication gate, pinned native ICE build, complete deterministic suite, Cloudflare dry check, portable ZIP build, and public-asset license gate. It then stopped in `tests/AppPackage.Tests.ps1` because the Ready-color check mapped its fixed design rectangle through the smaller runner bitmap even though the content itself had not been scaled.
- SBOM generation, installer lifecycle, release-payload upload, attestation, and publication were skipped. No `v0.7.8` GitHub Release or release asset exists, and that immutable tag is not reused.
- Pull-request preflight run `41957177500` then proved the new gate works before publication: native build, exact unpublished ZIP, and licenses passed, while package verification caught the same stale coordinate transform on the white application mark. The 43 bounded captures were retained in artifact `13384627835`; no merge, tag, or release occurred. The shared absolute-coordinate regression now covers Ready, logo, and invalid-input probes together.
- Pull-request preflight run `41961567611` passed the clean-checkout suite, pinned native ICE build, exact unpublished ZIP construction, and public-asset licenses. Package verification reported the remaining viewport-derived scale through the four Refresh, Copy, footer Ready, and stepper fill coverages; inspection established that the same scale also fed the subsequent outline and Create-accent scanlines. The ZIP SHA-256 was `51E2C4031787F67D84A94784FDDB6A5311D34FB019ED0B068A42179426E88230`; artifact `13387791734` retained the 43 previews, the disposable tag and tree were cleaned, and no merge, real tag, or release occurred.
- The corrected local Release aggregate built with 0 warnings and 0 errors and passed all 343/343 deterministic managed tests, all 14 structural UI groups, the signaling-service process scenario, the cropped-viewport semantic regression, and the package-preflight policy; its three generated native-process scenarios were explicitly skipped. The latest local UI-compatibility run built with 0 warnings and 0 errors, produced all 51 bounded renders, found 238 semantic-green Ready pixels, and passed all eight complete-design DPI cases from 760 x 780 through 3040 x 3120. The required corrected GitHub package preflight and hosted Windows 2022/2025 runs remain pending. No real two-PC protocol-V5 match, physical portable update, relay, Authenticode, or published-release validation is claimed by these changes.

## [0.7.8] - 2026-11-05

### Fixed

- Waits monotonically for bounded, stable post-uninstall cleanup so Inno Setup's deferred `_unins-done.tmp` removal is not misclassified as persistent application payload.
- Still rejects persistent payload, a non-directory replacement, inaccessible state, or a reparse-point root instead of weakening the uninstall gate.

### Changed

- Added a short physical install/upgrade/uninstall preflight with a real pinned Inno Setup fixture to ordinary pull-request CI, before any release tag is created.
- Moved release-license, packaged-application, and executable SBOM checks before the long installer lifecycle gate so their results are no longer hidden by an earlier lifecycle failure.

### Validation status

- GitHub release workflow run `#31` (`41943851751`) for immutable tag `v0.7.7` and commit `6a00a744a343cd27ab7762eea4331fc22d07a643` passed the release gate, pinned native ICE build, complete deterministic suite including native-process scenarios, Cloudflare dry check, portable ZIP build, pinned Inno Setup bootstrap, and unsigned installer build.
- Redacted artifact `13378967661` records successful install process and manifest verification, upgrade process and manifest verification, and uninstaller process completion. The harness then reported `UNINSTALL_LEFT_PAYLOAD` in `post-uninstall`; complete logs show Windows error 145 followed by creation of `_unins-done.tmp`, consistent with deferred Inno Setup self-cleanup. Payload removal and user-state preservation were not established by that run.
- License, packaged-application, SBOM, release-payload, and publication steps were skipped. No `v0.7.7` GitHub Release or release asset exists.
- Deterministic regressions accept delayed deletion while rejecting persistent and replaced payload roots. The local Release aggregate completed with 0 warnings and 0 errors, all 343/343 managed tests, all 14 structural UI groups, and the signaling-service process scenario; its three generated native-process scenarios were explicitly skipped. Pull request `#61` and post-merge CI run `41950108440` passed the real pinned-Inno disposable lifecycle preflight and the required Windows/signaling checks before tag creation.
- The later exact `v0.7.8` workflow passed those lifecycle corrections and all gates through package licensing, then exposed the hosted-viewport Ready assertion defect recorded under `0.7.9`; it published no release.
- No real two-PC protocol-V5 match, physical portable update, relay, Authenticode, or published-release validation is claimed by these preparation changes.

## [0.7.7] - 2026-11-05

### Fixed

- Made disposable installer logs use a monotonic bounded retry with sharing-aware reads, per-phase head/tail limits, path redaction, and explicit unavailable or truncated states.
- Made lifecycle evidence and cleanup fail closed with stable codes without allowing a transient log lock to suppress the phase report or replace an earlier lifecycle failure.

### Validation status

- GitHub release workflow run `#30` (`41934495966`) for immutable tag `v0.7.6` and commit `10229ea6e6569bfb9e02ab2f68fbef727eeb3690` passed the release gate, pinned native ICE build, complete deterministic suite including native-process scenarios, Cloudflare dry check, portable ZIP build, pinned Inno Setup bootstrap, and unsigned installer build.
- Evidence collection then attempted to read `uninstall.log` while another process still held it. That exception prevented the phase JSON and redacted log from being written, so the completed lifecycle phases cannot be established from run `#30`. The upload step found no files; SBOM, final package verification, release-payload upload, and publication were skipped. No `v0.7.6` GitHub Release or release asset exists.
- Deterministic tests cover missing, locked, released, oversized, path-bearing, and multi-phase logs without executing an installer locally. The local Release aggregate completed with 0 warnings and 0 errors, 343/343 managed tests, all 14 structural UI groups, and the signaling-service process scenario; its three generated native-process scenarios were explicitly skipped. The later tagged `v0.7.7` workflow passed complete native and deterministic coverage, then stopped at the post-uninstall timing race recorded under `0.7.8`; it published no release.
- No real two-PC protocol-V5 match, physical portable update, relay, Authenticode, or published-release validation is claimed by these preparation changes.

## [0.7.6] - 2026-11-05

### Fixed

- Replaced the invalid `Select-Object -Single` call in the disposable installer lifecycle gate with an executable validator that requires exactly one bounded package manifest and verifies every installed file plus the installed manifest itself.
- Recorded install, upgrade, uninstall, user-state preservation, and the current failure phase independently so a later lifecycle failure cannot falsely report an already completed installation as failed.

### Validation status

- GitHub release workflow run `#29` (`41925311666`) for immutable tag `v0.7.5` and commit `04f810e2f3c9772dd64e9d6ea3ddd463773e4536` passed the release gate, pinned native build, complete deterministic suite, Cloudflare dry check, portable package build, and pinned Inno Setup compiler bootstrap.
- The first silent installer run then completed successfully, but the lifecycle harness failed immediately afterward because PowerShell has no `Select-Object -Single` parameter. Upgrade, uninstall, SBOM generation, release-payload upload, and publication were skipped; no `v0.7.5` GitHub Release or release asset was created.
- The corrected manifest validator passed deterministic valid, missing, duplicate, malformed, hostile-path, hash, size, and installed-manifest cases without executing an installer locally. The later tagged `v0.7.6` workflow passed that validator but stopped while collecting the still-locked uninstall log; it published no release.
- No real two-PC protocol-V5 match, physical portable update, relay, Authenticode, or published-release validation is claimed by these preparation changes.

## [0.7.5] - 2026-11-04

### Fixed

- Made the release build derive and embed the exact SHA-256 fingerprints of GameNetworkingSockets and all three pinned native dependencies together, preventing a runner-built dependency from being checked against a stale local fingerprint.
- Made native-process readiness waits monotonic and retained only bounded, share-safe failure markers when a child exits before creating its invitation.
- Published private native-test invitations only after a same-directory, flushed atomic move, preventing the harness from observing a partially written invitation.

### Validation status

- GitHub release workflow run `#28` (`41915652329`) for immutable tag `v0.7.4` and commit `822b7d3dc7cbdd2c2038b8ece6b6b4d11ce7ce00` passed the release gate and pinned native build. The managed suites completed successfully, including 80/80 Networking, 72/72 Integration, 24/24 Signaling, and 5/5 adversarial tests.
- The first native-process scenario then failed because its host exited with code 1 before creating the private invitation. Packaging, SBOM generation, and publication were skipped; the workflow produced no artifact, release asset, or GitHub Release.
- The corrected local Release build completed with 0 warnings and 0 errors. Without opening a local native listener, 343/343 deterministic managed tests and all 14 structural UI groups passed; this does not validate the three native process scenarios.
- The immutable `v0.7.5` workflow later passed its native and deterministic gates and physically completed the first silent installation, then stopped on an invalid PowerShell parameter in the lifecycle harness before upgrade, uninstall, or publication. No `v0.7.5` GitHub Release or asset exists.

## [0.7.4] - 2026-11-04

### Added

- Added a compact original three-bar lobby latency indicator with an exact millisecond value, five semantic quality levels, accessible descriptions, bounded refresh, and no additional network or Internet probe.
- Added private-match protocol V5 for scheduled post-capture role transitions using distinct schedule, commit, and acknowledgement stages before score can resume.
- Added participant-neutral capture evaluation with bounded timing uncertainty, common timestamp watermarks, sequence-gap handling, and fail-closed pause behavior for ambiguous contact.

### Changed

- Moved Ready interaction to the lobby footer. Participant rows now show non-interactive readiness, while the host sees Ready first and Start match only after becoming ready.
- Capture now freezes score at the first provable contact. New roles remain hidden until the common reveal deadline, and scoring resumes only after acknowledgement, the later resume deadline, acceptable clock evidence, and fresh common telemetry.
- Lobby latency remains diagnostic only: client rows show round-trip time to the host and the host row shows average peer RTT. It does not enter capture, role, or score computation.

### Fixed

- Restored the local player’s Steam display name and avatar while keeping peer sharing explicitly opt-in. Peers still receive the neutral `Pilot` identity until sharing is enabled.
- Made approved telemetry-module migrations preserve a verified UE4SS core, mutable IPC state, and unrelated mod data instead of repeatedly requesting a full UE4SS reinstall.
- Buffered bounded early client state updates until their matching protocol-V5 transition became safe to expose.
- Kept exact but no-longer-safe transition proposals and commits recoverable for cancellation and rescheduling, refreshed frozen-state timeline anchors after long fairness pauses, and accepted coherent same-participant map changes only after the host's fresh common baseline.
- Applied a due acknowledgement-required resume before any newer routine snapshot, preventing a delayed client dispatcher from treating ordinary host progress as a conflicting V5 state.
- Stopped the host runtime from draining queued telemetry after a time-limit frame finishes the match, so a later buffered frame cannot turn normal completion into a failed session.
- Corrected the tracked-publication audit findings that stopped the immutable `v0.7.2` workflow before package construction, including JSON-escaped SBOM path detection and aligned self-hosting example paths.

### Validation status

- The local Release aggregate built with 0 warnings and 0 errors and passed 343/343 deterministic managed tests: 27 Telemetry, 45 Core, 69 App, 22 Updates, 79 Networking, 72 Integration, 24 Signaling, and 5 adversarial quality-gate tests.
- A local development package passed its 50-file manifest and 43 pixel-equivalent WPF render checks. The exact tagged GitHub workflow later stopped in the first native-process scenario before package construction, so no `v0.7.4` archive or checksum exists.
- No real two-PC protocol-V5 match, visible role-reveal skew measurement, reversed-host run, physical Windows update, real installer/recovery/removal test, relay validation, Authenticode validation, or published-release validation is claimed.

## [0.7.3] - 2026-11-04

### Changed

- Hardened protocol-v4 scheduling, bounded queues, telemetry-gap handling, and hostile-input validation while keeping match rules authoritative on the participant host.
- Isolated simulation, preview, probe, and operator-harness functionality from the product package and strengthened the private-Lab boundary.
- Made the Windows x64 package reproducible by isolating SDK intermediates and tightened persistence, accessibility, dependency, release-provenance, diagnostics-redaction, and update-trust gates.

### Validation status

- Pull request 53 recorded a Release build with 0 warnings and 0 errors, 296/296 managed tests, the permitted local process scenarios, and a 50-file portable package with 43 pixel-equivalent WPF renders.
- GitHub CI, source-quality, private-Lab synchronization, and the explicit CodeQL availability-gate workflows completed successfully for the merged hardening commit.
- The first `v0.7.2` publication attempt stopped at the tracked-publication audit before package construction. Seven synthetic example/fixture matches were corrected, and ordinary CI now audits the actual tracked candidate. The immutable `v0.7.2` tag remains unpublished; this corrected candidate uses `v0.7.3`.
- No new real two-PC protocol-v4 run, physical Windows update, real installer/recovery/removal test, relay validation, Authenticode validation, or public-release validation is claimed.

## [0.7.1] - 2026-11-03

### Fixed

- Added private-release updates for my GitHub account. Settings uses a temporary device code to connect in the browser. A private GitHub App limited to read-only Contents access provides short-lived credentials stored with Windows DPAPI. Authorization is never forwarded to the release asset host. Collaborators continue to download private releases manually.
- Kept anonymous release checks first so public releases will work without a GitHub account when the repository becomes public at version 1.0.0. The release workflow now rejects a private `v1.0.0` or later tag.
- The existing v0.7.0 package cannot gain this feature automatically because its embedded updater has no private-release authentication. I need to install v0.7.1 once from the private GitHub release. Later versions can update from Settings.

### Validation status

- The .NET application builds and the update-client tests cover authenticated metadata, asset redirects without token forwarding, and checksum validation. A physical Windows update from a real private release has not yet been recorded.

## [0.7.0] - 2026-11-03

### Changed

- Added a Settings update flow for official portable ZIP releases: show the latest version, verify the GitHub asset digest, replace the extracted package after exit, preserve added local files, and reopen the application. Signed installer updates keep their existing certificate checks.
- Wrapped the portable application in one `FPV Chase & Tag` folder whose Windows Generic template avoids the default Downloads-style date grouping without changing user-wide Explorer settings.
- Reworked retained-session rematches: win/loss results show each player's Ready state and local Match details, Rematch and timed Back actions; the host synchronizes a bounded 5–30 second return delay, and two Ready players enter a `3–2–1–GO!` restart after the existing telemetry gates pass.
- Replaced my original room-creation credential with bounded public room creation so every installation can host without receiving a Cloudflare secret.
- Kept the server secret exclusively in Cloudflare as an HMAC key for requester pseudonyms, with six creations per minute, eight active rooms per requester, and the existing global capacity limit.
- Removed the public application's DPAPI organizer-credential dependency and preserved the package guards that reject credentials from release artifacts.

### Validation status

- Local TypeScript, Worker black-box, Cloudflare runtime, Wrangler dry-run, .NET, UI, packaging, publication, license, and no-deployment checks pass.
- Cloudflare Worker version `29b093a1-34c1-4777-929f-42eb4c457397` passed a bounded real HTTPS check: six 30-second rooms were accepted and the seventh request returned `429 rate-limited` with `Retry-After`.
- A real two-PC Uncrashed match and a physical Windows update have not been recorded for this version.

## [0.6.0] - 2026-10-29

### Changed

- Adopted the concise `MAJOR.MINOR.PATCH` release scheme without a beta counter; the earlier beta tags remain immutable archives.
- Prepared the repository for public visibility with English-only contribution templates, release provenance attestations, code ownership, and a final-release workflow.
- Kept the unsigned ZIP installation path and its explicit SmartScreen warning; no paid signing service is required to publish this release.
- Fixed telemetry setup so the embedded payload is verified asynchronously against current integrity metadata, staged only once during an update, and can be cancelled without leaving the interface frozen.

### Validation status

- Deterministic application, packaging, publication, license, and no-deployment signaling checks remain mandatory for the final tag.
- A real Uncrashed multiplayer-lobby match has not yet been recorded in repository validation evidence and is not claimed by this release.

## [0.6.0-beta.2] - 2026-10-29

### Changed

- Relicensed original project source code, documentation, and project-created assets under `GPL-3.0-only`; third-party components and media retain their own terms.
- Rewrote the README around the intended same-lobby, same-map Uncrashed flow, four plain-language benefits, and an adjacent validation limitation.
- Replaced the connection guide with the approved 1600 × 858 editable SVG.
- Bumped application, installer, portable-package, and telemetry-installer metadata to `0.6.0-beta.2`.

### Security and release governance

- Added deterministic checks for the canonical GPLv3 text, package license/notices, active-document license regressions, and connection-guide integrity.
- I recorded my decision to change the license in ADR 0024.
- Kept Authenticode and SmartScreen separate from licensing, and documented SignPath Foundation as an unpromised future path.
- I approved the bundled audio bank and kept an inventory of file hashes for release checks.

### Known limitations

- A real Uncrashed multiplayer-lobby match has not yet been recorded in repository validation evidence; current evidence covers solo telemetry and the companion's authenticated network path.
- The beta remains unsigned. GPL licensing does not remove SmartScreen warnings or create publisher reputation.

## [0.6.0-beta.1] - 2026-10-28

### Changed

- Simplified the primary README to the product banner, warning, concise product explanation, highlights, connection guide, download steps, and essential documentation links.
- Repositioned the current application as `0.6.0-beta.1` instead of a preview and simplified installation to download, unblock, extract, and run.
- Described the product as private multiplayer software while retaining explicit evidence that networking beyond the tested pair is not yet validated.
- Added a bounded release mode that can publish an explicitly unsigned portable `-beta.N` release while preserving the signed installer as a separate draft-only path.

## [0.6.0-preview.40] - 2026-10-28

### Changed

- Reduced the application and installer to one canonical English interface, resource dictionary, README set, and satellite-resource language.
- Rebuilt the public README gallery around readable crops of the four HUD widgets and the complete Victory and Defeat panels.
- Made the release-status section derive authority from GitHub Releases and a published SHA-256 checksum instead of a stale hand-written V1 statement.
- Renamed the bundled role-audio files and catalogue entries from French role names to `evader` and `hunter`.

### Added

- A Windows code-signing guide covering Microsoft Store MSIX, Azure Artifact Signing eligibility, direct-download OV certificates, SmartScreen, and the repository's current Authenticode integration.

### Removed

- Removed the previously shipped two-bot demonstration feature, including its launcher, command-line entry point, package assets, screenshots, and user-facing documentation. Synthetic scenarios remain isolated development fixtures and are not product modes.

### Validated

- Sequential Release solution build: **0 warnings, 0 errors**.
- Clean-checkout deterministic aggregate: **217/217** .NET tests with the three generated-fixture native process scenarios explicitly skipped, plus the English-only structural UI suite.
- Portable package: **49 manifested files**, **41 deterministic WPF renders**, and no non-English or product-demo payload; SHA-256 `E61B8BCEE36FC8DCA995DB933254FE9D181BF72EFBB89270BC7329F1B33D55F9`.

### Known limitations

- The package is unsigned, updater downloads remain disabled without a trusted signer pin, and no physical install/update/uninstall cycle or fresh two-PC match has been validated for this candidate.

## [0.6.0-preview.39] - 2026-10-27

### Changed

- Assigned a new immutable preview number to the Cloudflare-configured portable candidate instead of reusing the earlier `preview.38` identity.
- Removed the desktop test's hard-coded application version so it follows the assembly version under test.

### Security

- Added release-evidence gates that reject version, byte-length, SHA-256, or package-content drift before a package can pass.
- Added strict validation for the packaged `PublicServices.json` schema and public-only values.

### Validated

- Full local deterministic aggregate: **227/227** .NET tests plus the explicitly scoped native process scenarios.
- Portable package: **52 manifested files** and **44 byte-identical local/package WPF renders**; SHA-256 `E1DA9D9C42CA7054DADA29CBDDC603ECB3B9E437C900BED8D1834E45C1D49859`.

### Known limitations

- The candidate is unsigned, the updater remains disabled without a trusted signer pin, and no physical install/update/uninstall cycle or fresh two-PC match has been validated.

## [0.6.0-preview.38] - 2026-10-27

### Added

- Final GitHub repository configuration and a migrated Cloudflare signaling deployment in the intended account.
- Account-pinned, recoverable Cloudflare deployment tooling that keeps the organizer credential out of source control and redacts account details from normal output.

### Validated

- Clean-checkout GitHub CI for the Windows application and signaling checks.
- Public Worker health plus a same-PC, two-process WSS signaling exercise covering peer authentication, encryption, a simulated role change, and reconnection.
- The full local deterministic aggregate with **227/227** .NET tests and the explicitly scoped native process checks.

### Known limitations

- No public V1 has been published.
- The current package and installer are not signed with a publicly trusted Authenticode certificate, and no physical install/update/uninstall cycle has been validated.
- The current candidate has not been replayed in a fresh complete match on two PCs and two networks; same-PC signaling evidence is not a substitute.
- Physical speaker output and real multi-monitor/DPI transitions remain unverified.

## [0.6.0-preview.37] - 2026-10-26

### Added

- Local victory and defeat cues.
- Master volume plus independent Evader, Hunter, Victory, and Defeat channels.
- Victory/Defeat sound selectors and previews in Audio settings.
- Deterministic result-audio selection and legacy-volume migration.

### Changed

- Expanded native WPF preview coverage for the complete Audio settings page.
- Updated the portable preview package and its manifest.

### Known limitations

- No public V1 was published.
- Physical speaker output and a new complete two-PC match were not validated for this preview.
- The bundled media is covered by documented upstream licenses or my dated redistribution statement. Keep private source and license records for externally sourced files. See [asset provenance](docs/legal/asset-provenance.md).

Historical implementation and validation details remain available in the repository documentation while the public release notes are being consolidated.
