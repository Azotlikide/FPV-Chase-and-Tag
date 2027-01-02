# ADR 0072 — Portable Windows components and local agreement

## Decision

Keep one self-contained Windows x64 ZIP, including the WPF runtime and updater. The owner granted the [additional GPLv3 permission](../../COPYRIGHT.md#additional-permission-for-the-windows-build) on 2 January 2027 for the original project code in this combination. The upstream component licenses remain separate.

The [first-launch dialog](../ui-elements/windows-components/technical.md) runs only in self-contained builds, before the main window and role audio. It presents the exact normalized text embedded in the executable. The tagged sources, generated release notes, start guide and ZIP provide a way to read the terms separately. Direct downloads and in-app replacements use the same executable. The updater is included under the same terms. Refresh the text whenever obligations change.

## Consequences

No machine-wide runtime installation is required. There is no central receipt database. Local consent is a user preference, not evidence of acceptance by an identified person or approval to distribute. The [distribution decision](../legal/windows-distribution.md) remains independent of these safeguards.
