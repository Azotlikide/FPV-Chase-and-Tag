# Lobby and HUD guide

Use this guide to understand the Windows controls, the information shared in a companion room and the conditions that enable each action. For the portable ZIP, start with [first launch](../SUPPORT.md#first-launch).

> [!WARNING]
> The owner reports permission for [free public distribution of the companion for private play among friends](decisions/0008-real-two-player-integration-boundary.md#distribution-and-play). A companion room is separate from an Uncrashed lobby. The current test procedure covers only consented solo telemetry on the audited build. Keep the module out of public and multiplayer sessions while shared-lobby compatibility remains unverified. See [validation and limits](validation.md#open-limitations-before-v1).

## Before you connect

- Exchange codes privately with people you trust. Anyone with the code may take that slot. A direct peer can see your network address and save shared data. Read [what a room invitation allows](../SECURITY.md#what-a-room-invitation-allows).
- Open the gear menu and choose **Settings → Diagnostics & privacy**. Steam profile sharing is on by default. Turning it off before connecting sends the name **Pilot** without an avatar. [Drone profile sharing](../PRIVACY.md#before-creating-or-joining-a-room) is separate.
- Use the same companion version on each PC. **Settings → Application updates** shows the installed version. See [update instructions](application-updates.md) for the public release channel and earlier beta installations.
- **Settings → General** controls **Remember Create / Join**, system tray behavior and automatic lobby return. A remembered **Create** tab can open without an active room. A dash in **Invite code** means there is no code to copy.

## Create or join a companion room

**Host.** When the host controls are unlocked and no room is open, **Settings → Game rules → Maximum players** sets the roster size, including the host. A room has two to eight fixed places. Every place must be filled before a match can start.

1. Select **Create** to request a room. An installation with signaling configured needs no organizer key or Cloudflare account.
2. Use **Copy** to send the complete temporary invitation privately to **one** person. The displayed text can be shortened to fit the field.
3. For a larger roster, wait for that guest to connect. As slots fill, the app presents an available invitation. Use a different invitation for each guest. The player count shows how many places are filled.

**Guest.** Select **Join**, paste the complete invitation exactly as received and use the **Join** button. Extra spaces, an incomplete code or an expired invitation can prevent connection. A check mark confirms a clipboard action. Check the roster and connection status to confirm a join.

**Changing rooms.** Refresh replaces the room and disconnects its participants. Switching between **Create** and **Join** can also end the current session. Tell the group before switching. If a code leaks, stop using it and follow [the exposure procedure](../SECURITY.md#if-a-secret-was-exposed).

## Check readiness

| What you see | What it means |
| --- | --- |
| A missing player or a partial roster | The host is waiting for the remaining authenticated participants. |
| **Waiting for drone** | The app has no verified drone profile to show yet. When available, select a thumbnail for a larger preview. A saved profile can be available without a live position. |
| A latency value | Guest rows show the round-trip time to the host. The host row averages connected peers. A dash means no measurement is available. |
| **Ready** or **Not ready** | Each participant controls their own readiness from the footer. The roster displays the current state. |
| **Start match** | Only the host can request the first start. The full roster must be ready, with fresh same-map telemetry, synchronized clocks and a common frame the host can evaluate. |
| Start lights | Three amber lights count down with **3, 2, 1**. The lights briefly go dark. Wait for **GO!** and all three green lights. |
| **Paused** | A break in telemetry can interrupt scoring. Check the status before assuming a capture was missed. |

The participant host applies the [rules](rules-engine.md). In **Classic**, a capture exchanges the Hunter and Evader roles for the pair. In **Infection**, a caught Evader becomes another Hunter. Each pilot starts as Hunter once per rotation. The final ranking uses cumulative survival across the series. The host can choose the first chaser or **Random**, set distances and timing, and adjust optional **Easy Hunter** assistance. Guests can inspect the shared rules.

## Read the HUD

These examples show the desktop interface with fictional pilots. In the [default layout](decisions/0065-responsive-flight-hud.md), look at the top center for your time and role. A blue wing means **Evader** and a red target means **Hunter**.

| Personal timer | Your role |
| --- | --- |
| ![Total escape time of 1 minute and 24 seconds](assets/screenshots/hud-timer.png) | ![Blue wing and Evader above the caption Your role](assets/screenshots/hud-role.png) |

In **Classic**, **Total escape** adds up your time as Evader. In **Infection**, the timer shows the time left in the round and the round number for both roles. If you become a Hunter after a capture, **Captured** replaces **Your role**. **Paused** takes priority over both captions.

| Leaderboard at top left | Players at top right |
| --- | --- |
| ![Local pilot leads with 01:24. Rival pilot has 00:52 and a gap of minus 32 seconds.](assets/screenshots/hud-leaderboard.png) | ![The first pilot is the Evader. The second is the Hunter.](assets/screenshots/hud-players.png) |

Both lists follow the same score order. Find your outlined row on the left and read across to the same row on the right to check roles. Here, **−00:32** means the second pilot trails the leader by 32 seconds. Long names end in an ellipsis. A role symbol fills in for a missing portrait.

The [direction bar](ui-elements/overlay-direction-bar/overview.md) sits below the timer and role. The center dot points straight ahead. Both ends indicate pilots behind you. Larger markers mean closer pilots. A number inside a marker counts pilots in the same direction. The closest pilot determines its position, color and optional distance. Stale contacts disappear. Only the host decides captures.

## Edit the HUD

1. Open the gear menu. **Show HUD** and **Hide HUD** control the whole display for this session. Choose the target monitor under **Settings → Interface → Overlay display**. On the same page, **Reduce animations** keeps the start signals and shows a still victory trophy.
2. Choose **Edit HUD** from the gear menu or **Settings → Interface**. The detached **HUD Editor** shows a layout preview with fictional pilots on the target display. It can temporarily reveal a hidden HUD.
3. Pick a scene and select an element in the list. Drag the element on the display or use the arrow keys to move it. Hold **Alt** while moving to suspend snapping. Adjust visibility, scale, opacity and available content options in the editor.
4. **Apply** saves and keeps the editor open. **Done** saves and closes. **Cancel** or closing the editor discards changes made since the last successful save. A failed save leaves the draft open.

| Scene | What to adjust |
| --- | --- |
| **Game** | In **Leaderboard**, change **Gap reference** to compare each pilot with the previous row. In **Personal timer**, choose the total, the current attempt or both for Classic. Use **Local role → Icon only** or **Players → Avatars only** to save space. |
| **Result** | Move the **Final result** panel or enable **Show best attempt**. |
| **Transitions** | Move or resize the **Start countdown**. |

To see distances in meters, select **Game → Direction indicator**, enable **Show distance** under **Content** and choose **Apply**. New layouts hide distances by default. A saved preference carries over. When labels would overlap, the nearer one takes priority.

On a small display, the app can reduce the effective scale to fit without overwriting your choices. Moving an element saves a custom position when you apply the draft.

To recover a missing element, select it in its scene, enable **Visible** and choose **Apply**. If it is misplaced, use **Reset element**. **Reset this scene** affects the selected scene. **Reset the complete HUD** requires confirmation. Check the draft before saving. After closing the editor, confirm that the master HUD is visible.

## Review the result

Find **(You)** beside your name. Each row shows the final rank, rematch readiness and total escape time. A tie for first place produces a draw. The victory animation stays above the standings, so you can use the controls immediately.

| Two pilots | Three pilots |
| --- | --- |
| ![Victory with the local pilot first](assets/screenshots/result-victory.png) | ![Defeat with the local pilot second](assets/screenshots/result-defeat.png) |

**Rematch** toggles your readiness for another round on the retained connection. **Ready for rematch** means your choice was recorded locally. A new start still requires fresh readiness and telemetry from the group. An Infection intermission advances the series and is separate from a final result.

**Back to lobby** dismisses your result locally. An untouched result can close after the host's automatic return delay, which defaults to 10 seconds and ranges from 5 to 30 seconds. **Match details** is disabled. For available run reports, see [Diagnostics & privacy](../PRIVACY.md#export-and-removal). Use **Settings → Audio** to preview role and result cues and adjust volumes.

## Manage telemetry

Open **Telemetry** from the gear menu or **Settings → Telemetry → Open telemetry management**. Reading the status is separate from approving changes. The module reads local game state. Installation changes game files and requires the player's consent, a verified package and a closed game.

The portable package excludes the UE4SS archive. After you approve a fresh installation or full repair, the app reuses a verified local copy or downloads **UE4SS 3.0.1** from GitHub (about 5.3 MiB). It checks the [exact size and SHA-256](decisions/0071-separate-ue4ss-download.md) before changing game files. Viewing status, updating only the telemetry module and uninstalling do not require that download.

| Status or action | What to do |
| --- | --- |
| **Telemetry required** | Review the request. Choose **Allow and install** only for an authorized private solo test on the audited build. |
| **Telemetry ready** | The local package passed the compatibility check. A live flight still requires an advancing position stream. |
| **Update available** or **Repair required** | Close Uncrashed completely. Use **Update** or **Repair / reinstall** as offered. Review **Allow and repair** before confirming a full reinstall. Stop if ownership or integrity cannot be verified. |
| **Game update detected** | Wait for a compatibility review. Do not bypass the fingerprint check. |
| **Uninstall** | With Uncrashed closed, review the prompt and remove only the manifest-owned integration. Leave unrelated mods and unverifiable files alone. |

If a step fails, keep the short error code and follow [Support](../SUPPORT.md). For implementation details see the [component catalog](ui-elements/README.md), [design system](ui-design-system.md) and [telemetry protocol](telemetry-protocol.md).
