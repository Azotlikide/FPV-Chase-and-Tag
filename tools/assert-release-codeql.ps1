#requires -Version 7.4
[CmdletBinding()]
param(
    [Parameter(Mandatory)]
    [ValidatePattern('\A[0-9a-f]{40}\z')]
    [string] $ExpectedSha,
    [Parameter(Mandatory)]
    [object] $Run,
    [Parameter(Mandatory)]
    [object] $JobList
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

if ($Run.id -le 0 -or $Run.head_sha -cne $ExpectedSha -or $Run.head_branch -cne 'main' -or
    $Run.event -cne 'push' -or $Run.status -cne 'completed' -or $Run.conclusion -cne 'success') {
    throw "CodeQL must succeed on a push to main for release commit $ExpectedSha."
}

# A successful workflow can consist entirely of the explanation for an unavailable scan.
$jobs = @($JobList.jobs)
if ($jobs.Count -ne $JobList.total_count -or $jobs.Count -gt 100) {
    throw 'The CodeQL job listing is incomplete.'
}
foreach ($language in 'csharp', 'javascript-typescript', 'actions') {
    $name = "Analyze $language"
    $matchesByName = @($jobs | Where-Object { $_.name -ceq $name })
    if ($matchesByName.Count -ne 1) {
        throw "Expected exactly one CodeQL job named '$name'."
    }
    $job = $matchesByName[0]
    if ($job.run_id -ne $Run.id -or $job.head_sha -cne $ExpectedSha -or
        $job.status -cne 'completed' -or $job.conclusion -cne 'success') {
        throw "CodeQL job '$name' did not succeed for the selected run and commit."
    }
    $requiredSteps = @('Initialize CodeQL', 'Analyze')
    if ($language -ceq 'csharp') { $requiredSteps += 'Build C# projects' }
    foreach ($stepName in $requiredSteps) {
        $steps = @($job.steps | Where-Object { $_.name -ceq $stepName })
        if ($steps.Count -ne 1 -or $steps[0].status -cne 'completed' -or $steps[0].conclusion -cne 'success') {
            throw "CodeQL job '$name' requires a successful '$stepName' step."
        }
    }
}

Write-Host "Verified CodeQL run $($Run.id) for $ExpectedSha across all three languages."
