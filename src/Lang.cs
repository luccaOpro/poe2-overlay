using System;
using System.Linq;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;

namespace PobOverlay
{
    static class Lang
    {
        public static bool English;
        static readonly Dictionary<string,string> text = Load();
        static Dictionary<string,string> Load()
        {
            var map = new Dictionary<string,string>(StringComparer.Ordinal);
            using (var r = new StreamReader(typeof(Lang).Assembly.GetManifestResourceStream("en.tsv")))
            {
                string line;
                while ((line = r.ReadLine()) != null)
                {
                    var fields = line.Split('\t');
                    if (fields.Length == 2) map[fields[0]] = fields[1];
                }
            }
            return map;
        }
        // Keep all trade identifiers, settings and query data in their original language.
        static readonly Lazy<Regex> parts = new Lazy<Regex>(() => new Regex(@"(?<![\p{L}])(?:" +
            string.Join("|", text.Keys.Where(k => k.Length > 2).OrderByDescending(k => k.Length).Select(Regex.Escape)) +
            @")(?![\p{L}])", RegexOptions.CultureInvariant));
        public static string T(string value)
        {
            if (!English || string.IsNullOrEmpty(value)) return value;
            if (value.StartsWith("Búsqueda en el navegador", StringComparison.Ordinal)) return "Browser search" + value.Substring("Búsqueda en el navegador".Length);
            if (text.TryGetValue(value, out string translated)) return translated;
            if (value.Length < 3 || !value.Any(char.IsLetter)) return value;
            return parts.Value.Replace(value, m => text[m.Value]);
        }
    }
}
