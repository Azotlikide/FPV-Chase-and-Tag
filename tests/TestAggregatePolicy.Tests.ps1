[CmdletBinding()]
param()

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$projectRoot = [IO.Path]::GetFullPath((Split-Path -Parent $PSScriptRoot))
$aggregate = Get-Content -LiteralPath (Join-Path $projectRoot 'tools\test.ps1') -Raw
$ciWorkflow = Get-Content -LiteralPath (Join-Path $projectRoot '.github\workflows\ci.yml') -Raw
$releaseWorkflow = Get-Content -LiteralPath (Join-Path $projectRoot '.github\workflows\release-draft.yml') -Raw
$packageTest = Get-Content -LiteralPath (Join-Path $projectRoot 'tests\AppPackage.Tests.ps1') -Raw
$validation = Get-Content -LiteralPath (Join-Path $projectRoot 'docs\validation.md') -Raw
$decision = Get-Content -LiteralPath (Join-Path $projectRoot 'docs\decisions\0022-explicit-native-process-test-gate.md') -Raw

foreach ($fragment in @(
    '[switch] $SkipNativeProcessTests',
    '[switch] $IncludePrivateLanTest',
    'if ($SkipNativeProcessTests -and $IncludeNativeIce)',
    'if ($SkipNativeProcessTests -and $IncludePrivateLanTest)',
    'if (-not $SkipNativeProcessTests -and -not (Test-Path -LiteralPath $nativeProcessFixture -PathType Leaf))',
    "'tests\NetworkingDemo.Tests.ps1'",
    "'tests\GnsSecurity.Tests.ps1'",
    "'tests\GnsLan.Tests.ps1'",
    'This result does not validate native process transport.',
    'opening a private-interface listener can trigger Windows Firewall consent'
)) {
    if ($aggregate.IndexOf($fragment, [StringComparison]::Ordinal) -lt 0) {
        throw "The test aggregate is missing an explicit native-process gate requirement: $fragment"
    }
}

foreach ($releaseEvidenceTest in @('ReleaseEvidencePolicy.Tests.ps1', 'ReleaseEvidence.Tests.ps1')) {
    if (([regex]::Matches($aggregate, [regex]::Escape($releaseEvidenceTest))).Count -ne 1) {
        throw "The default aggregate must run $releaseEvidenceTest exactly once."
    }
}
if (([regex]::Matches($aggregate, [regex]::Escape('LicensePolicy.Tests.ps1'))).Count -ne 1) {
    throw 'The default aggregate must run LicensePolicy.Tests.ps1 exactly once.'
}
if (([regex]::Matches($aggregate, [regex]::Escape('ReleaseLicenseGatePolicy.Tests.ps1'))).Count -ne 1) {
    throw 'The default aggregate must run ReleaseLicenseGatePolicy.Tests.ps1 exactly once.'
}
foreach ($droneProfileTest in @('DroneProfileProbeModule.Tests.ps1', 'DroneProfileProbeInstaller.Tests.ps1')) {
    if (([regex]::Matches($aggregate, [regex]::Escape($droneProfileTest))).Count -ne 1) {
        throw "The default aggregate must run $droneProfileTest exactly once."
    }
}
foreach ($requiredBoundaryTest in @('VersionIdentityPolicy.Tests.ps1', 'NativeProcessDiagnostics.Tests.ps1', 'ArchitectureBoundary.Tests.ps1', 'LockedRestorePolicy.Tests.ps1', 'DeterministicZip.Tests.ps1', 'ReleaseSbomPolicy.Tests.ps1', 'DependencyAuditPolicy.Tests.ps1', 'ProcessTimeoutPolicy.Tests.ps1', 'SourceQualityPolicy.Tests.ps1', 'UiCompatibilityPolicy.Tests.ps1', 'UiPreviewAssertions.Tests.ps1', 'InstallerLifecyclePolicy.Tests.ps1', 'InstallerLifecycleManifest.Tests.ps1', 'InstallerLifecycleEvidence.Tests.ps1', 'PackagePreflightPolicy.Tests.ps1', 'ReleaseProvenancePolicy.Tests.ps1', 'ToolchainPolicy.Tests.ps1', 'AdversarialQualityPolicy.Tests.ps1', 'PortableUpdaterProcess.Tests.ps1')) {
    if (([regex]::Matches($aggregate, [regex]::Escape($requiredBoundaryTest))).Count -ne 1) {
        throw "The default aggregate must run $requiredBoundaryTest exactly once."
    }
}
foreach ($requiredTest in @('ReleaseNotesGenerator.Tests.ps1', 'UiDocumentation.Tests.ps1', 'NetworkTestLabel.Tests.ps1', 'TelemetryProbe.Tests.ps1')) {
    if (([regex]::Matches($aggregate, [regex]::Escape($requiredTest))).Count -ne 1) {
        throw "The default aggregate must run $requiredTest exactly once."
    }
}
$releaseBuild = $aggregate.IndexOf("'tools\build.ps1') @buildParameters", [StringComparison]::Ordinal)
if ($releaseBuild -lt 0 -or $aggregate.IndexOf('NetworkTestLabel.Tests.ps1', [StringComparison]::Ordinal) -gt $releaseBuild -or
    $aggregate.IndexOf('TelemetryProbe.Tests.ps1', [StringComparison]::Ordinal) -lt $releaseBuild) {
    throw 'Check the harness label before building and exercise the probe CLI after the Release build.'
}
foreach ($portableUpdaterAggregateMarker in @(
    'src\FPVChaseAndTag.Updater\FPVChaseAndTag.Updater.csproj',
    '-p:PublishSingleFile=true',
    '-p:IncludeNativeLibrariesForSelfExtract=true',
    '$aggregateUpdaterEntries.Count -ne 1',
    '-UpdaterPath $aggregateUpdaterExecutable'
)) {
    if ($aggregate.IndexOf($portableUpdaterAggregateMarker, [StringComparison]::Ordinal) -lt 0) {
        throw "The default aggregate no longer validates an isolated dedicated updater process: $portableUpdaterAggregateMarker"
    }
}
if ($packageTest.IndexOf('ReleaseEvidence.Tests.ps1', [StringComparison]::Ordinal) -ge 0) {
    throw 'The portable package gate must not compare compiler-dependent release bytes to a local evidence ZIP.'
}
foreach ($releaseIntegrityMarker in @('SHA256SUMS.txt', 'actions/attest@', 'sha256sum --check')) {
    if ($releaseWorkflow.IndexOf($releaseIntegrityMarker, [StringComparison]::Ordinal) -lt 0) {
        throw "The release workflow is missing its generated-package integrity marker: $releaseIntegrityMarker"
    }
}

$nativeProcessDiagnostics = Get-Content -LiteralPath (Join-Path $projectRoot 'tests\NativeProcessDiagnostics.ps1') -Raw
foreach ($marker in @(
    'function Get-SafeFailureSummary',
    "^FAIL code=[A-Za-z0-9][A-Za-z0-9._-]{0,127}`$",
    "^DETAIL=[A-Za-z0-9][A-Za-z0-9._-]{0,127}`$",
    "^TRANSPORT_STATE=",
    "`$line -notmatch '\b\d{1,3}(?:\.\d{1,3}){3}\b'",
    'Select-Object -First 8',
    '$log.Length -gt 1MB'
)) {
    if ($nativeProcessDiagnostics.IndexOf($marker, [StringComparison]::Ordinal) -lt 0) {
        throw "The shared native-process diagnostic filter is missing its fail-closed marker: $marker"
    }
}

foreach ($scriptName in @('NetworkingDemo.Tests.ps1', 'GnsSecurity.Tests.ps1', 'GnsLan.Tests.ps1')) {
    if (([regex]::Matches($aggregate, [regex]::Escape($scriptName))).Count -ne 1) {
        throw "The test aggregate must mention $scriptName exactly once inside the explicit native-process gate."
    }

    $harness = Get-Content -LiteralPath (Join-Path $projectRoot "tests\$scriptName") -Raw
    foreach ($marker in @(
        "'NativeProcessDiagnostics.ps1'",
        '[Diagnostics.Stopwatch]::StartNew()',
        '$hostProcess.WaitForExit()',
        '$hostProcess.Refresh()',
        'Get-SafeFailureSummary (Read-TestLog $hostErr)'
    )) {
        if ($harness.IndexOf($marker, [StringComparison]::Ordinal) -lt 0) {
            throw "$scriptName is missing its monotonic, share-safe early-exit marker: $marker"
        }
    }
    if ($harness.IndexOf('$readyDeadline = [DateTime]::UtcNow', [StringComparison]::Ordinal) -ge 0) {
        throw "$scriptName must use a monotonic readiness deadline."
    }
}

if ($ciWorkflow.IndexOf('./tools/test.ps1 -SkipNativeProcessTests', [StringComparison]::Ordinal) -lt 0 -or
    $ciWorkflow.IndexOf('Clean-checkout tests (native process fixture excluded)', [StringComparison]::Ordinal) -lt 0) {
    throw 'Clean-checkout CI must explicitly name and request the narrow native-process exclusion.'
}

$nativeBuildCommand = './tools/build-gns-ice.ps1 -BootstrapSource -VcpkgCommit'
$releaseTestCommand = './tools/test.ps1 -IncludePrivateLanTest'
$nativeBuildIndex = $releaseWorkflow.IndexOf($nativeBuildCommand, [StringComparison]::Ordinal)
$releaseTestIndex = $releaseWorkflow.IndexOf($releaseTestCommand, [StringComparison]::Ordinal)
if ($nativeBuildIndex -lt 0 -or $releaseTestIndex -lt 0 -or $nativeBuildIndex -gt $releaseTestIndex) {
    throw 'The release workflow must build the pinned native fixture before running the default aggregate.'
}
if ($releaseWorkflow.IndexOf('./tools/test.ps1 -SkipNativeProcessTests', [StringComparison]::Ordinal) -ge 0) {
    throw 'The release workflow must not exclude the native process scenarios.'
}
if ($releaseWorkflow.IndexOf($releaseTestCommand, [StringComparison]::Ordinal) -lt 0) {
    throw 'The isolated release runner must explicitly request the private-LAN-interface scenario.'
}

$shell = Join-Path $PSHOME 'pwsh.exe'
if (-not (Test-Path -LiteralPath $shell -PathType Leaf)) {
    $shell = (Get-Process -Id $PID).Path
}
$previousErrorActionPreference = $ErrorActionPreference
try {
    # Windows PowerShell 5.1 turns expected child-process stderr into a
    # NativeCommandError when the caller uses Stop. Keep this negative fixture
    # observable so the policy can assert the fail-closed result on both shells.
    $ErrorActionPreference = 'Continue'
    $conflictOutput = & $shell -NoProfile -NonInteractive -File (Join-Path $projectRoot 'tools\test.ps1') `
        -SkipNativeProcessTests -IncludeNativeIce 2>&1
    $conflictExitCode = $LASTEXITCODE
}
finally {
    $ErrorActionPreference = $previousErrorActionPreference
}
if ($conflictExitCode -eq 0 -or
    ($conflictOutput -join [Environment]::NewLine).IndexOf(
        'SkipNativeProcessTests cannot be combined with IncludeNativeIce',
        [StringComparison]::Ordinal) -lt 0) {
    throw 'The aggregate must fail closed before running tests when native inclusion and exclusion are requested together.'
}

$previousErrorActionPreference = $ErrorActionPreference
try {
    $ErrorActionPreference = 'Continue'
    $lanConflictOutput = & $shell -NoProfile -NonInteractive -File (Join-Path $projectRoot 'tools\test.ps1') `
        -SkipNativeProcessTests -IncludePrivateLanTest 2>&1
    $lanConflictExitCode = $LASTEXITCODE
}
finally {
    $ErrorActionPreference = $previousErrorActionPreference
}
if ($lanConflictExitCode -eq 0 -or
    ($lanConflictOutput -join [Environment]::NewLine).IndexOf(
        'SkipNativeProcessTests cannot be combined with IncludePrivateLanTest',
        [StringComparison]::Ordinal) -lt 0) {
    throw 'The aggregate must fail closed before opening a LAN listener when native process tests are excluded.'
}

foreach ($document in @($validation, $decision)) {
    foreach ($fragment in @('-SkipNativeProcessTests', 'native networking', 'GNS security', 'private-LAN-interface')) {
        if ($document.IndexOf($fragment, [StringComparison]::Ordinal) -lt 0) {
            throw "Native-process validation documentation is missing the bounded-scope marker: $fragment"
        }
    }
}

Write-Host 'PASS test aggregate policy: local LAN listeners require explicit consent, clean-checkout CI excludes native fixtures, and the isolated release runner exercises all three scenarios.'
$global:LASTEXITCODE = 0
