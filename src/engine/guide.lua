-- Compara una guía del Build Planner del juego (archivo .build, JSON) con el personaje cargado.
-- Solo lee: no cambia nada del personaje.
local json = require("dkjson")
local M = {}

local function arr(t) return setmetatable(t, { __jsontype = "array" }) end

-- El texto adicional viene con marcas anidadas: <b>{...}, <rgb(1,2,3)>{...}. Se saca la marca y se deja el contenido.
-- Una llave sin marca delante (por ejemplo "{0}") es texto y se conserva.
local function strip(text)
	text = (text or ""):gsub("\r", "")
	local out, stack, i = {}, {}, 1
	while i <= #text do
		local c = text:sub(i, i)
		local tag = c == "<" and text:match("^<%a+[^>{}]*>{", i)
		if tag then
			stack[#stack + 1] = true
			i = i + #tag
		else
			if c == "{" then
				stack[#stack + 1] = false
			elseif c == "}" then
				if table.remove(stack) == true then c = "" end
			end
			out[#out + 1] = c
			i = i + 1
		end
	end
	return table.concat(out)
end

local function lines(text)
	local out = {}
	for line in (strip(text) .. "\n"):gmatch("(.-)\n") do
		line = line:gsub("^%s+", ""):gsub("%s+$", "")
		out[#out + 1] = line
	end
	return out
end

-- Notas sueltas: sin el título "Notes" ni las rayas de separación.
local function notesOf(text)
	local out = {}
	for _, line in ipairs(lines(text)) do
		if line ~= "" and line ~= "Notes" and not line:match("^%-+$") then out[#out + 1] = line end
	end
	return table.concat(out, "\n")
end

local function within(interval, level)
	return not interval or level >= (interval[1] or 0) and level <= (interval[2] or 100)
end

-- Gemas por el final del id: la guía mezcla "Metadata/Items/Gem/" y "Metadata/Items/Gems/".
local function tail(id) return (tostring(id):gsub("^Metadata/Items/Gems?/", "")) end
local gemByTail
local function findGem(id)
	if not gemByTail then
		gemByTail = {}
		for key, gem in pairs(data.gems) do
			gemByTail[tail(key)] = gemByTail[tail(key)] or gem
			if gem.gameId then gemByTail[tail(gem.gameId)] = gemByTail[tail(gem.gameId)] or gem end
		end
	end
	return gemByTail[tail(id)]
end
local function gemName(id)
	local gem = findGem(id)
	if gem then return gem.name == "Companion: {0}" and "Tamed Companion" or gem.name, true end
	return (tail(id):gsub("^SkillGem", ""):gsub("^SupportGem", ""):gsub("(%l)(%u)", "%1 %2")), false
end

local slotNames = {
	Weapon1 = "Weapon 1", Offhand1 = "Weapon 2", Weapon2 = "Weapon 1 Swap", Offhand2 = "Weapon 2 Swap",
	Helm1 = "Helmet", BodyArmour1 = "Body Armour", Gloves1 = "Gloves", Boots1 = "Boots", Amulet1 = "Amulet",
	Ring1 = "Ring 1", Ring2 = "Ring 2", Belt1 = "Belt",
	Flask1 = "Flask 1", Flask2 = "Flask 2", Trinket1 = "Charm 1", Trinket2 = "Charm 2", Trinket3 = "Charm 3",
}

-- Lo que dice el texto de un lugar: base, propiedades obligatorias, opcionales y notas.
local function slotText(text, unique)
	local all = lines(text)
	local header
	for _, line in ipairs(all) do
		if line ~= "" then header = line break end
	end
	local base = header and header:gsub("%s*%(.-Base%)%s*$", "")
	if base == unique or base == "" then base = nil end
	local required, optional, notes = arr {}, arr {}, {}
	local section, list = nil, optional
	for _, line in ipairs(all) do
		if line == "Stat Priority" then section, list = "stats", optional
		elseif line == "Notes" then section = "notes"
		elseif line == "Required:" then list = required
		elseif line == "Optional:" then list = optional
		elseif line ~= "" and not line:match("^%-+$") and line ~= header then
			if section == "stats" then
				local item = line:match("^%d+%.%s*(.+)$")
				if item then list[#list + 1] = item elseif #list > 0 then list[#list] = list[#list] .. " " .. line end
			elseif section == "notes" then
				notes[#notes + 1] = line
			end
		end
	end
	return base, required, optional, table.concat(notes, "\n")
end

local function skillList(build, guide, level)
	local groups = build.skillsTab.socketGroupList
	local function gemsOf(group, id, name)
		local wanted = findGem(id)
		local fallback
		for _, gem in ipairs(group.gemList) do
			local effect = gem.gemData and gem.gemData.grantedEffect or gem.grantedEffect
			local active = gem.enabled and group.enabled and true or false
			local model = gem.gemData or (gem.gemId and findGem(gem.gemId))
			local effectId = gem.skillId or effect and effect.id
			if wanted and (wanted == model or not model and effectId and wanted.grantedEffectId == effectId) then
				if active then return true end
				fallback = fallback or false
			elseif (not wanted or not model) and (gem.nameSpec == name or effect and effect.name == name) then
				fallback = fallback or active
			end
		end
		return fallback
	end
	local out, upcoming, current, unknown = arr {}, arr {}, {}, 0
	for _, skill in ipairs(guide.skills or {}) do
		local name, known = gemName(skill.id)
		if not known then unknown = unknown + 1 end
		for _, sup in ipairs(skill.support_skills or {}) do
			if not select(2, gemName(sup.id)) then unknown = unknown + 1 end
		end
		if within(skill.level_interval, level) then
			current[name] = true
			local supports = arr {}
			for _, sup in ipairs(skill.support_skills or {}) do
				if within(sup.level_interval, level) then
					supports[#supports + 1] = { id = sup.id, name = gemName(sup.id), from = sup.level_interval and sup.level_interval[1], to = sup.level_interval and sup.level_interval[2] }
				end
			end
			-- Se elige un solo grupo, con preferencia por uno activo y con más soportes de la guía.
			local found, enabled, bestScore
			for _, group in ipairs(groups) do
				local active = gemsOf(group, skill.id, name)
				if active ~= nil then
					local score = active and #supports + 1 or 0
					for _, sup in ipairs(supports) do
						if gemsOf(group, sup.id, sup.name) ~= nil then score = score + 1 end
					end
					if not found or score > bestScore then found, enabled, bestScore = group, active, score end
				end
			end
			for _, sup in ipairs(supports) do
				sup.have = found ~= nil and gemsOf(found, sup.id, sup.name) ~= nil
				sup.id = nil
			end
			out[#out + 1] = { name = name, from = skill.level_interval and skill.level_interval[1], to = skill.level_interval and skill.level_interval[2], have = found ~= nil, enabled = enabled == true,
				supports = supports, notes = notesOf(skill.additional_text) }
		elseif skill.level_interval and skill.level_interval[1] > level then
			upcoming[#upcoming + 1] = { name = name, level = skill.level_interval[1] }
		end
	end
	-- Los que empiezan más adelante, del más cercano al más lejano; una vez cada uno y sin los que ya se usan ahora.
	table.sort(upcoming, function(a, b) return a.level < b.level end)
	local seen, near = {}, arr {}
	for _, s in ipairs(upcoming) do
		if not current[s.name] and not seen[s.name] and #near < 5 then
			seen[s.name] = true
			near[#near + 1] = s
		end
	end
	return out, near, unknown
end

-- Los ids de la guía ("projectiles15") no están en el árbol actual de PoB. La tabla los traduce a números de nodo;
-- se arma con tools/passives.js, porque hacerlo acá obligaría a cargar árboles viejos (200 MB más).
local ids = dofile(ENGINE_DIR .. "/passives.lua")

-- Nodo del árbol actual por id o, si la tabla no lo tiene, por el nombre que da el paso anterior de la guía cuando es único.
local function findPassive(tree, guide, i)
	local node = ids.tree == tree.treeVersion and tree.nodes[ids.nodes[guide.passives[i].id]]
	if node then return node end
	local name = i > 1 and strip(guide.passives[i - 1].additional_text):match("Next node: ([^\n]+)")
	if not name then return nil end
	for _, n in pairs(tree.nodes) do
		if n.name == name then
			if node then return nil end
			node = n
		end
	end
	return node or nil
end

local function passiveList(build, guide, level)
	local tree, spec = build.spec.tree, build.spec
	local inGuide, planned, unknown, unresolved = {}, {}, 0, arr {}
	for i, p in ipairs(guide.passives or {}) do
		local node = findPassive(tree, guide, i)
		if not node then
			unknown = unknown + 1
			unresolved[#unresolved + 1] = tostring(p.id or i)
		else
			inGuide[node.id] = true
			if within(p.level_interval, level) then
				planned[#planned + 1] = { node = node, step = tonumber((p.additional_text or ""):match("Allocation Step #(%d+)")) or i }
			end
		end
	end
	local taken, nextList = 0, arr {}
	for _, entry in ipairs(planned) do
		if spec.allocNodes[entry.node.id] then
			taken = taken + 1
		elseif #nextList < 8 then
			local stats = arr {}
			for _, s in ipairs(entry.node.stats or {}) do stats[#stats + 1] = (StripEscapes(s)) end
			nextList[#nextList + 1] = { name = entry.node.name, stats = stats, step = entry.step, notable = (entry.node.isNotable or entry.node.isKeystone) and true or false }
		end
	end
	-- Lo que tiene el personaje y la guía no pide: primero los notables.
	local extra = {}
	for id, node in pairs(spec.allocNodes) do
		if not inGuide[id] and node.name and node.name ~= "" and node.type ~= "ClassStart" and node.type ~= "AscendClassStart" then
			extra[#extra + 1] = node
		end
	end
	table.sort(extra, function(a, b)
		local na, nb = a.type == "Notable" or a.type == "Keystone", b.type == "Notable" or b.type == "Keystone"
		if na ~= nb then return na end
		return a.id < b.id
	end)
	local names = arr {}
	for i = 1, math.min(10, #extra) do names[i] = extra[i].name end
	return { taken = taken, total = #planned, next = nextList, extra = names, unknown = unknown, unresolved = unresolved }
end

function M.run(build, p)
	local text = tostring(p.json or ""):gsub("^\239\187\191", "")
	local guide = json.decode(text)
	if type(guide) ~= "table" or type(guide.passives) ~= "table" or type(guide.skills) ~= "table" then error("No es una guía del Build Planner", 0) end
	local level = p.level or build.characterLevel
	local spec = build.spec
	local ascend = spec.tree.classes[spec.curClassId].classes[spec.curAscendClassId]
	local skills, upcoming, unknownGems = skillList(build, guide, level)
	local slots = arr {}
	for _, slot in ipairs(guide.inventory_slots or {}) do
		if slotNames[slot.inventory_id] and within(slot.level_interval, level) then
			local base, required, optional, notes = slotText(slot.additional_text, slot.unique_name)
			slots[#slots + 1] = { slot = slotNames[slot.inventory_id], base = base, unique = slot.unique_name, required = required, optional = optional, notes = notes }
		end
	end
	return {
		name = guide.name, author = guide.author, link = guide.link, ascendancy = guide.ascendancy, level = level,
		sameClass = ascend ~= nil and ascend.internalId == guide.ascendancy,
		passives = passiveList(build, guide, level), skills = skills, upcoming = upcoming, unknownGems = unknownGems, slots = slots,
	}
end

return M
