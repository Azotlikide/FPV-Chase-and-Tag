[CmdletBinding()]
param(
    [Parameter(Mandatory)]
    [string] $Path,

    [ValidateRange(0, 255)] [int] $MinimumRed = 0,
    [ValidateRange(0, 255)] [int] $MaximumRed = 255,
    [ValidateRange(0, 255)] [int] $MinimumGreen = 0,
    [ValidateRange(0, 255)] [int] $MaximumGreen = 255,
    [ValidateRange(0, 255)] [int] $MinimumBlue = 0,
    [ValidateRange(0, 255)] [int] $MaximumBlue = 255,
    [ValidateRange(0, 255)] [int] $MinimumAlpha = 1,
    [ValidateRange(0, 255)] [int] $MaximumAlpha = 255
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing

if ($MinimumRed -gt $MaximumRed -or
    $MinimumGreen -gt $MaximumGreen -or
    $MinimumBlue -gt $MaximumBlue -or
    $MinimumAlpha -gt $MaximumAlpha) {
    throw 'Every minimum channel value must be less than or equal to its maximum.'
}

$resolvedPath = (Resolve-Path -LiteralPath $Path).Path
$bitmap = [System.Drawing.Bitmap]::new($resolvedPath)
try {
    $minimumX = $bitmap.Width
    $maximumX = -1
    $minimumY = $bitmap.Height
    $maximumY = -1
    [long] $count = 0
    [double] $sumX = 0
    [double] $sumY = 0

    for ($y = 0; $y -lt $bitmap.Height; $y++) {
        for ($x = 0; $x -lt $bitmap.Width; $x++) {
            $pixel = $bitmap.GetPixel($x, $y)
            if ($pixel.R -lt $MinimumRed -or $pixel.R -gt $MaximumRed -or
                $pixel.G -lt $MinimumGreen -or $pixel.G -gt $MaximumGreen -or
                $pixel.B -lt $MinimumBlue -or $pixel.B -gt $MaximumBlue -or
                $pixel.A -lt $MinimumAlpha -or $pixel.A -gt $MaximumAlpha) {
                continue
            }

            $count++
            $sumX += $x
            $sumY += $y
            $minimumX = [Math]::Min($minimumX, $x)
            $maximumX = [Math]::Max($maximumX, $x)
            $minimumY = [Math]::Min($minimumY, $y)
            $maximumY = [Math]::Max($maximumY, $y)
        }
    }

    if ($count -eq 0) {
        throw 'No pixel matched the requested channel bounds.'
    }

    [ordered]@{
        path = $resolvedPath
        bitmap = [ordered]@{ width = $bitmap.Width; height = $bitmap.Height }
        pixels = $count
        bounds = [ordered]@{
            minimumX = $minimumX
            maximumX = $maximumX
            minimumY = $minimumY
            maximumY = $maximumY
            width = $maximumX - $minimumX + 1
            height = $maximumY - $minimumY + 1
            centerX = ($minimumX + $maximumX) / 2d
            centerY = ($minimumY + $maximumY) / 2d
        }
        centroid = [ordered]@{
            x = [Math]::Round($sumX / $count, 3)
            y = [Math]::Round($sumY / $count, 3)
        }
    } | ConvertTo-Json -Depth 4
}
finally {
    $bitmap.Dispose()
}
