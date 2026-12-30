[CmdletBinding()]
param(
    [string] $RunId,
    [switch] $IncludeSetupFixture,
    [string] $SetupFixtureDirectory = 'artifacts/tests/fixtures'
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$projectRoot = [IO.Path]::GetFullPath((Split-Path -Parent $PSScriptRoot))
. (Join-Path $projectRoot 'tools/HarnessPackage.ps1')
$layout = Get-HarnessLayout $projectRoot 'private-match-test' $RunId
$zip = Join-Path $layout.Dist 'FPVChaseAndTag-PrivateMatchTest-win-x64.zip'
$extractRoot = Join-Path $layout.Artifact ('check-' + [guid]::NewGuid().ToString('N'))
$manifest = Expand-VerifiedHarness $projectRoot $layout.Publish $zip $extractRoot
Assert-HarnessNativeRuntime $extractRoot

[xml] $project = Get-Content -LiteralPath (Join-Path $projectRoot 'src/FPVChaseAndTag.PrivateMatchTest/FPVChaseAndTag.PrivateMatchTest.csproj') -Raw
if ($manifest.schemaVersion -ne 1 -or $manifest.version -cne $project.Project.PropertyGroup.Version -or
    $manifest.ue4ssArchiveIncluded -isnot [bool] -or $manifest.ue4ssArchiveIncluded -or
    $manifest.projectLicense -cne 'GPL-3.0-only' -or $manifest.target -cne 'Windows x64 self-contained') {
    throw 'Invalid harness version, license or redistribution policy.'
}
$readme = Get-Content -LiteralPath (Join-Path $extractRoot 'README-EN.txt') -Raw
if (-not $readme.Contains('SIMULATION / DEMO') -or $readme -match '\d+\.\d+\.\d+-preview') {
    throw 'Review the harness scope and remove stale version references.'
}
if ($manifest.application -ne 'FPV Chase & Tag — Private Match Test' -or
    $manifest.signed -or
    -not $manifest.requiresRealTelemetry -or $manifest.simulationAccepted -or
    -not $manifest.gameNetworkingSocketsIce -or
    $manifest.gameNetworkingSocketsSha256 -notmatch '^[A-Fa-f0-9]{64}$' -or
    $manifest.turnRelayIncluded -or
    $manifest.multiplayerGameValidation -or -not $manifest.telemetrySetupIncluded -or
    -not $manifest.localInstallConsentRequired -or
    $readme -notmatch 'APPROVED SOLO TELEMETRY ONLY' -or $readme -notmatch '--endpoint' -or
    $readme -notmatch 'FPVCT_SIGNALING_ENDPOINT' -or $readme -match '\.exe (host|client|preflight)\b' -or
    $manifest.validationBoundary -ne 'approved-solo-telemetry-only' -or
    $manifest.PSObject.Properties.Name -contains 'commercialUseAllowed') {
    throw 'The private-match package manifest overstates or misstates its validation.'
}

$expected = @(
    'FPVChaseAndTag-PrivateMatchTest.exe',
    'GameNetworkingSockets.dll',
    'README-EN.txt',
    'Documentation/UE4SS-LICENSE.txt',
    'InstallerPayload\tools\install-telemetry-mod.ps1',
    'InstallerPayload\tools\uninstall-telemetry-mod.ps1',
    'InstallerPayload\mods\FPVChaseAndTagTelemetry\scripts\main.lua'
)
foreach ($name in $expected) {
    if (-not (Test-Path -LiteralPath (Join-Path $extractRoot $name) -PathType Leaf)) {
        throw "Missing package file: $name"
    }
}
$packageReadmes = @($manifest.files | ForEach-Object { [string]$_.name } | Where-Object { $_ -like 'README-*.txt' })
if ($packageReadmes.Count -ne 1 -or $packageReadmes[0] -ne 'README-EN.txt') {
    throw "The English-only private-match package must contain only README-EN.txt; found: $($packageReadmes -join ', ')"
}
$nativeHash = (Get-FileHash -LiteralPath (Join-Path $extractRoot 'GameNetworkingSockets.dll') -Algorithm SHA256).Hash
if ($nativeHash -ne [string]$manifest.gameNetworkingSocketsSha256) {
    throw 'The package native library does not match its compiled fingerprint.'
}
$manager = Get-Content -LiteralPath (Join-Path $projectRoot 'src/FPVChaseAndTag.Installation/TelemetryInstallationManager.cs') -Raw
$pins = [regex]::Matches($manager, 'new\("([^"]+)",\s*([0-9_]+),\s*"([A-F0-9]{64})"\)')
if ($pins.Count -ne 4) { throw 'Review changes to the installer payload inventory.' }
foreach ($pin in $pins) {
    $relative = $pin.Groups[1].Value
    if ($relative -ceq 'artifacts/downloads/UE4SS_v3.0.1.zip') { continue }
    if ("InstallerPayload\$($relative.Replace('/', '\'))" -cnotin $expected) {
        throw 'Unexpected harness installer source path.'
    }
    $file = Get-Item -LiteralPath (Join-Path $extractRoot "InstallerPayload/$relative")
    if ($file.Length -ne [long] $pin.Groups[2].Value.Replace('_', '') -or
        (Get-FileHash -LiteralPath $file.FullName).Hash -cne $pin.Groups[3].Value) {
        throw 'The packaged installer payload differs from the manager pins.'
    }
}

$helpStart = [Diagnostics.ProcessStartInfo]::new((Join-Path $extractRoot 'FPVChaseAndTag-PrivateMatchTest.exe'))
$helpStart.UseShellExecute = $false
$helpStart.CreateNoWindow = $true
$helpStart.RedirectStandardOutput = $true
$helpStart.RedirectStandardError = $true
$helpStart.ArgumentList.Add('--help')
$process = [Diagnostics.Process]::Start($helpStart)
try {
    $stdout = $process.StandardOutput.ReadToEndAsync()
    $stderr = $process.StandardError.ReadToEndAsync()
    if (-not $process.WaitForExit(10000)) {
        $process.Kill($true)
        throw 'Packaged executable help exceeded its 10-second process timeout.'
    }
    $help = $stdout.GetAwaiter().GetResult()
    if ($process.ExitCode -ne 0 -or $stderr.GetAwaiter().GetResult() -or
        $help -notmatch 'approved solo tests' -or $help -notmatch 'SIMULATION / DEMO' -or
        $help -notmatch 'UE4SS 3.0.1 from GitHub' -or $help -notmatch '--endpoint or FPVCT_SIGNALING_ENDPOINT' -or
        $help -match '\.exe (host|client|preflight)\b') {
        throw 'Packaged help must distinguish solo telemetry from network-only probes.'
    }
}
finally { $process.Dispose() }

# The optional fixture uses an audited local test copy only. Never discover or copy the live installation.
$archive = Join-Path $projectRoot 'artifacts/downloads/UE4SS_v3.0.1.zip'
$archiveHash = '4B47D4BCEDDD2F561A4E395BFA00924CCFC945AF576A2D0C613E6537846C57EC'
$gameHash = '7ADECB40BA7D89829B5B280343C8BE0BBD27C29F6C6249EEE39975D14060A38C'
$pins = @{
    'ApprovedUe4ssArchiveSha256' = $archiveHash
    'ApprovedGameExecutableSha256' = $gameHash
}
if ($manager -notmatch 'public const string CurrentInstallerVersion = "(\d+\.\d+\.\d+)";') {
    throw 'Missing installer version.'
}
$installerVersion = $Matches[1]
$pins['CurrentInstallerVersion'] = $installerVersion
$assembly = [Reflection.PortableExecutable.PEReader]::new([IO.File]::OpenRead((Join-Path $extractRoot 'FPVChaseAndTag.Installation.dll')))
try {
    $metadata = [Reflection.Metadata.PEReaderExtensions]::GetMetadataReader($assembly)
    foreach ($handle in $metadata.FieldDefinitions) {
        $field = $metadata.GetFieldDefinition($handle)
        $key = $metadata.GetString($field.Name)
        if (-not $pins.ContainsKey($key)) { continue }
        $value = $metadata.GetConstant($field.GetDefaultValue())
        if ([Text.Encoding]::Unicode.GetString($metadata.GetBlobBytes($value.Value)) -cne $pins[$key]) {
            throw 'The packaged installation manager would not use the verified local fixture.'
        }
        $pins.Remove($key)
    }
}
finally { $assembly.Dispose() }
if ($pins.Count -ne 0) { throw 'A compiled installer pin is missing.' }
if ($IncludeSetupFixture) {
    $fixtureDirectory = [IO.Path]::GetFullPath($SetupFixtureDirectory, $projectRoot)
    $allowed = (Join-Path $projectRoot 'artifacts/tests') + [IO.Path]::DirectorySeparatorChar
    if (-not $fixtureDirectory.StartsWith($allowed, [StringComparison]::OrdinalIgnoreCase)) {
        throw 'Offline setup inputs must stay inside the isolated tests directory.'
    }
    $fixtureExecutable = Join-Path $fixtureDirectory 'Uncrashed-Win64-Shipping.exe'
    foreach ($source in $archive, $fixtureExecutable) {
        for ($parent = [IO.FileInfo]::new($source).Directory; $parent; $parent = $parent.Parent) {
            if ($parent.Exists -and ($parent.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
                throw 'Offline setup inputs cannot traverse links.'
            }
        }
        if (-not [IO.File]::Exists($source) -or ([IO.File]::GetAttributes($source) -band [IO.FileAttributes]::ReparsePoint)) {
            throw 'Offline setup requires a verified archive and an audited local executable fixture.'
        }
    }
    if ((Get-Item -LiteralPath $archive).Length -ne 5523402 -or
        (Get-FileHash -LiteralPath $archive).Hash -cne $archiveHash -or
        (Get-FileHash -LiteralPath $fixtureExecutable).Hash -cne $gameHash) {
        throw 'Offline setup fixture integrity check failed.'
    }
    $fixtureRoot = Join-Path $layout.Artifact ('fixture-' + [guid]::NewGuid().ToString('N'))
    $binaryRoot = Join-Path $fixtureRoot 'Uncrashed\Binaries\Win64'
    $stateRoot = Join-Path $fixtureRoot 'state'
    $stagingRoot = Join-Path $fixtureRoot 'staging'
    New-Item -ItemType Directory -Path (Join-Path $binaryRoot 'Mods') -Force | Out-Null
    Copy-Item -LiteralPath $fixtureExecutable -Destination (Join-Path $binaryRoot 'Uncrashed-Win64-Shipping.exe')
    [IO.File]::WriteAllText(
        (Join-Path $binaryRoot 'Mods\mods.txt'),
        "OtherMod : 1$([Environment]::NewLine)",
        [Text.UTF8Encoding]::new($false))

    $staged = Join-Path $stagingRoot "$installerVersion/artifacts/downloads/UE4SS_v3.0.1.zip"
    $null = [IO.Directory]::CreateDirectory((Split-Path -Parent $staged))
    [IO.File]::Copy($archive, $staged)
    $lease = [IO.File]::OpenRead($staged)
    try {
        if ($lease.Length -ne 5523402 -or (Get-FileHash -InputStream $lease).Hash -cne $archiveHash) {
            throw 'The staged offline archive failed verification.'
        }
        function Invoke-OfflineSetup {
            param([string[]] $Arguments)
            $start = [Diagnostics.ProcessStartInfo]::new((Join-Path $extractRoot 'FPVChaseAndTag-PrivateMatchTest.exe'))
            $start.UseShellExecute = $false
            $start.CreateNoWindow = $true
            $start.WorkingDirectory = $fixtureRoot
            $start.Environment['FPVCT_ENABLE_TEST_OVERRIDES'] = '1'
            $start.Environment['FPVCT_TEST_INSTALL_STATE_ROOT'] = $stateRoot
            $start.Environment['FPVCT_TEST_INSTALLER_STAGING_ROOT'] = $stagingRoot
            foreach ($argument in $Arguments) { $start.ArgumentList.Add($argument) }
            $child = [Diagnostics.Process]::Start($start)
            try {
                if (-not $child.WaitForExit(90000)) {
                    $child.Kill($true)
                    throw 'Offline setup fixture timed out.'
                }
                if ($child.ExitCode -ne 0) { throw 'Offline setup fixture command failed.' }
            }
            finally { $child.Dispose() }
        }
        Invoke-OfflineSetup @('setup', '--game-dir', $binaryRoot, '--consent', 'INSTALL')
        if (-not (Test-Path -LiteralPath (Join-Path $binaryRoot 'UE4SS.dll') -PathType Leaf) -or
            -not (Test-Path -LiteralPath (Join-Path $binaryRoot 'Mods\FPVChaseAndTagTelemetry\Scripts\main.lua') -PathType Leaf) -or
            -not (Test-Path -LiteralPath (Join-Path $stateRoot 'install-manifest.json') -PathType Leaf)) {
            throw 'Packaged managed setup did not produce the expected manifest-driven installation.'
        }

        Invoke-OfflineSetup @('status')
        [IO.File]::AppendAllText(
            (Join-Path $binaryRoot 'Mods\mods.txt'),
            "LaterMod : 1$([Environment]::NewLine)",
            [Text.UTF8Encoding]::new($false))
        Invoke-OfflineSetup @('remove', '--consent', 'REMOVE')
        $remainingMods = [IO.File]::ReadAllText((Join-Path $binaryRoot 'Mods\mods.txt'))
        if ($remainingMods -notmatch '(?m)^OtherMod\s*:\s*1\s*$' -or
            $remainingMods -notmatch '(?m)^LaterMod\s*:\s*1\s*$' -or
            $remainingMods -match '(?m)^FPVChaseAndTagTelemetry\s*:') {
            throw 'Packaged managed removal did not preserve unrelated mod entries.'
        }
        if ((Test-Path -LiteralPath (Join-Path $binaryRoot 'UE4SS.dll')) -or
            (Test-Path -LiteralPath (Join-Path $stateRoot 'install-manifest.json'))) {
            throw 'Packaged managed removal left active owned files or manifest behind.'
        }
        Write-Host 'PASS packaged telemetry setup/status/removal with local consent and drift preservation.'
    }
    finally { $lease.Dispose() }
}
else {
    Write-Host 'SKIP offline setup fixture. Use -IncludeSetupFixture with both verified local inputs.'
}

$zipHash = (Get-FileHash -LiteralPath $zip -Algorithm SHA256).Hash
Write-Host "PASS private-match package manifest and standalone executable. ZIP SHA256=$zipHash"
Write-Host 'Only approved solo telemetry is in scope. No game was launched.'
