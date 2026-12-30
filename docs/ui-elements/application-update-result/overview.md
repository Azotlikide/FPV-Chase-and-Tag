# Update result notification — overview

## Purpose

This compact notification reports only the outcome of a completed update attempt. It deliberately avoids the application logo, installed-version header, release notes, `What's new`, and technical detail blocks.

## Appearance and states

At left, a 64-pixel-style circular badge contains a large clean symbol. At right, a bold title and one short explanatory sentence identify the result. A Close button sits at the lower right, and the standard window Close control is at the absolute top-right.

- Green check: update completed successfully.
- Blue information mark: files were installed but automatic relaunch could not complete.
- Red cross: installation failed.

The window sizes itself to the longest wrapped text within strict limits, removing unused space while preserving equal 20-DIP outer margins. It contains no expandable details; technical reasons belong in bounded logs/diagnostics.
