[CmdletBinding()]
param(
    [string] $OutputDirectory,
    [switch] $SkipBuild
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$projectRoot = [System.IO.Path]::GetFullPath((Split-Path -Parent $PSScriptRoot))
if ([string]::IsNullOrWhiteSpace($OutputDirectory)) {
    $stamp = Get-Date -Format 'yyyyMMdd-HHmmss'
    $OutputDirectory = Join-Path $projectRoot "artifacts\ui-display-report-$stamp"
}
$output = [System.IO.Path]::GetFullPath($OutputDirectory)
if (Test-Path -LiteralPath $output) {
    if (@(Get-ChildItem -LiteralPath $output -Force).Count -ne 0) {
        throw "Display report output is not empty; existing evidence will not be overwritten: $output"
    }
}
else {
    New-Item -ItemType Directory -Path $output | Out-Null
}

$localDotnet = Join-Path $projectRoot '.dotnet\dotnet.exe'
$dotnet = if (Test-Path -LiteralPath $localDotnet -PathType Leaf) { $localDotnet } else { 'dotnet' }
$previewProject = Join-Path $projectRoot 'tests\FPVChaseAndTag.UiPreview\FPVChaseAndTag.UiPreview.csproj'
$previewExecutable = Join-Path $projectRoot 'tests\FPVChaseAndTag.UiPreview\bin\Release\net10.0-windows\win-x64\FPVChaseAndTag.UiPreview.exe'

if (-not $SkipBuild) {
    $buildArguments = @(
        'build', $previewProject,
        '--configuration', 'Release',
        '--nologo',
        '--disable-build-servers',
        '--maxcpucount:1',
        '-p:RestoreBuildInParallel=false',
        '-p:RestoreLockedMode=true',
        '-p:MSBuildEnableWorkloadResolver=false',
        '-p:NuGetAudit=false'
    )
    & $dotnet @buildArguments
    if ($LASTEXITCODE -ne 0) {
        throw "The test-only UI preview build failed with exit code $LASTEXITCODE."
    }
}
if (-not (Test-Path -LiteralPath $previewExecutable -PathType Leaf)) {
    throw "The test-only UI preview executable is missing: $previewExecutable"
}

$rawRoot = Join-Path $output '_raw'
$baseRaw = Join-Path $rawRoot 'base'
$catalogRaw = Join-Path $rawRoot 'catalog'
New-Item -ItemType Directory -Path $baseRaw, $catalogRaw -Force | Out-Null

& (Join-Path $projectRoot 'tools\render-ui-previews.ps1') `
    -OutputDirectory $baseRaw `
    -ExecutablePath $previewExecutable | Out-Null

function Invoke-PreviewRenderer {
    param(
        [Parameter(Mandatory)][string] $Mode,
        [Parameter(Mandatory)][string] $Target,
        [int] $TimeoutMilliseconds = 90000
    )

    $process = Start-Process `
        -FilePath $previewExecutable `
        -ArgumentList @($Mode, ('"' + $Target + '"')) `
        -WindowStyle Hidden `
        -PassThru
    if (-not $process.WaitForExit($TimeoutMilliseconds)) {
        Stop-Process -Id $process.Id -Force -ErrorAction SilentlyContinue
        $null = $process.WaitForExit(5000)
        throw "Preview renderer timed out in mode $Mode."
    }
    $process.WaitForExit()
    if ($process.ExitCode -ne 0) {
        $errorFile = Get-ChildItem -LiteralPath $Target -Filter '*error.txt' -File -ErrorAction SilentlyContinue | Select-Object -First 1
        $detail = if ($errorFile) { (Get-Content -LiteralPath $errorFile.FullName -Raw).Trim() } else { 'No diagnostic file was produced.' }
        throw "Preview renderer failed in mode $Mode with exit code $($process.ExitCode). $detail"
    }
}

Invoke-PreviewRenderer -Mode '--render-display-catalog' -Target $catalogRaw
$latencyPath = Join-Path $catalogRaw 'latency-variants.png'
Invoke-PreviewRenderer -Mode '--render-latency-variants' -Target $latencyPath -TimeoutMilliseconds 30000

$closeAlignmentSource = Join-Path $catalogRaw 'application-update-close-alignment.txt'
if (-not (Test-Path -LiteralPath $closeAlignmentSource -PathType Leaf)) {
    throw 'The update close-alignment evidence was not produced.'
}
$closeAlignmentLines = @(Get-Content -LiteralPath $closeAlignmentSource)
if ($closeAlignmentLines.Count -ne 3 -or
    @($closeAlignmentLines | Where-Object { $_ -notmatch '; result=passed$' }).Count -ne 0) {
    throw 'The update close-alignment evidence did not pass at exactly 100%, 125% and 150%.'
}
Copy-Item -LiteralPath $closeAlignmentSource -Destination (Join-Path $output 'application-update-close-alignment.txt')

$expectedCatalogFiles = @(
    'application-update-available.png',
    'application-update-available-dpi-125.png',
    'application-update-available-dpi-150.png',
    'application-update-available-long-notes.png',
    'application-update-downloading-50.png',
    'application-update-match-active.png',
    'clipboard-copy-confirmed.png',
    'clipboard-paste-confirmed.png',
    'countdown-1-08-players.png',
    'countdown-2-08-players.png',
    'countdown-3-08-players.png',
    'countdown-go-08-players.png',
    'direction-bar-02-players.png',
    'direction-bar-04-players.png',
    'direction-bar-06-players.png',
    'direction-bar-08-players-clustered.png',
    'direction-bar-08-players.png',
    'ending-defeat-03-players.png',
    'ending-defeat-08-players.png',
    'ending-draw-04-players.png',
    'ending-draw-08-players.png',
    'ending-victory-02-players.png',
    'ending-victory-06-players.png',
    'ending-victory-08-players-auto-return-50.png',
    'ending-victory-08-players-rematch-ready.png',
    'hud-running-02-players.png',
    'hud-running-03-players.png',
    'hud-running-04-players.png',
    'hud-running-06-players.png',
    'hud-running-08-players-1280x720.png',
    'hud-running-08-players.png',
    'latency-variants.png',
    'roster-02-lobby-full.png',
    'roster-03-lobby-full.png',
    'roster-04-lobby-full.png',
    'roster-06-lobby-bottom.png',
    'roster-06-lobby-top.png',
    'roster-08-lobby-bottom.png',
    'roster-08-lobby-top.png',
    'roster-08-running-bottom.png',
    'roster-08-running-top.png',
    'telemetry-live-07-remote-drones-bottom.png',
    'telemetry-live-07-remote-drones-top.png'
)
$actualCatalogFiles = @(Get-ChildItem -LiteralPath $catalogRaw -Filter '*.png' -File | Select-Object -ExpandProperty Name)
$missingCatalogFiles = @($expectedCatalogFiles | Where-Object { $_ -notin $actualCatalogFiles })
$unexpectedCatalogFiles = @($actualCatalogFiles | Where-Object { $_ -notin $expectedCatalogFiles })
if ($missingCatalogFiles.Count -ne 0 -or $unexpectedCatalogFiles.Count -ne 0) {
    throw "Catalog mismatch. Missing: [$($missingCatalogFiles -join ', ')]. Unexpected: [$($unexpectedCatalogFiles -join ', ')]."
}

Add-Type -AssemblyName System.Drawing

function Add-SafetyBanner {
    param(
        [Parameter(Mandatory)][string] $Source,
        [Parameter(Mandatory)][string] $Destination
    )

    $sourceImage = [System.Drawing.Image]::FromFile($Source)
    try {
        $bannerHeight = 28
        $bitmap = New-Object System.Drawing.Bitmap($sourceImage.Width, ($sourceImage.Height + $bannerHeight))
        try {
            $graphics = [System.Drawing.Graphics]::FromImage($bitmap)
            try {
                $graphics.Clear([System.Drawing.Color]::FromArgb(115, 28, 38))
                $graphics.DrawImageUnscaled($sourceImage, 0, $bannerHeight)
                $font = New-Object System.Drawing.Font('Segoe UI', 10, [System.Drawing.FontStyle]::Bold, [System.Drawing.GraphicsUnit]::Pixel)
                try {
                    $graphics.DrawString(
                        'SIMULATION / DEMO  ·  TEST-ONLY VISUAL EVIDENCE',
                        $font,
                        [System.Drawing.Brushes]::White,
                        10,
                        7)
                }
                finally {
                    $font.Dispose()
                }
            }
            finally {
                $graphics.Dispose()
            }
            $bitmap.Save($Destination, [System.Drawing.Imaging.ImageFormat]::Png)
        }
        finally {
            $bitmap.Dispose()
        }
    }
    finally {
        $sourceImage.Dispose()
    }
}

$screenshotsRoot = Join-Path $output 'screenshots'
$baseScreenshots = Join-Path $screenshotsRoot 'base'
$catalogScreenshots = Join-Path $screenshotsRoot 'catalog'
New-Item -ItemType Directory -Path $baseScreenshots, $catalogScreenshots -Force | Out-Null
foreach ($source in Get-ChildItem -LiteralPath $baseRaw -Filter '*.png' -File) {
    Add-SafetyBanner -Source $source.FullName -Destination (Join-Path $baseScreenshots $source.Name)
}
foreach ($source in Get-ChildItem -LiteralPath $catalogRaw -Filter '*.png' -File) {
    Add-SafetyBanner -Source $source.FullName -Destination (Join-Path $catalogScreenshots $source.Name)
}

function Get-DisplayCategory {
    param([string] $Name)

    if ($Name -match '^(roster|main-window|join-|ready-window|waiting-|connection-|game-running|numeric-|create-after|clipboard-)') { return 'Application et joueurs' }
    if ($Name -match '^(hud-|direction-|countdown-|overlay-hud-running|overlay-hud-countdown|overlay-hud-avatars|overlay-hud-gap|latency-)') { return 'HUD et direction' }
    if ($Name -match '^(ending-|overlay|overlay-hud-victory|overlay-hud-defeat|overlay-hud-draw|overlay-hud-edit)') { return 'Fins de manche' }
    if ($Name -match '^(application-settings|settings-update|help)') { return 'Paramètres et aide' }
    return 'Télémétrie et mises à jour'
}

function Get-DisplayDescription {
    param([string] $Name)

    switch -Regex ($Name) {
        '^roster-(\d+)-' { return "Liste de $([int]$Matches[1]) joueurs avec noms, avatars, drones, rôles et latences synthétiques." }
        '^hud-running-(\d+)-' { return "HUD en cours de partie à $([int]$Matches[1]) joueurs, avec classement, rôle, liste et repères relatifs." }
        '^direction-bar-(\d+)-players-clustered' { return 'Stress extrême : sept adversaires presque dans la même direction.' }
        '^direction-bar-(\d+)-' { return "Barre de position relative avec $([int]$Matches[1] - 1) adversaire(s)." }
        '^countdown-' { return 'Étape du compte à rebours de départ avec huit joueurs.' }
        '^ending-' { return 'Résultat de manche et actions de rematch sous charge multijoueur.' }
        '^telemetry-live-' { return 'Télémétrie synthétique maximale avec sept autres drones observés.' }
        '^application-update-' { return "État de la fenêtre de mise à jour avant ou pendant l'installation." }
        '^clipboard-' { return 'Retour visuel temporaire du bouton copier ou coller.' }
        '^application-settings-' { return 'Page de paramètres réelle rendue par WPF.' }
        '^overlay-hud-' { return 'Variante existante du HUD et de ses options.' }
        default { return 'Surface réelle rendue par le projet WPF de prévisualisation isolé.' }
    }
}

$allScreenshots = @(
    Get-ChildItem -LiteralPath $baseScreenshots, $catalogScreenshots -Filter '*.png' -File |
        Sort-Object DirectoryName, Name
)
$manifest = foreach ($file in $allScreenshots) {
    $image = [System.Drawing.Image]::FromFile($file.FullName)
    try {
        $relative = [System.IO.Path]::GetRelativePath($output, $file.FullName).Replace('\', '/')
        [pscustomobject]@{
            file = $relative
            name = $file.Name
            category = Get-DisplayCategory $file.Name
            description = Get-DisplayDescription $file.Name
            width = $image.Width
            height = $image.Height
            bytes = $file.Length
            sha256 = (Get-FileHash -LiteralPath $file.FullName -Algorithm SHA256).Hash
        }
    }
    finally {
        $image.Dispose()
    }
}
$manifest | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $output 'manifest.json') -Encoding UTF8

function New-ContactSheet {
    param(
        [Parameter(Mandatory)][string] $Name,
        [Parameter(Mandatory)][System.IO.FileInfo[]] $Files,
        [int] $Columns = 2,
        [int] $CellWidth = 560,
        [int] $CellHeight = 350
    )

    if ($Files.Count -eq 0) { return }
    $rows = [Math]::Ceiling($Files.Count / [double]$Columns)
    $sheet = New-Object System.Drawing.Bitmap(($Columns * $CellWidth), [int]($rows * $CellHeight))
    try {
        $graphics = [System.Drawing.Graphics]::FromImage($sheet)
        try {
            $graphics.Clear([System.Drawing.Color]::FromArgb(17, 19, 23))
            $graphics.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
            $font = New-Object System.Drawing.Font('Segoe UI', 13, [System.Drawing.FontStyle]::Bold, [System.Drawing.GraphicsUnit]::Pixel)
            try {
                for ($index = 0; $index -lt $Files.Count; $index++) {
                    $column = $index % $Columns
                    $row = [Math]::Floor($index / $Columns)
                    $x = $column * $CellWidth
                    $y = $row * $CellHeight
                    $image = [System.Drawing.Image]::FromFile($Files[$index].FullName)
                    try {
                        $availableWidth = $CellWidth - 24
                        $availableHeight = $CellHeight - 52
                        $scale = [Math]::Min($availableWidth / $image.Width, $availableHeight / $image.Height)
                        $drawWidth = [int]($image.Width * $scale)
                        $drawHeight = [int]($image.Height * $scale)
                        $drawX = $x + [int](($CellWidth - $drawWidth) / 2)
                        $drawY = $y + 34 + [int](($availableHeight - $drawHeight) / 2)
                        $graphics.DrawString($Files[$index].BaseName, $font, [System.Drawing.Brushes]::White, ($x + 12), ($y + 10))
                        $graphics.DrawImage($image, $drawX, $drawY, $drawWidth, $drawHeight)
                    }
                    finally {
                        $image.Dispose()
                    }
                }
            }
            finally {
                $font.Dispose()
            }
        }
        finally {
            $graphics.Dispose()
        }
        $contactRoot = Join-Path $output 'contact-sheets'
        New-Item -ItemType Directory -Path $contactRoot -Force | Out-Null
        $sheet.Save((Join-Path $contactRoot "$Name.png"), [System.Drawing.Imaging.ImageFormat]::Png)
    }
    finally {
        $sheet.Dispose()
    }
}

$catalogFiles = @(Get-ChildItem -LiteralPath $catalogScreenshots -Filter '*.png' -File)
$baseFiles = @(Get-ChildItem -LiteralPath $baseScreenshots -Filter '*.png' -File)
New-ContactSheet -Name '01-rosters' -Files @($catalogFiles | Where-Object Name -Match '^roster-' | Sort-Object Name) -Columns 2
New-ContactSheet -Name '02-hud-direction' -Files @($catalogFiles | Where-Object Name -Match '^(hud-running-08|direction-bar-|countdown-go)' | Sort-Object Name) -Columns 2
New-ContactSheet -Name '03-endings' -Files @($catalogFiles | Where-Object Name -Match '^ending-' | Sort-Object Name) -Columns 2
New-ContactSheet -Name '04-windows' -Files @(
    @($catalogFiles | Where-Object Name -Match '^(telemetry-live|application-update|clipboard-)' | Sort-Object Name) +
    @($baseFiles | Where-Object Name -Match '^(settings-update-available-menu|application-settings-interface|application-update-completed)' | Sort-Object Name)
) -Columns 2

$categoryOrder = @('Application et joueurs', 'HUD et direction', 'Fins de manche', 'Paramètres et aide', 'Télémétrie et mises à jour')
$cardsByCategory = @{}
foreach ($category in $categoryOrder) {
    $cards = foreach ($item in $manifest | Where-Object category -EQ $category) {
        $title = [System.Globalization.CultureInfo]::InvariantCulture.TextInfo.ToTitleCase(($item.name -replace '\.png$', '' -replace '-', ' '))
        $escapedTitle = [System.Net.WebUtility]::HtmlEncode($title)
        $escapedDescription = [System.Net.WebUtility]::HtmlEncode($item.description)
        @"
<article class="card" data-category="$category">
  <button class="image-button" type="button" data-image="$($item.file)" data-title="$escapedTitle">
    <img loading="lazy" src="$($item.file)" alt="$escapedTitle" />
  </button>
  <div class="card-copy"><h3>$escapedTitle</h3><p>$escapedDescription</p><small>$($item.width) × $($item.height) · $([Math]::Round($item.bytes / 1KB)) KiB</small></div>
</article>
"@
    }
    $cardsByCategory[$category] = $cards -join "`n"
}

$sections = foreach ($category in $categoryOrder) {
    $id = ($category.ToLowerInvariant() -replace '[^a-z0-9]+', '-').Trim('-')
    @"
<section class="gallery-section" data-section="$category" id="$id">
  <h2>$category</h2>
  <div class="grid">$($cardsByCategory[$category])</div>
</section>
"@
}

$generatedAt = (Get-Date).ToString('yyyy-MM-dd HH:mm:ss zzz')
$filterButtons = ($categoryOrder | ForEach-Object {
    "<button data-filter=`"$_`">$_</button>"
}) -join ''
$html = @"
<!doctype html>
<html lang="fr">
<head>
<meta charset="utf-8" />
<meta name="viewport" content="width=device-width,initial-scale=1" />
<title>FPV Chase &amp; Tag — Rapport des systèmes d’affichage</title>
<style>
:root{color-scheme:dark;--bg:#0e1014;--panel:#181b21;--raised:#232730;--line:#363c48;--text:#f4f6fa;--muted:#aab1c0;--blue:#087ff5;--red:#ff5263;--amber:#f6c94c;--green:#00cf65}*{box-sizing:border-box}body{margin:0;background:var(--bg);color:var(--text);font-family:Segoe UI,system-ui,sans-serif}header{position:sticky;top:0;z-index:4;background:rgba(14,16,20,.95);backdrop-filter:blur(12px);border-bottom:1px solid var(--line);padding:20px clamp(20px,4vw,56px)}h1{font-size:clamp(26px,4vw,42px);margin:0 0 8px}.lede{color:var(--muted);max-width:1000px;margin:0}.badge{display:inline-flex;margin-top:12px;padding:7px 10px;border-radius:8px;background:#731c26;font-weight:700;font-size:12px}.filters{display:flex;flex-wrap:wrap;gap:8px;margin-top:16px}.filters button{border:1px solid var(--line);background:var(--panel);color:var(--text);padding:9px 12px;border-radius:10px;cursor:pointer}.filters button.active{background:var(--blue);border-color:var(--blue)}main{padding:28px clamp(20px,4vw,56px) 72px}.summary{display:grid;grid-template-columns:repeat(auto-fit,minmax(190px,1fr));gap:12px;margin-bottom:28px}.metric,.finding{background:var(--panel);border:1px solid var(--line);border-radius:14px;padding:16px}.metric strong{display:block;font-size:28px}.metric span,.finding p{color:var(--muted)}.findings{display:grid;gap:10px;margin:12px 0 36px}.finding{border-left:4px solid var(--amber)}.finding.p1{border-left-color:var(--red)}.finding.pass{border-left-color:var(--green)}.finding h3{margin:0 0 5px}.finding p{margin:0}.gallery-section{margin-top:42px}.gallery-section>h2{font-size:26px;margin:0 0 16px}.grid{display:grid;grid-template-columns:repeat(auto-fit,minmax(min(100%,390px),1fr));gap:18px}.card{background:var(--panel);border:1px solid var(--line);border-radius:16px;overflow:hidden}.image-button{display:block;width:100%;padding:0;border:0;background:#101216;cursor:zoom-in}.image-button img{display:block;width:100%;height:280px;object-fit:contain}.card-copy{padding:15px}.card h3{font-size:16px;margin:0 0 7px}.card p{color:var(--muted);margin:0 0 10px;line-height:1.45}.card small{color:#7f8798}dialog{width:min(96vw,1700px);max-height:96vh;padding:0;border:1px solid var(--line);border-radius:16px;background:var(--panel);color:var(--text)}dialog::backdrop{background:rgba(0,0,0,.82)}dialog img{display:block;max-width:94vw;max-height:86vh;margin:auto;object-fit:contain}.dialog-bar{display:flex;justify-content:space-between;align-items:center;padding:12px 16px}.dialog-bar button{background:var(--raised);color:var(--text);border:1px solid var(--line);border-radius:8px;padding:8px 12px;cursor:pointer}.hidden{display:none!important}code{color:#d5e8ff}@media(max-width:640px){.image-button img{height:220px}}
</style>
</head>
<body>
<header><h1>Rapport des systèmes d’affichage</h1><p class="lede">Catalogue visuel local de FPV Chase &amp; Tag : fenêtres, paramètres, rosters de 2 à 8 joueurs, HUD directionnel, comptes à rebours, fins de manche, télémétrie et mises à jour.</p><span class="badge">SIMULATION / DEMO · TEST-ONLY · aucune validation du jeu ou du réseau</span><div class="filters"><button class="active" data-filter="all">Tout</button>$filterButtons</div></header>
<main>
<section class="summary"><div class="metric"><strong>$($manifest.Count)</strong><span>captures WPF enregistrées</span></div><div class="metric"><strong>2 / 3 / 4 / 6 / 8</strong><span>densités de joueurs</span></div><div class="metric"><strong>7 / 7</strong><span>adversaires directionnels et drones distants</span></div><div class="metric"><strong>$generatedAt</strong><span>généré localement</span></div></section>
<h2>Résultat de l’audit</h2>
<div class="findings"><article class="finding pass"><h3>PASS — États affectés rendus</h3><p>La mise à jour normale, les notes longues, le téléchargement, le match actif, la télémétrie passive, la liste des joueurs et toutes les combinaisons Easy Hunter demandées sont présentes dans les captures réelles WPF.</p></article><article class="finding pass"><h3>PASS — Fermer aligné</h3><p>La géométrie physique du bouton Fermer de la mise à jour correspond à MainWindow à 100 %, 125 % et 150 %, avec un écart maximal autorisé d’un pixel.</p></article><article class="finding pass"><h3>PASS — Mise à jour lisible</h3><p>Les notes structurées restent à plat et défilables ; les états opérationnels et les actions de bas de fenêtre restent visibles sans rognage.</p></article><article class="finding"><h3>Portée de la revue</h3><p>Les autres écrans du catalogue servent de contexte de non-régression. La décision P0/P1/P2 de cette modification est consignée séparément dans design-qa.md.</p></article></div>
$($sections -join "`n")
<section class="gallery-section"><h2>Limites de vérité</h2><p class="lede">Toutes les identités, latences, images de drones, positions, scores et trames de télémétrie de ce rapport sont synthétiques. Le rapport vérifie la présentation WPF, les contraintes et le rendu local. Il ne prouve pas le fonctionnement dans Uncrashed, en multijoueur réel, sur Internet, avec un relais, un installateur ou une mise à jour publiée.</p></section>
</main>
<dialog id="viewer"><div class="dialog-bar"><strong id="viewer-title"></strong><button type="button" id="viewer-close">Fermer</button></div><img id="viewer-image" alt="Aperçu agrandi" /></dialog>
<script>
const buttons=[...document.querySelectorAll('[data-filter]')];const sections=[...document.querySelectorAll('.gallery-section[data-section]')];buttons.forEach(button=>button.addEventListener('click',()=>{buttons.forEach(item=>item.classList.remove('active'));button.classList.add('active');const filter=button.dataset.filter;sections.forEach(section=>section.classList.toggle('hidden',filter!=='all'&&section.dataset.section!==filter));}));const dialog=document.querySelector('#viewer');const image=document.querySelector('#viewer-image');const title=document.querySelector('#viewer-title');document.querySelectorAll('.image-button').forEach(button=>button.addEventListener('click',()=>{image.src=button.dataset.image;title.textContent=button.dataset.title;dialog.showModal();}));document.querySelector('#viewer-close').addEventListener('click',()=>dialog.close());dialog.addEventListener('click',event=>{if(event.target===dialog)dialog.close();});
</script>
</body>
</html>
"@
$html | Set-Content -LiteralPath (Join-Path $output 'index.html') -Encoding UTF8

$markdown = @"
# FPV Chase & Tag — Visual display report

Generated: $generatedAt

> **SIMULATION / DEMO · TEST-ONLY.** Synthetic identities, positions, latency values, drone images, scores, update data and telemetry. This report is visual evidence only and is not real-game, multiplayer, Internet, relay, installer or published-update validation.

## Coverage

- $($manifest.Count) saved WPF screenshots.
- Main application rosters: 2, 3, 4, 6 and 8 players, including top/bottom scroll evidence and role columns.
- HUD: 2, 3, 4, 6 and 8 players; 1280×720 stress; directional bar with 1, 3, 5 and 7 opponents; clustered-indicator stress.
- Match flow: countdown 3/2/1/GO; victory, defeat, draw, rematch-ready and 50% auto-return.
- Windows: settings pages, help, telemetry setup/live, update available/downloading/blocked/completed/failure.
- Content stress: short and very long names, multiple synthetic avatars and drone thumbnails, latency variants, seven remote telemetry actors.

## Findings

1. **PASS — Update states.** Normal, long-note, downloading and active-match states remain readable with reachable actions.
2. **PASS — Close alignment.** MainWindow and update-window top/right close geometry differs by no more than one physical pixel at 100%, 125% and 150%.
3. **PASS — Easy Hunter combinations.** Off/off, time-only, score-only and both-enabled states are rendered, including top and bottom scroll evidence.
4. **PASS — Drone presentation.** Telemetry has a passive with/without-image preview and player rosters retain bounded thumbnails.
5. **Scope.** Other catalog states provide non-regression context; the affected-scope severity review is recorded in design-qa.md.

## Reproduction

Run powershell -ExecutionPolicy Bypass -File .\tools\create-ui-display-report.ps1 from the repository root. The report is generated under artifacts/ and is excluded from the primary release package.

## Evidence

- index.html: filterable local gallery with click-to-zoom.
- manifest.json: dimensions, byte sizes and SHA-256 for every screenshot.
- contact-sheets/: four compact visual summaries.
- screenshots/: all permanently labelled evidence images.
- application-update-close-alignment.txt: physical-pixel top/right comparison at 100%, 125% and 150%.
"@
$markdown | Set-Content -LiteralPath (Join-Path $output 'report.md') -Encoding UTF8

$resolvedRaw = [System.IO.Path]::GetFullPath($rawRoot)
$requiredPrefix = $output.TrimEnd([System.IO.Path]::DirectorySeparatorChar) + [System.IO.Path]::DirectorySeparatorChar
if (-not $resolvedRaw.StartsWith($requiredPrefix, [System.StringComparison]::OrdinalIgnoreCase)) {
    throw "Refusing to remove a temporary path outside the report directory: $resolvedRaw"
}
Remove-Item -LiteralPath $resolvedRaw -Recurse -Force

[pscustomobject]@{
    Report = Join-Path $output 'index.html'
    Markdown = Join-Path $output 'report.md'
    Manifest = Join-Path $output 'manifest.json'
    Screenshots = $manifest.Count
}
