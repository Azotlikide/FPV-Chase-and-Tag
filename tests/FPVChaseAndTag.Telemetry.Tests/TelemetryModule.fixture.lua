-- SIMULATION / DEMO. Run with Lua 5.4 from the repository root.
-- Only this test harness reads the source file. The producer gets an
-- in-memory IPC handle, deterministic clocks and synthetic Unreal objects.
assert(_VERSION == "Lua 5.4")
print("SIMULATION / DEMO. Local Lua callbacks and in-memory IPC only.")
local tick, inGameThread
local attempts, closes, writes, inspected = 0, 0, 0, 0
local failure, last, flags, spawn, count
local map = "/Game/Flight"
local logs = {}
local function valid() return true end
local world = {
    IsValid = valid,
    GetFullName = function() return "World " .. map .. ".Flight" end,
}
local function drone(address)
    return {
        IsValid = valid,
        GetClass = function() return { GetFName = function() return "BP_FPVDrone_Pawn_C" end } end,
        IsPlayerControlled = valid,
        GetAddress = function() return address end,
        GetWorld = function() return world end,
        K2_GetActorLocation = function() return { X = address, Y = -250, Z = 1000 } end,
        K2_GetActorRotation = function() return { Pitch = -10, Yaw = 270, Roll = 360 } end,
    }
end

local first, second = drone(100), drone(200)
local current
local controller = {
    IsValid = function() return failure ~= "sample" end,
    IsLocalPlayerController = valid,
    K2_GetPawn = function() return current end,
}
local function findAll(name)
    assert(inGameThread)
    if failure == "sample" then error("PRIVATE-SAMPLE") end
    if name == "PlayerController" then
        if inspected ~= 0 then return { controller } end
        local controllers = {}
        for i = 1, 64 do
            controllers[i] = {
                IsValid = valid,
                IsLocalPlayerController = function() inspected = inspected + 1 return false end,
            }
        end
        controllers[65] = { IsValid = function() inspected = inspected + 1 return false end }
        return controllers
    end
    assert(name == "BP_FPVDrone_Pawn_C")
    return { first, first, second, second }
end

local function openIpc(path, mode)
    assert(not inGameThread and mode == "r+b")
    assert(path:match("/[Ss]cripts/uncrashed%-v2%.bin$"))
    attempts = attempts + 1
    if attempts == 1 then return nil, "PRIVATE-OPEN" end
    local size = attempts == 2 and 1025 or 1024
    local offset
    return {
        setvbuf = valid,
        seek = function(_, origin, position)
            if origin == "end" then return size end
            assert(origin == "set")
            offset = position
            return offset
        end,
        write = function(_, bytes)
            if failure == "write" then return nil, "PRIVATE-WRITE" end
            local sequence = string.unpack("<I4", bytes, 9)
            assert(size == 1024 and #bytes == 512 and offset == (sequence & 1) * 512)
            assert(bytes:sub(1, 4) == "FCT2" and bytes:sub(-4) == "END2")
            assert(string.unpack("<I4", bytes, 505) == sequence)
            assert(bytes:sub(71, 74) == string.rep("\0", 4) and bytes:sub(77, 80) == string.rep("\0", 4))
            last = bytes
            flags, _, spawn = string.unpack("<I4I4I4", bytes, 13)
            count = bytes:byte(75)
            writes = writes + 1
            return true
        end,
        flush = valid,
        close = function() closes = closes + 1 end,
    }
end

local environment = {
    assert = assert, error = error, ipairs = ipairs, math = math, pairs = pairs,
    pcall = pcall, string = string, table = table, tostring = tostring, type = type,
    debug = { getinfo = function() return { source = "@fixture/scripts/main.lua" } end },
    os = { time = function() return 42 end, clock = function() return 0 end },
    io = { open = openIpc },
    print = function(text) logs[#logs + 1] = text end,
    FindAllOf = findAll,
    LoopAsync = function(interval, callback)
        assert(interval == 33 and not tick)
        tick = callback
    end,
    ExecuteInGameThread = function(callback)
        inGameThread = true
        callback()
        inGameThread = false
    end,
}
assert(loadfile("mods/FPVChaseAndTagTelemetry/scripts/main.lua", "t", environment))()

local function advance(ticks)
    for _ = 1, ticks do assert(tick() == false) end
end
local function snapshot(label)
    -- These synthetic bytes also serve as input to the managed reader.
    local hex = last:gsub(".", function(c) return string.format("%02X", c:byte()) end)
    print("FIXTURE " .. label .. " " .. hex)
end

advance(30)
assert(attempts == 0 and inspected == 64)
advance(31)
assert(attempts == 2 and closes == 1 and writes == 0)
advance(30)
assert(attempts == 3 and writes == 1 and flags == 0 and spawn == 0 and count == 0)
snapshot("idle")
current = first
advance(2)
assert(flags == 0x5d and spawn == 1 and count == 1)
assert(string.unpack("<f", last, 33) == 100 and string.unpack("<f", last, 233) == 200)
assert(string.unpack("<f", last, 61) == -90)
snapshot("flight")
current = second
advance(2)
assert(spawn == 2 and count == 0 and string.unpack("<f", last, 33) == 200)
snapshot("changed")
map = "/Game/" .. string.rep("X", 40)
advance(2)
assert(string.unpack("<I2", last, 69) == 32)
snapshot("long")
map = "/" .. string.rep("Y", 4096)
advance(2)
assert(flags & 4 == 0 and flags & 1 == 1 and string.unpack("<I2", last, 69) == 0)
snapshot("unknown")
current = nil
advance(2)
assert(flags == 0 and count == 0)
snapshot("lost")
map, current = "/Game/NewWorld", second
advance(2)
assert(spawn == 3 and flags & 1 == 1)
snapshot("resumed")
failure = "write"
advance(1)
assert(closes == 2)
failure = "sample"
advance(2)
failure = nil
advance(31)
assert(attempts == 4 and string.unpack("<I4", last, 9) > 130)
snapshot("reopened")
local messages = table.concat(logs)
assert(not messages:find("PRIVATE", 1, true))
for _, reason in ipairs({ "waiting for telemetry file", "IPC size or seek check failed", "IPC write failed", "sample failed" }) do
    assert(messages:find(reason, 1, true))
end
print("PASS SIMULATION / DEMO Lua 5.4. Eight snapshots, bounded recovery and redacted errors.")
