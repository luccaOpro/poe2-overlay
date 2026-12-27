using System;
using System.IO;
using System.Linq;

namespace PobOverlay
{
    static partial class Tests
    {
        static void TestSpanish()
        {
            void Same(string what, string es, string en)
            {
                var read = SpanishItem.Read(es.Replace("\r", "").Replace("\n", "\r\n"));
                var got = read?.Text.Replace("\r", "");
                bool ok = got == en.Replace("\r", "") && read.Missing.Count == 0;
                Ok(ok, "español: " + what);
                if (!ok) Console.WriteLine("---- salió\n" + got + "\n---- falta: " + string.Join(" | ", read?.Missing ?? Enumerable.Empty<string>()));
            }
            Same("arma rara con copia avanzada", @"Clase de objeto: Dagas
Rareza: Raro
Filo del alba
Daga de ritual
--------
Calidad: +20% (augmented)
Daño físico: 60-140 (augmented)
Probabilidad de impacto crítico: 15.00%
Ataques por segundo: 1.60
--------
Requiere: Nivel 78, 100 Des, 80 Int
--------
Engarces: S 
--------
Nivel de objeto: 80
--------
Daño físico aumentado un 18% (rune)
--------
{ Mod. de prefijo ""fulgente"" (Grado: 1) — Daño, Físico, Ataque }
Agrega de 30(26-39) a 60(44-66) de daño físico
{ Mod. de sufijo ""del campeón"" profanado (Grado: 1) }
Acumulación de aturdimiento aumentada un 75(71-80)%
{ Mod. de sufijo ""de la esencia "" de fabricación (Grado: 1) — Ataque }
+2 al nivel de todas las habilidades de ataque
--------
Corrupto", @"Item Class: Daggers
Rarity: Rare
Filo del alba
Ritual Dagger
--------
Quality: +20% (augmented)
Physical Damage: 60-140 (augmented)
Critical Hit Chance: 15.00%
Attacks per Second: 1.60
--------
Requires: Level 78, 100 Dex, 80 Int
--------
Sockets: S
--------
Item Level: 80
--------
18% increased Physical Damage (rune)
--------
{ Prefix Modifier ""Flaring"" (Tier: 1) — Damage, Physical, Attack }
Adds 30(26-39) to 60(44-66) Physical Damage
{ Desecrated Suffix Modifier ""of the Champion"" (Tier: 1) }
Causes 75(71-80)% increased Stun Buildup
{ Crafted Suffix Modifier ""of the Essence"" (Tier: 1) — Attack }
+2 to Level of all Attack Skills
--------
Corrupted");
            Same("mágico con la base dentro del nombre", @"Clase de objeto: Cinturones
Rareza: Mágico
Cinturón pesado robusto del oso
--------
Requiere: Nivel 50
--------
Nivel de objeto: 70
--------
+85 a la vida máxima
+15 a la fuerza", @"Item Class: Belts
Rarity: Magic
Heavy Belt
--------
Requires: Level 50
--------
Item Level: 70
--------
+85 to maximum Life
+15 to Strength");
            Same("único", @"Clase de objeto: Armaduras corporales
Rareza: Único
Zarzacoraza
Coraza oxidada
--------
Armadura: 40
--------
Nivel de objeto: 12", @"Item Class: Body Armours
Rarity: Unique
Bramblejack
Rusted Cuirass
--------
Armour: 40
--------
Item Level: 12");
            Same("moneda", "Clase de objeto: Objetos monetarios apilables\nRareza: Objetos monetarios\nOrbe de alquimia\n--------\nTamaño de la pila: 3/20", "Item Class: Stackable Currency\nRarity: Currency\nOrb of Alchemy\n--------\nStack Size: 3/20");
            Ok(SpanishItem.Read("Clase de objeto: Anillos\nRareza: Raro\nMástil dañino\nAnillo de hierro\n--------").Text.Contains("Mastil danino"), "español: nombre sin tildes para PoB");
            var odd = SpanishItem.Read("Clase de objeto: Anillos\nRareza: Raro\nLazo\nAnillo de hierro\n--------\nNivel de objeto: 60\n--------\nPropiedad inventada un 12%");
            Ok(odd.Missing.Count == 1 && odd.Text.Contains("Iron Ring"), "español: avisa las propiedades que no conoce");
            Ok(SpanishItem.Read("Item Class: Belts\nRarity: Rare\nX\nHeavy Belt") == null && SpanishItem.Read("Clase de objeto: ") == null, "español: no toca otros textos");
            Ok(MapRules.IsMap("Piedras guía"), "español: piedras guía");
            var pairs = Environment.GetEnvironmentVariable("ES_PARES"); // control largo: frases en español, tab, inglés
            if (pairs == null) return;
            int bad = 0, all = 0;
            foreach (var row in File.ReadAllLines(pairs))
            {
                var p = row.Split('\t');
                var r = SpanishItem.Read("Clase de objeto: " + p[0] + "\nRareza: Raro\nX\nY\n--------\n" + (p[1] == "1" ? "Ataques por segundo: 1.5\n" : "") + "--------\n" + p[2].Replace("\\n", "\n"));
                var got = string.Join("\n", r.Text.Replace("\r", "").Split('\n').SkipWhile(l => l != "--------").Skip(1).SkipWhile(l => l != "--------").Skip(1));
                all++;
                if (got != p[3].Replace("\\n", "\n")) { if (bad++ < 40) Console.WriteLine("  PAR " + p[2] + "\n   -> " + got.Replace("\n", "\\n") + "\n   != " + p[3]); }
            }
            Console.WriteLine("  pares: " + all + ", distintos: " + bad);
        }
    }
}
