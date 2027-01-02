# Visual C++ for rooms — overview

## Purpose

Help a pilot install a missing Windows networking prerequisite without losing an invitation. The companion includes .NET. Its network libraries also use Microsoft Visual C++ v14 (x64).

## Behavior

If the required files are present, Create and Join work as usual. Otherwise a prompt explains how to get the installer directly from Microsoft. **Download from Microsoft** opens the default browser. The pilot runs the installer and chooses **Check now** in the app. A successful check resumes the request and closes the prompt.

If the browser cannot open, a selectable address appears. If the files are still missing, the prompt explains how to repair the installation. Escape or the close button cancels the request. A code can still expire while the pilot installs the runtime.
