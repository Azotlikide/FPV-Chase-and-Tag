# Main window shell and title bar — overview

## Purpose

This is the permanent frame of FPV Chase & Tag. It keeps the application's identity, window controls, settings entry point, and all lobby sections in one compact window that can remain beside Uncrashed.

## What the user sees

- the FPV Chase & Tag mark and title in the upper-left;
- Minimize and Close controls in the upper-right;
- the Settings shortcut below the native-style caption controls;
- a dark rounded window containing, from top to bottom, session mode, invitation, players, match settings, and footer actions;
- thin separators between the main functional sections.

## When it appears

It is the primary application window. Auxiliary Settings, Telemetry, Help, and Update windows open separately and do not replace it.

## Behavior

The empty title area can be dragged. Minimize either minimizes normally or hides the window in the system tray when that preference is enabled. Close exits the primary window. There is deliberately no Maximize action because the layout has a fixed authored size.

## Size and content extremes

The authored window is always 760 × 780 logical pixels before interface scaling. Content that grows—principally the participant roster—scrolls inside its own reserved area instead of making the main window taller. At higher interface or monitor scaling, the whole window scales proportionally and is constrained to the current monitor's work area.

## Meaning

The shell itself does not indicate a live game, a network connection, or telemetry validity. Those states are shown by elements inside it.
