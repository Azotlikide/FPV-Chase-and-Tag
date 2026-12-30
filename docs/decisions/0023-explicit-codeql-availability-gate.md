# ADR 0023 — Explicit CodeQL availability gate

- Status: accepted
- Date: 27 October 2026

## Context

The first CodeQL workflow run after the private repository was created built the project, then failed while uploading results with `Resource not accessible by integration` and `Code scanning is not enabled for this repository`. This does not identify a defect in the analyzed code: the code-scanning API is unavailable to this private repository without GitHub Advanced Security (GHAS).

Automatically retrying, ignoring the upload error, or marking the step `continue-on-error` would create a false green result. Removing CodeQL instead would prevent automatic activation when the repository becomes public.

## Decision

The analysis job runs when `github.event.repository.visibility` is `public`. For a private repository that actually has GHAS, the owner may create the repository variable `CODEQL_PRIVATE_GHAS_ENABLED` with the exact value `true`. This variable is an explicit availability declaration; it does not enable, purchase, or configure GitHub Advanced Security.

When the repository is private and the variable is not `true`, a separate job named `SKIP - CodeQL unavailable without GHAS` runs. It writes a GitHub notice and summary explaining that analysis did not start and that the workflow is not CodeQL validation. The analysis job is conditionally skipped without concealing an error. If the variable is set to `true` while GHAS is not actually available, analysis starts and fails normally, keeping the configuration error visible.

The `github/codeql-action/init` and `github/codeql-action/analyze` actions must remain pinned to the same full commit SHA. `tests/CodeQlPolicy.Tests.ps1` verifies the complementary conditions, explicit skip evidence, absence of `continue-on-error`, SHA parity, and this documentation.

## Consequences

- On an eligible trigger, a public repository runs C#, JavaScript/TypeScript and GitHub Actions analysis. After a visibility change, run the workflow manually on the reviewed commit and check all three analysis jobs and their results before releasing.
- A private repository without GHAS reports an explicit skip instead of repeating an integration error or implying a successful analysis.
- A private repository with GHAS requires a deliberate owner action after the service is actually enabled.
- A green workflow containing only the `SKIP` job cannot be cited as CodeQL evidence.
- The first real validation of the new public or GHAS path must be recorded in `docs/test-results.md` after observing the GitHub runner.

## Scheduling and eligibility

The [workflow](../../.github/workflows/codeql.yml) checks eligibility on pushes and pull requests targeting the configured branches, on Mondays at 04:23 UTC and on manual runs. [GitHub Actions usage](https://docs.github.com/en/billing/concepts/product-billing/github-actions) resets each billing cycle. That allowance does not enable [private code scanning](https://docs.github.com/en/code-security/reference/code-scanning/troubleshoot-analysis-errors/private-repository-enablement). For a private repository, GitHub requires an eligible organization plan with GitHub Code Security enabled. A private personal repository cannot qualify through a variable or a fresh allowance.
