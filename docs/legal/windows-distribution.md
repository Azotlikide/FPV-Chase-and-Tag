# Windows distribution review

**Current decision** · Publish the source. Hold the Windows binary until the distributor has resolved the items below. Keep the app self-contained and ship one portable ZIP. The player does not need to run a shell command to open it.

## What ships

The [Windows binary license map](https://github.com/dotnet/core/blob/main/license-information-windows.md) and the [component inventory](component-provenance.md#what-travels-with-the-application) identify the following sets. Recheck the exact files when changing the SDK or runtime.

| Component in the portable app | Terms and evidence |
| --- | --- |
| Runtime embedded in the app and updater, PresentationNative, vcruntime140 and wpfgfx | The [bundled .NET Library terms](../../third_party/release/DOTNET-WINDOWS-LIBRARY-LICENSE.txt) match the text in the .NET 10.0.405 SDK used for this review after newline normalization. Compare section 3(a) with the [published terms](https://dotnet.microsoft.com/en-us/dotnet_library_license.htm). Keep the applicable edition with the package. |
| D3DCompiler_47_cor3.dll | Review [Windows SDK section 2(a)](https://learn.microsoft.com/en-us/legal/windows-sdk/license). Preserve the unmodified redistributable and the notice identifying it. |
| Project code and remaining components | Preserve [GPL v3 rights](../../LICENSE) in the original project, the [third-party notices](../../THIRD_PARTY_NOTICES.md) and the individual licenses. Keep the source tag, build scripts, patches and dependency revisions available to recipients. |

## What the distributor needs to record

For 0.9.22 the owner authorized a [limited GPLv3 section 7 permission](../../COPYRIGHT.md#additional-permission-for-the-windows-build) for the original code. The self-contained app displays [component terms](../../packaging/app/WINDOWS-COMPONENTS.txt) before opening the main window. The same text is available beside the notices in the ZIP. A changed text triggers a fresh decision. The [first-launch dialog](../ui-elements/windows-components/technical.md) records only a local choice. Neither the permission nor the dialog resolves the distributor’s indemnity obligations or establishes legal sufficiency.

Keep the decision with the private release evidence. Do not enter personal or legal correspondence in a public issue.

1. Identify the candidate commit, SDK, runtime, reviewed Microsoft license editions and final package inventory. Check the rights for each binary and preserve notices and restrictions on modifying or relicensing Microsoft components.
2. Document how downstream distributors and external users agree to protective terms for the affected components. Cover the release page, direct asset links, redistribution and in-app updates. The [release note generator](../../tools/create-release-notes.ps1) and [start file](../../packaging/app/START-HERE.txt) provide notice. A link, a ZIP download or a successful hash check alone cannot establish assent.
3. Record the distributor’s decision on the applicable indemnity obligations, the basis for combining the components with GPL code, and corresponding source access. Obtain a qualified review or separate permission if the applicable terms remain unclear. Limit any component-specific terms to those components.
4. Confirm that the final package passes the [license checks](../../tools/assert-release-licenses.ps1), that the matching source is accessible and that the distribution method is approved before enabling the existing `PUBLIC_RELEASE_ASSETS_APPROVED` flag. Leave it off if any item remains open. Revisit the decision when a component, license or delivery path changes.

The first source review verified notice coverage for the current candidate. It did not establish downstream assent, settle the applicability of any license exception, or accept an agreement on the distributor’s behalf.
