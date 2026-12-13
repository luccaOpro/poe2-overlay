using System.Diagnostics;
using Microsoft.Win32;

namespace PobOverlay
{
    /// <summary>Inicio con Windows para el usuario actual (clave Run de HKCU). Solo cambia por acción del usuario.</summary>
    static class Autostart
    {
        const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        const string DefaultName = "PobOverlay";

        static string Exe => Process.GetCurrentProcess().MainModule.FileName;

        // name y exe se pueden cambiar solo para probar sin tocar el valor real.
        public static bool IsEnabled(string name = DefaultName, string exe = null)
        {
            using (var k = Registry.CurrentUser.OpenSubKey(RunKey))
                return k?.GetValue(name) as string == "\"" + (exe ?? Exe) + "\"";
        }

        public static void Enable(string name = DefaultName, string exe = null)
        {
            using (var k = Registry.CurrentUser.CreateSubKey(RunKey))
                k.SetValue(name, "\"" + (exe ?? Exe) + "\"");
        }

        public static void Disable(string name = DefaultName)
        {
            using (var k = Registry.CurrentUser.OpenSubKey(RunKey, true))
                k?.DeleteValue(name, false);
        }
    }
}
