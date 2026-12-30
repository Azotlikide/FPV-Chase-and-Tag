#requires -Version 7.4

[CmdletBinding()]
param()

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$root = [IO.Path]::GetFullPath((Split-Path -Parent $PSScriptRoot))
. (Join-Path $root 'tools\InstallerLifecycleManifest.ps1')

$testRoot = [IO.Path]::GetFullPath((Join-Path $root "artifacts\tests\installer-manifest-$([Guid]::NewGuid().ToString('N'))"))
$allowedRoot = [IO.Path]::GetFullPath((Join-Path $root 'artifacts\tests')) + [IO.Path]::DirectorySeparatorChar
if (-not $testRoot.StartsWith($allowedRoot, [StringComparison]::OrdinalIgnoreCase) -or
    -not [IO.Path]::GetFileName($testRoot).StartsWith('installer-manifest-', [StringComparison]::Ordinal)) {
    throw 'Installer manifest test root escaped artifacts/tests.'
}

Add-Type -AssemblyName System.IO.Compression.FileSystem

function Get-BytesHash {
    param([Parameter(Mandatory)][byte[]] $Bytes)

    $sha256 = [Security.Cryptography.SHA256]::Create()
    try {
        return ([BitConverter]::ToString($sha256.ComputeHash($Bytes))).Replace('-', '')
    }
    finally {
        $sha256.Dispose()
    }
}

function Add-ZipEntry {
    param(
        [Parameter(Mandatory)][IO.Compression.ZipArchive] $Archive,
        [Parameter(Mandatory)][string] $Name,
        [Parameter(Mandatory)][byte[]] $Bytes
    )

    $entry = $Archive.CreateEntry($Name, [IO.Compression.CompressionLevel]::NoCompression)
    $stream = $entry.Open()
    try {
        $stream.Write($Bytes, 0, $Bytes.Length)
    }
    finally {
        $stream.Dispose()
    }
}

function New-ManifestFixture {
    param(
        [Parameter(Mandatory)][string] $Name,
        [byte[]] $ExpectedPayload = [Text.Encoding]::UTF8.GetBytes('expected payload'),
        [byte[]] $InstalledPayload = $ExpectedPayload,
        [long] $ExpectedBytes = $ExpectedPayload.Length,
        [string] $ExpectedHash = (Get-BytesHash $ExpectedPayload),
        [int] $ManifestEntryCount = 1,
        [string] $RelativeName = 'bin/payload.bin',
        [string] $ManifestText
    )

    $fixtureRoot = Join-Path $testRoot $Name
    $installRoot = Join-Path $fixtureRoot 'installed'
    $payloadPath = Join-Path $installRoot 'bin\payload.bin'
    $packagePath = Join-Path $fixtureRoot 'package.zip'
    New-Item -ItemType Directory -Path (Split-Path -Parent $payloadPath) -Force | Out-Null
    [IO.File]::WriteAllBytes($payloadPath, $InstalledPayload)

    if ([string]::IsNullOrWhiteSpace($ManifestText)) {
        $manifest = [ordered]@{
            schemaVersion = 1
            files = @(
                [ordered]@{
                    name = $RelativeName
                    bytes = $ExpectedBytes
                    sha256 = $ExpectedHash
                }
            )
        }
        $ManifestText = ($manifest | ConvertTo-Json -Depth 4) + [Environment]::NewLine
    }
    $manifestBytes = [Text.UTF8Encoding]::new($false).GetBytes($ManifestText)
    [IO.File]::WriteAllBytes((Join-Path $installRoot 'MANIFEST.json'), $manifestBytes)

    $archive = [IO.Compression.ZipFile]::Open($packagePath, [IO.Compression.ZipArchiveMode]::Create)
    try {
        Add-ZipEntry -Archive $archive -Name 'FPV Chase & Tag/bin/payload.bin' -Bytes $ExpectedPayload
        for ($index = 0; $index -lt $ManifestEntryCount; $index++) {
            Add-ZipEntry -Archive $archive -Name 'FPV Chase & Tag/MANIFEST.json' -Bytes $manifestBytes
        }
    }
    finally {
        $archive.Dispose()
    }

    return [pscustomobject]@{
        PackagePath = $packagePath
        InstallRoot = $installRoot
    }
}

function Assert-FailureCode {
    param(
        [Parameter(Mandatory)][scriptblock] $Action,
        [Parameter(Mandatory)][string] $ExpectedCode
    )

    try {
        & $Action
    }
    catch {
        if ($_.Exception.Message -ne $ExpectedCode) {
            throw "Expected $ExpectedCode, received $($_.Exception.Message)."
        }
        return
    }
    throw "Expected $ExpectedCode, but validation succeeded."
}

try {
    New-Item -ItemType Directory -Path $testRoot -Force | Out-Null

    $valid = New-ManifestFixture -Name 'valid'
    Assert-InstalledPayloadMatchesManifest -PackagePath $valid.PackagePath -InstallRoot $valid.InstallRoot
    $longName = 'Flight notes Été 東京\' + ('x' * 96) + '\' + ('y' * 96)
    $long = New-ManifestFixture -Name $longName
    if ($long.InstallRoot.Length -le 260) { throw 'Expected a long installation path.' }
    $foreign = Join-Path $long.InstallRoot 'notes [été].txt'
    [IO.File]::WriteAllText($foreign, 'keep me')
    Assert-InstalledPayloadMatchesManifest -PackagePath $long.PackagePath -InstallRoot $long.InstallRoot
    if ([IO.File]::ReadAllText($foreign) -cne 'keep me') { throw 'Verification changed a foreign file.' }

    $body = [IO.File]::ReadAllText((Join-Path $valid.InstallRoot 'MANIFEST.json'))
    $fractionalText = $body.Replace('"bytes": 16', '"bytes": 16.2')
    if ($body -eq $fractionalText) { throw 'Expected 16 payload bytes.' }
    $fractional = New-ManifestFixture -Name 'fractional' -ManifestText $fractionalText
    Assert-FailureCode -ExpectedCode 'INSTALL_MANIFEST_INVALID' -Action {
        Assert-InstalledPayloadMatchesManifest -PackagePath $fractional.PackagePath -InstallRoot $fractional.InstallRoot
    }

    $locked = [IO.File]::Open((Join-Path $valid.InstallRoot 'bin\payload.bin'), 'Open', 'Read', 'None')
    try {
        Assert-FailureCode -ExpectedCode 'INSTALLED_PAYLOAD_MISMATCH' -Action {
            Assert-InstalledPayloadMatchesManifest -PackagePath $valid.PackagePath -InstallRoot $valid.InstallRoot
        }
    }
    finally { $locked.Dispose() }
    Assert-InstalledPayloadMatchesManifest -PackagePath $valid.PackagePath -InstallRoot $valid.InstallRoot

    if ($IsWindows) {
        $redirect = New-ManifestFixture -Name 'redirect'
        $junction = Join-Path $redirect.InstallRoot 'bin'
        $destination = Join-Path $testRoot 'redirected-content'
        $created = $false
        try {
            [IO.Directory]::Move($junction, $destination)
            try {
                New-Item -ItemType Junction -Path $junction -Target $destination -ErrorAction Stop | Out-Null
                $created = $true
            }
            catch [ComponentModel.Win32Exception] {
                if ($_.Exception.NativeErrorCode -ne 5 -or $env:CI -eq 'true') { throw }
                Write-Host 'SKIP local junction fixture. The current sandbox denied junction creation.'
            }
            if ($created) {
                Assert-FailureCode -ExpectedCode 'INSTALLED_PAYLOAD_MISMATCH' -Action {
                    Assert-InstalledPayloadMatchesManifest -PackagePath $redirect.PackagePath -InstallRoot $redirect.InstallRoot
                }
                Write-Host 'PASS installer manifest rejected a redirected parent directory.'
            }
        }
        finally { if ($created) { [IO.Directory]::Delete($junction) } }
    }

    $missing = New-ManifestFixture -Name 'missing' -ManifestEntryCount 0
    Assert-FailureCode -ExpectedCode 'INSTALL_MANIFEST_MISSING' -Action {
        Assert-InstalledPayloadMatchesManifest -PackagePath $missing.PackagePath -InstallRoot $missing.InstallRoot
    }

    $duplicate = New-ManifestFixture -Name 'duplicate' -ManifestEntryCount 2
    Assert-FailureCode -ExpectedCode 'INSTALL_MANIFEST_AMBIGUOUS' -Action {
        Assert-InstalledPayloadMatchesManifest -PackagePath $duplicate.PackagePath -InstallRoot $duplicate.InstallRoot
    }

    $invalidJson = New-ManifestFixture -Name 'invalid-json' -ManifestText '{'
    Assert-FailureCode -ExpectedCode 'INSTALL_MANIFEST_INVALID' -Action {
        Assert-InstalledPayloadMatchesManifest -PackagePath $invalidJson.PackagePath -InstallRoot $invalidJson.InstallRoot
    }

    $missingProperties = New-ManifestFixture -Name 'missing-properties' -ManifestText '{"schemaVersion":1}'
    Assert-FailureCode -ExpectedCode 'INSTALL_MANIFEST_INVALID' -Action {
        Assert-InstalledPayloadMatchesManifest -PackagePath $missingProperties.PackagePath -InstallRoot $missingProperties.InstallRoot
    }

    $missingFilePropertyText = '{"schemaVersion":1,"files":[{"name":"bin/payload.bin","bytes":16}]}'
    $missingFileProperty = New-ManifestFixture -Name 'missing-file-property' -ManifestText $missingFilePropertyText
    Assert-FailureCode -ExpectedCode 'INSTALL_MANIFEST_INVALID' -Action {
        Assert-InstalledPayloadMatchesManifest -PackagePath $missingFileProperty.PackagePath -InstallRoot $missingFileProperty.InstallRoot
    }

    $hostilePath = New-ManifestFixture -Name 'hostile-path' -RelativeName '../payload.bin'
    Assert-FailureCode -ExpectedCode 'INSTALL_MANIFEST_INVALID' -Action {
        Assert-InstalledPayloadMatchesManifest -PackagePath $hostilePath.PackagePath -InstallRoot $hostilePath.InstallRoot
    }

    $aliasIndex = 0
    foreach ($aliasPath in @('bin/./payload.bin', 'bin//payload.bin', 'bin./payload.bin', 'bin /payload.bin',
        'bin/CON.txt', 'bin/AUX', 'bin/lpt².ini', 'bin/file:stream', 'R:/payload.bin', 'MANIFEST.json')) {
        $aliasName = 'alias-' + $aliasIndex++
        $alias = New-ManifestFixture -Name $aliasName -RelativeName $aliasPath
        Assert-FailureCode -ExpectedCode 'INSTALL_MANIFEST_INVALID' -Action {
            Assert-InstalledPayloadMatchesManifest -PackagePath $alias.PackagePath -InstallRoot $alias.InstallRoot
        }
    }

    $hashMismatch = New-ManifestFixture -Name 'hash-mismatch' -InstalledPayload ([Text.Encoding]::UTF8.GetBytes('tampered payload'))
    Assert-FailureCode -ExpectedCode 'INSTALLED_PAYLOAD_MISMATCH' -Action {
        Assert-InstalledPayloadMatchesManifest -PackagePath $hashMismatch.PackagePath -InstallRoot $hashMismatch.InstallRoot
    }

    $sizeMismatch = New-ManifestFixture -Name 'size-mismatch' -ExpectedBytes 999
    Assert-FailureCode -ExpectedCode 'INSTALLED_PAYLOAD_MISMATCH' -Action {
        Assert-InstalledPayloadMatchesManifest -PackagePath $sizeMismatch.PackagePath -InstallRoot $sizeMismatch.InstallRoot
    }

    $manifestMismatch = New-ManifestFixture -Name 'manifest-mismatch'
    $installedManifestPath = Join-Path $manifestMismatch.InstallRoot 'MANIFEST.json'
    $installedManifestText = [IO.File]::ReadAllText($installedManifestPath)
    $mutatedManifestText = $installedManifestText.Replace('"schemaVersion": 1', '"schemaVersion": 2')
    if ($mutatedManifestText -eq $installedManifestText -or $mutatedManifestText.Length -ne $installedManifestText.Length) {
        throw 'Installed-manifest hash fixture could not create a same-length mutation.'
    }
    [IO.File]::WriteAllText($installedManifestPath, $mutatedManifestText, [Text.UTF8Encoding]::new($false))
    Assert-FailureCode -ExpectedCode 'INSTALLED_PAYLOAD_MISMATCH' -Action {
        Assert-InstalledPayloadMatchesManifest -PackagePath $manifestMismatch.PackagePath -InstallRoot $manifestMismatch.InstallRoot
    }

    Write-Host 'PASS installer lifecycle manifest validation, long Unicode paths, locks, ownership and Windows aliases.'
}
finally {
    if (Test-Path -LiteralPath $testRoot -PathType Container) {
        $resolved = [IO.Path]::GetFullPath($testRoot)
        if ($resolved.StartsWith($allowedRoot, [StringComparison]::OrdinalIgnoreCase) -and
            [IO.Path]::GetFileName($resolved).StartsWith('installer-manifest-', [StringComparison]::Ordinal)) {
            Remove-Item -LiteralPath $resolved -Recurse -Force
        }
    }
}

$global:LASTEXITCODE = 0
