# Windows package provenance review

## Windows package for 1.0.0

The [Visual C++ room prerequisite](../decisions/0073-system-visual-cpp-runtime.md) is external. The native network libraries import MSVCP140.dll, VCRUNTIME140.dll and VCRUNTIME140_1.dll across the package. The app checks the system directory and offers Microsoft's x64 download only when a file is missing. Neither the installer nor those three DLLs are bundled.

The [additional permission](../../COPYRIGHT.md#additional-permission-for-the-windows-build) concerns the original project code. The self-contained application embeds [Windows component terms](../../packaging/app/WINDOWS-COMPONENTS.txt). The package check compares the copy under Documentation with the source. Review [distribution requirements](windows-distribution.md) before sharing a binary.

## Published 0.9.20

On 29 December 2026, the [verified private package](../validation.md#published-0920--29-december-2026) matched all 72 file hashes in the SPDX document. The manifest matched the sizes and hashes of all 71 other files. The 21 upstream texts, three project legal files, three installer scripts and 28 WAV files matched the tagged checkout. Five Windows Desktop DLLs and libsodium matched restored package entries. The four networking DLLs matched the native manifest. Eight local NuGet archives matched their cached SHA-512 values.

All nine SPDX package records report `NOASSERTION` in both license fields. Consult the [component inventory](release-inventory.json) and the bundled notices for the corresponding terms. The checks establish file consistency. Independent reconstruction of the native libraries, a complete transitive native graph, recipient source access and legal clearance remain outside this comparison.

## Earlier baseline

The 28 December 2026 review used the local `FPVChaseAndTag-0.9.17-win-x64.zip`, SHA-256 `50745DE08D138FBA9AAE5F10321B9B9E4E1F8168A362A626EFE082D3D3DE1765`. It contained 53 files and an explicit root directory.

## What travels with the application

| Surface | Evidence and source of terms | Review action |
|---|---|---|
| Project code and configuration | Two Windows executables, the telemetry Lua source, install and uninstall scripts, start instructions, manifest, folder metadata and optional public service configuration. The [project terms](../../COPYRIGHT.md) cover original contributions. | Provide equivalent access to complete Corresponding Source under [GPL v3 section 6](../../LICENSE) for the recipients of each binary distribution. Preserve source revisions, build scripts, patches and the recorded vcpkg input. Verify access separately. |
| .NET and Windows Desktop | The updated candidate uses SDK 10.0.405 and .NET 10.0.16. The earlier local package used SDK 10.0.402 and .NET 10.0.13. Only the main application used Windows Desktop. Its five external native DLLs matched the restored runtime pack. The runtime and desktop NuGet metadata point to [Microsoft source commit 70751fc](https://github.com/dotnet/dotnet/tree/70751fcf866e05a69b085a8d9e233b5da81aef80/src). | Preserve the two MIT files and [runtime](https://github.com/dotnet/dotnet/blob/70751fcf866e05a69b085a8d9e233b5da81aef80/src/runtime/THIRD-PARTY-NOTICES.TXT), [WPF](https://github.com/dotnet/dotnet/blob/70751fcf866e05a69b085a8d9e233b5da81aef80/src/wpf/THIRD-PARTY-NOTICES.TXT) and [Windows Forms](https://github.com/dotnet/dotnet/blob/70751fcf866e05a69b085a8d9e233b5da81aef80/src/winforms/THIRD-PARTY-NOTICES.TXT) notices. Recheck desktop source notices at the exact runtime revision on upgrade. No independent license for standalone redistribution of Microsoft support DLLs is inferred. |
| Managed bindings | The [networking lock](../../src/FPVChaseAndTag.Networking/packages.lock.json) records two direct packages, GameNetworkingSockets.Net and its Certificates package, and transitive NSec.Cryptography and libsodium. The package license and notice files matched the upstream texts after line-ending normalization. | Keep the MIT, BSD and ISC notices listed in [the index](../../THIRD_PARTY_NOTICES.md), including the separate NSec notice. NuGet content hashes identify the restore inputs. They are distinct from raw signed archive checksums. |
| Native runtime | The [build recipe](../../tools/build-gns-ice.ps1) uses binding `74dae4f37e42f7fc494c92e56ccd3c7ad922d461` and fork `9c5ae2628e03eca65a847d6061a60c171dc437cb`. The latter's [manifest](https://github.com/vrimar/GameNetworkingSockets/blob/9c5ae2628e03eca65a847d6061a60c171dc437cb/vcpkg.json) pins its builtin baseline. The four build outputs and NuGet libsodium matched the five remaining external DLLs. | Preserve both Valve notices. The wrapper describes Valve 2016–present, while the fork has a 2018 notice. Review vcpkg SPDX metadata and the installed copyright files for Abseil 20260107.1#2, OpenSSL 3.6.2, protobuf 6.33.4#1 and utf8-range 6.33.4. The latter contributes to protobuf without a separate DLL. Local CMake evidence showed ICE enabled and Steam WebRTC disabled. |
| Media | The [asset register](asset-provenance.md) records 28 WAVs, the mark, HUD and icon sources and excluded historical assets. The app uses Segoe UI, Segoe UI Variable, Segoe Fluent Icons, Bahnschrift, Cascadia Mono and Consolas by family name, subject to local availability. | Keep the original audio sources and inventories. Exclude independent font binaries, live game captures, third-party profile pictures and local drafts. The documentation images are outside the ZIP. |

The [release inventory](release-inventory.json) binds the upstream license text copies by SHA-256 with LF newlines. The package gate compares actual ZIP bytes to the release checkout and reviewed build inputs. This technical check cannot establish that every byte of a compiled dependency derives from the declared source. Compare build provenance, the separate SBOM and release checksums before distribution.

### Review of .NET 10.0.16

The Windows x64 runtime package and the matching Microsoft source revision provided the same third-party notice after newline normalization. The update adds ICU notices and changes the AMD copyright years. The desktop and runtime license files and the WPF and Windows Forms notices were unchanged. Validate the runtime bundled with the SDK before compiling native code. Verify both published dependency graphs and the actual ZIP separately.

## Microsoft distribution terms

I approved the [portable Windows package for 1.0.0](windows-distribution.md). The same component terms cover the app and its updater.

The [Windows licensing overview](https://github.com/dotnet/core/blob/main/license-information-windows.md) distinguishes binary terms from the MIT source and package metadata. It assigns the runtime embedded in both single-file executables, PresentationNative, vcruntime140 and wpfgfx to the [.NET Library License](https://dotnet.microsoft.com/en-us/dotnet_library_license.htm). The .NET SDKs 10.0.402 and 10.0.405 for Windows supplied a separate `LICENSE.txt`, preserved in full, including the original bilingual terms, as `DOTNET-WINDOWS-LIBRARY-LICENSE.txt`. The online and installed editions differ in wording. Review the edition governing the actual build.

The packaged `D3DCompiler_47_cor3.dll` matched the x64 `Redist/D3D/d3dcompiler_47.dll` shipped by Windows SDK 10.0.26100.0, file version 10.0.26100.7705, SHA-256 `A05F99734F7C4822FEFC12B367AF21FD0976ED6608752FB1E1E80B6ECE7ECBBB`. See the [Windows SDK license](https://learn.microsoft.com/en-us/legal/windows-sdk/license) and [WPF redistributable design](https://github.com/dotnet/wpf/blob/main/Documentation/redistributables.md).

I distribute the Microsoft binaries unmodified as part of the Windows app. I keep the notices intact and require agreement to the [component terms](../../packaging/app/WINDOWS-COMPONENTS.txt). See [how I distribute this build](windows-distribution.md#how-i-distribute-this-build) for direct downloads, updates, redistribution and the separate GPL permission. The archive checks cover file identity and notice coverage.

## Asset comparisons and decisions

- Both paths of `Random1Dice.svg` match [FontAudio's SVG](https://github.com/fefanto/fontaudio/blob/320ea19819bf66429fa772d6c04614ae75815895/svgs/fad-random-1dice.svg). [SVG Repo](https://www.svgrepo.com/svg/510476/random-1dice) displays CC0 but the [author's repository](https://github.com/fefanto/fontaudio/blob/320ea19819bf66429fa772d6c04614ae75815895/LICENSE) supplies MIT. Keep the author's text.
- The derived Gentleface path is a contiguous part of `svg/line-round/16/info.svg` in [@gentleface/icons 0.3.0](https://registry.npmjs.org/@gentleface%2ficons/0.3.0). Verified npm archive integrity was `sha512-KkcDuu2CbRvML9yzrCcc5UTDXEeU2Z5KrNBTu6MiJpVefE+eIixUx5Ln+vyDscxHcQQC0YaOOGybGkmFyF7vkA==`. The package credits andaja. The earlier repository copy credits Alexander Kiselev. Preserve both notices without asserting identity or transferring rights.
- The former check, cross and default drone thumbnail lacked sufficient evidence for the intended redistribution. Their replacements use project geometry and the existing white application mark. Earlier distributions need separate review. Updating the tree does not change copies already circulated.

## Separate UE4SS download

The baseline nested the [official v3.0.1 archive](https://github.com/UE4SS-RE/RE-UE4SS/releases/tag/v3.0.1) of 5,523,402 bytes, SHA-256 `4B47D4BCEDDD2F561A4E395BFA00924CCFC945AF576A2D0C613E6537846C57EC`. Its 46 entries included 22 files covering two DLLs, settings, a changelog, documentation and bundled Lua mods. The original [root license](https://github.com/UE4SS-RE/RE-UE4SS/blob/v3.0.1/LICENSE) matches `third_party/UE4SS-LICENSE.txt`.

**Distribution decision.** [ADR 0071](../decisions/0071-separate-ue4ss-download.md) excludes the upstream archive, DLLs, settings and bundled mods from the portable package. Retain the root MIT text for reference. A user-consented fresh setup or full repair obtains the exact upstream release when no verified staged copy is available. This decision concerns distribution only. The existing restrictions on game and multiplayer use remain separate.

The upstream [build](https://github.com/UE4SS-RE/RE-UE4SS/blob/v3.0.1/UE4SS/CMakeLists.txt) links the [Unreal submodule](https://github.com/UE4SS-RE/RE-UE4SS/blob/v3.0.1/.gitmodules). Access to revision `d09b7218bfe7392adeffb500fdeee0b42ca1cd27` requires the Epic-linked account described in the [tagged README](https://github.com/UE4SS-RE/RE-UE4SS/blob/v3.0.1/README.md). Its exact redistribution terms could not be independently checked. Before considering bundling again, obtain and record applicable rights-holder terms for the compiled contents and any required notices. The root license and file fingerprints alone do not resolve that question.

The following files remain **source references only**. They document evidence for the prior bundled dependency and do not grant permission to redistribute it.

- [Component notices](../../third_party/ue4ss/UE4SS-COMPONENTS.txt) cover Lua 5.4.4, USMapGenerator, GLFW, Glaze, Dear ImGui, supporting headers and the PolyHook, AsmJit, AsmTK, Zydis and Zycore sources. See the [upstream build inputs](https://github.com/UE4SS-RE/RE-UE4SS/blob/v3.0.1/deps/third/CMakeLists.txt). ImGuiColorTextEdit and IconFontCppHeaders use moving branches there. Their historical notice revisions are evidence of available terms, not proof of the exact compiled revisions.
- [Font notices](../../third_party/ue4ss/UE4SS-FONTS.txt) cover Roboto Regular 2.137, Font Awesome 5 Free Solid 5.15.4 and Dear ImGui's ProggyClean. The [GUI source](https://github.com/UE4SS-RE/RE-UE4SS/blob/v3.0.1/UE4SS/src/GUI/GUI.cpp) loads Roboto and Font Awesome from memory. The corresponding font labels were visible in the pinned DLL. The [Font Awesome 5.15.4 terms](https://github.com/FortAwesome/Font-Awesome/blob/5.15.4/LICENSE.txt) specify [SIL OFL 1.1](https://openfontlicense.org/open-font-license-official-text/) for fonts.
- [Rust notices](../../third_party/ue4ss/UE4SS-RUST-NOTICES.txt) cover the [patternsleuth workspace](https://github.com/trumank/patternsleuth/blob/33e731e99f2a6bb7f65a8e95e89fd1c06ce9d1d2/Cargo.toml) and 65 registry archives matching the [binding lock](https://github.com/UE4SS-RE/RE-UE4SS/blob/v3.0.1/deps/first/patternsleuth_bind/Cargo.lock) after excluding Redox and other Windows targets. This includes build dependencies. The source for iced-x86 1.20.0 supplies its missing [license file](https://github.com/icedland/iced/blob/v1.20.0/LICENSE.txt). Rust 1.76.0 and rustc-demangle 0.1.23 were identified from binary labels. These records cannot replace an upstream binary SBOM.

## Outside the ZIP

The Windows SDK, .NET SDK, compiler tools, vcpkg, protoc, CI actions, test harnesses and signaling deployment are separate build, test or service inputs. The reviewed ZIP does not contain a Steamworks SDK, game executable or generated installer. For a separately distributed installer, verify the [exact Inno Setup 6.7.4 license](https://github.com/jrsoftware/issrc/blob/is-6_7_4/license.txt) and preserve the upstream binary notices. This review did not execute an installer or check a remote service.
