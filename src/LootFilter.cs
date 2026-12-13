using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace PobOverlay
{
    /// <summary>Lo que se pide poner arriba del filtro base.</summary>
    class FilterRules
    {
        public bool Bases = true, Uniques = true, Valuable = true;
        /// <summary>Bases de los lugares de la guía que no son únicos.</summary>
        public List<string> GuideBases = new List<string>();
        /// <summary>Únicos de la guía y su base.</summary>
        public List<(string Unique, string Base)> GuideUniques = new List<(string, string)>();
        /// <summary>Lo que vale algo según poe.ninja, en exaltados.</summary>
        public List<(string Name, double Ex)> Priced = new List<(string, double)>();
        public double MinEx = 10;
    }

    class FilterResult
    {
        public string Text = "";
        public int Bases, Uniques, Valuable;
        /// <summary>Nombres que se dejaron afuera porque el juego podría no conocerlos.</summary>
        public List<string> Skipped = new List<string>();
    }

    /// <summary>Arma un filtro de loot de PoE2: nuestras reglas arriba y un filtro base completo abajo. Sin Windows, para poder probarlo.</summary>
    static class LootFilter
    {
        public const string FileName = "PoB Overlay.filter";

        public static FilterResult Build(DateTime when, string baseName, string baseText, FilterRules rules, Func<string, bool> known)
        {
            var res = new FilterResult();
            var blocks = new StringBuilder();

            if (rules.Bases)
            {
                var names = new List<string>();
                foreach (var b in rules.GuideBases.Where(x => !string.IsNullOrWhiteSpace(x)).Select(x => x.Trim()).Distinct(StringComparer.OrdinalIgnoreCase))
                {
                    var ok = Valid(b, known).ToList();
                    if (ok.Count == 0) res.Skipped.Add(b);
                    names.AddRange(ok);
                }
                names = names.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
                res.Bases = names.Count;
                if (names.Count > 0)
                    blocks.Append(Block("Bases que pide la guía", "Normal Magic Rare", names, 38, "110 235 205 255", "70 200 175 255", "6 38 34 235", "Cyan", "Cyan Triangle", 1, "2 200"));
            }

            if (rules.Uniques)
            {
                var names = new List<string>();
                foreach (var u in rules.GuideUniques.Where(x => !string.IsNullOrWhiteSpace(x.Base)))
                {
                    var ok = Valid(u.Base.Trim(), known).ToList();
                    if (ok.Count == 0) res.Skipped.Add(u.Base.Trim());
                    names.AddRange(ok);
                }
                names = names.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
                res.Uniques = names.Count;
                if (names.Count > 0)
                    blocks.Append(Block("Únicos que pide la guía: " + string.Join(", ", rules.GuideUniques.Select(x => x.Unique).Where(x => !string.IsNullOrWhiteSpace(x)).Distinct().Take(12)), "Unique", names, 42, "255 255 255 255", "70 200 175 255", "6 38 34 245", "Cyan", "Cyan Star", 0, "3 250"));
            }

            if (rules.Valuable && baseText != null)
            {
                // Solo nombres que el filtro base ya usa como BaseType: así sabemos que el juego los conoce.
                var quoted = new HashSet<string>(QuotedBaseTypes(baseText), StringComparer.OrdinalIgnoreCase);
                var names = rules.Priced.Where(p => p.Ex >= rules.MinEx && quoted.Contains(p.Name) && p.Name.IndexOf('"') < 0).OrderByDescending(p => p.Ex).Select(p => p.Name).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
                res.Valuable = names.Count;
                if (names.Count > 0)
                    blocks.Append(Block("Moneda y runas valiosas (desde " + rules.MinEx.ToString("0.##", CultureInfo.InvariantCulture) + " ex)", null, names, 44, "255 220 120 255", "235 190 70 255", "45 33 4 240", "Yellow", "Yellow Star", 0, "6 300"));
            }

            var sb = new StringBuilder();
            sb.Append("#===============================================================================================================\n");
            sb.Append("# PoB Overlay: reglas de tu guía\n");
            sb.Append("# Creado el " + when.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture) + " con PoB Overlay.\n");
            sb.Append("# Base: " + (baseText == null ? "ninguna" : string.IsNullOrWhiteSpace(baseName) ? "sin nombre" : baseName.Trim()) + "\n");
            sb.Append("# Este archivo se rehace cada vez que lo creás de nuevo en PoB Overlay: no lo edites a mano.\n");
            sb.Append("#===============================================================================================================\n\n");
            sb.Append(blocks);
            if (baseText != null)
            {
                sb.Append("#===============================================================================================================\n");
                sb.Append("# Filtro base: " + (string.IsNullOrWhiteSpace(baseName) ? "sin nombre" : baseName.Trim()) + ". Lo que sigue es su contenido, con el crédito de su autor.\n");
                sb.Append(WithoutHeader(baseText));
                if (!baseText.EndsWith("\n")) sb.Append('\n');
            }
            res.Text = sb.ToString();
            return res;
        }

        static string Block(string title, string rarity, List<string> names, int size, string text, string border, string back, string effect, string icon, int iconSize, string sound)
        {
            var sb = new StringBuilder();
            sb.Append("Show # PoB Overlay: " + title.Replace('\n', ' ') + "\n");
            if (rarity != null) sb.Append("\tRarity " + rarity + "\n");
            sb.Append("\tBaseType == " + string.Join(" ", names.Select(n => "\"" + n + "\"")) + "\n");
            sb.Append("\tSetFontSize " + size + "\n");
            sb.Append("\tSetTextColor " + text + "\n");
            sb.Append("\tSetBorderColor " + border + "\n");
            sb.Append("\tSetBackgroundColor " + back + "\n");
            sb.Append("\tPlayAlertSound " + sound + "\n");
            sb.Append("\tPlayEffect " + effect + "\n");
            sb.Append("\tMinimapIcon " + iconSize + " " + icon + "\n\n");
            return sb.ToString();
        }

        /// <summary>El nombre tal cual, y la base común si es una versión rúnica ("Runemastered X" → "X"), solo si la tabla del juego tiene esa base.</summary>
        static IEnumerable<string> Valid(string name, Func<string, bool> known)
        {
            if (name.IndexOf('"') >= 0 || name.Contains("\n")) yield break;
            if (known(name)) yield return name;
            int sp = name.IndexOf(' ');
            if (sp > 0 && (name.StartsWith("Runemastered ") || name.StartsWith("Runeforged ")) && known(name.Substring(sp + 1).Trim())) yield return name.Substring(sp + 1).Trim();
        }

        static readonly Regex meta = new Regex(@"^#(Online Item Filter|[A-Za-z]+:)");
        static readonly Regex quote = new Regex("\"([^\"\\r\\n]+)\"");

        /// <summary>Los nombres entre comillas de las líneas BaseType del filtro.</summary>
        public static IEnumerable<string> QuotedBaseTypes(string text)
        {
            foreach (var line in text.Split('\n'))
            {
                var t = line.Trim();
                if (!t.StartsWith("BaseType", StringComparison.Ordinal)) continue;
                foreach (Match m in quote.Matches(t)) yield return m.Groups[1].Value;
            }
        }

        /// <summary>Sin las líneas de metadatos de arriba (#Online Item Filter, #name, #hash...): todo hasta la primera línea "#====".</summary>
        public static string WithoutHeader(string text)
        {
            text = text.Replace("\r\n", "\n");
            if (text.Length > 0 && text[0] == '﻿') text = text.Substring(1);
            int at = 0;
            while (at < text.Length)
            {
                int end = text.IndexOf('\n', at);
                var line = end < 0 ? text.Substring(at) : text.Substring(at, end - at);
                if (line.StartsWith("#===")) return text.Substring(at);
                if (!meta.IsMatch(line) && line.Trim() != "") return text.Substring(at); // ya no son metadatos: es el filtro mismo
                if (end < 0) return "";
                at = end + 1;
            }
            return "";
        }

        /// <summary>El nombre de un filtro online (línea "#name:").</summary>
        public static string NameOf(string text)
        {
            foreach (var line in text.Split('\n').Take(30))
                if (line.StartsWith("#name:")) return line.Substring(6).Trim();
            return "";
        }

        /// <summary>Fecha y base de un filtro que ya creamos, leídas de su encabezado. Vacío si no es nuestro.</summary>
        public static (string Created, string Base) ReadInfo(string file)
        {
            try
            {
                string created = "", baseName = "";
                foreach (var line in File.ReadLines(file).Take(8))
                {
                    if (line.StartsWith("# Creado el ")) created = line.Substring(12).Replace(" con PoB Overlay.", "").Trim();
                    else if (line.StartsWith("# Base: ")) baseName = line.Substring(8).Trim();
                }
                return (created, baseName);
            }
            catch (IOException) { return ("", ""); }
        }

        /// <summary>Escribe sin BOM a un .tmp y reemplaza. Nunca toca otro archivo.</summary>
        public static void Save(string file, string text)
        {
            var tmp = file + ".tmp";
            File.WriteAllText(tmp, text, new UTF8Encoding(false));
            if (File.Exists(file)) File.Replace(tmp, file, null); else File.Move(tmp, file);
        }
    }
}
