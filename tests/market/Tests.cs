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
                string mine = File.ReadAllText(At(0));
                Ok(MarketSaves.Write(dir, new[] { Search("PoB A"), Search("PoB B") }) == 2, "guarda con lugares ocupados");
                Ok(File.ReadAllText(At(0)) == mine && File.ReadAllText(At(2)) == "{ roto" && File.ReadAllText(At(3)) == "" && File.ReadAllText(At(5)).Contains("PoBre"), "no toca lo del jugador ni lo que no se entiende");
                Ok(File.ReadAllText(At(1)).Contains("PoB A") && File.ReadAllText(At(4)).Contains("PoB B"), "usa los lugares libres");
                Ok(MarketSaves.Write(dir, Enumerable.Range(0, 30).Select(i => Search("PoB " + i))) == 16 && Directory.GetFiles(dir).Length == 20, "no pasa de 20");
                Ok(File.ReadAllBytes(At(1))[0] == '{', "sin BOM");
                MarketSaves.Clear(dir);
                Ok(Directory.GetFiles(dir).Length == 4 && File.ReadAllText(At(0)) == mine, "quitar saca solo los nuestros");
                Ok(MarketSaves.NameFor("Cinturón", "Fine Belt") == "PoB Cinturon: Fine Belt", "nombre sin tildes");
                Ok(MarketSaves.NameFor("Arma", new string('x', 90)).Length == MarketSaves.MaxName, "nombre corto");
            }
            finally { if (Directory.Exists(dir)) Directory.Delete(dir, true); }
            Console.WriteLine(failed == 0 ? "TODO OK (" + total + ")" : "FALLARON " + failed + " de " + total);
            return failed == 0 ? 0 : 1;
        }
    }
}
