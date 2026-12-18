-- Búsquedas para la tienda oficial. Solo arma el texto de la consulta: no hace ningún pedido a la red.
-- El host la comprime y la pone en el link que se abre en el navegador.
local buySimilar = LoadModule("Classes/CompareBuySimilar")
local tradeHelpers = LoadModule("Classes/TradeHelpers")
local M = {}

local function clean(s) return (StripEscapes(tostring(s)):gsub("^%s+", ""):gsub("%s+$", "")) end
local function arr(t) return setmetatable(t, { __jsontype = "array" }) end
local function round(v, decimals) local m = 10 ^ (decimals or 0) return math.floor(v * m + 0.5) / m end

-- Ids que la tienda conoce: no se manda ningún filtro inventado.
local pseudoText = {}
for _, cat in ipairs(tradeHelpers.getTradeStats()) do
	if cat.id == "pseudo" then
		for _, entry in ipairs(cat.entries) do pseudoText[entry.id] = entry.text end
	end
end

-- Filtros que comparten las dos búsquedas. Solo agrega lo que viene con valor.
local statusOptions = { securable = true, available = true, online = true, onlineleague = true, any = true }
local function group(query, name)
	query.filters = query.filters or {}
	query.filters[name] = query.filters[name] or { filters = {} }
	return query.filters[name].filters
end
local function range(min, max)
	if min == nil and max == nil then return nil end
	return { min = min, max = max }
end

function M.extras(query, p)
	if p.status ~= nil then
		if not statusOptions[p.status] then error("Estado de venta desconocido: " .. tostring(p.status), 0) end
		query.status = { option = p.status }
	end
	local priceMax = p.priceMax or p.maxPrice
	if p.priceMin or (priceMax and priceMax > 0) then
		group(query, "trade_filters").price = { option = p.currency, min = p.priceMin, max = priceMax }
	end
	local levelMax = p.levelMax or p.maxLevel
	if levelMax and levelMax > 0 then group(query, "req_filters").lvl = { max = levelMax } end
	if p.ilvlMin then group(query, "misc_filters").ilvl = { min = p.ilvlMin } end
	if p.qualityMin then group(query, "misc_filters").quality = { min = p.qualityMin } end
	if type(p.corrupted) == "boolean" then group(query, "misc_filters").corrupted = { option = tostring(p.corrupted) } end
	if p.mirrored == false then group(query, "misc_filters").mirrored = { option = "false" } end
	if p.sockets and p.sockets > 0 then group(query, "equipment_filters").rune_sockets = { min = p.sockets } end
end

-- Item exacto y propiedades que tiene que tener o no puede tener. Valen para todas las búsquedas.
local function choices(query, p)
	if p.type then query.type = p.type end
	if p.name then query.name = p.name:gsub("^Foulborn%s+", "") end
	local function statGroup(kind, list)
		if not list or #list == 0 then return end
		local found
		for _, g in ipairs(query.stats) do if g.type == kind then found = g break end end
		if not found then
			found = { type = kind, filters = {} }
			query.stats[#query.stats + 1] = found
		end
		for _, m in ipairs(list) do table.insert(found.filters, { id = m.id, value = range(m.min, m.max) }) end
	end
	statGroup("and", p.required)
	statGroup("not", p.blocked)
end

local function prune(query)
	for name, g in pairs(query.filters or {}) do
		if next(g.filters) == nil then query.filters[name] = nil end
	end
	if next(query.filters or {}) == nil then query.filters = nil end
end

-- Total de la pieza para los filtros pseudo de la tienda. Solo se ofrecen los que existen en su lista.
local pseudoTotals = {
	{ id = "pseudo.pseudo_total_life", names = { ["Life"] = true } },
	{ id = "pseudo.pseudo_total_mana", names = { ["Mana"] = true } },
	{ id = "pseudo.pseudo_total_energy_shield", names = { ["EnergyShield"] = true } },
	{ id = "pseudo.pseudo_total_elemental_resistance", names = { ["FireResist"] = true, ["ColdResist"] = true, ["LightningResist"] = true } },
	{ id = "pseudo.pseudo_total_chaos_resistance", names = { ["ChaosResist"] = true } },
	{ id = "pseudo.pseudo_total_resistance", names = { ["FireResist"] = true, ["ColdResist"] = true, ["LightningResist"] = true, ["ChaosResist"] = true } },
}

local function defenceList(item)
	local out = arr {}
	local function add(id, label, value, decimals)
		if value and value > 0 then out[#out + 1] = { id = id, label = label, value = round(value, decimals) } end
	end
	local armour, weapon = item.armourData, item.weaponData and item.weaponData[1]
	if armour and item.base and item.base.armour then
		add("ar", "Armour", armour.Armour)
		add("ev", "Evasion", armour.Evasion)
		add("es", "Energy Shield", armour.EnergyShield)
		add("ward", "Runic Ward", armour.Ward)
		add("block", "Block", armour.BlockChance)
	end
	if weapon then
		add("dps", "Damage per second", weapon.TotalDPS, 1)
		add("pdps", "Physical DPS", weapon.PhysicalDPS, 1)
		add("edps", "Elemental DPS", weapon.ElementalDPS, 1)
		add("crit", "Critical Hit Chance", weapon.CritChance, 2)
		add("aps", "Attacks per Second", weapon.AttackRate, 2)
	end
	return out
end

-- Las líneas de runa guardan listas de mods con referencias circulares y copyTable de PoB no las aguanta.
-- Para armar el filtro alcanza con el texto, así que se copian sin esas listas.
local function plainLines(list)
	local out = {}
	for i, line in ipairs(list or {}) do
		out[i] = {}
		for k, v in pairs(line) do
			if k ~= "modList" and k ~= "bondedModList" then out[i][k] = v end
		end
	end
	return out
end

-- Todo lo que se puede filtrar en la tienda para este item, con los valores del propio item.
function M.filters(item, slotName)
	if not (item.modList or item.slotModList) then item:BuildModList() end
	local id, label = tradeHelpers.getTradeCategory(slotName, item), tradeHelpers.getTradeCategoryLabel(slotName, item)
	local entries = buySimilar.addModEntries(item, {
		{ list = plainLines(item.enchantModLines), type = "enchant" },
		{ list = plainLines(item.implicitModLines), type = "implicit" },
		{ list = plainLines(item.runeModLines), type = "rune" },
		{ list = plainLines(item.explicitModLines), type = "explicit" },
	})
	local mods, unsupported = arr {}, arr {}
	for _, e in ipairs(entries) do
		local lines = {}
		for i, l in ipairs(e.formattedLines) do lines[i] = clean(l) end
		local text = table.concat(lines, " / ")
		if #e.tradeIds == 0 then
			unsupported[#unsupported + 1] = text
		else
			mods[#mods + 1] = { key = e.type .. #mods, text = text, kind = e.type, ids = arr { unpack(e.tradeIds) }, value = e.value, invert = e.invert and true or false, isOption = e.isOption and true or false }
		end
	end
	local list = item.modList or item.slotModList[1]
	for _, def in ipairs(pseudoTotals) do
		local total = 0
		for _, mod in ipairs(list) do
			-- sin condiciones ni banderas: solo lo que cuenta siempre
			if mod.type == "BASE" and not mod[1] and mod.flags == 0 and def.names[mod.name] then total = total + mod.value end
		end
		if total > 0 and pseudoText[def.id] then
			mods[#mods + 1] = { key = "pseudo" .. #mods, text = (pseudoText[def.id]:gsub("#", tostring(total))), kind = "pseudo", ids = arr { def.id }, value = total, invert = false, isOption = false }
		end
	end
	return {
		item = { name = clean(item.title or item.name), base = item.baseName, rarity = item.rarity, level = item.requirements and item.requirements.level,
			ilvl = item.itemLevel, quality = item.quality, sockets = item.itemSocketCount or #item.sockets, corrupted = item.corrupted and true or false },
		category = { id = id, label = label },
		mods = mods, defences = defenceList(item), unsupported = unsupported,
	}
end

local rarities = { nonunique = true, unique = true, rare = true, magic = true, normal = true }

-- Consulta con exactamente los filtros que eligió el jugador.
function M.search(item, slotName, p)
	local query = { status = { option = "securable" }, stats = { { type = "and", filters = {} } } }
	if p.rarity and p.rarity ~= "any" then
		if not rarities[p.rarity] then error("Rareza desconocida: " .. tostring(p.rarity), 0) end
		group(query, "type_filters").rarity = { option = p.rarity }
	end
	if p.category then
		local id = tradeHelpers.getTradeCategory(slotName, item)
		if id then group(query, "type_filters").category = { option = id } end
	end
	if p.rarity == "unique" and p.name ~= false and (item.rarity == "UNIQUE" or item.rarity == "RELIC") then
		query.name = (item.title or item.name):gsub("^Foulborn%s+", "")
		if item.foulborn then group(query, "misc_filters").foulborn_item = { option = "true" } end
	end
	if p.base then query.type = item.baseName end
	for _, d in ipairs(p.defences or {}) do
		if d.min or d.max then group(query, "equipment_filters")[d.id] = range(d.min, d.max) end
	end

	-- Igual que buildURL de PoB: con invert se intercambian min y max y se niegan.
	local function filterFor(m, id)
		local value = range(m.min, m.max)
		if m.isOption then
			local v = m.min or m.max
			value = v and { min = v, max = v }
		elseif value and m.invert then
			value = { min = value.max and -value.max, max = value.min and -value.min }
		end
		return { id = id, value = value }
	end
	local chosen, singles, filters = 0, {}, {}
	for _, m in ipairs(p.mods or {}) do
		local ids = m.ids or {}
		if #ids > 0 then chosen = chosen + 1 end
		if #ids == 1 then
			singles[#singles + 1] = filterFor(m, ids[1])
		elseif #ids > 1 and not p.count then
			-- ambiguo: alcanza con que cumpla una de las lecturas
			local any = { type = "count", value = { min = 1 }, filters = {} }
			for _, id in ipairs(ids) do any.filters[#any.filters + 1] = filterFor(m, id) end
			query.stats[#query.stats + 1] = any
		end
		for _, id in ipairs(ids) do filters[#filters + 1] = filterFor(m, id) end
	end
	if p.count and chosen > 0 then
		if p.count < 1 then error("La cantidad de propiedades tiene que ser 1 o más", 0) end
		-- "al menos N": todas las lecturas de todas las propiedades elegidas en un solo grupo
		query.stats[#query.stats + 1] = { type = "count", value = { min = math.min(p.count, chosen) }, filters = filters }
	else
		query.stats[1].filters = singles
	end
	choices(query, p)
	if p.name then group(query, "type_filters").rarity = nil end
	M.extras(query, p)
	prune(query)
	return query
end

-- Items parecidos: mismas propiedades, con al menos `ratio` de cada valor (0.8 = 80 %).
function M.similar(item, slotName, ratio)
	local query = { status = { option = "securable" }, stats = { { type = "and", filters = {} } } }
	if item.rarity == "UNIQUE" or item.rarity == "RELIC" then
		query.name = (item.title or item.name):gsub("^Foulborn%s+", "")
		query.type = item.baseName
	else
		local category = tradeHelpers.getTradeCategory(slotName, item)
		if category then query.filters = { type_filters = { filters = { category = { option = category } } } } end
	end
	local entries = buySimilar.addModEntries(item, {
		{ list = item.implicitModLines, type = "implicit" },
		{ list = item.explicitModLines, type = "explicit" },
	})
	local used, skipped = 0, 0
	for _, e in ipairs(entries) do
		local value
		if e.isOption then
			value = { min = e.value, max = e.value }
		elseif e.value then
			local v = e.value > 0 and math.floor(e.value * ratio * 10) / 10 or e.value
			value = e.invert and { max = -v } or { min = v }
		end
		if #e.tradeIds == 1 then
			table.insert(query.stats[1].filters, { id = e.tradeIds[1], value = value })
		elseif #e.tradeIds > 1 then
			local any = { type = "count", value = { min = 1 }, filters = {} }
			for _, id in ipairs(e.tradeIds) do table.insert(any.filters, { id = id, value = value }) end
			table.insert(query.stats, any)
		end
		if #e.tradeIds > 0 then used = used + 1 else skipped = skipped + 1 end
	end
	return query, used, skipped
end

local generator
local function newGenerator(tab)
	generator = generator or new("TradeQueryGenerator"):TradeQueryGenerator(tab.tradeQuery)
	return generator
end

-- Lo que el generador mira como item puesto: el real, o uno vacío de la base pedida.
local function wornAs(tab, slotName, baseName)
	local slot = tab.slots[slotName]
	if not slot then error("Lugar desconocido: " .. tostring(slotName), 0) end
	if not baseName then return tab.items[slot.selItemId], tab end
	if not data.itemBasesByName[baseName] then error("No conocemos la base " .. tostring(baseName), 0) end
	local item = new("Item"):Item("Rarity: RARE\nBase\n" .. baseName)
	return item, setmetatable({ items = { [slot.selItemId] = item } }, { __index = tab })
end

-- El peso de cada propiedad según cuánto mejora a este personaje. Es lo lento: se guarda una lista por lugar mientras nada cambie.
local known, knownFor = {}, nil
local function weighted(build, slotName, p, revision)
	local statWeights = M.weights(p.weights)
	if not revision or knownFor ~= revision then known, knownFor = {}, revision end
	local key = { slotName, p.type or "", tostring(p.corrupted), tostring(p.runes) }
	for _, w in ipairs(statWeights) do key[#key + 1] = w.stat .. "=" .. w.weightMult end
	key = table.concat(key, "|")
	local have = known[key]
	if have and have.message then error(have.message, 0) end
	if have then return copyTable(have.query), have.mods end

	local tab = build.itemsTab
	local _, seen = wornAs(tab, slotName, p.type)
	local slot = tab.slots[slotName]
	local gen = newGenerator(tab)
	gen.tradeTypeIndex = 1
	local query, message
	gen.requesterCallback = function(_, q, err) query, message = q, err end
	local openPopup, closePopup = main.OpenPopup, main.ClosePopup
	main.OpenPopup, main.ClosePopup = function() return {} end, function() end
	local ok, err = pcall(function()
		gen.itemsTab = seen
		gen.calcContext = {}
		gen:StartQuery(slot, {
			statWeights = statWeights,
			includeMirrored = true, includeCorrupted = p.corrupted ~= false, includeRunes = p.runes == true,
			jewelType = "Base", requiredMods = {}, blockedMods = {},
		})
		gen.itemsTab = tab -- el mínimo de la búsqueda sale de lo que llevás puesto
		local co = gen.calcContext.co
		if not co then error("La tienda no permite buscar mejoras para ese lugar", 0) end
		while coroutine.status(co) ~= "dead" do
			local fine, why = coroutine.resume(co, gen)
			if not fine then error(why, 0) end
			if attend then attend() end
		end
		gen.calcContext.co = nil
		gen:FinishQuery()
	end)
	local found = gen.modWeights
	gen.itemsTab, gen.queryTab, gen.calcContext = nil, nil, {} -- que no retenga el personaje anterior
	main.OpenPopup, main.ClosePopup = openPopup, closePopup
	if not ok then error(err, 0) end
	-- el generador avisa en inglés cuando ninguna propiedad mejora lo elegido
	if message then
		message = message:find("no mods") and "Ninguna propiedad de este lugar mejora lo que elegiste. Probá con otras estadísticas." or message
		known[key] = { message = message }
		error(message, 0)
	end
	known[key] = { query = copyTable(query), mods = found }
	return query, found
end

-- Las propiedades que más suman en un lugar, de mayor a menor. gain: 100 es la mejor.
function M.topMods(build, slotName, p, revision)
	local _, found = weighted(build, slotName, p, revision)
	local texts = {}
	for _, m in ipairs(M.modList(build, slotName, p.type)) do texts[m.id] = m end
	local out, best = arr {}, found[1] and found[1].meanStatDiff or 1
	for _, w in ipairs(found) do
		local m = texts[w.tradeModId]
		if m and m.kind == "explicit" and w.meanStatDiff > 0 then
			out[#out + 1] = { id = m.id, text = m.text, kind = m.kind, value = round(w.meanStatDiff / w.weight, 2), gain = round(w.meanStatDiff / best * 100, 1) }
		end
	end
	return out
end

-- Estimación relativa: compara tres propiedades explícitas típicas con el
-- umbral de la pieza equipada que calcula el generador de la tienda de PoB.
-- No supone que exista una oferta que las combine ni predice su precio.
function M.priority(build, slotName, p, revision)
    local query, found = weighted(build, slotName, p, revision)
    local current
    for _, group in ipairs(query.stats) do
        if group.type == "weight" then current = group.value and group.value.min end
    end
    if type(current) ~= "number" then error("Falta el umbral de PoB", 0) end
    local mods = {}
    for _, m in ipairs(M.modList(build, slotName, p.type)) do
        if m.kind == "explicit" then mods[m.id] = m.text end
    end
    local seen, best, total = {}, arr {}, 0
    for _, w in ipairs(found) do
        local label = mods[w.tradeModId]
        if label and not seen[label] and w.meanStatDiff > 0 then
            seen[label] = true
            best[#best + 1] = label
            total = total + w.meanStatDiff
            if #best == 3 then break end
        end
    end
    if #best == 0 then error("Sin propiedades para este objetivo", 0) end
    return { slot = slotName, mods = best, threshold = current, potential = total, margin = total - current }
end

-- La tienda acepta hasta 200 puntos por búsqueda (cuentas de PoB: 62 fijos, 4 por propiedad, 3 por filtro).
-- Si lo que se exige no entra, salen las propiedades que menos pesan.
local function trim(query)
	local weights, cost = nil, 62
	for _, g in ipairs(query.stats) do
		if g.type == "weight" then weights = g.filters else cost = cost + 4 * #g.filters + (g.type == "count" and 4 or 0) end
	end
	for name, g in pairs(query.filters or {}) do
		if name ~= "type_filters" then for _ in pairs(g.filters) do cost = cost + 3 end end
	end
	if query.type then cost = cost + 2 end
	if query.name then cost = cost + 2 end
	for i = #weights, math.max(1, math.floor((196 - cost) / 4)) + 1, -1 do weights[i] = nil end
end

-- Le agrega a una búsqueda los pesos del personaje, para que salga ordenada por la suma. Si el lugar no tiene nada que pesar, queda igual.
-- Sin una base elegida también pide que el personaje pueda usar el item.
function M.addSum(build, query, slotName, p, revision)
	if query.name then return end
	local fine, from = pcall(weighted, build, slotName, p, revision)
	if not fine then return end
	for _, g in ipairs(from.stats) do
		if g.type == "weight" and #g.filters > 0 then
			g.value = { min = 0 } -- sin piso: el orden ya deja lo mejor arriba
			query.stats[#query.stats + 1] = g
			if not query.type then
				local req, out = group(query, "req_filters"), build.calcsTab.mainOutput
				for id, stat in pairs { str = "Str", dex = "Dex", int = "Int" } do
					if type(out[stat]) == "number" then req[id] = { max = math.floor(out[stat]) } end
				end
			end
			trim(query)
			return
		end
	end
end

-- Mejoras para un lugar: el generador de PoB pesa cada propiedad según cuánto mejora a este personaje.
function M.upgrades(build, slotName, p, revision)
	if p.unweighted then
		local item = wornAs(build.itemsTab, slotName, p.type)
		if not item then
			local base = M.baseList(build, slotName).bases[1]
			if not base then error("No hay una base para este lugar.", 0) end
			item = M.guideItem({ slot = slotName, base = base.name })
		end
		p.category = true
		return M.search(item, slotName, p)
	end
	local query = weighted(build, slotName, p, revision)
	if p.name then group(query, "type_filters").rarity = nil end
	choices(query, p)
	M.extras(query, p)
	for _, m in ipairs(p.requiredMods or {}) do
		local ids = m.ids or { m.id }
		local value = m.min and { min = m.min } or nil
		if #ids == 1 then
			for _, g in ipairs(query.stats) do
				if g.type == "and" then
					table.insert(g.filters, { id = ids[1], value = value })
					break
				end
			end
		else
			-- ambiguo: alcanza con que cumpla una de las lecturas
			local any = { type = "count", value = { min = 1 }, filters = {} }
			for _, id in ipairs(ids) do table.insert(any.filters, { id = id, value = value }) end
			table.insert(query.stats, any)
		end
	end
	trim(query)
	return query
end

-- Propiedades que existen para un lugar (o una base), como las ofrece PoB en "Required Stats".
local ignoredPseudo = { "lake", "pseudo_lake", "pseudo_logbook", "pseudo_temple", "pseudo_map", "pseudo_ritual" }
function M.modList(build, slotName, baseName)
	local item = wornAs(build.itemsTab, slotName, baseName)
	local _, category = tradeHelpers.getTradeCategory(slotName, item)
	if category == "Jewel" then category = "BaseJewel" end
	local out, seen = arr {}, {}
	if category then
		local modData = newGenerator(build.itemsTab).modData
		for _, kind in ipairs { "Explicit", "Implicit", "Corrupted" } do
			for _, m in pairs(modData[kind]) do
				local id = m.tradeMod.id
				if m[category] ~= nil and not seen[id] then
					seen[id] = true
					out[#out + 1] = { id = id, text = clean(m.tradeMod.text), kind = kind:lower() }
				end
			end
		end
	end
	for id, text in pairs(pseudoText) do
		local skip = false
		for _, prefix in ipairs(ignoredPseudo) do skip = skip or id:sub(8, 7 + #prefix) == prefix end
		if not skip then out[#out + 1] = { id = id, text = clean(text), kind = "pseudo" } end
	end
	local order = { explicit = 1, implicit = 2, corrupted = 3, pseudo = 4 }
	table.sort(out, function(a, b)
		if a.kind ~= b.kind then return order[a.kind] < order[b.kind] end
		if a.text ~= b.text then return a.text < b.text end
		return a.id < b.id
	end)
	return out
end

-- Lo que entra en un lugar según PoB. En la mano secundaria se suman escudos, focos y aljabas aunque el arma de ahora no los permita.
local offhand = { Shield = true, Focus = true, Quiver = true, Buckler = true }
function M.baseList(build, slotName)
	local tab = build.itemsTab
	if not tab.slots[slotName or ""] then error("Lugar desconocido: " .. tostring(slotName), 0) end
	local function fits(name, base, rarity)
		return slotName:find("^Weapon 2") and offhand[base.type] or tab:IsItemValidForSlot({ type = base.type, base = base, baseName = name, rarity = rarity }, slotName)
	end
	local bases, uniques, seen = arr {}, arr {}, {}
	for name, list in pairs(data.itemBasesByName) do
		local base = list[1] -- hay bases distintas con el mismo nombre
		if not base.hidden and not itemLib.getRuneforgedPrefix(name) and fits(name, base, "RARE") then
			bases[#bases + 1] = { name = name, type = base.type, level = base.req and base.req.level or 1 }
		end
	end
	for _, list in pairs(data.uniques) do
		for _, text in ipairs(type(list) == "table" and list or {}) do
			local title, baseName = tostring(text):match("^%s*([^\r\n]+)\r?\n%s*([^\r\n]+)")
			baseName = baseName and baseName:gsub("%s+$", "")
			local list = baseName and data.itemBasesByName[baseName]
			local base = list and list[1]
			if base and not seen[title] and fits(baseName, base, "UNIQUE") then
				seen[title] = true
				uniques[#uniques + 1] = { name = title, base = baseName, level = base.req and base.req.level or 1 }
			end
		end
	end
	table.sort(bases, function(a, b)
		if a.type ~= b.type then return a.type < b.type end
		if a.level ~= b.level then return a.level < b.level end
		return a.name < b.name
	end)
	table.sort(uniques, function(a, b) return a.name < b.name end)
	return { bases = bases, uniques = uniques }
end

-- Lo que ofrece PoB para pesar mejoras: la misma lista que su ventana de "Stat Weight Multipliers", en su orden.
function M.statList()
	local list = {}
	for _, e in ipairs(data.powerStatList) do
		if not e.ignoreForItems and e.label ~= "Name" then list[#list + 1] = e end
	end
	return list
end

local defaultWeights = { { stat = "FullDPS", weight = 1 }, { stat = "TotalEHP", weight = 0.5 } }

-- Pesos del jugador a las entradas completas que espera el generador de PoB (con transform y requiresEHP).
function M.weights(list)
	local byStat = {}
	for _, e in ipairs(M.statList()) do byStat[e.stat] = e end
	local out, seen = {}, {}
	for _, w in ipairs(list or defaultWeights) do
		local e = byStat[w.stat]
		if not e then error("No conocemos la estadística " .. tostring(w.stat), 0) end
		if seen[e.stat] then error(e.label .. " está repetida", 0) end
		seen[e.stat] = true
		if type(w.weight) ~= "number" or not (w.weight >= 0 and w.weight <= 1) then error("El peso de " .. e.label .. " tiene que estar entre 0 y 1", 0) end
		if w.weight > 0 then out[#out + 1] = { label = e.label, stat = e.stat, transform = e.transform, requiresEHP = e.requiresEHP, weightMult = w.weight } end
	end
	if #out == 0 then error("Elegí al menos una estadística con peso mayor que 0", 0) end
	return out
end

-- Las líneas de la guía son textos de la propia tienda: se comparan sin números, signos ni "(local)".
-- Devuelve el texto parejo, si era local y el primer número (el extremo bajo si es un rango).
local function normal(text)
	local t, lcl, value = text:lower(), false, nil
	t = t:gsub("%s*%(local%)%s*$", function() lcl = true return "" end)
	t = t:gsub("%((%-?%d+%.?%d*)%-%-?%d+%.?%d*%)", "%1")
	t = t:gsub("[+-]?%d+%.?%d*", function(n) value = value or tonumber(n) return "#" end)
	t = t:gsub("[+-]#", "#"):gsub(" total to ", " total "):gsub("%s+", " ")
	return t, lcl, value
end

local siteIndex
local function index()
	if siteIndex then return siteIndex end
	siteIndex = {}
	for _, cat in ipairs(tradeHelpers.getTradeStats()) do
		local byText = {}
		for _, entry in ipairs(cat.entries) do
			if not entry.id:find("|", 1, true) then
				local key, lcl = normal(entry.text)
				key = lcl and key .. "|local" or key
				byText[key] = byText[key] or {}
				table.insert(byText[key], entry.id)
			end
		end
		siteIndex[cat.id] = byText
	end
	return siteIndex
end

-- Algunas líneas vienen con el nombre interno de la propiedad en vez del texto.
local rawStats = {
	["local_energy_shield"] = "# to maximum Energy Shield (Local)",
	["local_energy_shield_+%"] = "#% increased Energy Shield (Local)",
	["local_flask_recovery_speed_+%"] = "#% increased Recovery rate (Local)",
	["local_flask_gain_X_charges_every_minute"] = "Gains # Charges per Second (Local)",
}
local weaponFilters = {
	["physical dps"] = { id = "pdps", label = "Physical DPS" }, ["elemental dps"] = { id = "edps", label = "Elemental DPS" },
	["damage per second"] = { id = "dps", label = "Damage per second" }, ["total dps"] = { id = "dps", label = "Damage per second" },
	["critical hit chance"] = { id = "crit", label = "Critical Hit Chance" }, ["attacks per second"] = { id = "aps", label = "Attacks per Second" },
}
-- Si la línea no dice dónde, se busca primero entre las propiedades comunes.
local searchOrder = { "explicit", "implicit", "desecrated", "rune", "enchant" }

local function mapLine(line)
	local filter = line:lower():match("^weapon filters%s+(.-)%s*$")
	if filter then return nil, weaponFilters[filter] end
	local pseudo = line:match("^[Pp]seudo%s+(.+)$")
	local named = rawStats[(line:gsub("%s*%([Ll]ocal%)$", ""))]
	local text = pseudo or named or line
	local idx, invert = index(), false
	-- la tienda solo tiene "increased" y "more": lo que dice "reduced" o "less" es el mismo filtro con el valor negado
	for _, form in ipairs { text, (text:gsub("%f[%a]reduced%f[%A]", "increased"):gsub("%f[%a]less%f[%A]", "more")) } do
		local key, lcl, value = normal(form)
		for _, cat in ipairs(pseudo and { "pseudo" } or searchOrder) do
			-- la tienda a veces no separa la versión local: entonces vale la general
			local ids = idx[cat][lcl and key .. "|local" or key] or (lcl and idx[cat][key] or nil)
			if ids then return { kind = cat, ids = ids, value = value, invert = invert, text = named } end
		end
		invert = true
	end
end

local uniqueBases
local function uniqueBaseOf(name)
	if not uniqueBases then
		uniqueBases = {}
		for _, list in pairs(data.uniques) do
			for _, text in ipairs(list) do
				local title, base = tostring(text):match("^%s*([^\r\n]+)\r?\n%s*([^\r\n]+)")
				if title then uniqueBases[title] = uniqueBases[title] or (base:gsub("%s+$", "")) end
			end
		end
	end
	return uniqueBases[name]
end

-- La guía puede traer una base con prefijo ("Runemastered Ironhead Spear"): la tienda busca la de siempre.
local function realBase(name)
	if not name or name == "" then return nil end
	local prefix = itemLib.getRuneforgedPrefix(name)
	local plain = prefix and name:sub(#prefix + 2) or name
	return data.itemBasesByName[plain] and plain or nil
end

-- Un item sin propiedades que alcanza para la categoría, la base y el nombre. Sin base conocida queda un stand-in.
function M.guideItem(g)
	if type(g.slot) ~= "string" then error("Falta el lugar de la guía", 0) end
	local unique = g.unique ~= "" and g.unique or nil
	local base = realBase(unique and uniqueBaseOf(unique)) or realBase(g.base)
	if base then
		local item = new("Item"):Item("Rarity: " .. (unique and "UNIQUE" or "RARE") .. "\n" .. (unique or "Guía") .. "\n" .. base)
		if item.base then return item end
	end
	return { rarity = unique and "UNIQUE" or "RARE", title = unique, name = unique }
end

-- La guía a veces pone un frasco de maná en el primer lugar: la tienda separa vida y maná por el lugar.
function M.guideSlot(g)
	local base = g.base or ""
	if g.slot:find("^Flask") then return base:find("Mana") and "Flask 2" or "Flask 1" end
	return g.slot
end

-- Los filtros que pide la guía para un lugar, con la misma forma que M.filters.
function M.guideFilters(g)
	local item, slot = M.guideItem(g), M.guideSlot(g)
	local mods, defences, unsupported = arr {}, arr {}, arr {}
	local function add(list, required)
		for _, line in ipairs(list or {}) do
			local found, filter = mapLine(line)
			if found then
				mods[#mods + 1] = { key = "guide" .. #mods, text = found.text or line, kind = found.kind, ids = arr { unpack(found.ids) }, value = found.value, invert = found.invert, isOption = false, required = required }
			elseif filter then
				defences[#defences + 1] = { id = filter.id, label = filter.label, required = required }
			else
				unsupported[#unsupported + 1] = line
			end
		end
	end
	add(g.required, true)
	add(g.optional, false)
	return {
		item = { name = (item.rarity == "UNIQUE" and item.title or item.baseName) or "", base = item.baseName, rarity = item.rarity },
		category = { id = tradeHelpers.getTradeCategory(slot, item), label = tradeHelpers.getTradeCategoryLabel(slot, item) },
		mods = mods, defences = defences, unsupported = unsupported, guide = true,
	}
end

-- La base exacta importa en armas, frascos y charms. En armadura y joyas la guía da un ejemplo: conviene mirar cualquiera.
local anyBase = { Helmet = true, ["Body Armour"] = true, Gloves = true, Boots = true, Belt = true, Amulet = true, ["Ring 1"] = true, ["Ring 2"] = true, ["Ring 3"] = true }

-- Una pieza de la guía como favorito del market del juego, ordenada por la suma. Lo obligatorio va activado y lo opcional
-- apagado, para que el jugador lo tilde. En un único alcanza con el nombre. Devuelve nil si no hay nada que filtrar.
function M.marketSave(build, g, revision)
	local f = M.guideFilters(g)
	local unique = f.item.rarity == "UNIQUE"
	local filters, seen = arr {}, {}
	for _, m in ipairs(f.mods) do
		local id = m.ids[1]
		if id and not seen[id] then
			seen[id] = true
			local value
			if type(m.value) == "number" then value = m.invert and { max = -m.value } or { min = m.value } end
			filters[#filters + 1] = { id = id, value = value, disabled = unique or not m.required }
		end
	end
	if g.mapping and g.slot=="Charm 1" and (g.base=="Thawing Charm" or g.base=="Staunching Charm" or g.base=="Stone Charm") then
		return { status={option="securable"}, type=g.base, stats=arr { {type="and",filters=arr {}} } }
	end
	if not unique and #filters == 0 and not anyBase[g.slot] and not g.slot:find("^Weapon") then return nil end
	local query = { status = { option = "securable" }, stats = arr { { type = "and", filters = filters } } }
	if unique then
		query.name, query.type = f.item.name, f.item.base
		return query
	end
	if f.category.id then group(query, "type_filters").category = { option = f.category.id } end
	group(query, "type_filters").rarity = { option = "nonunique" }
	if not anyBase[g.slot] then query.type = f.item.base end
	group(query, "req_filters").lvl = { max = build.characterLevel }
	if not g.mapping then M.addSum(build, query, M.guideSlot(g), { type = query.type, weights = g.weights }, revision) end
	return query
end

return M
