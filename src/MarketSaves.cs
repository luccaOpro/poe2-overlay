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
        public const string Prefix = "PoB ";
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

        static bool Ours(string file)
        {
            // Ante la duda (no se lee, está a medio escribir) es del jugador.
            try { return Json.Read(File.ReadAllText(file))["display_name"].Text.StartsWith(Prefix, StringComparison.Ordinal); }
            catch (Exception e) when (e is ArgumentException || e is InvalidOperationException || e is IOException || e is UnauthorizedAccessException) { return false; }
        }

        public static List<string> Mine(string folder) =>
            Enumerable.Range(0, Places).Select(i => FileOf(folder, i)).Where(f => File.Exists(f) && Ours(f)).ToList();

        /// <summary>Reemplaza los nuestros por estos, en los lugares libres. Devuelve cuántos entraron.</summary>
        public static int Write(string folder, IEnumerable<string> searches)
        {
            Directory.CreateDirectory(folder);
            Clear(folder);
            int n = 0, i = 0;
            foreach (var json in searches)
            {
                while (i < Places && File.Exists(FileOf(folder, i))) i++;
                if (i >= Places) break;
                // CreateNew: si el juego ocupó el lugar recién, no se pisa.
                using (var f = new FileStream(FileOf(folder, i), FileMode.CreateNew, FileAccess.Write))
                {
                    var bytes = new UTF8Encoding(false).GetBytes(json);
                    f.Write(bytes, 0, bytes.Length);
                }
                n++;
            }
            return n;
        }

        public static void Clear(string folder) { foreach (var f in Mine(folder)) File.Delete(f); }
    }
}
