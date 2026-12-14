using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace PobOverlay
{
    /// <summary>Lo nuevo de esta versión, en una sola vista. Sale una vez al actualizar y se puede volver a ver desde Ajustes.</summary>
    static class News
    {
        /// <summary>Versión de la que habla el texto. Las correcciones chicas no lo vuelven a mostrar.</summary>
        public const string Version = "0.10.0";

        public static void Draw(StackPanel body, System.Action done)
        {
            var title = Ui.Text("Novedades de la " + Version, "Text", 17, true);
            title.Margin = new Thickness(0, 0, 0, 8);
            body.Children.Add(title);

            var how = new StackPanel();
            how.Children.Add(Ui.Title("Tu personaje al día", "Text"));
            how.Children.Add(Line("\uE72C", "Mientras jugás con el panel cerrado, se actualiza cada 10 minutos el último personaje importado en PoB. Podés cambiar el intervalo o elegir Manual en Ajustes."));
            how.Children.Add(Line("\uE701", "El encabezado muestra el estado de PoB. Si el enlace no responde, usamos una instancia temporal en segundo plano."));
            how.Children.Add(Line("\uE77B", "Personaje reúne el daño, las defensas y la progresión. Personalizá los accesos de la barra lateral desde Ajustes."));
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
