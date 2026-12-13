using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;

namespace PobOverlay
{
    // El Log real vive en Engine.cs; acá alcanza con que no escriba nada.
    static class Log { public static void Write(string s) { Console.WriteLine("    log: " + s); } }

    static class Tests
    {
        static int fails, total;
        static HttpListener srv;
        static string prefix, apiJson = "", route404;
        static byte[] zipBytes = new byte[0];
        static readonly string Root = Path.Combine(Path.GetTempPath(), "pob-updater-test-" + Guid.NewGuid().ToString("N"));

        static void Ok(bool c, string what) { total++; if (!c) fails++; Console.WriteLine((c ? "  ok   " : "  FALLA ") + what); }

        static string Sha(byte[] b) { using (var s = SHA256.Create()) return string.Concat(s.ComputeHash(b).Select(x => x.ToString("x2"))); }

        static byte[] MakeZip(params (string name, string text)[] files)
        {
            var ms = new MemoryStream();
            using (var z = new ZipArchive(ms, ZipArchiveMode.Create, true))
                foreach (var f in files)
                    using (var w = new StreamWriter(z.CreateEntry(f.name).Open())) w.Write(f.text);
            return ms.ToArray();
        }

        static string Release(string tag, string digest, bool draft = false, bool pre = false, string asset = null)
        {
            var name = asset ?? "PobOverlay-" + tag.TrimStart('v') + ".zip";
            var d = digest == null ? "" : ",\"digest\":\"" + digest + "\"";
            return "{\"tag_name\":\"" + tag + "\",\"draft\":" + (draft ? "true" : "false") + ",\"prerelease\":" + (pre ? "true" : "false") +
                   ",\"assets\":[{\"name\":\"" + name + "\",\"size\":" + zipBytes.Length + d + ",\"browser_download_url\":\"" + prefix + "asset.zip\"}]}";
        }

        static void Serve()
        {
            Task.Run(() =>
            {
                while (srv.IsListening)
                {
                    HttpListenerContext c;
                    try { c = srv.GetContext(); } catch { return; }
                    var p = c.Request.Url.AbsolutePath;
                    byte[] body = new byte[0];
                    c.Response.StatusCode = 200;
                    if (p == "/api") { if (route404 != null) c.Response.StatusCode = 404; else body = Encoding.UTF8.GetBytes(apiJson); }
                    else if (p == "/asset.zip") body = zipBytes;
                    else if (p == "/redir") { c.Response.StatusCode = 302; c.Response.RedirectLocation = prefix + "asset.zip"; }
                    else if (p == "/evil") { c.Response.StatusCode = 302; c.Response.RedirectLocation = "http://evil.example/x.zip"; }
                    else c.Response.StatusCode = 404;
                    c.Response.OutputStream.Write(body, 0, body.Length);
                    c.Response.Close();
                }
            });
        }

        static string Fresh(string name) { var d = Path.Combine(Root, name); Directory.CreateDirectory(d); return d; }

        static void Install(string dir, string ver)
        {
            Directory.CreateDirectory(Path.Combine(dir, "engine"));
            File.WriteAllText(Path.Combine(dir, "PobOverlay.exe"), "exe " + ver);
            File.WriteAllText(Path.Combine(dir, "engine", "boot.lua"), "boot " + ver);
            File.WriteAllText(Path.Combine(dir, "engine", "api.lua"), "api " + ver);
        }

        static Updater Make(string name, string cur, string api = null)
        {
            var install = Fresh(name + "-app");
            Install(install, cur);
            return new Updater((api ?? prefix + "api"), u => u.Scheme == "http" && u.Host == "localhost", install, Path.Combine(Root, name + "-work"), Version.Parse(cur));
        }

        static string Read(string dir, string rel) => File.ReadAllText(Path.Combine(dir, rel));
        static string InstallDir(string name) => Path.Combine(Root, name + "-app");

        static byte[] GoodZip() => MakeZip(("PobOverlay.exe", "exe NEW"), ("engine/boot.lua", "boot NEW"), ("engine/api.lua", "api NEW"), ("engine/extra.lua", "extra NEW"));

        static async Task Main2()
        {
            Console.WriteLine("Version");
            zipBytes = GoodZip();
            apiJson = Release("v0.3.0", "sha256:" + Sha(zipBytes));
            Ok((await Make("v1", "0.2.0").Check())?.Version.ToString() == "0.3.0", "mas nueva devuelve 0.3.0");
            apiJson = Release("v0.2.0", "sha256:" + Sha(zipBytes));
            var same = Make("v2", "0.2.0");
            Ok(await same.Check() == null && !same.Failed, "igual devuelve null sin error");
            apiJson = Release("v0.1.9", "sha256:" + Sha(zipBytes));
            Ok(await Make("v3", "0.2.0").Check() == null, "mas vieja devuelve null");
            apiJson = Release("v0.3.0", "sha256:" + Sha(zipBytes), pre: true);
            Ok(await Make("v4", "0.2.0").Check() == null, "prerelease ignorado");
            apiJson = Release("v0.3.0", "sha256:" + Sha(zipBytes), draft: true);
            Ok(await Make("v5", "0.2.0").Check() == null, "draft ignorado");
            apiJson = Release("v0.3.0", "sha256:" + Sha(zipBytes), asset: "otro.zip");
            Ok(await Make("v6", "0.2.0").Check() == null, "release sin el asset esperado devuelve null");
            apiJson = "no es json";
            var broken = Make("v7", "0.2.0");
            Ok(await broken.Check() == null && broken.Failed, "JSON roto devuelve null sin tirar y marca el error");
            route404 = "x";
            var gone = Make("v8", "0.2.0");
            Ok(await gone.Check() == null && gone.Failed, "404 devuelve null y marca el error");
            route404 = null;
            var off = Make("v9", "0.2.0", "http://localhost:1/api");
            Ok(await off.Check() == null && off.Failed, "sin red devuelve null y marca el error");
            apiJson = Release("v0.3.0", "sha256:" + Sha(zipBytes));
            var again = Make("v10", "0.2.0");
            Ok(await again.Check() != null && !again.Failed, "una consulta buena limpia el error");

            Console.WriteLine("Descarga");
            apiJson = Release("v0.3.0", "sha256:" + Sha(zipBytes));
            var u = Make("d1", "0.2.0"); var info = await u.Check(); await u.Download(info);
            Ok(u.Ready && File.Exists(Path.Combine(Root, "d1-work", "new", "engine", "boot.lua")), "digest correcto: baja y descomprime");

            apiJson = Release("v0.3.0", "sha256:" + new string('0', 64));
            u = Make("d2", "0.2.0"); await u.Download(await u.Check());
            Ok(!u.Ready && u.Message != "" && !Directory.Exists(Path.Combine(Root, "d2-work", "new")), "digest distinto: rechaza");

            apiJson = Release("v0.3.0", null);
            u = Make("d3", "0.2.0"); await u.Download(await u.Check());
            Ok(!u.Ready && u.Message != "", "sin digest: rechaza");

            zipBytes = MakeZip(("PobOverlay.exe", "x"), ("engine/boot.lua", "x"), ("../evil.txt", "mal"));
            apiJson = Release("v0.3.0", "sha256:" + Sha(zipBytes));
            u = Make("d4", "0.2.0"); await u.Download(await u.Check());
            Ok(!u.Ready && !File.Exists(Path.Combine(Root, "evil.txt")) && !File.Exists(Path.Combine(Root, "d4-work", "evil.txt")), "zip con ../ rechazado, nada escrito afuera");

            zipBytes = MakeZip(("PobOverlay.exe", "x"));
            apiJson = Release("v0.3.0", "sha256:" + Sha(zipBytes));
            u = Make("d5", "0.2.0"); await u.Download(await u.Check());
            Ok(!u.Ready, "zip sin engine/boot.lua rechazado");

            zipBytes = GoodZip();
            apiJson = Release("v0.3.0", "sha256:" + Sha(zipBytes)).Replace("asset.zip", "redir");
            u = Make("d6", "0.2.0"); await u.Download(await u.Check());
            Ok(u.Ready, "sigue una redireccion permitida");

            apiJson = Release("v0.3.0", "sha256:" + Sha(zipBytes)).Replace("asset.zip", "evil");
            u = Make("d7", "0.2.0"); await u.Download(await u.Check());
            Ok(!u.Ready, "redireccion a host no permitido rechazada");

            apiJson = Release("v0.3.0", "sha256:" + Sha(zipBytes)).Replace("\"size\":" + zipBytes.Length, "\"size\":" + (60L * 1024 * 1024));
            u = Make("d8", "0.2.0"); await u.Download(await u.Check());
            Ok(!u.Ready, "tamaño declarado sobre 50 MB rechazado");

            var prod = new Updater();
            var okHost = typeof(Updater).GetField("urlOk", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).GetValue(prod) as Func<Uri, bool>;
            Ok(okHost(new Uri("https://github.com/a/b")) && okHost(new Uri("https://objects.githubusercontent.com/x")) && !okHost(new Uri("http://github.com/x")) && !okHost(new Uri("https://evilgithub.com/x")) && !okHost(new Uri("https://githubusercontent.com.evil.io/x")), "hosts por defecto: solo https github.com y *.githubusercontent.com");

            Console.WriteLine("Aplicar");
            apiJson = Release("v0.3.0", "sha256:" + Sha(zipBytes));
            u = Make("a1", "0.2.0"); await u.Download(await u.Check());
            var app = InstallDir("a1");
            File.WriteAllText(Path.Combine(app, "usuario.txt"), "mio");
            Ok(u.Swap(), "Swap devuelve true");
            Ok(Read(app, "PobOverlay.exe") == "exe NEW" && Read(app, "engine/boot.lua") == "boot NEW" && Read(app, "engine/extra.lua") == "extra NEW", "archivos nuevos en su lugar");
            Ok(Read(app, ".previous/PobOverlay.exe") == "exe 0.2.0" && Read(app, "usuario.txt") == "mio", "anterior en .previous y archivos ajenos intactos");
            u.CleanLeftovers();
            Ok(!Directory.Exists(Path.Combine(app, ".previous")) && !Directory.Exists(Path.Combine(Root, "a1-work")), "limpieza de sobrantes");

            u = Make("a2", "0.2.0"); await u.Download(await u.Check());
            app = InstallDir("a2");
            bool swapped;
            using (new FileStream(Path.Combine(app, "engine", "boot.lua"), FileMode.Open, FileAccess.Read, FileShare.None))
                swapped = u.Swap();
            Ok(!swapped && u.Message != "", "Swap falla si un archivo esta tomado");
            Ok(Read(app, "PobOverlay.exe") == "exe 0.2.0" && Read(app, "engine/boot.lua") == "boot 0.2.0" && Read(app, "engine/api.lua") == "api 0.2.0" && !File.Exists(Path.Combine(app, "engine", "extra.lua")), "rollback: vuelve todo a la version anterior");


            Console.WriteLine("Espera del proceso anterior");
            var sw = System.Diagnostics.Stopwatch.StartNew();
            Updater.WaitForPrevious(new[] { "--updated", "999999" });
            Updater.WaitForPrevious(new[] { "--any-window" });
            Ok(sw.ElapsedMilliseconds < 2000, "pid inexistente o sin argumento no espera");

            Console.WriteLine("Inicio con Windows");
            var nm = "PobOverlayTest-" + Guid.NewGuid().ToString("N");
            try
            {
                Ok(!Autostart.IsEnabled(nm, @"C:\x y\a.exe"), "arranca apagado");
                Autostart.Enable(nm, @"C:\x y\a.exe");
                Ok(Autostart.IsEnabled(nm, @"C:\x y\a.exe") && !Autostart.IsEnabled(nm, @"C:\otro.exe"), "prendido con ruta entre comillas");
                Autostart.Disable(nm);
                Ok(!Autostart.IsEnabled(nm, @"C:\x y\a.exe"), "apagado");
            }
            finally { Autostart.Disable(nm); }
        }

        static int Main()
        {
            var port = new Random().Next(20000, 40000);
            prefix = "http://localhost:" + port + "/";
            srv = new HttpListener(); srv.Prefixes.Add(prefix); srv.Start(); Serve();
            try { Main2().GetAwaiter().GetResult(); }
            finally { srv.Stop(); try { Directory.Delete(Root, true); } catch { } }
            Console.WriteLine(fails == 0 ? "TODO OK (" + total + ")" : fails + " FALLAS de " + total);
            return fails == 0 ? 0 : 1;
        }
    }
}
