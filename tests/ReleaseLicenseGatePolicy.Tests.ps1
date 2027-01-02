#requires -Version 7.4
[CmdletBinding()]
param()

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$root = Split-Path -Parent $PSScriptRoot
foreach ($name in 'ci.yml', 'release-draft.yml') {
    $workflow = Get-Content -LiteralPath (Join-Path $root ".github/workflows/$name") -Raw
    $early = $workflow.IndexOf('./tools/assert-release-licenses.ps1 -VerifySdk', [StringComparison]::Ordinal)
    $native = $workflow.IndexOf('./tools/build-gns-ice.ps1', [StringComparison]::Ordinal)
    if ($early -lt 0 -or $early -ge $native) {
        throw "$name must check the SDK runtime before compiling native dependencies."
    }
    $package = $workflow.IndexOf('./tools/package-app.ps1', [StringComparison]::Ordinal)
    $gateIndex = $workflow.IndexOf('./tools/assert-release-licenses.ps1 -VerifyPackage', [StringComparison]::Ordinal)
    $tests = $workflow.IndexOf('./tests/AppPackage.Tests.ps1', [StringComparison]::Ordinal)
    if ($package -lt 0 -or $gateIndex -le $package -or $tests -le $gateIndex) {
        throw "$name must verify the actual ZIP after packaging and before application package tests."
    }
}

# Load the production functions in this test's scope. This also exercises the real source gate.
. (Join-Path $root 'tools/assert-release-licenses.ps1')
$rejected = [Collections.Generic.List[string]]::new()
function Assert-LicenseRejection([string] $Case, [string] $Reason, [scriptblock] $Action) {
    try { & $Action | Out-Null }
    catch {
        if (!$_.Exception.Message.Contains($Reason, [StringComparison]::Ordinal)) { throw }
        $rejected.Add($Case)
        return
    }
    throw "Expected a license rejection for $Case."
}

Assert-ReviewedRuntime $policy $policy.reviewedRuntimeVersion
[xml] $appProject = Get-Content -Raw -LiteralPath (Join-Path $app 'FPVChaseAndTag.App.csproj')
Assert-LicenseRejection 'changed component terms' 'Review the embedded Windows terms' {
    Assert-WindowsTerms $appProject ('0' * 64)
}
$extraProject = $appProject.Clone()
$resource = $extraProject.SelectSingleNode('//EmbeddedResource')
$null = $resource.ParentNode.AppendChild($resource.Clone())
Assert-LicenseRejection 'unexpected embedded resource' 'Review the embedded Windows terms' {
    Assert-WindowsTerms $extraProject $policy.windowsTermsSha256Lf
}
$appProject.SelectSingleNode('//EmbeddedResource').SetAttribute('Include', 'unreviewed.txt')
Assert-LicenseRejection 'substituted component terms' 'Review the embedded Windows terms' {
    Assert-WindowsTerms $appProject $policy.windowsTermsSha256Lf
}
foreach ($invalid in '10.0.13', '10.0.999', '', '10.0.16-preview.1') {
    Assert-LicenseRejection 'unexpected runtime' 'Unreviewed .NET runtime' {
        Assert-ReviewedRuntime $policy $invalid
    }
}

function Write-NoticeFixture([string] $Path, [string[]] $Names, [string] $Content = 'fixture') {
    $archive = [IO.Compression.ZipFile]::Open($Path, [IO.Compression.ZipArchiveMode]::Create)
    try {
        $null = $archive.CreateEntry('FPV Chase & Tag/')
        foreach ($name in $Names) {
            $stream = $archive.CreateEntry("FPV Chase & Tag/$name").Open()
            try { $stream.Write([Text.Encoding]::UTF8.GetBytes($Content)) }
            finally { $stream.Dispose() }
        }
    }
    finally { $archive.Dispose() }
}

$scratch = [IO.Directory]::CreateTempSubdirectory('fpvct-license-')
$fixture = Join-Path $scratch.FullName 'register.md'
$bank = Join-Path $scratch.FullName 'audio.json'
try {
    $register = Get-Content -LiteralPath $AssetRegisterPath -Raw
    foreach ($status in 'Blocked', '**Blocked**', 'Needs notice', 'Project review', 'unknown', '') {
        [IO.File]::WriteAllText($fixture, "$register`n  | New | new.svg | Incomplete | $status | Review |`n")
        Assert-LicenseRejection "asset status [$status]" 'Public release asset inventory gate failed' {
            Assert-AssetRegister $fixture
        }
    }
    foreach ($row in 'New | new.svg | Incomplete | Blocked | Review',
                     '| New | new.svg | Incomplete | Status | Review |',
                     '| New | new.svg | Incomplete | --- | Review |',
                     '| New | new.svg | Blocked | Review |') {
        [IO.File]::WriteAllText($fixture, $register + [Environment]::NewLine + $row)
        Assert-LicenseRejection "malformed or blocked row [$row]" 'Public release asset inventory gate failed' {
            Assert-AssetRegister $fixture
        }
    }
    [IO.File]::WriteAllText($fixture, $register.Replace('| Cleared |', '| Excluded |'))
    Assert-LicenseRejection 'excluded shipped asset' 'Missing cleared asset register row' { Assert-AssetRegister $fixture }
    [IO.File]::WriteAllText($fixture, '')
    Assert-LicenseRejection 'empty register' 'Missing cleared asset register row' { Assert-AssetRegister $fixture }

    $audioText = Get-Content -LiteralPath $AudioInventoryPath -Raw
    foreach ($case in 'empty', 'duplicate', 'excluded', 'blocked', 'action', 'stale', 'missing', 'unsafe path') {
        $inventory = $audioText | ConvertFrom-Json -AsHashtable
        $entry = $inventory.assets[0]
        $reason = 'Audio inventory requires'
        switch ($case) {
            'empty' { $inventory.assets = @(); $reason = 'Invalid or empty audio inventory' }
            'duplicate' { $inventory.assets[1] = $entry }
            'excluded' { $entry.status = 'excluded' }
            'blocked' { $entry.status = 'blocked' }
            'action' { $entry.releaseAction = 'exclude' }
            'stale' { $entry.sha256 = '0' * 64; $reason = 'Unreviewed or modified' }
            'missing' { $inventory.assets = @($entry); $reason = 'Unreviewed or modified' }
            'unsafe path' { $entry.path = 'src/FPVChaseAndTag.App/Assets/Audio/../elsewhere.wav' }
        }
        [IO.File]::WriteAllText($bank, ($inventory | ConvertTo-Json -Depth 5))
        Assert-LicenseRejection "audio $case" $reason {
            Assert-AssetInventory $policy.visuals (Get-ReviewedAudio $bank)
        }
    }

    $altered = $policy | ConvertTo-Json -Depth 8 | ConvertFrom-Json -AsHashtable
    $altered.visuals['Assets/AppMarkWhite.png'] = '0' * 64
    Assert-LicenseRejection 'changed artwork' 'Unreviewed or modified' { Assert-AssetInventory $altered.visuals $audioFiles }
    $altered.noticeSha256Lf['GNS-LICENSE.txt'] = '0' * 64
    Assert-LicenseRejection 'modified license' 'changed upstream text' { Get-LegalDocumentMap $altered.noticeSha256Lf }
    $altered.noticeSha256Lf.Remove('NSEC-NOTICE.txt')
    Assert-LicenseRejection 'omitted notice' 'notice list changed' { Get-LegalDocumentMap $altered.noticeSha256Lf }
    $altered.nativeSources.gnsCommit = '0' * 40
    Assert-LicenseRejection 'changed native revision' 'native source pin' { Assert-DependencyInventory $altered }
    $altered.managedPackages['libsodium/1.0.22'] = 'different'
    Assert-LicenseRejection 'changed transitive package' 'content hash' { Assert-DependencyInventory $altered }

    $expected = [Collections.Generic.Dictionary[string,string]]::new([StringComparer]::Ordinal)
    $notice = 'Documentation/LICENSE'
    $hash = [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData([Text.Encoding]::UTF8.GetBytes('fixture')))
    $expected.Add($notice, $hash)
    $valid = Join-Path $scratch.FullName 'valid.zip'
    Write-NoticeFixture $valid @($notice)
    Assert-ReviewedArchive $valid $expected
    $invalid = [ordered]@{
        'missing' = @()
        'altered' = @($notice)
        'duplicate' = @($notice, $notice.ToLowerInvariant())
        'case' = @($notice.ToLowerInvariant())
        'traversal' = @($notice, 'Documentation/../LICENSE')
        'archive' = @($notice, 'InstallerPayload/artifacts/downloads/UE4SS_v3.0.1.zip')
        'loader' = @($notice, 'UE4SS.dll')
        'proxy' = @($notice, 'dwmapi.dll')
        'font' = @($notice, 'Assets/unreviewed.woff2')
        'media' = @($notice, 'Assets/Audio/unreviewed.wav')
        'native' = @($notice, 'extra.dll')
    }
    foreach ($case in $invalid.Keys) {
        $zip = Join-Path $scratch.FullName "$case.zip"
        $content = if ($case -eq 'altered') { 'tampered' } else { 'fixture' }
        Write-NoticeFixture $zip $invalid[$case] $content
        $reason = switch ($case) {
            'missing' { 'Missing reviewed package files' }
            'altered' { 'Packaged bytes do not match' }
            'duplicate' { 'duplicate ZIP entry' }
            default { 'Unreviewed package entry' }
        }
        Assert-LicenseRejection "ZIP $case" $reason { Assert-ReviewedArchive $zip $expected }
    }
}
finally {
    # Delete only the bounded fixtures created by this test.
    foreach ($file in Get-ChildItem -LiteralPath $scratch.FullName -File) {
        [IO.File]::Delete($file.FullName)
    }
    $scratch.Delete()
}

Write-Information -InformationAction Continue "PASS release license policy. Source and archive controls accepted valid inputs and rejected $($rejected.Count) invalid fixtures."
$global:LASTEXITCODE = 0
