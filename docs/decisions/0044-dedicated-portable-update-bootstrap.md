# ADR 0044: dedicated portable-update bootstrap

## Status

Accepted on 5 November 2026.

## Context

The portable update introduced before `0.7.10` copied the running WPF
application executable into the download directory and used that copy as the
replacement helper. A real `0.7.1` installation downloaded and verified the
published `0.7.9` archive, then closed after the copied helper was started.
Windows recorded two `.NET Runtime` crashes caused by a missing native WPF
library before the archive was applied. The original installation remained at
`0.7.1`.

Starting one copied application executable was therefore not a valid portable
bootstrap. The application interpreted a created process as sufficient proof
that the helper was usable, so it could close before the helper reached a safe
update boundary. A corrected archive could not repair an already installed
copy of this bootstrap because the old helper failed before reading that
archive.

## Decision

- The portable package contains a dedicated `FPVChaseAndTag.Updater.exe`.
  It is a self-contained, single-file, Windows x64 console executable and has
  no WPF dependency.
- The main application resolves that executable only as a manifest-owned
  package file, copies it atomically into the update directory, and verifies
  that the copy has the same SHA-256 digest.
- The helper validates bounded arguments and writes an initial bounded,
  path-free result record before emitting one exact readiness line. The main
  application stays open unless that line arrives before the deadline and the
  helper remains alive.
- Only after readiness may the application close. The helper waits for the
  parent process, delegates archive validation, staging, replacement and
  rollback to the existing portable installer, then attempts to relaunch the
  appropriate application.
- The result record contains only a schema version, bounded state and reason
  codes, target version, timestamp, and relaunch outcome. The application
  consumes it once on a later startup and never exposes archive, installation,
  or personal paths.
- Each critical directory move retries only transient I/O and access-denied
  failures for a fixed number of attempts with bounded backoff. This applies to
  moving the installed package aside, activating the staged package, and
  restoring the backup. Other exception types fail immediately.
- A release must execute an external-process regression with only the exact
  helper executable produced for the package in its helper directory. The
  regression covers readiness, parent waiting, replacement, relaunch,
  preservation, a real exclusive handle spanning an initial replacement
  attempt, hostile archive rejection, rollback, and failure relaunch. It remains
  permanently labelled `SIMULATION / DEMO` and is excluded from the product
  package.
- Installed versions `0.7.1` through `0.7.9` require one manual bridge install
  to the first corrected release. Documentation must not imply that their
  broken bootstrap can update itself.

## Consequences

- The WPF runtime layout of the application no longer determines whether the
  replacement helper can start from the download directory.
- A process identifier alone is no longer treated as readiness, and an early
  helper failure leaves the current application open.
- A failure after the application closes has a bounded recovery and reporting
  path, while rollback remains owned by the manifest-driven installer.
- Short-lived Windows file handles no longer make an otherwise valid portable
  update fail on its first directory-move attempt, while persistent locks still
  fail within a deterministic bounded interval.
- The helper adds one executable to the portable package and its manifest.
- Passing the isolated process regression does not establish a successful
  GitHub download or a physical update on an end-user PC. Those claims still
  require separately recorded observation.
