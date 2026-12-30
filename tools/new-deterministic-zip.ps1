#requires -Version 7.4
[CmdletBinding()]
param(
    [Parameter(Mandatory)]
    [string] $SourceDirectory,

    [Parameter(Mandatory)]
    [string] $DestinationPath,

    [Parameter(Mandatory)]
    [string] $RootFolderName
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

if ([string]::IsNullOrWhiteSpace($RootFolderName) -or
    $RootFolderName.IndexOfAny([char[]]@('/', '\', ':')) -ge 0 -or
    $RootFolderName -in @('.', '..')) {
    throw 'The portable archive root folder name is unsafe.'
}

$source = (Resolve-Path -LiteralPath $SourceDirectory).Path
$destination = [IO.Path]::GetFullPath($DestinationPath)
if (Test-Path -LiteralPath $destination) {
    throw 'The deterministic archive destination already exists.'
}
if (-not (Test-Path -LiteralPath (Split-Path -Parent $destination) -PathType Container)) {
    throw 'The deterministic archive destination directory does not exist.'
}

$sourcePrefix = $source.TrimEnd([IO.Path]::DirectorySeparatorChar) + [IO.Path]::DirectorySeparatorChar
$fileByRelativePath = [Collections.Generic.Dictionary[string, string]]::new([StringComparer]::Ordinal)
foreach ($file in Get-ChildItem -LiteralPath $source -File -Recurse -Force) {
    if (-not $file.FullName.StartsWith($sourcePrefix, [StringComparison]::OrdinalIgnoreCase)) {
        throw 'A portable archive input escaped the bounded source directory.'
    }
    $relative = $file.FullName.Substring($sourcePrefix.Length).Replace('\', '/')
    if ([string]::IsNullOrWhiteSpace($relative) -or
        $relative.StartsWith('/', [StringComparison]::Ordinal) -or
        $relative.Contains(':') -or
        @($relative.Split('/')) -contains '..') {
        throw 'The portable archive contains an unsafe relative path.'
    }
    if (-not $fileByRelativePath.TryAdd($relative, $file.FullName)) {
        throw "The portable archive contains a duplicate relative path: $relative"
    }
}
if ($fileByRelativePath.Count -le 0 -or $fileByRelativePath.Count -gt 4096) {
    throw 'The portable archive has an invalid or excessive file count.'
}

$relativePaths = [string[]]$fileByRelativePath.Keys
[Array]::Sort($relativePaths, [StringComparer]::Ordinal)
$entryTimestamp = [DateTimeOffset]::ParseExact(
    '2000-01-01T00:00:00Z',
    'yyyy-MM-ddTHH:mm:ssK',
    [Globalization.CultureInfo]::InvariantCulture)

Add-Type -AssemblyName System.IO.Compression.FileSystem
$destinationStream = [IO.File]::Open(
    $destination,
    [IO.FileMode]::CreateNew,
    [IO.FileAccess]::Write,
    [IO.FileShare]::None)
try {
    $archive = [IO.Compression.ZipArchive]::new(
        $destinationStream,
        [IO.Compression.ZipArchiveMode]::Create,
        $false)
    try {
        # Windows Explorer needs this explicit first entry for desktop.ini.
        $rootEntry = $archive.CreateEntry("$RootFolderName/")
        $rootEntry.ExternalAttributes = [int](
            [IO.FileAttributes]::Directory -bor [IO.FileAttributes]::System)
        $rootEntry.LastWriteTime = $entryTimestamp

        foreach ($relative in $relativePaths) {
            $entry = $archive.CreateEntry(
                "$RootFolderName/$relative",
                [IO.Compression.CompressionLevel]::Optimal)
            $entry.LastWriteTime = $entryTimestamp
            $attributes = [IO.FileAttributes]::Archive
            if ($relative.Equals('desktop.ini', [StringComparison]::OrdinalIgnoreCase)) {
                $attributes = $attributes -bor [IO.FileAttributes]::Hidden -bor [IO.FileAttributes]::System
            }
            $entry.ExternalAttributes = [int]$attributes

            $entryStream = $entry.Open()
            $sourceStream = [IO.File]::OpenRead($fileByRelativePath[$relative])
            try {
                $sourceStream.CopyTo($entryStream)
            }
            finally {
                $sourceStream.Dispose()
                $entryStream.Dispose()
            }
        }
    }
    finally {
        $archive.Dispose()
    }
}
finally {
    $destinationStream.Dispose()
}

Write-Host "Deterministic archive created: $destination"
