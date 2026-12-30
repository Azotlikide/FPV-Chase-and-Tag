# Overlay shell and visibility policy — overview

## Purpose

The overlay places compact match information over the selected Uncrashed
window or display without stealing focus from the game. It hosts seven
configurable widgets across the Game, Result and Transitions scenes, including
persistent placement for direction and countdown elements.

## Normal behavior

During normal use the transparent overlay is topmost, absent from the taskbar,
does not activate, and lets mouse input pass through to the game. Widgets
appear only when enabled and relevant. The persisted widgets are Leaderboard,
Personal timer, Local role, Players, Direction indicator, Final result and
Start countdown.

Live widgets disappear when the final result is shown so the result remains readable. Entering layout-edit mode intentionally makes the overlay interactive; Apply saves changes and Cancel restores the previous arrangement.

## Placement

The overlay first targets the selected display, then a visible Uncrashed client area, then the relevant monitor as a fallback. The default layout pairs time and role at the top with bearings underneath. The two lists occupy opposite corners. Moved widgets keep their proportional anchors and stay inside the surface. Only the enabled timer shows a standby message between matches.

This is an unofficial companion presentation layer. It does not modify the game, render into the game process, or prove telemetry/network validity.
