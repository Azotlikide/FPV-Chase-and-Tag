# 0034 — Isolated test assemblies and private lab boundary

## Status

Accepted on 3 November 2026.

## Context

The primary application must not ship or expose simulation, demo, preview, network-test or private validation entry points. At the same time, deterministic tests must remain reviewable with the product source, while real-machine operator tooling, raw captures and environment-specific fixtures may need tighter access controls.

## Decision

- Production assemblies do not compile simulation providers, loopback harnesses, network-test protocols, UI preview renderers or layout inspectors.
- Deterministic unit, contract and safety tests remain in this repository. Keeping them reviewable is part of the product's security and release evidence.
- Test-only code compiles into assemblies whose names end in `.Testing` or `.UiPreview`. The primary application and primary package never reference those assemblies.
- Keep machine-specific tools, private fixtures and raw captures outside the public repository. A clean public checkout contains all source required to build and test the application.
- Run private checks separately against an immutable product commit or package. Record the exact revision and the observations that can be shared. The public workflows never synchronize private files or use credentials for another repository.
- Raw evidence remains privacy-bounded and must not contain invitation secrets, full public IP addresses, Steam identifiers, user names or personal paths.

## Consequences

- The portable application contains only product functionality.
- Public contributors can still inspect and run deterministic safety tests.
- Private real-machine evidence can be access-controlled without making the product build depend on unavailable source.
- Package tests must scan the final executable for forbidden test types, namespaces and command-line markers.
