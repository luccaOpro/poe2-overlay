using System;
using System.IO;
using System.Linq;

namespace PobOverlay
{
    static class Tests
    {
        static int failed, total;
        static void Ok(bool ok, string what) { total++; if (!ok) failed++; Console.WriteLine((ok ? "  ok   " : "  FALLA ") + what); }
        static string Search(string name) => Json.Write(new { query = new { type = "Ruby Ring" }, display_name = name });

        static int Main()
        {
            var dir = Path.Combine(Path.GetTempPath(), "pob-market-" + Guid.NewGuid().ToString("N"));
            string At(int i) => Path.Combine(dir, "TradeMarketSearch" + i + ".data");
            try
            {
                Ok(MarketSaves.Write(dir, new[] { Search("PoB Casco"), Search("PoB Botas") }) == 2 && File.Exists(At(0)) && File.Exists(At(1)), "crea la carpeta y guarda");
                File.Delete(At(0));
                File.WriteAllText(At(0), Search("mia"));
                File.WriteAllText(At(2), "{ roto");
                File.WriteAllText(At(3), "");
                File.WriteAllText(At(5), Json.Write(new { display_name = "PoBre" }));
                File.WriteAllText(At(6), Search("PoB favorito manual"));
                string mine = File.ReadAllText(At(0));
                Ok(MarketSaves.Write(dir, new[] { Search("PoB A"), Search("PoB B") }) == 2, "guarda con lugares ocupados");
                Ok(File.ReadAllText(At(0)) == mine && File.ReadAllText(At(2)) == "{ roto" && File.ReadAllText(At(3)) == "" && File.ReadAllText(At(5)).Contains("PoBre") && File.ReadAllText(At(6)).Contains("PoB favorito manual"), "no toca lo del jugador ni lo que no se entiende");
                Ok(File.ReadAllText(At(1)).Contains("PoB A") && File.ReadAllText(At(4)).Contains("PoB B"), "usa los lugares libres");
                Ok(MarketSaves.Write(dir, Enumerable.Range(0, 30).Select(i => Search("PoB " + i))) == 15 && Directory.GetFiles(dir).Length == 20, "no pasa de 20");
                Ok(File.ReadAllBytes(At(1))[0] == '{', "sin BOM");
                MarketSaves.Clear(dir);
                Ok(Directory.GetFiles(dir).Length == 5 && File.ReadAllText(At(0)) == mine && File.Exists(At(6)), "quitar saca solo los nuestros");
                for (int i = 0; i < 13; i++) MarketSaves.Add(dir, "PoB Casco " + i, Search("PoB Casco " + i));
                MarketSaves.Add(dir, "PoB Buscar Arma", Search("PoB Buscar Arma"));
                MarketSaves.Add(dir, "PoB Buscar Arma", Search("PoB Buscar Arma"));
                Ok(Directory.GetFiles(dir).Length == 19, "repetir una búsqueda reemplaza la anterior");
                MarketSaves.Add(dir, "PoB Buscar Botas", Search("PoB Buscar Botas"));
                MarketSaves.Add(dir, "PoB Buscar Anillo", Search("PoB Buscar Anillo"));
                string all = string.Join(" ", Directory.GetFiles(dir).Select(File.ReadAllText));
                Ok(Directory.GetFiles(dir).Length == 20 && all.Contains("Anillo") && all.Contains("Botas") && !all.Contains("PoB Buscar Arma") && all.Contains("PoB Casco 12"), "lleno: sale la búsqueda nuestra más vieja");
                Ok(MarketSaves.Write(dir, new[] { Search("PoB Guantes") }) == 1 && Directory.GetFiles(dir).Length == 8 && File.ReadAllText(At(0)) == mine, "pasar la guía deja las búsquedas sueltas y lo del jugador");
                System.Collections.Generic.IEnumerable<string> Interrupted()
                {
                    yield return Search("PoB prueba");
                    throw new IOException("interrupción simulada");
                }
                var before = Directory.GetFiles(dir).ToDictionary(f => f, File.ReadAllText);
                bool interrupted = false;
                try { MarketSaves.Write(dir, Interrupted()); } catch (IOException) { interrupted = true; }
                Ok(interrupted && before.Count == Directory.GetFiles(dir).Length &&
                    before.All(p => File.ReadAllText(p.Key) == p.Value) && MarketSaves.HasGuide(dir), "restaura favoritos e índice tras fallo");
                var changed = MarketSaves.Mine(dir).First();
                File.WriteAllText(changed, Search("PoB Casco"));
                MarketSaves.Clear(dir);
                Ok(File.Exists(changed) && File.ReadAllText(changed) == Search("PoB Casco"), "respeta favorito editado aunque tenga nombre de guía");
                var query = Json.Write(new { type = "Ruby Ring", stats = new[] { new { type = "and", filters = new object[0] } } });
                var url = Trade.Url(query, "Test league / ñ");
                var start = Trade.WindowStart("msedge.exe", query, "Test league / ñ");
                Ok(start.FileName == "msedge.exe" && !start.UseShellExecute &&
                    start.Arguments.StartsWith("--app=\"" + url + "\" ") && url.StartsWith("https://www.pathofexile.com/trade2/search/poe2/Test%20league%20%2F%20%C3%B1/"), "ventana de comercio con liga escapada");
                var encoded = url.Substring(url.LastIndexOf('/') + 1).Replace('-', '+').Replace('_', '/');
                using (var data = new MemoryStream(Convert.FromBase64String(encoded)))
                using (var gzip = new System.IO.Compression.GZipStream(data, System.IO.Compression.CompressionMode.Decompress))
                using (var reader = new StreamReader(gzip))
                    Ok(reader.ReadToEnd() == query, "conserva la consulta completa de PoB");
                var w = Json.Read(MarketSaves.FromQuery("{\"stats\":[{\"type\":\"and\",\"filters\":[]},{\"type\":\"weight\",\"value\":{\"min\":0},\"filters\":[{\"id\":\"a\",\"value\":{\"weight\":5.25}}]}],\"filters\":{\"type_filters\":{\"filters\":{\"rarity\":{\"option\":\"nonunique\"}}}}}", "PoB Buscar X"));
                var group = w["query"]["stats"].First();
                Ok(w["query"]["stats"].Count == 1 && group["filters"].First()["value"]["weight"].Number == 5.25 && group["filters"].First()["disabled"].Exists && w["sort"]["statgroup.0"].Text == "desc" && w["query"]["filters"]["type_filters"]["filters"]["rarity"]["disabled"].Exists, "con pesos: ordena por la suma y saca los grupos vacíos");
                var off = Json.Read(MarketSaves.FromQuery("{\"stats\":[{\"type\":\"and\",\"filters\":[{\"id\":\"a\",\"disabled\":true},{\"id\":\"b\"}]}]}", "PoB X"))["query"]["stats"].First()["filters"].ToList();
                Ok(off[0]["disabled"].True && !off[1]["disabled"].True && off[1]["disabled"].Exists, "respeta lo que viene apagado");
                var s = Json.Read(MarketSaves.FromQuery("{\"type\":\"Ruby Ring\",\"stats\":[{\"type\":\"and\",\"filters\":[]}]}", "PoB Buscar X"));
                Ok(s["query"]["stats"].Count == 1 && s["sort"]["price"].Text == "asc" && s["query"]["type"].Text == "Ruby Ring", "sin pesos: ordena por precio");
                Ok(MarketSaves.NameFor("Cinturón", "Fine Belt") == "PoB Cinturon: Fine Belt", "nombre sin tildes");
                Ok(MarketSaves.NameFor("Arma", new string('x', 90)).Length == MarketSaves.MaxName, "nombre corto");
            }
            finally { if (Directory.Exists(dir)) Directory.Delete(dir, true); }
            Console.WriteLine(failed == 0 ? "TODO OK (" + total + ")" : "FALLARON " + failed + " de " + total);
            return failed == 0 ? 0 : 1;
        }
    }
}
