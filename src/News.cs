using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace PobOverlay
{
    /// <summary>Lo nuevo de esta versión, en una sola vista. Sale una vez al actualizar y se puede volver a ver desde Ajustes.</summary>
    static class News
    {
        /// <summary>Versión de la que habla el texto. Las correcciones chicas no lo vuelven a mostrar.</summary>
        public const string Version = "0.14.1";

        public static void Draw(StackPanel body, System.Action done)
        {
            var title = Ui.Text((Lang.English?"What’s new in ":"Novedades de la ") + Version, "Text", 17, true);
            title.Margin = new Thickness(0, 0, 0, 8);
            body.Children.Add(title);

            var how = new StackPanel();
            bool en=Lang.English;
            how.Children.Add(Ui.Title("Crafting", "Gold"));
            how.Children.Add(Line("\uE721",en?"Open Crafting and press Ctrl+C in the English client. Use Ctrl+Alt+C for ambiguous affixes.":"Abrí Crafting y usá Ctrl+C con el juego en inglés. Si hay dudas, usá Ctrl+Alt+C."));
            how.Children.Add(Line("\uE734",en?"Compare orbs with selling now using Craft of Exile weights and grouped asking prices.":"Compará orbes y venta con pesos de Craft of Exile y precios agrupados del mercado."));
            how.Children.Add(Line("\uE8EC",en?"Simulate risk and margin vs selling now. Asking prices may differ from actual sales.":"Simulá riesgo y margen frente a vender hoy. Los anuncios pueden diferir de las ventas."));
            how.Children.Add(Line("\uE707",en?"Track costs and sales by league. Compare level 80 bases in Opportunities.":"Anotá costos y ventas por liga. Compará bases de nivel 80 en Oportunidades."));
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
