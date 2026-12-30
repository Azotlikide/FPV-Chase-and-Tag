# Relative direction bar — overview

## Purpose

The direction bar is a compass-like strip that shows where other participants are relative to the local drone's forward direction. Straight ahead is centered, the sides show left and right bearings and both ends point behind you.

Each PC owns an independent telemetry session. The bar combines fresh
host-normalized samples without requiring those process-local session epochs
to match; continuity remains validated separately for every participant.

Up to seven participants contribute markers. A center dot stays visible when a marker passes straight ahead. The wing and target identify roles. Nearby markers are larger. New layouts hide distance labels. Enable **Show distance** under **Game → Direction indicator** in the HUD Editor. The bar disappears when all contacts become stale.

A number inside a marker counts nearby bearings that would overlap. The nearest pilot supplies the position, role color and distance. Crowded labels yield to nearer ones.

The display is a local presentation derived from bounded telemetry. It must not transmit trajectories or scores through signaling.
