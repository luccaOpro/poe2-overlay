using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace PobOverlay
{
    /// <summary>Una tecla del juego: código de tecla virtual y modificador (0 ninguno, 2 Ctrl).</summary>
    struct KeyBinding { public int Vk, Mod; }

    /// <summary>
    /// Teclas de los paneles según la configuración propia del juego (solo lectura de un archivo, nada se escribe).
    /// De todo el archivo se guardan solo estas acciones: inventory, character, skills, social, passives, world, atlas, closeall, chat.
    /// </summary>
    static class GameKeys
    {
        public const int Ctrl = 2;   // inferido: en el archivo real "open_atlas_passives_screen=85 2" es Ctrl+U

        static readonly string[][] Names = {
            new[] { "inventory", "open_inventory_panel" }, new[] { "character", "open_character_panel" },
            new[] { "skills", "open_skill_panel" }, new[] { "social", "open_social_panel" },
            new[] { "passives", "open_passive_skills_panel" }, new[] { "world", "open_world_panel" },
            new[] { "atlas", "open_atlas_passives_screen" }, new[] { "closeall", "close_panels" }, new[] { "chat", "chat" } };

        public static string DefaultPath => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "My Games", "Path of Exile 2", "poe2_production_Config.ini");

        public static Dictionary<string, KeyBinding> Defaults() => new Dictionary<string, KeyBinding> {
            ["inventory"] = new KeyBinding { Vk = 'I' }, ["character"] = new KeyBinding { Vk = 'C' }, ["skills"] = new KeyBinding { Vk = 'G' },
            ["social"] = new KeyBinding { Vk = 'J' }, ["passives"] = new KeyBinding { Vk = 'P' }, ["world"] = new KeyBinding { Vk = 'U' },
            ["closeall"] = new KeyBinding { Vk = 0x20 }, ["chat"] = new KeyBinding { Vk = 0x0D } };

        public static Dictionary<string, KeyBinding> Parse(string text)
        {
            string mode = null, lastKbm = null;
            var sections = new Dictionary<string, Dictionary<string, string>>(StringComparer.OrdinalIgnoreCase);
            Dictionary<string, string> cur = null;
            foreach (var raw in (text ?? "").Split('\n'))
            {
                var line = raw.Trim().TrimStart('\uFEFF');
                if (line.Length == 0) continue;
                if (line[0] == '[')
                {
                    string name = line.Trim('[', ']');
                    // Solo se miran estas secciones; cualquier otra (por ejemplo la de login) se descarta sin leerla.
                    bool wanted = name == "GENERAL" || name == "ACTION_KEYS" || name == "WASD_ACTION_KEYS";
                    cur = wanted ? (sections[name] = new Dictionary<string, string>()) : null;
                    continue;
                }
                int eq = line.IndexOf('=');
                if (cur == null || eq < 0) continue;
                cur[line.Substring(0, eq).Trim()] = line.Substring(eq + 1).Trim();
            }
            if (sections.TryGetValue("GENERAL", out var g)) { g.TryGetValue("user_input_mode", out mode); g.TryGetValue("last_selected_KBM_input_mode", out lastKbm); }
            // Con joystick el modo activo no dice qué teclas se usan: vale el último modo de teclado y mouse.
            string kbm = mode != null && mode.IndexOf("pad", StringComparison.OrdinalIgnoreCase) < 0 && mode.IndexOf("controller", StringComparison.OrdinalIgnoreCase) < 0 ? mode : (lastKbm ?? mode);
            string section = string.Equals(kbm, "wasd", StringComparison.OrdinalIgnoreCase) ? "WASD_ACTION_KEYS" : "ACTION_KEYS";

            var result = Defaults();
            if (!sections.TryGetValue(section, out var keys)) return result;
            foreach (var n in Names)
            {
                if (!keys.TryGetValue(n[1], out var v)) continue;
                var parts = v.Trim('"').Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
                int vk = 0, mod = 0;
                if (parts.Length == 0 || !int.TryParse(parts[0], out vk) || parts.Length > 1 && !int.TryParse(parts[1], out mod)) continue;
                if (vk == 0 || vk == 1 || vk == 2 || mod != 0 && mod != Ctrl) result.Remove(n[0]); // sin asignar, clic izquierdo/derecho u otro modificador
                else result[n[0]] = new KeyBinding { Vk = vk, Mod = mod };
            }
            return result;
        }
    }

    /// <summary>Carga el archivo y lo vuelve a leer solo si cambió la fecha de modificación (sin vigilante ni sondeo).</summary>
    sealed class GameKeysFile
    {
        readonly string path;
        DateTime stamp = DateTime.MinValue;
        public Dictionary<string, KeyBinding> Keys = GameKeys.Defaults();

        public GameKeysFile(string path) { this.path = path; Refresh(); }

        /// <summary>Devuelve true si las teclas cambiaron.</summary>
        public bool Refresh()
        {
            var t = File.GetLastWriteTimeUtc(path);   // archivo inexistente: 1601, igual a "sin fecha"
            if (t == stamp) return false;
            stamp = t;
            Dictionary<string, KeyBinding> next;
            try
            {
                using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                using (var sr = new StreamReader(fs, Encoding.UTF8, true))
                    next = GameKeys.Parse(sr.ReadToEnd());
            }
            catch (Exception) { next = GameKeys.Defaults(); }
            bool changed = !Same(next, Keys);
            Keys = next;
            return changed;
        }

        static bool Same(Dictionary<string, KeyBinding> a, Dictionary<string, KeyBinding> b)
        {
            if (a.Count != b.Count) return false;
            foreach (var k in a) if (!b.TryGetValue(k.Key, out var o) || o.Vk != k.Value.Vk || o.Mod != k.Value.Mod) return false;
            return true;
        }
    }
}
