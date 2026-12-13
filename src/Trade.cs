using System;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Text;

namespace PobOverlay
{
    static class Trade
    {
        /// <summary>Mismo formato de link que usa PoB: la consulta viaja comprimida en la dirección.</summary>
        public static string Url(string query, string league)
        {
            using (var m = new MemoryStream())
            {
                using (var z = new GZipStream(m, CompressionLevel.Optimal, true)) { var b = Encoding.UTF8.GetBytes(query); z.Write(b, 0, b.Length); }
                var code = Convert.ToBase64String(m.ToArray()).Replace('+', '-').Replace('/', '_');
                return "https://www.pathofexile.com/trade2/search/poe2/" + Uri.EscapeDataString(league) + "/" + code;
            }
        }

        public static void Open(string query, string league) =>
            Process.Start(new ProcessStartInfo(Url(query, league)) { UseShellExecute = true });
    }
}
