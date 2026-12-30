#requires -Version 7.4
[CmdletBinding()]
param()

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$projectRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$testRoot = Join-Path $projectRoot ('artifacts/test-tmp/deterministic-zip-' + [Guid]::NewGuid().ToString('N'))
$source = Join-Path $testRoot 'source'
$archiveOne = Join-Path $testRoot 'one.zip'
$archiveTwo = Join-Path $testRoot 'two.zip'

try {
    [IO.Directory]::CreateDirectory((Join-Path $source 'nested')) | Out-Null
    [IO.File]::WriteAllText((Join-Path $source 'alpha.txt'), "alpha`n", [Text.UTF8Encoding]::new($false))
    [IO.File]::WriteAllText((Join-Path $source 'nested/beta.txt'), "beta`n", [Text.UTF8Encoding]::new($false))
    [IO.File]::WriteAllText((Join-Path $source 'desktop.ini'), "[ViewState]`r`nFolderType=Generic`r`n", [Text.UnicodeEncoding]::new($false, $true))

    & (Join-Path $projectRoot 'tools/new-deterministic-zip.ps1') `
        -SourceDirectory $source `
        -DestinationPath $archiveOne `
        -RootFolderName 'FPV Chase & Tag'

    foreach ($file in Get-ChildItem -LiteralPath $source -File -Recurse) {
        $file.LastWriteTimeUtc = [DateTime]::UtcNow.AddDays(-([Math]::Abs($file.Name.GetHashCode()) % 30))
    }
    & (Join-Path $projectRoot 'tools/new-deterministic-zip.ps1') `
        -SourceDirectory $source `
        -DestinationPath $archiveTwo `
        -RootFolderName 'FPV Chase & Tag'

    $hashOne = (Get-FileHash -LiteralPath $archiveOne -Algorithm SHA256).Hash
    $hashTwo = (Get-FileHash -LiteralPath $archiveTwo -Algorithm SHA256).Hash
    if ($hashOne -ne $hashTwo) {
        throw 'Identical bytes with different source timestamps produced different ZIPs.'
    }

    Add-Type -AssemblyName System.IO.Compression.FileSystem
    $archive = [IO.Compression.ZipFile]::OpenRead($archiveOne)
    try {
        $names = @($archive.Entries | ForEach-Object FullName)
        $expected = @(
            'FPV Chase & Tag/',
            'FPV Chase & Tag/alpha.txt',
            'FPV Chase & Tag/desktop.ini',
            'FPV Chase & Tag/nested/beta.txt'
        )
        if ([string]::Join('|', $names) -ne [string]::Join('|', $expected)) {
            throw 'Deterministic ZIP entries are not in ordinal path order.'
        }
        foreach ($entry in $archive.Entries) {
            if ($entry.LastWriteTime.Year -ne 2000 -or
                $entry.LastWriteTime.Month -ne 1 -or
                $entry.LastWriteTime.Day -ne 1 -or
                $entry.LastWriteTime.Hour -ne 0 -or
                $entry.LastWriteTime.Minute -ne 0 -or
                $entry.LastWriteTime.Second -ne 0) {
                throw "ZIP entry timestamp is not normalized: $($entry.FullName)"
            }
        }
        $desktop = $archive.GetEntry('FPV Chase & Tag/desktop.ini')
        if (($desktop.ExternalAttributes -band [int][IO.FileAttributes]::Hidden) -eq 0 -or
            ($desktop.ExternalAttributes -band [int][IO.FileAttributes]::System) -eq 0) {
            throw 'desktop.ini lost its required Hidden/System ZIP metadata.'
        }
    }
    finally {
        $archive.Dispose()
    }

    Write-Host "Deterministic ZIP tests passed: $hashOne"
}
finally {
    if (Test-Path -LiteralPath $testRoot -PathType Container) {
        Remove-Item -LiteralPath $testRoot -Recurse -Force
    }
}
