[CmdletBinding()]
param()

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$projectRoot = [System.IO.Path]::GetFullPath((Split-Path -Parent $PSScriptRoot))
$modulePath = Join-Path $projectRoot 'mods\FPVChaseAndTagTelemetry\scripts\main.lua'
$content = [System.IO.File]::ReadAllText($modulePath)
$openModes = [regex]::Matches($content, 'io\.open\s*\([^,]+,\s*"([^"]+)"\s*\)')

if ($openModes.Count -eq 0) {
    throw 'No io.open mode was found in the telemetry module.'
}

foreach ($match in $openModes) {
    $mode = $match.Groups[1].Value
    if ($mode -notmatch '^[rwa]\+?b*$') {
        throw "Lua 5.4 rejects telemetry io.open mode '$mode'. Expected [rwa]%+?b*."
    }
}

if ($content -notmatch 'io\.open\s*\(output_path,\s*"r\+b"\s*\)') {
    throw 'Telemetry must first open the installer-owned IPC file without truncating it.'
}

if ($content -notmatch 'Mods/FPVChaseAndTagTelemetry/Scripts/uncrashed-v2\.bin') {
    throw 'Telemetry must use its installer-owned module-private runtime file.'
}

if ($content -notmatch 'local PROTOCOL_VERSION = 2' -or
    $content -notmatch 'local FRAME_SIZE = 512' -or
    $content -notmatch 'local FILE_SIZE = 1024' -or
    $content -notmatch 'HEADER_MAGIC = "FCT2"' -or
    $content -notmatch 'if session_epoch == 0 then session_epoch = 1 end' -or
    $content -notmatch 'if spawn_generation == 0 then spawn_generation = 1 end') {
    throw 'Telemetry must emit the bounded v2 double-slot IPC layout.'
}

if ($content -notmatch 'world:GetFullName\(\)' -or $content -match 'world:GetName\(\)') {
    throw 'Map identity must use the native UObject GetFullName helper, not a reflected GetName call.'
}

if ($content -notmatch 'FindAllOf\("PlayerController"\)' -or
    $content -notmatch 'IsLocalPlayerController\(\)' -or
    $content -notmatch 'controller:K2_GetPawn\(\)' -or
    $content -notmatch 'pawn:IsPlayerControlled\(\)' -or
    $content -notmatch 'object:GetAddress\(\)' -or
    $content -notmatch 'cached_pawn_address') {
    throw 'Telemetry must resolve the locally controlled pawn through the local PlayerController.'
}

if ($content -match 'current\s*==\s*cached_pawn' -or
    $content -match 'current\s*~=\s*cached_pawn') {
    throw 'Telemetry must compare native UObject addresses, not unstable UE4SS Lua wrappers.'
}

if ($content -match 'FindFirstOf\(DRONE_CLASS\)' -or
    $content -match 'cached_pawn\s*=\s*new_object') {
    throw 'Telemetry must never select an arbitrary or merely constructed multiplayer drone.'
}

function Get-LuaFunctionBody {
    param([Parameter(Mandatory)] [string] $Name)

    $escapedName = [regex]::Escape($Name)
    $definition = [regex]::Match($content, "(?ms)^local function $escapedName\([^\r\n]*\)\r?\n(?<body>.*?)^end[ \t]*\r?$")
    if (-not $definition.Success) {
        throw "The telemetry module has no local function named '$Name'."
    }
    return $definition.Groups['body'].Value
}

$localController = Get-LuaFunctionBody -Name 'is_local_controller'
$findDrone = Get-LuaFunctionBody -Name 'find_drone'
$cacheLocalDrone = Get-LuaFunctionBody -Name 'cache_local_drone'
$encodeFrame = Get-LuaFunctionBody -Name 'encode_frame'
$openFile = Get-LuaFunctionBody -Name 'ensure_output_file'
$writeFrame = Get-LuaFunctionBody -Name 'write_pending_frame'

if ($openModes.Count -ne 1 -or $openFile -match 'file:write\(' -or
    $openFile -notmatch '(?s)pcall\(function\(\).*?assert\(file:seek\("end"\) == FILE_SIZE\).*?if not ready then.*?file:close\(\).*?return false.*?output_file = file' -or
    $writeFrame -notmatch '(?s)local frame = pending_frame\s+pending_frame = nil\s+if not frame or not ensure_output_file\(\).*?frame\.sequence & 1.*?slot \* FRAME_SIZE.*?output_file:write\(frame.bytes\).*?output_file:flush\(\).*?if not ok then.*?output_file:close\(\).*?output_file = nil') {
    throw 'The producer must reuse an exact-size IPC file, discard stale pending data and close the handle on failure.'
}

if ($content -match '(?m)^\s*log\([^\r\n]*(?:%s|tostring|message|error|path,|output_path)' -or
    $content -match 'Register\w*Hook\(|os\.execute\(|io\.popen\(|[Ss]ocket[.:]\w|:K2_Set|:SetActor') {
    throw 'The producer must keep raw paths, runtime messages, active hooks, process control, network and actor writes out of the sampler.'
}

if ($content -notmatch 'local MAX_CONTROLLER_CANDIDATES = 64' -or
    $findDrone -notmatch '(?s)for _, controller in pairs.*?inspected = inspected \+ 1.*?if inspected > MAX_CONTROLLER_CANDIDATES then break end.*?is_local_controller\(controller\)' -or
    $cacheLocalDrone -notmatch '(?s)if last_pawn_address ~= pawn_address then.*?remote_drone_cache = \{\}.*?remote_tokens = \{\}.*?remote_token_entries = 0' -or
    $encodeFrame -notmatch '(?s)local map_bytes, map_length = fixed_map_id\(map_id\)\s+if map_length > 0 then flags = flags \| FLAG_MAP_KNOWN end' -or
    [regex]::Matches($encodeFrame, 'FLAG_MAP_KNOWN').Count -ne 1) {
    throw 'Bound controller traversal, clear stale observations on possession and flag only encodable maps.'
}

if ($localController -notmatch '(?s)if not is_valid_object\(controller\) then\s+return false\s+end.*?return controller:IsLocalPlayerController\(\).*?return local_ok and is_local == true' -or
    $findDrone -notmatch '(?s)^\s*if is_local_controller\(cached_controller\) then\s+local current, current_address = get_controlled_drone\(cached_controller\)\s+if current ~= nil then.*?return cache_local_drone\(cached_controller, current, current_address\)\s+end') {
    throw 'A previously verified local controller must be revalidated and its possession checked before another global search.'
}

$idleRetry = [regex]::Match($content, '(?m)^local PAWNLESS_CONTROLLER_RECHECK_TICKS = (?<ticks>\d+)[ \t]*\r?$')
$normalRetry = [regex]::Match($content, '(?m)^local FIND_RETRY_INTERVAL_TICKS = (?<ticks>\d+)[ \t]*\r?$')
if (-not $idleRetry.Success -or -not $normalRetry.Success -or
    [int] $idleRetry.Groups['ticks'].Value -le [int] $normalRetry.Groups['ticks'].Value -or
    [int] $idleRetry.Groups['ticks'].Value -gt 90 -or
    $findDrone -notmatch '(?s)if find_retry_ticks > 0 then\s+find_retry_ticks = find_retry_ticks - 1\s+return nil\s+end\s+local controllers = FindAllOf' -or
    $findDrone -notmatch '(?s)if is_local_controller\(controller\) then\s+cached_controller = cached_controller or controller\s+local candidate, candidate_address = get_controlled_drone\(controller\)\s+if candidate ~= nil then.*?return cache_local_drone\(controller, candidate, candidate_address\)' -or
    $findDrone -notmatch 'find_retry_ticks = cached_controller and PAWNLESS_CONTROLLER_RECHECK_TICKS or FIND_RETRY_INTERVAL_TICKS') {
    throw 'A pawnless local controller must remain cached, with a bounded, slower rediscovery that can acquire a replacement controller with a valid drone.'
}

if ($findDrone -notmatch '(?s)elseif cached_controller ~= nil then\s+cached_controller = nil\s+find_retry_ticks = 0\s+end.*?cached_pawn_address = nil.*?last_pawn_address = nil.*?if find_retry_ticks > 0 then' -or
    $cacheLocalDrone -notmatch '(?s)cached_controller = controller.*?cached_pawn_address = pawn_address.*?if last_pawn_address ~= pawn_address then\s+last_pawn_address = pawn_address\s+spawn_generation = \(spawn_generation \+ 1\) & 0xFFFFFFFF\s+if spawn_generation == 0 then spawn_generation = 1 end') {
    throw 'Loss must invalidate the prior Pawn address, and reacquisition must start a new nonzero spawn generation even if a native address is reused.'
}

if ($encodeFrame -notmatch '(?s)if cached_pawn_address then\s+remote_refresh_ticks = remote_refresh_ticks \+ 1\s+if remote_refresh_ticks >= REMOTE_REFRESH_INTERVAL_TICKS then\s+remote_refresh_ticks = 0\s+refresh_remote_drone_cache\(cached_pawn_address\)\s+end\s+remote_records = sample_remote_drones\(\)\s+else.*?remote_drone_cache = \{\}\s+remote_refresh_ticks = REMOTE_REFRESH_INTERVAL_TICKS\s+end') {
    throw 'A pawnless frame must clear remote observations and make the first reacquired local Pawn trigger a remote refresh.'
}

if ($content -notmatch 'actor:K2_GetActorRotation\(\)' -or
    $content -notmatch 'FLAG_ORIENTATION_VALID' -or
    $content -notmatch 'normalize_angle\(rotation\.Pitch\)' -or
    $content -notmatch 'normalize_angle\(rotation\.Yaw\)' -or
    $content -notmatch 'normalize_angle\(rotation\.Roll\)') {
    throw 'Telemetry v2 must read and normalize local pitch, yaw and roll on the game thread.'
}

if ($content -match 'TextBlock|K2_Gate_Text|K2_Cache_Text|GetChildAt\(|update_drone_profile|NotifyOnNewObject\(|RegisterLoadMap(?:Pre|Post)Hook|map_load_in_progress') {
    throw 'The flight producer must leave selected-drone discovery to the companion and must not scan or hook Unreal widgets.'
}

if ($content -notmatch 'map_length,\s+0, -- Selected-drone ID length[^\r\n]*\s+0, -- Selected-drone display name length[^\r\n]*\s+#remote_records,\s+0,\s+0, -- Selected-drone generation[^\r\n]*\s+map_bytes,\s+"",\s+""\)') {
    throw 'A flight frame must retain the neutral legacy profile fields in the unchanged IPC v2 layout.'
}

if ($content -notmatch '(?s)local function reflected_name_to_string\(value\).*?pcall\(function\(\).*?value:ToString\(\).*?ok and type\(result\) == "string".*?return result.*?return nil.*?end') {
    throw 'Local Pawn class detection must contain reflected FName conversion failures.'
}

if ($content -notmatch 'MAX_REMOTE_DRONES = 7' -or
    $content -notmatch 'MAX_REMOTE_SCAN_CANDIDATES = 64' -or
    $content -notmatch 'refresh_remote_drone_cache\(cached_pawn_address\)' -or
    $content -notmatch 'if cached_pawn_address then' -or
    $content -notmatch 'address ~= local_address' -or
    $content -notmatch 'REMOTE_FLAG_PLAYER_CONTROLLED') {
    throw 'Remote-drone observation must exclude the local pawn and remain strictly bounded.'
}

if ($content -notmatch 'local function sha256_hex\(data\)' -or
    $content -notmatch 'digest:sub\(1, 24\)' -or
    $content -match 'local suffix = string\.format\("~%08x", crc32\(value\)\)') {
    throw 'Long map identities must use a bounded SHA-256 suffix, never CRC32.'
}

if ($content -notmatch 'MAX_RAW_MAP_BYTES = 4096' -or
    $content -notmatch '#value > MAX_RAW_MAP_BYTES') {
    throw 'Raw map identity hashing must have a strict input-size bound.'
}

Write-Output 'PASS telemetry module checks for bounded IPC, redaction, map validity, neutral profiles, rotation, pawnless rediscovery, spawn generation and remote observations.'
