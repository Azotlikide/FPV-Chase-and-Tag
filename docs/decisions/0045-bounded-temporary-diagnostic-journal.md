# 0045 — Bounded temporary diagnostic journals

Date: 7 November 2026

Status: accepted for deterministic implementation; physical performance remains unmeasured

## Context

Detailed private-match diagnostics used one in-memory ring with a maximum of
131,072 entries. Two user-supplied exports from 6 November 2026 both reached
that exact limit. The host export reported 242,491 dropped entries and the
client export reported 62,168. Their uncompressed JSON documents occupied
about 42.7 MB and 45.6 MB even after the older entries had already been lost.
Keeping a larger unbounded object graph would increase working-set pressure
without making an interrupted process recoverable.

The traces contain exact trajectories and are therefore sensitive. More detail
does not justify retaining invitation secrets, full public addresses, Steam
identifiers, user names or personal paths; the repository prohibition on those
values remains authoritative during private testing.

## Decision

- Detailed diagnostics remain an explicit opt-in.
- A connection writes each already-sanitized entry to an append-only temporary
  newline-delimited JSON journal while retaining only the latest 8,192 entries
  in memory for interactive status and priority evidence.
- Each trace records two identifier-free process snapshots, at trace creation
  and export: bounded OS/.NET/architecture labels, logical processor count,
  managed heap, process working/private memory, cumulative CPU time, thread
  count and the GC memory budget. It does not enumerate hardware names,
  accounts, network interfaces, addresses or personal paths.
- Sent and accepted authoritative state updates add redacted match-lifecycle
  evidence (phase, version, event kind, host/client actor slots and bounded
  timers). Display names, map identifiers, match identifiers, event identifiers
  and scores are not copied into the diagnostic entry.
- Journals use opaque process, trace and segment names. No local path is placed
  in the exported document. Reparse-point roots, ancestors and entries are
  rechecked before access. At the next launch, only abandoned trees whose full
  process/trace/segment shape is owned by the application are removed; live,
  reparse-point or unexpected-content trees are preserved.
- Each trace is capped at 192 MiB and split into 8 MiB segments. Individual
  serialized entries are capped at 16 KiB. Once the storage bound or an I/O
  failure is reached, gameplay continues and the trace reports the number of
  entries it could not journal.
- Priority events flush the managed file buffer immediately; routine events
  flush in batches of at most 64, bounding process-crash loss to the current
  batch plus a possible partial line. Closing a segment records its exact byte
  length, entry count, index range and SHA-256 in process memory.
- Closing a segment before export gives a stable point-in-time snapshot. Export
  holds a deletion lease, verifies the sealed length and SHA-256 through one
  non-writable file handle, re-parses every line as the bounded typed diagnostic
  record and serializes it again. A changed or missing segment is rejected as a
  whole and its expected entry count is included in `droppedEntries`.
- Cancellation is checked between segments and entries. A cancelled export
  removes its unpublished temporary output, while session rollover or shutdown
  defers journal deletion until the final export lease is released.
- Up to four completed connection traces can be exported together as one
  compressed JSON bundle. Before a new active trace is created, the oldest
  completed trace is removed only when necessary to keep the total exportable
  set at four. Normal shutdown deletes the process-owned journals, and the next
  launch safely removes structurally valid journals left by an interrupted
  prior process.
- A single journal-backed trace uses schema 4 and distinguishes the rolling
  memory window from the complete temporary stream. A multi-session document
  is a bundle envelope whose `sessions` array contains those self-describing
  trace documents.

## Consequences

The normal diagnostic path no longer loses history merely because the former
RAM ring wraps, and several consecutive connections can be handed off in one
file. Storage remains finite and exact-trajectory exports still require the
existing warning and explicit save action.

Synchronous buffered appends, periodic flushes and per-segment hashing add
serialization, cryptographic and local-disk work to detailed
diagnostic mode. This mode is intended for investigation rather than ordinary
play, and the default remains off. Deterministic tests cover retention beyond
the memory window, disk bounds, redaction, grouping and hostile journal input;
they do not establish live CPU, RAM, GPU or frame-time cost. That cost requires
the separate measured profiling protocol described in
`docs/rust-rebuild-feasibility.md`.
