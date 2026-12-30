[CmdletBinding()]
param()

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$projectRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$workflow = Get-Content -LiteralPath (Join-Path $projectRoot '.github/workflows/dependency-audit.yml') -Raw
$dependabot = Get-Content -LiteralPath (Join-Path $projectRoot '.github/dependabot.yml') -Raw

foreach ($marker in @(
    'RestoreLockedMode=true',
    'NuGetAuditMode=all',
    '-warnaserror:NU1900;NU1901;NU1902;NU1903;NU1904;NU1905',
    '--vulnerable',
    '--include-transitive',
    '--no-restore',
    '--format json --output-version 1',
    'if ($LASTEXITCODE -ne 0)',
    './tools/assert-nuget-audit.ps1',
    'working-directory: deploy/cloudflare-signaling',
    'working-directory: tools/lua-syntax-check',
    "cron: '17 5 * * 1'")) {
    if ($workflow.IndexOf($marker, [StringComparison]::Ordinal) -lt 0) {
        throw "The dependency audit workflow is missing: $marker"
    }
}
foreach ($command in @('npm ci --ignore-scripts --no-audit', 'npm audit --audit-level=high')) {
    if ([regex]::Matches($workflow, [regex]::Escape($command)).Count -ne 2) {
        throw 'The two npm lockfiles must each get one explicit high/critical audit.'
    }
}
$entries = @($dependabot -split '(?m)^  - package-ecosystem: ' | Select-Object -Skip 1)
foreach ($pair in @('github-actions /', 'nuget /', 'npm /deploy/cloudflare-signaling',
                     'docker /deploy/signaling', 'npm /tools/lua-syntax-check')) {
    $ecosystem, $directory = $pair -split ' '
    $matching = @($entries | Where-Object { $_ -match "^$ecosystem\r?\n    directory: $directory\r?\n" })
    if ($matching.Count -ne 1 -or $matching[0] -notmatch 'interval: weekly' -or
        $matching[0] -notmatch 'open-pull-requests-limit: [1-5]\s' -or $matching[0] -match 'ignore:') {
        throw "Dependabot must check $pair weekly with bounded pull requests and no ignored dependency."
    }
    if ($pair -in @('github-actions /', 'nuget /', 'npm /deploy/cloudflare-signaling') -and
        $matching[0] -notmatch 'applies-to: version-updates\s+update-types: \[minor, patch\]') {
        throw 'Only routine minor and patch version updates may be grouped by these rules.'
    }
}

$guard = Join-Path $projectRoot 'tools/assert-nuget-audit.ps1'
$clean = '{"version":1,"parameters":"--vulnerable --include-transitive","sources":["fixture"],"projects":[{"path":"example.csproj"}]}'
& $guard -Report $clean
foreach ($invalid in @(
    '{}',
    $clean.Replace('"version":1', '"version":2'),
    $clean.Replace('--include-transitive', ''),
    $clean.Replace('["fixture"]', '[]'),
    $clean.Replace('{"path":"example.csproj"}', ''),
    $clean.Replace('"path":', '"problems":["incomplete"],"path":'),
    $clean.Replace('"path":', '"frameworks":[{"topLevelPackages":[{"id":"direct"}]}],"path":'),
    $clean.Replace('"path":', '"frameworks":[{"transitivePackages":[{"id":"indirect"}]}],"path":')
)) {
    $rejected = $false
    try { & $guard -Report $invalid }
    catch { $rejected = $true }
    if (-not $rejected) {
        throw 'An incomplete NuGet report or a direct or transitive finding was accepted.'
    }
}

Write-Host 'Dependency audit, Dependabot, Docker, and transitive-vulnerability policy tests passed.'
