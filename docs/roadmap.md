# FPV Chase & Tag roadmap

This is a working plan. Priorities depend on compatibility, player feedback and the evidence available for each build. There are no promised release dates.

## Available in source

- [Classic and Infection](tour.md#compare-modes), optional Easy Hunter assistance and host-controlled scoring.
- A [customizable HUD](ui.md#edit-the-hud), audio cues, results and rematch controls.
- Private invitations and direct peer connections. The telemetry module remains limited to approved solo tests.

## Before the first Windows release

- Complete the [Windows redistribution review](legal/component-provenance.md#microsoft-distribution-terms) for the exact binaries and provide matching source and notices.
- Confirm service availability, capacity and recovery for [room creation](signaling-service.md). Explain connection failures without asking pilots to disable protections.
- Verify the physical install, update and removal path, HUD visibility and sound on the candidate. A two-PC session and rematches need a separately authorized procedure before any claim of shared-lobby support.
- Publish one self-contained Windows x64 ZIP once the [release conditions](release-readiness.md#before-a-public-v1) are met. Keep the download and update checks accessible without a GitHub login.

## After initial feedback

Prioritize reproducible connection failures, HUD readability across displays and compatibility with new game builds. Evaluate larger groups only as evidence becomes available. See [known limits](validation.md#open-limitations-before-v1).

[Report a bug or suggest a feature](../SUPPORT.md#report-a-problem) · [Back to the overview](../README.md)
