using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace PobOverlay
{
    /// <summary>Lo nuevo de esta versión, en una sola vista. Sale una vez al actualizar y se puede volver a ver desde Ajustes.</summary>
    static class News
    {
        /// <summary>Versión de la que habla el texto. Las correcciones chicas no lo vuelven a mostrar.</summary>
        public const string Version = "0.12.2";

        public static void Draw(StackPanel body, System.Action done)
        {
            var title = Ui.Text("Novedades de la " + Version, "Text", 17, true);
            title.Margin = new Thickness(0, 0, 0, 8);
            body.Children.Add(title);

            var how = new StackPanel();
            how.Children.Add(Ui.Title("Una nueva vista del mercado", "Gold"));
            how.Children.Add(Line("\uE77B", "Abrí Personaje desde el retrato. Tienda está en la fila de pestañas. Ajustes se abre desde el engranaje."));
            how.Children.Add(Line("\uE8AB", "Arrastrá la barra o usá la rueda para recorrer las pestañas. Con Mayús + arrastrar cambiás el orden. Podés restaurar el orden desde Ajustes."));
            how.Children.Add(Line("\uE721", "Guardar favorito agrega la búsqueda al Market del juego. El disquete guarda en Biblioteca. El globo abre la web y la flecha abre una ventana de comercio."));
            how.Children.Add(Line("\uE711", "La cruz oculta el panel. Para salir, usá Cerrar la app en Ajustes."));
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
