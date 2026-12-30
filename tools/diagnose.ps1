[CmdletBinding()]
param(
    [string] $OutputPath,
    [string] $SteamRoot,
    [switch] $IncludePaths,
    [switch] $SkipFileHash
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$projectRoot = [System.IO.Path]::GetFullPath((Split-Path -Parent $PSScriptRoot))
$projectRootWithSeparator = $projectRoot.TrimEnd([System.IO.Path]::DirectorySeparatorChar) + [System.IO.Path]::DirectorySeparatorChar

function Get-SafeCommandVersion {
    param(
        [Parameter(Mandatory)] [string] $Name,
        [string[]] $Arguments = @('--version')
    )

    $command = Get-Command $Name -ErrorAction SilentlyContinue
    if (-not $command) {
        return $null
    }

    try {
        $line = [string] (& $command.Source @Arguments 2>$null | Select-Object -First 1)
        if ($line -match '^(?:(?:git|gh) version |v)?[0-9]+(?:\.[0-9]+){1,3}(?:\.windows\.[0-9]+)?(?: \([0-9-]+\))?$') {
            return $line
        }
        return 'detected (version unavailable)'
    }
    catch {
        return 'detected (version unavailable)'
    }
}

function Test-PlainLocalPath {
    param([string] $Path, [switch] $AllowMissing)

    # Check parents before following a Steam entry or creating a report directory.
    if ($Path -notmatch '^[A-Za-z]:\\' -or $Path.Substring(2).Contains(':')) {
        return $false
    }
    try {
        $current = $Path.Substring(0, 3)
        if ([IO.DriveInfo]::new($current).DriveType -notin @('Fixed', 'Removable')) {
            return $false
        }
        foreach ($part in $Path.Substring(3).Split('\')) {
            if (-not $part) { continue }
            $current = [IO.Path]::Combine($current, $part)
            if (([IO.File]::GetAttributes($current) -band [IO.FileAttributes]::ReparsePoint) -ne 0) {
                return $false
            }
        }
        return $true
    }
    catch [IO.FileNotFoundException], [IO.DirectoryNotFoundException] {
        return $AllowMissing.IsPresent
    }
    catch {
        return $false
    }
}

function Resolve-SteamDirectory {
    param([string] $Path)
    if ($Path -notmatch '^[A-Za-z]:[\\/]' -or $Path.Length -gt 4096) {
        return $null
    }
    try {
        $full = [IO.Path]::GetFullPath($Path)
        if ($full.Length -gt 3) { $full = $full.TrimEnd('\') }
        if ((Test-PlainLocalPath -Path $full) -and [IO.Directory]::Exists($full)) {
            return $full
        }
    }
    catch {
        return $null
    }
}

function Get-RegistrySteamRoot {
    $registryCandidates = @(
        @{ Path = 'HKCU:\Software\Valve\Steam'; Names = @('SteamPath', 'InstallPath') },
        @{ Path = 'HKLM:\SOFTWARE\WOW6432Node\Valve\Steam'; Names = @('InstallPath', 'SteamPath') },
        @{ Path = 'HKLM:\SOFTWARE\Valve\Steam'; Names = @('InstallPath', 'SteamPath') }
    )

    foreach ($candidate in $registryCandidates) {
        if (-not (Test-Path -LiteralPath $candidate.Path)) {
            continue
        }

        try {
            $properties = Get-ItemProperty -LiteralPath $candidate.Path
        }
        catch {
            continue
        }
        foreach ($name in $candidate.Names) {
            $property = $properties.PSObject.Properties[$name]
            if ($null -ne $property) {
                $directory = Resolve-SteamDirectory -Path $property.Value
                if ($directory) { return $directory }
            }
        }
    }

    return $null
}

function Read-SteamDocument {
    param(
        [Parameter(Mandatory)] [string] $Path,
        [ValidateSet('AppState', 'libraryfolders')] [string] $Section
    )

    if (-not (Test-PlainLocalPath -Path $Path)) { return $null }
    $limit = if ($Section -eq 'AppState') { 1MB } else { 4MB }
    try {
        $stream = [IO.File]::OpenRead($Path)
        try {
            $length = $stream.Length
            if ($length -lt 1 -or $length -gt $limit) { return $null }
            $reader = [IO.BinaryReader]::new($stream)
            $bytes = $reader.ReadBytes([int] $length)
            if ($bytes.Length -ne $length -or $stream.Length -ne $length) { return $null }
            $content = [Text.UTF8Encoding]::new($false, $true).GetString($bytes).TrimStart([char] 0xFEFF)
        }
        finally {
            $stream.Dispose()
        }

        # Keep only top-level ACF fields and library declarations. Nested depot
        # values, comments and app sizes must never become discovery inputs.
        $token = [regex]::new('\G(?:\s+|//[^\r\n]*|[{}]|"(?:[^"\\\r\n]|\\[^\r\n])*")',
            [Text.RegularExpressions.RegexOptions]::None, [TimeSpan]::FromSeconds(1))
        $fields = @{}
        $paths = [Collections.Generic.List[string]]::new()
        $depth = 0
        $count = 0
        $offset = 0
        $key = $null
        $closed = $false
        $numberedLibrary = $false
        while ($offset -lt $content.Length) {
            $item = $token.Match($content, $offset)
            if (-not $item.Success) { return $null }
            $offset += $item.Length
            $first = $content[$item.Index]
            if ([char]::IsWhiteSpace($first) -or $first -eq '/') { continue }
            if ($closed -or ++$count -gt 65536 -or $item.Length -gt 8192) { return $null }
            if ($first -eq '{') {
                if ($null -eq $key -or $depth -ge 16 -or ($depth -eq 0 -and $key -ne $Section)) { return $null }
                if ($depth -eq 1) { $numberedLibrary = $key -match '^[0-9]+$' }
                $depth++
                $key = $null
            }
            elseif ($first -eq '}') {
                if ($depth -eq 0 -or $null -ne $key) { return $null }
                $depth--
                $closed = $depth -eq 0
            }
            elseif ($null -eq $key) {
                $key = $item.Value.Substring(1, $item.Length - 2)
            }
            else {
                if ($depth -eq 0) { return $null }
                $value = $item.Value.Substring(1, $item.Length - 2)
                if ($Section -eq 'AppState' -and $depth -eq 1) {
                    if ($fields.ContainsKey($key)) { return $null }
                    $fields[$key] = $value
                }
                elseif ($Section -eq 'libraryfolders' -and (
                    ($depth -eq 1 -and $key -match '^[0-9]+$') -or
                    ($depth -eq 2 -and $numberedLibrary -and $key -eq 'path'))) {
                    if ($paths.Count -ge 64) { return $null }
                    $paths.Add($value.Replace('\\', '\'))
                }
                $key = $null
            }
        }
        if ($closed) { return @{ Fields = $fields; Paths = $paths } }
    }
    catch {
        # Inaccessible, malformed or concurrently replaced metadata is optional.
        return $null
    }
}

function Get-SteamLibrary {
    param([Parameter(Mandatory)] [string] $Root)

    $libraries = [System.Collections.Generic.List[string]]::new()
    $libraries.Add([System.IO.Path]::GetFullPath($Root))
    $libraryFile = Join-Path $Root 'steamapps\libraryfolders.vdf'

    $metadata = Read-SteamDocument -Path $libraryFile -Section libraryfolders
    if ($metadata) {
        foreach ($entry in $metadata.Paths) {
            $path = Resolve-SteamDirectory -Path $entry
            if ($path -and $path -notin $libraries) {
                $libraries.Add($path)
            }
        }
    }

    return @($libraries)
}

function Get-DisplayPath {
    param([string] $Path)

    if (-not $Path) {
        return $null
    }

    if ($IncludePaths) {
        return [System.IO.Path]::GetFullPath($Path)
    }

    return '[REDACTED]'
}

function Get-UncrashedInstallation {
    param([Parameter(Mandatory)] [AllowEmptyCollection()] [string[]] $Libraries, [switch] $SkipHash)

    $missing = [ordered]@{
        detected = $false
        appId = '1682970'
        name = 'Uncrashed: FPV Drone Simulator'
    }
    $candidate = $null
    foreach ($library in $Libraries) {
        $manifestPath = Join-Path $library 'steamapps\appmanifest_1682970.acf'
        $metadata = Read-SteamDocument -Path $manifestPath -Section AppState
        if (-not $metadata -or $metadata.Fields['appid'] -ne $missing.appId) { continue }
        $installDirectoryName = [string] $metadata.Fields['installdir']
        if ([string]::IsNullOrWhiteSpace($installDirectoryName) -or $installDirectoryName.Length -gt 255 -or
            $installDirectoryName.IndexOfAny([IO.Path]::GetInvalidFileNameChars()) -ge 0 -or
            $installDirectoryName -match '[. ]$') {
            continue
        }

        $gamePath = Join-Path (Join-Path $library 'steamapps\common') $installDirectoryName
        $binaryDirectory = Join-Path $gamePath 'Uncrashed\Binaries\Win64'
        $shippingExecutable = Join-Path $binaryDirectory 'Uncrashed-Win64-Shipping.exe'
        if (-not (Test-PlainLocalPath -Path $shippingExecutable)) { continue }
        $shippingFile = [IO.FileInfo]::new($shippingExecutable)
        if (-not $shippingFile.Exists -or $shippingFile.Length -le 0) {
            continue
        }
        if ($candidate) {
            Write-Warning 'More than one Uncrashed installation was found. No installation was selected.'
            return $missing
        }
        $candidate = @{
            Game = $gamePath
            Binary = $binaryDirectory
            Shipping = $shippingExecutable
            Fields = $metadata.Fields
        }
    }
    if (-not $candidate) { return $missing }
    $fields = $candidate.Fields
    $binaryDirectory = $candidate.Binary
    $shippingExecutable = $candidate.Shipping
    try {
        $ue4ssMarkers = @(
            (Join-Path $binaryDirectory 'UE4SS.dll'),
            (Join-Path $binaryDirectory 'dwmapi.dll'),
            (Join-Path $binaryDirectory 'xinput1_3.dll'),
            (Join-Path $binaryDirectory 'Mods\mods.txt'),
            (Join-Path $binaryDirectory 'ue4ss\UE4SS.dll')
        )
        $presentMarkers = @($ue4ssMarkers | Where-Object { Test-PlainLocalPath -Path $_ } | ForEach-Object { Split-Path -Leaf $_ })
        $reshadeDetected = (Test-PlainLocalPath -Path (Join-Path $binaryDirectory 'ReShade.ini')) -or
            (Test-PlainLocalPath -Path (Join-Path $binaryDirectory 'ReShadePreset.ini')) -or
            (Test-PlainLocalPath -Path (Join-Path $binaryDirectory 'reshade-shaders'))

        $hash = $null
        $file = [IO.FileInfo]::new($shippingExecutable)
        $length = $file.Length
        $lastWriteUtc = $file.LastWriteTimeUtc.ToString('o')
        if (-not $SkipHash -and $length -gt 0 -and $length -le 512MB) {
            $stream = $file.OpenRead()
            try {
                if ($stream.Length -ne $length) { return $missing }
                $hash = (Get-FileHash -InputStream $stream -Algorithm SHA256).Hash
            }
            finally {
                $stream.Dispose()
            }
        }

        $lastUpdated = $fields['LastUpdated']
        $lastUpdatedUtc = $null
        if ($lastUpdated -match '^[0-9]{1,10}$') {
            $lastUpdatedUtc = [DateTimeOffset]::FromUnixTimeSeconds([long] $lastUpdated).UtcDateTime.ToString('o')
        }

        return [ordered]@{
            detected = $true
            appId = $missing.appId
            name = $missing.name
            buildId = if ($fields['buildid'] -match '^[0-9]{1,10}$') { $fields['buildid'] } else { $null }
            stateFlags = if ($fields['StateFlags'] -match '^[0-9]{1,10}$') { $fields['StateFlags'] } else { $null }
            sizeOnDiskBytes = if ($fields['SizeOnDisk'] -match '^[0-9]{1,15}$') { [long] $fields['SizeOnDisk'] } else { $null }
            lastUpdatedUtc = $lastUpdatedUtc
            installPath = Get-DisplayPath -Path $candidate.Game
            shippingExecutable = [ordered]@{
                detected = $true
                path = Get-DisplayPath -Path $shippingExecutable
                lengthBytes = $length
                lastWriteUtc = $lastWriteUtc
                sha256 = $hash
            }
            ue4ss = [ordered]@{
                detected = ($presentMarkers.Count -gt 0)
                markerNames = $presentMarkers
            }
            existingGraphicsModificationDetected = $reshadeDetected
        }
    }
    catch {
        Write-Warning 'The selected installation could not be read safely.'
        return $missing
    }
}

function Write-AtomicUtf8File {
    param(
        [Parameter(Mandatory)] [string] $Path,
        [Parameter(Mandatory)] [string] $Content
    )

    # Windows PowerShell 5.1 does not expose the two-argument GetFullPath
    # overload available in modern .NET. Resolve relative paths explicitly so
    # the diagnostic command remains usable on an unmodified Windows PC.
    $pathToResolve = if ([System.IO.Path]::IsPathRooted($Path)) {
        $Path
    }
    else {
        Join-Path $projectRoot $Path
    }
    $fullPath = [System.IO.Path]::GetFullPath($pathToResolve)
    if (-not $fullPath.StartsWith($projectRootWithSeparator, [System.StringComparison]::OrdinalIgnoreCase) -or
        -not (Test-PlainLocalPath -Path $fullPath -AllowMissing)) {
        throw 'Diagnostic output must stay inside the repository without traversing links.'
    }

    $directory = Split-Path -Parent $fullPath
    [IO.Directory]::CreateDirectory($directory) | Out-Null
    if (-not (Test-PlainLocalPath -Path $directory)) { throw 'Unsafe diagnostic output directory.' }
    $temporaryPath = Join-Path $directory ('.' + [System.IO.Path]::GetFileName($fullPath) + '.' + [guid]::NewGuid().ToString('N') + '.tmp')
    $backupPath = Join-Path $directory ('.' + [System.IO.Path]::GetFileName($fullPath) + '.' + [guid]::NewGuid().ToString('N') + '.bak')

    try {
        [System.IO.File]::WriteAllText($temporaryPath, $Content, [System.Text.UTF8Encoding]::new($false))
        if ([System.IO.File]::Exists($fullPath)) {
            [System.IO.File]::Replace($temporaryPath, $fullPath, $backupPath, $true)
        }
        else {
            [System.IO.File]::Move($temporaryPath, $fullPath)
        }
    }
    finally {
        if (Test-Path -LiteralPath $temporaryPath) {
            Remove-Item -LiteralPath $temporaryPath -Force
        }
        if (Test-Path -LiteralPath $backupPath) {
            Remove-Item -LiteralPath $backupPath -Force
        }
    }

    return $fullPath
}

$windowsVersion = Get-ItemProperty -LiteralPath 'HKLM:\SOFTWARE\Microsoft\Windows NT\CurrentVersion'
$resolvedSteamRoot = if ($SteamRoot) { Resolve-SteamDirectory -Path $SteamRoot } else { Get-RegistrySteamRoot }
$libraries = @(if ($resolvedSteamRoot) { Get-SteamLibrary -Root $resolvedSteamRoot })

$dotnetSdks = @()
$dotnetRuntimes = @()
if (Get-Command dotnet -ErrorAction SilentlyContinue) {
    try {
        $dotnetSdks = @(& dotnet --list-sdks 2>$null | ForEach-Object {
            if ($_ -match '^([0-9]+\.[0-9]+\.[0-9]+(?:[-+][A-Za-z0-9.+-]{1,48})?)\s+\[') {
                $Matches[1]
            }
        })
        $dotnetRuntimes = @(& dotnet --list-runtimes 2>$null | ForEach-Object {
            $match = [regex]::Match(
                [string] $_,
                '^(?<name>[A-Za-z0-9_.-]{1,128})\s+(?<version>[A-Za-z0-9.+-]{1,64})\s+\[[^\]]+\]$')
            if ($match.Success) {
                "$($match.Groups['name'].Value) $($match.Groups['version'].Value)"
            }
        })
    }
    catch {
        $dotnetSdks = @()
        $dotnetRuntimes = @()
    }
}

$report = [ordered]@{
    schemaVersion = 1
    generatedAtUtc = [DateTimeOffset]::UtcNow.ToString('o')
    application = 'FPV Chase & Tag'
    privacy = if ($IncludePaths) { 'Paths included by explicit request; review before sharing.' } else { 'Share-safe default: paths and account identifiers omitted.' }
    host = [ordered]@{
        productName = $windowsVersion.ProductName
        displayVersion = $windowsVersion.DisplayVersion
        build = "$($windowsVersion.CurrentBuild).$($windowsVersion.UBR)"
        architecture = $env:PROCESSOR_ARCHITECTURE
        powershell = $PSVersionTable.PSVersion.ToString()
    }
    tools = [ordered]@{
        git = Get-SafeCommandVersion -Name 'git'
        githubCli = Get-SafeCommandVersion -Name 'gh'
        dotnetSdks = $dotnetSdks
        dotnetRuntimes = $dotnetRuntimes
        node = Get-SafeCommandVersion -Name 'node'
    }
    steam = [ordered]@{
        detected = [bool] $resolvedSteamRoot
        root = Get-DisplayPath -Path $resolvedSteamRoot
        declaredLibraryCount = $libraries.Count
        uncrashed = Get-UncrashedInstallation -Libraries $libraries -SkipHash:$SkipFileHash
    }
}

if (-not $OutputPath) {
    $OutputPath = Join-Path $projectRoot 'artifacts\diagnostics\local-audit.json'
}

$json = $report | ConvertTo-Json -Depth 10
try {
    Write-AtomicUtf8File -Path $OutputPath -Content ($json + [Environment]::NewLine) | Out-Null
}
catch {
    throw 'Cannot write the diagnostic report. Choose a writable path inside the repository without links.'
}

Write-Information -InformationAction Continue 'FPV Chase & Tag diagnostic report written.'
Write-Information -InformationAction Continue 'Review the report before sharing it. Paths are redacted unless -IncludePaths was specified.'
$report
