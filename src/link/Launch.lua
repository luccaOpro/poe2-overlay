#@ SimpleGraphic
-- Abre Path of Building tal cual, sin cambiar sus archivos, y le suma una sola cosa: importar el personaje cuando la app lo pide.
-- El pedido lo hace Path of Building con la sesión que ya tiene, igual que su botón de importar. La build abierta no se toca.
-- Se habla por archivos en POB_OVERLAY_DIR: "pedido", "recibido.<id>", "respuesta.<id>" y "conectado" (PID y versión).
-- Con POB_OVERLAY_ONCE atiende un pedido y se cierra sin guardar nada.
local dir, once = os.getenv("POB_OVERLAY_DIR"), os.getenv("POB_OVERLAY_ONCE") == "1"
local keepSession = once and os.getenv("POB_OVERLAY_KEEP_SESSION") == "1"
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
	local f = io.open(dir .. "/" .. name .. ".tmp", "wb")
	if not f then return end
	local written = f:write(text)
	local closed = f:close()
	if not written or not closed then return end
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

local policy = "character-request-limit-poe2"
local active, done -- el pedido en curso; done: ya se contestó uno
local function answer(text)
	local receipt = io.open(dir .. "/recibido." .. active.id, "rb")
	if receipt then
		receipt:close()
		write("respuesta." .. active.id, text)
	end
	active, done = nil, true
end

-- El contador de pedidos de PoB se rompe si una respuesta llega sin límites (una página de error, un corte) y otra quedó
-- esperando: muestra un cartel en su ventana y nadie más recibe respuesta. Se repone en vez de trabarse; GGG vuelve a
-- informar sus límites en la respuesta siguiente.
local function guard(limiter)
	if limiter.overlayGuard then return end
	limiter.overlayGuard = true
	local update = limiter.UpdateFromHeader
	limiter.UpdateFromHeader = function(self, header, name)
		if not pcall(update, self, header or "", name) then self.policies[name] = nil end
		if self.policies[name] and not next(self.policies[name]) then self.policies[name] = nil end
	end
end

local function attempt(main)
	local this = active
	this.tries, this.started, this.retryAt = this.tries + 1, GetTime(), nil
	local try = this.tries
	if not main.api then main.api = new("PoEAPI"):PoEAPI(main.lastToken, main.lastRefreshToken, main.tokenExpiry) end
	local api = main.api
	if not api.authToken then return answer("sesion") end
	-- La ventana abierta usa la misma sesión. Si está vencida, que la renueve esa ventana.
	if keepSession and (not api.tokenExpiry or api.tokenExpiry <= os.time()) then return answer("sesion") end
	guard(api.rateLimiter)
	api:DownloadCharacter("poe2", this.name, function(body, err)
		-- la sesión pudo renovarse en el camino: se guarda como la guarda Path of Building
		if api.authToken and api.authToken ~= main.lastToken then api:UpdateMain() end
		if active ~= this or this.tries ~= try then return end -- llegó tarde: ya se contestó o se pidió de nuevo
		if err and err == api.ERROR_NO_AUTH then answer("sesion")
		elseif err == "Response code: 429" then answer("espera " .. math.max(1, (tonumber(body) or os.time()) - os.time()))
		elseif err and try == 1 and (not err:find("^Response code") or err:find(" 5%d%d")) then this.retryAt = GetTime() + 1500 -- un corte: una vez más
		elseif err then answer("error " .. tostring(err):gsub("%s+", " "))
		elseif not body or body == "" or body == "false" then answer("error sin datos")
		else answer("ok\n" .. body) end
	end)
end

local function guarded(main)
	local fine, err = pcall(attempt, main)
	if not fine and active then answer("error " .. tostring(err):gsub("%s+", " ")) end
end

local frame, last = launch.OnFrame, 0
local started, heartbeat, marker = GetTime(), nil, nil
function launch:OnFrame()
	frame(self)
	local now = GetTime()
	if once and (done or (not active and now - started > 30000)) then Exit() return end
	if not dir or not self.main or not self.main.mode then return end
	if now >= last and now - last < 100 then return end
	last = now
	if not once and (not heartbeat or now < heartbeat or now - heartbeat >= 1500) then
		if not marker then
			local ffi = require("ffi")
			pcall(ffi.cdef, "unsigned long GetCurrentProcessId();")
			marker = tostring(tonumber(ffi.C.GetCurrentProcessId())) .. "|3"
		end
		write("conectado", marker)
		heartbeat = now
	end
	if active then
		if active.retryAt then
			if now >= active.retryAt then guarded(self.main) end
		elseif now - active.started > 15000 then
			-- No contesta. El pedido colgado deja de contar, si no PoB no vuelve a pedir nada.
			if self.main.api then self.main.api.rateLimiter.pendingRequests[policy] = {} end
			if active.tries == 1 then guarded(self.main) else answer("demora") end
		end
	end
	local f = io.open(dir .. "/pedido", "r")
	if not f then return end
	local id, name = (f:read("*l") or ""):match("^(%w+)|(.+)$")
	f:close()
	if not id then return end
	-- El acuse toma posesión del pedido antes de empezar la descarga.
	if not os.rename(dir .. "/pedido", dir .. "/recibido." .. id) then return end
	active = { id = id, name = name, tries = 0 }
	guarded(self.main)
end
