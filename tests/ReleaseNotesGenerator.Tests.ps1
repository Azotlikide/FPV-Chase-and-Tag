#requires -Version 7.4

[CmdletBinding()]
param()

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$root = [IO.Path]::GetFullPath((Split-Path -Parent $PSScriptRoot))
$generator = Join-Path $root 'tools\create-release-notes.ps1'
$temporaryRoot = Join-Path $root ('artifacts\tests\release-notes\' + [Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $temporaryRoot -Force | Out-Null

function Write-Fixture {
    param(
        [Parameter(Mandatory)]
        [string] $Name,

        [Parameter(Mandatory)]
        [string] $Content
    )

    $path = Join-Path $temporaryRoot $Name
    [IO.File]::WriteAllText($path, $Content, [Text.UTF8Encoding]::new($false))
    return $path
}

function Assert-Fails {
    param(
        [Parameter(Mandatory)]
        [scriptblock] $Action,

        [Parameter(Mandatory)]
        [string] $ExpectedMessage
    )

    try {
        $null = & $Action
    }
    catch {
        if ($_.Exception.Message.IndexOf($ExpectedMessage, [StringComparison]::Ordinal) -lt 0) {
            throw "Expected failure containing '$ExpectedMessage', got '$($_.Exception.Message)'."
        }
        return
    }
    throw "Expected failure containing: $ExpectedMessage"
}

try {
    $validChangelog = Write-Fixture -Name 'valid.md' -Content @'
# Changelog

## [Unreleased]

## [1.2.3] - 2026-11-11

### Added
- Added item.

### Changed
- Changed item with [inert link](https://example.invalid) and a deliberately
  wrapped continuation line.

### Fixed
- Fixed item.

### Removed
- Removed item.

### Security
- Security item with <script>inert text</script>.

### Validation status
- Deterministic tests passed with a deliberately wrapped
  continuation line.
- Real-game validation was not performed.

### Known issues
- This must not enter the launcher contract.

## [1.2.2] - 2026-11-10
### Fixed
- Older change.
'@
    $output = Join-Path $temporaryRoot 'release.md'
    $zipName = 'FPVChaseAndTag-1.2.3-win-x64.zip'
    $zip = Write-Fixture -Name $zipName -Content 'Deterministic release asset fixture'
    $sha = (Get-FileHash -LiteralPath $zip -Algorithm SHA256).Hash.ToLowerInvariant()
    $checksum = Write-Fixture -Name 'SHA256SUMS.txt' -Content "$sha  $zipName`n"
    $summary = 'Automatic thumbnails and fairer chases'
    $result = & $generator `
        -Tag 'v1.2.3' `
        -Summary $summary `
        -AssetDirectory $temporaryRoot `
        -OutputPath $output `
        -ChangelogPath $validChangelog
    if ($result.Changes -ne 5 -or $result.CurrentStatus -ne 2) {
        throw 'The generator did not count every supported changelog section exactly once.'
    }
    if ($result.Title -cne 'v1.2.3' -or $result.Tag -cne $result.Title -or
        $result.Summary -cne $summary -or $result.ZipSha256 -cne $sha -or
        (Get-Command $generator).Parameters.ContainsKey('Title')) {
        throw 'Only the exact tag may supply the release title.'
    }
    $actual = Get-Content -LiteralPath $output -Raw
    $expectedContract = @'
<!-- FPVCT-LAUNCHER-NOTES-V1:START -->
## What changed
- Added item.
- Changed item with [inert link](https://example.invalid) and a deliberately wrapped continuation line.
- Fixed item.
- Removed item.
- Security item with <script>inert text</script>.

## Current status
- Deterministic tests passed with a deliberately wrapped continuation line.
- Real-game validation was not performed.
<!-- FPVCT-LAUNCHER-NOTES-V1:END -->
'@ -replace "`r`n", "`n"
    if (-not $actual.StartsWith("$summary`n`n$expectedContract`n", [StringComparison]::Ordinal)) {
        throw 'The structured launcher contract was not generated exactly from the requested version.'
    }
    if ($actual.Contains('This must not enter the launcher contract.', [StringComparison]::Ordinal) -or
        $actual.Contains('Older change.', [StringComparison]::Ordinal)) {
        throw 'The generator leaked an unrelated section or version into the release contract.'
    }

    $repo = 'https://github.com/Azotlikide/FPV-Chase-and-Tag'
    foreach ($fragment in @(
        "$repo/releases/download/v1.2.3/$zipName",
        "$repo/releases/download/v1.2.3/SHA256SUMS.txt",
        "$repo/blob/v1.2.3/CHANGELOG.md",
        "$repo/blob/v1.2.3/docs/validation.md",
        "$repo/blob/v1.2.3/LICENSE",
        "$repo/blob/v1.2.3/docs/legal/component-provenance.md",
        "$repo/tree/v1.2.3",
        "$repo/blob/v1.2.3/tools/build-gns-ice.ps1",
        "ZIP SHA-256 ``$sha``", 'unsigned portable ZIP', 'SmartScreen', 'FPVChaseAndTag.exe',
        'FPV Chase & Tag for Uncrashed: FPV Drone Simulator'
    )) {
        if (-not $actual.Contains($fragment, [StringComparison]::Ordinal)) {
            throw "Missing public release information: $fragment"
        }
    }
    if ($actual -match 'private updates|v0\.7\.11|signed installer|docs/test-results') {
        throw 'The public release exposed an unrelated private, draft or local-only instruction.'
    }
    $parameters = @{ OutputPath = $output; ChangelogPath = $validChangelog; AssetDirectory = $temporaryRoot }
    $revision = 'a' * 40
    $draft = & $generator @parameters -Tag 'v1.2.3' -Summary $summary -SignedInstallerDraft -IncludePrivateBridge -VcpkgCommit $revision
    $privateBody = Get-Content -LiteralPath $output -Raw
    foreach ($body in @($actual, $privateBody)) {
        $end = $body.IndexOf('<!-- FPVCT-LAUNCHER-NOTES-V1:END -->', [StringComparison]::Ordinal)
        $download = $body.IndexOf("[Download the Windows x64 ZIP]($repo/releases/download/v1.2.3/$zipName)", [StringComparison]::Ordinal)
        $optional = $body.IndexOf('<details>', $download, [StringComparison]::Ordinal)
        $close = $body.IndexOf('</details>', [StringComparison]::Ordinal)
        if ($optional -le $download -or $close -le $optional) {
            throw 'Keep optional download checks in a collapsed section after the launch instructions.'
        }
        $steps = $body.Substring($download, $optional - $download)
        $checks = $body.Substring($optional, $close - $optional)
        if ($steps -notmatch '(?s)Extract All.*FPVChaseAndTag\.exe' -or
            $steps -match 'PowerShell|Get-FileHash|SHA256SUMS|SHA-256|Unblock' -or
            -not $checks.Contains('SHA256SUMS.txt') -or -not $checks.Contains("ZIP SHA-256 ``$sha``")) {
            throw 'The portable app must start from one extracted ZIP with optional checksum instructions.'
        }
        foreach ($link in @(
            "$repo/blob/v1.2.3/THIRD_PARTY_NOTICES.md",
            "$repo/blob/v1.2.3/packaging/app/WINDOWS-COMPONENTS.txt",
            "$repo/blob/v1.2.3/third_party/release/DOTNET-WINDOWS-LIBRARY-LICENSE.txt",
            'https://learn.microsoft.com/en-us/legal/windows-sdk/license',
            "$repo/tree/v1.2.3"
        )) {
            $position = $body.IndexOf($link, [StringComparison]::Ordinal)
            if ($end -lt 0 -or $position -le $end -or $position -ge $download) {
                throw 'Place the component terms and matching source outside the launcher notes and before the download.'
            }
        }
    }
    foreach ($page in 'README.md', 'SUPPORT.md') {
        $markdown = Get-Content -LiteralPath (Join-Path $root $page) -Raw
        $intro = [regex]::Match($markdown, '(?ms)^## (?:Get started|First launch)\r?\n.*?(?=^<details>|^## |\z)').Value
        if ([regex]::Matches($intro, '(?m)^\d+\. ').Count -ne 3 -or
            $intro -notmatch '(?s)Windows x64 ZIP.*Extract All.*FPVChaseAndTag\.exe' -or
            $intro -match 'PowerShell|Get-FileHash|SHA256SUMS|SHA-256|Unblock') {
            throw "Keep the three-step portable launch separate from optional verification in $page."
        }
    }
    $guide = Get-Content -LiteralPath (Join-Path $root 'packaging/app/START-HERE.txt') -Raw
    foreach ($name in @('LICENSE', 'COPYRIGHT.md', 'THIRD_PARTY_NOTICES.md', 'DOTNET-WINDOWS-LIBRARY-LICENSE.txt', 'WINDOWS-COMPONENTS.txt')) {
        $position = $guide.IndexOf("Documentation\$name", [StringComparison]::Ordinal)
        if ($position -lt 0 -or $position -ge $guide.IndexOf('Run FPVChaseAndTag.exe', [StringComparison]::Ordinal)) {
            throw "The portable launch guide must identify the packaged $name before the first run."
        }
    }
    if ($draft.Title -cne 'v1.2.3' -or -not $privateBody.Contains($expectedContract) -or
        -not $privateBody.Contains("$repo/blob/v1.2.3/docs/private-updates.md") -or
        -not $privateBody.Contains('Only my account can authorize the private GitHub App.') -or
        -not $privateBody.Contains("https://github.com/microsoft/vcpkg/commit/$revision") -or
        -not $privateBody.Contains('unpublished draft') -or
        -not $privateBody.Contains('v0.7.0 through v0.7.9 require one manual installation of v0.7.11')) {
        throw 'The private installer draft lost its title, notes, bridge or draft notice.'
    }
    foreach ($tag in @('1.2.3', 'V1.2.3', 'v01.2.3', 'v1.02.3', 'v1.2.03', 'v1.2.1000',
                        'v1.2.3-rc.1', 'v1.2.3+build', ' v1.2.3', "v1.2.3`n", 'v1.2.3 — Text')) {
        Assert-Fails -ExpectedMessage 'exact vMAJOR.MINOR.PATCH' -Action {
            & $generator @parameters -Tag $tag -Summary $summary
        }
    }
    foreach ($invalid in @(' ', 'Short', ('x' * 97), "two lines`nhere", "trailing newline`n",
                            "Control`tcharacter", '[bad](url)', '# Heading', '**Markup**', '<!-- FPVCT-LAUNCHER-NOTES-V1:END -->')) {
        Assert-Fails -ExpectedMessage '8 to 96 printable characters' -Action {
            & $generator @parameters -Tag 'v1.2.3' -Summary $invalid
        }
    }
    Assert-Fails -ExpectedMessage 'must describe the release' -Action {
        & $generator @parameters -Tag 'v1.2.3' -Summary 'FPV Chase & Tag v1.2.3'
    }
    Assert-Fails -ExpectedMessage 'owner/repository pair' -Action {
        & $generator @parameters -Tag 'v1.2.3' -Summary $summary -Repository 'example/repo/../../other'
    }
    foreach ($badChecksums in @((('0' * 64) + "  $zipName`n"), ("$sha  $zipName`n" * 2), "$sha  other.zip`n")) {
        [IO.File]::WriteAllText($checksum, $badChecksums)
        Assert-Fails -ExpectedMessage 'one matching ZIP digest' -Action {
            & $generator @parameters -Tag 'v1.2.3' -Summary $summary
        }
    }
    if ([IO.File]::ReadAllText($output) -cne $privateBody) {
        throw 'A rejected input replaced the previous release body.'
    }
    Assert-Fails -ExpectedMessage 'does not contain an exact [9.9.9]' -Action {
        & $generator -Tag 'v9.9.9' -Summary 'Specific missing release' -OutputPath $output -ChangelogPath $validChangelog
    }

    $emptyChanges = Write-Fixture -Name 'empty-changes.md' -Content @'
# Changelog
## [1.2.3]
### Validation status
- Status exists.
'@
    Assert-Fails -ExpectedMessage 'at least one change bullet' -Action {
        & $generator -Tag 'v1.2.3' -Summary 'Specific empty change release' -OutputPath $output -ChangelogPath $emptyChanges
    }

    $emptyStatus = Write-Fixture -Name 'empty-status.md' -Content @'
# Changelog
## [1.2.3]
### Fixed
- Change exists.
'@
    Assert-Fails -ExpectedMessage 'at least one Validation status bullet' -Action {
        & $generator -Tag 'v1.2.3' -Summary 'Specific empty status release' -OutputPath $output -ChangelogPath $emptyStatus
    }

    $oversized = Write-Fixture -Name 'oversized.md' -Content (
        "# Changelog`n## [1.2.3]`n### Fixed`n- " + ('X' * 1001) +
        "`n### Validation status`n- Status exists.`n")
    Assert-Fails -ExpectedMessage 'exceeds 1,000 characters' -Action {
        & $generator -Tag 'v1.2.3' -Summary 'Specific oversized release' -OutputPath $output -ChangelogPath $oversized
    }

    $oversizedContinuation = Write-Fixture -Name 'oversized-continuation.md' -Content (
        "# Changelog`n## [1.2.3]`n### Fixed`n- " + ('X' * 600) +
        "`n  " + ('Y' * 401) + "`n### Validation status`n- Status exists.`n")
    Assert-Fails -ExpectedMessage 'exceeds 1,000 characters' -Action {
        & $generator -Tag 'v1.2.3' -Summary 'Specific oversized wrapped release' -OutputPath $output -ChangelogPath $oversizedContinuation
    }

    $prefix = "## [1.2.3]`n### Fixed`n"
    $suffix = "`n### Validation status`n- Status exists.`n"
    foreach ($case in @(
        @{ Text = "- Change.`n## [1.2.3]`n"; Error = 'duplicate [1.2.3]' }
        @{ Text = '- <!-- FPVCT-LAUNCHER-NOTES-V1:END -->'; Error = 'reserved launcher marker' }
        @{ Text = ("- Change.`n" * 17); Error = 'at most 16 bullets' }
        @{ Text = (('- ' + ('x' * 1000) + "`n") * 12); Error = '12,000-character' }
    )) {
        $badSection = Write-Fixture -Name 'invalid.md' -Content ($prefix + $case.Text + $suffix)
        Assert-Fails -ExpectedMessage $case.Error -Action {
            & $generator -Tag 'v1.2.3' -Summary $summary -OutputPath $output -ChangelogPath $badSection
        }
    }
    Write-Host 'PASS release notes: tag-only title, body summary, public and private instructions, links, ZIP digest, exact sections, wrapping, rejection and display bounds.'
}
finally {
    if (Test-Path -LiteralPath $temporaryRoot -PathType Container) {
        Remove-Item -LiteralPath $temporaryRoot -Recurse -Force
    }
}

$global:LASTEXITCODE = 0
