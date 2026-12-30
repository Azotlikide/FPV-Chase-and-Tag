[CmdletBinding()]
param()

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$root = [IO.Path]::GetFullPath((Split-Path -Parent $PSScriptRoot))
$auditScript = Join-Path $root 'tools\audit-publication.ps1'
$testParent = Join-Path $root 'artifacts\tests\publication-audit'
$testRoot = Join-Path $testParent ("FPVCT-publication-audit-{0}" -f [Guid]::NewGuid().ToString('N'))
$shell = Join-Path $PSHOME 'pwsh.exe'

function Invoke-Audit {
    param([string] $Scope = 'Candidate', [switch] $ShowSummary)
    $options = @(if (-not $ShowSummary) { '-Quiet' })
    $output = & $shell -NoProfile -NonInteractive -File $auditScript -RepositoryRoot $testRoot -Scope $Scope @options 2>&1
    return [PSCustomObject]@{
        ExitCode = $LASTEXITCODE
        Output = ($output -join [Environment]::NewLine)
    }
}

function Assert-StagedSummary {
    param([int] $ExpectedCount)

    $result = Invoke-Audit -Scope Staged -ShowSummary
    $expected = "Publication audit passed: $ExpectedCount staged file(s) checked"
    if ($result.ExitCode -ne 0 -or -not $result.Output.Contains($expected, [StringComparison]::Ordinal)) {
        throw "Incorrect summary for $ExpectedCount staged file(s)."
    }
}

function Assert-AuditPasses {
    param([string] $Scenario)

    $result = Invoke-Audit
    if ($result.ExitCode -ne 0) {
        throw "$Scenario should pass, but failed:`n$($result.Output)"
    }
}

function Assert-AuditFailsWith {
    param(
        [string] $Scenario,
        [string] $Code,
        [string] $SensitiveValue,
        [string] $Scope = 'Candidate'
    )

    $result = Invoke-Audit -Scope $Scope
    if ($SensitiveValue -and $result.Output.Contains($SensitiveValue, [StringComparison]::Ordinal)) {
        throw "$Scenario leaked an invitation in the publication report."
    }
    if ($result.ExitCode -eq 0 -or $result.Output -notmatch [regex]::Escape("[$Code]")) {
        throw "$Scenario should fail with $Code, but returned exit code $($result.ExitCode):`n$($result.Output)"
    }
}

try {
    New-Item -ItemType Directory -Path $testRoot -Force | Out-Null
    & git -C $testRoot init --quiet
    if ($LASTEXITCODE -ne 0) {
        throw 'Unable to initialize the temporary publication-audit repository.'
    }

    Assert-StagedSummary -ExpectedCount 0
    Set-Content -LiteralPath (Join-Path $testRoot 'README.md') -Value '# Safe public candidate' -Encoding utf8NoBOM
    Set-Content -LiteralPath (Join-Path $testRoot '.env.example') -Value 'FPVCT_SIGNALING_CREATION_KEY=REPLACE_WITH_RANDOM_SECRET' -Encoding utf8NoBOM
    Assert-AuditPasses -Scenario 'Safe candidate and placeholder example'

    $payload = ('x' * 24) + 'example' + ('_' * 10) + '-'
    $prefix = 'FPVCT-'
    $current = $prefix + 'a_1-3456-MATCH8.' + $payload
    $staged = Join-Path $testRoot 'résumé de vol.md'
    Set-Content -LiteralPath $staged -Value $current -Encoding utf8NoBOM
    & git -C $testRoot add -- 'résumé de vol.md'
    if ($LASTEXITCODE -ne 0) { throw 'Cannot prepare temporary index.' }
    Set-Content -LiteralPath $staged -Value 'Clean worktree text' -Encoding utf8NoBOM
    Assert-AuditPasses -Scenario 'Unstaged safe replacement'
    Assert-AuditFailsWith -Scenario 'Staged code under clean text' -Scope Staged -Code 'INVITATION_SECRET' -SensitiveValue $payload
    Remove-Item -LiteralPath $staged
    Assert-AuditFailsWith -Scenario 'Staged code after local deletion' -Scope Staged -Code 'INVITATION_SECRET' -SensitiveValue $payload
    & git -C $testRoot add -- 'résumé de vol.md'
    if ($LASTEXITCODE -ne 0) { throw 'Cannot clear temporary index.' }
    if ((Invoke-Audit -Scope Staged).ExitCode -ne 0) { throw 'An empty index should pass.' }
    & git -C $testRoot add -- README.md
    if ($LASTEXITCODE -ne 0) { throw 'Cannot stage the safe example.' }
    Assert-StagedSummary -ExpectedCount 1
    & git -C $testRoot add -- .env.example
    if ($LASTEXITCODE -ne 0) { throw 'Cannot stage the second example.' }
    Assert-StagedSummary -ExpectedCount 2
    $sample = Join-Path $testRoot 'sample.txt'
    foreach ($invitation in @(
        ($prefix + 'MATCH5.' + $payload),
        $current,
        ('https://example.org/join#' + $current),
        ($prefix + 'NET1.' + $payload),
        ('fpvchaseandtag://join?v=1&secret=' + $payload),
        ('fpvchaseandtag://join?clientcert=' + $payload)
    )) {
        Set-Content -LiteralPath $sample -Value $invitation -Encoding utf8NoBOM
        Assert-AuditFailsWith -Scenario 'Private code or link' -Code 'INVITATION_SECRET' -SensitiveValue $payload
    }
    Remove-Item -LiteralPath $sample
    $privateName = Join-Path $testRoot "$current.txt"
    Set-Content -LiteralPath $privateName -Value 'no content'
    Assert-AuditFailsWith -Scenario 'Invitation in filename' -Code 'INVITATION_SECRET' -SensitiveValue $payload
    Remove-Item -LiteralPath $privateName
    foreach ($name in @('match.invite', 'invitation.private')) {
        $privateFile = Join-Path $testRoot $name
        Set-Content -LiteralPath $privateFile -Value 'opaque'
        Assert-AuditFailsWith -Scenario 'Private invitation export' -Code 'SECRET_FILE'
        Remove-Item -LiteralPath $privateFile
    }

    $fakeToken = 'github' + '_pat_' + ('A' * 48)
    Set-Content -LiteralPath (Join-Path $testRoot 'unsafe-token.txt') -Value $fakeToken -Encoding utf8NoBOM
    Assert-AuditFailsWith -Scenario 'Synthetic GitHub token' -Code 'GITHUB_TOKEN'
    Remove-Item -LiteralPath (Join-Path $testRoot 'unsafe-token.txt') -Force

    Set-Content -LiteralPath (Join-Path $testRoot 'local-path.txt') -Value ('C:' + '\Users\SyntheticPerson\private.json') -Encoding utf8NoBOM
    Assert-AuditFailsWith -Scenario 'Personal Windows path' -Code 'PERSONAL_PATH'
    Remove-Item -LiteralPath (Join-Path $testRoot 'local-path.txt') -Force

    $concreteWorkerUrl = 'https://' + 'project' + '.' + 'account' + '.workers' + '.dev'
    Set-Content -LiteralPath (Join-Path $testRoot 'production.json') -Value ("{`"endpoint`":`"$concreteWorkerUrl`"}") -Encoding utf8NoBOM
    Assert-AuditFailsWith -Scenario 'Concrete Cloudflare Workers endpoint' -Code 'PERSONAL_WORKERS_ENDPOINT'
    Remove-Item -LiteralPath (Join-Path $testRoot 'production.json') -Force

    Set-Content -LiteralPath (Join-Path $testRoot 'OrganizerCredential.dpapi') -Value 'synthetic-not-a-real-credential' -Encoding utf8NoBOM
    Assert-AuditFailsWith -Scenario 'DPAPI credential file' -Code 'SECRET_FILE'
    Remove-Item -LiteralPath (Join-Path $testRoot 'OrganizerCredential.dpapi') -Force

    Copy-Item -LiteralPath (Join-Path $root 'AGENTS.md') -Destination $testRoot
    Assert-AuditPasses -Scenario 'Reviewed public AI build guide'
    Set-Content -LiteralPath (Join-Path $testRoot 'AGENTS.md') -Value 'private coordination notes' -Encoding utf8NoBOM
    Assert-AuditFailsWith -Scenario 'Internal project file' -Code 'INTERNAL_FILE'
    Remove-Item -LiteralPath (Join-Path $testRoot 'AGENTS.md') -Force

    Set-Content -LiteralPath (Join-Path $testRoot '.env.example') -Value ('FPVCT_SIGNALING_CREATION_KEY=' + ('x' * 40)) -Encoding utf8NoBOM
    Assert-AuditFailsWith -Scenario 'Real-looking value in public example' -Code 'LITERAL_SECRET_ASSIGNMENT'

    Write-Host 'Publication audit tests passed for placeholders, private exports, invitations, paths, endpoints and credentials.'
}
finally {
    $resolvedTestRoot = [IO.Path]::GetFullPath($testRoot)
    $resolvedTestParent = [IO.Path]::GetFullPath($testParent).TrimEnd([IO.Path]::DirectorySeparatorChar) + [IO.Path]::DirectorySeparatorChar
    if ($resolvedTestRoot.StartsWith($resolvedTestParent, [StringComparison]::OrdinalIgnoreCase) -and
        [IO.Path]::GetFileName($resolvedTestRoot).StartsWith('FPVCT-publication-audit-', [StringComparison]::Ordinal)) {
        Remove-Item -LiteralPath $resolvedTestRoot -Recurse -Force -ErrorAction SilentlyContinue
    }
}

$trackedAuditOutput = & $shell -NoProfile -NonInteractive -File $auditScript `
    -RepositoryRoot $root `
    -Scope Tracked `
    -Quiet 2>&1
$trackedAuditExitCode = $LASTEXITCODE
if ($trackedAuditExitCode -ne 0) {
    throw "The actual tracked publication candidate should pass, but failed:`n$($trackedAuditOutput -join [Environment]::NewLine)"
}
Write-Host 'PASS tracked publication audit: the actual repository candidate contains no publication finding.'

$global:LASTEXITCODE = 0
