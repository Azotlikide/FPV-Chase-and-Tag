# ADR 0023 — Explicit CodeQL availability gate

- Status: accepted
- Date: 27 October 2026

## Context

The first CodeQL run in the earlier private repository built the project, then failed to upload results with `Resource not accessible by integration` and `Code scanning is not enabled for this repository`. That repository lacked GitHub Advanced Security (GHAS). The separate public repository runs all three analyses.

Ignoring the upload error would have misreported that private run. The workflow keeps its explicit fallback for private checkouts.

## Decision

The analysis job runs when `github.event.repository.visibility` is `public`. For a private repository that actually has GHAS, a repository administrator may create the repository variable `CODEQL_PRIVATE_GHAS_ENABLED` with the exact value `true`. This variable is an explicit availability declaration; it does not enable, purchase, or configure GitHub Advanced Security.

When the repository is private and the variable is not `true`, a separate job named `SKIP - CodeQL unavailable without GHAS` runs. It writes a GitHub notice and summary explaining that analysis did not start and that the workflow is not CodeQL validation. The analysis job is conditionally skipped without concealing an error. If the variable is set to `true` while GHAS is not actually available, analysis starts and fails normally, keeping the configuration error visible.

The `github/codeql-action/init` and `github/codeql-action/analyze` actions must remain pinned to the same full commit SHA. `tests/CodeQlPolicy.Tests.ps1` verifies the complementary conditions, explicit skip evidence, absence of `continue-on-error`, SHA parity, and this documentation.

## Consequences

- On an eligible trigger, a public repository runs C#, JavaScript/TypeScript and GitHub Actions analysis. A public release requires all three analyses from the latest `main` push run for the exact tagged commit. Manual and scheduled runs remain useful for investigation.
- A private repository without GHAS reports an explicit skip instead of repeating an integration error or implying a successful analysis.
- A private repository with GHAS requires explicit configuration by an administrator after the service is actually enabled.
- A green workflow containing only the `SKIP` job cannot be cited as CodeQL evidence.
- The first real validation of the new public or GHAS path must be recorded in `docs/test-results.md` after observing the GitHub runner.

## Scheduling and eligibility

The [workflow](../../.github/workflows/codeql.yml) checks eligibility on pushes and pull requests targeting the configured branches, on Mondays at 04:23 UTC and on manual runs. [GitHub Actions usage](https://docs.github.com/en/billing/concepts/product-billing/github-actions) resets each billing cycle. That allowance does not enable [private code scanning](https://docs.github.com/en/code-security/reference/code-scanning/troubleshoot-analysis-errors/private-repository-enablement). For a private repository, GitHub requires an eligible organization plan with GitHub Code Security enabled. A private personal repository cannot qualify through a variable or a fresh allowance.

## Public release evidence

The [release workflow](../../.github/workflows/release-draft.yml) reads the CodeQL run and its latest jobs with read-only Actions access. The [validator](../../tools/assert-release-codeql.ps1) checks the event, branch, commit and run identity. Each language needs one completed, successful job with successful initialization and analysis. The C# job also needs a successful build. Missing evidence, incomplete results and skipped analyses block publication. The private availability explanation can remain skipped when the real analyses run.

These checks confirm execution. Maintainers must still inspect the findings for the candidate and address open issues before distribution.
