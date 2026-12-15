using System;

namespace PobOverlay
{
    // Prueba sin el juego: la ubicación de la solapa y del panel como lógica pura.
    static class Tests
    {
        static int fails, checks;
        static void Ok(bool c, string msg) { checks++; if (!c) { fails++; Console.WriteLine("FALLA: " + msg); } }

        static Native.RECT R(int l, int t, int w, int h) => new Native.RECT { Left = l, Top = t, Right = l + w, Bottom = t + h };
        static bool Inside(Native.RECT a, Native.RECT o) => a.Left >= o.Left && a.Right <= o.Right && a.Top >= o.Top && a.Bottom <= o.Bottom;
        static int W(Native.RECT r) => r.Right - r.Left;
        static int H(Native.RECT r) => r.Bottom - r.Top;

        static int Main()
        {
            var sync = new SyncSchedule();
            var now = DateTime.UtcNow;
            sync.Schedule(now, 10);
            Ok(!sync.Ready(now.AddMinutes(9), 10, true, false), "espera el intervalo");
            Ok(sync.Ready(now.AddMinutes(10), 10, true, false), "actualiza al vencer");
            Ok(!sync.Ready(now.AddHours(1), 0, true, false), "manual");
            Ok(!sync.Ready(now.AddHours(1), 10, false, false), "juego inactivo");
            Ok(!sync.Ready(now.AddHours(1), 10, true, true), "sin superposición");
            sync.Schedule(now, 10, error: true);
            Ok(sync.Due == now.AddMinutes(20), "espacia los reintentos");
            sync.Schedule(now, 10, error: true, login: true);
            Ok(!sync.Ready(now.AddDays(1), 10, true, false), "espera al usuario si falta acceso");
            sync.Schedule(now, 5);
            Ok(sync.Ready(now.AddMinutes(5), 5, true, false), "se reanuda tras importar");
            Ok(SyncSchedule.Interval(-1) == 10 && SyncSchedule.Interval(0) == 0, "valida preferencia");
            // monitor, tamaño de la solapa y del panel (ya en píxeles físicos)
            var screens = new[]
            {
                ("16:9", R(0, 0, 1920, 1080), 40, 132, 460, 660),
                ("0.12.4 · 100%", R(0, 0, 1920, 1080), 40, 154, 528, 696),
                ("0.12.4 · 125%", R(0, 0, 1920, 1080), 50, 193, 660, 870),
                ("0.12.4 · 150%", R(-3440, 0, 3440, 1440), 60, 231, 792, 1044),
                ("0.12.2 · 100%", R(0, 0, 1920, 1080), 40, 154, 492, 660),
                ("0.12.2 · 125%", R(0, 0, 1920, 1080), 50, 193, 615, 825),
                ("0.12.2 · 150%", R(-3440, 0, 3440, 1440), 60, 231, 738, 990),
                ("21:9", R(0, 0, 3440, 1440), 40, 132, 460, 660),
                ("origen negativo", R(-2560, -200, 2560, 1440), 40, 132, 460, 660),
                ("arriba a la izquierda de otro", R(-1920, -1080, 1920, 1080), 40, 132, 460, 660),
                ("150 %", R(0, 0, 2560, 1440), 60, 198, 690, 990),
                ("panel más alto que la pantalla", R(0, 0, 1366, 768), 40, 132, 460, 900),
            };
            foreach (var (name, mon, dw, dh, pw, ph) in screens)
                foreach (bool left in new[] { false, true })
                    foreach (var at in new[] { 0.0, 0.25, 0.5, 1.0, -3.0, 7.0, double.NaN })
                    {
                        var p = DockMath.Place(mon, left, at, dw, dh, pw, ph);
                        string t = $"{name} left={left} at={at}";
                        Ok(left ? p.Dock.Left == mon.Left : p.Dock.Right == mon.Right, t + ": solapa pegada al borde exacto");
                        Ok(W(p.Dock) == dw && H(p.Dock) == dh, t + ": tamaño de la solapa");
                        Ok(Inside(p.Dock, mon) && Inside(p.Panel, mon), t + ": todo dentro del monitor");
                        Ok(p.Left == left, t + ": lado");
                        Ok(left ? p.Panel.Left == p.Dock.Right : p.Panel.Right == p.Dock.Left, t + ": panel pegado a la solapa por adentro");
                        Ok(H(p.Panel) == Math.Min(ph, H(mon)) && W(p.Panel) == pw, t + ": tamaño del panel");
                        Ok(p.Panel.Top == p.Dock.Top || p.Panel.Bottom == mon.Bottom, t + ": panel alineado con la solapa o recostado abajo");
                    }

            var m = R(0, 0, 1920, 1080);
            Ok(DockMath.Place(m, false, 0, 40, 132, 460, 660).Dock.Top == 0, "at=0 arriba de todo");
            Ok(DockMath.Place(m, false, 1, 40, 132, 460, 660).Dock.Bottom == 1080, "at=1 abajo de todo");
            Ok(DockMath.Place(m, false, 0.5, 40, 132, 460, 660).Dock.Top == 474, "at=0,5 al medio");
            Ok(DockMath.Place(m, false, 1, 40, 132, 460, 660).Panel.Bottom == 1080, "abajo: el panel sube para entrar");
            Ok(DockMath.Place(m, false, 0, 40, 132, 460, 660).Panel.Top == 0, "arriba: el panel arranca con la solapa");
            var tall = DockMath.Place(R(0, 0, 1366, 768), true, 0.5, 40, 132, 460, 900);
            Ok(tall.Panel.Top == 0 && tall.Panel.Bottom == 768, "panel más alto que la pantalla: se recorta al monitor");
            var neg = DockMath.Place(R(-2560, -200, 2560, 1440), false, 0.5, 40, 132, 460, 660);
            Ok(neg.Dock.Right == 0 && neg.Dock.Top == -200 + 654, "origen negativo: borde derecho en 0");
            var wide = DockMath.Place(R(0, 0, 100, 1080), true, 0.5, 40, 132, 460, 660);
            Ok(W(wide.Panel) == 60, "monitor angosto: el panel se achica");

            // Arrastre: lado según la mitad horizontal del monitor, altura según el cursor y el agarre
            DockMath.Drag(m, 100, 540, 66, 132, out var l1, out var a1);
            Ok(l1 && Math.Abs(a1 - 0.5) < 1e-9, "arrastre a la izquierda, al medio");
            DockMath.Drag(m, 959, 540, 66, 132, out l1, out a1);
            Ok(l1, "justo antes de la mitad: izquierda");
            DockMath.Drag(m, 960, 540, 66, 132, out l1, out a1);
            Ok(!l1, "desde la mitad: derecha");
            DockMath.Drag(m, 1900, -500, 10, 132, out l1, out a1);
            Ok(!l1 && a1 == 0, "cursor muy arriba: tope 0");
            DockMath.Drag(m, 1900, 5000, 10, 132, out l1, out a1);
            Ok(a1 == 1, "cursor muy abajo: tope 1");
            DockMath.Drag(R(-2560, -200, 2560, 1440), -2000, 520, 0, 132, out l1, out a1);
            Ok(l1 && Math.Abs(a1 - 720.0 / 1308) < 1e-9, "origen negativo: la altura cuenta desde el borde de arriba del monitor");
            // lo que se arrastra y se vuelve a ubicar queda donde el cursor lo dejó
            DockMath.Drag(m, 1500, 700, 40, 132, out l1, out a1);
            Ok(DockMath.Place(m, l1, a1, 40, 132, 460, 660).Dock.Top == 660, "arrastrar y ubicar coincide con el cursor menos el agarre");
            // cambio de lado: la altura se conserva
            var r1 = DockMath.Place(m, false, 0.3, 40, 132, 460, 660);
            var r2 = DockMath.Place(m, true, 0.3, 40, 132, 460, 660);
            Ok(r1.Dock.Top == r2.Dock.Top && r1.Dock.Left > r2.Dock.Left, "cambiar de lado conserva la altura");
            Ok(DockMath.Clamp(double.NaN) == 0.5 && DockMath.Clamp(-1) == 0 && DockMath.Clamp(2) == 1, "Clamp");

            Console.WriteLine($"{checks} comprobaciones, {fails} fallas");
            return fails == 0 ? 0 : 1;
        }
    }
}
