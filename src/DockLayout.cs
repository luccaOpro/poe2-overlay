using System;

namespace PobOverlay
{
    /// <summary>Dónde va cada cosa, en píxeles físicos de pantalla.</summary>
    struct Placement { public Native.RECT Dock, Panel; public bool Left; }

    /// <summary>Ubicación pura de la solapa y el panel: sin Windows, para poder probarla.</summary>
    static class DockMath
    {
        /// <summary>La solapa pegada al borde exacto del monitor; el panel del lado de adentro, a su altura y entero en el monitor.</summary>
        /// <param name="at">0 a 1: fracción del recorrido vertical.</param>
        public static Placement Place(Native.RECT mon, bool left, double at, int dockW, int dockH, int panelW, int panelH)
        {
            int mw = mon.Right - mon.Left, mh = mon.Bottom - mon.Top;
            int w = Math.Min(dockW, mw), h = Math.Min(dockH, mh);
            int top = mon.Top + (int)Math.Round(Clamp(at) * (mh - h));
            int dl = left ? mon.Left : mon.Right - w;
            var dock = new Native.RECT { Left = dl, Top = top, Right = dl + w, Bottom = top + h };
            int pw = Math.Max(0, Math.Min(panelW, mw - w)), ph = Math.Min(panelH, mh);
            int pt = Math.Min(top, mon.Bottom - ph);
            int pl = left ? dock.Right : dock.Left - pw;
            return new Placement { Dock = dock, Left = left, Panel = new Native.RECT { Left = pl, Top = pt, Right = pl + pw, Bottom = pt + ph } };
        }

        /// <summary>Con el cursor en (x, y) y agarrada a grabY píxeles del borde de arriba: de qué lado queda y a qué altura.</summary>
        public static void Drag(Native.RECT mon, int x, int y, int grabY, int dockH, out bool left, out double at)
        {
            left = (long)x * 2 < (long)mon.Left + mon.Right;
            int room = mon.Bottom - mon.Top - dockH;
            at = room <= 0 ? 0 : Clamp((double)(y - grabY - mon.Top) / room);
        }

        public static double Clamp(double v) => double.IsNaN(v) ? 0.5 : Math.Max(0, Math.Min(1, v));
    }
}
