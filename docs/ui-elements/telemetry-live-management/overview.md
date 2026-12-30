# Telemetry management and live data — overview

## Purpose

Once the telemetry component is installed, this view reports its local health and shows the latest accepted read-only telemetry sample. It also offers explicit Update, Repair, and Uninstall actions.

## What is displayed

Three summary cards show game detection, stream state, and map. The live-data card shows X/Y/Z position, speed, sequence, orientation, pilot label, and the automatically detected drone profile. A final card lists up to seven other detected drone actors using privacy-safe technical labels.

Unknown, stale, or unavailable values appear as an em dash rather than fabricated zeroes. Long map, pilot, drone, orientation, or actor text is shortened and the content area scrolls vertically.

## Actions

- **Update** applies a newer audited telemetry component where available.
- **Repair** restores the managed manifest installation.
- **Uninstall** removes only managed files.
- The drone profile is passive: a fresh selected identity from the Uncrashed
  menu or a loaded map reuses or automatically refreshes its bounded local
  thumbnail without a manual action.

The display does not prove multiplayer compatibility and must not be used in public sessions.
