# ADR 0068 — Preserve file ownership during replacement and removal

## Status

Accepted for offline implementation and integration review. Physical release
and recovery checks remain separate.

## Context

Copying local additions before a directory move loses edits made during a
retry. Reading only the installed file list lets a changed managed file be
overwritten. A locked registry or manifest can also stop cleanup halfway if
rollback attempts to rewrite a file the operation never changed.

## Decision

- Verify the downloaded archive and extract from the same open stream.
  Preflight the installed manifest before the first move. Use a sibling
  staging directory and backup so that every rename stays on one volume.
  Keep the bounded retries in [ADR 0044](0044-dedicated-portable-update-bootstrap.md).
- After moving the original directory aside, check ownership again and
  verify every managed file. Copy local files and empty directories from the
  backup. Reject ambiguous Windows paths and conflicts with package entries.
  Verify the staged files before activation. If activation or verification
  fails, try to move the original back. Preserve the backup when restoration
  itself fails. Only relaunch a manifest-verified executable.
- During Steam discovery, ignore stale entries, mismatched application IDs
  and invalid library paths. Keep genuine ambiguity visible. Check the
  approved executable before preparing dependencies. External UE4SS staging
  follows [ADR 0071](0071-separate-ue4ss-download.md).
- Keep existing IPC ownership on module-only updates. A newly created
  protocol file belongs to the installer. On rollback restore only files
  already replaced. Read UTF-8 manifests explicitly in Windows PowerShell
  5.1. Check known locks and registry backup integrity before removal, then
  recheck data at the point of use. Archive a successful removal manifest.
- In disposable CI pass each installer argument separately. Verify both the
  settings sentinel and a foreign file beside the application. Permit only
  that exact foreign filename while checking for leftover payload.

## Consequences

A failed operation can require the user to release a lock and retry. Keep
the old folder or backup until personal files have been recovered. The
portable folder can be temporarily absent while its backup is verified.
An abrupt loss of power or a writer racing a later file operation can still
require manual recovery. The preflight checks do not provide a filesystem
transaction across arbitrary external programs.

Offline tests use disposable folders, synthetic applications, controlled
HTTP handlers and local fixtures. Alternate drive letters are parsed and
passed as strings. A second physical volume, live downloads and OS installer
behavior require separate runs. The Inno lifecycle is restricted to a
disposable Windows x64 CI runner with the pinned compiler, an exact ZIP and
matching installer, a temporary profile and the existing evidence gate.
Running the same installer twice exercises reinstallation. A real transition
between published versions needs its own record.
