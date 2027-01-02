[CmdletBinding()]
param(
    [Parameter(Mandatory)]
    [string] $Tag,

    [Parameter(Mandatory)]
    [string] $Summary,

    [Parameter(Mandatory)]
    [string] $OutputPath,

    [string] $ChangelogPath,

    [string] $AssetDirectory = (Join-Path $PSScriptRoot '../dist'),

    [string] $Repository = 'Azotlikide/FPV-Chase-and-Tag',

    [ValidatePattern('\A[0-9A-Fa-f]{40}\z')]
    [string] $VcpkgCommit,

    [switch] $SignedInstallerDraft,

    [switch] $IncludePrivateBridge
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$projectRoot = [System.IO.Path]::GetFullPath((Split-Path -Parent $PSScriptRoot))
if ($Tag -cnotmatch '\Av(?<version>(?:0|[1-9][0-9]{0,2})(?:\.(?:0|[1-9][0-9]{0,2})){2})\z') {
    throw 'Tag must use the exact vMAJOR.MINOR.PATCH form.'
}
$version = $Matches.version
if ($Repository -notmatch '\A[A-Za-z0-9][A-Za-z0-9-]{0,38}/[A-Za-z0-9_-][A-Za-z0-9._-]{0,99}\z') {
    throw 'Release links require a GitHub owner/repository pair.'
}
$normalizedSummary = $Summary.Trim()
if ($normalizedSummary.Length -lt 8 -or $Summary.Length -gt 96 -or
    $Summary -match '[\p{Cc}\p{Cf}\p{Zl}\p{Zp}<>\[\]`*]|^\s*(?:#|[-+]\s|\d+\.\s)' -or $normalizedSummary -notmatch '\p{L}') {
    throw 'Release summary must contain 8 to 96 printable characters on one plain-text line.'
}
if ($normalizedSummary -match '^(?:FPV Chase & Tag )?v?[0-9]+\.[0-9]+\.[0-9]+$') {
    throw 'Release summary must describe the release instead of repeating its version.'
}

$resolvedChangelogPath = if ([string]::IsNullOrWhiteSpace($ChangelogPath)) {
    Join-Path $projectRoot 'CHANGELOG.md'
}
else {
    [System.IO.Path]::GetFullPath($ChangelogPath)
}
$changelog = Get-Content -LiteralPath $resolvedChangelogPath -Raw
$headingPattern = "(?m)^## \[$([regex]::Escape($version))\](?: - [^\r\n]+)?\r?$"
$heading = [regex]::Match($changelog, $headingPattern)
if (-not $heading.Success) {
    throw "CHANGELOG.md does not contain an exact [$version] release section."
}
if ($heading.NextMatch().Success) {
    throw "CHANGELOG.md contains duplicate [$version] sections."
}
$sectionStart = $heading.Index + $heading.Length
$nextHeading = [regex]::new('(?m)^## \[').Match($changelog, $sectionStart)
$sectionEnd = if ($nextHeading.Success) { $nextHeading.Index } else { $changelog.Length }
$section = $changelog.Substring($sectionStart, $sectionEnd - $sectionStart)
if ($section -match 'FPVCT-LAUNCHER-NOTES-V1:|[\x00-\x08\x0B\x0C\x0E-\x1F\x7F-\x9F]') {
    throw 'Changelog contains a reserved launcher marker or control character.'
}

$changeHeadings = @('Added', 'Changed', 'Fixed', 'Removed', 'Security')
$changes = [System.Collections.Generic.List[string]]::new()
$currentStatus = [System.Collections.Generic.List[string]]::new()
$active = $null
$activeItemIndex = -1
foreach ($rawLine in ($section -split '\r?\n')) {
    $line = $rawLine.Trim()
    if ($line -match '^### (?<heading>[^#].*)$') {
        $activeItemIndex = -1
        if ($Matches.heading -in $changeHeadings) {
            $active = $changes
        }
        elseif ($Matches.heading -eq 'Validation status') {
            $active = $currentStatus
        }
        else {
            $active = $null
        }
        continue
    }
    if ($line -match '^- (?<item>.+)$' -and $null -ne $active) {
        $item = [regex]::Replace($Matches.item.Trim(), '\s+', ' ')
        if ($item.Length -gt 1000) {
            throw 'A launcher release-note item exceeds 1,000 characters.'
        }
        $active.Add($item)
        $activeItemIndex = $active.Count - 1
        continue
    }
    if ($null -ne $active -and $activeItemIndex -ge 0 -and
        $rawLine -match '^(?: {2,}|\t+)(?<continuation>\S.*)$') {
        $item = [regex]::Replace(
            ($active[$activeItemIndex] + ' ' + $Matches.continuation.Trim()),
            '\s+',
            ' ')
        if ($item.Length -gt 1000) {
            throw 'A launcher release-note item exceeds 1,000 characters.'
        }
        $active[$activeItemIndex] = $item
        continue
    }
    $activeItemIndex = -1
}
if ($changes.Count -eq 0) {
    throw "CHANGELOG.md [$version] must contain at least one change bullet."
}
if ($currentStatus.Count -eq 0) {
    throw "CHANGELOG.md [$version] must contain at least one Validation status bullet."
}
if ($changes.Count -gt 16 -or $currentStatus.Count -gt 16) {
    throw 'Launcher release-note sections support at most 16 bullets each.'
}
$noteCharacters = ($changes + $currentStatus | ForEach-Object Length | Measure-Object -Sum).Sum
if ($noteCharacters -gt 12000) {
    throw 'Launcher release notes exceed the 12,000-character display bound.'
}

$zipName = "FPVChaseAndTag-$version-win-x64.zip"
$zipPath = Join-Path $AssetDirectory $zipName
$checksumPath = Join-Path $AssetDirectory 'SHA256SUMS.txt'
$zip = Get-Item -LiteralPath $zipPath
if ($zip.Name -cne $zipName -or $zip.Length -le 0 -or $zip.Length -gt 512MB) {
    throw 'The versioned portable ZIP has an invalid name or size.'
}
$sha256 = (Get-FileHash -LiteralPath $zipPath -Algorithm SHA256).Hash.ToLowerInvariant()
$entries = @(Get-Content -LiteralPath $checksumPath | Where-Object { $_.EndsWith("  $zipName", [StringComparison]::Ordinal) })
if ($entries.Count -ne 1 -or $entries[0] -cne "$sha256  $zipName") {
    throw 'Expected one matching ZIP digest in SHA256SUMS.txt.'
}

$source = "https://github.com/$Repository/blob/$Tag"
$download = "https://github.com/$Repository/releases/download/$Tag"
$lines = [System.Collections.Generic.List[string]]::new()
$lines.Add($normalizedSummary)
$lines.Add('')
$lines.Add('<!-- FPVCT-LAUNCHER-NOTES-V1:START -->')
$lines.Add('## What changed')
foreach ($item in $changes) { $lines.Add("- $item") }
$lines.Add('')
$lines.Add('## Current status')
foreach ($item in $currentStatus) { $lines.Add("- $item") }
$lines.Add('<!-- FPVCT-LAUNCHER-NOTES-V1:END -->')
$lines.Add('')
$lines.Add('> [!WARNING]')
$lines.Add('> This release of FPV Chase & Tag for Uncrashed: FPV Drone Simulator is an unsigned portable ZIP. Windows may display a SmartScreen warning.')
$lines.Add('')
$lines.Add("**Before downloading** review the [Windows component notices]($source/THIRD_PARTY_NOTICES.md). External users and distributors must agree to the applicable [.NET Library terms]($source/third_party/release/DOTNET-WINDOWS-LIBRARY-LICENSE.txt) and [Windows SDK terms](https://learn.microsoft.com/en-us/legal/windows-sdk/license) for the Microsoft components. These terms do not restrict the [GPL rights in the project source]($source/LICENSE).")
$lines.Add('')
$lines.Add("[Source for $Tag](https://github.com/$Repository/tree/$Tag) · [Build and dependency information]($source/docs/legal/component-provenance.md) · [Native build script]($source/tools/build-gns-ice.ps1)")
$lines.Add("")
$lines.Add("The first launch asks you to review the [Windows component terms]($source/packaging/app/WINDOWS-COMPONENTS.txt). The [additional GPL permission]($source/COPYRIGHT.md#additional-permission-for-the-windows-build) covers the original project code in this combination.")
$lines.Add('')
$lines.Add("**[Download the Windows x64 ZIP]($download/$zipName)**")
$lines.Add('')
$lines.Add('Right-click the ZIP, choose **Extract All**, then double-click `FPVChaseAndTag.exe` in the extracted folder.')
$lines.Add('')
$lines.Add('<details>')
$lines.Add('<summary>Optional download checks</summary>')
$lines.Add('')
$lines.Add("[SHA256SUMS.txt]($download/SHA256SUMS.txt) · [Verification help]($source/SUPPORT.md#first-launch)")
$lines.Add('')
$lines.Add("ZIP SHA-256 ``$sha256``")
$lines.Add('')
$lines.Add('</details>')
$lines.Add('')
$lines.Add("[Changelog]($source/CHANGELOG.md) · [Validation evidence and limits]($source/docs/validation.md)")
if ($VcpkgCommit) {
    $lines.Add('')
    $lines.Add("[vcpkg revision ``$VcpkgCommit``](https://github.com/microsoft/vcpkg/commit/$VcpkgCommit)")
}
if ($SignedInstallerDraft) {
    $lines.Add('')
    $lines.Add('This unpublished draft also includes the signed installer for review.')
}
if ($IncludePrivateBridge) {
    $lines.Add('')
    $lines.Add("Only my account can authorize the private GitHub App. I can connect using a temporary browser code in **Settings → Application updates**. Other collaborators download releases manually. See [private updates]($source/docs/private-updates.md). Installations from v0.7.0 through v0.7.9 require one manual installation of v0.7.11 from the complete ZIP.")
}

$body = ($lines -join "`n") + "`n"
if ($body.Length -gt 16384) {
    throw 'The full release body exceeds the launcher input bound.'
}
$output = [System.IO.Path]::GetFullPath($OutputPath)
$parent = Split-Path -Parent $output
if (-not (Test-Path -LiteralPath $parent -PathType Container)) {
    New-Item -ItemType Directory -Path $parent -Force | Out-Null
}
[System.IO.File]::WriteAllText($output, $body, [System.Text.UTF8Encoding]::new($false))

[pscustomobject]@{
    Tag = $Tag
    Title = $Tag
    Summary = $normalizedSummary
    ZipSha256 = $sha256
    Changes = $changes.Count
    CurrentStatus = $currentStatus.Count
    OutputPath = $output
}
