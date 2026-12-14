using System;
using System.IO;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;

namespace PobOverlay
{
    static class Settings
    {
        public static readonly string Folder = Path.Combine(Path.GetTempPath(), "pob-link-test-" + Guid.NewGuid().ToString("N"));
    }

    static class Tests
    {
        static readonly string root = AppDomain.CurrentDomain.BaseDirectory;
        static readonly string dir = Path.Combine(Settings.Folder, "pob");
        static void Check(bool ok, string message)
        {
            if (!ok) throw new Exception(message);
            Console.WriteLine("OK " + message);
        }
        static async Task Reply(string folder, string response)
        {
            var request = Path.Combine(folder, "pedido");
            for (int i = 0; i < 200 && !File.Exists(request); i++) await Task.Delay(20);
            var id = File.ReadAllText(request).Split('|')[0];
            File.Move(request, Path.Combine(folder, "recibido." + id));
            File.WriteAllText(Path.Combine(folder, "temp"), response);
            File.Move(Path.Combine(folder, "temp"), Path.Combine(folder, "respuesta." + id));
        }
        static string Body(string name) => "ok\n" + Json.Write(new { character = new { name, equipment = new object[0], passives = new object[0] } });
        static async Task Main(string[] args)
        {
            if (args.Length > 0)
            {
                await Reply(Environment.GetEnvironmentVariable("POB_OVERLAY_DIR"), Body("Demo"));
                await Task.Delay(250);
                return;
            }
            Directory.CreateDirectory(dir);
            try
            {
                var marker = Path.Combine(dir, "conectado");
                void Pulse() => File.WriteAllText(marker, Process.GetCurrentProcess().Id + "|3");
                bool hidden = false;
                Task<string> Import() => PobLink.Import(root, "Demo", CancellationToken.None, () => hidden = true);
                File.WriteAllText(marker, Process.GetCurrentProcess().Id + "|2");
                Check(PobLink.StateOf(root) == PobLink.State.Separate, "un marcador sin pulso no indica conexión");
                var call = Import();
                await Reply(dir, Body("Demo"));
                Check((await call).Contains("Demo") && !hidden, "una ventana abierta con el enlace anterior puede importar");
                Pulse();
                Check(PobLink.StateOf(root) == PobLink.State.Connected, "pulso vigente del proceso visible");
                File.SetLastWriteTimeUtc(marker, DateTime.UtcNow.AddSeconds(-10));
                Check(PobLink.StateOf(root) == PobLink.State.Separate, "pulso vencido tras inactividad");
                Pulse();
                Check(PobLink.StateOf(root) == PobLink.State.Connected, "un pulso nuevo restaura el enlace");
                call = Import();
                await Reply(dir, Body("Demo"));
                Check((await call).Contains("Demo") && !hidden, "respuesta de la ventana visible");
                foreach (string bad in new[] { Body("Otro"), "ok\n{}", "ok\n{\"character\":{\"name\":\"Demo\"}}", "sesion" })
                {
                    call = Import();
                    await Reply(dir, bad);
                    bool failed = false;
                    try { await call; } catch (PobLink.Failed) { failed = true; }
                    Check(failed && !hidden, "rechaza respuesta inválida sin duplicar");
                }
                Pulse();
                call = Import();
                var second = Import();
                await Reply(dir, Body("Demo"));
                await call;
                await Reply(dir, Body("Demo"));
                Check((await second).Contains("Demo") && !hidden, "las importaciones concurrentes conservan sus pedidos");
                using (var cancel = new CancellationTokenSource(120))
                {
                    try { await PobLink.Import(root, "Demo", cancel.Token, () => hidden = true); throw new Exception(); }
                    catch (OperationCanceledException) { Check(!File.Exists(Path.Combine(dir, "pedido")), "cancelación limpia"); }
                }
                Pulse();
                Check((await Import()).Contains("Demo") && hidden && !File.Exists(Path.Combine(dir, "pedido")), "recuperación sin acuse de la ventana visible");
                hidden = false;
                File.SetLastWriteTimeUtc(marker, DateTime.UtcNow.AddSeconds(-10));
                Check((await Import()).Contains("Demo") && hidden, "recuperación con pulso vencido");
                hidden = false;
                File.Delete(marker);
                Check((await Import()).Contains("Demo") && hidden, "ventana separada");
            }
            finally { Directory.Delete(Settings.Folder, true); }
        }
    }
}
