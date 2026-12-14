using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace PobOverlay
{
    /// <summary>Lo nuevo de esta versión, en una sola vista. Sale una vez al actualizar y se puede volver a ver desde Ajustes.</summary>
    static class News
    {
        /// <summary>Versión de la que habla el texto. Las correcciones chicas no lo vuelven a mostrar.</summary>
        public const string Version = "0.11.0";

        public static void Draw(StackPanel body, System.Action done)
        {
            var title = Ui.Text("Novedades de la " + Version, "Text", 17, true);
            title.Margin = new Thickness(0, 0, 0, 8);
            body.Children.Add(title);

            var how = new StackPanel();
            how.Children.Add(Ui.Title("Qué mejorar primero", "Text"));
            how.Children.Add(Line("\uE721", "En Tienda, Analizar ordena diez lugares según el potencial estimado por PoB. La lupa abre la búsqueda."));
            how.Children.Add(Line("\uE8FD", "En Comparados, anotá el precio de los objetos copiados para ver cuáles entran en tu presupuesto. Fijá hasta tres para probar el conjunto."));
            how.Children.Add(Line("\uE74E", "Guardá búsquedas para otras sesiones o quitá un favorito del juego desde Tienda."));
            how.Children.Add(Line("\uE736", "Desplegá el daño total, las pasivas y el equipo cuando necesites el detalle. El filtro de loot está en Ajustes."));
            body.Children.Add(Ui.Card(how));

            var ok = Ui.Primary("Entendido", done);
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
