# Copy and paste confirmation feedback — overview

## Purpose

Copy and Paste actions briefly acknowledge that the local clipboard operation completed. The feedback is deliberately restrained: the button keeps its ordinary gray surface, its label or clipboard icon becomes a check, then the original content returns.

## Where it appears

- The Create invitation row changes `Copy` to a check after copying.
- The Join invitation field changes its embedded clipboard icon to a check after pasting.

The check stays visible for about one second. There is no green fill, burst, ray, confetti, scale bounce, or success flash. A clipboard error leaves the normal icon/label in place and reports a safe message in the status line.

## Meaning

The check means only “the requested local clipboard transfer completed.” It never means that an invitation is valid, a peer joined, or a match is connected. Repeated operations restart the short display interval without stacking several animations.
