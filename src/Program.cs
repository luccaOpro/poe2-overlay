using System;
using System.IO;
using System.Linq;
using System.Threading;

namespace PobOverlay
{
    static class Program
    {
        [STAThread]
        static int Main(string[] a)
        {
            if (a.Length == 3 && a[0] == "--engine")
                return EngineHost.Run(a[1], Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "engine"), a[2]);
            // Números como en el juego y en PoB: 1,234.5
            System.Globalization.CultureInfo.DefaultThreadCurrentCulture = Thread.CurrentThread.CurrentCulture = System.Globalization.CultureInfo.InvariantCulture;
            if (a.Length == 3 && a[0] == "--shots") return new App(true, new[] { a[1], a[2] }).Run();
            Updater.WaitForPrevious(a);
            using (new Mutex(true, "PobOverlay.Single", out var first))
            {
                if (!first) return 0;
                // --any-window: para desarrollo, acepta items copiados fuera del juego.
                return new App(a.Contains("--any-window")) { JustUpdated = a.Contains("--updated") }.Run();
            }
        }
    }
}
