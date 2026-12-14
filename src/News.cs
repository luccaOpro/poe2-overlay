using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace PobOverlay
{
    /// <summary>Lo nuevo de esta versión, en una sola vista. Sale una vez al actualizar y se puede volver a ver desde Ajustes.</summary>
    static class News
    {
        /// <summary>Versión de la que habla el texto. Las correcciones chicas no lo vuelven a mostrar.</summary>
        public const string Version = "0.9.0";

        public static void Draw(StackPanel body, System.Action done)
        {
            var title = Ui.Text("Novedades de la " + Version, "Text", 17, true);
            title.Margin = new Thickness(0, 0, 0, 8);
            body.Children.Add(title);

            var how = new StackPanel();
            how.Children.Add(Ui.Title("Tienda y favoritos", "Text"));
            how.Children.Add(Line("\uE734", "Guardá tus búsquedas antes de abrir el market. Si ya lo abriste, usá Exit y volvé a entrar con tu personaje."));
            how.Children.Add(Line("\uE774", "El globo abre la consulta en la web oficial. Podés recuperarla en Recientes durante la sesión."));
            how.Children.Add(Line("\uE74D", "La papelera borra todos los favoritos, incluidos los manuales. Te pide confirmación y guarda una copia."));
            body.Children.Add(Ui.Card(how));
            body.Children.Add(Ui.Text("Desde la barra del nivel podés abrir Personaje o Tienda con un clic.", "Soft", 12));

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
