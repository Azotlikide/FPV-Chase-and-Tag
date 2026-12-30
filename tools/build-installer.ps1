[CmdletBinding()]
param(
    [string] $PackagePath,
    [string] $InnoCompilerPath,
    [string] $OutputDirectory,
    [string] $WorkingDirectory,
    [switch] $RequireSigned
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'InstallerLifecycleManifest.ps1')

$projectRoot = [IO.Path]::GetFullPath((Split-Path -Parent $PSScriptRoot))
$versionPropsPath = Join-Path $projectRoot 'build\Version.props'
[xml] $versionProps = Get-Content -LiteralPath $versionPropsPath -Raw
$version = [string] $versionProps.Project.PropertyGroup.FPVCTApplicationVersion
$fileVersion = [string] $versionProps.Project.PropertyGroup.FPVCTFileVersion
$packageFolderName = 'FPV Chase & Tag'
if ($version -notmatch '^[0-9]+\.[0-9]+\.[0-9]+(?:-[0-9A-Za-z.-]+)?$') {
    throw 'Invalid application version in build/Version.props.'
}
if ($fileVersion -notmatch '^[0-9]+\.[0-9]+\.[0-9]+\.[0-9]+$') {
    throw 'Invalid file version in build/Version.props.'
}

$distRoot = [IO.Path]::GetFullPath((Join-Path $projectRoot 'dist'))
$artifactsRoot = [IO.Path]::GetFullPath((Join-Path $projectRoot 'artifacts'))
$installerArtifactsRoot = [IO.Path]::GetFullPath((Join-Path $artifactsRoot 'installer'))
$testsArtifactsRoot = [IO.Path]::GetFullPath((Join-Path $artifactsRoot 'tests'))
$artifactRoot = if ([string]::IsNullOrWhiteSpace($WorkingDirectory)) {
    [IO.Path]::GetFullPath((Join-Path $projectRoot "artifacts\installer\$version"))
}
else {
    [IO.Path]::GetFullPath($WorkingDirectory)
}
$outputRoot = if ([string]::IsNullOrWhiteSpace($OutputDirectory)) {
    $distRoot
}
else {
    [IO.Path]::GetFullPath($OutputDirectory)
}
$stagingRoot = [IO.Path]::GetFullPath((Join-Path $artifactRoot 'payload'))
$compilerOutputRoot = [IO.Path]::GetFullPath((Join-Path $artifactRoot 'compiler-output'))
$installerScript = [IO.Path]::GetFullPath((Join-Path $projectRoot 'packaging\installer\FPVChaseAndTag.iss'))
$installerIcon = [IO.Path]::GetFullPath((Join-Path $projectRoot 'src\FPVChaseAndTag.App\Assets\AppMarkWhite.ico'))
$finalInstaller = [IO.Path]::GetFullPath((Join-Path $outputRoot 'FPVChaseAndTag-Setup.exe'))
$checksumPath = [IO.Path]::GetFullPath((Join-Path $outputRoot 'FPVChaseAndTag-Setup.exe.sha256'))

function Assert-RepositoryChild {
    param([Parameter(Mandatory)][string] $Path)

    $full = [IO.Path]::GetFullPath($Path)
    if (-not $full.StartsWith($projectRoot + [IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase)) {
        throw "Refusing to use a generated path outside the repository: $full"
    }
    return $full
}

foreach ($path in @($distRoot, $artifactRoot, $outputRoot, $stagingRoot, $compilerOutputRoot, $finalInstaller, $checksumPath)) {
    $null = Assert-RepositoryChild -Path $path
}
$workingAllowed = $artifactRoot.StartsWith($installerArtifactsRoot + [IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase) -or
    $artifactRoot.StartsWith($testsArtifactsRoot + [IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase)
if (-not $workingAllowed) {
    throw 'The installer working directory must remain below artifacts/installer or artifacts/tests.'
}
$outputAllowed = $outputRoot.Equals($distRoot, [StringComparison]::OrdinalIgnoreCase) -or
    $outputRoot.StartsWith($testsArtifactsRoot + [IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase)
if (-not $outputAllowed) {
    throw 'The installer output directory must be dist or a bounded artifacts/tests directory.'
}
if (-not (Test-Path -LiteralPath $installerIcon -PathType Leaf)) {
    throw 'The application installer icon is missing.'
}

if ([string]::IsNullOrWhiteSpace($PackagePath)) {
    $PackagePath = Join-Path $distRoot "FPVChaseAndTag-$version-win-x64.zip"
}
$packageFullPath = [IO.Path]::GetFullPath($PackagePath)
$distPrefix = $distRoot + [IO.Path]::DirectorySeparatorChar
if (-not $packageFullPath.StartsWith($distPrefix, [StringComparison]::OrdinalIgnoreCase)) {
    throw 'The installer input package must be inside the repository dist directory.'
}
if (-not (Test-Path -LiteralPath $packageFullPath -PathType Leaf)) {
    throw "Portable package not found: $packageFullPath"
}
if ((Get-Item -LiteralPath $packageFullPath).Length -gt 2GB) {
    throw 'Portable package exceeds the bounded installer input size.'
}

if ($RequireSigned -and [string]::IsNullOrWhiteSpace($env:FPVCT_SIGNING_CERT_THUMBPRINT)) {
    throw 'A public installer requires FPVCT_SIGNING_CERT_THUMBPRINT in the current-user certificate store.'
}

if (Test-Path -LiteralPath $artifactRoot -PathType Container) {
    Remove-Item -LiteralPath $artifactRoot -Recurse -Force
}
New-Item -ItemType Directory -Path $stagingRoot -Force | Out-Null
New-Item -ItemType Directory -Path $compilerOutputRoot -Force | Out-Null
New-Item -ItemType Directory -Path $outputRoot -Force | Out-Null

Add-Type -AssemblyName System.IO.Compression.FileSystem
$archive = [IO.Compression.ZipFile]::OpenRead($packageFullPath)
try {
    if ($archive.Entries.Count -le 0 -or $archive.Entries.Count -gt 4096) {
        throw 'Portable package has an invalid or excessive entry count.'
    }

    [long] $expandedBytes = 0
    $archiveNames = [Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
    $archivePrefix = "$packageFolderName/"
    foreach ($entry in $archive.Entries) {
        $name = $entry.FullName
        if (-not $name.StartsWith($archivePrefix, [StringComparison]::Ordinal)) {
            throw 'Portable package contains an unsafe archive path.'
        }
        $relative = $name.Substring($archivePrefix.Length)
        if ($relative.EndsWith('/', [StringComparison]::Ordinal)) {
            $relative = $relative.Substring(0, $relative.Length - 1)
        }
        if ($name -cne $archivePrefix -and -not (Test-InstallerRelativePath -Name $relative)) {
            throw 'Portable package contains an unsafe archive path.'
        }
        if (-not $archiveNames.Add($relative)) {
            throw 'Portable package contains duplicate archive paths.'
        }
        if ($entry.Length -gt 512MB) {
            throw 'Portable package contains an oversized entry.'
        }
        $expandedBytes += $entry.Length
        if ($expandedBytes -gt 4GB) {
            throw 'Portable package exceeds the bounded expanded size.'
        }
    }
}
finally {
    $archive.Dispose()
}

Expand-Archive -LiteralPath $packageFullPath -DestinationPath $stagingRoot -Force
if (Get-ChildItem -LiteralPath $stagingRoot -Recurse -Force | Where-Object { $_.Attributes -band [IO.FileAttributes]::ReparsePoint }) {
    throw 'Portable package extraction produced a reparse point.'
}
$payloadRoot = Join-Path $stagingRoot $packageFolderName
if (-not (Test-Path -LiteralPath $payloadRoot -PathType Container) -or
    @(Get-ChildItem -LiteralPath $stagingRoot -Force).Count -ne 1) {
    throw 'Portable package must extract to one bounded FPV Chase & Tag root folder.'
}

$forbiddenFiles = @(Get-ChildItem -LiteralPath $payloadRoot -File -Recurse -Force | Where-Object {
    $_.Name -match '(?i)(OrganizerCredential\.dpapi|\.pfx$|\.p12$|\.pem$|\.key$|\.dev\.vars$|\.env$)'
})
if ($forbiddenFiles.Count -gt 0) {
    throw 'Portable package contains a forbidden private or credential file.'
}

$manifestPath = Join-Path $payloadRoot 'MANIFEST.json'
if (-not (Test-Path -LiteralPath $manifestPath -PathType Leaf)) {
    throw 'Portable package is missing MANIFEST.json.'
}
$manifestInfo = Get-Item -LiteralPath $manifestPath
if ($manifestInfo.Length -le 0 -or $manifestInfo.Length -gt 8MB) {
    throw 'Portable package manifest has an invalid size.'
}
$manifest = Get-Content -LiteralPath $manifestPath -Raw | ConvertFrom-Json
if ($manifest.schemaVersion -ne 1 -or
    $manifest.application -ne 'FPV Chase & Tag' -or
    $manifest.version -ne $version -or
    $manifest.target -ne 'Windows x64 self-contained') {
    throw 'Portable package manifest identity does not match this installer build.'
}
if (-not ($manifest.files -is [Array]) -or $manifest.files.Count -le 0 -or $manifest.files.Count -gt 4096) {
    throw 'Portable package manifest has an invalid file list.'
}

$manifestNames = [Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
foreach ($file in $manifest.files) {
    $name = [string] $file.name
    $expectedHash = [string] $file.sha256
    $expectedBytes = [long] $file.bytes
    if (-not (Test-InstallerRelativePath -Name $name) -or $name -eq 'MANIFEST.json' -or
        $file.name -isnot [string] -or $file.sha256 -isnot [string] -or
        ($file.bytes -isnot [long] -and $file.bytes -isnot [int]) -or
        $expectedHash -notmatch '^[A-Fa-f0-9]{64}\z' -or
        $expectedBytes -lt 0 -or
        -not $manifestNames.Add($name)) {
        throw 'Portable package manifest contains an invalid or duplicate file record.'
    }

    $candidate = [IO.Path]::GetFullPath((Join-Path $payloadRoot $name.Replace('/', [IO.Path]::DirectorySeparatorChar)))
    if (-not $candidate.StartsWith($payloadRoot + [IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase) -or
        -not (Test-Path -LiteralPath $candidate -PathType Leaf)) {
        throw 'Portable package manifest references a missing or escaping file.'
    }
    $actualInfo = Get-Item -LiteralPath $candidate
    $actualHash = (Get-FileHash -LiteralPath $candidate -Algorithm SHA256).Hash
    if ($actualInfo.Length -ne $expectedBytes -or $actualHash -ne $expectedHash) {
        throw 'Portable package file integrity validation failed.'
    }
}

$actualNames = @(Get-ChildItem -LiteralPath $payloadRoot -File -Recurse -Force | ForEach-Object {
    $_.FullName.Substring($payloadRoot.Length + 1).Replace('\', '/')
} | Where-Object { $_ -ne 'MANIFEST.json' })
if ($actualNames.Count -ne $manifestNames.Count -or @($actualNames | Where-Object { -not $manifestNames.Contains($_) }).Count -gt 0) {
    throw 'Portable package contains a file that is absent from its manifest.'
}
if (-not (Test-Path -LiteralPath (Join-Path $payloadRoot 'FPVChaseAndTag.exe') -PathType Leaf)) {
    throw 'Portable package does not contain FPVChaseAndTag.exe.'
}

if ([string]::IsNullOrWhiteSpace($InnoCompilerPath)) {
    $command = Get-Command ISCC.exe -ErrorAction SilentlyContinue
    if ($null -ne $command) {
        $InnoCompilerPath = $command.Source
    }
    else {
        $candidates = @(
            (Join-Path ${env:ProgramFiles(x86)} 'Inno Setup 6\ISCC.exe'),
            (Join-Path $env:ProgramFiles 'Inno Setup 6\ISCC.exe')
        ) | Where-Object { -not [string]::IsNullOrWhiteSpace($_) -and (Test-Path -LiteralPath $_ -PathType Leaf) }
        $InnoCompilerPath = $candidates | Select-Object -First 1
    }
}
if ([string]::IsNullOrWhiteSpace($InnoCompilerPath) -or -not (Test-Path -LiteralPath $InnoCompilerPath -PathType Leaf)) {
    throw 'Inno Setup 6 compiler (ISCC.exe) was not found. Install it from the official Inno Setup source or pass -InnoCompilerPath.'
}

$compilerArguments = @(
    "/DAppVersion=$version",
    "/DFileVersion=$fileVersion",
    "/DPayloadDir=$payloadRoot",
    "/DInstallerOutputDir=$compilerOutputRoot",
    "/DInstallerIconPath=$installerIcon",
    $installerScript
)
& $InnoCompilerPath @compilerArguments
if ($LASTEXITCODE -ne 0) {
    throw "Inno Setup compilation failed with exit code $LASTEXITCODE."
}

$compiledInstaller = Join-Path $compilerOutputRoot 'FPVChaseAndTag-Setup.exe'
if (-not (Test-Path -LiteralPath $compiledInstaller -PathType Leaf) -or (Get-Item -LiteralPath $compiledInstaller).Length -le 0) {
    throw 'Inno Setup did not produce FPVChaseAndTag-Setup.exe.'
}

$signed = $false
if (-not [string]::IsNullOrWhiteSpace($env:FPVCT_SIGNING_CERT_THUMBPRINT)) {
    $thumbprint = $env:FPVCT_SIGNING_CERT_THUMBPRINT.Replace(' ', '')
    if ($thumbprint -notmatch '^[A-Fa-f0-9]{40,64}$') {
        throw 'FPVCT_SIGNING_CERT_THUMBPRINT is malformed.'
    }
    $timestampUrl = if ([string]::IsNullOrWhiteSpace($env:FPVCT_TIMESTAMP_URL)) {
        'https://timestamp.digicert.com'
    }
    else {
        $env:FPVCT_TIMESTAMP_URL.Trim()
    }
    $timestampUri = [Uri] $timestampUrl
    if ($timestampUri.Scheme -ne 'https' -or -not [string]::IsNullOrWhiteSpace($timestampUri.UserInfo)) {
        throw 'FPVCT_TIMESTAMP_URL must be an HTTPS URL without embedded credentials.'
    }

    $signTool = Get-Command signtool.exe -ErrorAction SilentlyContinue
    if ($null -eq $signTool) {
        $signTool = Get-ChildItem -LiteralPath (Join-Path ${env:ProgramFiles(x86)} 'Windows Kits\10\bin') `
            -Filter signtool.exe -File -Recurse -ErrorAction SilentlyContinue |
            Sort-Object FullName -Descending |
            Select-Object -First 1
    }
    $signToolPath = if ($signTool -is [Management.Automation.CommandInfo]) { $signTool.Source } elseif ($null -ne $signTool) { $signTool.FullName } else { $null }
    if ([string]::IsNullOrWhiteSpace($signToolPath)) {
        throw 'signtool.exe was not found for the requested installer signature.'
    }

    & $signToolPath sign /sha1 $thumbprint /fd SHA256 /tr $timestampUri.AbsoluteUri /td SHA256 $compiledInstaller
    if ($LASTEXITCODE -ne 0) {
        throw "Authenticode signing failed with exit code $LASTEXITCODE."
    }
    $signature = Get-AuthenticodeSignature -LiteralPath $compiledInstaller
    if ($signature.Status -ne [Management.Automation.SignatureStatus]::Valid) {
        throw "Windows did not validate the generated installer signature: $($signature.Status)."
    }
    $signed = $true
}

if ($RequireSigned -and -not $signed) {
    throw 'The generated installer is unsigned; a public release installer is forbidden.'
}

Copy-Item -LiteralPath $compiledInstaller -Destination $finalInstaller -Force
$installerHash = (Get-FileHash -LiteralPath $finalInstaller -Algorithm SHA256).Hash.ToLowerInvariant()
[IO.File]::WriteAllText(
    $checksumPath,
    "$installerHash  FPVChaseAndTag-Setup.exe$([Environment]::NewLine)",
    [Text.UTF8Encoding]::new($false))

$buildInfo = [ordered]@{
    schemaVersion = 1
    application = 'FPV Chase & Tag'
    version = $version
    projectLicense = 'GPL-3.0-only'
    installer = 'FPVChaseAndTag-Setup.exe'
    sha256 = $installerHash
    authenticodeSigned = $signed
    physicalInstallationValidated = $false
}
[IO.File]::WriteAllText(
    (Join-Path $artifactRoot 'installer-build.json'),
    (($buildInfo | ConvertTo-Json -Depth 3) + [Environment]::NewLine),
    [Text.UTF8Encoding]::new($false))

if ($signed) {
    Write-Host "PASS signed installer build: $finalInstaller"
}
else {
    Write-Warning 'UNSIGNED LOCAL INSTALLER: suitable only for local inspection. The application updater will reject it and it must not be published.'
    Write-Host "PASS unsigned local installer build: $finalInstaller"
}
Write-Host "SHA256=$installerHash"
Write-Host 'LIMITATION physical installation, upgrade and uninstall were not validated by this build step.'
