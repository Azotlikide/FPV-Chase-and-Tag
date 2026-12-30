# ADR 0071 — Retrieve UE4SS separately after consent

## Status

Accepted for implementation. The integration scope is still an approved solo test.

## Context

The companion needs the pinned UE4SS loader for read-only telemetry. A license
for the top-level project alone does not establish redistribution rights for
every nested component of its binary release. Our review could not establish
the full provenance of the private Unreal dependency. See the
[third-party notices](../../THIRD_PARTY_NOTICES.md) for the recorded scope.

## Decision

Exclude the upstream binary archive from the desktop ZIP and the separate
private test package. Keep the reviewed installation scripts, Lua module and
license information. The launcher update mechanism never fetches the loader.

Only an explicitly approved first installation or full repair can retrieve
the loader. Check the supported game build, game process and locally supplied
payloads first. Reuse a verified staged copy when available. Fetch the exact
[upstream release](https://github.com/UE4SS-RE/RE-UE4SS/releases/tag/v3.0.1)
over HTTPS without cookies, credentials or automatic redirection. Permit at
most one HTTPS redirect to a GitHub asset host. Limit connection setup to
15 seconds and the operation to 90 seconds. Reject encoded responses and
unexpected status, length or digest.

| File | Bytes | SHA-256 |
| --- | ---: | --- |
| `UE4SS_v3.0.1.zip` | 5,523,402 | `4B47D4BCEDDD2F561A4E395BFA00924CCFC945AF576A2D0C613E6537846C57EC` |

Write a unique temporary file in the staging directory and promote it only
after verification. Recheck the staged inputs and game state before changing
game files. On failure preserve existing content, attempt to remove the
partial file and report a stable error without request URLs or local paths.
Local Lua updates, status checks and removal work without fetching UE4SS.

## Consequences

GitHub can observe a download request from the user's network. If the release
is unavailable and the cache is missing or invalid, setup stops. A change to
the archive, upstream hosts or integration scope requires a new review.

The desktop tests use a controlled HTTP handler, temporary staging trees
and an optional locally pinned fixture. Package tests check the exclusion
independently. These checks cover neither live GitHub availability nor a
session in Uncrashed.
