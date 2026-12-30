[CmdletBinding()]
param(
    [switch] $RequirePackage
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$root = [IO.Path]::GetFullPath((Split-Path -Parent $PSScriptRoot))
[xml] $versionProps = Get-Content -LiteralPath (Join-Path $root 'build\Version.props') -Raw
$version = [string] $versionProps.Project.PropertyGroup.FPVCTApplicationVersion
$applicationVersionPattern = '^(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)(?:-[0-9A-Za-z][0-9A-Za-z.-]{0,63})?$'
if ($version -notmatch $applicationVersionPattern) {
    throw "The application version is invalid: $version"
}
if ($version.Contains('-', [StringComparison]::Ordinal)) {
    Write-Host "PASS release evidence: development version $version is explicitly prerelease; immutable release evidence remains scoped to stable versions."
    $global:LASTEXITCODE = 0
    return
}

function Read-DocumentedPackageEvidence {
    param(
        [Parameter(Mandatory)]
        [string] $Path
    )

    $content = Get-Content -LiteralPath $Path -Raw
    $escapedVersion = [regex]::Escape($version)
    $currentSectionPattern = ('^##\s+(?:`(?<version>{0})`\s+candidate|Published\s+`(?<version>{0})`)[^\r\n]*\r?\n(?<body>.*?)(?=^##\s|\z)' -f $escapedVersion)
    $currentSectionMatches = [regex]::Matches(
        $content,
        $currentSectionPattern,
        [Text.RegularExpressions.RegexOptions]::Multiline -bor
            [Text.RegularExpressions.RegexOptions]::Singleline -bor
            [Text.RegularExpressions.RegexOptions]::CultureInvariant)
    if ($currentSectionMatches.Count -ne 1) {
        throw 'Canonical English validation must contain exactly one current candidate or published section.'
    }

    $currentSection = $currentSectionMatches[0]
    $documentedVersion = $currentSection.Groups['version'].Value
    if ($documentedVersion -ne $version) {
        throw "Canonical English validation documents $documentedVersion, but build/Version.props declares $version."
    }

    $evidencePattern = '(?<length>[0-9][0-9,]*)-byte\s+ZIP\s+with\s+SHA-256\s+`(?<sha256>[A-Fa-f0-9]{64})`'
    $evidenceMatches = [regex]::Matches(
        $currentSection.Groups['body'].Value,
        $evidencePattern,
        [Text.RegularExpressions.RegexOptions]::CultureInvariant)
    if ($evidenceMatches.Count -eq 0 -and
        $currentSection.Groups['body'].Value.Contains('Package checksum pending the verified release workflow.', [StringComparison]::Ordinal)) {
        return [pscustomobject]@{
            Version = $documentedVersion
            Length = $null
            Sha256 = $null
        }
    }
    if ($evidenceMatches.Count -ne 1) {
        throw 'The current release section must contain exactly one canonical ZIP size and SHA-256 proof, or the explicit pending-workflow marker.'
    }

    $lengthDigits = [regex]::Replace($evidenceMatches[0].Groups['length'].Value, '[^0-9]', '')
    [long] $length = 0
    if (-not [long]::TryParse(
            $lengthDigits,
            [Globalization.NumberStyles]::None,
            [Globalization.CultureInfo]::InvariantCulture,
            [ref] $length) -or
        $length -le 0) {
        throw 'The documented package length is invalid.'
    }

    $sha256 = $evidenceMatches[0].Groups['sha256'].Value.ToUpperInvariant()
    if ($sha256 -notmatch '^[A-F0-9]{64}$') {
        throw 'The documented package SHA-256 is invalid.'
    }

    [pscustomobject]@{
        Version = $documentedVersion
        Length = $length
        Sha256 = $sha256
    }
}

$evidence = Read-DocumentedPackageEvidence -Path (Join-Path $root 'docs\validation.md')
if ($RequirePackage -and $null -eq $evidence.Sha256) {
    throw 'The current candidate has no recorded package checksum; the release workflow must generate and verify its own checksum before publication.'
}

$zip = Join-Path $root "dist\FPVChaseAndTag-$version-win-x64.zip"
if ($RequirePackage -and (Test-Path -LiteralPath $zip -PathType Leaf)) {
    $package = Get-Item -LiteralPath $zip
    $actualSha256 = (Get-FileHash -LiteralPath $zip -Algorithm SHA256).Hash.ToUpperInvariant()
    if ($package.Length -ne $evidence.Length -or
        $actualSha256 -ne $evidence.Sha256) {
        throw "The current $version ZIP does not match its canonical public evidence. Increment the version or update the observed size and SHA-256 proof before release."
    }
}
elseif ($RequirePackage) {
    throw "The required current-version package is missing: $zip"
}

$packageState = if ($RequirePackage) {
    'and the current ZIP matches it byte-for-byte'
}
elseif ($null -eq $evidence.Sha256) {
    'with its package checksum pending the verified release workflow'
}
else {
    'as a local observation; no toolchain-specific ZIP comparison was requested'
}
Write-Host "PASS release evidence: the canonical English release section documents $version $packageState."
$global:LASTEXITCODE = 0
