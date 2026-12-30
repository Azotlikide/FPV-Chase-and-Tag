[CmdletBinding()]
param()

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$projectRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$aggregate = Get-Content -LiteralPath (Join-Path $projectRoot 'tools/test.ps1') -Raw

foreach ($marker in @(
    'function Invoke-BoundedTestProcess',
    '$process.WaitForExit($TimeoutSeconds * 1000)',
    '$process.Kill($true)',
    "`$networkingArguments += '--without-local-listeners'")) {
    if ($aggregate.IndexOf($marker, [StringComparison]::Ordinal) -lt 0) {
        throw "The test aggregate is missing its bounded-process marker: $marker"
    }
}
if (([regex]::Matches($aggregate, 'Invoke-BoundedTestProcess -FilePath \$dotnet')).Count -ne 8) {
    throw 'Every managed test executable must run through the bounded process helper.'
}

$criticalScripts = [ordered]@{
    'tools/render-ui-previews.ps1' = @('WaitForExit(60000)', '60-second process timeout')
    'tests/PrivateMatchPackage.Tests.ps1' = @('WaitForExit(10000)', '10-second process timeout')
    'tests/SignalingService.Tests.ps1' = @('WaitForExit(120000)', '120-second process timeout')
}
foreach ($entry in $criticalScripts.GetEnumerator()) {
    $content = Get-Content -LiteralPath (Join-Path $projectRoot ([string]$entry.Key)) -Raw
    foreach ($marker in @($entry.Value)) {
        if ($content.IndexOf($marker, [StringComparison]::Ordinal) -lt 0) {
            throw "$($entry.Key) is missing its bounded child-process marker: $marker"
        }
    }
    if ($content -match '(?m)^\s*-Wait(?:\s|`|$)') {
        throw "$($entry.Key) uses unbounded Start-Process -Wait."
    }
}

Write-Host 'Managed tests and critical helper processes have explicit timeouts and kill paths.'
