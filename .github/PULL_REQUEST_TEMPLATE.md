## What changes and why

<!-- Describe the outcome for players or contributors. Link an issue if relevant. -->

## How to verify

<!-- List exact commands, observed results, skipped checks and remaining risks. For UI changes include redacted before/after images with states and display scales. -->

- [ ] Behavior changes have deterministic regression tests.
- [ ] I recorded the test commands and any exclusions, including why I skipped the full aggregate if applicable.
- [ ] I updated the affected documentation and changelog where applicable.
- [ ] Physical, multiplayer, Internet, relay, installer and update claims have recorded evidence. Maintainers can cross-check the public summary in `docs/validation.md` against the private `docs/test-results.md` log.

## Safety and compatibility

<!-- Describe privacy, compatibility, migration and rollback effects. Mark unrelated checks as N/A. Keep security reports private. -->

- [ ] The diff and attachments exclude invitations, credentials, private endpoints, account details, IP addresses, names, personal paths, trajectories and raw diagnostics.
- [ ] New inputs are bounded and validated. The host remains authoritative and signaling carries no scores or trajectories.
- [ ] Game integration preserves consent, solo-only testing and manifest ownership of files.
- [ ] Synthetic tests stay isolated, labeled `SIMULATION / DEMO` and outside the primary release.
- [ ] Third-party additions include documented provenance, terms, redistribution rights and notices.
