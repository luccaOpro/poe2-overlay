using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace PobOverlay
{
    /// <summary>Lo nuevo de esta versión, en una sola vista. Sale una vez al actualizar y se puede volver a ver desde Ajustes.</summary>
    static class News
    {
        /// <summary>Versión de la que habla el texto. Las correcciones chicas no lo vuelven a mostrar.</summary>
        public const string Version = "0.16.0";

        public static void Draw(StackPanel body, System.Action done)
        {
            var title = Ui.Text((Lang.English?"What’s new in ":"Novedades de la ") + Version, "Text", 17, true);
            title.Margin = new Thickness(0, 0, 0, 8);
            body.Children.Add(title);

            var how = new StackPanel();
            bool en=Lang.English;
            how.Children.Add(Ui.Title(en?"Shopping assistant":"Asistente de compras", "Gold"));
            how.Children.Add(Line("\uE721",en?"Filter simulated listings by resistance loss without a new market search.":"En Market, filtrá los anuncios simulados que bajan resistencias sin repetir la búsqueda."));
            how.Children.Add(Line("\uE734",en?"Compare manual offers by gain or points per currency and check the cost of a set.":"En Comparados, ordená por mejora o por puntos por moneda y revisá el costo del conjunto."));
            how.Children.Add(Line("\uE72C",en?"Recalculate after changing weights or gear. Offers last for this session.":"Recalculá al cambiar pesos o equipo. Las ofertas duran esta sesión."));
            how.Children.Add(Line("\uE946",en?"Incomplete checks lower price confidence. Protected comparisons keep the recommended slot. Resetting XP waits for fresh readings.":"Las tasaciones incompletas bajan de confianza. La lupa respeta la ranura protegida. Al reiniciar XP se esperan lecturas nuevas."));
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
