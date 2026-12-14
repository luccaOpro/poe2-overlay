#@ SimpleGraphic
-- Abre Path of Building tal cual, sin cambiar sus archivos, y le suma una sola cosa: importar el personaje cuando la app lo pide.
-- El pedido lo hace Path of Building con la sesión que ya tiene, igual que su botón de importar. La build abierta no se toca.
-- Se habla por archivos en POB_OVERLAY_DIR: "pedido" (nombre del personaje), "respuesta" y "conectado" (número de proceso).
-- Con POB_OVERLAY_ONCE atiende un pedido y se cierra sin guardar nada.
local dir, once = os.getenv("POB_OVERLAY_DIR"), os.getenv("POB_OVERLAY_ONCE") == "1"
local pob = GetRuntimePath()
SetWorkDir(pob)
GetScriptPath = function() return pob end
local function module(name)
	if not name:match("%.lua$") then name = name .. ".lua" end
	return assert(loadfile(pob .. "/" .. name))
end
LoadModule = function(name, ...) return module(name)(...) end
PLoadModule = function(name, ...)
	local fine, loaded = pcall(module, name)
	if not fine then return tostring(loaded) end
	return PCall(loaded, ...)
end

module("Launch")()

local function write(name, text)
	local f = io.open(dir .. "/" .. name .. ".tmp", "w")
	if not f then return end
	f:write(text)
	f:close()
	os.remove(dir .. "/" .. name)
	os.rename(dir .. "/" .. name .. ".tmp", dir .. "/" .. name)
end

-- El buscador de actualizaciones corre aparte y pregunta la carpeta por su cuenta: se le dice la de Path of Building.
local check, launchSub = launch.CheckForUpdate, LaunchSubScript
function launch:CheckForUpdate(background)
	if once then return end
	LaunchSubScript = function(text, ...)
		return launchSub(string.format("GetScriptPath = function() return %q end\n", pob) .. text:gsub("^#[^\n]*\n", ""), ...)
	end
	local fine, err = pcall(check, self, background)
	LaunchSubScript = launchSub
	if not fine then ConPrintf("%s", tostring(err)) end
end

if once then
	function launch:CanExit() return true end
	function launch:OnExit() end
end

local done
local function answer(text)
	write("respuesta", text)
	done = true
end

local function import(main, name)
	if not main.api then main.api = new("PoEAPI"):PoEAPI(main.lastToken, main.lastRefreshToken, main.tokenExpiry) end
	local api = main.api
	if not api.authToken then return answer("sesion") end
	api:DownloadCharacter("poe2", name, function(body, err)
		-- la sesión pudo renovarse en el camino: se guarda como la guarda Path of Building
		if api.authToken and api.authToken ~= main.lastToken then api:UpdateMain() end
		if err == api.ERROR_NO_AUTH then answer("sesion")
		elseif err == "Response code: 429" then answer("espera " .. math.max(1, (tonumber(body) or os.time()) - os.time()))
		elseif err then answer("error " .. tostring(err):gsub("%s+", " "))
		elseif not body or body == "false" then answer("error sin datos")
		else answer("ok") end
	end)
end

local frame, last, ready = launch.OnFrame, 0, false
function launch:OnFrame()
	frame(self)
	if not dir or not self.main or not self.main.mode then return end
	local now = GetTime()
	if now - last < 400 then return end
	last = now
	if not ready then
		ready = true
		if not once then
			local ffi = require("ffi")
			pcall(ffi.cdef, "unsigned long GetCurrentProcessId();")
			write("conectado", tostring(tonumber(ffi.C.GetCurrentProcessId())))
		end
	end
	if once and done then Exit() return end
	local f = io.open(dir .. "/pedido", "r")
	if not f then return end
	local name = f:read("*l")
	f:close()
	os.remove(dir .. "/pedido")
	local fine, err = pcall(import, self.main, name or "")
	if not fine then answer("error " .. tostring(err):gsub("%s+", " ")) end
end
