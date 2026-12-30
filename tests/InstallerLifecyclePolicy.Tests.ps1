[CmdletBinding()]
param()

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$root = [IO.Path]::GetFullPath((Split-Path -Parent $PSScriptRoot))
$bootstrap = Get-Content -LiteralPath (Join-Path $root 'tools\install-pinned-inno.ps1') -Raw
$lifecycle = Get-Content -LiteralPath (Join-Path $root 'tools\test-installer-lifecycle.ps1') -Raw
$manifestValidator = Get-Content -LiteralPath (Join-Path $root 'tools\InstallerLifecycleManifest.ps1') -Raw
$evidenceHelper = Get-Content -LiteralPath (Join-Path $root 'tools\InstallerLifecycleEvidence.ps1') -Raw
$physicalPreflight = Get-Content -LiteralPath (Join-Path $root 'tests\InstallerLifecyclePhysical.Tests.ps1') -Raw
$ciWorkflow = Get-Content -LiteralPath (Join-Path $root '.github\workflows\ci.yml') -Raw
$releaseWorkflow = Get-Content -LiteralPath (Join-Path $root '.github\workflows\release-draft.yml') -Raw

foreach ($required in @(
    'is-6_7_4/innosetup-6.7.4.exe',
    'A549929319F9120716677C685535CA4671E4B937B5FDC87E2585F32D8EB30E8C',
    '[long] $expectedBytes = 10604576',
    'Get-AuthenticodeSignature',
    'CN=Pyrsys B\.V\.',
    'release-assets.githubusercontent.com'
)) {
    if (-not $bootstrap.Contains($required, [StringComparison]::Ordinal)) {
        throw "Pinned Inno Setup bootstrap is missing: $required"
    }
}

foreach ($required in @(
    '$env:CI -ne ''true''',
    'FPVCT-installer-lifecycle-',
    'Assert-InstalledPayloadMatchesManifest',
    "'UPGRADE_FAILED'",
    "'UNINSTALL_REMOVED_USER_STATE'",
    "'UPGRADE_CHANGED_FOREIGN_FILE'",
    "'UNINSTALL_CHANGED_FOREIGN_FILE'",
    'Start-InstallerLifecycleProcess -FilePath $FilePath -Arguments $Arguments',
    'disposableCiRunner = $true',
    'installer-lifecycle.redacted.log'
)) {
    if (-not $lifecycle.Contains($required, [StringComparison]::Ordinal)) {
        throw "Installer lifecycle runner is missing: $required"
    }
}

foreach ($required in @(
    '$manifestEntries.Count -eq 0',
    '$manifestEntries.Count -ne 1',
    '$manifestEntries[0]',
    "'INSTALL_MANIFEST_AMBIGUOUS'",
    "'INSTALLED_PAYLOAD_MISMATCH'"
)) {
    if (-not $manifestValidator.Contains($required, [StringComparison]::Ordinal)) {
        throw "Installer manifest validation is missing: $required"
    }
}
if ($lifecycle.Contains('Select-Object -Single', [StringComparison]::Ordinal) -or
    $manifestValidator.Contains('Select-Object -Single', [StringComparison]::Ordinal)) {
    throw 'Installer lifecycle validation must not use the nonexistent Select-Object -Single parameter.'
}
foreach ($required in @(
    'schemaVersion = 3',
    'failurePhase',
    '$installProcessCompleted',
    '$installPayloadVerified',
    '$upgradeProcessCompleted',
    '$upgradePayloadVerified',
    '$uninstallProcessCompleted',
    '$uninstallPayloadRemoved'
)) {
    if (-not $lifecycle.Contains($required, [StringComparison]::Ordinal)) {
        throw "Installer lifecycle evidence is missing its per-phase result: $required"
    }
}

foreach ($required in @(
    'function Read-BoundedInstallerLog',
    '[Diagnostics.Stopwatch]::StartNew()',
    '[IO.FileShare]::ReadWrite -bor [IO.FileShare]::Delete',
    'LOG_UNAVAILABLE_AFTER_BOUNDED_RETRY',
    'MaximumLinesPerLog = 160',
    'function Wait-InstallerPayloadRemoved',
    '$start.ArgumentList.Add($argument)',
    '$start.CreateNoWindow = $true',
    '[IO.Directory]::EnumerateFileSystemEntries',
    '[IO.FileAttributes]::ReparsePoint',
    'function Remove-InstallerDirectoryWithRetry',
    'Remove-Item -LiteralPath $Path -Recurse -Force -ErrorAction Stop'
)) {
    if (-not $evidenceHelper.Contains($required, [StringComparison]::Ordinal)) {
        throw "Installer lifecycle evidence helper is missing: $required"
    }
}
foreach ($required in @(
    'Wait-InstallerPayloadRemoved',
    '-TimeoutMilliseconds 10000',
    '-PollMilliseconds 100'
)) {
    if (-not $lifecycle.Contains($required, [StringComparison]::Ordinal)) {
        throw "Installer lifecycle does not wait safely for deferred uninstaller cleanup: $required"
    }
}
if ($lifecycle.Contains('Get-ChildItem -LiteralPath $installRoot', [StringComparison]::Ordinal)) {
    throw 'Post-uninstall validation must not materialize a transient installer directory immediately.'
}
foreach ($required in @(
    "'INSTALLER_LOG_INCOMPLETE'",
    "'INSTALLER_CLEANUP_INCOMPLETE'",
    "'redacted-log-write-failed'",
    'diagnosticLogsComplete',
    'disposableCleanupComplete',
    'gateFailureCode'
)) {
    if (-not $lifecycle.Contains($required, [StringComparison]::Ordinal)) {
        throw "Installer lifecycle result cannot preserve bounded evidence state: $required"
    }
}
if ($lifecycle.Contains("`$failurePhase = 'evidence'", [StringComparison]::Ordinal) -or
    $lifecycle.Contains("`$failurePhase = 'cleanup'", [StringComparison]::Ordinal)) {
    throw 'Auxiliary evidence gates must not rewrite the observed physical lifecycle phase.'
}
if ($lifecycle.Contains('[IO.File]::ReadAllText($path)', [StringComparison]::Ordinal)) {
    throw 'Installer lifecycle must not perform an unbounded immediate read of a possibly locked log.'
}

foreach ($required in @(
    '$env:CI -ne ''true''',
    'physical installer lifecycle fixture',
    'tools\build-installer.ps1',
    'tools\test-installer-lifecycle.ps1',
    'uninstallPayloadRemoved',
    'userStatePreserved',
    'foreignFilePreserved',
    'diagnosticLogsComplete'
)) {
    if (-not $physicalPreflight.Contains($required, [StringComparison]::Ordinal)) {
        throw "Physical installer preflight is missing: $required"
    }
}
foreach ($required in @(
    'Disposable installer lifecycle preflight',
    'needs: installer-lifecycle',
    'if: ${{ !cancelled() }}',
    'INSTALLER_PREFLIGHT_RESULT: ${{ needs.installer-lifecycle.result }}',
    "if (`$env:INSTALLER_PREFLIGHT_RESULT -ne 'success')",
    './tools/install-pinned-inno.ps1',
    './tests/InstallerLifecyclePhysical.Tests.ps1',
    'installer-lifecycle-preflight-${{ github.run_id }}',
    'if: always()',
    'retention-days: 7'
)) {
    if (-not $ciWorkflow.Contains($required, [StringComparison]::Ordinal)) {
        throw "Ordinary CI does not enforce the physical installer preflight: $required"
    }
}

foreach ($required in @(
    './tools/install-pinned-inno.ps1',
    './tools/test-installer-lifecycle.ps1',
    'installer-lifecycle.redacted.log',
    'retention-days: 7'
)) {
    if (-not $releaseWorkflow.Contains($required, [StringComparison]::Ordinal)) {
        throw "Release workflow does not enforce installer lifecycle evidence: $required"
    }
}
$packageIndex = $releaseWorkflow.IndexOf('- name: Build the portable Windows package', [StringComparison]::Ordinal)
$licenseIndex = $releaseWorkflow.IndexOf('- name: Verify public release asset licenses', [StringComparison]::Ordinal)
$packageVerificationIndex = $releaseWorkflow.IndexOf('- name: Verify the packaged application', [StringComparison]::Ordinal)
$sbomIndex = $releaseWorkflow.IndexOf('- name: Generate the pinned SPDX release SBOM', [StringComparison]::Ordinal)
$lifecycleIndex = $releaseWorkflow.IndexOf('- name: Build and exercise an unpublished installer on the disposable runner', [StringComparison]::Ordinal)
if ($packageIndex -lt 0 -or
    $licenseIndex -le $packageIndex -or
    $packageVerificationIndex -le $licenseIndex -or
    $sbomIndex -le $packageVerificationIndex -or
    $lifecycleIndex -le $sbomIndex) {
    throw 'License, package and SBOM gates must run before the physical installer lifecycle gate.'
}

Write-Host 'PASS installer lifecycle policy: pinned compiler and disposable install/upgrade/uninstall runner.'
