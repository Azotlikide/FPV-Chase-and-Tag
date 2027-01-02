# Third-party notices

FPV Chase & Tag contributors license the original project under `GPL-3.0-only`. See [COPYRIGHT.md](COPYRIGHT.md) and [LICENSE](LICENSE) for the project terms and source directions. The third-party materials below retain their own terms. In the Windows portable ZIP, the listed notice files are beside this index in `Documentation/`. In the repository, `GENTLEFACE-LICENSE.txt` and `UE4SS-LICENSE.txt` are in `third_party/` and the other distributed texts are in `third_party/release/`.

## Self-contained Windows executables

The [additional permission under GPLv3 section 7](COPYRIGHT.md#additional-permission-for-the-windows-build) covers the combination of the original project code with the Windows components below. It does not replace the separate component licenses.

Microsoft distinguishes [.NET source and product distributions](https://github.com/dotnet/core/blob/main/license-information.md). For the Windows binaries, consult [Microsoft's file-by-file license information](https://github.com/dotnet/core/blob/main/license-information-windows.md) and the applicable terms below. The Microsoft components retain their own licenses. The project's GPL grant covers the project's original code.

| .NET 10 component | Applicable terms and notices |
|---|---|
| Windows runtime embedded in each single-file executable, `PresentationNative_cor3.dll`, `vcruntime140_cor3.dll` and `wpfgfx_cor3.dll` | [Microsoft .NET Library License](https://dotnet.microsoft.com/en-us/dotnet_library_license.htm). Preserve `DOTNET-WINDOWS-LIBRARY-LICENSE.txt` from the Windows distribution. |
| `D3DCompiler_47_cor3.dll` | [Microsoft Windows SDK license](https://learn.microsoft.com/en-us/legal/windows-sdk/license), including the distribution requirements in section 2(a). |
| Remaining .NET runtime and Windows Desktop files, including `PenImc_cor3.dll` | Keep `DOTNET-RUNTIME-LICENSE.txt`, `DOTNET-RUNTIME-NOTICES.txt`, `DOTNET-DESKTOP-LICENSE.txt`, `DOTNET-WPF-NOTICES.txt` and `DOTNET-WINFORMS-NOTICES.txt` for the MIT and other component notices. |

Distributors must review the requirements for these Microsoft components before redistribution, including terms for downstream distributors and external end users. The linked terms apply to the specified components. This notice does not establish acceptance of those terms.

## Managed networking dependencies
- **[GameNetworkingSockets.Net and GameNetworkingSockets.Net.Certificates 0.3.1](https://github.com/vrimar/GameNetworkingSockets.Net/tree/74dae4f37e42f7fc494c92e56ccd3c7ad922d461)**. Both packages carry the same MIT license and upstream notices. See `GNS-NET-LICENSE.txt` and `GNS-NET-NOTICES.txt`. The managed wrapper derives from [ValveSockets-CSharp](https://github.com/nxrighthere/ValveSockets-CSharp) by Stanislav Denisov. Keep `VALVESOCKETS-CSHARP-LICENSE.txt` as well.
- **[NSec.Cryptography 26.4.0](https://github.com/ektrah/nsec/tree/02c51bb20a7b6accc96e74ecab6e2659cc1f5c63)**. Keep `NSEC-LICENSE.txt` (MIT) and `NSEC-NOTICE.txt`, including credits and conditions for libsodium, RFC 6234, .NET and the encoding implementation. Its native dependency [libsodium 1.0.22](https://github.com/jedisct1/libsodium/tree/1.0.22-RELEASE) supplies `libsodium.dll` under the ISC terms in `LIBSODIUM-LICENSE.txt`.

## Native networking libraries

The Windows build replaces the binding package's default networking runtime with a project build that enables ICE. The versions below describe this Windows dependency graph. The binding's own notice also describes other platforms.

| Windows component | Source and attribution | Text to retain |
|---|---|---|
| `GameNetworkingSockets.dll` | [Valve's GameNetworkingSockets, vrimar fork](https://github.com/vrimar/GameNetworkingSockets/tree/9c5ae2628e03eca65a847d6061a60c171dc437cb), BSD-3-Clause. The project enables ICE, sets the host triplet and changes two IThinker inheritance declarations in the ICE client header. Keep the fork's 2018 Valve notice as well as the binding's notice. | `GNS-LICENSE.txt` |
| `abseil_dll.dll` | [Abseil 20260107.1](https://github.com/abseil/abseil-cpp/tree/20260107.1), Apache-2.0 | `ABSEIL-LICENSE.txt` |
| `libcrypto-3-x64.dll` | [OpenSSL 3.6.2](https://github.com/openssl/openssl/tree/openssl-3.6.2), Apache-2.0 | `OPENSSL-LICENSE.txt` |
| `libprotobuf.dll` | [Protocol Buffers v33.4](https://github.com/protocolbuffers/protobuf/tree/v33.4), BSD-3-Clause, and [utf8_range](https://github.com/protocolbuffers/protobuf/tree/v33.4/third_party/utf8_range), MIT | `PROTOBUF-LICENSE.txt` and `UTF8-RANGE-LICENSE.txt` |

## Artwork, fonts and sound

- Both source paths of **Random 1dice** match [FontAudio by Michelangelo Nottoli](https://github.com/fefanto/fontaudio/blob/320ea19819bf66429fa772d6c04614ae75815895/svgs/fad-random-1dice.svg). The [SVG Repo listing](https://www.svgrepo.com/svg/510476/random-1dice) labels it CC0. We retain the original project's MIT notice in `FONTAUDIO-LICENSE.txt`. The application uses a white WPF drawing.
- The **Gentleface `info`** mark derives from the 16 px line-round [Gentleface icon](https://gentleface.com/icons/info) in [@gentleface/icons 0.3.0](https://www.npmjs.com/package/@gentleface/icons/v/0.3.0). The outer circular paths were removed. The dot and stem are unchanged and rendered in the application accent surface. The derived SVG SHA-256 is `57F1515EFD2BC7AD4C9111847E5E4BD115E37CE294A2E6E341EE8BAAC1DD6D65`. Preserve both the original project copy `GENTLEFACE-LICENSE.txt` and the package's MIT notice `GENTLEFACE-ICONS-0.3.0-LICENSE.txt`. They give different copyright names.
- WPF resolves font families from the local system. No separate font files are supplied in the portable ZIP. The owner supplied and approved the 26 role cues and two result cues. Their hashes are recorded in the source tree at `docs/legal/audio-inventory.json`.

## Separate downloads and tools

- The application includes the project's telemetry Lua module, setup scripts and `UE4SS-LICENSE.txt`. The UE4SS binaries and upstream ZIP are excluded. A consented fresh installation or full repair can fetch the [official UE4SS 3.0.1 release](https://github.com/UE4SS-RE/RE-UE4SS/releases/tag/v3.0.1) if needed. The expected archive SHA-256 is `4B47D4BCEDDD2F561A4E395BFA00924CCFC945AF576A2D0C613E6537846C57EC`. The [upstream MIT license](https://github.com/UE4SS-RE/RE-UE4SS/blob/v3.0.1/LICENSE) accompanies this reference. It does not establish the terms for every dependency or grant permission for multiplayer use.
- [Inno Setup 6.7.4](https://github.com/jrsoftware/issrc/blob/is-6_7_4/license.txt) is a separate installer tool by Jordan Russell and Martijn Laan. Its compiler and generated installer are outside the portable ZIP. Preserve the upstream copyright and website notices in any generated installer.
- [drone-swarm-rs](https://github.com/laanwj/drone-swarm-rs) was evaluated as a technical reference. The ZIP does not supply the game, Steam client, Unreal Engine SDK, developer tools or testing harnesses.
