FPV Chase & Tag for Uncrashed: FPV Drone Simulator
=================================================
Windows x64

Start the companion
-------------------
Double-click FPVChaseAndTag.exe in the extracted FPV Chase & Tag folder.
Keep the files together. The app includes .NET.

If you see "Visual C++ required" when creating or joining a room, choose
Download from Microsoft. Run vc_redist.x64.exe from the browser's downloads,
finish setup and choose Check now. The companion does not run the installer.

This portable build is unsigned. Windows may display a SmartScreen warning.
Use only the official GitHub release. If you are unsure where the file
came from, stop before opening it.

Check telemetry
---------------
1. Close Uncrashed. Open Telemetry in the companion.
2. Check the detected game build and module status. If the build does not
   match or another mod is in the way, stop. Preserve existing game files.
3. Use the module only for an approved solo test on the supported build.
   Review the prompt before installing. With your permission, setup or full
   repair downloads UE4SS 3.0.1 from GitHub (5.3 MiB) if a verified copy is
   unavailable. The companion checks size and SHA-256 before installation.
   Once installed, start a solo flight and check for fresh data.
4. Close the game before updating or removing the module through Telemetry.

I built this unofficial companion for private games with friends in
Uncrashed. I share it publicly for free and don’t make money from it.
Shared-lobby compatibility remains unverified.
Keep the module out of public and multiplayer sessions.

Room privacy
------------
Send each invitation privately to one person you trust. Anyone with a valid
copy may claim that place without another approval. If a code leaks, leave
the room. The host should replace it and send fresh codes privately.

Cloudflare handles signaling. The host and each guest exchange match data
over authenticated, encrypted direct connections. Direct peers may see your
IP address and save shared data. Check Settings > Diagnostics & privacy
before connecting. Restrictive networks may block a direct connection.

Help and licensing
------------------
https://github.com/Azotlikide/FPV-Chase-and-Tag/blob/main/SUPPORT.md
Original project content is licensed under GPL-3.0-only. See LICENSE and
THIRD_PARTY_NOTICES.md in this folder for the full terms and notices.
Use the companion at your own risk. It comes without warranty to the extent
permitted by law. See sections 15 through 17 of LICENSE.
