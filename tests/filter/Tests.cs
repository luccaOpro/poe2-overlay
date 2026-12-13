using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace PobOverlay
{
    static class Tests
    {
        static int fails, total;
        static void Ok(bool c, string what) { total++; if (!c) fails++; Console.WriteLine((c ? "  ok   " : "  FALLA ") + what); }

        // Filtro online inventado, con el encabezado de metadatos que baja el juego.
        const string Sample =
            "#Online Item Filter\n#name:muestra\n#version:1.0.0\n#realm:poe2\n#errors:\n#hash:abc123\n#lastUpdate:2026-12-13T00:03:22Z\n" +
            "#===============================================================================================================\n" +
            "# Filtro de Ejemplo - AUTOR: Alguien\n" +
            "#===============================================================================================================\n\n" +
            "Show # tier s\n\tClass == \"Stackable Currency\"\n\tBaseType == \"Divine Orb\" \"Mirror of Kalandra\" \"Ancient Rib\"\n\tSetFontSize 45\n\n" +
            "Show # runas\n\tBaseType == \"Greater Desert Rune\" \"Lesser Rune\"\n\tSetFontSize 40\n\n" +
            "Hide\n";

        static readonly HashSet<string> Table = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "Ironhead Spear", "Runemastered Ironhead Spear", "Lattice Sandals", "Heavy Belt", "Ruby Ring", "Ring" };
        static bool Known(string s) => Table.Contains(s);
        static readonly DateTime When = new DateTime(2026, 12, 13, 14, 5, 0);

        static FilterRules Rules() => new FilterRules
        {
            GuideBases = { "Runemastered Ironhead Spear", "Lattice Sandals", "Ruby Ring", "Base Que No Existe" },
            GuideUniques = { ("Headhunter", "Heavy Belt") },
            Priced = { ("Divine Orb", 115), ("Mirror of Kalandra", 90000), ("Ancient Rib", 4), ("Greater Desert Rune", 30), ("Lesser Rune", 0.2), ("Orbe Inventado", 500) },
            MinEx = 10,
        };

        static int Main()
        {
            Console.WriteLine("Encabezado del filtro base");
            var body = LootFilter.WithoutHeader(Sample);
            Ok(body.StartsWith("#====") && !body.Contains("#hash") && !body.Contains("#Online Item Filter") && !body.Contains("#name:muestra"), "se sacan las líneas de metadatos");
            Ok(body.Contains("AUTOR: Alguien"), "el crédito del autor queda");
            Ok(LootFilter.WithoutHeader("# Mi filtro\nShow\n").StartsWith("# Mi filtro"), "un filtro sin metadatos queda entero");
            Ok(LootFilter.NameOf(Sample) == "muestra", "el nombre sale de #name");

            Console.WriteLine("Reglas");
            var r = LootFilter.Build(When, "muestra", Sample, Rules(), Known);
            var t = r.Text;
            Ok(t.IndexOf("PoB Overlay: Bases que pide la guía") < t.IndexOf("Show # tier s"), "nuestras reglas van arriba del filtro base");
            Ok(t.Contains("BaseType == \"Runemastered Ironhead Spear\" \"Ironhead Spear\" \"Lattice Sandals\" \"Ruby Ring\"\n"), "base rúnica: el nombre y la base común; otras no se recortan");
            Ok(!t.Contains("Base Que No Existe") && r.Skipped.Contains("Base Que No Existe"), "una base desconocida se deja afuera y se avisa");
            Ok(!t.Contains("\"Sandals\""), "sin la primera palabra solo si esa base existe");
            Ok(t.Contains("Rarity Normal Magic Rare"), "la regla de bases mira Normal, Magic y Rare");
            Ok(t.Contains("Rarity Unique\n\tBaseType == \"Heavy Belt\""), "únicos: Rarity Unique y la base");
            Ok(t.Contains("\"Divine Orb\" \"Mirror of Kalandra\" \"Greater Desert Rune\"") || t.Contains("\"Mirror of Kalandra\" \"Divine Orb\" \"Greater Desert Rune\""), "valiosos: los que valen más que el mínimo");
            Ok(!t.Contains("PoB Overlay: Moneda y runas valiosas (desde 10 ex)\n\tBaseType == \"Ancient Rib\"") && r.Valuable == 3, "los baratos no entran");
            Ok(!t.Contains("Orbe Inventado"), "un nombre que el filtro base no usa no entra");
            Ok(t.Contains("# Creado el 2026-12-13 14:05") && t.Contains("# Base: muestra"), "el encabezado dice cuándo y con qué base");
            Ok(t.Contains("Hide\n") && t.TrimEnd().EndsWith("Hide"), "el contenido del filtro base va completo");
            Ok(!t.Contains("#hash:abc123"), "el filtro final no trae los metadatos del base");

            Console.WriteLine("Casos borde");
            var none = LootFilter.Build(When, "", null, Rules(), Known);
            Ok(none.Valuable == 0 && !none.Text.Contains("valiosas") && none.Text.Contains("# Base: ninguna"), "sin filtro base no hay regla de valiosos");
            Ok(none.Text.Contains("PoB Overlay: Bases que pide la guía") && none.Bases == 4, "sin base igual salen las de la guía");
            var off = Rules(); off.Bases = false; off.Uniques = false; off.Valuable = false;
            var plain = LootFilter.Build(When, "muestra", Sample, off, Known);
            Ok(!plain.Text.Contains("Show # PoB Overlay"), "con todo apagado quedan solo el encabezado y el base");
            var quotes = Rules(); quotes.GuideBases.Add("Mala \"Base\"");
            Ok(!LootFilter.Build(When, "m", Sample, quotes, Known).Text.Contains("Mala"), "un nombre con comillas no entra");
            Ok(LootFilter.QuotedBaseTypes("\tBaseType == \"A\" \"B C\"\n\tClass == \"X\"\n").SequenceEqual(new[] { "A", "B C" }), "solo se leen las líneas BaseType");

            Console.WriteLine("Archivo");
            var dir = Path.Combine(Path.GetTempPath(), "pob-filter-test-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            var file = Path.Combine(dir, LootFilter.FileName);
            var other = Path.Combine(dir, "otro.filter");
            File.WriteAllText(other, "no me toques");
            LootFilter.Save(file, t);
            var bytes = File.ReadAllBytes(file);
            Ok(!(bytes.Length > 2 && bytes[0] == 0xEF && bytes[1] == 0xBB), "UTF-8 sin BOM");
            Ok(!File.Exists(file + ".tmp"), "no queda el .tmp");
            LootFilter.Save(file, t + "# otra vez\n");
            Ok(File.ReadAllText(file).EndsWith("# otra vez\n"), "se puede volver a crear");
            Ok(File.ReadAllText(other) == "no me toques" && Directory.GetFiles(dir).Length == 2, "no toca ningún otro archivo");
            var info = LootFilter.ReadInfo(file);
            Ok(info.Created == "2026-12-13 14:05" && info.Base == "muestra", "se lee de nuevo cuándo y con qué base");
            try { Directory.Delete(dir, true); } catch (IOException) { }

            Console.WriteLine(fails == 0 ? "TODO OK (" + total + ")" : "FALLARON " + fails + " de " + total);
            return fails == 0 ? 0 : 1;
        }
    }
}
