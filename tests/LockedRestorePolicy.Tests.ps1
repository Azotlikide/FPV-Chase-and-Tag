[CmdletBinding()]
param()

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$projectRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$build = Get-Content -LiteralPath (Join-Path $projectRoot 'tools/build.ps1') -Raw
$package = Get-Content -LiteralPath (Join-Path $projectRoot 'tools/package-app.ps1') -Raw
$ci = Get-Content -LiteralPath (Join-Path $projectRoot '.github/workflows/ci.yml') -Raw
$networkingProject = Get-Content -LiteralPath (Join-Path $projectRoot 'src/FPVChaseAndTag.Networking/FPVChaseAndTag.Networking.csproj') -Raw

if ($build.IndexOf("'-p:RestoreLockedMode=true'", [StringComparison]::Ordinal) -lt 0) {
    throw 'The solution build must restore external packages in locked mode.'
}
if ($package.IndexOf('--locked-mode', [StringComparison]::Ordinal) -lt 0) {
    throw 'The application package build must restore external packages in locked mode.'
}
if ($networkingProject.IndexOf('<RestorePackagesWithLockFile>true</RestorePackagesWithLockFile>', [StringComparison]::Ordinal) -lt 0) {
    throw 'The networking dependency boundary must require a NuGet lock file.'
}
if (-not (Test-Path -LiteralPath (Join-Path $projectRoot 'src/FPVChaseAndTag.Networking/packages.lock.json') -PathType Leaf)) {
    throw 'The networking NuGet lock file is missing.'
}
foreach ($cleanMarker in @('git diff --exit-code', 'git status --porcelain --untracked-files=no')) {
    if ($ci.IndexOf($cleanMarker, [StringComparison]::Ordinal) -lt 0) {
        throw "CI is missing its post-test clean-tree marker: $cleanMarker"
    }
}

Write-Host 'Locked restore and clean-tree policy tests passed.'
