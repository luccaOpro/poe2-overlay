using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace PobOverlay
{
    /// <summary>Lo nuevo de esta versión, en una sola vista. Sale una vez al actualizar y se puede volver a ver desde Ajustes.</summary>
    static class News
    {
        /// <summary>Versión de la que habla el texto. Las correcciones chicas no lo vuelven a mostrar.</summary>
        public const string Version = "0.8.0";

        const string Refresh = "", OpenGlyph = "", Pack = "", Fast = "", Person = "";

        public static void Draw(StackPanel body, System.Action done)
        {
            var title = Ui.Text("Novedades de la " + Version, "Text", 17, true);
            title.Margin = new Thickness(0, 0, 0, 8);
            body.Children.Add(title);

            var how = new StackPanel();
            how.Children.Add(Ui.Title("Actualizar tu personaje", "Text"));
            how.Children.Add(Line(Refresh, "Tocá Actualizar y tu personaje llega sin salir del juego. También está arriba, en todas las pestañas."));
            how.Children.Add(Ui.Rule(6));
            how.Children.Add(Ui.Title("Cuánto tarda, según tu Path of Building"));
            how.Children.Add(Case("Good", "Conectado", "Usamos la conexión abierta. Si no responde, probamos en segundo plano."));
            how.Children.Add(Case("Soft", "Cerrado", "Unos 15 segundos. Se abre sin ventana y se cierra solo."));
            how.Children.Add(Case("Soft", "Abierto por separado", "Podés seguir trabajando en tu build. La importación usa otra instancia en segundo plano."));
            how.Children.Add(Ui.Rule(6));
            how.Children.Add(Line(OpenGlyph, "Abrilo siempre con este icono y ya queda conectado."));
            how.Children.Add(Line(Person, "Trae el último personaje que importaste. Para cambiar a otro, importalo una vez en Path of Building."));
            body.Children.Add(Ui.Card(how));

            var more = new StackPanel();
            more.Children.Add(Ui.Title("Además", "Text"));
            more.Children.Add(Line(Pack, "Fijá dos objetos en Comparados para probarlos juntos. En Personaje, elegí una resistencia para buscar mejoras."));
            more.Children.Add(Line(Fast, "En Ajustes podés elegir el resumen de cada comparación y la vista compacta de Personaje."));
            body.Children.Add(Ui.Card(more));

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

        static FrameworkElement Case(string color, string name, string text)
        {
            var g = new Grid { Margin = new Thickness(0, 2, 0, 2) };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(112) });
            g.ColumnDefinitions.Add(new ColumnDefinition());
            g.Children.Add(Ui.Dot(color, name));
            var t = Ui.Text(text);
            Grid.SetColumn(t, 1);
            g.Children.Add(t);
            return g;
        }
    }
}
