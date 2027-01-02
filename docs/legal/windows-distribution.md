# Windows distribution review

I approved distribution of FPV Chase & Tag 1.0.0 for Uncrashed as one free Windows x64 ZIP on 2 January 2027. It includes .NET and the portable updater. Extract the ZIP and open `FPVChaseAndTag.exe`. If Visual C++ is missing, the app offers the [Microsoft download](../decisions/0073-system-visual-cpp-runtime.md) when you create or join a room.

## What ships

The [Windows binary license map](https://github.com/dotnet/core/blob/main/license-information-windows.md) and the [component inventory](component-provenance.md#what-travels-with-the-application) identify the following sets. Recheck the exact files when changing the SDK or runtime.

| Component in the portable app | Terms and evidence |
| --- | --- |
| Runtime embedded in the app and updater, PresentationNative, vcruntime140 and wpfgfx | The [bundled .NET Library terms](../../third_party/release/DOTNET-WINDOWS-LIBRARY-LICENSE.txt) match the text in the .NET 10.0.405 SDK used for this review after newline normalization. Compare section 3(a) with the [published terms](https://dotnet.microsoft.com/en-us/dotnet_library_license.htm). Keep the applicable edition with the package. |
| D3DCompiler_47_cor3.dll | Review [Windows SDK section 2(a)](https://learn.microsoft.com/en-us/legal/windows-sdk/license). Preserve the unmodified redistributable and the notice identifying it. |
| Project code and remaining components | Preserve [GPL v3 rights](../../LICENSE) in the original project, the [third-party notices](../../THIRD_PARTY_NOTICES.md) and the individual licenses. Keep the source tag, build scripts, patches and dependency revisions available to recipients. |

## How I distribute this build

I accept the distribution conditions that apply to the Microsoft components, including the defense and indemnity obligations in .NET Library section 3(a) and Windows SDK section 2(a). My [additional GPLv3 permission](../../COPYRIGHT.md#additional-permission-for-the-windows-build) covers the original project code in this combination. I publish the corresponding sources, build scripts and dependency information with the release tag. The third-party licenses remain separate.

- **Downloading the ZIP** — Read the [component terms](../../packaging/app/WINDOWS-COMPONENTS.txt) and [notices](../../THIRD_PARTY_NOTICES.md). The release page and the start file in the ZIP explain which terms apply. The same executable is in the direct download.
- **First launch and updates** — You must agree to the terms for the Microsoft components before using the app. Declining closes it. The [dialog](../ui-elements/windows-components/technical.md) saves your choice locally and asks again if the text changes. The same terms cover the updater. A download or checksum alone does not record agreement.
- **Redistribution** — Anyone redistributing the bundle must comply with the applicable Microsoft terms, preserve notices and require the same protections from recipients. Those conditions apply only to the covered components. The [GPL rights](../../LICENSE) in the project remain unchanged.

## What I verify for each release

I check the exact source commit, SDK, runtime, dependency revisions and [package inventory](release-inventory.json). The [license checks](../../tools/assert-release-licenses.ps1) compare the actual archive with the reviewed files and notices. They cannot establish legal sufficiency or verify individual consent. I keep private release evidence out of public issues and revisit the decision if the components, terms or delivery method change.
