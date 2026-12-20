using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace PobOverlay
{
    /// <summary>Lo nuevo de esta versión, en una sola vista. Sale una vez al actualizar y se puede volver a ver desde Ajustes.</summary>
    static class News
    {
        /// <summary>Versión de la que habla el texto. Las correcciones chicas no lo vuelven a mostrar.</summary>
        public const string Version = "0.15.0";

        public static void Draw(StackPanel body, System.Action done)
        {
            var title = Ui.Text((Lang.English?"What’s new in ":"Novedades de la ") + Version, "Text", 17, true);
            title.Margin = new Thickness(0, 0, 0, 8);
            body.Children.Add(title);

            var how = new StackPanel();
            bool en=Lang.English;
            how.Children.Add(Ui.Title("Market", "Gold"));
            how.Children.Add(Line("\uE721",en?"Test up to 10 listings in PoB. Sort by gain per cost, gain or price.":"Probá hasta 10 anuncios en PoB. Ordená por mejora por costo, mejora o precio."));
            how.Children.Add(Line("\uE707",en?"Results stay in memory for five minutes. Sorting runs locally.":"Los resultados se conservan cinco minutos. El orden se calcula en tu PC."));
            how.Children.Add(Line("\uE734",en?"★ PoE saves to the game. The disk keeps a local copy only.":"★ PoE guarda en el juego. El disquete guarda solo en Biblioteca."));
            how.Children.Add(Ui.Title("Ctrl+C", "Gold"));
            how.Children.Add(Line("\uE734",en?"Damage, survival, mobility and ailment avoidance alongside your score.":"Daño, supervivencia, movilidad y utilidad junto al puntaje."));
            body.Children.Add(Ui.Card(how));

            var ok = Ui.Primary(en?"Got it":"Entendido", done);
            ok.HorizontalAlignment = HorizontalAlignment.Left;
            body.Children.Add(ok);
        }

        static FrameworkElement Line(string glyph, string text)
        {
            var g = Ui.Text(glyph, "Soft", 14);
            g.FontFamily = new FontFamily("Segoe MDL2 Assets");
            g.Width = 18;
            g.VerticalAlignment = VerticalAlignment.Top;
            g.Margin = new Thickness(0, 2, 0, 0);
            var row = Ui.Beside(g, Ui.Text(text));
            row.Margin = new Thickness(0, 3, 0, 3);
            return row;
        }
    }
}
