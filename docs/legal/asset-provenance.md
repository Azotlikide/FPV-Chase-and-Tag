# Asset provenance and public-release gate

This register covers the source tree and the portable Windows package. The [release inventory](release-inventory.json) records exact visual hashes, dependency pins and upstream text fingerprints. The [WAV inventory](audio-inventory.json) records individual paths, hashes and retention decisions. See [the component review](component-provenance.md) for package boundaries, source comparisons and outstanding evidence.

## Interpreting the evidence

**Cleared** identifies a documented basis for the stated use. **Excluded** records material that must stay out of the package. A **Blocked** row, an unknown status or missing evidence stops the release check. The checks cannot validate authorship or provide legal clearance.

On 27 October 2026 I confirmed distribution of the then-current project media. On 29 October I authorized original code, documentation and assets under `GPL-3.0-only` and reconfirmed that the audio bank and both result cues required no additional credits. These are dated project records. They do not cover later additions automatically or override third-party terms.

I approved the listed media for the 1.0.0 package on 2 January 2027, subject to the uses and exclusions below. I recorded the [Windows component decision](windows-distribution.md) separately. Review changes to this inventory before distributing a new build.

## Register

| Asset family | Repository path | Evidence | Status | Action |
|---|---|---|---|---|
| Application mark | `src/FPVChaseAndTag.App/Assets/AppMark*` | I used ChatGPT to create the original mark and approved it for this project. The white PNG and ICO are application resources. The existing white PNG also serves as the drone fallback. | Cleared | Keep all three source hashes and the project identity notice. |
| HUD artwork | `Assets/Hud/` under the app project | My distribution approval covers the trophy and skull PNGs and the two role SVGs. The role silhouettes are rendered as WPF geometry. Embedded PNG metadata identifies image generation in October 2026 and supplies no separate rights. | Cleared | Preserve the four original files, including editable SVGs. |
| Random dice icon | `Assets/Random1Dice.svg` | Both paths match the upstream FontAudio SVG. See [the notices](../../THIRD_PARTY_NOTICES.md) for the upstream MIT terms and the SVG Repo listing. | Cleared | Retain the FontAudio license when shipping the white WPF drawing. |
| Update-result status icons | `Assets/UpdateStatus/info-mark-gentleface.svg`, `Resources/Icons.xaml` | The Gentleface 0.3.0 info mark retains its original stem and dot. The check and cross are new project-authored line segments drawn in WPF. | Cleared | Keep both Gentleface MIT notices. Retain the project geometry in source. |
| Role-transition audio bank | `Assets/Audio/*.wav` | I supplied 13 pairs on 26 October 2026. The recorded approval covers these exact cues. | Cleared | Retain the 26 WAV hashes and source files. |
| Victory and defeat audio | `Assets/Audio/Results/*.wav` | I supplied both cues and approved their distribution with the audio bank. | Cleared | Retain both hashes and source files. |
| Repository presentation SVGs | `docs/assets/hero.svg` and `docs/assets/connection-guide.svg` | I supplied the artwork. The decorative background dots were removed. The 1600 × 858 guide SHA-256 is `91A6F6382290FA51FE3C037A2696BEDCDCA16C2AC5773FF0FDBFEAE61ECBA142`. | Cleared | Keep editable sources and use only for repository presentation. |
| Chase illustrations | `docs/assets/classic-chase.gif` and `docs/assets/infection-chase.gif` | Both use the quadcopter I supplied for `hero.svg`. The silent Classic loop shows a role swap. In the Infection loop, Player A tags Player B, who turns red and joins the chase after Player C. | Cleared | Repository documentation only. Keep both out of the portable package. |
| Social preview | `docs/assets/social-preview.png` | The [export record](../assets/social-preview.provenance.json) ties the square-cornered hero to the 1280 × 640 output. | Cleared | Regenerate and review both hashes together. |
| Documentation screenshots | `docs/assets/screenshots/` | Project-rendered documentation under the project license. | Cleared | Verify fictional participants, safe data and absence of personal information for each update. Keep outside the package. |
| Superseded update artwork | Former IconPacks check and UXWing cross SVGs and derived geometry | [IconPacks terms](https://www.iconpacks.net/terms/) restrict offering the icon as supplied. [UXWing terms](https://uxwing.com/license/) restrict redistribution and sublicensing of its files. | Excluded | Keep the original geometry replacements. Obtain permission covering source and binary redistribution before considering the earlier art. |
| Superseded drone thumbnail | Former `Assets/DefaultDroneThumbnail.png` | Added after the October attestation. Metadata references generation on 7 November, without evidence of authority to publish the inputs or output. | Excluded | Use the existing project mark. Obtain a rights record before reintroducing the former image. |
| Font binaries and local drafts | System typefaces, historical Material Icons draft, untracked artwork and local captures | System family names are resolved at runtime. A historical Apache license file is separate from the distribution. | Excluded | Review any new embedded or shipped font independently. Do not ship cached game images. |
| Upstream UE4SS archive and binaries | `UE4SS_v3.0.1.zip` and contents | The root MIT text is recorded. Independent rights for all compiled components remain unverified. | Excluded | Keep the reference notice. The consented setup path obtains the pinned file upstream when needed. |

## Release review

1. Review new media, source formats, contributor authority and upstream restrictions. Replace or exclude any item lacking evidence.
2. Update the inventories and [notice index](../../THIRD_PARTY_NOTICES.md) after review. Never approve a new asset by changing only a hash.
3. Run `./tests/LicensePolicy.Tests.ps1`, `./tests/ReleaseLicenseGatePolicy.Tests.ps1` and `./tools/assert-release-licenses.ps1`. After a clean Release package build run `./tools/assert-release-licenses.ps1 -VerifyPackage` on the build host, before distribution.
4. Verify access to the exact Corresponding Source, including modifications, relevant dependency sources and build scripts, alongside the download. Independently check package privacy, upstream restrictions and any changes to the installer or delivery channel.
