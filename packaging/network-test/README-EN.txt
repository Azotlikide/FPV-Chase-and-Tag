FPV Chase & Tag — Network Test
SIMULATION / DEMO — INTERNAL TEST-ONLY NETWORK HARNESS — NOT SHIPPED WITH THE PRIMARY APPLICATION

This separately distributed maintainer package generates bounded synthetic
traffic to validate the companion's network path. It is not a game mode and is
not evidence of Uncrashed telemetry or gameplay behavior.

TO JOIN (FRIEND’S PC)
1. Verify the ZIP checksum supplied by the organizer before extraction.
   Extract the complete ZIP into a new folder.
2. Run FPVChaseAndTag-NetworkTest.exe.
3. Paste the received code or link and click “Join and test”.
4. Keep the application open until “All automatic tests passed”.
5. Export the JSON report and return it to the organizer.

WINDOWS FIREWALL
- Keep the firewall enabled. Stop if a network access prompt is unexpected.
  Do not configure port forwarding.
- This unsigned test binary may trigger a SmartScreen warning.

IMPORTANT
- No .NET SDK, Git, Python, UE4SS, or Uncrashed installation is required.
- Direct P2P reveals each participant’s network address to the other peer.
- The WSS server carries ICE signaling only, not test messages.
- The organizer enters the approved HTTPS signaling endpoint and the
  organizer key in the host window. Never send the key to a guest.
- No TURN relay is configured. Restrictive NAT may therefore report
  “Direct ICE failed: no TURN relay is configured”; that is not a successful
  Internet P2P validation.

LICENSES
See Documentation for GPL-3.0-only, copyright and third-party notices.
