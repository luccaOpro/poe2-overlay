using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;

namespace PobOverlay
{
    class UpdateInfo
    {
        public Version Version;
        public string Tag, AssetName, Url, Sha256;
        public long Size;
    }

    /// <summary>
    /// Busca una versión nueva en GitHub, la baja verificada y la pone en lugar de la actual.
    /// No manda ningún dato del usuario: solo el User-Agent "PobOverlay".
    /// </summary>
    class Updater
    {
        const string Owner = "luccaOpro", Repo = "poe2-overlay";
        const long MaxZip = 50L * 1024 * 1024, MaxUnpacked = 200L * 1024 * 1024;
        const string PreviousDir = ".previous";

        readonly string api, installDir, workDir;
        readonly Version current;
        readonly Func<Uri, bool> urlOk;

        /// <summary>Texto para mostrar al usuario cuando algo no se pudo hacer (vacío si todo bien).</summary>
        public string Message { get; private set; } = "";
        /// <summary>Hay una versión bajada y verificada, lista para aplicar.</summary>
        public bool Ready { get; private set; }
        public UpdateInfo Pending { get; private set; }
        /// <summary>La última consulta no pudo completarse (sin red, HTTP con error, respuesta rota): Check devolvió null por eso y no por falta de novedades.</summary>
        public bool Failed { get; private set; }

        public Updater() : this(
            "https://api.github.com/repos/" + Owner + "/" + Repo + "/releases/latest",
            u => u.Scheme == Uri.UriSchemeHttps && (u.Host == "api.github.com" || u.Host == "github.com" || u.Host.EndsWith(".githubusercontent.com")),
            AppDomain.CurrentDomain.BaseDirectory,
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".pob-overlay", "update"),
            Assembly.GetExecutingAssembly().GetName().Version)
        { }

        // Solo para las pruebas: URL, hosts permitidos y carpetas se inyectan acá.
        internal Updater(string apiUrl, Func<Uri, bool> allowed, string install, string work, Version currentVersion)
        {
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            api = apiUrl; urlOk = allowed; installDir = Path.GetFullPath(install); workDir = Path.GetFullPath(work); current = currentVersion;
        }

        static Version Norm(Version v) => new Version(v.Major, v.Minor, Math.Max(v.Build, 0));

        /// <summary>Devuelve la versión nueva o null si no hay nada, no hay red o el repo no existe.</summary>
        public async Task<UpdateInfo> Check()
        {
            Failed = false;
            try
            {
                using (var r = await Get(new Uri(api), 20000))
                {
                    if ((int)r.StatusCode >= 400) { Log.Write("update: la consulta devolvió HTTP " + (int)r.StatusCode); Failed = true; return null; }
                    string body;
                    using (var sr = new StreamReader(r.GetResponseStream(), Encoding.UTF8)) body = await sr.ReadToEndAsync();
                    var j = Json.Read(body);
                    if (j["draft"].True || j["prerelease"].True) return null;
                    var tag = j["tag_name"].Text;
                    if (!Version.TryParse(tag.TrimStart('v', 'V'), out var v)) { Log.Write("update: tag no válido " + tag); Failed = true; return null; }
                    if (Norm(v) <= Norm(current)) return null;
                    var name = "PobOverlay-" + Norm(v) + ".zip";
                    foreach (var a in j["assets"])
                        if (a["name"].Text == name)
                        {
                            var d = a["digest"].Text;
                            return new UpdateInfo
                            {
                                Version = Norm(v), Tag = tag, AssetName = name, Url = a["browser_download_url"].Text,
                                Sha256 = d.StartsWith("sha256:", StringComparison.OrdinalIgnoreCase) ? d.Substring(7).ToLowerInvariant() : "",
                                Size = (long)(a["size"].Number ?? 0)
                            };
                        }
                    Log.Write("update: el release " + tag + " no trae " + name);
                    return null;
                }
            }
            catch (Exception e) { Log.Write("update: no se pudo consultar: " + e.Message); Failed = true; return null; }
        }

        /// <summary>Baja, verifica y descomprime en la carpeta de trabajo. Deja Ready en true si salió bien.</summary>
        public async Task Download(UpdateInfo u)
        {
            Ready = false; Pending = null; Message = "";
            try
            {
                if (u == null) return;
                if (u.Sha256.Length != 64 || !u.Sha256.All(Uri.IsHexDigit)) { Fail("La actualización no trae firma de verificación, no se instala."); return; }
                if (u.Size > MaxZip) { Fail("La actualización pesa demasiado, no se instala."); return; }
                Directory.CreateDirectory(workDir);
                var zip = Path.Combine(workDir, u.AssetName);
                if (File.Exists(zip)) File.Delete(zip);
                var hash = await Save(new Uri(u.Url), zip);
                if (hash != u.Sha256) { File.Delete(zip); Fail("La descarga no coincide con la firma de verificación, se descartó."); return; }
                var staging = Path.Combine(workDir, "new");
                if (Directory.Exists(staging)) Directory.Delete(staging, true);
                Extract(zip, staging);
                File.Delete(zip);
                Pending = u; Ready = true;
                Log.Write("update: " + u.Version + " lista para aplicar");
            }
            catch (Exception e) { Log.Write("update: falló la descarga: " + e.Message); Fail("No se pudo bajar la actualización."); }
        }

        void Fail(string m) { Message = m; Log.Write("update: " + m); }

        /// <summary>GET que sigue las redirecciones a mano para validar cada destino. Los errores HTTP vuelven como respuesta.</summary>
        async Task<HttpWebResponse> Get(Uri url, int timeoutMs)
        {
            for (int i = 0; i < 6; i++)
            {
                if (!urlOk(url)) throw new InvalidOperationException("destino no permitido: " + url.Host);
                var req = (HttpWebRequest)WebRequest.Create(url);
                req.UserAgent = "PobOverlay"; req.AllowAutoRedirect = false; req.Timeout = req.ReadWriteTimeout = timeoutMs;
                HttpWebResponse r;
                try { r = (HttpWebResponse)await req.GetResponseAsync(); }
                catch (WebException e) when (e.Response is HttpWebResponse er) { r = er; }
                var s = (int)r.StatusCode;
                var loc = r.Headers["Location"];
                if (s < 300 || s >= 400 || loc == null) return r;
                r.Dispose();
                url = new Uri(url, loc);
            }
            throw new InvalidOperationException("demasiadas redirecciones");
        }

        /// <summary>Guarda en disco con tope de tamaÃ±o y devuelve el SHA-256 en minÃºsculas.</summary>
        async Task<string> Save(Uri url, string path)
        {
            using (var r = await Get(url, 30000))
            {
                if ((int)r.StatusCode >= 400) throw new InvalidDataException("HTTP " + (int)r.StatusCode);
                if (r.ContentLength > MaxZip) throw new InvalidDataException("archivo demasiado grande");
                using (var sha = SHA256.Create())
                using (var src = r.GetResponseStream())
                using (var dst = File.Create(path))
                {
                    var buf = new byte[81920]; long total = 0; int n;
                    while ((n = await src.ReadAsync(buf, 0, buf.Length)) > 0)
                    {
                        total += n;
                        if (total > MaxZip) throw new InvalidDataException("archivo demasiado grande");
                        sha.TransformBlock(buf, 0, n, null, 0);
                        dst.Write(buf, 0, n);
                    }
                    sha.TransformFinalBlock(buf, 0, 0);
                    return string.Concat(sha.Hash.Select(b => b.ToString("x2")));
                }
            }
        }
        static void Extract(string zip, string dest)
        {
            var root = Path.GetFullPath(dest).TrimEnd('\\') + "\\";
            Directory.CreateDirectory(dest);
            using (var z = ZipFile.OpenRead(zip))
            {
                if (z.Entries.Sum(e => e.Length) > MaxUnpacked) throw new InvalidDataException("zip demasiado grande al descomprimir");
                foreach (var e in z.Entries)
                {
                    if (e.FullName.EndsWith("/") || e.FullName.EndsWith("\\")) continue;
                    var name = e.FullName.Replace('/', '\\');
                    var full = Path.GetFullPath(Path.Combine(dest, name));
                    if (Path.IsPathRooted(name) || name.Contains(":") || !full.StartsWith(root, StringComparison.OrdinalIgnoreCase))
                        throw new InvalidDataException("entrada fuera de la carpeta: " + e.FullName);
                    Directory.CreateDirectory(Path.GetDirectoryName(full));
                    e.ExtractToFile(full, true);
                }
            }
            if (!File.Exists(Path.Combine(dest, "PobOverlay.exe")) || !File.Exists(Path.Combine(dest, "engine", "boot.lua")))
                throw new InvalidDataException("el zip no trae PobOverlay.exe y engine\\boot.lua");
        }

        bool Writable()
        {
            try { var t = Path.Combine(installDir, ".write-test"); File.WriteAllText(t, ""); File.Delete(t); return true; }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                Message = "No se puede actualizar porque la carpeta de la app no permite escribir. Mové la app a una carpeta tuya (por ejemplo Documentos) y volvé a abrirla.";
                Log.Write("update: carpeta sin permiso: " + installDir);
                return false;
            }
        }

        /// <summary>
        /// Mueve los archivos actuales a ".previous" (un exe en uso se puede renombrar, no pisar) y pone los nuevos.
        /// Si algo falla a la mitad, devuelve todo como estaba.
        /// </summary>
        internal bool Swap()
        {
            if (!Ready) return false;
            if (!Writable()) return false;
            var staging = Path.Combine(workDir, "new");
            var prev = Path.Combine(installDir, PreviousDir);
            var moved = new List<string>();   // relativos que existían y pasaron a .previous
            var placed = new List<string>();  // relativos nuevos ya colocados
            try
            {
                if (Directory.Exists(prev)) Directory.Delete(prev, true);
                var files = Directory.GetFiles(staging, "*", SearchOption.AllDirectories).Select(f => f.Substring(staging.Length).TrimStart('\\')).ToList();
                foreach (var rel in files)
                {
                    var dest = Path.Combine(installDir, rel);
                    if (File.Exists(dest))
                    {
                        var bak = Path.Combine(prev, rel);
                        Directory.CreateDirectory(Path.GetDirectoryName(bak));
                        File.Move(dest, bak);
                        moved.Add(rel);
                    }
                    Directory.CreateDirectory(Path.GetDirectoryName(dest));
                    File.Move(Path.Combine(staging, rel), dest);
                    placed.Add(rel);
                }
                return true;
            }
            catch (Exception e)
            {
                Log.Write("update: falló al aplicar, se restaura la versión anterior: " + e.Message);
                foreach (var rel in Enumerable.Reverse(placed)) try { File.Delete(Path.Combine(installDir, rel)); } catch (Exception x) { Log.Write("update: " + x.Message); }
                foreach (var rel in Enumerable.Reverse(moved)) try { var d = Path.Combine(installDir, rel); if (File.Exists(d)) File.Delete(d); File.Move(Path.Combine(prev, rel), d); } catch (Exception x) { Log.Write("update: " + x.Message); }
                Message = "La actualización falló y se dejó la versión anterior.";
                return false;
            }
        }

        /// <summary>
        /// Aplica y abre la versión nueva. El que llama tiene que haber frenado el motor (Engine.Dispose) antes:
        /// el proceso hijo usa el mismo exe y los .lua. Si sale bien, cierra este proceso.
        /// </summary>
        public bool ApplyAndRestart()
        {
            if (!Swap()) return false;
            try { Process.Start(new ProcessStartInfo(Path.Combine(installDir, "PobOverlay.exe"), "--updated " + Process.GetCurrentProcess().Id) { UseShellExecute = false }); }
            catch (Exception e) { Log.Write("update: no se pudo abrir la versión nueva: " + e.Message); Message = "Se actualizó, pero no se pudo reiniciar. Abrí la app de nuevo."; }
            Environment.Exit(0);
            return true;
        }

        /// <summary>Aplica al cerrar la app, sin reiniciar: la próxima vez que se abra ya es la nueva.</summary>
        public bool ApplyAtExit() => Swap();

        /// <summary>Llamar cuando la app arrancó bien: borra la versión anterior y lo bajado.</summary>
        public void CleanLeftovers()
        {
            foreach (var d in new[] { Path.Combine(installDir, PreviousDir), workDir })
                try { if (Directory.Exists(d)) Directory.Delete(d, true); }
                catch (Exception e) { Log.Write("update: no se pudo limpiar " + d + ": " + e.Message); }
        }

        /// <summary>Al arrancar con "--updated PID", espera (máx. 10 s) a que el proceso viejo termine para no chocar con el mutex.</summary>
        public static void WaitForPrevious(string[] args)
        {
            if (args.Length != 2 || args[0] != "--updated" || !int.TryParse(args[1], out var pid)) return;
            try { Process.GetProcessById(pid).WaitForExit(10000); }
            catch (ArgumentException) { } // ya terminó
            catch (Exception e) { Log.Write("update: espera del proceso anterior: " + e.Message); }
        }
    }
}
