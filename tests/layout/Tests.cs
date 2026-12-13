using System;
using System.Collections.Generic;

namespace PobOverlay
{
    // Prueba sin el juego: geometría y máquina de teclas como lógica pura.
    static class Tests
    {
        static int fails, checks;
        static void Ok(bool c, string msg) { checks++; if (!c) { fails++; Console.WriteLine("FALLA: " + msg); } }

        static Native.RECT R(int l, int t, int w, int h) => new Native.RECT { Left = l, Top = t, Right = l + w, Bottom = t + h };
        static bool Overlap(Native.RECT a, Native.RECT b) => a.Left < b.Right && b.Left < a.Right && a.Top < b.Bottom && b.Top < a.Bottom;
        static bool Inside(Native.RECT a, Native.RECT o) => a.Left >= o.Left && a.Right <= o.Right && a.Top >= o.Top && a.Bottom <= o.Bottom;

        const int DW = 44, DH = 120, PW = 460, PH = 640;

        static void Geometry(string name, Native.RECT game, Native.RECT work, bool strict)
        {
            int gh = game.Bottom - game.Top, sw = LayoutMath.SideWidth(gh);
            var rightPanel = R(game.Right - sw, game.Top, sw, gh);
            var leftPanel = R(game.Left, game.Top, sw, gh);
            int globeTop = game.Bottom - (int)(gh * LayoutMath.GlobeZone);
            foreach (bool right in new[] { false, true })
            foreach (bool left in new[] { false, true })
            foreach (bool dockLeft in new[] { false, true })
            {
                var p = LayoutMath.Compute(game, work, right, left, false, dockLeft, DW, DH, PW, PH);
                string tag = $"{name} right={right} left={left} dockLeft={dockLeft}";
                Ok(Inside(p.Dock, game) && Inside(p.Panel, game), tag + " dentro de la ventana");
                Ok(Inside(p.Dock, work) && Inside(p.Panel, work), tag + " dentro del area de trabajo");
                Ok(p.Dock.Bottom <= globeTop, tag + " dock no pisa los globos");
                Ok(p.Dock.Right - p.Dock.Left == DW && p.Dock.Bottom - p.Dock.Top == DH, tag + " tamano del dock");
                Ok(p.DockOnLeftEdge == dockLeft, tag + " lado");
                if (right) Ok(!Overlap(p.Dock, rightPanel), tag + " dock no pisa inventario");
                if (left) Ok(!Overlap(p.Dock, leftPanel), tag + " dock no pisa panel izquierdo");
                if (strict)
                {
                    if (right) Ok(!Overlap(p.Panel, rightPanel), tag + " panel no pisa inventario");
                    if (left) Ok(!Overlap(p.Panel, leftPanel), tag + " panel no pisa panel izquierdo");
                    Ok(p.Panel.Right - p.Panel.Left == PW, tag + " panel ancho completo");
                    Ok(!Overlap(p.Dock, p.Panel), tag + " dock y panel no se pisan");
                }
                else Ok(p.Panel.Right - p.Panel.Left >= LayoutMath.MinPanel, tag + " panel minimo 360");
                // pegado al borde libre
                int edge = dockLeft ? game.Left + (left ? sw : 0) : game.Right - (right ? sw : 0);
                Ok(dockLeft ? p.Dock.Left == edge : p.Dock.Right == edge, tag + " dock pegado al borde libre");
            }
        }

        // Con --real: carga el archivo verdadero del juego (solo lectura), mide tiempos e imprime solo las teclas de paneles.
        static void Real()
        {
            string path = GameKeys.DefaultPath, text = System.IO.File.ReadAllText(path);
            GameKeys.Parse(text);
            var sw = System.Diagnostics.Stopwatch.StartNew();
            for (int i = 0; i < 1000; i++) GameKeys.Parse(text);
            Console.WriteLine($"parse: {sw.Elapsed.TotalMilliseconds / 1000:F4} ms por vez ({text.Length} caracteres)");
            sw.Restart();
            for (int i = 0; i < 20000; i++) System.IO.File.GetLastWriteTimeUtc(path);
            Console.WriteLine($"GetLastWriteTimeUtc: {sw.Elapsed.TotalMilliseconds * 1000 / 20000:F2} us por vez");
            var f = new GameKeysFile(path);
            sw.Restart();
            for (int i = 0; i < 20000; i++) f.Refresh();
            Console.WriteLine($"Refresh sin cambios: {sw.Elapsed.TotalMilliseconds * 1000 / 20000:F2} us por vez");
            foreach (var k in f.Keys) Console.WriteLine($"  {k.Key} = vk {k.Value.Vk} mod {k.Value.Mod}");
        }

        // Con --timer: costo en CPU de un DispatcherTimer de 30 ms que consulta GetAsyncKeyState, con y sin timer, 20 s cada uno.
        static void TimerCost()
        {
            foreach (bool on in new[] { false, true })
            {
                var p = System.Diagnostics.Process.GetCurrentProcess();
                var cpu0 = p.TotalProcessorTime; var w = System.Diagnostics.Stopwatch.StartNew();
                var frame = new System.Windows.Threading.DispatcherFrame();
                int ticks = 0; bool was = false;
                var t = new System.Windows.Threading.DispatcherTimer(System.Windows.Threading.DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(30) };
                t.Tick += (s, e) => { ticks++; bool now = (Native.GetAsyncKeyState(5) & 0x8000) != 0; was = now; };
                if (on) t.Start();
                var end = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(20) };
                end.Tick += (s, e) => { end.Stop(); frame.Continue = false; };
                end.Start();
                System.Windows.Threading.Dispatcher.PushFrame(frame);
                p.Refresh();
                double ms = (p.TotalProcessorTime - cpu0).TotalMilliseconds;
                Console.WriteLine($"timer {(on ? "on" : "off")}: ticks={ticks} cpu={ms:F1} ms en {w.Elapsed.TotalSeconds:F1} s = {100 * ms / w.ElapsedMilliseconds:F3}% de un nucleo");
            }
        }

        static void Main(string[] args)
        {
            if (args.Length > 0 && args[0] == "--real") { Real(); return; }
            if (args.Length > 0 && args[0] == "--timer") { TimerCost(); return; }
            Ok(LayoutMath.SideWidth(1440) == 888 && LayoutMath.SideWidth(1080) == 666, "ancho lateral 888/666");

            Geometry("3440x1440", R(0, 0, 3440, 1440), R(0, 0, 3440, 1400), true);
            Geometry("2560x1440", R(0, 0, 2560, 1440), R(0, 0, 2560, 1400), true);
            Geometry("windowed offset", R(137, 91, 1600, 900), R(0, 0, 2560, 1400), false);
            Geometry("monitor negativo", R(-2560, -200, 2560, 1440), R(-2560, -200, 2560, 1400), true);
            Geometry("monitor negativo windowed", R(-1800, 40, 1280, 720), R(-1920, 0, 1920, 1040), false);
            Geometry("1920x1080", R(0, 0, 1920, 1080), R(0, 0, 1920, 1040), false);
            Geometry("1280x720", R(0, 0, 1280, 720), R(0, 0, 1280, 680), false);

            // 1920x1080 con ambos paneles: el dock queda en el hueco y el panel usa lo que entra
            var g = R(0, 0, 1920, 1080);
            var both = LayoutMath.Compute(g, R(0, 0, 1920, 1040), true, true, false, false, DW, DH, 600, PH);
            Ok(both.Dock.Right == 1920 - 666 && both.Panel.Right == both.Dock.Left, "16:9 ambos: dock en el hueco");
            Ok(both.Panel.Left >= 666 && both.Panel.Right - both.Panel.Left == 588 - DW, "16:9 ambos: panel usa lo que entra");
            // panel mas ancho que el hueco: se queda en 360 minimo
            var narrow = LayoutMath.Compute(R(0, 0, 1280, 720), R(0, 0, 1280, 720), true, true, false, false, DW, DH, PW, PH);
            Ok(narrow.Panel.Right - narrow.Panel.Left == LayoutMath.MinPanel, "720p ambos: panel 360");
            // ultrawide: siempre entra aunque ambos paneles esten abiertos
            var uw = LayoutMath.Compute(R(0, 0, 3440, 1440), R(0, 0, 3440, 1400), true, true, false, false, DW, DH, PW, PH);
            Ok(uw.Panel.Left >= 888 && uw.Panel.Right - uw.Panel.Left == PW, "ultrawide ambos entra completo");
            // panel alto: se achica a la ventana
            var tall = LayoutMath.Compute(R(0, 0, 1280, 720), R(0, 0, 1280, 720), false, false, false, false, DW, DH, PW, 2000);
            Ok(tall.Panel.Top == 0 && tall.Panel.Bottom == 720, "panel mas alto que la ventana se achica");
            // panel arriba del dock: top alineado salvo que no entre
            var top = LayoutMath.Compute(g, R(0, 0, 1920, 1080), false, false, false, false, DW, DH, PW, PH);
            Ok(top.Panel.Top == top.Dock.Top && top.Panel.Bottom <= 1080, "panel alineado arriba con el dock");
            Ok(LayoutMath.Compute(g, g, false, false, true, false, DW, DH, PW, PH).Hidden, "Hidden se propaga");
            // barra de tareas: el area de trabajo manda
            var tb = LayoutMath.Compute(R(0, 0, 1920, 1080), R(0, 0, 1920, 1040), false, false, false, false, DW, DH, PW, 2000);
            Ok(tb.Panel.Bottom <= 1040, "panel no pisa la barra de tareas");

            StateTests();

            Console.WriteLine($"{checks} chequeos, {fails} fallas");
            Environment.Exit(fails == 0 ? 0 : 1);
        }

        // Texto inventado con la misma forma que el archivo del juego (el real no se copia al repo).
        const string Sample = "[DISPLAY]\r\nresolution=1\r\n[ACTION_KEYS]\r\nopen_inventory_panel=73\r\nopen_character_panel=67\r\nopen_skill_panel=71\r\nopen_social_panel=74\r\n" +
            "open_passive_skills_panel=80\r\nopen_world_panel=85\r\nclose_panels=32\r\nchat=13\r\nopen_atlas_passives_screen=\"85 2\"\r\n" +
            "[WASD_ACTION_KEYS]\r\nopen_inventory_panel=5\r\nopen_character_panel=88\r\nopen_skill_panel=0\r\nopen_social_panel=74 4\r\nopen_world_panel=85\r\n" +
            "open_passive_skills_panel=80 2\r\nopen_atlas_passives_screen=86 2\r\nclose_panels=32\r\nchat=84\r\n" +
            "[LOGIN]\r\nname=secreto\r\n[GENERAL]\r\nuser_input_mode=MODE\r\nlast_selected_KBM_input_mode=LAST\r\n";

        static Dictionary<string, KeyBinding> P(string mode, string last) => GameKeys.Parse(Sample.Replace("MODE", mode).Replace("LAST", last));

        static void ParserTests()
        {
            var w = P("wasd", "wasd");
            Ok(w["inventory"].Vk == 5 && w["character"].Vk == 88, "wasd: inventario en boton lateral y personaje");
            Ok(!w.ContainsKey("skills"), "wasd: 0 = sin asignar");
            Ok(!w.ContainsKey("social"), "wasd: modificador desconocido se ignora");
            Ok(w["passives"].Vk == 80 && w["passives"].Mod == GameKeys.Ctrl, "wasd: Ctrl");
            Ok(w["atlas"].Vk == 86 && w["chat"].Vk == 84 && w["closeall"].Vk == 32, "wasd: atlas, chat, cerrar");
            var m = P("mouse", "wasd");
            Ok(m["inventory"].Vk == 73 && m["social"].Vk == 74 && m["atlas"].Vk == 85 && m["atlas"].Mod == GameKeys.Ctrl, "modo clasico lee ACTION_KEYS (con comillas)");
            var gp = P("gamepad", "wasd");
            Ok(gp["inventory"].Vk == 5, "gamepad usa el ultimo modo de teclado");
            var gp2 = P("gamepad", "mouse");
            Ok(gp2["inventory"].Vk == 73, "gamepad con ultimo modo clasico");
            Ok(GameKeys.Parse("").Count == 8 && GameKeys.Parse(null)["inventory"].Vk == 'I', "texto vacio = valores por defecto");
            Ok(GameKeys.Parse("\uFEFF" + Sample.Replace("MODE", "wasd").Replace("LAST", "wasd"))["inventory"].Vk == 5, "BOM");
            Ok(GameKeys.Parse(Sample.Replace("MODE", "wasd").Replace("LAST", "wasd").Replace("\r\n", "\n"))["chat"].Vk == 84, "LF");
            var clicks = GameKeys.Parse("[GENERAL]\nuser_input_mode=wasd\n[WASD_ACTION_KEYS]\nopen_inventory_panel=1\nopen_character_panel=2\nopen_skill_panel=basura\n");
            Ok(!clicks.ContainsKey("inventory") && !clicks.ContainsKey("character") && clicks["skills"].Vk == 'G', "clic izquierdo/derecho ignorados; valor basura = por defecto");

            // archivo: inexistente, con BOM, y recarga solo si cambia la fecha
            var f = new GameKeysFile(System.IO.Path.Combine(System.IO.Path.GetTempPath(), "no-existe-" + Guid.NewGuid() + ".ini"));
            Ok(f.Keys["inventory"].Vk == 'I' && !f.Refresh(), "archivo inexistente = por defecto");
            string tmp = System.IO.Path.GetTempFileName();
            try
            {
                System.IO.File.WriteAllText(tmp, Sample.Replace("MODE", "wasd").Replace("LAST", "wasd"), new System.Text.UTF8Encoding(true));
                var g = new GameKeysFile(tmp);
                Ok(g.Keys["inventory"].Vk == 5, "archivo con BOM");
                Ok(!g.Refresh(), "sin cambios de fecha no reparsea");
                System.IO.File.WriteAllText(tmp, Sample.Replace("MODE", "mouse").Replace("LAST", "wasd"));
                System.IO.File.SetLastWriteTimeUtc(tmp, DateTime.UtcNow.AddMinutes(1));
                Ok(g.Refresh() && g.Keys["inventory"].Vk == 73, "cambio de fecha recarga");
            }
            finally { System.IO.File.Delete(tmp); }
        }

        static void StateTests()
        {
            ParserTests();
            // Teclas por defecto + Ctrl+U atlas + chat en T
            var keys = GameKeys.Defaults();
            keys["atlas"] = new KeyBinding { Vk = 'U', Mod = GameKeys.Ctrl };
            keys["chat"] = new KeyBinding { Vk = 'T' };
            keys["skills"] = new KeyBinding { Vk = 'G' };

            PanelState S() => new PanelState();
            bool K(PanelState s, int c, bool ctrl = false) => s.OnKey(c, ctrl, keys);

            var s1 = S();
            K(s1, 'I'); Ok(s1.Right, "I abre inventario");
            K(s1, 'I'); Ok(!s1.Right, "I cierra inventario");
            K(s1, 'C'); Ok(s1.Left == LeftPanel.Character, "C abre personaje");
            K(s1, 'G'); Ok(s1.Left == LeftPanel.Skills, "G reemplaza");
            K(s1, 'G'); Ok(s1.Left == LeftPanel.None, "G de nuevo cierra");
            K(s1, 'J'); K(s1, 'C'); Ok(s1.Left == LeftPanel.Character, "social -> personaje exclusivo");
            K(s1, 'I'); K(s1, 'P'); Ok(s1.Hidden && s1.Right && s1.Left == LeftPanel.Character, "pasivas oculta pero conserva paneles");
            K(s1, 'P'); Ok(!s1.Hidden && s1.Right && s1.Left == LeftPanel.Character, "cerrar pasivas restaura");
            K(s1, 'U'); K(s1, 'P'); Ok(s1.Full == FullScreen.Passives, "world -> passives reemplaza");
            K(s1, 0x20); Ok(!s1.Right && s1.Left == LeftPanel.None && !s1.Hidden, "closeall cierra todo");
            Ok(!K(s1, 0x20), "closeall sin nada abierto no cambia");

            // Ctrl
            var c = S();
            K(c, 'U', true); Ok(c.Full == FullScreen.Atlas && c.Hidden, "Ctrl+U abre atlas (pantalla completa)");
            K(c, 'U'); Ok(c.Full == FullScreen.World, "U sin Ctrl es mundo y reemplaza"); K(c, 'U'); K(c, 'U', true);
            K(c, 'U', true); Ok(c.Full == FullScreen.None, "Ctrl+U cierra atlas");
            K(c, 'I', true); Ok(!c.Right, "I con Ctrl no abre el inventario");
            K(c, 'U'); Ok(c.Full == FullScreen.World, "U sin Ctrl es mundo");

            // Escape
            var s2 = S(); K(s2, 'I'); K(s2, 'C');
            Ok(s2.OnKey(PanelState.VK_ESCAPE, false, keys) && !s2.Right && s2.Left == LeftPanel.None, "Escape cierra todo");
            Ok(!s2.OnKey(PanelState.VK_ESCAPE, false, keys), "Escape sin nada no cambia");

            // chat con tecla configurada (T)
            var s3 = S();
            K(s3, 0x0D); Ok(!s3.Typing, "Enter solo no abre chat si el chat es T");
            K(s3, 'T'); Ok(s3.Typing, "T empieza chat");
            K(s3, 'I'); K(s3, 'C'); Ok(!s3.Right && s3.Left == LeftPanel.None, "escribiendo se ignoran letras");
            K(s3, 0x0D); Ok(!s3.Typing, "Enter termina chat");
            K(s3, 'I'); Ok(s3.Right, "despues del chat vuelve a andar");
            K(s3, 'T'); s3.OnKey(PanelState.VK_ESCAPE, false, keys);
            Ok(!s3.Typing && s3.Right, "Escape en el chat solo termina el chat");
            s3.OnKey(PanelState.VK_ESCAPE, false, keys); Ok(!s3.Right, "segundo Escape cierra paneles");
            var s5 = S(); K(s5, 'T'); K(s5, 'T'); Ok(!s5.Typing, "la tecla de chat tambien termina el chat");
            Ok(!K(s5, 'X'), "tecla no configurada no hace nada");

            // Resync
            var s4 = S(); K(s4, 'I'); K(s4, 'C'); K(s4, 'T');
            Ok(s4.Reset() && !s4.Right && s4.Left == LeftPanel.None && !s4.Typing, "Resync cierra todo y termina chat");
            Ok(!s4.Reset(), "Resync sin nada abierto no cambia");
        }
    }
}
