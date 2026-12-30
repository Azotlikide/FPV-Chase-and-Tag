# Latency indicator — overview

## Purpose

The latency indicator gives a compact, host-relative estimate of network responsiveness for each participant. Three ascending signal bars show a quality band and a small number can show the measured round-trip time in milliseconds.

## How to read it

- Three green bars: excellent.
- Three yellow bars: good.
- Two orange bars: fair.
- One red bar: poor.
- One darker red bar: critical.
- Dim bars/no number: unknown or not yet measured.

The value describes latency relative to the authoritative host, not a direct comparison between every pair of players. Quality changes are intentionally stabilized so a single noisy sample does not make the indicator flicker.

## Limits

Very large values are shown as `>999 ms` rather than widening the row. Impossible, stale, or unavailable measurements become unknown. Preview values illustrate appearance only and are not real network measurements.
