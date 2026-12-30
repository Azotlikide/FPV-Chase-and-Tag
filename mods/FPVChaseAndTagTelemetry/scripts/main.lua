-- FPV Chase & Tag - local read-only telemetry for Uncrashed.
--
-- Runs UObject access on the game thread and performs file I/O on an async loop.
-- The module never controls the drone, changes game state, or opens a network socket.

local PROTOCOL_VERSION = 2
local FRAME_SIZE = 512
local FILE_SIZE = 1024
local PREFIX_SIZE = 500
local MAX_MAP_BYTES = 32
local MAX_RAW_MAP_BYTES = 4096
local MAX_REMOTE_DRONES = 7
local REMOTE_RECORD_SIZE = 32
local MAX_REMOTE_SCAN_CANDIDATES = 64
local MAX_CONTROLLER_CANDIDATES = 64
local MAX_REMOTE_TOKEN_ENTRIES = 64
local REMOTE_REFRESH_INTERVAL_TICKS = 15
local SAMPLE_INTERVAL_MS = 33
local OPEN_RETRY_INTERVAL_TICKS = 30
local FIND_RETRY_INTERVAL_TICKS = 15
local PAWNLESS_CONTROLLER_RECHECK_TICKS = 90

local FLAG_POSITION_VALID = 0x00000001
local FLAG_VELOCITY_VALID = 0x00000002
local FLAG_MAP_KNOWN = 0x00000004
local FLAG_IN_FLIGHT_WORLD = 0x00000008
local FLAG_ORIENTATION_VALID = 0x00000010
local FLAG_REMOTE_DRONES_OBSERVED = 0x00000040

local REMOTE_FLAG_POSITION_VALID = 0x00000001
local REMOTE_FLAG_ORIENTATION_VALID = 0x00000002
local REMOTE_FLAG_PLAYER_CONTROLLED = 0x00000004

local HEADER_MAGIC = "FCT2"
local FOOTER_MAGIC = "END2"
local DRONE_CLASS = "BP_FPVDrone_Pawn_C"
local RELATIVE_OUTPUT_PATH = "Mods/FPVChaseAndTagTelemetry/Scripts/uncrashed-v2.bin"
local output_paths = { RELATIVE_OUTPUT_PATH }
local script_source = debug.getinfo(1, "S").source
if type(script_source) == "string" and script_source:sub(1, 1) == "@" then
    local script_path = script_source:sub(2):gsub("\\", "/")
    local script_directory = script_path:match("^(.*)/[^/]+$")
    if script_directory then
        table.insert(output_paths, script_directory .. "/uncrashed-v2.bin")
    end
end

local output_path_index = 1
local output_path = output_paths[output_path_index]

local sequence = 0
-- os.clock() is used only to perturb this per-process discontinuity token. It
-- is never published or compared as a duration or as an inter-machine clock.
local session_epoch = ((os.time() & 0xFFFFFFFF) ~ (math.floor(os.clock() * 1000000) & 0xFFFFFFFF)) & 0xFFFFFFFF
if session_epoch == 0 then session_epoch = 1 end
local spawn_generation = 0
local cached_pawn = nil
local cached_pawn_address = nil
local last_pawn_address = nil
local cached_controller = nil
local pending_frame = nil
local sample_scheduled = false
local output_file = nil
local open_retry_ticks = 0
local open_failures = 0
local find_retry_ticks = 0
local remote_refresh_ticks = 0
local remote_drone_cache = {}
local remote_tokens = {}
local remote_token_entries = 0
local next_remote_token = 1
local remote_refresh_generation = 0

local function log(message, ...)
    print("[FPVChaseAndTagTelemetry] " .. string.format(message, ...) .. "\n")
end

local function is_valid_object(object)
    if object == nil then
        return false
    end

    local ok, valid = pcall(function()
        return object:IsValid()
    end)
    return ok and valid == true
end

local function crc32(data)
    local crc = 0xFFFFFFFF
    for index = 1, #data do
        crc = crc ~ string.byte(data, index)
        for _ = 1, 8 do
            local mask = -(crc & 1)
            crc = ((crc >> 1) ~ (0xEDB88320 & mask)) & 0xFFFFFFFF
        end
    end
    return (~crc) & 0xFFFFFFFF
end

-- Pure Lua 5.4 SHA-256 used only to derive a bounded map identity. CRC32
-- remains appropriate for torn-frame detection below, but is not sufficiently
-- collision-resistant for identifying two distinct long map paths.
local SHA256_K = {
    0x428a2f98, 0x71374491, 0xb5c0fbcf, 0xe9b5dba5,
    0x3956c25b, 0x59f111f1, 0x923f82a4, 0xab1c5ed5,
    0xd807aa98, 0x12835b01, 0x243185be, 0x550c7dc3,
    0x72be5d74, 0x80deb1fe, 0x9bdc06a7, 0xc19bf174,
    0xe49b69c1, 0xefbe4786, 0x0fc19dc6, 0x240ca1cc,
    0x2de92c6f, 0x4a7484aa, 0x5cb0a9dc, 0x76f988da,
    0x983e5152, 0xa831c66d, 0xb00327c8, 0xbf597fc7,
    0xc6e00bf3, 0xd5a79147, 0x06ca6351, 0x14292967,
    0x27b70a85, 0x2e1b2138, 0x4d2c6dfc, 0x53380d13,
    0x650a7354, 0x766a0abb, 0x81c2c92e, 0x92722c85,
    0xa2bfe8a1, 0xa81a664b, 0xc24b8b70, 0xc76c51a3,
    0xd192e819, 0xd6990624, 0xf40e3585, 0x106aa070,
    0x19a4c116, 0x1e376c08, 0x2748774c, 0x34b0bcb5,
    0x391c0cb3, 0x4ed8aa4a, 0x5b9cca4f, 0x682e6ff3,
    0x748f82ee, 0x78a5636f, 0x84c87814, 0x8cc70208,
    0x90befffa, 0xa4506ceb, 0xbef9a3f7, 0xc67178f2,
}

local function rotate_right32(value, bits)
    return ((value >> bits) | (value << (32 - bits))) & 0xFFFFFFFF
end

local function sha256_hex(data)
    if type(data) ~= "string" or #data > MAX_RAW_MAP_BYTES then
        return nil
    end

    local bit_length = #data * 8
    local padding_length = (56 - ((#data + 1) % 64)) % 64
    local message = data .. "\128" .. string.rep("\0", padding_length) .. string.pack(">I8", bit_length)
    local hash = {
        0x6a09e667, 0xbb67ae85, 0x3c6ef372, 0xa54ff53a,
        0x510e527f, 0x9b05688c, 0x1f83d9ab, 0x5be0cd19,
    }

    for block = 1, #message, 64 do
        local words = {}
        for index = 1, 16 do
            words[index] = string.unpack(">I4", message, block + (index - 1) * 4)
        end
        for index = 17, 64 do
            local previous15 = words[index - 15]
            local previous2 = words[index - 2]
            local sigma0 = rotate_right32(previous15, 7) ~
                rotate_right32(previous15, 18) ~ (previous15 >> 3)
            local sigma1 = rotate_right32(previous2, 17) ~
                rotate_right32(previous2, 19) ~ (previous2 >> 10)
            words[index] = (words[index - 16] + sigma0 + words[index - 7] + sigma1) & 0xFFFFFFFF
        end

        local a, b, c, d, e, f, g, h = table.unpack(hash)
        for index = 1, 64 do
            local big_sigma1 = rotate_right32(e, 6) ~ rotate_right32(e, 11) ~ rotate_right32(e, 25)
            local choose = ((e & f) ~ ((~e) & g)) & 0xFFFFFFFF
            local temporary1 = (h + big_sigma1 + choose + SHA256_K[index] + words[index]) & 0xFFFFFFFF
            local big_sigma0 = rotate_right32(a, 2) ~ rotate_right32(a, 13) ~ rotate_right32(a, 22)
            local majority = ((a & b) ~ (a & c) ~ (b & c)) & 0xFFFFFFFF
            local temporary2 = (big_sigma0 + majority) & 0xFFFFFFFF
            h, g, f, e, d, c, b, a =
                g, f, e, (d + temporary1) & 0xFFFFFFFF,
                c, b, a, (temporary1 + temporary2) & 0xFFFFFFFF
        end

        hash[1] = (hash[1] + a) & 0xFFFFFFFF
        hash[2] = (hash[2] + b) & 0xFFFFFFFF
        hash[3] = (hash[3] + c) & 0xFFFFFFFF
        hash[4] = (hash[4] + d) & 0xFFFFFFFF
        hash[5] = (hash[5] + e) & 0xFFFFFFFF
        hash[6] = (hash[6] + f) & 0xFFFFFFFF
        hash[7] = (hash[7] + g) & 0xFFFFFFFF
        hash[8] = (hash[8] + h) & 0xFFFFFFFF
    end

    return string.format(
        "%08x%08x%08x%08x%08x%08x%08x%08x",
        table.unpack(hash))
end

local function fixed_map_id(value)
    if type(value) ~= "string" then
        return "", 0
    end

    if #value > MAX_RAW_MAP_BYTES then
        return "", 0
    end
    value = value:gsub("[%c]", "")
    if #value > MAX_MAP_BYTES then
        -- Keep a readable UTF-8 prefix, but make the complete normalized path
        -- influence the identifier. Two long maps with the same first 32 bytes
        -- must not silently become the same map identity.
        local digest = sha256_hex(value)
        if not digest then
            return "", 0
        end
        local suffix = "~" .. digest:sub(1, 24)
        local prefix_limit = MAX_MAP_BYTES - #suffix
        local first_byte = prefix_limit
        while first_byte > 0 do
            local byte = string.byte(value, first_byte)
            if byte < 0x80 or byte >= 0xC0 then
                break
            end
            first_byte = first_byte - 1
        end

        local prefix = ""
        if first_byte > 0 then
            local lead = string.byte(value, first_byte)
            local width = lead < 0x80 and 1 or (lead < 0xE0 and 2 or (lead < 0xF0 and 3 or 4))
            local last_byte = first_byte + width - 1 <= prefix_limit and prefix_limit or first_byte - 1
            prefix = value:sub(1, last_byte)
        end
        value = prefix .. suffix
    end
    return value .. string.rep("\0", MAX_MAP_BYTES - #value), #value
end

local function reflected_name_to_string(value)
    if type(value) == "string" then
        return value
    end
    if value ~= nil then
        local ok, result = pcall(function()
            if value.ToString then
                return value:ToString()
            end
            return nil
        end)
        if ok and type(result) == "string" then
            return result
        end
    end
    return nil
end

local function is_drone_pawn(pawn)
    if not is_valid_object(pawn) then
        return false
    end

    local ok, result = pcall(function()
        local class_name = reflected_name_to_string(pawn:GetClass():GetFName())
        return class_name:find(DRONE_CLASS, 1, true) ~= nil
    end)
    return ok and result == true
end

local function get_object_address(object)
    if not is_valid_object(object) then
        return nil
    end

    local ok, address = pcall(function()
        return object:GetAddress()
    end)
    if not ok or type(address) ~= "number" or address == 0 then
        return nil
    end
    return address
end

local function normalize_angle(value)
    if type(value) ~= "number" or value ~= value or math.abs(value) > 1000000000 then
        return nil
    end
    local normalized = ((value + 180.0) % 360.0) - 180.0
    if normalized == -0.0 then normalized = 0.0 end
    return normalized
end

local function get_actor_rotation(actor)
    if not is_valid_object(actor) then return nil end
    local ok, rotation = pcall(function() return actor:K2_GetActorRotation() end)
    if not ok or not rotation then return nil end
    local pitch = normalize_angle(rotation.Pitch)
    local yaw = normalize_angle(rotation.Yaw)
    local roll = normalize_angle(rotation.Roll)
    if pitch == nil or yaw == nil or roll == nil then return nil end
    return { pitch = pitch, yaw = yaw, roll = roll }
end

local function get_actor_position(actor)
    if not is_valid_object(actor) then return nil end
    local ok, position = pcall(function() return actor:K2_GetActorLocation() end)
    if not ok or not position then return nil end
    local x, y, z = position.X, position.Y, position.Z
    if type(x) ~= "number" or type(y) ~= "number" or type(z) ~= "number" or
        x ~= x or y ~= y or z ~= z or
        math.abs(x) > 10000000 or math.abs(y) > 10000000 or math.abs(z) > 10000000 then
        return nil
    end
    return { x = x, y = y, z = z }
end

local function get_or_create_remote_token(address)
    local existing = remote_tokens[address]
    if existing then
        existing.last_seen = remote_refresh_generation
        return existing.token
    end
    if remote_token_entries >= MAX_REMOTE_TOKEN_ENTRIES then return nil end
    local token = next_remote_token
    next_remote_token = (next_remote_token + 1) & 0xFFFFFFFF
    if next_remote_token == 0 then next_remote_token = 1 end
    remote_tokens[address] = { token = token, last_seen = remote_refresh_generation }
    remote_token_entries = remote_token_entries + 1
    return token
end

local function refresh_remote_drone_cache(local_address)
    remote_refresh_generation = (remote_refresh_generation + 1) & 0xFFFFFFFF
    remote_drone_cache = {}
    local seen_addresses = {}
    local candidates = FindAllOf(DRONE_CLASS) or {}
    local inspected = 0
    for _, candidate in pairs(candidates) do
        inspected = inspected + 1
        if inspected > MAX_REMOTE_SCAN_CANDIDATES or #remote_drone_cache >= MAX_REMOTE_DRONES then break end
        local address = get_object_address(candidate)
        if address and address ~= local_address and not seen_addresses[address] and is_drone_pawn(candidate) then
            local controlled_ok, player_controlled = pcall(function() return candidate:IsPlayerControlled() end)
            if controlled_ok and player_controlled == true then
                local token = get_or_create_remote_token(address)
                if token then
                    seen_addresses[address] = true
                    remote_drone_cache[#remote_drone_cache + 1] = {
                        object = candidate,
                        address = address,
                        token = token,
                    }
                end
            end
        end
    end
    table.sort(remote_drone_cache, function(left, right) return left.token < right.token end)
    for address, value in pairs(remote_tokens) do
        if value.last_seen ~= remote_refresh_generation then
            remote_tokens[address] = nil
            remote_token_entries = remote_token_entries - 1
        end
    end
end

local function sample_remote_drones()
    local records = {}
    for _, cached in ipairs(remote_drone_cache) do
        if #records >= MAX_REMOTE_DRONES then break end
        if is_valid_object(cached.object) and get_object_address(cached.object) == cached.address then
            local flags = REMOTE_FLAG_PLAYER_CONTROLLED
            local position = get_actor_position(cached.object)
            local rotation = get_actor_rotation(cached.object)
            if position then flags = flags | REMOTE_FLAG_POSITION_VALID end
            if rotation then flags = flags | REMOTE_FLAG_ORIENTATION_VALID end
            records[#records + 1] = {
                token = cached.token,
                flags = flags,
                x = position and position.x or 0.0,
                y = position and position.y or 0.0,
                z = position and position.z or 0.0,
                pitch = rotation and rotation.pitch or 0.0,
                yaw = rotation and rotation.yaw or 0.0,
                roll = rotation and rotation.roll or 0.0,
            }
        end
    end
    return records
end

local function is_local_controller(controller)
    if not is_valid_object(controller) then
        return false
    end

    -- A multiplayer process can contain replicated pawns for every player.
    -- Only the locally controlled PlayerController is an authoritative source
    -- for this PC's telemetry. Failing closed here is safer than publishing a
    -- remote pawn as if it were local.
    local local_ok, is_local = pcall(function()
        return controller:IsLocalPlayerController()
    end)
    return local_ok and is_local == true
end

local function get_controlled_drone(controller)
    local pawn_ok, pawn = pcall(function()
        return controller:K2_GetPawn()
    end)
    if not pawn_ok or not is_drone_pawn(pawn) then
        return nil
    end

    local controlled_ok, is_controlled = pcall(function()
        return pawn:IsPlayerControlled()
    end)
    if not controlled_ok or is_controlled ~= true then
        return nil
    end
    local pawn_address = get_object_address(pawn)
    if pawn_address == nil then
        return nil
    end
    return pawn, pawn_address
end

local function cache_local_drone(controller, pawn, pawn_address)
    cached_controller = controller
    cached_pawn = pawn
    cached_pawn_address = pawn_address

    -- UE4SS may create a fresh Lua wrapper every time K2_GetPawn is called,
    -- so userdata equality is not a stable UObject identity. The native
    -- address remains stable for the lifetime of the possessed Pawn.
    if last_pawn_address ~= pawn_address then
        last_pawn_address = pawn_address
        spawn_generation = (spawn_generation + 1) & 0xFFFFFFFF
        if spawn_generation == 0 then spawn_generation = 1 end
        -- A newly possessed Pawn may still be present in the last remote scan.
        remote_drone_cache = {}
        remote_tokens = {}
        remote_token_entries = 0
        log("acquired locally controlled drone; spawn_generation=%u", spawn_generation)
    end
    return cached_pawn
end

local function get_map_id(pawn)
    local ok, result = pcall(function()
        local world = pawn:GetWorld()
        if not is_valid_object(world) then
            return nil
        end

        -- GetFullName is a native UE4SS UObject helper. Calling the reflected
        -- GetName UFunction is not portable across cooked UE4 builds.
        local full_name = world:GetFullName()
        if type(full_name) ~= "string" then
            return nil
        end

        -- Typical value: "World /Game/Maps/Track.Track". Keep the package
        -- path (without the duplicated object suffix) as the stable map id.
        local package = full_name:match("%s(/[^%s]+)") or full_name
        return package:match("^([^%.]+)") or package
    end)

    if ok and type(result) == "string" and #result > 0 then
        return result
    end
    return nil
end

local function find_drone()
    if is_local_controller(cached_controller) then
        local current, current_address = get_controlled_drone(cached_controller)
        if current ~= nil then
            find_retry_ticks = PAWNLESS_CONTROLLER_RECHECK_TICKS
            return cache_local_drone(cached_controller, current, current_address)
        end
    elseif cached_controller ~= nil then
        cached_controller = nil
        find_retry_ticks = 0
    end
    cached_pawn = nil
    cached_pawn_address = nil
    -- A later Pawn may legally reuse the same native address. Clearing the
    -- remembered identity on every observed loss makes lost -> found an
    -- explicit trajectory generation boundary even in that case.
    last_pawn_address = nil

    if find_retry_ticks > 0 then
        find_retry_ticks = find_retry_ticks - 1
        return nil
    end
    local controllers = FindAllOf("PlayerController") or FindAllOf("Controller")
    local inspected = 0
    for _, controller in pairs(controllers or {}) do
        inspected = inspected + 1
        if inspected > MAX_CONTROLLER_CANDIDATES then break end
        if is_local_controller(controller) then
            cached_controller = cached_controller or controller
            local candidate, candidate_address = get_controlled_drone(controller)
            if candidate ~= nil then
                find_retry_ticks = PAWNLESS_CONTROLLER_RECHECK_TICKS
                return cache_local_drone(controller, candidate, candidate_address)
            end
        end
    end
    -- A local controller can persist in menus without a possessed drone.
    -- Recheck its pawn directly, with occasional rediscovery for world changes.
    find_retry_ticks = cached_controller and PAWNLESS_CONTROLLER_RECHECK_TICKS or FIND_RETRY_INTERVAL_TICKS
    return nil
end

local function encode_frame()
    sequence = (sequence + 1) & 0xFFFFFFFF
    local flags = 0
    local x, y, z = 0.0, 0.0, 0.0
    local vx, vy, vz = 0.0, 0.0, 0.0
    local pitch, yaw, roll = 0.0, 0.0, 0.0
    local map_id = nil

    local pawn = find_drone()
    if is_valid_object(pawn) then
        local position = get_actor_position(pawn)
        if position then
            x, y, z = position.x, position.y, position.z
            flags = flags | FLAG_POSITION_VALID | FLAG_IN_FLIGHT_WORLD
        end
        local rotation = get_actor_rotation(pawn)
        if rotation then
            pitch, yaw, roll = rotation.pitch, rotation.yaw, rotation.roll
            flags = flags | FLAG_ORIENTATION_VALID
        end

        map_id = get_map_id(pawn)
    end

    local remote_records = {}
    if cached_pawn_address then
        remote_refresh_ticks = remote_refresh_ticks + 1
        if remote_refresh_ticks >= REMOTE_REFRESH_INTERVAL_TICKS then
            remote_refresh_ticks = 0
            refresh_remote_drone_cache(cached_pawn_address)
        end
        remote_records = sample_remote_drones()
    else
        -- Do not publish an arbitrary player-controlled Pawn as "remote" until
        -- local ownership has been established and can be excluded exactly.
        remote_drone_cache = {}
        remote_refresh_ticks = REMOTE_REFRESH_INTERVAL_TICKS
    end
    if #remote_records > 0 then flags = flags | FLAG_REMOTE_DRONES_OBSERVED end

    -- Velocity is deliberately not inferred in the game module. The receiver may
    -- derive it from validated positions after continuity boundaries are applied.
    flags = flags & (~FLAG_VELOCITY_VALID)
    local map_bytes, map_length = fixed_map_id(map_id)
    if map_length > 0 then flags = flags | FLAG_MAP_KNOWN end
    -- The field is diagnostic-only. Lua os.clock() measures process CPU time,
    -- not a stable wall or monotonic game timeline, so do not publish it as if
    -- it could be mapped or compared by a receiver.
    local timestamp_us = 0
    local prefix = string.pack(
        "<c4I2I2I4I4I4I4I8fffffffffI2I2I2I1I1I4c32c48c64",
        HEADER_MAGIC,
        PROTOCOL_VERSION,
        FRAME_SIZE,
        sequence,
        flags,
        session_epoch,
        spawn_generation,
        timestamp_us,
        x, y, z,
        vx, vy, vz,
        pitch, yaw, roll,
        map_length,
        0, -- Selected-drone ID length. The companion reads saved profiles.
        0, -- Selected-drone display name length.
        #remote_records,
        0,
        0, -- Selected-drone generation.
        map_bytes,
        "",
        "")

    local actor_bytes = {}
    for index = 1, MAX_REMOTE_DRONES do
        local record = remote_records[index]
        if record then
            actor_bytes[index] = string.pack(
                "<I4I4ffffff",
                record.token,
                record.flags,
                record.x, record.y, record.z,
                record.pitch, record.yaw, record.roll)
        else
            actor_bytes[index] = string.rep("\0", REMOTE_RECORD_SIZE)
        end
    end
    prefix = prefix .. table.concat(actor_bytes) .. string.rep("\0", 52)

    if #prefix ~= PREFIX_SIZE then
        error(string.format("internal protocol size mismatch: %d", #prefix))
    end

    local frame = prefix .. string.pack("<I4I4c4", crc32(prefix), sequence, FOOTER_MAGIC)
    if #frame ~= FRAME_SIZE then
        error(string.format("internal frame size mismatch: %d", #frame))
    end
    return { bytes = frame, sequence = sequence }
end

local function ensure_output_file()
    if output_file then
        return true
    end
    if not output_path then
        return false
    end

    open_retry_ticks = open_retry_ticks + 1
    if open_retry_ticks < OPEN_RETRY_INTERVAL_TICKS then
        return false
    end
    open_retry_ticks = 0

    -- Only the installer can create or initialize the two slots.
    local file = io.open(output_path, "r+b")
    if not file then
        log("waiting for telemetry file")
        open_failures = open_failures + 1
        if open_failures >= 2 and output_path_index < #output_paths then
            output_path_index = output_path_index + 1
            output_path = output_paths[output_path_index]
            open_failures = 0
            log("trying module-local absolute telemetry path")
        end
        return false
    end

    local ready = pcall(function()
        file:setvbuf("no")
        assert(file:seek("end") == FILE_SIZE)
        assert(file:seek("set", 0))
    end)
    if not ready then
        pcall(function() file:close() end)
        log("IPC size or seek check failed")
        return false
    end
    output_file = file
    open_failures = 0
    log("IPC opened; protocol=%d file_size=%d", PROTOCOL_VERSION, FILE_SIZE)
    return true
end

local function write_pending_frame()
    local frame = pending_frame
    pending_frame = nil
    if not frame or not ensure_output_file() then
        return
    end

    local slot = frame.sequence & 1
    local ok = pcall(function()
        assert(output_file:seek("set", slot * FRAME_SIZE))
        assert(output_file:write(frame.bytes))
        assert(output_file:flush())
    end)

    if not ok then
        log("IPC write failed")
        pcall(function() output_file:close() end)
        output_file = nil
    end
end

LoopAsync(SAMPLE_INTERVAL_MS, function()
    write_pending_frame()
    if not sample_scheduled then
        sample_scheduled = true
        ExecuteInGameThread(function()
            local ok, frame_or_error = pcall(encode_frame)
            if ok then
                pending_frame = frame_or_error
            else
                log("sample failed")
            end
            sample_scheduled = false
        end)
    end
    return false
end)

log("loaded read-only module; awaiting game-thread samples")
