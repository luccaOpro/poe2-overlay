-- Lo agrega tools/passives.js al motor de una copia temporal: no forma parte de la app.

-- Los ids de la guía ("projectiles15") son de árboles anteriores, y en el árbol actual los nodos se renumeraron.
-- Se busca el mismo nodo por nombre y propiedades; si hay varios iguales, gana el pegado a los vecinos ya identificados.
local function nodeKey(n) return (n.name or "") .. "|" .. table.concat(n.stats or {}, ";") end
local function distance(a, b) return math.sqrt((a.x - b.x) ^ 2 + (a.y - b.y) ^ 2) end

local function mapOldTree(old, cur)
	local byKey, byName, links = {}, {}, {}
	for _, n in pairs(cur.nodes) do
		if n.name and n.x then
			local k = nodeKey(n)
			byKey[k] = byKey[k] or {}
			table.insert(byKey[k], n)
			byName[n.name] = byName[n.name] or {}
			table.insert(byName[n.name], n)
			links[n] = {}
			for _, id in ipairs(n.linkedId) do links[n][id] = true end
		end
	end
	local img, used = {}, {}
	for _, o in pairs(old.nodes) do
		for _, m in ipairs(o.x and byKey[nodeKey(o)] or {}) do
			if not used[m] and distance(o, m) < 1 then img[o], used[m] = m, true break end
		end
	end
	-- Las primeras rondas exigen un vecino en común; la última acepta el más parecido.
	for round = 1, 6 do
		for _, o in pairs(old.nodes) do
			if o.x and o.name and not img[o] then
				local best, bestScore, bestDist
				for _, m in ipairs(byKey[nodeKey(o)] or byName[o.name] or {}) do
					if not used[m] then
						local score = 0
						for _, id in ipairs(o.linkedId) do
							local nb = img[old.nodes[id]]
							if nb and links[m][nb.id] then score = score + 1 end
						end
						local d = distance(o, m)
						if not best or score > bestScore or score == bestScore and d < bestDist then best, bestScore, bestDist = m, score, d end
					end
				end
				if best and (bestScore > 0 or round == 6) then img[o], used[best] = best, true end
			end
		end
	end
	return img
end


function api.passiveIds()
	local cur = build.spec.tree
	local out = {}
	for i = #treeVersionList, 1, -1 do
		if treeVersionList[i] ~= cur.treeVersion then
			local old = new("PassiveTree"):PassiveTree(treeVersionList[i])
			local img = mapOldTree(old, cur)
			for _, n in pairs(old.nodes) do
				if n.stringId and img[n] and out[n.stringId] == nil then out[n.stringId] = img[n].id end
			end
		end
	end
	return { tree = cur.treeVersion, nodes = out }
end
