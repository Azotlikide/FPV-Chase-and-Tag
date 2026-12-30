[CmdletBinding()]
param()

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$projectRoot = [IO.Path]::GetFullPath((Split-Path -Parent $PSScriptRoot))
$installerDefinition = Get-Content -LiteralPath (Join-Path $projectRoot 'packaging\installer\FPVChaseAndTag.iss') -Raw
$installerInstructions = (($installerDefinition -split "`r?`n") | Where-Object { -not $_.TrimStart().StartsWith(';', [StringComparison]::Ordinal) }) -join "`n"
$builder = Get-Content -LiteralPath (Join-Path $projectRoot 'tools\build-installer.ps1') -Raw

$requiredInstallerFragments = @(
    'AppId={{E58D7E31-0246-4B25-90F6-0AD7CF79A9A2}',
    'DefaultDirName={localappdata}\Programs\FPV Chase & Tag',
    'PrivilegesRequired=lowest',
    'ArchitecturesAllowed=x64compatible',
    'OutputBaseFilename={#InstallerBaseName}',
    'AppCopyright=Copyright © 2026 FPV Chase & Tag contributors',
    'LicenseFile={#PayloadDir}\Documentation\LICENSE',
    'CloseApplicationsFilter=FPVChaseAndTag.exe',
    'ChangesAssociations=no',
    'ChangesEnvironment=no',
    'Source: "{#PayloadDir}\*"',
    'Filename: "{app}\{#AppExeName}"'
)
foreach ($fragment in $requiredInstallerFragments) {
    if (-not $installerDefinition.Contains($fragment, [StringComparison]::Ordinal)) {
        throw "Installer definition is missing required safety fragment: $fragment"
    }
}
foreach ($forbidden in @('[Registry]', '[Run]', '[UninstallDelete]', 'PrivilegesRequired=admin', 'netsh', 'firewall', 'URLProtocol')) {
    if ($installerInstructions.Contains($forbidden, [StringComparison]::OrdinalIgnoreCase)) {
        throw "Installer definition contains forbidden behavior: $forbidden"
    }
}

$requiredBuilderFragments = @(
    'FPVChaseAndTag-Setup.exe',
    'MANIFEST.json',
    'Portable package file integrity validation failed.',
    'OrganizerCredential\.dpapi',
    'FPVCT_SIGNING_CERT_THUMBPRINT',
    'signtool.exe',
    'Get-AuthenticodeSignature',
    'The generated installer is unsigned; a public release installer is forbidden.',
    'physicalInstallationValidated = $false'
)
foreach ($fragment in $requiredBuilderFragments) {
    if (-not $builder.Contains($fragment, [StringComparison]::Ordinal)) {
        throw "Installer builder is missing required validation fragment: $fragment"
    }
}

$fixtureRoot = Join-Path $projectRoot ('artifacts\tests\installer-package-' + [guid]::NewGuid().ToString('N'))
$fixtureDist = Join-Path $projectRoot 'dist'
$packagePath = Join-Path $fixtureDist (([IO.Path]::GetRandomFileName()) + '.zip')
$flatPackagePath = Join-Path $fixtureDist (([IO.Path]::GetRandomFileName()) + '.zip')
$fixtureArchiveRoot = Join-Path $fixtureRoot 'archive'
$fixturePayload = Join-Path $fixtureArchiveRoot 'FPV Chase & Tag'
$fixtureOutput = Join-Path $fixtureRoot 'output'
$fixtureWorking = Join-Path $fixtureRoot 'working'
$fakeCompiler = Join-Path $fixtureRoot 'fake-iscc.ps1'
$versionPropsPath = Join-Path $projectRoot 'build\Version.props'
[xml] $versionProps = Get-Content -LiteralPath $versionPropsPath -Raw
$version = [string] $versionProps.Project.PropertyGroup.FPVCTApplicationVersion

try {
    New-Item -ItemType Directory -Path $fixturePayload -Force | Out-Null
    New-Item -ItemType Directory -Path $fixtureDist -Force | Out-Null
    $appPath = Join-Path $fixturePayload 'FPVChaseAndTag.exe'
    [IO.File]::WriteAllBytes($appPath, [Text.Encoding]::UTF8.GetBytes('deterministic installer fixture'))
    $appInfo = Get-Item -LiteralPath $appPath
    $manifest = [ordered]@{
        schemaVersion = 1
        application = 'FPV Chase & Tag'
        version = $version
        target = 'Windows x64 self-contained'
        files = @([ordered]@{
            name = 'FPVChaseAndTag.exe'
            bytes = $appInfo.Length
            sha256 = (Get-FileHash -LiteralPath $appPath -Algorithm SHA256).Hash
        })
    }
    [IO.File]::WriteAllText(
        (Join-Path $fixturePayload 'MANIFEST.json'),
        (($manifest | ConvertTo-Json -Depth 5) + [Environment]::NewLine),
        [Text.UTF8Encoding]::new($false))
    Compress-Archive -Path (Join-Path $fixtureArchiveRoot '*') -DestinationPath $packagePath -CompressionLevel NoCompression

    $fakeCompilerSource = @'
param([Parameter(ValueFromRemainingArguments = $true)][string[]] $Arguments)
$output = $Arguments | Where-Object { $_ -like '/DInstallerOutputDir=*' } | Select-Object -First 1
if (-not $output) { exit 9 }
$directory = $output.Substring('/DInstallerOutputDir='.Length)
New-Item -ItemType Directory -Path $directory -Force | Out-Null
[IO.File]::WriteAllBytes((Join-Path $directory 'FPVChaseAndTag-Setup.exe'), [Text.Encoding]::UTF8.GetBytes('unsigned deterministic setup fixture'))
exit 0
'@
    [IO.File]::WriteAllText($fakeCompiler, $fakeCompilerSource, [Text.UTF8Encoding]::new($false))

    & (Join-Path $projectRoot 'tools\build-installer.ps1') `
        -PackagePath $packagePath `
        -InnoCompilerPath $fakeCompiler `
        -OutputDirectory $fixtureOutput `
        -WorkingDirectory $fixtureWorking
    if ($LASTEXITCODE -ne 0) {
        throw "Installer builder fixture failed with exit code $LASTEXITCODE."
    }
    $installer = Join-Path $fixtureOutput 'FPVChaseAndTag-Setup.exe'
    if (-not (Test-Path -LiteralPath $installer -PathType Leaf)) {
        throw 'Installer builder did not emit its exact updater asset name.'
    }
    $checksum = (Get-Content -LiteralPath (Join-Path $fixtureOutput 'FPVChaseAndTag-Setup.exe.sha256') -Raw).Trim()
    $expectedHash = (Get-FileHash -LiteralPath $installer -Algorithm SHA256).Hash.ToLowerInvariant()
    if ($checksum -ne "$expectedHash  FPVChaseAndTag-Setup.exe") {
        throw 'Installer checksum output is not deterministic or exact.'
    }

    $signedFailure = $null
    try {
        & (Join-Path $projectRoot 'tools\build-installer.ps1') `
            -PackagePath $packagePath `
            -InnoCompilerPath $fakeCompiler `
            -OutputDirectory $fixtureOutput `
            -WorkingDirectory $fixtureWorking `
            -RequireSigned
    }
    catch {
        $signedFailure = $_.Exception.Message
    }
    if ($signedFailure -notmatch 'requires FPVCT_SIGNING_CERT_THUMBPRINT') {
        throw 'The public-release signature gate did not reject an unsigned installer.'
    }

    Compress-Archive -Path (Join-Path $fixturePayload '*') -DestinationPath $flatPackagePath -CompressionLevel NoCompression
    $flatPackageFailure = $null
    try {
        & (Join-Path $projectRoot 'tools\build-installer.ps1') `
            -PackagePath $flatPackagePath `
            -InnoCompilerPath $fakeCompiler `
            -OutputDirectory $fixtureOutput `
            -WorkingDirectory $fixtureWorking
    }
    catch {
        $flatPackageFailure = $_.Exception.Message
    }
    if ($flatPackageFailure -notmatch 'unsafe archive path') {
        throw 'The installer builder did not reject a flat package without the bounded FPV Chase & Tag root folder.'
    }

    $archive = [IO.Compression.ZipFile]::Open($packagePath, [IO.Compression.ZipArchiveMode]::Update)
    try { $null = $archive.CreateEntry('FPV Chase & Tag/Logs./local.txt') }
    finally { $archive.Dispose() }
    $aliasFailure = $null
    try {
        & (Join-Path $projectRoot 'tools\build-installer.ps1') `
            -PackagePath $packagePath `
            -InnoCompilerPath $fakeCompiler `
            -OutputDirectory $fixtureOutput `
            -WorkingDirectory $fixtureWorking
    }
    catch { $aliasFailure = $_.Exception.Message }
    if ($aliasFailure -notmatch 'unsafe archive path') {
        throw 'The installer builder did not reject an ambiguous Windows directory name before extraction.'
    }
}
finally {
    foreach ($path in @(
        $packagePath,
        $flatPackagePath
    )) {
        if (Test-Path -LiteralPath $path -PathType Leaf) {
            Remove-Item -LiteralPath $path -Force
        }
    }
    if (Test-Path -LiteralPath $fixtureRoot -PathType Container) {
        Remove-Item -LiteralPath $fixtureRoot -Recurse -Force
    }
}

Write-Host 'PASS installer package: per-user definition, hostile-package validation, exact updater asset, checksum and signature gate.'
