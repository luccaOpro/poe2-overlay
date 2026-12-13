using System;
using System.Collections.Generic;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;

namespace PobOverlay
{
    /// <summary>Texto con los códigos de color de Path of Building (^0 a ^9 y ^xRRGGBB), listo para dibujar sobre un fondo oscuro.</summary>
    static class PobText
    {
        // Los colores de PoB son oscuros (FIRE ^xB97123, COLD ^x3F6DB3), así que el cuadro no sigue al tema: siempre fondo casi negro.
        public static readonly Color Back = Color.FromRgb(10, 11, 14);
        public const byte BackAlpha = 235;
        const double MinContrast = 4.5;

        // La paleta ^0 a ^9 de SimpleGraphic.
        static readonly Color[] palette =
        {
            Color.FromRgb(0, 0, 0), Color.FromRgb(255, 0, 0), Color.FromRgb(0, 255, 0), Color.FromRgb(0, 0, 255), Color.FromRgb(255, 255, 0),
            Color.FromRgb(255, 0, 255), Color.FromRgb(0, 255, 255), Color.FromRgb(255, 255, 255), Color.FromRgb(0xB2, 0xB2, 0xB2), Color.FromRgb(0x66, 0x66, 0x66),
        };
        static readonly Dictionary<Color, SolidColorBrush> brushes = new Dictionary<Color, SolidColorBrush>();

        /// <summary>Trozos de texto y su color. Cada línea arranca en blanco (^7), como en PoB.</summary>
        public static List<(string Text, Color Color)> Spans(string s)
        {
            var spans = new List<(string, Color)>();
            var color = palette[7];
            var text = new StringBuilder();
            for (int i = 0; i < s.Length; i++)
            {
                Color? next = null;
                int len = 0;
                if (s[i] == '^' && i + 1 < s.Length)
                {
                    char k = s[i + 1];
                    if (k >= '0' && k <= '9') { next = palette[k - '0']; len = 2; }
                    else if (k == 'x' && i + 8 <= s.Length && int.TryParse(s.Substring(i + 2, 6), System.Globalization.NumberStyles.AllowHexSpecifier, null, out var rgb))
                    {
                        next = Color.FromRgb((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb);
                        len = 8;
                    }
                }
                if (next == null) { text.Append(s[i]); continue; }
                if (text.Length > 0) spans.Add((text.ToString(), color));
                text.Clear();
                color = next.Value;
                i += len - 1;
            }
            if (text.Length > 0) spans.Add((text.ToString(), color));
            return spans;
        }

        /// <summary>El color de la primera palabra de una línea, ya legible: sirve para el borde del encabezado.</summary>
        public static Color First(string s)
        {
            var spans = Spans(s);
            return Readable(spans.Count > 0 ? spans[0].Color : palette[7]);
        }

        /// <summary>El mismo color si se lee sobre el fondo; si no, más claro y con el mismo tono.</summary>
        public static Color Readable(Color c)
        {
            if (Contrast(c) >= MinContrast) return c;
            ToHsl(c, out var h, out var sat, out var l);
            while (l < 1 && Contrast(c) < MinContrast) { l = Math.Min(1, l + 0.02); c = FromHsl(h, sat, l); }
            return c;
        }

        public static SolidColorBrush Brush(Color c)
        {
            c = Readable(c);
            if (!brushes.TryGetValue(c, out var b)) { b = new SolidColorBrush(c); b.Freeze(); brushes[c] = b; }
            return b;
        }

        /// <summary>Una línea centrada, con sus colores. Mínimo 12,5 px para que se lea sobre el juego.</summary>
        public static TextBlock Line(string text, double size, bool bold = false)
        {
            var t = new TextBlock { FontSize = Math.Max(12.5, size), FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal, TextAlignment = TextAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 1, 0, 1) };
            foreach (var (s, c) in Spans(text)) t.Inlines.Add(new Run(s) { Foreground = Brush(c) });
            // Una línea vacía de PoB deja su alto.
            if (t.Inlines.Count == 0) t.Text = " ";
            return t;
        }

        static double Contrast(Color c)
        {
            double a = Luminance(c), b = Luminance(Back);
            return (Math.Max(a, b) + 0.05) / (Math.Min(a, b) + 0.05);
        }

        static double Luminance(Color c)
        {
            double F(byte v) { double x = v / 255.0; return x <= 0.03928 ? x / 12.92 : Math.Pow((x + 0.055) / 1.055, 2.4); }
            return 0.2126 * F(c.R) + 0.7152 * F(c.G) + 0.0722 * F(c.B);
        }

        static void ToHsl(Color c, out double h, out double s, out double l)
        {
            double r = c.R / 255.0, g = c.G / 255.0, b = c.B / 255.0, max = Math.Max(r, Math.Max(g, b)), min = Math.Min(r, Math.Min(g, b)), d = max - min;
            l = (max + min) / 2;
            h = 0;
            s = d == 0 ? 0 : d / (1 - Math.Abs(2 * l - 1));
            if (d == 0) return;
            if (max == r) h = ((g - b) / d + 6) % 6;
            else if (max == g) h = (b - r) / d + 2;
            else h = (r - g) / d + 4;
            h *= 60;
        }

        static Color FromHsl(double h, double s, double l)
        {
            double k = (1 - Math.Abs(2 * l - 1)) * s, x = k * (1 - Math.Abs(h / 60 % 2 - 1)), m = l - k / 2, r, g, b;
            if (h < 60) { r = k; g = x; b = 0; }
            else if (h < 120) { r = x; g = k; b = 0; }
            else if (h < 180) { r = 0; g = k; b = x; }
            else if (h < 240) { r = 0; g = x; b = k; }
            else if (h < 300) { r = x; g = 0; b = k; }
            else { r = k; g = 0; b = x; }
            return Color.FromRgb((byte)Math.Round((r + m) * 255), (byte)Math.Round((g + m) * 255), (byte)Math.Round((b + m) * 255));
        }
    }
}
