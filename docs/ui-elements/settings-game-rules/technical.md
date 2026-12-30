# Game rules settings page — technical specification

## Sources

- [`SettingsWindow.xaml`](../../../src/FPVChaseAndTag.App/SettingsWindow.xaml)
- [`MainViewModel.GroupSession.cs`](../../../src/FPVChaseAndTag.App/ViewModels/MainViewModel.GroupSession.cs)
- [`MainViewModel.cs`](../../../src/FPVChaseAndTag.App/ViewModels/MainViewModel.cs)
- [`LocalSettings.cs`](../../../src/FPVChaseAndTag.App/Services/LocalSettings.cs)
- [Shared technical foundation](../shared/technical-foundation.md)

## Layout

Rules are grouped in raised cards with wrapping descriptions. Labels and inputs use a two-column layout where applicable; ComboBoxes follow the shared 46-DIP minimum height. The time-in-role and score-gap Easy Hunter modes each have a separate card and independent toggle. Disabled rules remain legible at shared 0.40 control opacity and retain their labels/units.

## Values and normalization

| Rule | Default | Minimum | Maximum | Accepted set/notes |
|---|---:|---:|---:|---|
| Game mode | Classic | — | — | Exactly `Classic` or `Infection`; unknown values normalize to Classic |
| Maximum players | 2 | 2 | 8 | Integer choices 2,3,4,5,6,7,8 |
| Time-in-role enabled | False | — | — | Boolean |
| Time-in-role maximum radius | 4 m | 0.1 m | 25 m | Finite number; also raised to at least applicable participant radii |
| Time-in-role ramp duration | 30 s | 1 s | 3,600 s | Integer seconds |
| Score-gap enabled | False | — | — | Boolean, independent from time in role |
| Score-gap maximum radius | 4 m | 0.1 m | 25 m | Finite number; default 4 m |
| Full-assist score gap | 120 s | 1 s | 3,600 s | Linear from zero bonus to maximum |
| Participant radius overrides | None | 0.1 m | 25 m | At most 8 values; non-finite replaced safely |

Numeric parsing is culture-aware at the UI boundary and invariant/typed after binding. Lost focus commits the text fields. Invalid/non-finite input must restore or normalize to the last safe/default value rather than propagate `NaN` or infinity.

## Authority and enablement

`CanEditMaximumPlayers` and `SettingsEditable` reflect Create mode, host authority, room lifecycle, active-match lock, and busy transitions. Disabling a control is user guidance only; host/session validation rejects unauthorized network changes. Signaling transports configuration, never trajectories or scores.

Changing maximum capacity must remain compatible with current occupancy; the application must not silently evict participants to satisfy a smaller value. Mode/rule changes are synchronized through authoritative session state and cannot be accepted from a stale generation.

## Easy Hunter semantics

Assistance changes only the companion rules engine's effective capture radius. Time in role uses Hunter tenure. Score gap uses host-authoritative `target.TotalActiveEscape - hunter.TotalActiveEscape`, gives no bonus at equality or when the hunter leads, and increases linearly to the configured maximum. Both enabled results and the target-specific base radius are combined with `max`, never addition. If a participant-specific/base radius exceeds a requested ceiling, the safe effective maximum is raised rather than shrinking an existing valid radius.

## Persistence and privacy

Preferences are normalized into `settings.json` under the shared 64-KiB/depth-16 contract. They contain no invitation secret or participant identity. Invalid files use defaults/quarantine behavior.

## Verification checklist

- Exercise Classic/Infection, both Easy Hunter modes independently and together, and capacities 2–8.
- Test maximum-radius values 0.1, 25, below/above bounds, non-finite, and below participant radius.
- Test both duration fields at 1 and 3,600 seconds, below/above, empty, fractional, and malformed text.
- Test score gaps at 0, 60 and 120 seconds, hunter ahead/tied/behind, player radii and non-additive combination.
- Verify all host/guest, Create/Join, unlocked/locked, inactive/active combinations.
- Verify no control or rule path modifies the game or drone physics.
- Verify persistence, migration, and read-only-profile behavior.

Synthetic rule changes do not validate a real multiplayer session.
