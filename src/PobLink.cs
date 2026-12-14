using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;

namespace PobOverlay
{
    /// <summary>
    /// Le pide a Path of Building que importe el personaje. Lo hace él, con su propia sesión: la app no la lee ni habla con GGG.
    /// Si está abierto desde la app, atiende ese mismo; si está cerrado, se abre uno sin ventana que se cierra al terminar.
    /// </summary>
    static class PobLink
    {
        public enum State { Closed, Connected, Separate }

        static readonly string dir = Path.Combine(Settings.Folder, "pob");
        static readonly SemaphoreSlim imports = new SemaphoreSlim(1);
        static int hiddenPid;
        /// <summary>Por qué no se pudo, para ofrecer el paso que sigue.</summary>
        public enum Why { Other, Login, NotListening }
        public class Failed : Exception { public readonly Why Why; public Failed(string m, Why why = Why.Other) : base(m) { Why = why; } }

        static string At(string name) => Path.Combine(dir, name);
        static string Script
        {
            get
            {
                // Si faltara, se abriría un Path of Building común que no contesta.
                var f = Path.Combine(Path.GetDirectoryName(typeof(PobLink).Assembly.Location), "link", "Launch.lua");
                return File.Exists(f) ? f : throw new InvalidOperationException("Falta un archivo de la app: link\\Launch.lua.");
            }
        }

        static string Exe(string pob) => Directory.GetFiles(pob, "Path*Building*.exe").FirstOrDefault() ?? throw new InvalidOperationException("No encontramos el programa de Path of Building.");

        static Process[] Running(string pob)
        {
            var processes = Process.GetProcessesByName(Path.GetFileNameWithoutExtension(Exe(pob)));
            var hidden = Volatile.Read(ref hiddenPid);
            return Array.FindAll(processes, p =>
            {
                if (p.Id != hidden) return true;
                p.Dispose();
                return false;
            });
        }

        static State StateOf(Process[] all)
        {
            if (all.Length == 0) return State.Closed;
            try
            {
                var path = At("conectado");
                var heartbeat = File.GetLastWriteTimeUtc(path);
                var age = DateTime.UtcNow - heartbeat;
                if (age.TotalSeconds > 6 || age.TotalSeconds < -2) return State.Separate;
                var marker = Read(path)?.Trim().Split('|');
                if (marker?.Length == 2 && marker[1] == "3" && int.TryParse(marker[0], out var id) &&
                    all.Any(p => p.Id == id && p.StartTime.ToUniversalTime() <= heartbeat)) return State.Connected;
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is InvalidOperationException || e is Win32Exception) { }
            return State.Separate;
        }

        public static State StateOf(string pob)
        {
            var all = Running(pob);
            try { return StateOf(all); } finally { foreach (var p in all) p.Dispose(); }
        }

        static bool HasLegacyLink(string pob)
        {
            // Una ventana abierta con el enlace anterior todavía entiende el pedido.
            // Su marcador no permite confirmar que siga atendiendo.
            var path = At("conectado");
            var marker = Read(path)?.Trim().Split('|');
            if (marker?.Length != 2 || marker[1] != "2" || !int.TryParse(marker[0], out var id)) return false;
            var all = Running(pob);
            try
            {
                var written = File.GetLastWriteTimeUtc(path);
                return all.Any(p => p.Id == id && p.StartTime.ToUniversalTime() <= written);
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is InvalidOperationException || e is Win32Exception) { return false; }
            finally { foreach (var p in all) p.Dispose(); }
        }

        /// <summary>Lo abre como siempre, con su ventana, y conectado.</summary>
        public static void Open(string pob, bool behind = false)
        {
            Clean();
            var i = new ProcessStartInfo(Exe(pob), "\"" + Script + "\"") { UseShellExecute = false, WorkingDirectory = pob };
            i.EnvironmentVariables["POB_OVERLAY_DIR"] = dir;
            i.EnvironmentVariables.Remove("POB_OVERLAY_ONCE");
            var p = Process.Start(i);
            if (behind) Behind(p); else p.Dispose();
        }

        /// <summary>Queda minimizado apenas aparece, y el juego vuelve a quedar adelante.</summary>
        static async void Behind(Process p)
        {
            using (p)
                try
                {
                    for (int i = 0; i < 100 && !p.HasExited; i++)
                    {
                        await Task.Delay(100);
                        p.Refresh();
                        if (p.MainWindowHandle == IntPtr.Zero) continue;
                        ShowWindowAsync(p.MainWindowHandle, 7); // minimizada, sin activar
                        return;
                    }
                }
                catch (Exception e) when (e is InvalidOperationException || e is Win32Exception) { }
        }

        /// <summary>Trae su ventana adelante. Solo cuando el jugador lo pide o tiene que contestarle algo.</summary>
        public static void BringUp(string pob)
        {
            foreach (var p in Running(pob))
                using (p) if (p.MainWindowHandle != IntPtr.Zero) { ShowWindowAsync(p.MainWindowHandle, 9); SetForegroundWindow(p.MainWindowHandle); }
        }

        /// <summary>Espera a que termine de abrir y quede atento a la app.</summary>
        public static async Task<bool> Listening(string pob, CancellationToken stop)
        {
            for (int i = 0; i < 300; i++)
            {
                if (StateOf(pob) == State.Connected) return true;
                await Task.Delay(200, stop);
            }
            return false;
        }

        /// <summary>Cierra el que se abrió por fuera, como con su cruz (si hay cambios sin guardar, él pregunta), y lo abre conectado.</summary>
        public static async Task<bool> Reopen(string pob, bool behind, CancellationToken stop, Action asking)
        {
            var all = Running(pob);
            try
            {
                foreach (var p in all) p.CloseMainWindow();
                for (int i = 0; i < 480 && all.Any(p => !p.HasExited); i++)
                {
                    await Task.Delay(250, stop);
                    if (i == 8) { asking(); BringUp(pob); } // sigue abierto: está preguntando por los cambios sin guardar
                }
                if (all.Any(p => !p.HasExited)) return false;
            }
            finally { foreach (var p in all) p.Dispose(); }
            Open(pob, behind);
            return true;
        }

        /// <summary>Importa el personaje. Vuelve cuando el archivo ya está; si no se pudo, avisa con una excepción.</summary>
        public static async Task<string> Import(string pob, string character, CancellationToken stop, Action usingHidden)
        {
            await imports.WaitAsync(stop);
            try
            {
                var state = StateOf(pob);
                if (state == State.Connected || state == State.Separate && HasLegacyLink(pob))
                {
                    try { return await ImportOnce(pob, character, false, false, stop); }
                    catch (Failed e) when (e.Why == Why.NotListening) { }
                }
                stop.ThrowIfCancellationRequested();
                usingHidden();
                return await ImportOnce(pob, character, true, StateOf(pob) != State.Closed, stop);
            }
            finally { imports.Release(); }
        }

        static async Task<string> ImportOnce(string pob, string character, bool hidden, bool keepSession, CancellationToken stop)
        {
            var id = Guid.NewGuid().ToString("N");
            var requestDir = hidden ? Path.Combine(dir, id) : dir;
            Directory.CreateDirectory(requestDir);
            var request = Path.Combine(requestDir, "pedido");
            var received = Path.Combine(requestDir, "recibido." + id);
            var response = Path.Combine(requestDir, "respuesta." + id);
            Process own = null;
            var desktop = IntPtr.Zero;
            try
            {
                stop.ThrowIfCancellationRequested();
                File.WriteAllText(request + ".tmp", id + "|" + character);
                File.Delete(request);
                File.Move(request + ".tmp", request);
                if (hidden)
                {
                    own = StartHidden(pob, requestDir, keepSession, out desktop);
                    Volatile.Write(ref hiddenPid, own.Id);
                }
                var waited = Stopwatch.StartNew();
                TimeSpan? acceptedAt = null;
                string r;
                while ((r = Read(response)) == null)
                {
                    if (own != null && own.HasExited && (r = Read(response)) == null)
                        throw new Failed("Path of Building no contestó. Probá de nuevo.");
                    if (r != null) break;
                    if (!acceptedAt.HasValue && File.Exists(received)) acceptedAt = waited.Elapsed;
                    if (acceptedAt.HasValue && (waited.Elapsed - acceptedAt.Value).TotalSeconds > 40 ||
                        hidden && waited.Elapsed.TotalSeconds > 25 && !acceptedAt.HasValue)
                        throw new Failed("Path of Building no contestó. Probá de nuevo.");
                    if (!hidden && waited.Elapsed.TotalSeconds > 2.5 && !acceptedAt.HasValue)
                    {
                        // Si no llegó a tomar el pedido, lo retiramos antes de arrancar el otro proceso.
                        try { File.Delete(request); } catch (IOException) { await Task.Delay(150, stop); continue; }
                        if (!File.Exists(received)) throw new Failed("Path of Building no está respondiendo.", Why.NotListening);
                    }
                    await Task.Delay(100, stop);
                }
                if (r.StartsWith("ok\n", StringComparison.Ordinal))
                {
                    var text = r.Substring(3);
                    var c = Json.Read(text)["character"];
                    if (!c["equipment"].Exists || !c["passives"].Exists || !string.Equals(c["name"].Text, character, StringComparison.OrdinalIgnoreCase))
                        throw new Failed("Path of Building devolvió datos incompletos o de otro personaje.");
                    return text;
                }
                if (r == "sesion") throw new Failed("Tu sesión venció. Entrá en Path of Building, en Import/Export.", Why.Login);
                if (r == "demora") throw new Failed("GGG no contesta. Probá en un rato.");
                if (r.StartsWith("espera ")) throw new Failed("GGG pide esperar " + r.Substring(7) + " segundos.");
                if (r.Contains("404")) throw new Failed("GGG no encontró a " + character + ". Importalo una vez desde Path of Building.");
                if (r.Contains("Response code: 5")) throw new Failed("GGG tiene problemas en este momento. Probá en un rato.");
                if (r.Contains("connect to server") || r.Contains("resolve host")) throw new Failed("No hay conexión con GGG. Revisá tu internet.");
                if (r.Contains("returned nothing") || r.Contains("receiving data") || r.Contains("imeout") || r.Contains("imed out")) throw new Failed("Se cortó la conexión con GGG. Probá de nuevo.");
                throw new Failed("No pudimos importar: " + r.Substring(Math.Min(6, r.Length)));
            }
            finally
            {
                if (own != null)
                {
                    // Se cierra solo; si se colgó, se cierra el que abrimos nosotros.
                    for (int i = 0; i < 5 && !stop.IsCancellationRequested && !own.HasExited; i++) await Task.Delay(100);
                    try { if (!own.HasExited) { own.Kill(); own.WaitForExit(500); } }
                    catch (Exception e) when (e is InvalidOperationException || e is Win32Exception) { }
                    own.Dispose();
                    Volatile.Write(ref hiddenPid, 0);
                }
                if (desktop != IntPtr.Zero) CloseDesktop(desktop);
                foreach (var f in new[] { request, request + ".tmp", received, received + ".tmp", response, response + ".tmp" })
                    try { File.Delete(f); } catch (IOException) { }
                if (hidden)
                    try { Directory.Delete(requestDir); } catch (IOException) { }
            }
        }

        static string Read(string file)
        {
            try { return File.ReadAllText(file); }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { return null; }
        }

        static void Clean()
        {
            Directory.CreateDirectory(dir);
            foreach (var f in new[] { "conectado", "pedido", "recibido", "respuesta" }) File.Delete(At(f));
        }

        // ---------------------------------------------------------------- Sin ventana: en un escritorio aparte, para no taparle el juego a nadie

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct STARTUPINFO { public int Size; public string R1, Desktop, Title; public int X, Y, W, H, Cx, Cy, Fill, Flags; public short Show, R2; public IntPtr R3, In, Out, Err; }
        [StructLayout(LayoutKind.Sequential)] struct PROCESS_INFORMATION { public IntPtr Process, Thread; public int Pid, Tid; }

        [DllImport("user32", CharSet = CharSet.Unicode, SetLastError = true)] static extern IntPtr CreateDesktopW(string name, IntPtr device, IntPtr mode, int flags, uint access, IntPtr security);
        [DllImport("user32")] static extern bool ShowWindowAsync(IntPtr h, int cmd);
        [DllImport("user32")] static extern bool SetForegroundWindow(IntPtr h);
        [DllImport("user32")] static extern bool CloseDesktop(IntPtr desktop);
        [DllImport("kernel32", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool CreateProcessW(string app, string cmd, IntPtr pa, IntPtr ta, bool inherit, int flags, string env, string dir, ref STARTUPINFO si, out PROCESS_INFORMATION pi);
        [DllImport("kernel32")] static extern bool CloseHandle(IntPtr h);

        /// <summary>El escritorio queda abierto hasta el final: si se libera antes de que el programa entre, se cierra al arrancar.</summary>
        static Process StartHidden(string pob, string requestDir, bool keepSession, out IntPtr desktop)
        {
            const string name = "PobOverlay";
            desktop = CreateDesktopW(name, IntPtr.Zero, IntPtr.Zero, 0, 0x10000000, IntPtr.Zero);
            if (desktop == IntPtr.Zero) throw new Win32Exception();
            var exe = Exe(pob);
            var env = Environment.GetEnvironmentVariables().Cast<System.Collections.DictionaryEntry>().ToDictionary(x => (string)x.Key, x => (string)x.Value, StringComparer.OrdinalIgnoreCase);
            env["POB_OVERLAY_DIR"] = requestDir;
            env["POB_OVERLAY_ONCE"] = "1";
            env["POB_OVERLAY_KEEP_SESSION"] = keepSession ? "1" : "0";
            var block = string.Concat(env.OrderBy(x => x.Key, StringComparer.OrdinalIgnoreCase).Select(x => x.Key + "=" + x.Value + "\0")) + "\0";
            var si = new STARTUPINFO { Desktop = name };
            si.Size = Marshal.SizeOf(typeof(STARTUPINFO));
            if (!CreateProcessW(exe, "\"" + exe + "\" \"" + Script + "\"", IntPtr.Zero, IntPtr.Zero, false, 0x400, block, pob, ref si, out var pi)) throw new Win32Exception();
            // El identificador sigue abierto hasta tener el proceso, para que no se recicle.
            try
            {
                var p = Process.GetProcessById(pi.Pid);
                try { _ = p.Handle; return p; }
                catch { p.Dispose(); throw; }
            }
            finally { CloseHandle(pi.Thread); CloseHandle(pi.Process); }
        }
    }
}
