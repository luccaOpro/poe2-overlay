using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;

namespace PobOverlay
{
    /// <summary>Pinta con el color del juego las palabras de un texto (Life, Mana, Fire...) y resalta los números.</summary>
    static class Words
    {
        static readonly Dictionary<string, string> keys = new Dictionary<string, string>(System.StringComparer.OrdinalIgnoreCase)
        {
            ["Life"] = "Life", ["Mana"] = "Mana", ["Energy Shield"] = "Shield", ["Spirit"] = "Spirit",
            ["Fire"] = "Fire", ["Cold"] = "Cold", ["Lightning"] = "Lightning", ["Chaos"] = "Chaos",
            ["Physical"] = "Physical", ["Phys"] = "Physical",
            ["Strength"] = "Strength", ["Dexterity"] = "Dexterity", ["Intelligence"] = "Intelligence",
            ["Armour"] = "Armour", ["Evasion"] = "Evasion", ["Evasion Rating"] = "Evasion", ["Evade"] = "Evasion",
            ["Minion"] = "Minion", ["Minions"] = "Minion", ["Critical"] = "Critical", ["Crit"] = "Critical",
        };

        // Las frases más largas primero, y solo palabras enteras: "Life" no se pinta dentro de "Lifetime".
        static readonly Regex find = new Regex(
            @"(?<![\p{L}\p{N}_])(?:(?<w>" + string.Join("|", keys.Keys.OrderByDescending(k => k.Length).Select(Regex.Escape)) + @")(?![\p{L}\p{N}_])|(?<n>[+\-]?\d[\d,]*(?:\.\d+)?%?))",
            RegexOptions.IgnoreCase);

        /// <summary>Clave de color para una palabra o frase, o null.</summary>
        public static string KeyOf(string word) => keys.TryGetValue(word, out var k) ? k : null;

        public static IEnumerable<Inline> Runs(string text, string baseKey = "Text", bool numbers = true)
        {
            int at = 0;
            foreach (Match m in find.Matches(text ?? ""))
            {
                if (m.Index > at) yield return Run(text.Substring(at, m.Index - at), baseKey, false);
                bool word = m.Groups["w"].Success;
                if (word) yield return Run(m.Value, keys[m.Value], true);
                else yield return Run(m.Value, numbers ? "Text" : baseKey, numbers);
                at = m.Index + m.Length;
            }
            if (text != null && at < text.Length) yield return Run(text.Substring(at), baseKey, false);
        }

        static Run Run(string s, string key, bool strong)
        {
            var r = new Run(s);
            r.SetResourceReference(TextElement.ForegroundProperty, key);
            if (strong) r.FontWeight = FontWeights.SemiBold;
            return r;
        }

        public static TextBlock Rich(string text, string baseKey = "Text", double size = 12.5, bool numbers = true)
        {
            var t = new TextBlock { FontSize = size, TextWrapping = TextWrapping.Wrap };
            t.SetResourceReference(TextBlock.ForegroundProperty, baseKey);
            foreach (var r in Runs(Lang.T(text), baseKey, numbers)) t.Inlines.Add(r);
            return t;
        }
    }
}
