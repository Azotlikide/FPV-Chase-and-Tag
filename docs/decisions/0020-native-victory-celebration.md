# ADR 0020 — Native bounded victory celebration

- Status: accepted
- Date: October 26, 2026

## Context

The final result needs to communicate victory more clearly while keeping the ranking crisp, readable, and interactive. Decorative animation must neither invent score data, depend on networking, nor interfere with overlay controls.

## Decision

Victory uses a native WPF layer rendered behind the result content. A deterministic model driven by a local monotonic clock and capped at **96 particles** provides three phases: an initial burst from **0 through 2 seconds**, lighter rain from **2 through 8 seconds**, then a subtle ambient state while the panel remains open. Particles combine multiple depth layers, rotation, drift, opacity variation, and localized sparkles, all clipped within the panel's rounded corners.

The layer is non-interactive (`IsHitTestVisible = false`) and subscribes to rendering only while an animated victory is active. It unsubscribes when inactive or unloaded. Reduced-motion mode replaces the sequence with a light static composition. Automated previews inject a fixed instant to produce repeatable evidence.

The Evader and Hunter marks reproduce the two supplied SVG files. The trophy and laurels use the supplied **RGBA PNG** directly; it must not be described as an SVG. All of these elements are local application resources.

## Consequences

- The trophy, title, ranking, avatars, times, and actions stay crisp above the effects.
- Fixed capacity, monotonic time, and deterministic rendering keep behavior bounded and testable.
- Defeat and draw do not activate the gold celebration.
- This change is visual only: it changes no game behavior, rules, scores, telemetry, or network transport.
- Automated validation and local renders do not prove behavior inside Uncrashed, over the Internet, or across physical displays.
