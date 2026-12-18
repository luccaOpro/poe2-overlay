using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Security.Cryptography;

namespace PobOverlay
{
    // Solo se reemplazan archivos que coinciden con la última escritura del overlay.
    static class MarketSaves
    {
        public const string Prefix = "PoB ", SearchPrefix = "PoB Buscar ";
        public const int Places = 20, MaxName = 40;
        public static string Folder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "My Games", "Path of Exile 2", "LocalSave");

        static string FileOf(string folder, int i) => Path.Combine(folder, "TradeMarketSearch" + i + ".data");

        /// <summary>Sin tildes y corto, para que el juego lo muestre bien.</summary>
        public static string NameFor(string slot, string target)
        {
            var text = Prefix + slot + (string.IsNullOrEmpty(target) ? "" : ": " + target);
            text = new string(text.Normalize(NormalizationForm.FormD).Where(c => CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark && c < 128).ToArray());
            return text.Length > MaxName ? text.Substring(0, MaxName).TrimEnd() : text;
        }

        static string Registry(string folder) => Path.Combine(folder, ".pob-overlay", "favorites.json");

        static string Hash(byte[] data)
        {
            using (var sha = SHA256.Create()) return Convert.ToBase64String(sha.ComputeHash(data));
        }

        static Dictionary<string, string> ReadRegistry(string folder)
        {
            var path = Registry(folder);
            if (!File.Exists(path)) return new Dictionary<string, string>();
            try { return Json.Read<Dictionary<string, string>>(File.ReadAllText(path)) ?? new Dictionary<string, string>(); }
            catch (Exception ex) when (ex is InvalidOperationException || ex is ArgumentException)
            { return new Dictionary<string, string>(); }
        }

        public static string NameOf(string file)
        {
            // Ante la duda (no se lee, está a medio escribir) es del jugador.
            try { return Json.Read(File.ReadAllText(file))["display_name"].Text; }
            catch (Exception e) when (e is ArgumentException || e is InvalidOperationException || e is IOException || e is UnauthorizedAccessException) { return ""; }
        }

        public static List<string> Mine(string folder)
        {
            var index = ReadRegistry(folder);
            return Enumerable.Range(0, Places).Select(i => FileOf(folder, i)).Where(f =>
                index.TryGetValue(Path.GetFileName(f), out var hash) && File.Exists(f) && Hash(File.ReadAllBytes(f)) == hash).ToList();
        }

        static bool IsSearch(string name) => name.StartsWith(SearchPrefix, StringComparison.Ordinal);
        public static bool HasGuide(string folder) => Mine(folder).Any(f => !IsSearch(NameOf(f)));

        public static int Write(string folder, IEnumerable<string> searches) =>
            Replace(folder, Mine(folder).Where(f => !IsSearch(NameOf(f))).ToList(), searches);

        public static void Add(string folder, string name, string json)
        {
            var mine = Mine(folder);
            var old = mine.FirstOrDefault(f => NameOf(f) == name);
            if (old == null && Free(folder) == null)
                old = mine.Where(f => IsSearch(NameOf(f))).OrderBy(File.GetLastWriteTimeUtc).FirstOrDefault() ?? mine.LastOrDefault()
                    ?? throw new IOException("Tus favoritos están llenos. Quitá uno en el juego.");
            if (Replace(folder, old == null ? new List<string>() : new List<string> { old }, new[] { json }) != 1)
                throw new IOException("No hay espacio en el market.");
        }

        public static void Clear(string folder) => Replace(folder, Mine(folder), Array.Empty<string>());
        public static IEnumerable<string> AllSlots(string folder) =>
            Enumerable.Range(0, Places).Select(i => FileOf(folder, i)).Where(File.Exists);

        public static int CountAll(string folder) => AllSlots(folder).Count();

        /// <summary>Backs up and removes one market favorite only if its exact bytes remain unchanged.</summary>
        public static string RemoveOne(string folder, string file, string backupRoot, byte[] expected = null)
        {
            var fullFolder = Path.GetFullPath(folder).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            var fullFile = Path.GetFullPath(file);
            if (!string.Equals(Path.GetDirectoryName(fullFile), fullFolder, StringComparison.OrdinalIgnoreCase) ||
                !Enumerable.Range(0, Places).Any(i => string.Equals(FileOf(fullFolder, i), fullFile, StringComparison.OrdinalIgnoreCase)))
                throw new IOException("Favorito inválido.");
            if (!File.Exists(fullFile)) throw new IOException("El favorito ya no existe.");
            var before = File.ReadAllBytes(fullFile);
            if (expected != null && !before.SequenceEqual(expected)) throw new IOException("Cambió el favorito. Revisalo antes de borrar.");
            if ((File.GetAttributes(fullFile) & FileAttributes.ReparsePoint) != 0) throw new IOException("No se puede borrar un favorito enlazado.");
            var root = Path.GetFullPath(backupRoot).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            if (string.Equals(root, fullFolder, StringComparison.OrdinalIgnoreCase) || root.StartsWith(fullFolder + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                throw new IOException("La copia debe quedar fuera de la carpeta del juego.");
            var backup = Path.Combine(root, DateTime.UtcNow.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture) + "-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(backup);
            var saved = Path.Combine(backup, Path.GetFileName(fullFile));
            File.WriteAllBytes(saved, before);
            var registry = Registry(folder);
            var registryBefore = File.Exists(registry) ? File.ReadAllBytes(registry) : null;
            var index = ReadRegistry(folder);
            var staged = fullFile + ".pob-delete-" + Guid.NewGuid().ToString("N");
            File.Move(fullFile, staged);
            try
            {
                if (!File.ReadAllBytes(staged).SequenceEqual(before) ||
                    (registryBefore == null ? File.Exists(registry) : !File.Exists(registry) || !File.ReadAllBytes(registry).SequenceEqual(registryBefore)))
                    throw new IOException("El juego cambió los favoritos. Revisá la lista.");
                if (index.Remove(Path.GetFileName(fullFile)))
                {
                    var tmp = registry + ".tmp-" + Guid.NewGuid().ToString("N");
                    File.WriteAllText(tmp, Json.Write(index));
                    File.Replace(tmp, registry, null);
                }
            }
            catch
            {
                if (File.Exists(fullFile)) throw new IOException("El juego creó otro favorito. Se conservó el anterior en " + backup);
                File.Move(staged, fullFile);
                throw;
            }
            try { File.Delete(staged); } catch (IOException) { } catch (UnauthorizedAccessException) { }
            return backup;
        }

        public static string ClearAll(string folder, string backupRoot)
        {
            if (!Directory.Exists(folder)) return null;
            var game = Path.GetFullPath(folder).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            if (string.Equals(Path.GetFileName(game), "LocalSave", StringComparison.OrdinalIgnoreCase))
                game = Path.GetDirectoryName(game);
            var root = Path.GetFullPath(backupRoot).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            if (string.Equals(root, game, StringComparison.OrdinalIgnoreCase) ||
                root.StartsWith(game + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                throw new IOException("La copia de seguridad debe estar fuera de la carpeta del juego.");

            var files = AllSlots(folder).ToList();
            if (files.Count == 0) return null;
            var registry = Registry(folder);
            if (File.Exists(registry)) files.Add(registry);

            var id = Guid.NewGuid().ToString("N");
            var backup = Path.Combine(root, DateTime.UtcNow.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture) + "-" + id);
            var work = Path.Combine(folder, ".pob-market-clear-" + id);
            var snapshots = new Dictionary<string, byte[]>();
            var moved = new Dictionary<string, string>();

            // Completar la copia antes de retirar cualquier archivo del juego.
            foreach (var file in files)
            {
                if ((File.GetAttributes(file) & FileAttributes.ReparsePoint) != 0)
                    throw new IOException("No se puede vaciar el market con archivos enlazados.");
                var bytes = File.ReadAllBytes(file);
                var destination = Path.Combine(backup, file == registry ? ".pob-overlay" : "", Path.GetFileName(file));
                Directory.CreateDirectory(Path.GetDirectoryName(destination));
                File.WriteAllBytes(destination, bytes);
                snapshots.Add(file, bytes);
            }

            Directory.CreateDirectory(work);
            try
            {
                foreach (var file in files)
                {
                    var staged = Path.Combine(work, Path.GetFileName(file));
                    File.Move(file, staged);
                    moved.Add(file, staged);
                    if (!File.ReadAllBytes(staged).SequenceEqual(snapshots[file]))
                        throw new IOException("El juego cambió los favoritos. Cerralo e intentá de nuevo.");
                }
                if (CountAll(folder) != 0 || File.Exists(registry))
                    throw new IOException("El juego cambió los favoritos. Cerralo e intentá de nuevo.");
            }
            catch (Exception failure)
            {
                var recoveryErrors = new List<Exception> { failure };
                foreach (var entry in moved)
                    try { File.Move(entry.Value, entry.Key); }
                    catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { recoveryErrors.Add(e); }
                if (recoveryErrors.Count > 1)
                    throw new IOException("No se pudieron restaurar todos los favoritos. Copia: " + backup + ". Archivos pendientes: " + work,
                        new AggregateException(recoveryErrors));
                RemoveClearWork(work, Array.Empty<string>());
                throw;
            }
            RemoveClearWork(work, moved.Values);
            return backup;
        }

        static void RemoveClearWork(string work, IEnumerable<string> staged)
        {
            try
            {
                foreach (var file in staged) File.Delete(file);
                Directory.Delete(work);
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { }
        }

        static string Free(string folder) => Enumerable.Range(0, Places).Select(i => FileOf(folder, i)).FirstOrDefault(f => !File.Exists(f));

        // Los archivos anteriores quedan a resguardo hasta publicar el nuevo índice.
        static int Replace(string folder, List<string> old, IEnumerable<string> searches)
        {
            var registry = Registry(folder);
            var index = ReadRegistry(folder);
            var work = Path.Combine(Path.GetDirectoryName(registry), Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(work);
            var moved = new Dictionary<string, string>();
            var placed = new Dictionary<string, string>();
            var committed = false;
            try
            {
                foreach (var file in old)
                {
                    string name = Path.GetFileName(file), backup = Path.Combine(work, name);
                    File.Move(file, backup);
                    moved.Add(file, backup);
                    if (!index.TryGetValue(name, out var h) || Hash(File.ReadAllBytes(backup)) != h)
                        throw new IOException("El juego cambió los favoritos. Intentá de nuevo.");
                    index.Remove(name);
                }
                foreach (var json in searches)
                {
                    var file = Free(folder);
                    if (file == null) break;
                    var bytes = Encoding.UTF8.GetBytes(json);
                    var tmp = Path.Combine(work, "nuevo.tmp");
                    File.WriteAllBytes(tmp, bytes);
                    File.Move(tmp, file);
                    placed[file] = index[Path.GetFileName(file)] = Hash(bytes);
                }
                var next = Path.Combine(work, "indice.tmp");
                File.WriteAllText(next, Json.Write(index));
                if (File.Exists(registry)) File.Replace(next, registry, null); else File.Move(next, registry);
                committed = true;
                return placed.Count;
            }
            finally
            {
                if (!committed)
                {
                    foreach (var p in placed)
                        try { if (File.Exists(p.Key) && Hash(File.ReadAllBytes(p.Key)) == p.Value) File.Delete(p.Key); }
                        catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { }
                    foreach (var p in moved)
                        try { File.Move(p.Value, p.Key); }
                        catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { }
                }
                if (committed || !moved.Values.Any(File.Exists))
                    try { Directory.Delete(work, true); }
                    catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { }
            }
        }

        /// <summary>Una consulta de la tienda web con la forma del market: cada filtro lleva su interruptor. Con pesos, ordena por la suma.</summary>
        // Relative priorities for helmbreaker's Early Mapping export. Points per unit,
        // not PoB damage multipliers. Only include stats present in the guide.
        public static bool EarlyMapping(string json)
        {
            var doc=Json.Read(json);
            return doc["author"].Text=="helmbreaker" && doc["link"].Text=="https://maxroll.gg/poe2/planner/cm547b06"
                && doc["name"].Text.EndsWith(" - Early Mapping",StringComparison.Ordinal)
                && doc["inventory_slots"].Any(x=>x["inventory_id"].Text=="Weapon1" && x["unique_name"].Text=="Tyranny's Grip"
                    && x["additional_text"].Text.Contains("Runemastered Ironhead Spear"));
        }

        public static string MappingQuery(string json,string slot)
        {
            var q=Json.Read<Dictionary<string,object>>(json);
            var groups=Json.Read(json)["stats"];
            var original=groups.FirstOrDefault(g=>g["type"].Text=="and");
            if(original==null) return json;
            var points=new Dictionary<string,double>{
                ["2162097452"]=150,["1798257884"]=2,["1998951374"]=5,["1574590649"]=2,
                ["3057012405"]=0.65,["1416406066"]=1.3,["2854751904"]=1,["849987426"]=1,
                ["2347036682"]=1,["1250712710"]=0.4,["4015621042"]=0.8,["4052037485"]=1,
                ["1999113824"]=1,["53045048"]=0.25,["2704225257"]=2,["2482852589"]=2,
                ["983749596"]=2,["3299347043"]=0.6,["328541901"]=0.6,["3917489142"]=0.6,
                ["4080418644"]=1,["809229260"]=0.15,["2250533757"]=4,["1873752457"]=100,
                ["173226756"]=1,["700317374"]=1,["1940865751"]=1,["210067635"]=2,
                ["pseudo.pseudo_total_resistance"]=1,["pseudo.pseudo_total_attributes"]=0.8,
                ["pseudo.pseudo_increased_energy_shield"]=0.6
            };
            var weighted=new List<object>();
            var required=new List<object>();
            var seen=new HashSet<string>();
            void Add(string id,double weight)
            {
                if(seen.Add(id)) weighted.Add(new {id,value=new {weight}});
            }
            if(slot=="Weapon 1" && Json.Read(json)["name"].Text=="Tyranny's Grip")
            {
                q["type"]="Runemastered Ironhead Spear";
                // Approximate local pDPS. A smaller attack speed penalty ranks higher.
                Add("explicit.stat_1509134228",1);
                Add("explicit.stat_210067635",3.1);
            }
            else
            {
                foreach(var f in original["filters"])
                {
                    string id=f["id"].Text;
                    if(slot=="Boots" && id=="pseudo.pseudo_increased_energy_shield") id="explicit.stat_4015621042";
                    string key=id.StartsWith("explicit.stat_")?id.Substring("explicit.stat_".Length):id;
                    if(points.TryGetValue(key,out double w)) Add(id,w);
                    if(!f["disabled"].True || key=="3249412463")
                        {
                            var row=new Dictionary<string,object>{{"id",id},{"disabled",f["disabled"].True}};
                            if(f["value"]["min"].Number is double min) row["value"]=new {min};
                            required.Add(row);
                        }
                }
            }
            if(weighted.Count==0) return json;
            var stats=new List<object>();
            if(required.Count>0) stats.Add(new {type="and",filters=required});
            stats.Add(new {type="weight",filters=weighted,value=new {min=0}});
            q["stats"]=stats;
            return Json.Write(q);
        }

        public static string FromQuery(string query, string name)
        {
            var q = Json.Read<Dictionary<string, object>>(query);
            if (q.TryGetValue("query", out var inner)) q = (Dictionary<string, object>)inner;
            var groups = ((System.Collections.IEnumerable)q["stats"]).Cast<Dictionary<string, object>>().ToList();
            var full = groups.Where(g => ((System.Collections.IList)g["filters"]).Count > 0).ToList();
            if (full.Count == 0) full = groups.Take(1).ToList();
            foreach (var g in full)
            {
                g["disabled"] = false;
                // un filtro que ya viene apagado queda apagado
                foreach (Dictionary<string, object> f in (System.Collections.IEnumerable)g["filters"]) if (!f.ContainsKey("disabled")) f["disabled"] = false;
            }
            q["stats"] = full;
            if (q.TryGetValue("filters", out var filters))
                foreach (Dictionary<string, object> group in ((Dictionary<string, object>)filters).Values)
                {
                    group["disabled"] = false;
                    foreach (Dictionary<string, object> f in ((Dictionary<string, object>)group["filters"]).Values) f["disabled"] = false;
                }
            int sum = full.FindIndex(g => ((string)g["type"]).StartsWith("weight", StringComparison.Ordinal));
            return Json.Write(new Dictionary<string, object>
            {
                ["query"] = q, ["display_name"] = name, ["item_type_disabled"] = false,
                ["sort"] = sum >= 0 ? new Dictionary<string, object> { ["statgroup." + sum] = "desc" } : new Dictionary<string, object> { ["price"] = "asc" },
            });
        }
    }
}
