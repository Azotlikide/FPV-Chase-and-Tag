[CmdletBinding()]
param()

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$projectRoot = [System.IO.Path]::GetFullPath((Split-Path -Parent $PSScriptRoot))
$modulePath = Join-Path $projectRoot 'tools\drone-profile-probe\FPVChaseAndTagDroneProfileProbe\Scripts\main.lua'
if (-not (Test-Path -LiteralPath $modulePath -PathType Leaf)) {
    throw "Drone-profile probe module is missing: $modulePath"
}
$content = [System.IO.File]::ReadAllText($modulePath)

function Assert-Matches {
    param([Parameter(Mandatory)] [string] $Pattern, [Parameter(Mandatory)] [string] $Message)
    if ($content -notmatch $Pattern) { throw $Message }
}

function Assert-DoesNotMatch {
    param([Parameter(Mandatory)] [string] $Pattern, [Parameter(Mandatory)] [string] $Message)
    if ($content -match $Pattern) { throw $Message }
}

Assert-Matches 'REAL LOCAL INSPECTION - NOT PRODUCT FUNCTIONALITY' `
    'The probe must remain permanently labelled as a developer-only real local inspection.'
Assert-Matches 'local MAX_SCAN_ATTEMPTS\s*=\s*\d+' 'The probe must bound capture retries.'
Assert-Matches 'local MAX_OWNER_CANDIDATES\s*=\s*\d+' 'The probe must bound queued UserWidget candidates.'
Assert-Matches 'local MAX_OWNER_INSPECTIONS_PER_ATTEMPT\s*=\s*\d+' `
    'The probe must bound UserWidget inspections per game-thread attempt.'
Assert-Matches 'local MAX_TEXT_BLOCK_CANDIDATES\s*=\s*1024' `
    'The exact-anchor fallback must bound each current-object TextBlock scan to 1024 entries.'
Assert-Matches 'local MAX_TEXT_BLOCK_INSPECTIONS_PER_ATTEMPT\s*=\s*128' `
    'The exact-anchor fallback must inspect at most 128 TextBlocks per game-thread attempt.'
Assert-Matches 'local MAX_ANCHOR_PARENT_DEPTH\s*=\s*\d+' `
    'The exact-anchor fallback must bound visual parent traversal.'
Assert-Matches 'local MAX_WIDGET_TREE_NODES\s*=\s*\d+' 'The probe must bound owner-local widget traversal.'
Assert-Matches 'local MAX_WIDGET_TREE_DEPTH\s*=\s*\d+' 'The probe must bound owner-local widget depth.'
Assert-Matches 'local MAX_PANEL_CHILDREN\s*=\s*\d+' 'The probe must bound each panel child list.'
Assert-Matches 'local MAX_OWNER_RETRY_ATTEMPTS\s*=\s*\d+' 'The probe must bound owner initialization retries.'
Assert-Matches 'local promising_owner\s*=\s*nil' `
    'The probe must retain at most one promising hidden settings owner for bounded priority retries.'
Assert-Matches 'local MAX_REPORT_BYTES\s*=\s*\d+' 'The probe must bound its report.'
Assert-Matches 'local MAX_TEXTURE_DIMENSION\s*=\s*\d+' 'The probe must reject incoherent image dimensions.'
Assert-DoesNotMatch 'NotifyOnNewObject\s*\(' `
    'The probe must not invoke Lua from UE4SS 3.0.1 object-construction callbacks during async map loading.'
Assert-Matches 'FindAllOf\("UserWidget"\)' `
    'The game-thread probe must enumerate only the current bounded UserWidget set.'
Assert-Matches 'FindAllOf\("TextBlock"\)' `
    'The game-thread probe must enumerate only the current bounded TextBlock set.'
Assert-Matches '(?s)local function enumerate_current_widget_candidates\(\).*?owner_count\s*>\s*MAX_OWNER_CANDIDATES.*?text_block_count\s*>\s*MAX_TEXT_BLOCK_CANDIDATES.*?end' `
    'Both current-object scans must remain explicitly bounded.'
Assert-Matches 'owner_candidate_start \+ owner_candidate_count - 1\) % MAX_OWNER_CANDIDATES\) \+ 1' `
    'The circular queue must append the first owner at its current one-based start index.'
Assert-DoesNotMatch 'owner_candidate_start \+ owner_candidate_count - 2' `
    'The circular queue must not use the former off-by-one append expression.'
Assert-DoesNotMatch 'RegisterLoadMap(?:Pre|Post)Hook|map_load_in_progress' `
    'The probe must not use the unsafe UE4SS 3.0.1 LoadMap wrappers.'
Assert-Matches '(?s)ExecuteInGameThread\(function\(\).*?pcall\(capture_visible_card\).*?reset_probe_object_refs\(false\).*?end\)' `
    'The probe must release every enumerated UObject wrapper before leaving each game-thread capture.'
Assert-DoesNotMatch 'GetOuter\s*\(' `
    'Known UserWidget candidates must make all Outer traversal unnecessary.'
Assert-DoesNotMatch ':IsA\s*\(' `
    'The probe must not depend on UE4SS string-to-UClass lookup.'
Assert-Matches 'value\s*==\s*ANCHOR_TEXT' `
    'The probe must require the exact Current settings anchor.'
Assert-Matches 'model_name,\s*model_score\s*=\s*nil,\s*7' `
    'The probe must not persist an arbitrary unrelated TextBlock as the model name.'
Assert-Matches '(?s)local function is_instruction_like_model_label\(value\).*?word_count\s*>\s*4.*?lowercase_word_count\s*>=\s*2.*?end' `
    'The probe must reject localized progress instructions without a translation denylist.'
Assert-Matches '(?s)local function is_plausible_model_name\(value\).*?value:find\("\[A-Za-z0-9\]"\).*?end' `
    'The probe must reject punctuation-only model labels while accepting real numeric drone names.'
Assert-Matches 'PROFILE_DESIGNER_FALLBACKS\[value:lower\(\)\]' `
    'The probe must reject Rookie as a designer fallback rather than a selected drone.'
Assert-Matches '(?s)local function model_text_score\(widget, value\).*?not is_plausible_model_name\(value\).*?is_instruction_like_model_label\(value\).*?return -1' `
    'Instruction-like Current-card captions must be rejected before model scoring.'
Assert-Matches '(?s)if not is_plausible_model_name\(model_name\) then\s*return build_report\("model-not-found"' `
    'The probe must revalidate the selected model before writing its report.'
Assert-Matches 'anchored_digit_model_name,\s*anchored_digit_model_score\s*=\s*nil,\s*3' `
    'A bounded digit-bearing model candidate must begin below the strong unanchored threshold.'
Assert-Matches 'if value:find\("%d"\)\s*and\s*score\s*>\s*anchored_digit_model_score then' `
    'The anchored model preference must track digit-bearing non-anchor text independently of strong scoring.'
Assert-Matches 'if anchor_found and anchored_digit_model_name and\s*\(not model_name or not model_name:find\("%d"\)\) then' `
    'A same-subtree digit-bearing label may replace only an absent or non-digit strong label after the exact anchor is found.'
Assert-Matches 'thumbnail,\s*thumbnail_best_score\s*=\s*nil,\s*17' `
    'The probe must not persist an arbitrary same-widget background image as the thumbnail.'
Assert-Matches 'owner\.WidgetTree' 'The probe must stay inside the exact anchor owner WidgetTree.'
Assert-Matches 'tree\.RootWidget' 'Owner-local traversal must start at the WidgetTree root.'
Assert-Matches 'widget:GetParent\(\)' `
    'The exact-anchor fallback must follow only the bounded UWidget visual parent chain.'
Assert-Matches 'get_text_block_value\(anchor\)\s*==\s*ANCHOR_TEXT' `
    'TextBlock candidates must be read on the game thread and require the exact anchor.'
Assert-Matches 'scan_widget_subtree\(root\)' `
    'The fallback must inspect the smallest bounded ancestor subtree containing the profile fields.'
Assert-Matches 'for parent_depth = 0, MAX_ANCHOR_PARENT_DEPTH do' `
    'The visual parent walk must stop at its explicit depth bound.'
Assert-Matches 'audited_card_root = get_class_name\(root\) == PROFILE_CARD_ROOT_CLASS' `
    'The bounded parent walk must recognize the audited Current-settings HorizontalBox.'
Assert-Matches 'if not owner and is_valid_object\(promising_owner\) then' `
    'A hidden settings owner with both strong profile fields must be retried before the round-robin queue.'
Assert-Matches 'if not is_valid_object\(promising_owner\) then' `
    'The priority retry must replace only an invalid retained owner.'
Assert-Matches 'if not is_valid_object\(owner\) or not model_name or not thumbnail then return end' `
    'Only an owner containing both strong profile fields may receive bounded priority retries.'
Assert-Matches 'if class_name == "TextBlock" and is_widget_visible\(widget\) then' `
    'Only known TextBlock nodes may expose their bounded Text property.'
Assert-Matches 'elseif class_name == "Image" and is_widget_visible\(widget\) then' `
    'Only known Image nodes may expose their Brush property.'
Assert-Matches 'PANEL_CLASS_NAMES\[class_name\]' `
    'Only allowlisted native panel nodes may expose child traversal functions.'
Assert-Matches 'widget:GetChildrenCount\(\)' 'Owner-local traversal must use the bounded PanelWidget child count.'
Assert-Matches 'widget:GetChildAt\(child_index\)' 'Owner-local traversal must retrieve only bounded panel children.'
Assert-Matches 'value\.ResourceObject' 'The probe must follow the UImage brush ResourceObject.'
Assert-Matches 'full_name:match\("\(/Game/' 'Only virtual /Game asset paths may enter the report.'
Assert-Matches 'StaticFindObject\("/Script/Engine\.Default__KismetRenderingLibrary"\)' `
    'Export must resolve the fixed Kismet rendering-library class-default object.'
Assert-DoesNotMatch 'FindFirstOf\("KismetRenderingLibrary"\)' `
    'Export must not search for a non-default Kismet rendering-library instance.'
Assert-Matches 'ExportRenderTarget' 'A reflected RenderTarget export may be attempted when available.'
Assert-Matches 'ExportTexture2D' 'A reflected Texture2D export may be attempted when available.'
Assert-Matches 'ExportRenderTarget\(world, resource_record\.object, selected_module_directory, export_file\)' `
    'RenderTarget export must receive an explicit allowlisted filename with an extension.'
Assert-Matches 'ExportTexture2D\(world, resource_record\.object, selected_module_directory, export_file\)' `
    'Texture2D export must receive an explicit allowlisted filename with an extension.'
Assert-Matches 'hdr_matches_dimensions\(export_path, resource_record\.width, resource_record\.height\)' `
    'A zero-sized or mismatched HDR must not be reported as an exported thumbnail.'
Assert-DoesNotMatch 'local EXPORT_STEM\s*=' `
    'The probe must not pass an extensionless output stem to Unreal export functions.'
Assert-Matches 'Mods/FPVChaseAndTagDroneProfileProbe/Scripts' `
    'Runtime outputs must remain in the dedicated module directory.'
Assert-Matches '"schemaVersion"' 'The report must carry a schema version.'
Assert-Matches '"displayName"' 'The report must carry the selected model display name.'
Assert-Matches '"widgetClass"' 'The report must carry the owning widget class.'
Assert-Matches '"resourceClass"' 'The report must carry the thumbnail resource class.'
Assert-Matches '"assetPath"' 'The report must carry the virtual asset path.'
Assert-Matches '"exportStatus"' 'The report must state the export outcome.'
Assert-Matches '"exportFile"' 'The report must expose only an optional export leaf name.'
Assert-Matches '"exportSha256":null' 'The host collector must add the verified export hash.'
Assert-Matches 'ExecuteInGameThread' 'UObject inspection and reflected export must run on the game thread.'
Assert-Matches 'local function log_stage_once\(stage\)' `
    'The live probe must expose bounded one-shot stage diagnostics.'
foreach ($stage in @(
    'async-loop-enter',
    'game-thread-scheduled',
    'game-thread-enter',
    'capture-start',
    'owner-candidate-observed',
    'owner-queue-overflow',
    'owner-scan-start',
    'owner-scan-complete',
    'owner-profile-candidate-retained',
    'text-block-candidate-observed',
    'text-block-queue-overflow',
    'anchor-text-observed',
    'anchor-parent-scan-start',
    'widget-tree-start',
    'widget-tree-complete',
    'owner-tree-anchor-found',
    'model-candidate-selected',
    'anchored-digit-model-preferred',
    'thumbnail-resource-seen',
    'thumbnail-candidate-selected',
    'export-check-start',
    'export-check-complete',
    'game-thread-returned')) {
    Assert-Matches ('log_stage_once\("' + [regex]::Escape($stage) + '"\)') `
        "The live probe is missing the fixed '$stage' diagnostic stage."
}
$stageCalls = [regex]::Matches($content, 'log_stage_once\(([^\)]*)\)')
foreach ($stageCall in $stageCalls) {
    $argument = $stageCall.Groups[1].Value.Trim()
    if ($argument -ne 'stage' -and $argument -notmatch '^"[a-z-]+"$') {
        throw 'Stage diagnostics must use fixed literals and never include reflected data.'
    }
}

Assert-DoesNotMatch '(?i)SetPropertyValue|__newindex|ProcessConsoleExec|RegisterHook' `
    'The read-only probe must not mutate reflected state or inject console commands.'
Assert-DoesNotMatch '(?i)K2_Set|AddMovementInput|SetActor|Possess\s*\(' `
    'The probe must never move, possess, or control a drone.'
Assert-DoesNotMatch '(?i)require\s*\(\s*["'']socket|socket\.\w+\s*\(|https?://|WebSocket|UdpSocket|TcpClient' `
    'The probe must not open or describe a network path.'
Assert-DoesNotMatch '(?i)SteamId|PlayerName|UserName|GetAddress\s*\(' `
    'The probe must not read identifiers, user names, or native addresses.'
Assert-DoesNotMatch '(?i)LoadAllAssets|DumpAll|DumpObjects|ForEachUObject' `
    'The probe must not force-load or globally dump Unreal objects.'
Assert-DoesNotMatch 'io\.open\s*\([^\r\n]*(?:LOCALAPPDATA|USERPROFILE|TEMP)' `
    'The probe must not write to an environment-derived or personal path.'

# Keep the newest-first cursor formula executable: a stable queue must be
# exhausted within ceil(count / per-attempt-limit) bounded passes.
$candidateCount = 1024
$perAttemptLimit = 128
$cursor = 0
$visited = [System.Collections.Generic.HashSet[int]]::new()
$attempts = [Math]::Ceiling($candidateCount / $perAttemptLimit)
for ($attempt = 0; $attempt -lt $attempts; $attempt++) {
    $inspectionCount = [Math]::Min($candidateCount, $perAttemptLimit)
    for ($step = 0; $step -lt $inspectionCount; $step++) {
        $newestOffset = ($cursor + $step) % $candidateCount
        [void] $visited.Add($newestOffset)
    }
    $cursor = ($cursor + $inspectionCount) % $candidateCount
}
if ($visited.Count -ne $candidateCount) {
    throw 'The bounded TextBlock cursor does not cover every stable candidate.'
}
if ($attempts -ne 8) {
    throw 'The audited TextBlock queue must be covered within exactly eight stable passes.'
}

# Deterministic anchored-selection policy: a digit-bearing model replaces a
# non-digit state label only after the exact anchor is present. Non-digit model
# families remain supported when no digit-bearing candidate exists.
$selectionCases = @(
    @{ Anchor = $true;  Strong = 'Current loaded'; Digit = 'Air 75 II Racing'; Expected = 'Air 75 II Racing' },
    @{ Anchor = $false; Strong = 'Current loaded'; Digit = 'Air 75 II Racing'; Expected = 'Current loaded' },
    @{ Anchor = $true;  Strong = 'Freestyle';      Digit = $null;              Expected = 'Freestyle' },
    @{ Anchor = $true;  Strong = 'Racer 5';        Digit = 'Air 75 II Racing'; Expected = 'Racer 5' }
)
foreach ($case in $selectionCases) {
    $selected = $case.Strong
    if ($case.Anchor -and $case.Digit -and
        (-not $selected -or $selected -notmatch '\d')) {
        $selected = $case.Digit
    }
    if ($selected -ne $case.Expected) {
        throw "Anchored digit-model selection policy produced '$selected' instead of '$($case.Expected)'."
    }
}

function Test-InstructionLikeModelLabel {
    param([string] $Value)

    if ($Value -notmatch '\d') {
        return $false
    }
    $words = @($Value -split '\s+' | Where-Object { $_ })
    $lowercaseWords = @($words | Where-Object { $_ -cmatch '^[a-z]' })
    return ($words.Count -gt 4 -or $lowercaseWords.Count -ge 2 -or
        $Value -match '[.!?]')
}

function Test-PlausibleModelName {
    param([string] $Value)

    return $Value -cmatch '[A-Za-z0-9]' -and $Value.Trim() -ine 'Rookie'
}

foreach ($case in @(
    @{ Value = 'Terminez au moins 10 courses pour débloquer ce drone'; Rejected = $true },
    @{ Value = 'Finish at least 10 races'; Rejected = $true },
    @{ Value = 'Completa almeno 10 gare'; Rejected = $true },
    @{ Value = 'Air 75 II Racing'; Rejected = $false },
    @{ Value = '5 inch Freestyle'; Rejected = $false },
    @{ Value = 'Freestyle'; Rejected = $false }
)) {
    if ((Test-InstructionLikeModelLabel $case.Value) -ne $case.Rejected) {
        throw "Instruction-label policy mismatch for '$($case.Value)'."
    }
}

foreach ($case in @(
    @{ Value = '*'; Accepted = $false },
    @{ Value = '-'; Accepted = $false },
    @{ Value = '+'; Accepted = $false },
    @{ Value = '•'; Accepted = $false },
    @{ Value = 'Rookie'; Accepted = $false },
    @{ Value = ' rookie '; Accepted = $false },
    @{ Value = '1'; Accepted = $true },
    @{ Value = 'Freestyle'; Accepted = $true },
    @{ Value = 'X-Class'; Accepted = $true },
    @{ Value = '5 inch Freestyle'; Accepted = $true },
    @{ Value = 'Air 65 II Champion'; Accepted = $true },
    @{ Value = '2.5" Kayou Mini'; Accepted = $true },
    @{ Value = 'Mobula8'; Accepted = $true }
)) {
    if ((Test-PlausibleModelName $case.Value) -ne $case.Accepted) {
        throw "Probe model-label plausibility produced the wrong result for '$($case.Value)'."
    }
}

Assert-Matches '(?s)local function get_text_block_value\(widget\).*?local readers\s*=\s*\{\s*function\(\) return widget:K2_Gate_Text\(\) end,\s*function\(\) return widget\.K2_Cache_Text end,\s*function\(\) return widget:GetText\(\) end,\s*function\(\) return widget\.Text end,\s*\}' `
    'The probe must prefer the UMG-resolved display text over the Blueprint designer fallback.'
Assert-Matches '(?s)local function is_widget_visible\(widget\).*?widget:IsVisible\(\).*?visible == true.*?end' `
    'The probe must explicitly reject hidden Current-settings fields.'
Assert-Matches '(?s)local function is_better_profile_match\(candidate, current\).*?candidate\.audited_card_root ~= current\.audited_card_root.*?candidate\.has_digit ~= current\.has_digit.*?candidate\.model_score ~= current\.model_score.*?candidate\.parent_depth < current\.parent_depth.*?end' `
    'The probe must rank complete bounded ancestor candidates deterministically.'
Assert-Matches '(?s)local function resolve_profile_from_anchor\(anchor\).*?for parent_depth = 0, MAX_ANCHOR_PARENT_DEPTH do.*?scan_widget_subtree\(root\).*?is_better_profile_match\(candidate, best\).*?end' `
    'The probe must inspect the complete bounded ancestor chain instead of returning the first Rookie fallback.'
Assert-Matches '(?s)local function capture_visible_card\(\).*?enumerate_current_widget_candidates\(\).*?inspect_anchor_text_blocks\(\).*?if not owner and is_valid_object\(matched_subtree_root\) then' `
    'A fresh bounded game-thread enumeration must preempt any same-capture subtree fallback.'

function Resolve-ProbeUmgTextForTest {
    param($GateText, $CachedText, $GetText, $RawText)

    $fallback = $null
    foreach ($candidate in @($GateText, $CachedText, $GetText, $RawText)) {
        if ($null -ne $candidate -and [string] $candidate) {
            if ([string] $candidate -ieq 'Rookie') {
                if ($null -eq $fallback) { $fallback = [string] $candidate }
            }
            else {
                return [string] $candidate
            }
        }
    }
    return $fallback
}
foreach ($resolvedTextCase in @(
    @{ Gate = 'Rookie'; Cache = 'Air 75 II Racing'; Get = 'Rookie'; Raw = 'Rookie'; Expected = 'Air 75 II Racing' },
    @{ Gate = 'Air 75 II Racing'; Cache = 'Rookie'; Get = 'Rookie'; Raw = 'Rookie'; Expected = 'Air 75 II Racing' },
    @{ Gate = $null; Cache = 'Air 65 II Champion'; Get = 'Rookie'; Raw = 'Rookie'; Expected = 'Air 65 II Champion' },
    @{ Gate = $null; Cache = $null; Get = '1'; Raw = 'Rookie'; Expected = '1' },
    @{ Gate = $null; Cache = $null; Get = $null; Raw = 'Rookie'; Expected = 'Rookie' }
)) {
    $resolvedText = Resolve-ProbeUmgTextForTest $resolvedTextCase.Gate $resolvedTextCase.Cache `
        $resolvedTextCase.Get $resolvedTextCase.Raw
    if ($resolvedText -ne $resolvedTextCase.Expected) {
        throw "Probe UMG text policy returned '$resolvedText' instead of '$($resolvedTextCase.Expected)'."
    }
}

function Test-BetterProbeProfileCandidate {
    param($Candidate, $Current)

    if ($null -eq $Current) { return $true }
    if ($Candidate.AuditedCardRoot -ne $Current.AuditedCardRoot) {
        return [bool] $Candidate.AuditedCardRoot
    }
    if ($Candidate.HasDigit -ne $Current.HasDigit) {
        return [bool] $Candidate.HasDigit
    }
    if ($Candidate.ModelScore -ne $Current.ModelScore) {
        return $Candidate.ModelScore -gt $Current.ModelScore
    }
    return $Candidate.ParentDepth -lt $Current.ParentDepth
}

function Resolve-ProbeHierarchyForTest {
    param([Parameter(Mandatory)] [object[]] $Ancestors)

    $best = $null
    foreach ($candidate in $Ancestors) {
        if (-not $candidate.Visible -or -not $candidate.Anchor -or
            -not $candidate.Image -or -not $candidate.Name) {
            continue
        }
        $resolved = [pscustomobject]@{
            Name = $candidate.Name
            AuditedCardRoot = $candidate.RootClass -eq 'HorizontalBox'
            HasDigit = $candidate.Name -match '\d'
            ModelScore = $candidate.ModelScore
            ParentDepth = $candidate.ParentDepth
        }
        if (Test-BetterProbeProfileCandidate $resolved $best) { $best = $resolved }
    }
    return $best
}

foreach ($hierarchyCase in @(
    @{ Actual = 'Air 75 II Racing'; ParentScore = 9 },
    @{ Actual = 'Air 65 II Champion'; ParentScore = 9 },
    @{ Actual = '1'; ParentScore = 3 }
)) {
    $winner = Resolve-ProbeHierarchyForTest @(
        [pscustomobject]@{ Name = 'Rookie'; RootClass = 'CanvasPanel'; Visible = $true; Anchor = $true; Image = $true; ModelScore = 10; ParentDepth = 0 },
        [pscustomobject]@{ Name = $hierarchyCase.Actual; RootClass = 'HorizontalBox'; Visible = $true; Anchor = $true; Image = $true; ModelScore = $hierarchyCase.ParentScore; ParentDepth = 1 }
    )
    if (-not $winner -or $winner.Name -ne $hierarchyCase.Actual) {
        throw "Probe hierarchy kept the persistent Rookie fallback instead of '$($hierarchyCase.Actual)'."
    }
}

$visibleWinner = Resolve-ProbeHierarchyForTest @(
    [pscustomobject]@{ Name = 'Air 75 II Racing'; RootClass = 'HorizontalBox'; Visible = $false; Anchor = $true; Image = $true; ModelScore = 9; ParentDepth = 0 },
    [pscustomobject]@{ Name = 'Air 65 II Champion'; RootClass = 'HorizontalBox'; Visible = $true; Anchor = $true; Image = $true; ModelScore = 9; ParentDepth = 1 }
)
if (-not $visibleWinner -or $visibleWinner.Name -ne 'Air 65 II Champion') {
    throw 'The probe allowed a hidden stale card to displace the visible Current-settings card.'
}

Write-Host 'PASS drone-profile probe module: bounded same-widget inspection, safe export and privacy guards are present.'
