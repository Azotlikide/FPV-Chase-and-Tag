# Create/Join mode selector — overview

## Purpose

This two-part selector chooses whether the user is creating a private session or joining one with an invitation.

## What the user sees

`Create` and `Join` share one rounded dark track. The selected half is filled blue and its label is white. The other half remains neutral.

## Behavior

Selecting a side replaces the invitation controls directly below it. The blue selection slides between halves when animations are enabled and changes immediately when reduced motion is enabled.

The application normally starts on Join. If remembering the last mode is enabled, the previous Create or Join choice is restored. Switching tabs keeps Create and Join invitation state separate so malformed Join input does not color the generated Create invitation.

## Meaning

Selecting Create or Join only chooses the workflow. It does not itself create a room, join a peer, or validate a real connection.
