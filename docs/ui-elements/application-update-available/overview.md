# Update-available window — overview

## Purpose

This window appears after a newer, acceptable release candidate has been found. It shows a prominent installed-to-target version transition, the release's specific title, flat **What changed** and **Current status** sections, and the choice to install now or later.

## Behavior

`Later` closes/defers the prompt without pretending the update was installed. `Install` starts the bounded download/verification workflow. During download, progress and status appear and a Cancel action becomes available where cancellation is safe. The Close control also leaves the prompt without installation.

Long structured notes scroll inside the fixed window so actions remain reachable. The prompt contains no nested release card, application logo, `What's new` heading, Release page action or portable-ZIP paragraph. Completion uses the separate compact result notification.

## Trust boundary

Release metadata and packages are untrusted until validated. An `Update available` presentation does not itself prove a successful download, signature verification, installation, or relaunch.
