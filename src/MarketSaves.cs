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

        static string NameOf(string file)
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
