# Create invitation controls — overview

## Purpose

This row gives the host an invitation to share and a way to replace the current invitation when a new one is needed.

## What the user sees

If a Windows networking prerequisite is missing, [Visual C++ for rooms](../network-runtime/overview.md) appears before a new room is requested.

- the `Invite code` label;
- a dark invitation field containing a Refresh icon on the left and the current invitation text;
- a neutral `Copy` button on the right;
- when no usable invitation exists, a dash can appear instead of a code;
- after a successful copy, the word `Copy` is temporarily replaced by a check mark while the button stays neutral gray.

## Behavior

Refresh explicitly replaces or renews the current room/invitation. Copy places the complete invitation in the Windows clipboard. A visually shortened invitation remains fully copied; the field can trim long text only for display.

In multi-player sessions, invitations can represent individual vacant slots. A consumed slot is not copied again.

## Meaning and safety

An invitation is secret connection material. It is shown so the user can share it intentionally, but it must not be written to diagnostic logs or screenshots used as public evidence. Seeing a code does not prove that another participant connected.
