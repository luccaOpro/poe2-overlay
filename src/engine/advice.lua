-- Consejos: qué runas, propiedades y soportes mejoran a este personaje. Prueba cada uno con el cálculo de PoB
-- sobre copias; el personaje cargado queda igual.
local M = {}
local function arr(t) return setmetatable(t, { __jsontype = "array" }) end
local function num(v) return type(v) == "number" and v == v and math.abs(v) ~= math.huge and v or 0 end
local function pct(from, to) return num(from) > 0 and (num(to) / from - 1) * 100 or 0 end
local function clean(s) return (StripEscapes(tostring(s)):gsub("^%s+", ""):gsub("%s+$", "")) end

-- Una runa en un engarce libre del item puesto o, si no queda, en lugar de la última.
-- damageOf: el mismo criterio de daño que usa la comparación de items.
function M.runes(build, slotName, damageOf)
	local tab = build.itemsTab
	local slot = tab.slots[slotName or ""]
	if not slot then error("Lugar desconocido: " .. tostring(slotName), 0) end
	local worn = tab.items[slot.selItemId or 0]
	if not worn then error("No tenés nada puesto en ese lugar", 0) end
	local sockets = worn.itemSocketCount or 0
	local at
	for i = 1, sockets do if not worn.runes[i] or worn.runes[i] == "None" then at = i break end end
	local replaces = not at and sockets > 0 and worn.runes[sockets] or ""
	at = at or math.max(1, sockets)

	local calc, base = build.calcsTab:GetMiscCalculator()
	local function with(name)
		local item = new("Item"):Item(worn:BuildRaw())
		item.itemSocketCount = math.max(1, sockets)
		for i = 1, item.itemSocketCount do
			item.sockets[i] = item.sockets[i] or { color = "S", group = 0 }
			item.runes[i] = worn.runes[i] or "None"
		end
		item.runes[at] = name
		item:UpdateRunes()
		item:BuildAndParseRaw()
		return calc({ repSlotName = slotName, repItem = item })
	end
	-- la referencia también pasa por la copia: así solo cuenta la runa
	local now = with(at <= sockets and worn.runes[at] or "None")
	local d0, e0 = damageOf(now), now.TotalEHP
	local list = arr {}
	for _, rune in ipairs(tab:GetValidRunesForItem(worn)) do
		if rune.name ~= "None" and rune.name ~= replaces and not rune.isSocketBound and (rune.req or 0) <= build.characterLevel then
			local out = with(rune.name)
			local dps, ehp = pct(d0, damageOf(out)), pct(e0, out.TotalEHP)
			local gain = dps + ehp / 2
			if gain > 0.05 then
				local lines = arr {}
				for i, l in ipairs(rune.lines) do lines[i] = clean(l) end
				list[#list + 1] = { name = rune.name, type = rune.type, lines = lines, level = rune.req, dpsPct = dps, ehpPct = ehp, gain = gain }
			end
		end
	end
	table.sort(list, function(a, b) if a.gain ~= b.gain then return a.gain > b.gain end return a.name < b.name end)
	return { sockets = sockets, replaces = replaces, list = list }
end

local function damage(out) return out.Minion and num(out.Minion.CombinedDPS) > 0 and out.Minion.CombinedDPS or num(out.CombinedDPS) end

-- Cuánto suma cada soporte a una habilidad: los puestos (sacándolos) y los que faltan (agregándolos).
-- Dos de la misma familia no se suman: el nuevo se prueba en lugar del que ya está.
function M.supports(build, index, recalc)
	local tab = build.skillsTab
	local group = tab.socketGroupList[index or 0]
	if not group then error("Esa habilidad no existe", 0) end
	local main = build.mainSocketGroup
	local result
	if main ~= index then build.mainSocketGroup = index recalc() end
	local ok, err = pcall(function()
		local calc, base = build.calcsTab:GetMiscCalculator()
		local fast = { nodeAlloc = true, requirementsItems = true, requirementsGems = true, skipEHP = true }
		local d0 = damage(base)
		if d0 <= 0 then error("Esa habilidad no hace daño por sí sola", 0) end
		local gems, shown = group.gemList, group.displayGemList
		local current, have, families = arr {}, {}, {}
		for i, gem in ipairs(gems) do
			local effect = gem.gemData and gem.gemData.grantedEffect
			if effect and effect.support and gem.enabled then
				gem.enabled = false
				local without = damage(calc(nil, false, fast))
				gem.enabled = true
				have[gem.gemData.name] = true
				for _, f in ipairs(effect.gemFamily or {}) do families[f] = i end
				current[#current + 1] = { name = gem.gemData.name, pct = without > 0 and pct(without, d0) or 0 }
			end
		end
		local list = arr {}
		for id, gemData in pairs(build.data.gems) do
			local effect = gemData.grantedEffect
			if effect and effect.support and not effect.legacy and not effect.fromItem and not effect.fromTree and not have[gemData.name] then
				local fits = false
				for _, skill in ipairs(group.displaySkillList or {}) do
					if calcLib.canGrantedEffectSupportActiveSkill(effect, skill) then fits = true break end
				end
				if fits then
					local at
					for _, f in ipairs(effect.gemFamily or {}) do at = at or families[f] end
					local old = at and gems[at]
					at = at or #gems + 1
					gems[at] = { level = 1, quality = 0, count = 1, enabled = true, enableGlobal1 = true, enableGlobal2 = true, gemId = gemData.id,
						nameSpec = gemData.name, skillId = gemData.grantedEffectId, gemData = gemData, corrupted = false, corruptLevel = 0 }
					local fine, out = pcall(calc, nil, false, fast)
					gems[at] = old
					local gain = fine and pct(d0, damage(out)) or 0
					if gain > 0.05 then
						list[#list + 1] = { name = gemData.name, pct = gain, tier = gemData.Tier or 1, lineage = effect.isLineage and true or false, replaces = old and old.gemData.name or "" }
					end
				end
			end
		end
		group.displayGemList = shown
		table.sort(list, function(a, b) if a.pct ~= b.pct then return a.pct > b.pct end return a.name < b.name end)
		table.sort(current, function(a, b) return a.pct > b.pct end)
		result = { damage = d0, free = #current < 5, current = current, list = list }
	end)
	if main ~= index then build.mainSocketGroup = main recalc() end
	if not ok then error(err, 0) end
	return result
end

return M
