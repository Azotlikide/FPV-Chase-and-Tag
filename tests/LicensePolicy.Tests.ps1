[CmdletBinding()]
param()

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$root = [IO.Path]::GetFullPath((Split-Path -Parent $PSScriptRoot))
$licensePath = Join-Path $root 'LICENSE'
$expectedGplSha256 = '3972DC9744F6499F0F9B2DBF76696F2AE7AD8AF9B23DDE66D6AF86C9DFB36986'

if (-not (Test-Path -LiteralPath $licensePath -PathType Leaf) -or
    (Get-FileHash -LiteralPath $licensePath -Algorithm SHA256).Hash -ne $expectedGplSha256) {
    throw 'LICENSE must be the unmodified canonical GNU GPL version 3 text.'
}

$license = Get-Content -LiteralPath $licensePath -Raw
foreach ($fragment in @(
    'GNU GENERAL PUBLIC LICENSE',
    'Version 3, 29 June 2007',
    'Copyright (C) 2007 Free Software Foundation, Inc.',
    'How to Apply These Terms to Your New Programs'
)) {
    if ($license.IndexOf($fragment, [StringComparison]::Ordinal) -lt 0) {
        throw "The canonical GPL text is missing: $fragment"
    }
}

$activeDocuments = @(
    'README.md',
    'COPYRIGHT.md',
    'THIRD_PARTY_NOTICES.md',
    'CONTRIBUTING.md',
    'CODE_OF_CONDUCT.md',
    'SECURITY.md',
    'SUPPORT.md',
    'PRIVACY.md',
    'packaging/app/README-EN.txt',
    'packaging/private-match-test/README-EN.txt',
    'docs/legal/asset-provenance.md',
    'docs/legal/component-provenance.md',
    'docs/code-signing-policy.md',
    'docs/windows-code-signing.md',
    'docs/release-readiness.md',
    'docs/ui.md',
    'docs/validation.md',
    'packaging/installer/README.md'
)
foreach ($relative in $activeDocuments) {
    $path = Join-Path $root $relative
    $content = Get-Content -LiteralPath $path -Raw
    if ($content -match '(?i)non-commercial\s+source-available|FPV Chase & Tag Non-Commercial Community License') {
        throw "Active documentation restored the superseded project license: $relative"
    }
}

$readme = Get-Content -LiteralPath (Join-Path $root 'README.md') -Raw
foreach ($fragment in @(
    'GPL-3.0-only',
    'unofficial community companion',
    'I built this companion for private games with friends in Uncrashed',
    'share it publicly for free',
    "don’t make money from the project",
    'without warranty to the extent permitted by law',
    'A real Uncrashed multiplayer-lobby match has not yet been recorded',
    '## How a chase works'
)) {
    if ($readme.IndexOf($fragment, [StringComparison]::Ordinal) -lt 0) {
        throw "README licensing or validation disclosure is missing: $fragment"
    }
}

$languages = @('de', 'es', 'fr', 'it', 'ja', 'ko', 'pt-BR', 'ru', 'uk', 'zh-CN')
$guides = @('README.md') + @($languages | ForEach-Object { "docs/i18n/README.$_.md" })
$scope = '0008-real-two-player-integration-boundary.md#distribution-and-play'
[xml] $versionProps = Get-Content -LiteralPath (Join-Path $root 'build/Version.props') -Raw
$version = [string] $versionProps.Project.PropertyGroup.FPVCTApplicationVersion
$download = "https://github.com/Azotlikide/FPV-Chase-and-Tag/releases/download/v$version/FPVChaseAndTag-$version-win-x64.zip"
foreach ($page in $guides) {
    $guide = Get-Content -LiteralPath (Join-Path $root $page) -Raw
    $menu = [regex]::Match($guide, '(?s)<p align="center">(.*?)</p>').Groups[1].Value
    $others = @($guides | Where-Object { $_ -ne $page })
    foreach ($other in $others) {
        $target = [IO.Path]::GetRelativePath((Split-Path (Join-Path $root $page)), (Join-Path $root $other)).Replace('\', '/')
        if (!$menu.Contains('href="' + $target + '"')) { throw "Missing language link in $page to $other." }
    }
    foreach ($item in '### Classic', '### Infection', 'Easy Hunter', '26145167', 'GPL-3.0-only', 'Visual C++',
        'win-x64.zip', 'FPVChaseAndTag.exe', 'https://github.com/Azotlikide/FPV-Chase-and-Tag/releases') {
        if (!$guide.Contains($item)) { throw "Missing player guide item in $page ($item)." }
    }
    $assets = if ($page -eq 'README.md') { 'docs/assets' } else { '../assets' }
    $intro = ($guide -split '(?m)^## ', 2)[0] -replace '<[^>]+>', ''
    if (!$intro.Contains('Uncrashed: FPV Drone Simulator')) {
        throw "Name the supported simulator in the visible introduction of $page."
    }
    $licenseSection = ($guide -split '(?m)^## ')[-1]
    foreach ($item in 'Uncrashed', $scope, 'GPL-3.0-only', 'THIRD_PARTY_NOTICES.md') {
        if (!$licenseSection.Contains($item)) { throw "Missing license reference in $page ($item)." }
    }
    foreach ($mode in 'Classic', 'Infection') {
        $section = [regex]::Match($guide, "(?ms)^### $mode\r?\n(.*?)(?=^##? |^### |\z)").Groups[1].Value
        $file = $mode.ToLowerInvariant() + '-chase.gif'
        $path = [regex]::Escape("$assets/$file")
        $labels = if ($mode -eq 'Classic') { 'Player A', 'Player B' } else { 'Player A', 'Player B', 'Player C' }
        $illustrations = [regex]::Matches($section, "!\[([^\]\r\n]+)\]\($path\)")
        if ($illustrations.Count -ne 1) {
            throw "Expected a single $mode chase illustration with alternative text in $page."
        }
        foreach ($label in $labels) {
            if (!$illustrations[0].Groups[1].Value.Contains($label)) {
                throw "Missing $label in the $mode alternative text in $page."
            }
        }
    }
    $start = [regex]::Match($guide, '(?m)^## ([^\r\n]+)\r?\n\r?\n1\. ').Groups[1].Value
    $anchor = $start.ToLowerInvariant().Replace(' ', '-')
    if (!$start -or !$guide.Contains('href="#' + $anchor + '"')) {
        throw "The quick start link should lead directly to the three launch steps in $page."
    }
    $step = [regex]::Match($guide, '(?m)^1\. [^\r\n]+').Value
    $prefix = if ($page -eq 'README.md') { '' } else { '../../' }
    if ($version -notmatch '-' -and
        (!$step.Contains("]($download)") -or !$step.Contains("](${prefix}packaging/app/WINDOWS-COMPONENTS.txt)"))) {
        throw "Check the Windows ZIP link and component terms in $page."
    }
    if ($guide -match 'Source preview|classic\.svg|(?:classic|infection)-(?:chase|time)\.svg|hud-leaderboard\.png|hud-players\.png' -or
        [regex]::Matches($guide, '(?m)^\d+\. ').Count -ne 3 -or [regex]::Matches($guide, '<summary>').Count -ne 7) {
        throw "Recheck the chase, launch help and six FAQ entries in $page."
    }
}

# Attribute project decisions to the person writing the guides. Keep technical
# references to window ownership, file permissions and third-party authors.
$copyPaths = @(& git -C $root ls-files -- '*.md' 'packaging/*.txt' 'src/*/Resources/Strings.en.xaml' 'tools/create-release-notes.ps1' '.github/workflows/*.yml' ':!third_party/**')
if ($LASTEXITCODE -ne 0 -or $copyPaths.Count -lt $guides.Count) { throw 'Unable to enumerate project copy.' }
$indirectVoice = @(
    '\b(?:the\s+)?(?:project|repository|repo)\s+(?:owner|maintainer|author|creator)\b',
    '\b(?:the\s+)?(?:owner|maintainer|distributor|user)\s+(?:reports?|reported|claims?|states?|confirms?|confirmed|authorized|approved|provided|supplied|requests?|requested|says|decided|reconfirmed)\b',
    '\b(?:owner|user)[- ](?:supplied|provided|reported)\s+(?:evidence|exports?|screenshots?|traces?|permission)\b',
    'le responsable indique|laut Projektleitung|el responsable indica|il responsabile del progetto|プロジェクト所有者|プロジェクトの管理者|운영자는|segundo o responsável|по словам владельца|за словами власника|项目负责人'
)
foreach ($relative in $copyPaths) {
    $text = Get-Content -LiteralPath (Join-Path $root $relative) -Raw
    if ($text -match ($indirectVoice -join '|')) {
        throw "Check project attribution in $relative near '$($Matches[0])'."
    }
}

foreach ($relative in @(
    'README.md', 'docs/README.md', 'docs/feasibility.md', 'docs/release-readiness.md',
    'docs/security/threat-model.md', 'docs/telemetry-protocol.md', 'docs/ui.md',
    'docs/ui-elements/settings-telemetry/technical.md',
    'docs/ui-elements/telemetry-setup/overview.md', 'docs/validation.md'
)) {
    $document = Get-Content -LiteralPath (Join-Path $root $relative) -Raw
    if (-not $document.Contains($scope, [StringComparison]::Ordinal)) {
        throw "Missing reference to the distribution and play scope in $relative."
    }
}
$decision = Get-Content -LiteralPath (Join-Path $root 'docs/decisions/0008-real-two-player-integration-boundary.md') -Raw
if ($decision -notmatch '(?m)^## Distribution and play\r?$' -or
    $decision -notmatch 'free public\s+distribution' -or
    $decision -notmatch 'no independently\s+verified written agreement' -or
    $decision -notmatch 'private play among friends' -or
    $decision -notmatch 'solo telemetry on the audited build only') {
    throw 'Keep the public distribution, private play and solo test scopes distinct.'
}
$portableGuide = (Get-Content -LiteralPath (Join-Path $root 'packaging/app/README-EN.txt') -Raw) -replace '\s+', ' '
foreach ($fragment in @(
    'Uncrashed: FPV Drone Simulator', 'private games with friends', 'I share it publicly for free',
    'Keep the module out of public and multiplayer sessions',
    'IP address', 'without warranty to the extent permitted by law'
)) {
    if (-not $portableGuide.Contains($fragment, [StringComparison]::Ordinal)) {
        throw "The portable guide is missing a distribution or safety disclosure: $fragment"
    }
}

[xml] $properties = Get-Content -LiteralPath (Join-Path $root 'Directory.Build.props') -Raw
if ($properties.Project.PropertyGroup.PackageLicenseExpression -cne 'GPL-3.0-only') {
    throw 'The project license expression must remain GPL-3.0-only.'
}
foreach ($file in 'COPYRIGHT.md', 'THIRD_PARTY_NOTICES.md', 'docs/legal/asset-provenance.md') {
    if (!(Get-Content -LiteralPath (Join-Path $root $file) -Raw).Contains('GPL-3.0-only')) {
        throw "Missing project license expression in $file."
    }
}

$notices = Get-Content -LiteralPath (Join-Path $root 'THIRD_PARTY_NOTICES.md') -Raw
foreach ($reference in @(
    'https://github.com/dotnet/core/blob/main/license-information-windows.md',
    'https://dotnet.microsoft.com/en-us/dotnet_library_license.htm',
    'https://learn.microsoft.com/en-us/legal/windows-sdk/license',
    'https://github.com/UE4SS-RE/RE-UE4SS/releases/tag/v3.0.1',
    '4B47D4BCEDDD2F561A4E395BFA00924CCFC945AF576A2D0C613E6537846C57EC',
    'FONTAUDIO-LICENSE.txt', 'GENTLEFACE-ICONS-0.3.0-LICENSE.txt',
    'NSEC-NOTICE.txt', 'DOTNET-WINDOWS-LIBRARY-LICENSE.txt', 'GNS-LICENSE.txt'
)) {
    if (!$notices.Contains($reference)) { throw "Recheck the upstream notice for $reference." }
}

$audioRoot = Join-Path $root 'src\FPVChaseAndTag.App\Assets\Audio'
$audioInventoryPath = Join-Path $root 'docs\legal\audio-inventory.json'
$audioInventory = Get-Content -LiteralPath $audioInventoryPath -Raw | ConvertFrom-Json
$actualAudio = @(Get-ChildItem -LiteralPath $audioRoot -Filter '*.wav' -File -Recurse)
if ($audioInventory.schemaVersion -ne 1 -or $audioInventory.assets.Count -ne $actualAudio.Count) {
    throw 'The audio inventory does not enumerate every current WAV file exactly once.'
}
$inventoryPaths = @($audioInventory.assets | ForEach-Object { [string]$_.path })
if (@($inventoryPaths | Sort-Object -Unique).Count -ne $inventoryPaths.Count) {
    throw 'The audio inventory contains duplicate paths.'
}
foreach ($file in $actualAudio) {
    $relative = [IO.Path]::GetRelativePath($root, $file.FullName).Replace('\', '/')
    $entry = @($audioInventory.assets | Where-Object { $_.path -eq $relative })
    if ($entry.Count -ne 1 -or
        [string]$entry[0].sha256 -ne (Get-FileHash -LiteralPath $file.FullName -Algorithm SHA256).Hash -or
        [string]$entry[0].status -cne 'cleared' -or [string]$entry[0].releaseAction -cne 'retain') {
        throw "Audio inventory entry is missing, stale, or invalid: $relative"
    }
}

$svgPath = Join-Path $root 'docs\assets\connection-guide.svg'
[xml] $svg = Get-Content -LiteralPath $svgPath -Raw
if ($svg.DocumentElement.LocalName -ne 'svg' -or
    $svg.DocumentElement.GetAttribute('viewBox') -ne '0 0 1600 858' -or
    (Get-FileHash -LiteralPath $svgPath -Algorithm SHA256).Hash -ne
        '91A6F6382290FA51FE3C037A2696BEDCDCA16C2AC5773FF0FDBFEAE61ECBA142') {
    throw 'The approved 1600x858 connection guide SVG is missing, invalid, or modified.'
}

$presentation = @{
    'classic-chase.gif' = '40249704B22889EAC27C5FB94FCCFAEAA3BDD3EA037190B42C1887C3BF07737B'
    'infection-chase.gif' = '5077CAB869EABEF87437624BFF58CAABC93C76BA4D26F3F11E908EE54E3137FC'
    'hero.svg' = '6FDB31649F2C5FD33011349FA329372994C5C3BBDB63E9CF13B2FC486FDCB870'
    'social-preview.png' = 'F6F3BCC12B64266C8823C477805C5C83C9D6956DD3E83ABACFA43C038977A790'
    'social-preview.provenance.json' = '15ED507AA5F5740CAD2C636D508D6C5C389C30C960D99F307094A4AD72A50A8F'
}
foreach ($file in $presentation.Keys) {
    if ((Get-FileHash -LiteralPath (Join-Path $root "docs/assets/$file")).Hash -cne $presentation[$file]) {
        throw "Review the updated repository artwork and export evidence for $file."
    }
}
$export = Get-Content -LiteralPath (Join-Path $root 'docs/assets/social-preview.provenance.json') -Raw | ConvertFrom-Json
if ($export.source -cne 'docs/assets/hero.svg' -or $export.sourceSha256 -cne $presentation['hero.svg'] -or
    $export.output -cne 'docs/assets/social-preview.png' -or $export.outputSha256 -cne $presentation['social-preview.png']) {
    throw 'The social preview and hero are not bound by the recorded export.'
}

Write-Information -InformationAction Continue 'PASS canonical GPLv3, GPL-3.0-only metadata, disclosures, audio bank, guide and social preview provenance.'
$global:LASTEXITCODE = 0
