-- Órdenes que entiende el motor. Entra y sale JSON, una línea por mensaje.
local json = require("dkjson")
local api = {}
local build

local function clean(s) return s and (StripEscapes(tostring(s)):gsub("^%s+", ""):gsub("%s+$", "")) or nil end
local function num(v)
	if type(v) ~= "number" or v ~= v or v == math.huge or v == -math.huge then return nil end
	return v
end
local elements = { "Fire", "Cold", "Lightning", "Chaos" }
local function resistCap(out, elem)
	-- PoB publica lo que falta al máximo incluso cuando la resistencia está por debajo.
	local resist, missing = num(out[elem .. "Resist"]), num(out["Missing" .. elem .. "Resist"])
	local total, over = num(out[elem .. "ResistTotal"]), num(out[elem .. "ResistOverCap"])
	if over and over > 0 and total then return total - over end
	if resist and missing then return resist + missing end
end
local function arr(t) return setmetatable(t, { __jsontype = "array" }) end
local function need() if not build then error("No hay personaje cargado", 0) end end
local function checkPrompt()
	if __mainObject__.promptMsg then
		local msg = clean(__mainObject__.promptMsg)
		__mainObject__.promptMsg = nil
		error(msg, 0)
	end
end
local character, loads = "", 0
-- Todo lo que cambia un cálculo: mientras sea igual, los pesos ya calculados sirven, aunque se vuelva a importar.
-- La experiencia sube todo el tiempo y no cambia nada; el nivel va aparte en el mismo texto.
local function remember(text, stable)
	loads = loads + 1
	character = stable and text:gsub('"experience"%s*:%s*%d+', "") or tostring(loads)
end
local function stamp()
	local t = { character, build.mainSocketGroup, build.configTab.varControls["resistancePenalty"].selIndex }
	for _, g in ipairs(build.skillsTab.socketGroupList) do t[#t + 1] = g.includeInFullDPS and "1" or "0" end
	return table.concat(t, "|")
end
local function recalc()
	build.buildFlag = true
	quiet(build)
	runCallback("OnFrame")
	checkPrompt()
end

local function parseItem(text)
	text = text:gsub("\r", "")
	local ok, item = pcall(function() return new("Item"):Item(text) end)
	if not ok or not item or not item.base then return nil end
	return item
end

local function modLines(list)
	local out = arr {}
	for _, m in ipairs(list or {}) do
		if m.line and m.line ~= "" then out[#out + 1] = clean(m.line) end
	end
	return out
end

local function describe(item)
	return {
		name = clean(item.title and (item.title .. ", " .. (item.baseName or "")) or item.name),
		title = clean(item.title), base = item.baseName, rarity = item.rarity, type = item.type,
		quality = item.quality, level = item.requirements and item.requirements.level,
		enchants = modLines(item.enchantModLines), runes = modLines(item.runeModLines),
		implicits = modLines(item.implicitModLines), explicits = modLines(item.explicitModLines),
	}
end

-- PoB devuelve texto con colores; el color dice si el cambio conviene.
local function diffLines(list, actor, base, out)
	local rec, lines = {}, arr {}
	build:CompareStatList({ AddLine = function(_, _, s) rec[#rec + 1] = s end }, list, actor, base, out, "#")
	for _, s in ipairs(rec) do
		if s ~= "#" then
			local value, label, pct = clean(s):match("^(%S+) (.-) %(([%+%-][%d%.,]+)%%%)$")
			if not value then value, label = clean(s):match("^(%S+) (.+)$") end
			lines[#lines + 1] = { value = value, label = label, pct = pct, good = s:sub(1, #colorCodes.POSITIVE) == colorCodes.POSITIVE }
		end
	end
	return lines
end

local function pct(a, b)
	a, b = num(a), num(b)
	if not a or not b or a == 0 then return nil end
	return (b / a - 1) * 100
end
-- Con algún grupo marcado PoB suma Full DPS (esbirros incluidos); sin marcar, importa la habilidad principal.
local function fullDpsOn()
	for _, g in ipairs(build.skillsTab.socketGroupList) do
		if g.includeInFullDPS then return true end
	end
	return false
end
local function damageOf(o)
	if fullDpsOn() then return num(o.FullDPS) or 0, "total" end
	if o.Minion and (num(o.Minion.CombinedDPS) or 0) > 0 then return o.Minion.CombinedDPS, "minion" end
	return num(o.CombinedDPS) or 0, "skill"
end

-- Penalización de resistencias por acto. true = la estimó el motor, no la eligió el jugador.
local actAuto = false
local function actControl() return build.configTab.varControls["resistancePenalty"] end

-- Lo que el jugador ya había elegido para este personaje, todo en un solo recálculo:
-- mainSkill y fullDps van por nombre; lo que ya no existe se ignora.
local function applyChoices(p, act)
	local list, dirty = build.skillsTab.socketGroupList, false
	if act and act ~= actControl().selIndex then actControl():SetSel(act) dirty = true end
	local want, first, count, main = {}, nil, 0, nil
	for _, label in ipairs(p.fullDps or {}) do want[label] = true end
	for i, g in ipairs(list) do
		local label = clean(g.displayLabel or g.label)
		if p.mainSkill and label == p.mainSkill then main = main or i end
		if label and want[label] then first = first or i count = count + 1 end
	end
	if main and main ~= build.mainSocketGroup then build.mainSocketGroup = main dirty = true end
	if count > 1 then
		local current = list[build.mainSocketGroup]
		for _, g in ipairs(list) do g.includeInFullDPS = want[clean(g.displayLabel or g.label) or ""] or false end
		if not (current and current.includeInFullDPS) then build.mainSocketGroup = first end
		dirty = true
	end
	if dirty then recalc() end
end

local function checkAct(act)
	if act ~= nil and (type(act) ~= "number" or act < 1 or act > #actControl().list or act % 1 ~= 0) then build = nil error("Acto inválido", 0) end
end

function api.ping() return { version = launch.versionNumber } end

function api.load(p)
	actAuto = false
	build = nil
	if GlobalCache and GlobalCache.cachedData then wipeGlobalCache() end
	remember(p.xml or "", false)
	main:SetMode("BUILD", false, p.name or "build", p.xml)
	runCallback("OnFrame")
	checkPrompt()
	build = main.modes.BUILD
	if not build.calcsTab or not build.calcsTab.mainOutput then build = nil error("PoB no pudo abrir la build", 0) end
	checkAct(p.act)
	applyChoices(p, p.act)
	return api.state()
end

-- Personaje tal como lo entrega GGG. Lo importa el código de PoB, igual que sus dos botones.
function api.loadCharacter(p)
	local data = json.decode(p.json)
	data = data and (data.character or data)
	if type(data) ~= "table" or not data.equipment or not data.passives then error("No es un personaje importado", 0) end
	build = nil
	if GlobalCache and GlobalCache.cachedData then wipeGlobalCache() end
	remember(p.json, true)
	main:SetMode("BUILD", false, data.name or "Personaje")
	runCallback("OnFrame")
	checkPrompt()
	build = main.modes.BUILD
	local ok, err = pcall(function()
		build.importTab:ImportPassiveTreeAndJewels(data)
		build.importTab:ImportItemsAndSkills(data)
		recalc()
	end)
	if not ok then build = nil error(err, 0) end
	-- PoB deja siempre el último acto (-60) porque no entiende su propia estimación ("Act 3" es texto, no número).
	checkAct(p.act)
	local act, count = p.act, #actControl().list
	actAuto = act == nil
	if actAuto then
		local n = tostring(build.Act or ""):match("^Act (%d+)$")
		act = n and math.min(tonumber(n), count) or count
	end
	applyChoices(p, act)
	local s = api.state()
	s.league = data.league
	return s
end

local slotOrder = { "Weapon 1", "Weapon 2", "Weapon 1 Swap", "Weapon 2 Swap", "Helmet", "Body Armour", "Gloves", "Boots", "Amulet", "Ring 1", "Ring 2", "Ring 3", "Belt", "Charm 1", "Charm 2", "Charm 3", "Flask 1", "Flask 2" }

function api.state()
	need()
	local tab, env = build.itemsTab, build.calcsTab.mainEnv
	local items, seen = arr {}, {}
	local function add(name, slot)
		local item = slot and tab.items[slot.selItemId or 0]
		seen[name] = true
		if item then
			local d = describe(item)
			d.slot = name
			items[#items + 1] = d
		end
	end
	for _, name in ipairs(slotOrder) do add(name, tab.slots[name]) end
	local rest = {}
	for name in pairs(tab.slots) do if not seen[name] then rest[#rest + 1] = name end end
	table.sort(rest)
	for _, name in ipairs(rest) do add(name, tab.slots[name]) end

	local skills = arr {}
	for i, g in ipairs(build.skillsTab.socketGroupList) do
		local gems = arr {}
		for _, gem in ipairs(g.gemList) do
			local effect = gem.gemData and gem.gemData.grantedEffect or gem.grantedEffect
			gems[#gems + 1] = { name = clean(gem.nameSpec ~= "" and gem.nameSpec or effect and effect.name or "?"), level = gem.level, quality = gem.quality, support = effect and effect.support and true or false, enabled = gem.enabled and true or false }
		end
		skills[#skills + 1] = { index = i, label = clean(g.displayLabel or g.label), slot = g.slot, enabled = g.enabled and true or false,
			inFullDps = g.includeInFullDPS and true or false, count = g.groupCount or 1, gems = gems }
	end

	local stats, section = arr {}, "player"
	for _, row in ipairs(build.controls.statBox.list) do
		local a, b = clean(row[1]), clean(row[2])
		if a == "Minion:" then section = "minion"
		elseif a == "Player:" then section = "player"
		elseif a and b then stats[#stats + 1] = { section = section, label = (a:gsub(":$", "")), value = b } end
	end
	local warnings = arr {}
	for _, w in ipairs(build.controls.warnings.lines or {}) do warnings[#warnings + 1] = clean(w) end
	local o = build.calcsTab.mainOutput
	local actList, options = actControl().list, arr {}
	for i, e in ipairs(actList) do options[i] = { index = i, label = e.label, value = e.val } end
	local sel = actControl().selIndex
	local act = { index = sel, value = actList[sel].val, label = actList[sel].label, auto = actAuto, options = options }
	local dps, dpsKind = damageOf(o)
	local fullDps
	if dpsKind == "total" then
		fullDps = arr {}
		for _, row in ipairs(o.SkillDPS or {}) do
			-- skillPart distingue al esbirro de su invocador, que comparten nombre
			local part = row.skillPart and row.skillPart ~= "" and clean(row.skillPart) or nil
			fullDps[#fullDps + 1] = { name = clean(row.name), part = part, dps = num(row.dps) or 0, count = row.count or 1 }
		end
	end
	local resistCaps, resistTotals = {}, {}
	for _, elem in ipairs(elements) do
		resistCaps[elem:lower()] = resistCap(o, elem)
		resistTotals[elem:lower()] = num(o[elem .. "ResistTotal"])
	end
	return {
		name = build.buildName, class = build.spec.curClassName, ascendancy = build.spec.curAscendClassName,
		level = build.characterLevel, mainSkill = build.mainSocketGroup,
		resistTotals = resistTotals, resistCaps = resistCaps,
		summary = { dps = num(dps), dpsKind = dpsKind, ehp = num(o.TotalEHP), life = num(o.Life), es = num(o.EnergyShield), mana = num(o.Mana),
			fire = num(o.FireResist), cold = num(o.ColdResist), lightning = num(o.LightningResist), chaos = num(o.ChaosResist) },
		items = items, skills = skills, fullDps = fullDps, act = act, stats = stats, warnings = warnings,
	}
end

function api.setAct(p)
	need()
	local list = actControl().list
	if type(p.act) ~= "number" or p.act < 1 or p.act > #list or p.act % 1 ~= 0 then error("Acto inválido", 0) end
	actAuto = false
	actControl():SetSel(p.act)
	recalc()
	local s = api.state()
	s.league = p.league
	return s
end

function api.setMainSkill(p)
	need()
	if not build.skillsTab.socketGroupList[p.index] then error("Esa habilidad no existe", 0) end
	build.mainSocketGroup = p.index
	recalc()
	local s = api.state()
	s.league = p.league
	return s
end

-- Marca exactamente esos grupos para el Full DPS. Lista vacía: vuelve a una sola habilidad.
function api.setFullDps(p)
	need()
	local list, want = build.skillsTab.socketGroupList, {}
	for _, i in ipairs(p.indexes or {}) do
		if type(i) ~= "number" or not list[i] then error("Esa habilidad no existe", 0) end
		want[i] = true
	end
	for i, g in ipairs(list) do g.includeInFullDPS = want[i] or false end
	if next(want) and not want[build.mainSocketGroup] then build.mainSocketGroup = p.indexes[1] end
	recalc()
	local s = api.state()
	s.league = p.league
	return s
end

-- Daño de cada grupo: calcula solo esa habilidad, con el mismo cálculo que la principal de PoB, y vuelve a la original.
function api.skillDamage()
	need()
	local original, out, calcs = build.mainSocketGroup, arr {}, build.calcsTab.calcs
	local function run(i)
		build.mainSocketGroup = i
		wipeGlobalCache()
		local env = calcs.initEnv(build, "MAIN")
		calcs.perform(env)
		return env.player.output
	end
	for i in ipairs(build.skillsTab.socketGroupList) do
		local fine, o = pcall(run, i)
		if not fine then build.mainSocketGroup = original recalc() error(o, 0) end
		local minion = o.Minion and num(o.Minion.CombinedDPS)
		out[i] = { index = i, dps = minion and minion > 0 and minion or num(o.CombinedDPS) or 0, minion = minion ~= nil and minion > 0 }
	end
	run(original)
	return { skills = out }
end

-- Líneas del cuadro de PoB tal cual, para dibujarlo igual: texto con sus códigos de color, tamaño y bloque.
-- Salen los consejos de teclado de PoB ("Tip:") y los separadores sobrantes.
local function tooltipLines(tip)
	local out, pending = arr {}, nil
	for _, l in ipairs(tip.lines) do
		if not l.text then
			if #out > 0 then pending = l.block end
		elseif not clean(l.text):find("^Tip:") then
			if pending then out[#out + 1] = { sep = true, block = pending } pending = nil end
			out[#out + 1] = { text = l.text, size = l.size, block = l.block }
		end
	end
	return out
end

local tradeModule

-- Un solo número por lugar: cuánto cambia en % cada estadística, multiplicado por el peso que le da el jugador. 0 es igual que ahora.
local function scoreOf(weights, base, out, dpsPct)
	local total, contributions = 0, arr {}
	for _, w in ipairs(weights) do
		local gain
		if w.stat == "FullDPS" then
			gain = dpsPct or 0 -- el mismo daño que muestra la app
		else
			local a = num(data.powerStatList.GetFromOutput(base, w, true)) or 0
			local b = num(data.powerStatList.GetFromOutput(out, w, true)) or 0
			gain = a ~= 0 and (b - a) / math.abs(a) * 100 or b > 0 and 100 or 0
			if w.transform then gain = -gain end -- daño recibido: menos es mejor
		end
		local points = num(gain * w.weightMult) or 0
		total = total + points
		if math.abs(points) >= 0.05 then
			contributions[#contributions + 1] = { stat = w.stat, label = clean(w.label), points = points }
		end
	end
	table.sort(contributions, function(a, b) return math.abs(a.points) > math.abs(b.points) end)
	return num(total), contributions
end

local function comparisonResult(base, out, weights)
	local env = build.calcsTab.mainEnv
	local r = { player = diffLines(build.displayStats, env.player, base, out), resists = {} }
	if env.player.mainSkill.minion and base.Minion and out.Minion then
		r.minion = diffLines(build.minionDisplayStats, env.minion, base.Minion, out.Minion)
	end
	local d0, kind = damageOf(base)
	local d1 = kind == "total" and out.FullDPS or kind == "minion" and (out.Minion and out.Minion.CombinedDPS or 0) or out.CombinedDPS
	r.dpsPct, r.ehpPct = pct(d0, d1), pct(base.TotalEHP, out.TotalEHP)
	r.lifePct, r.esPct = pct(base.Life, out.Life), pct(base.EnergyShield, out.EnergyShield)

	if base.EffectiveMovementSpeedMod and out.EffectiveMovementSpeedMod then
		r.movePoints = (out.EffectiveMovementSpeedMod - base.EffectiveMovementSpeedMod) * 100
	end
	r.utility = arr {}
	for _, effect in ipairs({"Freeze","Chill","Shock","Ignite","Poison","Bleed","Stun"}) do
		local key = effect .. "AvoidChance"
		local change = (out[key] or 0) - (base[key] or 0)
		if math.abs(change) >= 0.01 then
			table.insert(r.utility, { effect = effect, points = change })
		end
	end
	r.score, r.contributions = scoreOf(weights, base, out, r.dpsPct)
	for _, e in ipairs(elements) do
		r.resists[e:lower()] = {
			from = num(base[e .. "Resist"]), to = num(out[e .. "Resist"]),
			fromCap = resistCap(base, e), toCap = resistCap(out, e),
			fromTotal = num(base[e .. "ResistTotal"]), toTotal = num(out[e .. "ResistTotal"]),
		}
	end
	return r
end

local function comparisonWeights(request)
	local ok, weights = pcall(tradeModule().weights, request)
	return ok and weights or tradeModule().weights(), not ok
end

-- Un override sin repItem simula quitar la pieza sin tocar la selección.
function api.withoutSlot(p)
	need()
	local slot = build.itemsTab.slots[p.slot]
	if not slot or slot.inactive then error("Ranura no disponible", 0) end
	local calc = build.calcsTab:GetMiscCalculator()
	local out = calc({ repSlotName = p.slot })
	local values = {}
	for _, e in ipairs(elements) do
		local cap, total = resistCap(out, e), num(out[e .. "ResistTotal"])
		if cap and total then
			values[e:lower()] = { cap = cap, total = total, minimum = math.max(0, math.ceil(cap - total)) }
		end
	end
	return values
end

-- Captura el cuadro original de PoB y cada comparación con sus estadísticas.
function api.compare(p)
	need()
	local item = parseItem(p.text)
	if not item then return { recognized = false } end
	item:BuildModList()
	local captured, original = {}, build.AddStatComparesToTooltip
	build.AddStatComparesToTooltip = function(self, tooltip, base, out, header, ...)
		captured[#captured + 1] = { base = base, out = out, header = clean(header) }
		return original(self, tooltip, base, out, header, ...)
	end
	local tab, shown, tip = build.itemsTab, build.itemsTab.showStatDifferences, new("Tooltip"):Tooltip()
	tab.showStatDifferences = true
	local ok, err = pcall(function() tab:AddItemTooltip(tip, item) end)
	tab.showStatDifferences = shown
	build.AddStatComparesToTooltip = original
	if not ok then error(err, 0) end

	local results, weights, fallback = arr {}, comparisonWeights(p.weights)
	-- si un peso guardado ya no existe en PoB, se puntúa con los de siempre
	for _, c in ipairs(captured) do
		local r = comparisonResult(c.base, c.out, weights)
		r.header = c.header
		r.slot = c.header:match("Equipping this item in (.-) will give you") or c.header:match("Removing this item from (.-) will give you")
		r.replaces = c.header:match("%(replacing (.-)%)%s*$")
		r.equipped = c.header:match("^Removing") ~= nil
		results[#results + 1] = r
	end
	-- Equipado: mismo nombre y mismas líneas que la pieza puesta.
	local equippedIn
	for name, slot in pairs(build.itemsTab.slots) do
		local worn = build.itemsTab.items[slot.selItemId or 0]
		if worn and worn.baseName == item.baseName and item.rarity ~= "NORMAL" and item.rarity ~= "MAGIC" then
			-- Copiado en otro idioma: el nombre de los raros no coincide, sí sus propiedades.
			local same = worn.name == item.name
			if not same and p.translated and worn.rarity == "RARE" and item.rarity == "RARE" then
				local a, b = modLines(worn.explicitModLines), modLines(item.explicitModLines)
				table.sort(a) table.sort(b)
				same = #a > 0 and table.concat(a, "\n"):lower() == table.concat(b, "\n"):lower()
			end
			if same then equippedIn = name end
		end
	end
	return { recognized = true, item = describe(item), equippedIn = equippedIn, fallback = fallback, results = results, tooltip = tooltipLines(tip) }
end

-- Simula todas las piezas en el mismo conjunto de equipo.
function api.comparePair(p)
	need()
	if type(p.text) ~= "string" or type(p.secondText) ~= "string" or
		(p.thirdText ~= nil and type(p.thirdText) ~= "string") then error("Elegí dos o tres piezas", 0) end
	local equipment, items = {}, arr {}
	for _, itemText in ipairs { p.text, p.secondText, p.thirdText } do
		local item = parseItem(itemText)
		if not item then return { recognized = false } end
		item:BuildModList()
		equipment[#equipment + 1] = item
		items[#items + 1] = describe(item)
	end

	local tab, results = build.itemsTab, arr {}
	tab:UpdateSockets()
	local calc, base = build.calcsTab:GetMiscCalculator()
	local weaponSet = build.calcsTab.mainEnv.weaponSet or tab.activeItemSet.weaponSet
	local weights, fallback = comparisonWeights(p.weights)
	local tip = new("Tooltip"):Tooltip()
	local slots = {}
	for name, slot in pairs(tab.slots) do
		if not slot.inactive and (not slot.weaponSet or slot.weaponSet == weaponSet) and (slot.weaponSet or slot.shown()) then
			slots[#slots + 1] = name
		end
	end
	table.sort(slots)
	local function candidates(item)
		local names = {}
		for _, name in ipairs(slots) do
			if tab:IsItemValidForSlot(item, name) or name:match("^Weapon 2") or (item.type == "Jewel" and name:match("Jewel Socket")) then
				names[#names + 1] = name
			end
		end
		return names
	end

	-- PoB admite un override. Proyectamos el equipo completo antes de calcular y
	-- restauramos las selecciones incluso si una combinación falla.
	local function evaluate(names)
		local set = tab.activeItemSet
		local saved, main = {}, 1
		for i, name in ipairs(names) do
			local slot = tab.slots[name]
			saved[i] = { selection = slot.selItemId, record = set[name], item = tab.items[-i] }
			tab.items[-i] = equipment[i]
			slot.selItemId = -i
			set[name] = { selItemId = -i }
			if name:match("^Weapon 1") then main = i end
		end
		local ok, out = pcall(function()
			for i, item in ipairs(equipment) do
				if not tab:IsItemValidForSlot(item, names[i]) then return end
				if item.limit and item.type ~= "Jewel" then
					local count = 0
					for _, name in ipairs(slots) do
						local other = tab.items[tab.slots[name].selItemId]
						if other and other.name == item.name then count = count + 1 end
					end
					if count > item.limit then return end
				end
			end
			local override = { repSlotName = names[main], repItem = equipment[main] }
			local env = build.calcsTab.calcs.initEnv(build, "CALCULATOR", override)
			for i, item in ipairs(equipment) do
				local name = names[i]:gsub(" Swap$", "")
				if item.type == "Flask" or item.type == "Charm" then
					if not env.itemSlotIndex[item] then return end
				elseif env.player.itemList[name] ~= item then return end
			end
			return calc(override)
		end)
		for i, name in ipairs(names) do
			set[name] = saved[i].record
			tab.slots[name].selItemId = saved[i].selection
			tab.items[-i] = saved[i].item
		end
		if not ok then error(out, 0) end
		return out
	end
	local choices = {}
	for i, item in ipairs(equipment) do
		choices[i] = candidates(item)
		tip:AddLine(17, (colorCodes[item.rarity] or "^7") .. items[i].name)
	end
	tip:AddSeparator(10)
	tip:AddLine(14, "^8Comparación de " .. #items .. " piezas")

	local names, used = {}, {}
	local function search(i)
		if i <= #equipment then
			for _, name in ipairs(choices[i]) do
				if not used[name] then
					names[i], used[name] = name, true
					search(i + 1)
					names[i], used[name] = nil, nil
				end
			end
			return
		end
		local out = evaluate(names)
		if not out then return end
		local r = comparisonResult(base, out, weights)
		r.slot, r.secondSlot, r.thirdSlot = names[1], names[2], names[3]
		r.slots = arr {}
		for j, name in ipairs(names) do r.slots[j] = name end
		results[#results + 1] = r
	end
	search(1)
	table.sort(results, function(a, b)
		if a.score == b.score then return table.concat(a.slots) < table.concat(b.slots) end
		return (a.score or -math.huge) > (b.score or -math.huge)
	end)
	-- Con tres piezas el cuadro muestra las tres mejores ubicaciones.
	local tooltipCount = #equipment == 3 and math.min(#results, 3) or #results
	for i = 1, tooltipCount do
		local r = results[i]
		local labels = {}
		for j, name in ipairs(r.slots) do labels[j] = tab.slots[name].label or name end
		tip:AddSeparator(10)
		tip.blocks[#tip.blocks + 1] = { height = 0 }
		local header = "^7" .. table.concat(labels, " + ")
		local out = evaluate(r.slots)
		if not out or build:AddStatComparesToTooltip(tip, base, out, header) == 0 then
			tip:AddLine(14, header)
			tip:AddLine(14, "^8Sin cambios en las estadísticas")
		end
	end
	return { recognized = true, items = items, fallback = fallback, results = results, tooltip = tooltipLines(tip) }
end

local trade
function tradeModule()
	trade = trade or dofile(ENGINE_DIR .. "/trade.lua")
	return trade
end

-- El item copiado, el que está puesto en el lugar pedido o el que describe la guía.
local function tradeItem(p)
	if p.type or p.name then -- un item específico: alcanza con su base o su nombre
		if not p.text and not p.guide then
			local g = { slot = p.slot, base = p.type, unique = p.name }
			return tradeModule().guideItem(g), tradeModule().guideSlot(g)
		end
	end
	if p.guide then return tradeModule().guideItem(p.guide), tradeModule().guideSlot(p.guide) end
	local item
	if p.text then item = parseItem(p.text) else
		local slot = build.itemsTab.slots[p.slot or ""]
		item = slot and build.itemsTab.items[slot.selItemId or 0]
	end
	if not item then error("No hay item para buscar", 0) end
	return item, p.slot or item:GetPrimarySlot()
end

-- Link de la tienda con items parecidos a uno copiado o al que está puesto en un lugar.
function api.tradeSimilar(p)
	need()
	local item, slotName = tradeItem(p)
	local query, used, skipped = tradeModule().similar(item, slotName, p.ratio or 0.8)
	return { query = json.encode(query), used = used, skipped = skipped }
end

-- Filtros que se pueden elegir antes de abrir la tienda.
function api.tradeFilters(p)
	need()
	return tradeModule().filters(tradeItem(p))
end

function api.tradeSearch(p)
	need()
	local item, slotName = tradeItem(p)
	local query = tradeModule().search(item, slotName, p)
	if p.sum then tradeModule().addSum(build, query, slotName, p, stamp()) end
	return { query = json.encode(query) }
end

-- Guía del Build Planner contra el personaje cargado, a su nivel.
local guide
function api.guide(p)
	need()
	guide = guide or dofile(ENGINE_DIR .. "/guide.lua")
	return guide.run(build, p)
end

-- Las estadísticas que se pueden pesar para buscar mejoras, como en la ventana de PoB.
function api.tradeStats()
	local list = arr {}
	for _, e in ipairs(tradeModule().statList()) do
		list[#list + 1] = { stat = e.stat, label = e.label, minion = e.stat:find("^Minion") ~= nil }
	end
	return { stats = list }
end

-- Filtros de la tienda a partir de lo que pide la guía para un lugar.
function api.tradeGuide(p)
	need()
	return tradeModule().guideFilters(p)
end

-- Una pieza de la guía como favorito para el market del juego. Sin query: no hay nada que filtrar.
function api.marketSave(p)
	need()
	local query = tradeModule().marketSave(build, p, stamp())
	return { query = query and json.encode(query) or nil }
end

function api.tradeUpgrades(p)
	need()
	local trade = tradeModule()
	local query = trade.upgrades(build, p.slot, p, stamp())
	if p.simulate and not p.unweighted then
		query.suggested = arr {}
		for _, w in ipairs(trade.topMods(build, p.slot, p, stamp())) do
			if w.value > 0 then
				table.insert(query.suggested, { id = w.id, value = { min = math.max(1, math.floor(w.value * 0.8)) } })
			end
		end
	end
	return { query = json.encode(query) }
end

local advice
local function adviceModule()
	advice = advice or dofile(ENGINE_DIR .. "/advice.lua")
	return advice
end

function api.runes(p)
	need()
	return adviceModule().runes(build, p.slot, damageOf)
end

function api.supports(p)
	need()
	return adviceModule().supports(build, p.index, recalc)
end

function api.tradePriority(p)
	need()
	return tradeModule().priority(build, p.slot, p, stamp())
end

function api.topMods(p)
	need()
	return { list = tradeModule().topMods(build, p.slot, p, stamp()) }
end

-- Propiedades que se pueden exigir o prohibir en un lugar, como los desplegables de PoB.
function api.tradeMods(p)
	need()
	return { mods = tradeModule().modList(build, p.slot, p.type) }
end

-- Bases y únicos que entran en un lugar.
function api.tradeBases(p)
	need()
	return tradeModule().baseList(build, p.slot)
end

-- Lo llama el host después de contestar: nadie espera por la limpieza.
local live = 0
function idle()
	if collectgarbage("count") > live * 1.15 then collectgarbage() live = collectgarbage("count") end
end

function handle(line)
	local req = json.decode(line)
	if type(req) ~= "table" then return '{"error":"mensaje inválido"}' end
	local started = GetTime()
	local fn = api[req.cmd]
	local ok, res
	if fn then ok, res = pcall(fn, req) else ok, res = false, "orden desconocida: " .. tostring(req.cmd) end
	local reply = { id = req.id, ms = GetTime() - started }
	if ok then reply.result = res else reply.error = tostring(res) end
	return (json.encode(reply):gsub("[\r\n]", " "))
end

-- En medio de un cálculo largo: contesta las comparaciones que estén esperando. poll y send los pone el host;
-- poll entrega solo lo que no cambia el personaje.
function attend()
	while poll do
		local line = poll()
		if not line then return end
		send(handle(line))
	end
end
