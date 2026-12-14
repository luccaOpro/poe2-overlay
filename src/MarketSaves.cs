using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace PobOverlay
{
    /// <summary>
    /// Búsquedas favoritas del market del juego: 20 lugares, un archivo cada uno. Los nuestros se reconocen por el nombre, que empieza con
    /// "PoB "; los demás son del jugador y no se tocan. El juego los lee al entrar con un personaje.
    /// </summary>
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

        static bool Ours(string file) => NameOf(file).StartsWith(Prefix, StringComparison.Ordinal);

        static string NameOf(string file)
        {
            // Ante la duda (no se lee, está a medio escribir) es del jugador.
            try { return Json.Read(File.ReadAllText(file))["display_name"].Text; }
            catch (Exception e) when (e is ArgumentException || e is InvalidOperationException || e is IOException || e is UnauthorizedAccessException) { return ""; }
        }

        public static List<string> Mine(string folder) =>
            Enumerable.Range(0, Places).Select(i => FileOf(folder, i)).Where(f => File.Exists(f) && Ours(f)).ToList();

        /// <summary>Si hay piezas de la guía pasadas antes.</summary>
        public static bool HasGuide(string folder) => Mine(folder).Any(f => !NameOf(f).StartsWith(SearchPrefix, StringComparison.Ordinal));

        /// <summary>Reemplaza las piezas de la guía por estas, en los lugares libres. Devuelve cuántas entraron.</summary>
        public static int Write(string folder, IEnumerable<string> searches)
        {
            Directory.CreateDirectory(folder);
            foreach (var f in Mine(folder).Where(f => !NameOf(f).StartsWith(SearchPrefix, StringComparison.Ordinal))) File.Delete(f);
            int n = 0;
            foreach (var json in searches)
            {
                var free = Free(folder);
                if (free == null) break;
                Create(free, json);
                n++;
            }
            return n;
        }

        /// <summary>Agrega una búsqueda suelta. Reemplaza a la del mismo nombre; sin lugar, a la búsqueda nuestra más vieja y si no a una pieza de la guía.</summary>
        public static void Add(string folder, string name, string json)
        {
            Directory.CreateDirectory(folder);
            var mine = Mine(folder);
            var old = mine.FirstOrDefault(f => NameOf(f) == name);
            if (old == null && Free(folder) == null)
                old = mine.Where(f => NameOf(f).StartsWith(SearchPrefix, StringComparison.Ordinal)).OrderBy(File.GetLastWriteTimeUtc).FirstOrDefault() ?? mine.LastOrDefault()
                    ?? throw new IOException("Tus favoritos del market están llenos. Borrá uno en el juego.");
            if (old != null) File.Delete(old);
            Create(Free(folder), json);
        }

        public static void Clear(string folder) { foreach (var f in Mine(folder)) File.Delete(f); }

        static string Free(string folder) => Enumerable.Range(0, Places).Select(i => FileOf(folder, i)).FirstOrDefault(f => !File.Exists(f));

        static void Create(string file, string json)
        {
            // CreateNew: si el juego ocupó el lugar recién, no se pisa.
            using (var f = new FileStream(file, FileMode.CreateNew, FileAccess.Write))
            {
                var bytes = new UTF8Encoding(false).GetBytes(json);
                f.Write(bytes, 0, bytes.Length);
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
