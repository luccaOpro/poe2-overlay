using System;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Text;

namespace PobOverlay
{
    enum TradeTarget { Favorites, Window, Browser, Saved, Simulate }

    static class Trade
    {
        /// <summary>Mismo formato de link que usa PoB: la consulta viaja comprimida en la dirección.</summary>
        public static string NormalBase(string name) => Json.Write(new {
            type = name, status = new { option = "securable" },
            filters = new { type_filters = new { filters = new { rarity = new { option = "normal" } } } },
            stats = new[] { new { type = "and", filters = new object[0] } }
        });

        public static string Url(string query, string league)
        {
            using (var m = new MemoryStream())
            {
                using (var z = new GZipStream(m, CompressionLevel.Optimal, true)) { var b = Encoding.UTF8.GetBytes(query); z.Write(b, 0, b.Length); }
                var code = Convert.ToBase64String(m.ToArray()).Replace('+', '-').Replace('/', '_');
                return "https://www.pathofexile.com/trade2/search/poe2/" + Uri.EscapeDataString(league) + "/" + code;
            }
        }

        static string EdgePath()
        {
            foreach (var root in new[] { Environment.SpecialFolder.ProgramFilesX86, Environment.SpecialFolder.ProgramFiles, Environment.SpecialFolder.LocalApplicationData })
            {
                var folder = Environment.GetFolderPath(root);
                if (string.IsNullOrEmpty(folder)) continue;
                var path = Path.Combine(folder, "Microsoft", "Edge", "Application", "msedge.exe");
                if (File.Exists(path)) return path;
            }
            return null;
        }

        internal static ProcessStartInfo WindowStart(string exe, string query, string league) =>
            new ProcessStartInfo(exe, "--app=\"" + Url(query, league) + "\" --window-size=1120,800") { UseShellExecute = false };

        public static bool OpenWindow(string query, string league)
        {
            var exe = EdgePath();
            if (exe != null)
            {
                try { using (Process.Start(WindowStart(exe, query, league))) { } return true; }
                catch (System.ComponentModel.Win32Exception) { }
            }
            Open(query, league);
            return false;
        }

        public static void Open(string query, string league) =>
            Process.Start(new ProcessStartInfo(Url(query, league)) { UseShellExecute = true });
    }
}
