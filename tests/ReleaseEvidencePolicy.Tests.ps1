[CmdletBinding()]
param()

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$projectRoot = [IO.Path]::GetFullPath((Split-Path -Parent $PSScriptRoot))
$testRoot = [IO.Path]::GetFullPath((Join-Path $projectRoot "artifacts\tests\release-evidence-policy-$PID"))
if (-not $testRoot.StartsWith($projectRoot + [IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase)) {
    throw "Refusing to create a release-evidence fixture outside the repository: $testRoot"
}

if (Test-Path -LiteralPath $testRoot -PathType Container) {
    Remove-Item -LiteralPath $testRoot -Recurse -Force
}
foreach ($directory in @('tests', 'build', 'docs', 'dist')) {
    New-Item -ItemType Directory -Path (Join-Path $testRoot $directory) -Force | Out-Null
}
Copy-Item -LiteralPath (Join-Path $projectRoot 'tests\ReleaseEvidence.Tests.ps1') `
    -Destination (Join-Path $testRoot 'tests\ReleaseEvidence.Tests.ps1')

$version = '9.8.7'
$zipName = "FPVChaseAndTag-$version-win-x64.zip"
$zipPath = Join-Path $testRoot "dist\$zipName"
[IO.File]::WriteAllBytes($zipPath, [byte[]](0..63))
$length = (Get-Item -LiteralPath $zipPath).Length
$sha256 = (Get-FileHash -LiteralPath $zipPath -Algorithm SHA256).Hash

$versionDocument = @"
<Project>
  <PropertyGroup>
    <FPVCTApplicationVersion>$version</FPVCTApplicationVersion>
  </PropertyGroup>
</Project>
"@
[IO.File]::WriteAllText(
    (Join-Path $testRoot 'build\Version.props'),
    $versionDocument,
    [Text.UTF8Encoding]::new($false))

function Write-FixtureEvidence {
    param(
        [Parameter(Mandatory)]
        [string] $Sha256,

        [switch] $Published
    )

    $englishLength = $length.ToString('N0', [Globalization.CultureInfo]::GetCultureInfo('en-US'))
    $heading = if ($Published) {
        "Published ``$version`` — fixture"
    }
    else {
        "``$version`` candidate — fixture"
    }
    $english = @"
# Validation

## $heading

- unsigned local portable package: $englishLength-byte ZIP with SHA-256 ``$Sha256``;

## Limitations
Local fixture.
"@
    [IO.File]::WriteAllText(
        (Join-Path $testRoot 'docs\validation.md'),
        $english,
        [Text.UTF8Encoding]::new($false))
}

$shell = Join-Path $PSHOME 'pwsh.exe'
if (-not (Test-Path -LiteralPath $shell -PathType Leaf)) {
    $shell = (Get-Process -Id $PID).Path
}
$guard = Join-Path $testRoot 'tests\ReleaseEvidence.Tests.ps1'

function Invoke-FixtureGuard {
    $previousErrorActionPreference = $ErrorActionPreference
    try {
        # Windows PowerShell 5.1 converts a child process' expected stderr into
        # a NativeCommandError when the caller uses Stop. Keep the bounded
        # negative fixture observable instead of aborting the policy test.
        $ErrorActionPreference = 'Continue'
        $output = & $shell -NoProfile -NonInteractive -File $guard -RequirePackage 2>&1
        $exitCode = $LASTEXITCODE
    }
    finally {
        $ErrorActionPreference = $previousErrorActionPreference
    }
    [pscustomobject]@{
        ExitCode = $exitCode
        Output = ($output -join [Environment]::NewLine)
    }
}

Write-FixtureEvidence -Sha256 $sha256
$valid = Invoke-FixtureGuard
if ($valid.ExitCode -ne 0 -or
    $valid.Output.IndexOf('PASS release evidence', [StringComparison]::Ordinal) -lt 0) {
    throw "The matching canonical release-evidence fixture did not pass: $($valid.Output)"
}

Write-FixtureEvidence -Sha256 $sha256 -Published
$published = Invoke-FixtureGuard
if ($published.ExitCode -ne 0 -or
    $published.Output.IndexOf('PASS release evidence', [StringComparison]::Ordinal) -lt 0) {
    throw "The matching published release-evidence fixture did not pass: $($published.Output)"
}

Write-FixtureEvidence -Sha256 ('0' * 64)
$incorrectProof = Invoke-FixtureGuard
if ($incorrectProof.ExitCode -eq 0 -or
    $incorrectProof.Output.IndexOf('does not match its canonical public evidence', [StringComparison]::Ordinal) -lt 0) {
    throw 'The release-evidence guard did not reject an incorrect canonical SHA-256 proof.'
}

Write-FixtureEvidence -Sha256 $sha256
[IO.File]::WriteAllBytes($zipPath, [byte[]](0..64))
$packageDrift = Invoke-FixtureGuard
if ($packageDrift.ExitCode -eq 0 -or
    $packageDrift.Output.IndexOf('does not match its canonical public evidence', [StringComparison]::Ordinal) -lt 0) {
    throw 'The release-evidence guard did not reject a changed package with a reused version.'
}

$previewVersion = "$version-preview.1"
$previewVersionDocument = @"
<Project>
  <PropertyGroup>
    <FPVCTApplicationVersion>$previewVersion</FPVCTApplicationVersion>
  </PropertyGroup>
</Project>
"@
[IO.File]::WriteAllText(
    (Join-Path $testRoot 'build\Version.props'),
    $previewVersionDocument,
    [Text.UTF8Encoding]::new($false))
$preview = Invoke-FixtureGuard
if ($preview.ExitCode -ne 0 -or
    $preview.Output.IndexOf('is explicitly prerelease', [StringComparison]::Ordinal) -lt 0) {
    throw "The release-evidence guard did not isolate development evidence from immutable releases: $($preview.Output)"
}

Remove-Item -LiteralPath $testRoot -Recurse -Force
Write-Host 'PASS release evidence policy: stable proof remains strict and explicit prerelease development versions stay isolated.'
$global:LASTEXITCODE = 0
