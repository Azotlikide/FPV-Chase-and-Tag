#requires -Version 7.4
[CmdletBinding()]
param()

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
Push-Location -LiteralPath $root
try {
    [xml]$solution = Get-Content ./FPVChaseAndTag.slnx -Raw
    $expected = @($solution.SelectNodes('//Project') | ForEach-Object {
        [IO.Path]::GetFileNameWithoutExtension($_.Path)
    })
    if ($expected.Count -eq 0 -or ($expected | Sort-Object -Unique).Count -ne $expected.Count) {
        throw 'Expected unique solution project names.'
    }

    $checked = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
    $targets = Join-Path $PSScriptRoot 'SecurityProfile.targets'
    dotnet --version
    dotnet build ./FPVChaseAndTag.slnx --configuration Release --no-restore `
        --no-incremental --disable-build-servers --nologo --maxcpucount:1 `
        -p:EnableNETAnalyzers=true -p:RunAnalyzersDuringBuild=true `
        -p:AnalysisLevelSecurity=10.0-all -p:TreatWarningsAsErrors=true `
        -p:ProvideCommandLineArgs=true "-p:CustomAfterMicrosoftCommonTargets=$targets" |
        ForEach-Object {
            if ($_ -match 'Verified SDK security inputs for ([\w.\-]+) \(') {
                [void]$checked.Add($Matches[1])
            }
            Write-Output $_
        }
    if ($LASTEXITCODE -ne 0) { throw 'Build or security profile verification failed.' }
    $missing = @($expected | Where-Object { -not $checked.Contains($_) })
    if ($missing.Count) { throw "Missing compiler evidence for $($missing -join ', ')." }
    Write-Output "PASS compiler configuration verified for all $($expected.Count) solution projects."
} finally {
    Pop-Location
}
