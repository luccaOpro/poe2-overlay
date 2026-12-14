-- Arranca Path of Building sin ventana y deja lista la función handle(json) -> json.
-- El host define antes: ENGINE_DIR, DATA_DIR. El directorio actual es la carpeta de PoB.
arg = {}
package.path = "./?.lua;./lua/?.lua;./lua/?/init.lua"
package.cpath = "./?.dll"

-- PoB corre en modo solo lectura: puede leer, pero escribir solo dentro de DATA_DIR.
local open = io.open
io.open = function(path, mode)
	if mode and mode:find("[wa+]") and (tostring(path):sub(1, #DATA_DIR) ~= DATA_DIR or tostring(path):find("..", 1, true)) then
		return nil, "escritura bloqueada"
	end
	return open(path, mode)
end
local function blocked() return nil, "bloqueado" end
os.remove, os.rename, os.execute, io.popen = blocked, blocked, blocked, blocked
print = function(...) -- stdout es del protocolo
	local t = { ... }
	for i = 1, select("#", ...) do t[i] = tostring(t[i]) end
	io.stderr:write(table.concat(t, "\t"), "\n")
end

dofile(ENGINE_DIR .. "/simplegraphic_stubs.lua")
ConPrintf = function(fmt, ...) print(select("#", ...) > 0 and string.format(fmt, ...) or fmt) end

__callbackTable__ = {}
function runCallback(name, ...)
	local cb = __callbackTable__[name]
	if cb then return cb(...) end
	if __mainObject__ and __mainObject__[name] then return __mainObject__[name](__mainObject__, ...) end
end

local ffi = require("ffi")
ffi.cdef [[int QueryPerformanceCounter(int64_t*); int QueryPerformanceFrequency(int64_t*);]]
local qf, qc = ffi.new("int64_t[1]"), ffi.new("int64_t[1]")
ffi.C.QueryPerformanceFrequency(qf)
function GetTime()
	ffi.C.QueryPerformanceCounter(qc)
	return tonumber(qc[0]) / tonumber(qf[0]) * 1000
end
GetUserPath = function() return DATA_DIR end
GetScriptPath = function() return "." end
GetRuntimePath = function() return "." end

local realRequire = require
function require(name)
	if name == "lcurl.safe" then return end
	return realRequire(name)
end

-- Al probar un cetro en la mano principal, PoB lo toma por un arma de dos manos (falta en su weaponTypeInfo) y saca el escudo
-- de la cuenta. Se corrige al cargar el módulo, sin tocar el archivo; si PoB cambia esa línea, se carga tal cual.
package.preload["Modules.CalcSetup"] = function(...)
	local name = "./Modules/CalcSetup.lua"
	local file = assert(io.open(name, "r"))
	local source = file:read("*a")
	file:close()
	local at = source:find("override.repItem.base.type and not (env.data.weaponTypeInfo[override.repItem.base.type] or {}).oneHand", 1, true)
	if at then source = source:sub(1, at - 1) .. 'override.repItem.base.type ~= "Sceptre" and ' .. source:sub(at) end
	return assert(loadstring(source, "@" .. name))(...)
end

local fast = dofile(ENGINE_DIR .. "/fast.lua")
dofile("Launch.lua")
runCallback("OnInit")
main = __mainObject__.main
fast.afterInit()
runCallback("OnFrame")
if __mainObject__.promptMsg then error(StripEscapes(__mainObject__.promptMsg)) end
fast.ready()
quiet = fast.quiet

dofile(ENGINE_DIR .. "/api.lua")
