# 0066. Match WPF layout and bitmap DPI for the Settings notification

Status: Accepted

## Context

The private runner report from 2 December 2026
records a 150% Settings notification with only 243 exact accent pixels.
A WPF window inherits its layout DPI from its presentation source. With layout
rounding enabled, the 13 DIP dot fits 13 pixels at 96 DPI or 20 pixels at
144 DPI. Drawing the former layout into a 144 DPI bitmap scales its existing
edges and changes the solid interior and the gear's optical alignment.

## Decision

For the 150% design reference, arrange the real main window content under a
temporary WPF root at 144 DPI before rendering. Preserve the data context,
pixel snapping and layout rounding. Use the same arranged tree for the full
view, the padded crop and the gear states at this density. Check the effective
DPI on the button and measure the six section gaps in physical pixels.

Restore the original DPI, transform and viewport in a `finally` block. The live
window still owns the Settings popup. Check its open and closed states
separately, as the popup has its own presentation source.

## Consequences

The product retains its 46 DIP button, 12 DIP corner radius, 13 DIP badge
and existing optical offset. The 150% checks still require at least 260 exact
accent pixels and a solid extent of at least 19 pixels on each axis. They
also verify the corner arc, overflow at both edges and the visible gear
center. A regression fixture preserves the original 243-pixel failure.

These checks exercise the WPF layout and rasterizer. Physical monitor moves,
pointer routing and hosted runner results require separate evidence.
