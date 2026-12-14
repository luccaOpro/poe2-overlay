using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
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

        static Process[] Running(string pob) => Process.GetProcessesByName(Path.GetFileNameWithoutExtension(Exe(pob)));

        static State StateOf(Process[] all)
        {
            if (all.Length == 0) return State.Closed;
            try { if (int.TryParse(File.ReadAllText(At("conectado")).Trim(), out var id) && all.Length == 1 && all[0].Id == id) return State.Connected; }
            catch (IOException) { }
            return State.Separate;
        }

        public static State StateOf(string pob)
        {
            var all = Running(pob);
            try { return StateOf(all); } finally { foreach (var p in all) p.Dispose(); }
        }

        /// <summary>Lo abre como siempre, con su ventana, y conectado.</summary>
        public static void Open(string pob)
        {
            Clean();
            var i = new ProcessStartInfo(Exe(pob), "\"" + Script + "\"") { UseShellExecute = false, WorkingDirectory = pob };
            i.EnvironmentVariables["POB_OVERLAY_DIR"] = dir;
            i.EnvironmentVariables.Remove("POB_OVERLAY_ONCE");
            Process.Start(i).Dispose();
        }

        /// <summary>Cierra el que se abrió por fuera, como con su cruz (si hay cambios sin guardar, él pregunta), y lo abre conectado.</summary>
        public static async Task<bool> Reopen(string pob)
        {
            var all = Running(pob);
            try
            {
                foreach (var p in all) p.CloseMainWindow();
                for (int i = 0; i < 240 && all.Any(p => !p.HasExited); i++) await Task.Delay(250);
                if (all.Any(p => !p.HasExited)) return false;
            }
            finally { foreach (var p in all) p.Dispose(); }
            Open(pob);
            return true;
        }

        /// <summary>Importa el personaje. Vuelve cuando el archivo ya está; si no se pudo, avisa con una excepción.</summary>
        public static async Task Import(string pob, string character)
        {
            var state = StateOf(pob);
            if (state == State.Separate) throw new InvalidOperationException("Path of Building está abierto sin conectar.");
            Directory.CreateDirectory(dir);
            File.Delete(At("respuesta"));
            File.WriteAllText(At("pedido"), character);
            Process own = null;
            var desktop = IntPtr.Zero;
            try
            {
                if (state == State.Closed) own = StartHidden(pob, out desktop);
                var limit = DateTime.UtcNow.AddSeconds(own != null ? 90 : 40);
                while (!File.Exists(At("respuesta")))
                {
                    if (DateTime.UtcNow > limit || own != null && own.HasExited) throw new InvalidOperationException("Path of Building no contestó. Probá de nuevo.");
                    await Task.Delay(200);
                }
                var r = File.ReadAllText(At("respuesta"));
                if (r == "ok") return;
                if (r == "sesion") throw new InvalidOperationException("Iniciá sesión en Path of Building, en Import/Export, y probá de nuevo.");
                if (r.StartsWith("espera ")) throw new InvalidOperationException("GGG pide esperar " + r.Substring(7) + " segundos.");
                if (r.Contains("404")) throw new InvalidOperationException("GGG no encontró a " + character + ". Importalo una vez desde Path of Building.");
                throw new InvalidOperationException("No pudimos importar: " + r.Substring(Math.Min(6, r.Length)));
            }
            finally
            {
                File.Delete(At("pedido"));
                if (own != null)
                {
                    // Se cierra solo; si se colgó, se cierra el que abrimos nosotros.
                    for (int i = 0; i < 25 && !own.HasExited; i++) await Task.Delay(200);
                    try { if (!own.HasExited) own.Kill(); } catch (Exception e) when (e is InvalidOperationException || e is Win32Exception) { }
                    own.Dispose();
                }
                if (desktop != IntPtr.Zero) CloseDesktop(desktop);
            }
        }

        static void Clean()
        {
            Directory.CreateDirectory(dir);
            foreach (var f in new[] { "conectado", "pedido", "respuesta" }) File.Delete(At(f));
        }

        // ---------------------------------------------------------------- Sin ventana: en un escritorio aparte, para no taparle el juego a nadie

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct STARTUPINFO { public int Size; public string R1, Desktop, Title; public int X, Y, W, H, Cx, Cy, Fill, Flags; public short Show, R2; public IntPtr R3, In, Out, Err; }
        [StructLayout(LayoutKind.Sequential)] struct PROCESS_INFORMATION { public IntPtr Process, Thread; public int Pid, Tid; }

        [DllImport("user32", CharSet = CharSet.Unicode, SetLastError = true)] static extern IntPtr CreateDesktopW(string name, IntPtr device, IntPtr mode, int flags, uint access, IntPtr security);
        [DllImport("user32")] static extern bool CloseDesktop(IntPtr desktop);
        [DllImport("kernel32", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool CreateProcessW(string app, string cmd, IntPtr pa, IntPtr ta, bool inherit, int flags, string env, string dir, ref STARTUPINFO si, out PROCESS_INFORMATION pi);
        [DllImport("kernel32")] static extern bool CloseHandle(IntPtr h);

        /// <summary>El escritorio queda abierto hasta el final: si se libera antes de que el programa entre, se cierra al arrancar.</summary>
        static Process StartHidden(string pob, out IntPtr desktop)
        {
            const string name = "PobOverlay";
            desktop = CreateDesktopW(name, IntPtr.Zero, IntPtr.Zero, 0, 0x10000000, IntPtr.Zero);
            if (desktop == IntPtr.Zero) throw new Win32Exception();
            var exe = Exe(pob);
            var env = Environment.GetEnvironmentVariables().Cast<System.Collections.DictionaryEntry>().ToDictionary(x => (string)x.Key, x => (string)x.Value, StringComparer.OrdinalIgnoreCase);
            env["POB_OVERLAY_DIR"] = dir;
            env["POB_OVERLAY_ONCE"] = "1";
            var block = string.Concat(env.OrderBy(x => x.Key, StringComparer.OrdinalIgnoreCase).Select(x => x.Key + "=" + x.Value + "\0")) + "\0";
            var si = new STARTUPINFO { Desktop = name };
            si.Size = Marshal.SizeOf(typeof(STARTUPINFO));
            if (!CreateProcessW(exe, "\"" + exe + "\" \"" + Script + "\"", IntPtr.Zero, IntPtr.Zero, false, 0x400, block, pob, ref si, out var pi)) throw new Win32Exception();
            // El identificador sigue abierto hasta tener el proceso, para que no se recicle.
            var p = Process.GetProcessById(pi.Pid);
            var keep = p.Handle;
            CloseHandle(pi.Thread); CloseHandle(pi.Process);
            return p;
        }
    }
}
