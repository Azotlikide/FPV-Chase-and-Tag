Set-StrictMode -Version Latest

function Test-InstallerRelativePath {
    param([string] $Name)

    if ([string]::IsNullOrWhiteSpace($Name) -or $Name.Length -gt 512 -or
        $Name -match '[\\:<>"|?*\x00-\x1f]') { return $false }
    foreach ($segment in $Name.Split('/')) {
        if ($segment.Length -eq 0 -or $segment.Length -gt 128 -or $segment.EndsWith('.') -or
            $segment.EndsWith(' ') -or
            $segment -match '^(?:CON|CONIN\$|CONOUT\$|NUL|PRN|AUX|COM[1-9¹²³]|LPT[1-9¹²³]) *(?:\.|$)') {
            return $false
        }
    }
    return $true
}

function Assert-InstalledFileIntegrity {
    param([string] $Root, [string] $Relative, [long] $Bytes, [string] $Hash)

    try {
        $path = $Root
        foreach ($segment in $Relative.Split('/')) {
            $path = [IO.Path]::Combine($path, $segment)
            if ([IO.File]::GetAttributes($path) -band [IO.FileAttributes]::ReparsePoint) {
                throw [IO.InvalidDataException]::new()
            }
        }
        $info = [IO.FileInfo]::new($path)
        if (-not $info.Exists -or $info.Length -ne $Bytes -or
            (Get-FileHash -LiteralPath $path -Algorithm SHA256 -ErrorAction Stop).Hash -ne $Hash) {
            throw [IO.InvalidDataException]::new()
        }
    }
    catch {
        throw [InvalidOperationException]::new('INSTALLED_PAYLOAD_MISMATCH')
    }
}

function Assert-InstalledPayloadMatchesManifest {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)][string] $PackagePath,
        [Parameter(Mandatory)][string] $InstallRoot
    )

    $package = [IO.Path]::GetFullPath($PackagePath)
    $install = [IO.Path]::GetFullPath($InstallRoot).TrimEnd([IO.Path]::DirectorySeparatorChar)
    if (-not (Test-Path -LiteralPath $package -PathType Leaf)) {
        throw [InvalidOperationException]::new('INSTALL_PACKAGE_MISSING')
    }
    if (-not (Test-Path -LiteralPath $install -PathType Container) -or
        ([IO.File]::GetAttributes($install) -band [IO.FileAttributes]::ReparsePoint)) {
        throw [InvalidOperationException]::new('INSTALL_ROOT_MISSING')
    }

    Add-Type -AssemblyName System.IO.Compression.FileSystem
    $archive = [IO.Compression.ZipFile]::OpenRead($package)
    try {
        $manifestEntries = @(
            $archive.Entries |
                Where-Object { $_.FullName -eq 'FPV Chase & Tag/MANIFEST.json' }
        )
        if ($manifestEntries.Count -eq 0) {
            throw [InvalidOperationException]::new('INSTALL_MANIFEST_MISSING')
        }
        if ($manifestEntries.Count -ne 1) {
            throw [InvalidOperationException]::new('INSTALL_MANIFEST_AMBIGUOUS')
        }

        $manifestEntry = $manifestEntries[0]
        if ($manifestEntry.Length -le 0 -or $manifestEntry.Length -gt 8MB) {
            throw [InvalidOperationException]::new('INSTALL_MANIFEST_INVALID')
        }

        $reader = [IO.StreamReader]::new($manifestEntry.Open(), [Text.Encoding]::UTF8, $true, 4096, $false)
        try {
            try {
                $manifest = $reader.ReadToEnd() | ConvertFrom-Json -ErrorAction Stop
            }
            catch {
                throw [InvalidOperationException]::new('INSTALL_MANIFEST_INVALID')
            }
        }
        finally {
            $reader.Dispose()
        }

        if ($null -eq $manifest -or -not ($manifest -is [pscustomobject])) {
            throw [InvalidOperationException]::new('INSTALL_MANIFEST_INVALID')
        }

        $schemaProperty = $manifest.PSObject.Properties['schemaVersion']
        $filesProperty = $manifest.PSObject.Properties['files']
        if ($null -eq $schemaProperty -or
            $null -eq $filesProperty -or
            ($schemaProperty.Value -isnot [long] -and $schemaProperty.Value -isnot [int]) -or
            $schemaProperty.Value -ne 1 -or
            -not ($filesProperty.Value -is [Array]) -or
            $filesProperty.Value.Count -le 0 -or
            $filesProperty.Value.Count -gt 4096) {
            throw [InvalidOperationException]::new('INSTALL_MANIFEST_INVALID')
        }

        $manifestNames = [Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
        foreach ($file in @($filesProperty.Value)) {
            if ($null -eq $file -or -not ($file -is [pscustomobject])) {
                throw [InvalidOperationException]::new('INSTALL_MANIFEST_INVALID')
            }
            $nameProperty = $file.PSObject.Properties['name']
            $bytesProperty = $file.PSObject.Properties['bytes']
            $hashProperty = $file.PSObject.Properties['sha256']
            if ($null -eq $nameProperty -or $null -eq $bytesProperty -or $null -eq $hashProperty -or
                $nameProperty.Value -isnot [string] -or $hashProperty.Value -isnot [string] -or
                ($bytesProperty.Value -isnot [long] -and $bytesProperty.Value -isnot [int])) {
                throw [InvalidOperationException]::new('INSTALL_MANIFEST_INVALID')
            }

            $relative = [string] $nameProperty.Value
            $expectedHash = [string] $hashProperty.Value
            $expectedBytes = [long] $bytesProperty.Value
            if (-not (Test-InstallerRelativePath -Name $relative) -or $relative -eq 'MANIFEST.json' -or
                $expectedHash -notmatch '^[A-Fa-f0-9]{64}\z' -or
                $expectedBytes -lt 0 -or $expectedBytes -gt 512MB -or
                -not $manifestNames.Add($relative)) {
                throw [InvalidOperationException]::new('INSTALL_MANIFEST_INVALID')
            }

            Assert-InstalledFileIntegrity -Root $install -Relative $relative -Bytes $expectedBytes -Hash $expectedHash
        }

        $sha256 = [Security.Cryptography.SHA256]::Create()
        $manifestStream = $manifestEntry.Open()
        try {
            $archiveManifestHash = ([BitConverter]::ToString($sha256.ComputeHash($manifestStream))).Replace('-', '')
        }
        finally {
            $manifestStream.Dispose()
            $sha256.Dispose()
        }
        Assert-InstalledFileIntegrity -Root $install -Relative 'MANIFEST.json' -Bytes $manifestEntry.Length -Hash $archiveManifestHash
    }
    finally {
        $archive.Dispose()
    }
}
