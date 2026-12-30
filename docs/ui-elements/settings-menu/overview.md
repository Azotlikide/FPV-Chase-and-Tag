# Settings shortcut and popup menu — overview

## Purpose

The gear button is the compact entry point to secondary application tools. It keeps Settings, Telemetry, Help, and a possible application update out of the main lobby layout.

## What the user sees

- a centered white gear inside a neutral dark rounded button;
- when an update is available, a small blue notification dot overlapping the button's upper-right edge;
- after opening, a vertical menu containing Settings, Telemetry, and Help;
- only when a real update candidate is known, a separator and a fully blue `Update available` action.

## Behavior

Clicking the gear opens the menu. Clicking the gear again, clicking elsewhere, or deactivating the window closes it. The gear rotates while the menu opens and returns when it closes; reduced-motion mode applies the final orientation without movement.

Choosing an entry closes the popup and opens or activates the corresponding window. The update entry is absent when no update is available.

## Meaning

The blue dot means that the application's update check has produced an available candidate. It does not itself prove that downloading, installing, or relaunching will succeed.
