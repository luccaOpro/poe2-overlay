-- Lo que hace liviano al motor sin cambiar ningún resultado ni ningún archivo de PoB. Se carga antes de Launch.lua.
local M = {}

-- 1) Memoria. PoB deja juntar basura hasta 4 veces lo que usa; acá importa más ocupar poco.
local collect = collectgarbage
collect("setpause", 120)
collectgarbage = function(what, n) if what == "setpause" then return 0 end return collect(what, n) end

-- 2) Textos ya interpretados. PoB trae muchos hechos, pero no todos los del árbol: rehacerlos era casi todo el arranque.
local file = DATA_DIR .. "/textos.lua"
local key

local function sizeOf(name)
	local f = io.open(name, "rb")
	if not f then return 0 end
	local n = f:seek("end")
	f:close()
	return n
end

-- Solo datos: con una función, un número raro o una tabla con metatabla no se guarda ese texto.
local function write(v, out, depth)
	local t = type(v)
	if t == "string" then out[#out + 1] = string.format("%q", v):gsub("\\\n", "\\n"):gsub("\r", "\\r")
	elseif t == "boolean" then out[#out + 1] = tostring(v)
	elseif t == "number" then
		if v ~= v then return false end
		out[#out + 1] = v == math.huge and "1/0" or v == -math.huge and "-1/0" or string.format("%.17g", v)
	elseif t == "table" and depth < 12 and not getmetatable(v) then
		out[#out + 1] = "{"
		for k, x in pairs(v) do
			if type(k) ~= "string" and type(k) ~= "number" then return false end
			out[#out + 1] = "["
			if not write(k, out, depth + 1) then return false end
			out[#out + 1] = "]="
			if not write(x, out, depth + 1) then return false end
			out[#out + 1] = ","
		end
		out[#out + 1] = "}"
	else return false end
	return true
end

local function loadTexts(cache)
	key = table.concat({ "1", launch.versionNumber, launch.versionBranch, sizeOf("Modules/ModParser.lua"), sizeOf("Modules/ModTools.lua"), sizeOf("Data/ModCache.lua"), sizeOf("Data/Gems.lua") }, "|")
	local chunk = loadfile(file)
	if not chunk then return false end
	local fine, saved = pcall(setfenv(chunk, {}))
	if not fine or type(saved) ~= "table" or saved.key ~= key or type(saved.texts) ~= "table" then return false end
	for line, v in pairs(saved.texts) do if not cache[line] then cache[line] = v end end
	return true
end

local function saveTexts(cache, fresh)
	local out = { "local t={}\n" }
	local n = 0
	for line in pairs(fresh) do
		local v, part = cache[line], {}
		if v and write(line, part, 0) then
			-- igual que PoB: los dos lugares siempre, aunque el primero esté vacío
			part = { "t[", part[1], "]={" }
			local list = v[1] == nil or write(v[1], part, 1)
			if v[1] == nil then part[#part + 1] = "nil" end
			part[#part + 1] = ","
			if list and (v[2] == nil or write(v[2], part, 1)) then
				part[#part + 1] = v[2] == nil and "nil}" or "}"
				-- LuaJIT no acepta demasiadas constantes en una sola función
				if n % 500 == 0 then out[#out + 1] = (n > 0 and "end)();\n" or "") .. "(function()\n" end
				n = n + 1
				part[#part + 1] = "\n"
				out[#out + 1] = table.concat(part)
			end
		end
	end
	if n == 0 then return end
	out[#out + 1] = "end)();\nreturn{key=" .. string.format("%q", key) .. ",texts=t}\n"
	local f = io.open(file, "wb")
	if f then f:write(table.concat(out)) f:close() end
end

-- Se anota qué textos faltaban, para guardarlos al terminar de arrancar.
local loadModule, cacheOf, fresh, hit = LoadModule, nil, {}, false
LoadModule = function(name, ...)
	if name == "Modules/ModParser" then
		local parse, cache = loadModule(name, ...)
		cacheOf = cache
		return function(line, isComb)
			if fresh and line and not cache[line] then fresh[line] = true end
			return parse(line, isComb)
		end, cache
	elseif name == "Data/ModCache" then
		local own = loadModule(name, ...)
		hit = loadTexts(own)
		return own
	end
	return loadModule(name, ...)
end

-- 3) Catálogo de únicos. PoB lo arma entero de a poco, en cada cálculo. Acá se arma solo el que se consulta.
local function lazyUniques()
	main.onFrameFuncs["LoadItems"] = nil
	local titles, tried
	main.uniqueDB.loading, main.rareDB.loading = nil, nil
	setmetatable(main.uniqueDB.list, { __index = function(list, name)
		local title = type(name) == "string" and (name:match("^(.-), ") or name)
		if not title then return end
		if not titles then
			titles, tried = {}, {}
			for _, group in pairs(data.uniques) do
				for _, raw in pairs(group) do
					local first = raw:match("^%s*([^\r\n]-)%s*[\r\n]")
					if first then titles[first] = titles[first] or {} table.insert(titles[first], raw) end
				end
			end
		end
		if tried[title] or not titles[title] then return end
		tried[title] = true -- antes de armarlos: armar un único también consulta esta lista
		for _, raw in ipairs(titles[title]) do
			local item = new("Item"):Item(raw, "UNIQUE", true)
			if item.base then
				itemLib.addRuneforgingBaseVariants(item)
				rawset(list, item.name, item)
			end
		end
		return rawget(list, name)
	end })
end

-- Se llama con PoB ya iniciado y antes del primer cuadro.
function M.afterInit()
	if main and main.uniqueDB and main.onFrameFuncs then lazyUniques() end
end

-- Se llama al terminar de arrancar.
function M.ready()
	if not hit and cacheOf then pcall(saveTexts, cacheOf, fresh) end
	fresh = nil
end

-- 4) Nada se ve: de las vistas de PoB se deja la que menos dibuja, y no se calcula dos veces para llenar su pestaña Calcs.
function M.quiet(build)
	build.viewMode = "NOTES"
	local calcs = build.calcsTab.calcs
	if calcs.overlayQuiet then return end
	calcs.overlayQuiet = true
	local buildOutput, main = calcs.buildOutput, nil
	calcs.buildOutput = function(b, mode, ...)
		if mode == "CALCS" and main then local env = main main = nil return env end
		local env = buildOutput(b, mode, ...)
		main = mode == "MAIN" and env or nil
		return env
	end
end

return M
