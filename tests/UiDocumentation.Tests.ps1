[CmdletBinding()]
param()

$ErrorActionPreference = 'Stop'

function Assert-True {
    param(
        [Parameter(Mandatory)]
        [bool] $Condition,

        [Parameter(Mandatory)]
        [string] $Message
    )

    if (-not $Condition) {
        throw $Message
    }
}

$repositoryRoot = Split-Path -Parent $PSScriptRoot
$catalogRoot = Join-Path $repositoryRoot 'docs/ui-elements'
$catalogIndex = Join-Path $catalogRoot 'README.md'

Assert-True (Test-Path -LiteralPath $catalogIndex -PathType Leaf) 'The UI element catalog index is missing.'

$componentDirectories = @(
    Get-ChildItem -LiteralPath $catalogRoot -Directory |
        Where-Object Name -ne 'shared' |
        Sort-Object Name
)
Assert-True ($componentDirectories.Count -eq 38) "Expected 38 documented UI components, found $($componentDirectories.Count)."

$indexText = Get-Content -LiteralPath $catalogIndex -Raw
$indexOverviewMatches = [regex]::Matches($indexText, '\[[^\]]+\]\(([^/)]+)/overview\.md\)')
$indexTechnicalMatches = [regex]::Matches($indexText, '\[[^\]]+\]\(([^/)]+)/technical\.md\)')
$indexedOverviewNames = @($indexOverviewMatches | ForEach-Object { $_.Groups[1].Value } | Sort-Object -Unique)
$indexedTechnicalNames = @($indexTechnicalMatches | ForEach-Object { $_.Groups[1].Value } | Sort-Object -Unique)

Assert-True ($indexedOverviewNames.Count -eq 38) "The catalog index links to $($indexedOverviewNames.Count) overview files instead of 38."
Assert-True ($indexedTechnicalNames.Count -eq 38) "The catalog index links to $($indexedTechnicalNames.Count) technical files instead of 38."

foreach ($directory in $componentDirectories) {
    $overviewPath = Join-Path $directory.FullName 'overview.md'
    $technicalPath = Join-Path $directory.FullName 'technical.md'

    Assert-True (Test-Path -LiteralPath $overviewPath -PathType Leaf) "Missing overview.md for $($directory.Name)."
    Assert-True (Test-Path -LiteralPath $technicalPath -PathType Leaf) "Missing technical.md for $($directory.Name)."
    Assert-True ($indexedOverviewNames -contains $directory.Name) "The index does not link to $($directory.Name)/overview.md."
    Assert-True ($indexedTechnicalNames -contains $directory.Name) "The index does not link to $($directory.Name)/technical.md."

    $overview = Get-Content -LiteralPath $overviewPath -Raw
    $technical = Get-Content -LiteralPath $technicalPath -Raw

    Assert-True ($overview -match '(?m)^# .+ — overview\s*$') "$($directory.Name)/overview.md has no canonical title."
    Assert-True ($overview -match '(?m)^## Purpose\s*$') "$($directory.Name)/overview.md has no Purpose section."
    Assert-True ($technical -match '(?m)^# .+ — technical specification\s*$') "$($directory.Name)/technical.md has no canonical title."
    Assert-True ($technical -match '(?mi)^## (?:Sources(?: .*)?|Scope and sources)\s*$') "$($directory.Name)/technical.md has no sources section."
    Assert-True ($technical -match '\.\./shared/technical-foundation\.md') "$($directory.Name)/technical.md does not inherit the shared technical foundation."
    Assert-True ($technical -match '(?m)^## Verification checklist\s*$') "$($directory.Name)/technical.md has no verification checklist."
}

$markdownFiles = @(Get-ChildItem -LiteralPath $catalogRoot -Filter '*.md' -File -Recurse)
foreach ($markdownFile in $markdownFiles) {
    $text = Get-Content -LiteralPath $markdownFile.FullName -Raw
    $links = [regex]::Matches($text, '(?<!\!)\[[^\]]*\]\(([^)]+)\)')
    foreach ($link in $links) {
        $target = $link.Groups[1].Value.Trim()
        if ($target.StartsWith('#') -or
            $target -match '^(?i:https?|mailto|codex):' -or
            $target.Contains('://')) {
            continue
        }

        $pathPart = ($target -split '#', 2)[0]
        if ([string]::IsNullOrWhiteSpace($pathPart)) {
            continue
        }

        $decodedPath = [Uri]::UnescapeDataString($pathPart)
        $resolved = [System.IO.Path]::GetFullPath((Join-Path $markdownFile.DirectoryName $decodedPath))
        Assert-True (Test-Path -LiteralPath $resolved) "Broken local link in $($markdownFile.FullName): $target"
    }
}

$guide = Get-Content -LiteralPath (Join-Path $repositoryRoot 'docs/ui.md') -Raw
$illustrations = @(Get-ChildItem -LiteralPath (Join-Path $repositoryRoot 'docs/assets/screenshots') -File -Filter '*.png')
Assert-True ($illustrations.Count -eq 6) 'Review the six HUD guide illustrations when the set changes.'
foreach ($illustration in $illustrations) {
    Assert-True ($guide.Contains("(assets/screenshots/$($illustration.Name))")) "Orphaned guide image $($illustration.Name)."
}

Write-Host "UI documentation catalog: PASS ($($componentDirectories.Count) components, $($markdownFiles.Count) Markdown files)."
