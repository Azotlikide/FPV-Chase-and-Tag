# ADR 0069 — Version-only titles and verified release notes

## Status

Accepted for implementation. Hosted execution and publication require separate evidence.

## Context

The previous publisher appended descriptive text to the tag. It also tried to
run a repository script in a fresh job with no checkout. The public validation
summary is tracked, while the detailed maintainer log is local.

## Decision

- Publish only an existing stable `vMAJOR.MINOR.PATCH` tag matching
  `build/Version.props`. Numeric components use the launcher's 0–999 range
  without leading zeroes. Derive the expected Windows file version by
  appending `.0` to the declared application version. The policy test
  checks this relationship without pinning a release number. Both the
  portable release and the unpublished signed installer draft use the
  complete tag as their only title.
- Replace the descriptive title input with a required 8–96 character
  single-line summary. It opens the Markdown body. Preserve the versioned
  launcher markers and the exact changelog change and validation bullets.
  Keep the unsigned ZIP warning, tag-specific evidence, download links,
  digest and private bridge guidance outside those markers.
- Require a reviewed commit on `main` and successful CI, source quality and
  hosted Windows UI push runs for that commit. Public releases additionally
  require [all three CodeQL analyses](0023-explicit-codeql-availability-gate.md#public-release-evidence)
  from the exact commit's push to `main`. Keep the approval variables,
  protected environment, license checks, signing restrictions and private
  repository version limit. Reject a dirty tagged checkout before building
  and recheck the source before archiving. CI's disposable tag points at the
  clean checkout and grants no exemption.
- Generate the notes in the read-only build job from the approved SHA after
  preparing the release payload. Compare the exact versioned ZIP digest with
  `SHA256SUMS.txt`. Upload the notes separately and pass their SHA-256 as a
  job output. The notes stay out of the product ZIP and public asset list.
- Require the separate provenance attestation for public repositories.
  Private repositories retain the explicitly documented skip. Only the
  publisher receives contents write access. It verifies the artifact set,
  checksums, notes digest and tag target, then passes the body as data to
  GitHub CLI with an explicit repository, existing tag and exact title.

## Consequences

Dispatch callers must replace `title` with `summary`. Local generation uses
`tools/create-release-notes.ps1 -Tag <tag> -Summary <text> -OutputPath <file>`.
The ZIP and checksum file come from `dist` unless `-AssetDirectory` selects
another prepared payload. The workflow supplies the exact reviewed
`-VcpkgCommit` from the native build alongside the tagged source and recipe
links. Local callers should pass the revision that produced their binaries.
Use `-IncludePrivateBridge` for a private repository
and `-SignedInstallerDraft` only for the signed draft.

An artifact digest detects substitution in transit. A compromised build or
publisher still requires independent investigation. The unsigned ZIP has no
independent code-signing identity. A matching digest, a tag or a successful
workflow alone cannot establish application behavior on a user's PC.

The [toolchain policy](../toolchain-policy.md) records the maintenance
schedule and privilege boundaries. Implementation references include the
[GitHub CLI release options](https://cli.github.com/manual/gh_release_create)
and [GitHub's artifact handoff guide](https://docs.github.com/en/actions/tutorials/store-and-share-data).
