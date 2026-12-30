<#
.SYNOPSIS
Creates the cropped screenshots used by the lobby and HUD guide.

.DESCRIPTION
Reads deterministic full-frame UI previews, applies fixed pixel crops through
New-DesignQaCrop.ps1, validates every output dimension, and replaces only the
guide screenshot assets. The full-frame masters remain in the artifacts tree.

.EXAMPLE
./tools/render-ui-previews.ps1 -OutputDirectory ./artifacts/readme-preview-masters
./tools/prepare-readme-assets.ps1
#>

[CmdletBinding()]
param(
    [string] $PreviewRoot,

    [string] $OutputRoot
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$projectRoot = [System.IO.Path]::GetFullPath((Split-Path -Parent $PSScriptRoot))
if ([string]::IsNullOrWhiteSpace($PreviewRoot)) {
    $PreviewRoot = Join-Path $projectRoot 'artifacts\readme-preview-masters'
}
if ([string]::IsNullOrWhiteSpace($OutputRoot)) {
    $OutputRoot = Join-Path $projectRoot 'docs\assets\screenshots'
}

$previewRootPath = [System.IO.Path]::GetFullPath($PreviewRoot)
$outputRootPath = [System.IO.Path]::GetFullPath($OutputRoot)
$cropScript = Join-Path $PSScriptRoot 'New-DesignQaCrop.ps1'

if (-not (Test-Path -LiteralPath $cropScript -PathType Leaf)) {
    throw "Crop helper is missing: $cropScript"
}

$crops = @(
    [pscustomobject]@{
        Source = 'overlay-hud-victory.png'
        Output = 'result-victory.png'
        X = 474
        Y = 230
        Width = 652
        Height = 441
    }
    [pscustomobject]@{
        Source = 'overlay-hud-defeat.png'
        Output = 'result-defeat.png'
        X = 474
        Y = 202
        Width = 652
        Height = 497
    }
    [pscustomobject]@{
        Source = 'overlay-hud-running.png'
        Output = 'hud-leaderboard.png'
        X = 10
        Y = 10
        Width = 352
        Height = 124
    }
    [pscustomobject]@{
        Source = 'overlay-hud-running.png'
        Output = 'hud-timer.png'
        X = 584
        Y = 10
        Width = 252
        Height = 76
    }
    [pscustomobject]@{
        Source = 'overlay-hud-running.png'
        Output = 'hud-players.png'
        X = 1354
        Y = 10
        Width = 236
        Height = 124
    }
    [pscustomobject]@{
        Source = 'overlay-hud-running.png'
        Output = 'hud-role.png'
        X = 836
        Y = 10
        Width = 180
        Height = 76
    }
)

$requiredSources = $crops.Source | Sort-Object -Unique
foreach ($sourceName in $requiredSources) {
    $sourcePath = Join-Path $previewRootPath $sourceName
    if (-not (Test-Path -LiteralPath $sourcePath -PathType Leaf)) {
        throw "Guide preview master is missing: $sourcePath. Generate deterministic UI previews first with tools/render-ui-previews.ps1."
    }
}

$stagingRoot = Join-Path ([System.IO.Path]::GetTempPath()) ("FPVChaseAndTag-readme-assets-{0}" -f [System.Guid]::NewGuid().ToString('N'))
[System.IO.Directory]::CreateDirectory($stagingRoot) | Out-Null

try {
    foreach ($definition in $crops) {
        $sourcePath = Join-Path $previewRootPath $definition.Source
        $stagedPath = Join-Path $stagingRoot $definition.Output
        & $cropScript `
            -InputPath $sourcePath `
            -OutputPath $stagedPath `
            -X $definition.X `
            -Y $definition.Y `
            -Width $definition.Width `
            -Height $definition.Height
    }

    Add-Type -AssemblyName System.Drawing
    foreach ($definition in $crops) {
        $stagedPath = Join-Path $stagingRoot $definition.Output
        $image = [System.Drawing.Bitmap]::FromFile($stagedPath)
        try {
            if ($image.Width -ne $definition.Width -or $image.Height -ne $definition.Height) {
                throw "Unexpected crop size for $($definition.Output): $($image.Width)x$($image.Height)."
            }
        }
        finally {
            $image.Dispose()
        }
    }

    [System.IO.Directory]::CreateDirectory($outputRootPath) | Out-Null
    foreach ($definition in $crops) {
        $stagedPath = Join-Path $stagingRoot $definition.Output
        $destinationPath = Join-Path $outputRootPath $definition.Output
        Copy-Item -LiteralPath $stagedPath -Destination $destinationPath -Force
        Write-Host "Prepared $destinationPath"
    }

}
finally {
    if (Test-Path -LiteralPath $stagingRoot -PathType Container) {
        Get-ChildItem -LiteralPath $stagingRoot -File | Remove-Item -Force
        Remove-Item -LiteralPath $stagingRoot -Force
    }
}
