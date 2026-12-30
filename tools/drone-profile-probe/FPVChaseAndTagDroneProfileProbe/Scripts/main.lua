-- FPV Chase & Tag - selected drone profile developer diagnostic.
--
-- REAL LOCAL INSPECTION - NOT PRODUCT FUNCTIONALITY.
-- This module reads one visible "Current settings" card. It never sends input,
-- changes a reflected property, opens a socket, or controls a drone.

local SCHEMA_VERSION = 1
local RETRY_INTERVAL_MS = 2000
local MAX_SCAN_ATTEMPTS = 45
local MAX_OWNER_CANDIDATES = 128
local MAX_OWNER_INSPECTIONS_PER_ATTEMPT = 8
local MAX_TEXT_BLOCK_CANDIDATES = 1024
local MAX_TEXT_BLOCK_INSPECTIONS_PER_ATTEMPT = 128
local MAX_ANCHOR_PARENT_DEPTH = 16
local MAX_WIDGET_TREE_NODES = 512
local MAX_WIDGET_TREE_DEPTH = 32
local MAX_PANEL_CHILDREN = 128
local MAX_OWNER_RETRY_ATTEMPTS = 5
local MAX_TEXT_BYTES = 128
local MAX_CLASS_BYTES = 160
local MAX_ASSET_PATH_BYTES = 320
local MAX_REPORT_BYTES = 8192
local MAX_TEXTURE_DIMENSION = 4096
local ANCHOR_TEXT = "Current settings"
local PROFILE_CARD_ROOT_CLASS = "HorizontalBox"
local PROFILE_DESIGNER_FALLBACKS = {
    ["rookie"] = true,
}

local MODULE_RELATIVE_DIRECTORY = "Mods/FPVChaseAndTagDroneProfileProbe/Scripts"
local REPORT_FILE_NAME = "drone-profile-v1.json"
local EXPORT_PNG_FILE = "drone-profile-preview.png"
local EXPORT_HDR_FILE = "drone-profile-preview.hdr"

local module_directories = { MODULE_RELATIVE_DIRECTORY }
local script_source = debug.getinfo(1, "S").source
if type(script_source) == "string" and script_source:sub(1, 1) == "@" then
    local script_path = script_source:sub(2):gsub("\\", "/")
    local script_directory = script_path:match("^(.*)/[^/]+$")
    if script_directory then
        table.insert(module_directories, script_directory)
    end
end

local attempt_count = 0
local capture_scheduled = false
local pending_report = nil
local report_written = false
local selected_module_directory = nil
local logged_stages = {}
local owner_candidates = {}
local owner_candidate_start = 1
local owner_candidate_count = 0
local owner_scan_cursor = 0
local matched_owner = nil
local matched_subtree_root = nil
local promising_owner = nil
local owner_retry_count = 0
local text_block_candidates = {}
local text_block_candidate_start = 1
local text_block_candidate_count = 0
local text_block_scan_cursor = 0

local PANEL_CLASS_NAMES = {
    BackgroundBlur = true,
    Border = true,
    Button = true,
    CanvasPanel = true,
    GridPanel = true,
    HorizontalBox = true,
    InvalidationBox = true,
    MenuAnchor = true,
    NamedSlot = true,
    Overlay = true,
    RetainerBox = true,
    SafeZone = true,
    ScaleBox = true,
    ScrollBox = true,
    SizeBox = true,
    UniformGridPanel = true,
    VerticalBox = true,
    WidgetSwitcher = true,
    WrapBox = true,
}

local function log(message, ...)
    print("[FPVChaseAndTagDroneProfileProbe] " .. string.format(message, ...) .. "\n")
end

-- Fixed, one-shot stage names locate a stalled UE4SS call without recording
-- object names, UI text, asset paths, identifiers, or native addresses.
local function log_stage_once(stage)
    if logged_stages[stage] then return end
    logged_stages[stage] = true
    log("stage=%s", stage)
end

local function is_valid_object(object)
    if object == nil then return false end
    local ok, valid = pcall(function() return object:IsValid() end)
    return ok and valid == true
end

local function truncate_utf8(value, maximum_bytes)
    if type(value) ~= "string" then return nil end
    if #value <= maximum_bytes then return value end
    local last = maximum_bytes
    while last > 0 do
        local byte = string.byte(value, last)
        if byte < 0x80 or byte >= 0xC0 then break end
        last = last - 1
    end
    if last == 0 then return "" end
    local lead = string.byte(value, last)
    local width = lead < 0x80 and 1 or (lead < 0xE0 and 2 or (lead < 0xF0 and 3 or 4))
    if last + width - 1 > maximum_bytes then last = last - 1 else last = maximum_bytes end
    return value:sub(1, last)
end

local function sanitize_text(value, maximum_bytes)
    if type(value) ~= "string" then return nil end
    value = value:gsub("[%z\1-\31\127]", " ")
    value = value:gsub("^%s+", ""):gsub("%s+$", ""):gsub("%s+", " ")
    if #value == 0 then return nil end
    return truncate_utf8(value, maximum_bytes)
end

local function reflected_value_to_string(value)
    if type(value) == "string" then return value end
    if value ~= nil and value.ToString then
        local ok, result = pcall(function() return value:ToString() end)
        if ok and type(result) == "string" then return result end
    end
    return nil
end

local function get_object_full_name(object)
    if not is_valid_object(object) then return nil end
    local ok, value = pcall(function() return object:GetFullName() end)
    if not ok then return nil end
    return sanitize_text(value, MAX_ASSET_PATH_BYTES + MAX_CLASS_BYTES)
end

local function get_class_name(object)
    if not is_valid_object(object) then return nil end
    local ok, value = pcall(function()
        return reflected_value_to_string(object:GetClass():GetFName())
    end)
    if not ok then return nil end
    return sanitize_text(value, MAX_CLASS_BYTES)
end

local function get_virtual_asset_path(object)
    local full_name = get_object_full_name(object)
    if not full_name then return nil end
    local path = full_name:match("(/Game/[^%s]+)")
    if not path or path:find("..", 1, true) or path:find("\\", 1, true) then return nil end
    return sanitize_text(path, MAX_ASSET_PATH_BYTES)
end

local function get_text_block_value(widget)
    if not is_valid_object(widget) then return nil end
    local readers = {
        function() return widget:K2_Gate_Text() end,
        function() return widget.K2_Cache_Text end,
        function() return widget:GetText() end,
        function() return widget.Text end,
    }
    local designer_fallback = nil
    for _, reader in ipairs(readers) do
        local ok, value = pcall(reader)
        if ok and value ~= nil then
            local text = sanitize_text(reflected_value_to_string(value), MAX_TEXT_BYTES)
            if text then
                if PROFILE_DESIGNER_FALLBACKS[text:lower()] then
                    designer_fallback = designer_fallback or text
                else
                    return text
                end
            end
        end
    end
    return designer_fallback
end

local function enqueue_owner_candidate(owner)
    if owner_candidate_count < MAX_OWNER_CANDIDATES then
        local index = ((owner_candidate_start + owner_candidate_count - 1) % MAX_OWNER_CANDIDATES) + 1
        owner_candidates[index] = owner
        owner_candidate_count = owner_candidate_count + 1
    else
        log_stage_once("owner-queue-overflow")
        owner_candidates[owner_candidate_start] = owner
        owner_candidate_start = (owner_candidate_start % MAX_OWNER_CANDIDATES) + 1
    end
    log_stage_once("owner-candidate-observed")
end

local function enqueue_text_block_candidate(text_block)
    if text_block_candidate_count < MAX_TEXT_BLOCK_CANDIDATES then
        local index = ((text_block_candidate_start + text_block_candidate_count - 1) %
            MAX_TEXT_BLOCK_CANDIDATES) + 1
        text_block_candidates[index] = text_block
        text_block_candidate_count = text_block_candidate_count + 1
    else
        log_stage_once("text-block-queue-overflow")
        text_block_candidates[text_block_candidate_start] = text_block
        text_block_candidate_start = (text_block_candidate_start % MAX_TEXT_BLOCK_CANDIDATES) + 1
    end
    log_stage_once("text-block-candidate-observed")
end

local function compact_owner_candidates()
    local compacted = {}
    local compacted_count = 0
    for offset = 0, owner_candidate_count - 1 do
        local index = ((owner_candidate_start + offset - 1) % MAX_OWNER_CANDIDATES) + 1
        local owner = owner_candidates[index]
        if is_valid_object(owner) then
            compacted_count = compacted_count + 1
            compacted[compacted_count] = owner
        end
    end
    owner_candidates = compacted
    owner_candidate_start = 1
    owner_candidate_count = compacted_count
    if owner_candidate_count == 0 then
        owner_scan_cursor = 0
    else
        owner_scan_cursor = owner_scan_cursor % owner_candidate_count
    end
end

local function compact_text_block_candidates()
    local compacted = {}
    local compacted_count = 0
    for offset = 0, text_block_candidate_count - 1 do
        local index = ((text_block_candidate_start + offset - 1) % MAX_TEXT_BLOCK_CANDIDATES) + 1
        local text_block = text_block_candidates[index]
        if is_valid_object(text_block) then
            compacted_count = compacted_count + 1
            compacted[compacted_count] = text_block
        end
    end
    text_block_candidates = compacted
    text_block_candidate_start = 1
    text_block_candidate_count = compacted_count
    if text_block_candidate_count == 0 then
        text_block_scan_cursor = 0
    else
        text_block_scan_cursor = text_block_scan_cursor % text_block_candidate_count
    end
end

local function reset_probe_object_refs(reset_retry_count)
    owner_candidates = {}
    owner_candidate_start = 1
    owner_candidate_count = 0
    matched_owner = nil
    matched_subtree_root = nil
    promising_owner = nil
    text_block_candidates = {}
    text_block_candidate_start = 1
    text_block_candidate_count = 0
    if reset_retry_count then
        owner_scan_cursor = 0
        text_block_scan_cursor = 0
        owner_retry_count = 0
    end
end

local function enumerate_current_widget_candidates()
    -- UE4SS 3.0.1 invokes NotifyOnNewObject on StaticConstructObject's calling
    -- thread, including async loading threads. Enumerate only current objects
    -- from this already-scheduled game-thread capture and release every wrapper
    -- before returning to the async loop.
    local owner_count = 0
    for _, owner in pairs(FindAllOf("UserWidget") or {}) do
        owner_count = owner_count + 1
        if owner_count > MAX_OWNER_CANDIDATES then break end
        enqueue_owner_candidate(owner)
    end
    local text_block_count = 0
    for _, text_block in pairs(FindAllOf("TextBlock") or {}) do
        text_block_count = text_block_count + 1
        if text_block_count > MAX_TEXT_BLOCK_CANDIDATES then break end
        enqueue_text_block_candidate(text_block)
    end
end

local function is_instruction_like_model_label(value)
    if type(value) ~= "string" or not value:find("%d") then return false end
    local word_count = 0
    local lowercase_word_count = 0
    for word in value:gmatch("%S+") do
        word_count = word_count + 1
        if word:find("^[a-z]") then
            lowercase_word_count = lowercase_word_count + 1
        end
    end
    return word_count > 4 or lowercase_word_count >= 2 or
        value:find("[%.%!%?]") ~= nil
end

local function is_plausible_model_name(value)
    return type(value) == "string" and value:find("[A-Za-z0-9]") ~= nil and
        not PROFILE_DESIGNER_FALLBACKS[value:lower()]
end

local function model_text_score(widget, value)
    if not is_plausible_model_name(value) or is_instruction_like_model_label(value) then
        return -1
    end
    local full_name = (get_object_full_name(widget) or ""):lower()
    local score = 0
    if full_name:find("drone", 1, true) then score = score + 20 end
    if full_name:find("model", 1, true) then score = score + 16 end
    if full_name:find("name", 1, true) then score = score + 12 end
    if full_name:find("title", 1, true) then score = score + 8 end
    if full_name:find("preset", 1, true) then score = score + 8 end
    if value:find("%d") then score = score + 4 end
    return score
end

local function get_brush_resource(image)
    if not is_valid_object(image) then return nil, nil end
    local ok, brush, resource = pcall(function()
        local value = image.Brush
        return value, value and value.ResourceObject or nil
    end)
    if not ok or not is_valid_object(resource) then return nil, nil end
    return resource, brush
end

local function bounded_dimension(value)
    if type(value) ~= "number" or value ~= math.floor(value) or
        value < 1 or value > MAX_TEXTURE_DIMENSION then return nil end
    return value
end

local function get_resource_dimensions(resource, brush)
    local width, height = nil, nil
    pcall(function()
        width = bounded_dimension(resource:GetSizeX())
        height = bounded_dimension(resource:GetSizeY())
    end)
    if width and height then return width, height end
    pcall(function()
        width = bounded_dimension(resource.SizeX)
        height = bounded_dimension(resource.SizeY)
    end)
    if width and height then return width, height end
    pcall(function()
        width = bounded_dimension(math.floor(brush.ImageSize.X + 0.5))
        height = bounded_dimension(math.floor(brush.ImageSize.Y + 0.5))
    end)
    return width, height
end

local function thumbnail_score(image, class_name, asset_path, width, height)
    local image_name = (get_object_full_name(image) or ""):lower()
    local lower_class = (class_name or ""):lower()
    local score = 0
    if image_name:find("drone", 1, true) then score = score + 30 end
    if image_name:find("preview", 1, true) then score = score + 24 end
    if image_name:find("thumbnail", 1, true) then score = score + 24 end
    if image_name:find("icon", 1, true) then score = score + 8 end
    if lower_class:find("rendertarget", 1, true) then score = score + 18 end
    if lower_class:find("texture2d", 1, true) then score = score + 14 end
    if lower_class:find("material", 1, true) then score = score + 6 end
    if asset_path then score = score + 4 end
    if width and height then score = score + 2 end
    return score
end

local function get_widget_tree_root(owner)
    local ok, root = pcall(function()
        local tree = owner.WidgetTree
        return tree and tree.RootWidget or nil
    end)
    if not ok or not is_valid_object(root) then return nil end
    return root
end

local function get_widget_parent(widget)
    if not is_valid_object(widget) then return nil end
    local ok, parent = pcall(function() return widget:GetParent() end)
    if not ok or not is_valid_object(parent) then return nil end
    return parent
end

local function is_widget_visible(widget)
    if not is_valid_object(widget) then return false end
    local ok, visible = pcall(function() return widget:IsVisible() end)
    return not ok or visible == true
end

local function scan_widget_subtree(root)
    log_stage_once("widget-tree-start")
    if not is_valid_object(root) then return nil, nil, false, false end

    local stack = { { widget = root, depth = 0 } }
    local stack_count = 1
    local visited = 0
    local anchor_found = false
    local model_name, model_score = nil, 7
    local anchored_digit_model_name, anchored_digit_model_score = nil, 3
    local thumbnail, thumbnail_best_score = nil, 17

    while stack_count > 0 and visited < MAX_WIDGET_TREE_NODES do
        local entry = stack[stack_count]
        stack[stack_count] = nil
        stack_count = stack_count - 1
        local widget = entry.widget
        visited = visited + 1
        local class_name = get_class_name(widget)

        if class_name == "TextBlock" and is_widget_visible(widget) then
            local value = get_text_block_value(widget)
            if value == ANCHOR_TEXT then
                anchor_found = true
                log_stage_once("owner-tree-anchor-found")
            elseif value then
                local score = model_text_score(widget, value)
                if value:find("%d") and score > anchored_digit_model_score then
                    anchored_digit_model_name, anchored_digit_model_score = value, score
                end
                if score > model_score then
                    model_name, model_score = value, score
                    log_stage_once("model-candidate-selected")
                end
            end
        elseif class_name == "Image" and is_widget_visible(widget) then
            local resource, brush = get_brush_resource(widget)
            if resource then
                log_stage_once("thumbnail-resource-seen")
                local resource_class_name = get_class_name(resource)
                local asset_path = get_virtual_asset_path(resource)
                local width, height = get_resource_dimensions(resource, brush)
                local score = thumbnail_score(widget, resource_class_name, asset_path, width, height)
                if score > thumbnail_best_score then
                    thumbnail = { object = resource, className = resource_class_name, assetPath = asset_path,
                        width = width, height = height }
                    thumbnail_best_score = score
                    log_stage_once("thumbnail-candidate-selected")
                end
            end
        end

        if entry.depth < MAX_WIDGET_TREE_DEPTH and PANEL_CLASS_NAMES[class_name] then
            local count_ok, child_count = pcall(function() return widget:GetChildrenCount() end)
            if count_ok and type(child_count) == "number" and child_count >= 0 then
                child_count = math.min(math.floor(child_count), MAX_PANEL_CHILDREN)
                for child_index = child_count - 1, 0, -1 do
                    if visited + stack_count >= MAX_WIDGET_TREE_NODES then break end
                    local child_ok, child = pcall(function() return widget:GetChildAt(child_index) end)
                    if child_ok and is_valid_object(child) then
                        stack_count = stack_count + 1
                        stack[stack_count] = { widget = child, depth = entry.depth + 1 }
                    end
                end
            end
        end
    end

    -- A card-local model label can be semantically anonymous in Blueprint and
    -- therefore score only for its digit, while a nearby state label can have
    -- a misleadingly strong object name. Only inside the exact anchored
    -- subtree, prefer the best digit-bearing label over a non-digit strong
    -- label. If no digit-bearing label exists, retain the strong fallback for
    -- model families whose display names contain no digits.
    if anchor_found and anchored_digit_model_name and
        (not model_name or not model_name:find("%d")) then
        model_name = anchored_digit_model_name
        log_stage_once("anchored-digit-model-preferred")
    end

    log_stage_once("widget-tree-complete")
    return model_name, thumbnail, true, anchor_found,
        model_name == anchored_digit_model_name and anchored_digit_model_score or model_score
end

local function scan_owner_widget_tree(owner)
    return scan_widget_subtree(get_widget_tree_root(owner))
end

local function is_better_profile_match(candidate, current)
    if not current then return true end
    if candidate.audited_card_root ~= current.audited_card_root then
        return candidate.audited_card_root
    end
    if candidate.has_digit ~= current.has_digit then
        return candidate.has_digit
    end
    if candidate.model_score ~= current.model_score then
        return candidate.model_score > current.model_score
    end
    return candidate.parent_depth < current.parent_depth
end

local function resolve_profile_from_anchor(anchor)
    if not is_valid_object(anchor) or not is_widget_visible(anchor) or
        get_text_block_value(anchor) ~= ANCHOR_TEXT then
        return nil
    end

    local root = anchor
    local best = nil
    local fallback = { root = anchor, model_name = nil, thumbnail = nil }
    for parent_depth = 0, MAX_ANCHOR_PARENT_DEPTH do
        local model_name, thumbnail, tree_ready, anchor_found, model_score = scan_widget_subtree(root)
        if tree_ready and anchor_found then
            fallback = { root = root, model_name = model_name, thumbnail = thumbnail }
            if model_name and thumbnail then
                local candidate = {
                    root = root,
                    model_name = model_name,
                    thumbnail = thumbnail,
                    model_score = model_score,
                    parent_depth = parent_depth,
                    has_digit = model_name:find("%d") ~= nil,
                    audited_card_root = get_class_name(root) == PROFILE_CARD_ROOT_CLASS,
                }
                if is_better_profile_match(candidate, best) then best = candidate end
            end
        end
        local parent = get_widget_parent(root)
        if not parent then break end
        root = parent
    end
    return best or fallback
end

local function inspect_anchor_text_blocks()
    compact_text_block_candidates()
    if text_block_candidate_count == 0 then return nil, nil, nil, false end

    local inspection_count = math.min(text_block_candidate_count,
        MAX_TEXT_BLOCK_INSPECTIONS_PER_ATTEMPT)
    for step = 0, inspection_count - 1 do
        local newest_offset = (text_block_scan_cursor + step) % text_block_candidate_count
        local index = ((text_block_candidate_start + text_block_candidate_count - newest_offset - 2) %
            MAX_TEXT_BLOCK_CANDIDATES) + 1
        local anchor = text_block_candidates[index]
        if is_valid_object(anchor) and is_widget_visible(anchor) and
            get_text_block_value(anchor) == ANCHOR_TEXT then
            log_stage_once("anchor-text-observed")
            log_stage_once("anchor-parent-scan-start")
            local match = resolve_profile_from_anchor(anchor)
            if match then
                matched_subtree_root = match.root
                if match.model_name and match.thumbnail then
                    log_stage_once("owner-profile-found")
                end
                return match.root, match.model_name, match.thumbnail, true
            end
        end
    end
    text_block_scan_cursor = (text_block_scan_cursor + inspection_count) % text_block_candidate_count
    return nil, nil, nil, false
end

-- A settings widget may be constructed while hidden and receive the exact
-- anchor text only when its screen becomes visible. Keep at most one owner
-- that already contains both strong profile fields so it is retried on every
-- bounded pass instead of being delayed behind a busy construction queue.
local function retain_promising_owner(owner, model_name, thumbnail)
    if not is_valid_object(owner) or not model_name or not thumbnail then return end
    if not is_valid_object(promising_owner) then
        promising_owner = owner
        log_stage_once("owner-profile-candidate-retained")
    end
end

local function inspect_owner_candidates()
    compact_owner_candidates()
    if owner_candidate_count == 0 then return nil, nil, nil, false end

    log_stage_once("owner-scan-start")
    local inspection_count = math.min(owner_candidate_count, MAX_OWNER_INSPECTIONS_PER_ATTEMPT)
    for step = 0, inspection_count - 1 do
        local newest_offset = (owner_scan_cursor + step) % owner_candidate_count
        local index = ((owner_candidate_start + owner_candidate_count - newest_offset - 2) %
            MAX_OWNER_CANDIDATES) + 1
        local owner = owner_candidates[index]
        if is_valid_object(owner) then
            local model_name, thumbnail, tree_ready, anchor_found = scan_owner_widget_tree(owner)
            if tree_ready then retain_promising_owner(owner, model_name, thumbnail) end
            if tree_ready and anchor_found then
                matched_owner = owner
                promising_owner = owner
                log_stage_once("owner-profile-found")
                return owner, model_name, thumbnail, true
            end
        end
    end
    owner_scan_cursor = (owner_scan_cursor + inspection_count) % owner_candidate_count
    log_stage_once("owner-scan-complete")
    return nil, nil, nil, false
end

local function file_exists(path)
    local file = io.open(path, "rb")
    if not file then return false end
    file:close()
    return true
end

local function hdr_matches_dimensions(path, expected_width, expected_height)
    if not expected_width or not expected_height then return false end
    local file = io.open(path, "rb")
    if not file then return false end
    local prefix = file:read(1024)
    file:close()
    if type(prefix) ~= "string" or prefix:sub(1, 10) ~= "#?RADIANCE" then return false end
    local height, width = prefix:match("[\r\n][+-]Y%s+(%d+)%s+[+-]X%s+(%d+)%s*[\r\n]")
    width, height = tonumber(width), tonumber(height)
    return width and height and width > 0 and height > 0 and
        width == expected_width and height == expected_height
end

local function try_export_resource(owner, resource_record)
    log_stage_once("export-check-start")
    local result = { status = "export-unsupported", fileName = nil }
    if not resource_record or not is_valid_object(resource_record.object) or
        not selected_module_directory then
        result.status = "not-attempted"
        log_stage_once("export-check-complete")
        return result
    end
    local class_name = (resource_record.className or ""):lower()
    -- Blueprint function libraries normally expose only their class-default
    -- object. FindFirstOf intentionally skips default objects, so resolve the
    -- fixed Engine CDO directly instead of treating a missing instance as an
    -- unsupported export API.
    local ok, library = pcall(function()
        return StaticFindObject("/Script/Engine.Default__KismetRenderingLibrary")
    end)
    if not ok or not is_valid_object(library) then
        log_stage_once("export-check-complete")
        return result
    end
    local export_function, export_file = nil, nil
    if class_name:find("rendertarget", 1, true) then
        local function_ok, value = pcall(function() return library.ExportRenderTarget end)
        if function_ok and value then export_function, export_file = "ExportRenderTarget", EXPORT_PNG_FILE end
    elseif class_name:find("texture2d", 1, true) then
        local function_ok, value = pcall(function() return library.ExportTexture2D end)
        if function_ok and value then export_function, export_file = "ExportTexture2D", EXPORT_HDR_FILE end
    end
    if not export_function then
        log_stage_once("export-check-complete")
        return result
    end
    local world_ok, world = pcall(function() return owner:GetWorld() end)
    if not world_ok or not is_valid_object(world) then
        result.status = "export-failed"
        log_stage_once("export-check-complete")
        return result
    end
    local call_ok = pcall(function()
        if export_function == "ExportRenderTarget" then
            library:ExportRenderTarget(world, resource_record.object, selected_module_directory, export_file)
        else
            library:ExportTexture2D(world, resource_record.object, selected_module_directory, export_file)
        end
    end)
    if not call_ok then
        result.status = "export-failed"
        log_stage_once("export-check-complete")
        return result
    end
    local export_path = selected_module_directory .. "/" .. export_file
    local valid_export = file_exists(export_path)
    if valid_export and export_file == EXPORT_HDR_FILE then
        valid_export = hdr_matches_dimensions(export_path, resource_record.width, resource_record.height)
    end
    if valid_export then
        result.status, result.fileName = "exported", export_file
        log_stage_once("export-check-complete")
        return result
    end
    result.status = "export-failed"
    log_stage_once("export-check-complete")
    return result
end

local function json_escape(value)
    value = value:gsub("\\", "\\\\"):gsub('"', '\\"')
    return value:gsub("[%z\1-\31]", function(character)
        return string.format("\\u%04x", string.byte(character))
    end)
end

local function json_string(value)
    if type(value) ~= "string" then return "null" end
    return '"' .. json_escape(value) .. '"'
end

local function json_integer(value)
    if type(value) ~= "number" or value ~= math.floor(value) then return "null" end
    return tostring(value)
end

local function build_report(status, owner, model_name, resource_record, export_result)
    local report = "{" ..
        '"schemaVersion":' .. SCHEMA_VERSION .. "," ..
        '"status":' .. json_string(status) .. "," ..
        '"model":{"displayName":' .. json_string(model_name) ..
            ',"widgetClass":' .. json_string(get_class_name(owner)) .. "}," ..
        '"thumbnail":{"status":' .. json_string(resource_record and "found" or "not-found") ..
            ',"resourceClass":' .. json_string(resource_record and resource_record.className or nil) ..
            ',"assetPath":' .. json_string(resource_record and resource_record.assetPath or nil) ..
            ',"width":' .. json_integer(resource_record and resource_record.width or nil) ..
            ',"height":' .. json_integer(resource_record and resource_record.height or nil) ..
            ',"exportStatus":' .. json_string(export_result and export_result.status or "not-attempted") ..
            ',"exportFile":' .. json_string(export_result and export_result.fileName or nil) ..
            ',"exportSha256":null}' .. "}"
    if #report > MAX_REPORT_BYTES then error("bounded report exceeded its maximum size") end
    return report
end

local function capture_visible_card()
    log_stage_once("capture-start")
    attempt_count = attempt_count + 1
    reset_probe_object_refs(false)
    enumerate_current_widget_candidates()
    local owner, model_name, resource_record = nil, nil, nil

    local anchor_found
    owner, model_name, resource_record, anchor_found = inspect_anchor_text_blocks()
    if anchor_found then owner_retry_count = 0 end

    if not owner and is_valid_object(matched_subtree_root) then
        local tree_ready, anchor_found
        model_name, resource_record, tree_ready, anchor_found = scan_widget_subtree(matched_subtree_root)
        if tree_ready and anchor_found then
            owner = matched_subtree_root
        else
            matched_subtree_root = nil
            owner_retry_count = 0
        end
    elseif not owner and is_valid_object(matched_owner) then
        local tree_ready, anchor_found
        model_name, resource_record, tree_ready, anchor_found = scan_owner_widget_tree(matched_owner)
        if tree_ready and anchor_found then
            owner = matched_owner
        else
            matched_owner = nil
            owner_retry_count = 0
        end
    elseif not owner then
        matched_owner = nil
    end

    if not owner and is_valid_object(promising_owner) then
        local tree_ready, anchor_found
        model_name, resource_record, tree_ready, anchor_found = scan_owner_widget_tree(promising_owner)
        if tree_ready and anchor_found then
            owner = promising_owner
            matched_owner = promising_owner
            log_stage_once("owner-profile-found")
        end
    elseif not is_valid_object(promising_owner) then
        promising_owner = nil
    end

    if not owner then
        local found
        owner, model_name, resource_record, found = inspect_owner_candidates()
        if found then owner_retry_count = 0 end
    end
    if not owner then
        if attempt_count >= MAX_SCAN_ATTEMPTS then
            return build_report("anchor-not-found", nil, nil, nil, nil)
        end
        return nil
    end
    if not model_name or not resource_record then
        owner_retry_count = owner_retry_count + 1
        if owner_retry_count < MAX_OWNER_RETRY_ATTEMPTS then return nil end
    end
    if not is_plausible_model_name(model_name) then
        return build_report("model-not-found", owner, nil, nil, nil)
    end
    if not resource_record then return build_report("image-not-found", owner, model_name, nil, nil) end
    local export_result = try_export_resource(owner, resource_record)
    return build_report("captured", owner, model_name, resource_record, export_result)
end

local function write_pending_report()
    if not pending_report or report_written then return end
    for _, directory in ipairs(module_directories) do
        local file = io.open(directory .. "/" .. REPORT_FILE_NAME, "wb")
        if file then
            local ok = file:write(pending_report)
            if ok then ok = file:flush() end
            file:close()
            if ok then
                report_written, pending_report = true, nil
                log("capture complete; report written")
                return
            end
        end
    end
    log("waiting for the module-private report file")
end

-- Resolve a writable module-private directory before attempting an export.
for _, directory in ipairs(module_directories) do
    local file = io.open(directory .. "/" .. REPORT_FILE_NAME, "ab")
    if file then
        file:close()
        selected_module_directory = directory
        break
    end
end

LoopAsync(RETRY_INTERVAL_MS, function()
    log_stage_once("async-loop-enter")
    write_pending_report()
    if report_written then return true end
    if not capture_scheduled then
        capture_scheduled = true
        log_stage_once("game-thread-scheduled")
        ExecuteInGameThread(function()
            log_stage_once("game-thread-enter")
            local ok, report_or_error = pcall(capture_visible_card)
            if ok and report_or_error then
                pending_report = report_or_error
            elseif not ok then
                log("capture failed safely")
                pending_report = build_report("error", nil, nil, nil, nil)
            end
            reset_probe_object_refs(false)
            capture_scheduled = false
            log_stage_once("game-thread-returned")
        end)
    end
    return false
end)

log("loaded read-only developer diagnostic; awaiting the visible Current settings card")
