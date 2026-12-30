#requires -Version 7.4
[CmdletBinding()]
param(
    [Parameter(Mandatory)]
    [string] $Report
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$audit = ConvertFrom-Json -InputObject $Report -AsHashtable -Depth 16
if ($audit -isnot [Collections.IDictionary] -or $audit['version'] -ne 1 -or
    $audit['projects'] -isnot [array] -or $audit['projects'].Count -eq 0 -or
    $audit['sources'] -isnot [array] -or $audit['sources'].Count -eq 0 -or
    $audit['problems'] -or $audit['parameters'] -notmatch '(?:^|\s)--vulnerable(?:\s|$)' -or
    $audit['parameters'] -notmatch '(?:^|\s)--include-transitive(?:\s|$)') {
    throw 'NuGet returned an incomplete or unsupported audit report.'
}

foreach ($project in $audit['projects']) {
    if ($project -isnot [Collections.IDictionary] -or [string]::IsNullOrWhiteSpace($project['path']) -or
        $project['problems']) {
        throw 'NuGet did not complete the audit for every project.'
    }
    # In --vulnerable mode a clean project may have only a path. Any listed
    # package is a finding, even when advisory metadata is incomplete.
    foreach ($framework in $project['frameworks']) {
        if ($framework -isnot [Collections.IDictionary] -or $framework['problems'] -or
            $framework['topLevelPackages'] -or $framework['transitivePackages']) {
            throw 'NuGet reported a direct or transitive finding or an incomplete framework audit.'
        }
    }
}

Write-Host "PASS NuGet audit for $($audit['projects'].Count) projects."
