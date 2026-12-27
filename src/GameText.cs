using System;
using System.Linq;

namespace PobOverlay
{
    /// <summary>Reconoce los textos que copia el juego.</summary>
    static class GameText
    {
        static readonly char[] Colons = { ':', '：' };

        public static bool IsItem(string text) => text.StartsWith("Item Class:", StringComparison.Ordinal);

        /// <summary>Un item copiado con el juego en otro idioma: clase y rareza con dos puntos, y después los separadores.</summary>
        public static bool IsForeignItem(string text)
        {
            if (IsItem(text)) return false;
            var lines = text.Replace("\r", "").Split('\n');
            return lines.Length > 3 && lines[0].IndexOfAny(Colons) > 0 && lines[1].IndexOfAny(Colons) > 0
                && lines.Skip(2).Any(l => l.Trim() == "--------");
        }
    }
}
