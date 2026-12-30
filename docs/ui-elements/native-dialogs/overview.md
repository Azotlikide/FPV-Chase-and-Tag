# Native confirmation and error dialogs — overview

## Purpose

For short confirmations or failures that require an immediate acknowledgment, FPV Chase & Tag uses Windows-native dialogs. Examples include confirming sensitive maintenance actions, warning that a saved run could not be exported, or choosing a destination through the standard Save dialog.

These dialogs intentionally follow the user's Windows version, theme, language, DPI, and accessibility settings. Therefore they do not have the same dark custom styling or fixed pixel dimensions as product-owned windows.

Dialogs must be concise, name the action and consequence, and avoid technical dumps or private values. Destructive or game-file-changing operations still require explicit consent even if a dialog is available.
