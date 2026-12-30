#requires -Version 7.4
[CmdletBinding()]
param(
    [string] $Configuration = 'Release'
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$projectRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
[xml]$versionProps = Get-Content -LiteralPath (Join-Path $projectRoot 'build/Version.props') -Raw
$version = [string]$versionProps.Project.PropertyGroup.FPVCTApplicationVersion
if ($version -notmatch '^[0-9]+\.[0-9]+\.[0-9]+(?:-[0-9A-Za-z.-]+)?$') {
    throw 'The application version is invalid.'
}

$toolVersion = '4.1.4'
$toolSha256 = '9BA208CBEC21C93B6D1BA01F50681A47D9D14D302F59B33E505B220B89AA0363'
$toolBytes = 80520136L
$toolRoot = Join-Path $projectRoot "artifacts/tools/sbom-tool-$toolVersion"
$toolPath = Join-Path $toolRoot 'sbom-tool-win-x64.exe'
$toolUri = "https://github.com/microsoft/sbom-tool/releases/download/v$toolVersion/sbom-tool-win-x64.exe"
$buildDrop = Join-Path $projectRoot "artifacts/package/app-$version/publish"
$buildComponents = Join-Path $projectRoot 'src'
$temporaryOutput = Join-Path $projectRoot ("artifacts/sbom/" + [Guid]::NewGuid().ToString('N'))
$distRoot = Join-Path $projectRoot 'dist'
$finalSbom = Join-Path $distRoot "FPVChaseAndTag-$version.spdx.json"

foreach ($path in @($toolRoot, $toolPath, $buildDrop, $buildComponents, $temporaryOutput, $distRoot, $finalSbom)) {
    $fullPath = [IO.Path]::GetFullPath($path)
    if (-not $fullPath.StartsWith($projectRoot + [IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase)) {
        throw "Refusing to generate an SBOM outside the repository: $fullPath"
    }
}
if (-not (Test-Path -LiteralPath $buildDrop -PathType Container)) {
    throw 'The published application directory is missing. Run tools/package-app.ps1 first.'
}
if (Test-Path -LiteralPath $finalSbom) {
    throw 'The release SBOM already exists; refusing to overwrite it.'
}

[IO.Directory]::CreateDirectory($toolRoot) | Out-Null
if (Test-Path -LiteralPath $toolPath -PathType Leaf) {
    $toolInfo = Get-Item -LiteralPath $toolPath
    $toolHash = (Get-FileHash -LiteralPath $toolPath -Algorithm SHA256).Hash
    if ($toolInfo.Length -ne $toolBytes -or $toolHash -ne $toolSha256) {
        throw 'The cached Microsoft SBOM Tool does not match its pinned release fingerprint.'
    }
}
else {
    $temporaryTool = Join-Path $toolRoot ('.download-' + [Guid]::NewGuid().ToString('N') + '.tmp')
    try {
        Invoke-WebRequest `
            -Uri $toolUri `
            -OutFile $temporaryTool `
            -MaximumRedirection 5 `
            -TimeoutSec 300
        $download = Get-Item -LiteralPath $temporaryTool
        $downloadHash = (Get-FileHash -LiteralPath $temporaryTool -Algorithm SHA256).Hash
        if ($download.Length -ne $toolBytes -or $downloadHash -ne $toolSha256) {
            throw 'The downloaded Microsoft SBOM Tool failed its pinned size or SHA-256 check.'
        }
        Move-Item -LiteralPath $temporaryTool -Destination $toolPath
    }
    finally {
        if (Test-Path -LiteralPath $temporaryTool -PathType Leaf) {
            Remove-Item -LiteralPath $temporaryTool -Force
        }
    }
}

try {
    [IO.Directory]::CreateDirectory($temporaryOutput) | Out-Null
    & $toolPath generate `
        -b $buildDrop `
        -bc $buildComponents `
        -pn FPVChaseAndTag `
        -pv $version `
        -ps 'FPV Chase & Tag contributors' `
        -nsb 'https://github.com/Azotlikide/FPV-Chase-and-Tag' `
        -m $temporaryOutput `
        -cd '--DirectoryExclusionList **/bin/**'
    if ($LASTEXITCODE -ne 0) {
        throw "Microsoft SBOM Tool generation failed with exit code $LASTEXITCODE."
    }

    $generatedSbom = Join-Path $temporaryOutput '_manifest/spdx_2.2/manifest.spdx.json'
    if (-not (Test-Path -LiteralPath $generatedSbom -PathType Leaf)) {
        throw 'Microsoft SBOM Tool did not create the expected SPDX 2.2 manifest.'
    }
    $sbomText = Get-Content -LiteralPath $generatedSbom -Raw
    $sbom = $sbomText | ConvertFrom-Json
    if ($sbom.spdxVersion -ne 'SPDX-2.2' -or
        [string]$sbom.name -notmatch 'FPVChaseAndTag') {
        throw 'The generated release SBOM has unexpected identity fields.'
    }
    $packageNames = @($sbom.packages | ForEach-Object { [string]$_.name })
    foreach ($requiredPackage in @('GameNetworkingSockets.Net', 'GameNetworkingSockets.Net.Certificates')) {
        if ($packageNames -notcontains $requiredPackage) {
            throw "The generated release SBOM omitted the locked dependency: $requiredPackage"
        }
    }
    $windowsSeparator = [char]92
    $windowsUsersPath = 'C:' + $windowsSeparator + 'Users' + $windowsSeparator
    $jsonEscapedWindowsUsersPath = ($windowsUsersPath | ConvertTo-Json -Compress).Trim('"')
    foreach ($privatePathMarker in @($jsonEscapedWindowsUsersPath, 'D:\\a\\', '/home/runner/')) {
        if ($sbomText.IndexOf($privatePathMarker, [StringComparison]::OrdinalIgnoreCase) -ge 0) {
            throw 'The generated release SBOM contains a runner-local path.'
        }
    }

    [IO.Directory]::CreateDirectory($distRoot) | Out-Null
    Copy-Item -LiteralPath $generatedSbom -Destination $finalSbom
}
finally {
    if (Test-Path -LiteralPath $temporaryOutput -PathType Container) {
        Remove-Item -LiteralPath $temporaryOutput -Recurse -Force
    }
}

$finalHash = (Get-FileHash -LiteralPath $finalSbom -Algorithm SHA256).Hash
Write-Host "PASS release SBOM: $finalSbom"
Write-Host "SHA256=$finalHash"
