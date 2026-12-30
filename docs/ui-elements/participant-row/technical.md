# Participant row — technical specification

## Sources

- [`ParticipantListView.xaml`](../../../src/FPVChaseAndTag.App/Views/ParticipantListView.xaml)
- [`ParticipantListView.xaml.cs`](../../../src/FPVChaseAndTag.App/Views/ParticipantListView.xaml.cs)
- [`ParticipantViewModel.cs`](../../../src/FPVChaseAndTag.App/ViewModels/ParticipantViewModel.cs)
- [`DroneProfileUpdatePolicy.cs`](../../../src/FPVChaseAndTag.Integration/DroneProfileUpdatePolicy.cs)
- [Latency indicator](../latency-indicator/technical.md)
- [Shared technical foundation](../shared/technical-foundation.md)

## Row geometry

Each item is 64 DIP high: a 1-DIP separator row followed by 63 DIP of content. Horizontal content margins are 28 DIP. The column grid is fixed as follows:

| Column | Width | Content |
|---:|---:|---|
| 0 | 56 DIP | Avatar/host mark |
| 1 | 170 DIP | Name and local marker |
| 2 | Remainder | Drone identity |
| 3 | 92 DIP | Readiness or role |
| 4 | 44 DIP | Latency indicator |

The separator is hidden for item index 0 and visible for later items. Every variable string trims rather than changing the column contract.

## Avatar and host mark

- Outer avatar slot: 44 × 44 DIP; rendered avatar: 36 × 36 DIP.
- Image uses `UniformToFill`, centered crop, with an approximately 1.08 image scale.
- No safe image: Fluent person glyph `E77B`, 16 DIP, in a 17-DIP viewbox.
- Ordinary border: 1.5 DIP; host border: 2.5 DIP in the accent treatment.
- Host crown: vector artwork in an 18 × 12 DIP viewbox, visually raised by a -3-DIP top margin.
- Normalized avatar payload: 48 × 48 pixels, maximum 4 KiB after accepted encoding/policy processing.

## Name and local identity

The name is 16-DIP semibold with a maximum visible name width of 135 DIP and `CharacterEllipsis`. `(You)` is a separate 15-DIP italic faint label after a 6-DIP gap, so it is not supplied by the remote display name. Display names are bounded to 64 characters and reject control characters before presentation.

## Drone identity

The thumbnail cell is 44 DIP wide and contains a keyboard-focusable 36 × 36 DIP rounded button with 1-DIP border and 2-DIP image inset. Missing/invalid artwork uses the product fallback and disables preview activation. Accepted wire thumbnails are normalized to at most 128 × 128 pixels and 11 KiB. A local capture may additionally retain a separately validated preview up to 256 × 256; this preview is never sent to peers. The following drone label is 16-DIP semibold and ellipsized; the wire/display-name boundary is 64 UTF-8 bytes.

## Status and role

The status text receives 88 of the 92 DIP status allocation and uses 15-DIP semibold typography. In the lobby it communicates readiness; `Ready` uses `SuccessBrush`. During a match, the role label replaces readiness: Evader uses `AccentBrush`, Hunter uses `DangerBrush`. State wording remains present so color is supplementary.

## Interaction and accessibility

Rows are informational and are not selectable commands. The available drone
thumbnail is the sole row action: pointer click or keyboard activation opens
one owned non-modal preview, and Escape or its standard close button closes it.
The open preview follows that participant's current identity and image; it
closes when the profile is cleared so a remote session image is not retained.
Automation text names that action using the safe drone display name. Other
pointer input passes to the scroll surface, and row automation must not expose
identifiers.

## Invalid and extreme content

- Missing avatar/drone: local fallback.
- Decode failure or oversized image: reject payload and keep fallback.
- Empty/bounded name: safe localized/default identity chosen by view-model policy.
- Long name/drone: trim in place; never wrap.
- Host plus local: both crown and `(You)` may coexist.
- Role transition: update status text/color without reordering the row.

## Verification checklist

- Measure every column and the 64-DIP row at supported scales.
- Compare first-row/no-separator and later-row/separator pixels.
- Exercise host, local, host+local, guest, ready/not-ready, Evader, and Hunter.
- Stress 64-character names, wide glyphs, emoji, missing images, and rejected images.
- Confirm the 36-DIP avatar and drone artwork remain centered and uncropped by the row.
- Activate the drone thumbnail with pointer and keyboard, verify the enlarged
  image and label, reuse the same window for another participant, then close it
  with Escape and the caption button.
- Confirm role changes never move identity columns.
- Confirm automation output contains no Steam ID, IP address, or invitation data.
