# Join invitation controls — overview

## Purpose

The [Visual C++ check](../network-runtime/overview.md) can be cancelled without spending the invitation.

This row lets a participant paste or type an invitation received from a host, then request access to that private match. It occupies the invitation area of the main window only while **Join** mode is selected.

## What the user sees

From left to right, the row contains the `Invite code` label, a dark input field with an embedded clipboard button, and a `Join` button. The field contains the full invitation internally but shortens very long text visually with an ellipsis. The embedded clipboard icon pastes an invitation without requiring a context menu.

## States and meaning

- An empty field is neutral and the Join action is unavailable.
- A syntactically valid invitation keeps the neutral field and enables Join when no other operation blocks it.
- A non-empty malformed invitation gives the field the red error treatment. This says only that the local text cannot be accepted; it does not prove anything about a host or the Internet.
- While a join request is pending, the Join label is replaced by three animated dots and conflicting actions are disabled.
- A successful paste briefly replaces the clipboard icon with a check while the field keeps its normal gray background.
- Clipboard, parsing, connection, and timeout problems are reported through the shared connection/status line rather than by adding text inside the field.

## Content limits

The UI accepts ordinary short codes and bounded full invitation payloads. The input cannot grow the row: it remains one line and is visually trimmed. Leading or trailing whitespace is not silently accepted as part of a valid invitation. The application rejects oversized, malformed, stale, or otherwise incoherent data safely.

## Preview limitation

Preview codes are fictional. Seeing a valid-looking field or a pending animation in a deterministic screenshot does not demonstrate a real room, network connection, relay, or multiplayer session.
