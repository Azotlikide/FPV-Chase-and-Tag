[CmdletBinding()]
param()

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

. (Join-Path $PSScriptRoot 'NativeProcessDiagnostics.ps1')

$hostileInput = @'
FAIL code=demo-DllNotFoundException
DETAIL=operation-failed
TRANSPORT_STATE=ProblemDetectedLocally END=5003 FAILURE=timeout NATIVE=none
DETAIL=C:\Users\Private\secret.txt
FAIL code=bad secret=invitation-token
TRANSPORT_STATE=Connected REMOTE=203.0.113.42
fpvchaseandtag://join?secret=private
'@

$summary = Get-SafeFailureSummary $hostileInput
$expected = @(
    'FAIL code=demo-DllNotFoundException',
    'DETAIL=operation-failed',
    'TRANSPORT_STATE=ProblemDetectedLocally END=5003 FAILURE=timeout NATIVE=none'
) -join ' | '
if ($summary -cne $expected) {
    throw "The native-process diagnostic filter retained an unexpected line: $summary"
}
foreach ($forbidden in @('Private', 'secret', '203.0.113.42', 'fpvchaseandtag://')) {
    if ($summary.IndexOf($forbidden, [StringComparison]::OrdinalIgnoreCase) -ge 0) {
        throw "The native-process diagnostic filter leaked hostile material: $forbidden"
    }
}

$boundedInput = (1..10 | ForEach-Object { "DETAIL=safe-$_" }) -join [Environment]::NewLine
$boundedSummary = Get-SafeFailureSummary $boundedInput
$boundedLines = @($boundedSummary -split ' \| ')
if ($boundedLines.Count -ne 8 -or
    $boundedLines[0] -cne 'DETAIL=safe-1' -or
    $boundedLines[-1] -cne 'DETAIL=safe-8') {
    throw 'The native-process diagnostic filter did not retain exactly the first eight safe lines.'
}

if ((Get-SafeFailureSummary 'DETAIL=') -cne 'none' -or
    (Get-SafeFailureSummary 'unstructured exception text') -cne 'none') {
    throw 'The native-process diagnostic filter did not fail closed for malformed input.'
}

$oversizedLog = Join-Path ([IO.Path]::GetTempPath()) "fpvct-native-log-$([Guid]::NewGuid().ToString('N')).txt"
try {
    [IO.File]::WriteAllBytes($oversizedLog, [byte[]]::new(1MB + 1))
    $rejectedOversizedLog = $false
    try {
        $null = Read-TestLog $oversizedLog
    }
    catch {
        $rejectedOversizedLog = $_.Exception.Message -eq 'A native-process test log exceeded the 1 MiB safety limit.'
    }
    if (-not $rejectedOversizedLog) {
        throw 'The native-process diagnostic reader did not reject an oversized log.'
    }
}
finally {
    Remove-Item -LiteralPath $oversizedLog -Force -ErrorAction SilentlyContinue
}

Write-Host 'PASS native process diagnostics: bounded safe markers survive while oversized logs, secrets, paths, invitation material and IP addresses are removed.'
$global:LASTEXITCODE = 0
