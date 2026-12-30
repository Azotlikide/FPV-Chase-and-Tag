# ADR 0037: persistence boundary and WPF exception funnel

## Status

Accepted.

## Decision

All reusable local file mechanics live in the dependency-free
`FPVChaseAndTag.Persistence` project. The WPF application retains domain and UI
normalization, but delegates disk operations for settings, overlay layouts and
run-report archives to three primitives:

- `BoundedJsonFile` performs bounded regular-file reads, JSON depth/root checks
  and optional corruption quarantine;
- `AtomicFile` writes through random same-directory `CreateNew` files and
  atomically publishes completed data;
- `SafeArchiveStore` bounds archive entries, rejects reparse points and verifies
  the final opened handle path before reading or writing.

The persistence project has no reference to WPF or another product assembly.
Application services are thin domain adapters and no longer perform direct
filesystem I/O for these document types.

Unhandled UI work also has one application boundary. `AppExceptionBoundary`
subscribes to dispatcher, unobserved-task and AppDomain failure sources. WPF
event handlers return `void` immediately and dispatch their asynchronous work
through its guarded `RunAsync` method; command failures report through the same
boundary. Reports contain only a stable category and origin. Exception messages,
stack traces, paths, addresses and account data are never displayed or logged.
Expected cancellation remains silent.
