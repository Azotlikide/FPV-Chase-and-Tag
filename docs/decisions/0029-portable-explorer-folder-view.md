# ADR 0029 — Portable Explorer folder view

Date: 2 November 2026

Status: accepted

## Context

Windows File Explorer can apply the Downloads folder's date grouping to a newly extracted portable archive. ZIP does not carry a complete per-folder Explorer view: grouping and sort choices are normally retained in the current user's Shell view state, and `desktop.ini` can select a folder template but cannot portably impose an arbitrary sort column.

Changing the user's global Explorer preferences or registry would exceed the package's scope. Leaving the application files loose at the archive root also prevents the archive from restoring the folder attribute that makes Explorer process `desktop.ini`.

## Decision

- The public portable ZIP contains exactly one top-level folder named `FPV Chase & Tag`.
- The ZIP writes that directory entry first and records the Windows System attribute on it.
- The folder contains a UTF-16 `desktop.ini`, recorded as Hidden and System, whose `ViewState` selects `FolderType=Generic`. Its documented `ConfirmFileOp=0` setting avoids treating ordinary package removal as deletion of a protected system folder.
- On the validated default Windows profile, the Generic template opens ungrouped and sorted by name. The package does not alter user-wide Explorer settings to force type sorting; a template or per-folder view already saved by the user may take precedence.
- The package manifest includes `desktop.ini`. The installer validates and unwraps the single archive folder before compiling its normal per-user payload.
- Archive paths remain bounded, relative and manifest-verified. The folder metadata has no executable behavior.

## Consequences

- A newly extracted package opens without the Downloads-style date groups on the validated default Windows Explorer profile and is sorted by name.
- Users retain control of their own folder view and may select type sorting manually.
- Portable extraction adds one deliberate folder level, preventing application files from spilling into the chosen extraction destination.
- Package and installer tests verify the wrapper, metadata, hidden manifest entry and bounded extraction layout. This decision is not evidence of installer, update, game or multiplayer validation.
