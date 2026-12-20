using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace PobOverlay
{
    /// <summary>Lo nuevo de esta versión, en una sola vista. Sale una vez al actualizar y se puede volver a ver desde Ajustes.</summary>
    static class News
    {
        /// <summary>Versión de la que habla el texto. Las correcciones chicas no lo vuelven a mostrar.</summary>
        public const string Version = "0.15.1";

        public static void Draw(StackPanel body, System.Action done)
        {
            var title = Ui.Text((Lang.English?"What’s new in ":"Novedades de la ") + Version, "Text", 17, true);
            title.Margin = new Thickness(0, 0, 0, 8);
            body.Children.Add(title);

            var how = new StackPanel();
            bool en=Lang.English;
            how.Children.Add(Ui.Title("Ctrl+C · Market", "Gold"));
            how.Children.Add(Line("\uE721",en?"One search per item and up to ten listings. Results are cached for five minutes.":"Una búsqueda por objeto y hasta diez anuncios. Los resultados se guardan cinco minutos."));
            how.Children.Add(Line("\uE707",en?"Rare and magic items use fewer filters. The overlay compares the remaining modifiers locally.":"Los raros y mágicos usan menos filtros. El resto de los afijos se compara en tu PC."));
            how.Children.Add(Line("\uE734",en?"Normal bases and recognised unique equipment use visible defences or DPS when available.":"Las bases normales y los únicos reconocidos usan las defensas o el DPS visibles cuando están disponibles."));
            how.Children.Add(Ui.Title("Crafting", "Gold"));
            how.Children.Add(Line("\uE721",en?"Use Compare orbs for fresh quotes. Ctrl+C uses cached crafting results.":"Usá Comparar orbes para pedir precios nuevos. Ctrl+C reutiliza los resultados de crafting disponibles."));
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
