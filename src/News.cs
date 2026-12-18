using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace PobOverlay
{
    /// <summary>Lo nuevo de esta versión, en una sola vista. Sale una vez al actualizar y se puede volver a ver desde Ajustes.</summary>
    static class News
    {
        /// <summary>Versión de la que habla el texto. Las correcciones chicas no lo vuelven a mostrar.</summary>
        public const string Version = "0.14.2";

        public static void Draw(StackPanel body, System.Action done)
        {
            var title = Ui.Text((Lang.English?"What’s new in ":"Novedades de la ") + Version, "Text", 17, true);
            title.Margin = new Thickness(0, 0, 0, 8);
            body.Children.Add(title);

            var how = new StackPanel();
            bool en=Lang.English;
            how.Children.Add(Ui.Title("Ctrl+C", "Gold"));
            how.Children.Add(Line("\uE721",en?"Compare gear, prices and crafting advice beside the cursor, even with Crafting closed.":"Compará el equipo, el precio y la recomendación junto al cursor, incluso con Crafting cerrado."));
            how.Children.Add(Line("\uE734",en?"When an orb looks worthwhile, its icon and estimated margin appear in the tooltip.":"Si conviene usar un orbe, la ficha muestra su ícono y el margen estimado."));
            how.Children.Add(Line("\uE8EC",en?"Price spread and listing age flag uncertain sales. Offers are not completed sales.":"La dispersión y antigüedad de las ofertas señalan ventas inciertas. Los anuncios no confirman ventas."));
            how.Children.Add(Line("\uE707",en?"Fewer automatic lookups. Market cooldowns survive restarts.":"Menos consultas automáticas. Las pausas del mercado se respetan al reiniciar."));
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
