using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace PobOverlay
{
    /// <summary>Pasa a inglés un item copiado con el juego en español, porque PoB solo lee inglés. La tabla es.tsv sale de tools/spanish.js.</summary>
    class SpanishItem
    {
        /// <summary>El item como lo copiaría el juego en inglés.</summary>
        public string Text;
        /// <summary>El nombre tal como se ve en el juego, para mostrarlo.</summary>
        public string[] Title;
        /// <summary>Propiedades con números que no están en la tabla: PoB no las va a contar.</summary>
        public readonly List<string> Missing = new List<string>();

        const string Rule = "--------";
        class Stat { public string Es, En; public bool Local; }
        class Affix { public string En; public string[] Texts; }
        class Base { public string Es, En, Class; public int Level; }

        class Table
        {
            public readonly Dictionary<string, string> Exact = Map(), Tags = Map(), Uniques = Map(), Gems = Map(), Classes = Map();
            public readonly List<KeyValuePair<string, string>> Labels = new List<KeyValuePair<string, string>>();
            public readonly Dictionary<string, List<string>> ClassIds = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
            public readonly Dictionary<string, List<Base>> Bases = new Dictionary<string, List<Base>>(StringComparer.OrdinalIgnoreCase);
            public readonly Dictionary<string, List<Affix>> Affixes = new Dictionary<string, List<Affix>>(StringComparer.OrdinalIgnoreCase);
            public readonly Dictionary<string, List<Stat>> Stats = new Dictionary<string, List<Stat>>(StringComparer.Ordinal);
            static Dictionary<string, string> Map() => new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        }

        static readonly Lazy<Table> table = new Lazy<Table>(Load);

        static void Put<T>(Dictionary<string, List<T>> map, string key, T value)
        {
            if (!map.TryGetValue(key, out var list)) map[key] = list = new List<T>();
            list.Add(value);
        }

        static Table Load()
        {
            var t = new Table();
            using (var r = new StreamReader(typeof(SpanishItem).Assembly.GetManifestResourceStream("es.tsv")))
                for (string line; (line = r.ReadLine()) != null;)
                {
                    var p = line.Split('\t');
                    if (p.Length < 3) continue;
                    switch (p[0])
                    {
                        case "L": t.Labels.Add(new KeyValuePair<string, string>(p[1], p[2])); break;
                        case "X": t.Exact[p[1]] = p[2]; break;
                        case "T": t.Tags[p[1]] = p[2]; break;
                        case "U": if (!t.Uniques.ContainsKey(p[1])) t.Uniques[p[1]] = p[2]; break;
                        case "G": if (!t.Gems.ContainsKey(p[1])) t.Gems[p[1]] = p[2]; break;
                        case "C": if (!t.Classes.ContainsKey(p[1])) t.Classes[p[1]] = p[2]; Put(t.ClassIds, p[1], p[3]); break;
                        case "B": Put(t.Bases, p[1], new Base { Es = p[1], En = p[2], Class = p[3], Level = int.Parse(p[4]) }); break;
                        case "AP": case "AS": Put(t.Affixes, p[0] + p[1], new Affix { En = p[2], Texts = p[3].Split('|') }); break;
                        case "S": Put(t.Stats, Key(p[1].Replace("\\n", " "), Slots), new Stat { Es = p[1].Replace("\\n", " "), En = p[2], Local = p[3] == "L" }); break;
                    }
                }
            return t;
        }

        // Un número copiado puede traer el rango: 50(45-54). En las plantillas el lugar es {0}.
        static readonly Regex Number = new Regex(@"[+\-−]?\d+(?:[.,]\d+)?(?:\([+\-−]?\d[\d.,]*[-–—][+\-−]?\d[\d.,]*\))?", RegexOptions.CultureInvariant);
        static readonly Regex Slots = new Regex(@"[+\-]?(?:\{\d\}|\d+(?:\.\d+)?)", RegexOptions.CultureInvariant);
        static readonly Regex Spaces = new Regex(@"\s+");
        static readonly Regex Suffix = new Regex(@"\s\((implicit|rune|enchant|crafted|fractured|desecrated|mutated|augmented)\)$");
        static string Key(string s, Regex numbers) => Spaces.Replace(numbers.Replace(s, "#"), " ").Trim().ToLowerInvariant();

        public static bool Is(string text) => text.StartsWith("Clase de objeto:", StringComparison.Ordinal) || text.StartsWith("Clase de objetos:", StringComparison.Ordinal);

        bool weapon;
        string[] lines;

        /// <summary>null si el texto no es un item del juego en español.</summary>
        public static SpanishItem Read(string text)
        {
            if (!Is(text)) return null;
            var item = new SpanishItem { lines = text.Replace("\r", "").Split('\n').Select(l => l.Trim()).ToArray() };
            return item.lines.Length > 2 && item.lines[1].StartsWith("Rareza:", StringComparison.Ordinal) ? item.Translate() : null;
        }

        static string After(string line) => line.Substring(line.IndexOf(':') + 1).Trim();

        SpanishItem Translate()
        {
            var t = table.Value;
            var output = new List<string>();
            string category = After(lines[0]), rarity = After(lines[1]);
            string kind = rarity.ToLowerInvariant() switch
            {
                "normal" => "Normal", "mágico" => "Magic", "raro" => "Rare", "único" => "Unique", "gema" => "Gem",
                "objetos monetarios" => "Currency", "moneda" => "Currency", "misión" => "Quest", _ => rarity
            };
            weapon = lines.Any(l => l.StartsWith("Ataques por segundo:", StringComparison.Ordinal));
            output.Add("Item Class: " + (t.Classes.TryGetValue(category, out var className) ? className : category));
            output.Add("Rarity: " + kind);

            int at = 2;
            var names = new List<string>();
            for (; at < lines.Length && lines[at] != Rule; at++)
                if (lines[at] != "" && !lines[at].StartsWith("No puedes usar este objeto", StringComparison.Ordinal)) names.Add(lines[at]);
            Title = names.ToArray();
            output.AddRange(Names(names, kind, category));

            for (; at < lines.Length; at++)
            {
                string line = lines[at];
                if (line == "" || line == Rule) { output.Add(line); continue; }
                if (line[0] == '(' && line.Length > 1 && char.IsLetter(line[1]))
                {
                    // Texto de ayuda, puede ocupar varias líneas.
                    while (at < lines.Length - 1 && !lines[at].EndsWith(")") && lines[at + 1] != Rule) at++;
                    continue;
                }
                if (line[0] == '{') { output.Add(Header(line)); continue; }
                if (t.Exact.TryGetValue(line, out var same)) { output.Add(same); continue; }
                if (line.StartsWith("Sin identificar", StringComparison.Ordinal)) { output.Add("Unidentified"); continue; }
                if (line.StartsWith("Requiere:", StringComparison.Ordinal)) { output.Add("Requires: " + Requirements(After(line))); continue; }
                var stat = StatAt(ref at);
                if (stat != null) { output.AddRange(stat); continue; }
                var property = Property(line);
                if (property != null) { output.Add(property); continue; }
                output.Add(line);
                if (kind != "Unique" && kind != "Currency" && kind != "Gem" && line.Any(char.IsDigit)) Missing.Add(line);
            }
            ResolveAffixes(output);
            Text = string.Join("\r\n", output);
            return this;
        }

        // ---------------------------------------------------------------- Nombre y base

        IEnumerable<string> Names(List<string> names, string kind, string category)
        {
            var t = table.Value;
            if (names.Count == 0) return names;
            string last = names[names.Count - 1];
            if (kind == "Unique" && names.Count > 1)
                return new[] { t.Uniques.TryGetValue(names[0], out var unique) ? unique : Plain(names[0]), BaseName(last, category, false) ?? last };
            if (kind == "Gem") return new[] { t.Gems.TryGetValue(last, out var gem) ? gem : BaseName(last, category, false) ?? last };
            var found = BaseName(last, category, kind == "Magic");
            if (found == null) return names;
            return names.Count > 1 ? new[] { Plain(names[0]), found } : new[] { found };
        }

        /// <summary>PoB no muestra bien las tildes: el nombre propio va sin ellas.</summary>
        static string Plain(string s) => new string(s.Normalize(NormalizationForm.FormD)
            .Where(c => System.Globalization.CharUnicodeInfo.GetUnicodeCategory(c) != System.Globalization.UnicodeCategory.NonSpacingMark).ToArray());

        /// <summary>La base en inglés. En los mágicos está dentro del nombre, junto a los afijos.</summary>
        string BaseName(string name, string category, bool inside)
        {
            var t = table.Value;
            name = Regex.Replace(name, @"\s(?:superior(?:es)?|excepcional(?:es)?)$", "", RegexOptions.IgnoreCase);
            table.Value.ClassIds.TryGetValue(category, out var ids);
            bool Fits(Base b) => ids == null || ids.Contains(b.Class);
            if (!t.Bases.TryGetValue(name, out var list) && inside)
                list = t.Bases.Where(p => Within(name, p.Key) && p.Value.Any(Fits)).OrderByDescending(p => p.Key.Length).Select(p => p.Value).FirstOrDefault();
            if (list == null) return null;
            var fit = list.Where(Fits).ToList();
            if (fit.Count == 0) fit = list;
            // Pocas bases comparten nombre en español: se elige la más alta que permite el nivel requerido.
            int level = lines.Where(l => l.StartsWith("Requiere:", StringComparison.Ordinal)).Select(l => Regex.Match(l, @"Nivel (\d+)"))
                .Where(m => m.Success).Select(m => int.Parse(m.Groups[1].Value)).DefaultIfEmpty(0).First();
            return (fit.Where(b => b.Level <= Math.Max(1, level)).OrderByDescending(b => b.Level).FirstOrDefault() ?? fit.OrderBy(b => b.Level).First()).En;
        }

        static bool Within(string name, string part)
        {
            int i = name.IndexOf(part, StringComparison.OrdinalIgnoreCase);
            return i >= 0 && (i == 0 || !char.IsLetter(name[i - 1])) && (i + part.Length == name.Length || !char.IsLetter(name[i + part.Length]));
        }

        // ---------------------------------------------------------------- Datos del item

        static string Requirements(string s)
        {
            s = Regex.Replace(s, @"\bNivel\b", "Level");
            s = Regex.Replace(s, @"\b(?:Fuerza|Fue)\b", "Str");
            s = Regex.Replace(s, @"\b(?:Destreza|Des)\b", "Dex");
            return Regex.Replace(s, @"\b(?:Inteligencia|Int)\b", "Int");
        }

        static string Property(string line)
        {
            int colon = line.IndexOf(':');
            if (colon < 1) return null;
            var t = table.Value;
            string label = line.Substring(0, colon), value = line.Substring(colon + 1).Trim();
            var found = t.Labels.FirstOrDefault(l => l.Key.Equals(label, StringComparison.OrdinalIgnoreCase)).Value;
            if (found == null) return null;
            if (found == "Radius")
                value = value.ToLowerInvariant() switch { "pequeño" => "Small", "mediano" => "Medium", "medio" => "Medium", "grande" => "Large", "muy grande" => "Very Large", "variable" => "Variable", _ => value };
            else if (found == "Grants Skill")
            {
                var m = Regex.Match(value, @"^(?:Nivel (\d+) )?(.+?)(?: \(Nivel (\d+)\))?$");
                string level = m.Groups[1].Success ? m.Groups[1].Value : m.Groups[3].Value, skill = m.Groups[2].Value;
                value = (level == "" ? "" : "Level " + level + " ") + (t.Gems.TryGetValue(skill, out var gem) ? gem : skill);
            }
            return found + ": " + value;
        }

        // ---------------------------------------------------------------- Propiedades

        /// <summary>Una propiedad puede ocupar varias líneas: se prueba primero con la más larga.</summary>
        List<string> StatAt(ref int at)
        {
            int most = 1;
            while (most < 6 && at + most < lines.Length && lines[at + most] != Rule && lines[at + most] != "" && lines[at + most][0] != '{') most++;
            for (int n = most; n > 0; n--)
            {
                string tail = "";
                var parts = new List<string>();
                for (int i = 0; i < n; i++)
                {
                    string l = lines[at + i];
                    int fixedValue = l.IndexOf(" — Valor fijo", StringComparison.Ordinal);
                    if (fixedValue > 0) { l = l.Substring(0, fixedValue); tail = " — Unscalable Value"; }
                    var suffix = Suffix.Match(l);
                    if (suffix.Success) { l = l.Substring(0, suffix.Index); tail = suffix.Value; }
                    parts.Add(l);
                }
                string joined = string.Join(" ", parts), lead = "";
                var found = Find(joined);
                if (found == null && joined.StartsWith("Vinculado: ", StringComparison.OrdinalIgnoreCase)) { lead = "Bonded: "; found = Find(joined.Substring(11)); }
                if (found == null) continue;
                at += n - 1;
                return found.Split(new[] { "\\n" }, StringSplitOptions.None).Select(l => lead + l + tail).ToList();
            }
            return null;
        }

        string Find(string line)
        {
            if (!table.Value.Stats.TryGetValue(Key(line, Number), out var list)) return null;
            var numbers = Number.Matches(line).Cast<Match>().Select(m => m.Value).ToList();
            var fit = list.Select(s => (Stat: s, Text: Fill(s, numbers))).Where(x => x.Text != null).ToList();
            if (fit.Count == 0) return null;
            // Lo mismo en español puede ser del arma o del personaje.
            return (fit.FirstOrDefault(x => x.Stat.Local == weapon).Text) ?? fit[0].Text;
        }

        static string Fill(Stat stat, List<string> numbers)
        {
            var values = new Dictionary<string, string>();
            var slots = Slots.Matches(stat.Es);
            if (slots.Count != numbers.Count) return null;
            for (int i = 0; i < slots.Count; i++)
            {
                string slot = slots[i].Value, n = Regex.Replace(numbers[i], @"(\d),(\d{1,2})(?!\d)", "$1.$2").Replace('−', '-');
                int open = slot.IndexOf('{');
                if (open < 0) { if (slot.TrimStart('+') != n.TrimStart('+')) return null; continue; } // número fijo de la frase
                values[slot.Substring(open)] = slot[0] == '-' ? n.TrimStart('-') : n;
            }
            bool ok = true;
            string text = Slots.Replace(stat.En, m =>
            {
                int open = m.Value.IndexOf('{');
                if (open < 0) return m.Value;
                if (!values.TryGetValue(m.Value.Substring(open), out var n)) { ok = false; return ""; }
                if (m.Value[0] == '+') return n[0] == '-' || n[0] == '+' ? n : "+" + n;
                if (m.Value[0] == '-') return "-" + n.TrimStart('+', '-');
                return n.TrimStart('+');
            });
            return ok ? text : null;
        }

        // ---------------------------------------------------------------- Copia avanzada (Ctrl+Alt+C)

        /// <summary>{ Mod. de prefijo "filoso" profanado (Grado: 3) — Daño } → { Desecrated Prefix Modifier "Razor-sharp" (Tier: 3) — Damage }</summary>
        static string Header(string line)
        {
            var t = table.Value;
            string s = line.Trim('{', '}', ' '), tags = "", increased = "";
            var parts = s.Split(new[] { " — " }, StringSplitOptions.None);
            s = parts[0];
            foreach (var part in parts.Skip(1))
            {
                var more = Regex.Match(part, @"^Aumentado un (.+)%$");
                if (more.Success) increased = " — " + more.Groups[1].Value + "% Increased";
                else tags = string.Join(", ", part.Split(',').Select(x => x.Trim()).Where(t.Tags.ContainsKey).Select(x => t.Tags[x]));
            }
            var name = Regex.Match(s, "\"([^\"]*)\"");
            string rest = name.Success ? s.Remove(name.Index, name.Length) : s;
            bool Has(string word) => rest.IndexOf(word, StringComparison.OrdinalIgnoreCase) >= 0;
            string type = Has("Mejoría de corrupción") ? "Corruption Enhancement" : Has("Mejoría") ? "Enhancement"
                : (Has("vaal") ? "Vaal " : "") + (Has("profanad") ? "Desecrated " : "") + (Has("fracturad") ? "Fractured " : "") + (Has("de fabricación") ? "Crafted " : "")
                + (Has("prefijo") ? "Prefix " : Has("sufijo") ? "Suffix " : Has("implícito") ? "Implicit " : Has("único") ? "Unique " : "") + "Modifier";
            if (name.Success) type += " \"" + name.Groups[1].Value.Trim() + "\"";
            var tier = Regex.Match(rest, @"\((Grado|Rango): (\d+)\)");
            if (tier.Success) type += (tier.Groups[1].Value == "Grado" ? " (Tier: " : " (Rank: ") + tier.Groups[2].Value + ")";
            return "{ " + type + (tags == "" ? "" : " — " + tags) + increased + " }";
        }

        /// <summary>El nombre del afijo se traduce al final: si hay varios iguales en español, decide la propiedad que tiene debajo.</summary>
        static void ResolveAffixes(List<string> output)
        {
            for (int i = 0; i < output.Count; i++)
            {
                if (!output[i].StartsWith("{ ")) continue;
                var m = Regex.Match(output[i], "(Prefix|Suffix) Modifier \"([^\"]*)\"");
                if (!m.Success || !table.Value.Affixes.TryGetValue("A" + m.Groups[1].Value[0] + m.Groups[2].Value, out var list)) continue;
                var below = output.Skip(i + 1).TakeWhile(l => l != Rule && !l.StartsWith("{")).Select(l => Key(Suffix.Replace(l, ""), Number)).ToList();
                var best = list.OrderByDescending(a => below.Count(a.Texts.Contains)).First();
                output[i] = output[i].Remove(m.Groups[2].Index, m.Groups[2].Length).Insert(m.Groups[2].Index, best.En);
            }
        }
    }
}
