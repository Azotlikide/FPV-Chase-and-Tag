# ADR 0063 — Keep profile discovery outside the game

Date: 23 November 2026

Status: accepted for the v0.9.16 candidate

Supersedes the production widget discovery and window capture in ADR 0062.

## Context

Users report periodic stalls in flight and fatal errors at the main menu with
the v0.9.15 companion. Four recent local dumps share an exception at
`ntdll!RtlRaiseStatus+0x4f` with code `0xC0000264`
(`STATUS_RESOURCE_NOT_OWNED`). The available dump stacks do not identify the
caller that acquired or released the resource.

The 0.8.8 Lua sampler enumerates Unreal text widgets in a recurring
game-thread callback, including while the user is flying. UE4SS 3.0.1 builds
the complete list of matching UObject wrappers before Lua can limit the
subsequent traversal. The companion also uses a synchronous Windows render
request as a fallback when it knows a legacy name and needs artwork.
The audited game already saves the selected profile and its matching JPEG.
[UE4SS 3.0.1 enumeration](https://github.com/UE4SS-RE/RE-UE4SS/blob/v3.0.1/UE4SS/src/Mod/LuaMod.cpp#L900-L947)
[Microsoft PrintWindow reference](https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-printwindow)

## Decision

- Remove all production widget reflection and window rendering requests.
  Special-purpose probes and render fixtures stay outside the package.
- Preserve IPC v2 positions, orientations, continuity and remote observations.
  Write neutral legacy profile fields and retain the decoder for old frames.
- Hold a validated local PlayerController while its Pawn is absent. Check its
  possession directly and back off full rediscovery while it stays local.
- Retain the saved profile and coherent JPEG path, bounded crop, cache and
  direct `MATCH8` profile messages. A fresh legacy identity can reuse cached
  artwork when its name resolves to one verified image.
- Recognize the exact 0.8.8 payload and replace it through the existing
  manifest-driven telemetry update with Uncrashed closed.

## Validation

Deterministic checks cover profile preference, unavailable artwork, crop and
IPC compatibility. The observed solo session and remaining uncertainty are
recorded in the validation summary and local test log.
