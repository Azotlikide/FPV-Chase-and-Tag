[CmdletBinding()]
param(
    [switch] $IncludeNativeIce,

    [switch] $SkipNativeProcessTests,

    [switch] $IncludePrivateLanTest
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

function Invoke-BoundedTestProcess {
    param(
        [Parameter(Mandatory)]
        [string] $FilePath,

        [Parameter(Mandatory)]
        [string[]] $Arguments,

        [Parameter(Mandatory)]
        [string] $DisplayName,

        [ValidateRange(1, 1800)]
        [int] $TimeoutSeconds = 300
    )

    $startInfo = [Diagnostics.ProcessStartInfo]::new()
    $startInfo.FileName = $FilePath
    $startInfo.WorkingDirectory = $projectRoot
    $startInfo.UseShellExecute = $false
    $startInfo.CreateNoWindow = $true
    $startInfo.RedirectStandardOutput = $true
    $startInfo.RedirectStandardError = $true
    foreach ($argument in $Arguments) {
        $startInfo.ArgumentList.Add($argument)
    }

    $process = [Diagnostics.Process]::new()
    $process.StartInfo = $startInfo
    if (-not $process.Start()) {
        throw "Unable to start bounded test process: $DisplayName"
    }
    $stdoutTask = $process.StandardOutput.ReadToEndAsync()
    $stderrTask = $process.StandardError.ReadToEndAsync()
    try {
        if (-not $process.WaitForExit($TimeoutSeconds * 1000)) {
            $process.Kill($true)
            $null = $process.WaitForExit(5000)
            throw "$DisplayName exceeded its $TimeoutSeconds-second process timeout."
        }
        $process.WaitForExit()
        $stdout = $stdoutTask.GetAwaiter().GetResult()
        $stderr = $stderrTask.GetAwaiter().GetResult()
        if (-not [string]::IsNullOrEmpty($stdout)) {
            [Console]::Out.Write($stdout)
        }
        if (-not [string]::IsNullOrEmpty($stderr)) {
            [Console]::Error.Write($stderr)
        }
        $script:LASTEXITCODE = $process.ExitCode
    }
    finally {
        $process.Dispose()
    }
}

$projectRoot = [System.IO.Path]::GetFullPath((Split-Path -Parent $PSScriptRoot))
$nativeProcessDirectory = Join-Path $projectRoot 'artifacts\research\GameNetworkingSockets.Net\artifacts\native\win-x64'
$nativeProcessFiles = [ordered]@{
    GnsSha256      = 'GameNetworkingSockets.dll'
    AbseilSha256   = 'abseil_dll.dll'
    CryptoSha256   = 'libcrypto-3-x64.dll'
    ProtobufSha256 = 'libprotobuf.dll'
}
$nativeProcessHashes = @{}
$nativeProcessFixture = Join-Path $nativeProcessDirectory $nativeProcessFiles.GnsSha256
foreach ($nativeHashEnvironmentVariable in @(
    'FPVCT_GNS_SHA256',
    'FPVCT_ABSEIL_SHA256',
    'FPVCT_CRYPTO_SHA256',
    'FPVCT_PROTOBUF_SHA256')) {
    Remove-Item -LiteralPath "Env:$nativeHashEnvironmentVariable" -ErrorAction SilentlyContinue
}

if ($SkipNativeProcessTests -and $IncludeNativeIce) {
    throw 'SkipNativeProcessTests cannot be combined with IncludeNativeIce because the requested native scenarios would be contradictory.'
}
if ($SkipNativeProcessTests -and $IncludePrivateLanTest) {
    throw 'SkipNativeProcessTests cannot be combined with IncludePrivateLanTest because the private-LAN scenario requires the native fixture.'
}

if (-not $SkipNativeProcessTests -and -not (Test-Path -LiteralPath $nativeProcessFixture -PathType Leaf)) {
    throw "The pinned native process fixture is missing: $nativeProcessFixture. Build it with tools/build-gns-ice.ps1, or use -SkipNativeProcessTests only in an explicitly documented clean-checkout validation lane."
}

$presentNativeProcessFiles = @(
    $nativeProcessFiles.GetEnumerator() |
        Where-Object { Test-Path -LiteralPath (Join-Path $nativeProcessDirectory $_.Value) -PathType Leaf }
)
$missingNativeProcessFiles = @(
    $nativeProcessFiles.GetEnumerator() |
        Where-Object { -not (Test-Path -LiteralPath (Join-Path $nativeProcessDirectory $_.Value) -PathType Leaf) }
)
if ($presentNativeProcessFiles.Count -ne 0 -and $missingNativeProcessFiles.Count -ne 0) {
    $missingNames = ($missingNativeProcessFiles | ForEach-Object Value) -join ', '
    throw "The pinned native process fixture is incomplete; missing: $missingNames. Rebuild it with tools/build-gns-ice.ps1."
}
if (-not $SkipNativeProcessTests -and $missingNativeProcessFiles.Count -ne 0) {
    $missingNames = ($missingNativeProcessFiles | ForEach-Object Value) -join ', '
    throw "The pinned native process fixture is missing: $missingNames. Build it with tools/build-gns-ice.ps1, or use -SkipNativeProcessTests only in an explicitly documented clean-checkout validation lane."
}
if ($missingNativeProcessFiles.Count -eq 0) {
    foreach ($nativeProcessFile in $nativeProcessFiles.GetEnumerator()) {
        $nativeProcessPath = Join-Path $nativeProcessDirectory $nativeProcessFile.Value
        $nativeProcessSha256 = (Get-FileHash -LiteralPath $nativeProcessPath -Algorithm SHA256).Hash
        if ($nativeProcessSha256 -notmatch '^[A-Fa-f0-9]{64}$') {
            throw "The generated native process fixture has an invalid SHA-256 value: $($nativeProcessFile.Value)."
        }
        $nativeProcessHashes[$nativeProcessFile.Key] = $nativeProcessSha256.ToUpperInvariant()
    }
    $env:FPVCT_GNS_SHA256 = $nativeProcessHashes.GnsSha256
    $env:FPVCT_ABSEIL_SHA256 = $nativeProcessHashes.AbseilSha256
    $env:FPVCT_CRYPTO_SHA256 = $nativeProcessHashes.CryptoSha256
    $env:FPVCT_PROTOBUF_SHA256 = $nativeProcessHashes.ProtobufSha256
}

& (Join-Path $projectRoot 'tests\diagnose.tests.ps1')

if ($LASTEXITCODE -ne 0) {
    throw "PowerShell tests failed with exit code $LASTEXITCODE."
}

& (Join-Path $projectRoot 'tests\PublicationAudit.Tests.ps1')

if ($LASTEXITCODE -ne 0) {
    throw "Publication audit tests failed with exit code $LASTEXITCODE."
}

& (Join-Path $projectRoot 'tests\LicensePolicy.Tests.ps1')

if ($LASTEXITCODE -ne 0) {
    throw "License policy tests failed with exit code $LASTEXITCODE."
}

& (Join-Path $projectRoot 'tests\ReleaseLicenseGatePolicy.Tests.ps1')

if ($LASTEXITCODE -ne 0) {
    throw "Release license gate policy tests failed with exit code $LASTEXITCODE."
}

& (Join-Path $projectRoot 'tests\ReleaseEvidencePolicy.Tests.ps1')

if ($LASTEXITCODE -ne 0) {
    throw "Release evidence policy tests failed with exit code $LASTEXITCODE."
}

& (Join-Path $projectRoot 'tests\ReleaseEvidence.Tests.ps1')

if ($LASTEXITCODE -ne 0) {
    throw "Release evidence tests failed with exit code $LASTEXITCODE."
}

& (Join-Path $projectRoot 'tests\VersionIdentityPolicy.Tests.ps1')

if ($LASTEXITCODE -ne 0) {
    throw "Version identity policy tests failed with exit code $LASTEXITCODE."
}

& (Join-Path $projectRoot 'tests\ReleaseNotesGenerator.Tests.ps1')

if ($LASTEXITCODE -ne 0) {
    throw "Release-note generator tests failed with exit code $LASTEXITCODE."
}

& (Join-Path $projectRoot 'tests\CodeQlPolicy.Tests.ps1')

if ($LASTEXITCODE -ne 0) {
    throw "CodeQL availability policy tests failed with exit code $LASTEXITCODE."
}

& (Join-Path $projectRoot 'tests\CloudflareDeploymentScriptPolicy.Tests.ps1')

if ($LASTEXITCODE -ne 0) {
    throw "Cloudflare deployment script policy tests failed with exit code $LASTEXITCODE."
}

& (Join-Path $projectRoot 'tests\InstallerPackage.Tests.ps1')

if ($LASTEXITCODE -ne 0) {
    throw "Application installer package tests failed with exit code $LASTEXITCODE."
}

& (Join-Path $projectRoot 'tests\PackageDependencyFetch.Tests.ps1')

if ($LASTEXITCODE -ne 0) {
    throw "Package dependency policy tests failed with exit code $LASTEXITCODE."
}

& (Join-Path $projectRoot 'tests\NativeBuildFingerprint.Tests.ps1')

if ($LASTEXITCODE -ne 0) {
    throw "Native build fingerprint policy tests failed with exit code $LASTEXITCODE."
}

& (Join-Path $projectRoot 'tests\NativeProcessDiagnostics.Tests.ps1')

if ($LASTEXITCODE -ne 0) {
    throw "Native process diagnostic filtering tests failed with exit code $LASTEXITCODE."
}

& (Join-Path $projectRoot 'tests\ArchitectureBoundary.Tests.ps1')

if ($LASTEXITCODE -ne 0) {
    throw "Architecture boundary tests failed with exit code $LASTEXITCODE."
}

& (Join-Path $projectRoot 'tests\LockedRestorePolicy.Tests.ps1')

if ($LASTEXITCODE -ne 0) {
    throw "Locked restore policy tests failed with exit code $LASTEXITCODE."
}

& (Join-Path $projectRoot 'tests\DeterministicZip.Tests.ps1')

if ($LASTEXITCODE -ne 0) {
    throw "Deterministic ZIP tests failed with exit code $LASTEXITCODE."
}

& (Join-Path $projectRoot 'tests\ReleaseSbomPolicy.Tests.ps1')

if ($LASTEXITCODE -ne 0) {
    throw "Release SBOM policy tests failed with exit code $LASTEXITCODE."
}

& (Join-Path $projectRoot 'tests\DependencyAuditPolicy.Tests.ps1')

if ($LASTEXITCODE -ne 0) {
    throw "Dependency audit policy tests failed with exit code $LASTEXITCODE."
}

& (Join-Path $projectRoot 'tests\ProcessTimeoutPolicy.Tests.ps1')

if ($LASTEXITCODE -ne 0) {
    throw "Process timeout policy tests failed with exit code $LASTEXITCODE."
}

& (Join-Path $projectRoot 'tests\SourceQualityPolicy.Tests.ps1')

if ($LASTEXITCODE -ne 0) {
    throw "Source quality policy tests failed with exit code $LASTEXITCODE."
}

& (Join-Path $projectRoot 'tests\AdversarialQualityPolicy.Tests.ps1')

if ($LASTEXITCODE -ne 0) {
    throw "Adversarial quality policy tests failed with exit code $LASTEXITCODE."
}

& (Join-Path $projectRoot 'tests\UiCompatibilityPolicy.Tests.ps1')

if ($LASTEXITCODE -ne 0) {
    throw "UI compatibility policy tests failed with exit code $LASTEXITCODE."
}

& (Join-Path $projectRoot 'tests\UiPreviewAssertions.Tests.ps1')

if ($LASTEXITCODE -ne 0) {
    throw "UI preview semantic assertion tests failed with exit code $LASTEXITCODE."
}

& (Join-Path $projectRoot 'tests\InstallerLifecyclePolicy.Tests.ps1')

if ($LASTEXITCODE -ne 0) {
    throw "Installer lifecycle policy tests failed with exit code $LASTEXITCODE."
}

& (Join-Path $projectRoot 'tests\InstallerLifecycleManifest.Tests.ps1')

if ($LASTEXITCODE -ne 0) {
    throw "Installer lifecycle manifest tests failed with exit code $LASTEXITCODE."
}

& (Join-Path $projectRoot 'tests\InstallerLifecycleEvidence.Tests.ps1')

if ($LASTEXITCODE -ne 0) {
    throw "Installer lifecycle evidence tests failed with exit code $LASTEXITCODE."
}

& (Join-Path $projectRoot 'tests\PackagePreflightPolicy.Tests.ps1')

if ($LASTEXITCODE -ne 0) {
    throw "Package preflight policy tests failed with exit code $LASTEXITCODE."
}

& (Join-Path $projectRoot 'tests\ReleaseProvenancePolicy.Tests.ps1')

if ($LASTEXITCODE -ne 0) {
    throw "Release provenance policy tests failed with exit code $LASTEXITCODE."
}

& (Join-Path $projectRoot 'tests\ToolchainPolicy.Tests.ps1')

if ($LASTEXITCODE -ne 0) {
    throw "Toolchain policy tests failed with exit code $LASTEXITCODE."
}

& (Join-Path $projectRoot 'tests\TestAggregatePolicy.Tests.ps1')

if ($LASTEXITCODE -ne 0) {
    throw "Test aggregate policy tests failed with exit code $LASTEXITCODE."
}

& (Join-Path $projectRoot 'tests\NetworkTestLabel.Tests.ps1')
if ($LASTEXITCODE -ne 0) {
    throw "Network harness label tests failed with exit code $LASTEXITCODE."
}

& (Join-Path $projectRoot 'tests\TelemetryModule.Tests.ps1')

if ($LASTEXITCODE -ne 0) {
    throw "Telemetry module tests failed with exit code $LASTEXITCODE."
}

& (Join-Path $projectRoot 'tests\DroneProfileProbeModule.Tests.ps1')

if ($LASTEXITCODE -ne 0) {
    throw "Drone-profile probe module tests failed with exit code $LASTEXITCODE."
}

& (Join-Path $projectRoot 'tests\InstallTelemetryMod.Tests.ps1')

if ($LASTEXITCODE -ne 0) {
    throw "Installer tests failed with exit code $LASTEXITCODE."
}

& (Join-Path $projectRoot 'tests\DroneProfileProbeInstaller.Tests.ps1')

if ($LASTEXITCODE -ne 0) {
    throw "Drone-profile probe installer tests failed with exit code $LASTEXITCODE."
}

$localDotnet = Join-Path $projectRoot '.dotnet\dotnet.exe'
$dotnet = if (Test-Path -LiteralPath $localDotnet) { $localDotnet } else { 'dotnet' }
$env:DOTNET_CLI_HOME = Join-Path $projectRoot 'artifacts\dotnet-cli-home'
$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
$env:DOTNET_SKIP_FIRST_TIME_EXPERIENCE = '1'
New-Item -ItemType Directory -Path $env:DOTNET_CLI_HOME -Force | Out-Null
$buildParameters = @{
    Configuration = 'Release'
}
if ($nativeProcessHashes.Count -ne 0) {
    foreach ($nativeProcessHash in $nativeProcessHashes.GetEnumerator()) {
        $buildParameters[$nativeProcessHash.Key] = $nativeProcessHash.Value
    }
}
& (Join-Path $projectRoot 'tools\build.ps1') @buildParameters
if ($LASTEXITCODE -ne 0) {
    throw "Build failed with exit code $LASTEXITCODE."
}

& (Join-Path $projectRoot 'tests\TelemetryProbe.Tests.ps1')
if ($LASTEXITCODE -ne 0) {
    throw "Telemetry probe CLI tests failed with exit code $LASTEXITCODE."
}

$aggregateUpdaterPublishRoot = Join-Path $projectRoot 'artifacts\tests\portable-updater-aggregate\publish'
if (Test-Path -LiteralPath $aggregateUpdaterPublishRoot -PathType Container) {
    Remove-Item -LiteralPath $aggregateUpdaterPublishRoot -Recurse -Force
}
New-Item -ItemType Directory -Path $aggregateUpdaterPublishRoot -Force | Out-Null
$aggregateUpdaterProject = Join-Path $projectRoot 'src\FPVChaseAndTag.Updater\FPVChaseAndTag.Updater.csproj'
& $dotnet publish $aggregateUpdaterProject `
    --configuration Release `
    --runtime win-x64 `
    --self-contained true `
    --output $aggregateUpdaterPublishRoot `
    --no-restore `
    --nologo `
    --disable-build-servers `
    --maxcpucount:1 `
    -t:Rebuild `
    -p:Deterministic=true `
    -p:ContinuousIntegrationBuild=true `
    -p:PublishSingleFile=true `
    -p:IncludeNativeLibrariesForSelfExtract=true `
    -p:EnableCompressionInSingleFile=true `
    -p:DebugType=None `
    -p:DebugSymbols=false `
    -p:PublishTrimmed=false `
    -p:PublishReadyToRun=false
if ($LASTEXITCODE -ne 0) {
    throw "Dedicated updater aggregate publication failed with exit code $LASTEXITCODE."
}
$aggregateUpdaterExecutable = Join-Path $aggregateUpdaterPublishRoot 'FPVChaseAndTag.Updater.exe'
$aggregateUpdaterEntries = @(Get-ChildItem -LiteralPath $aggregateUpdaterPublishRoot -Force)
if ($aggregateUpdaterEntries.Count -ne 1 -or
    -not (Test-Path -LiteralPath $aggregateUpdaterExecutable -PathType Leaf) -or
    (Get-Item -LiteralPath $aggregateUpdaterExecutable).Length -le 0) {
    throw 'The aggregate did not produce exactly one isolated dedicated updater executable.'
}
& (Join-Path $projectRoot 'tests\PortableUpdaterProcess.Tests.ps1') `
    -UpdaterPath $aggregateUpdaterExecutable
if ($LASTEXITCODE -ne 0) {
    throw "Portable updater process lifecycle tests failed with exit code $LASTEXITCODE."
}

$testAssembly = Join-Path $projectRoot 'tests\FPVChaseAndTag.Telemetry.Tests\bin\Release\net10.0\FPVChaseAndTag.Telemetry.Tests.dll'
Invoke-BoundedTestProcess -FilePath $dotnet -Arguments @($testAssembly) -DisplayName 'Telemetry tests'
if ($LASTEXITCODE -ne 0) {
    throw "Telemetry tests failed with exit code $LASTEXITCODE."
}

$coreTestAssembly = Join-Path $projectRoot 'tests\FPVChaseAndTag.Core.Tests\bin\Release\net10.0\FPVChaseAndTag.Core.Tests.dll'
Invoke-BoundedTestProcess -FilePath $dotnet -Arguments @($coreTestAssembly) -DisplayName 'Core rules tests'
if ($LASTEXITCODE -ne 0) {
    throw "Core rules tests failed with exit code $LASTEXITCODE."
}

$appTestAssembly = Join-Path $projectRoot 'tests\FPVChaseAndTag.App.Tests\bin\Release\net10.0-windows\FPVChaseAndTag.App.Tests.dll'
Invoke-BoundedTestProcess -FilePath $dotnet -Arguments @($appTestAssembly) -DisplayName 'Desktop app tests'
if ($LASTEXITCODE -ne 0) {
    throw "Desktop app tests failed with exit code $LASTEXITCODE."
}

$updateTestAssembly = Join-Path $projectRoot 'tests\FPVChaseAndTag.Updates.Tests\bin\Release\net10.0\FPVChaseAndTag.Updates.Tests.dll'
Invoke-BoundedTestProcess -FilePath $dotnet -Arguments @($updateTestAssembly) -DisplayName 'Application update tests'
if ($LASTEXITCODE -ne 0) {
    throw "Application update tests failed with exit code $LASTEXITCODE."
}

& (Join-Path $projectRoot 'tests\AppUi.Tests.ps1')
if ($LASTEXITCODE -ne 0) {
    throw "Desktop UI structure tests failed with exit code $LASTEXITCODE."
}

& (Join-Path $projectRoot 'tests\UiDocumentation.Tests.ps1')
if ($LASTEXITCODE -ne 0) {
    throw "UI documentation tests failed with exit code $LASTEXITCODE."
}

$networkingTestAssembly = Join-Path $projectRoot 'tests\FPVChaseAndTag.Networking.Tests\bin\Release\net10.0-windows\FPVChaseAndTag.Networking.Tests.dll'
$networkingArguments = @($networkingTestAssembly)
if ($SkipNativeProcessTests) {
    $networkingArguments += '--without-local-listeners'
}
Invoke-BoundedTestProcess -FilePath $dotnet -Arguments $networkingArguments -DisplayName 'Networking tests'
if ($LASTEXITCODE -ne 0) {
    throw "Networking tests failed with exit code $LASTEXITCODE."
}

$integrationTestAssembly = Join-Path $projectRoot 'tests\FPVChaseAndTag.Integration.Tests\bin\Release\net10.0-windows\FPVChaseAndTag.Integration.Tests.dll'
Invoke-BoundedTestProcess -FilePath $dotnet -Arguments @($integrationTestAssembly) -DisplayName 'Integration tests'
if ($LASTEXITCODE -ne 0) {
    throw "Real-integration preparation tests failed with exit code $LASTEXITCODE."
}

$signalingTestAssembly = Join-Path $projectRoot 'tests\FPVChaseAndTag.Signaling.Tests\bin\Release\net10.0\FPVChaseAndTag.Signaling.Tests.dll'
Invoke-BoundedTestProcess -FilePath $dotnet -Arguments @($signalingTestAssembly) -DisplayName 'Signaling tests'
if ($LASTEXITCODE -ne 0) {
    throw "Signaling tests failed with exit code $LASTEXITCODE."
}

$adversarialTestAssembly = Join-Path $projectRoot 'tests\FPVChaseAndTag.Adversarial.Tests\bin\Release\net10.0-windows\win-x64\FPVChaseAndTag.Adversarial.Tests.dll'
Invoke-BoundedTestProcess -FilePath $dotnet -Arguments @($adversarialTestAssembly) -DisplayName 'Deterministic adversarial and bounded soak tests'
if ($LASTEXITCODE -ne 0) {
    throw "Deterministic adversarial tests failed with exit code $LASTEXITCODE."
}

if ($SkipNativeProcessTests) {
    Write-Host 'SKIP native process scenarios: NetworkingDemo, GnsSecurity and GnsLan were explicitly excluded because this validation lane has no pinned generated GNS fixture. This result does not validate native process transport.'
}
else {
    & (Join-Path $projectRoot 'tests\NetworkingDemo.Tests.ps1')
    if ($LASTEXITCODE -ne 0) {
        throw "Networking demo tests failed with exit code $LASTEXITCODE."
    }

    & (Join-Path $projectRoot 'tests\GnsSecurity.Tests.ps1')
    if ($LASTEXITCODE -ne 0) {
        throw "GameNetworkingSockets security tests failed with exit code $LASTEXITCODE."
    }

    if ($IncludePrivateLanTest) {
        & (Join-Path $projectRoot 'tests\GnsLan.Tests.ps1')
        if ($LASTEXITCODE -ne 0) {
            throw "GameNetworkingSockets LAN tests failed with exit code $LASTEXITCODE."
        }
    }
    else {
        Write-Host 'SKIP private-LAN-interface process scenario: opening a private-interface listener can trigger Windows Firewall consent. Use -IncludePrivateLanTest only with explicit consent or on an isolated release runner.'
    }
}

& (Join-Path $projectRoot 'tests\SignalingService.Tests.ps1')
if ($LASTEXITCODE -ne 0) {
    throw "Signaling service process integration tests failed with exit code $LASTEXITCODE."
}

if ($IncludeNativeIce) {
    & (Join-Path $projectRoot 'tests\GnsIceSignaling.Tests.ps1')
    if ($LASTEXITCODE -ne 0) {
        throw "Native GNS ICE signaling tests failed with exit code $LASTEXITCODE."
    }

    & (Join-Path $projectRoot 'tests\NetworkTestApp.Tests.ps1')
    if ($LASTEXITCODE -ne 0) {
        throw "Portable Network Test app integration tests failed with exit code $LASTEXITCODE."
    }
}

$iceResult = if ($IncludeNativeIce) { 'native ICE signaling and portable app scenarios were executed locally' } else { 'native ICE/app process scenarios were not requested' }
$nativeProcessResult = if ($SkipNativeProcessTests) {
    'the three generated-fixture native process scenarios were explicitly excluded'
}
elseif ($IncludePrivateLanTest) {
    'the three generated-fixture native process scenarios were executed'
}
else {
    'native networking and GNS security were executed; the consent-gated private-LAN-interface scenario was not requested'
}
Write-Host "Deterministic test commands completed without a reported failure; review any explicit SKIP lines above for unavailable fixtures or physical scenarios. $nativeProcessResult; $iceResult."
