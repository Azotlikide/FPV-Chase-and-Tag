# FPV Chase & Tag installer

`FPVChaseAndTag.iss` packages a previously verified portable ZIP as the exact
GitHub updater asset `FPVChaseAndTag-Setup.exe`. It installs per user under
`%LOCALAPPDATA%\Programs\FPV Chase & Tag`, creates ordinary shortcuts, and
leaves settings under `%LOCALAPPDATA%\FPVChaseAndTag` intact during upgrades or
uninstall. It does not modify the game, register a URI, create a firewall rule,
open a port, or launch either application automatically.

Original FPV Chase & Tag content is licensed under `GPL-3.0-only`. The
installer displays the canonical GPLv3 text copied from the verified portable
payload; third-party components retain the notices shipped beside it.

Build a local inspection copy after creating the portable package:

```powershell
./tools/package-app.ps1
./tools/build-installer.ps1
```

The default build is intentionally **unsigned**. It is rejected by the in-app
updater and must never be published. A public build requires an Authenticode
certificate already present in the current user's Windows certificate store:

```powershell
$env:FPVCT_SIGNING_CERT_THUMBPRINT = '<certificate thumbprint>'
./tools/build-installer.ps1 -RequireSigned
```

`FPVCT_TIMESTAMP_URL` may override the HTTPS RFC 3161 timestamp service. Never
store certificate passwords, PFX files, signing tokens, or private keys in this
repository. Building the file is not evidence that install, upgrade, uninstall,
SmartScreen reputation, or updater handoff works on a physical release machine.
