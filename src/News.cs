using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace PobOverlay
{
    /// <summary>Lo nuevo de esta versión, en una sola vista. Sale una vez al actualizar y se puede volver a ver desde Ajustes.</summary>
    static class News
    {
        /// <summary>Versión de la que habla el texto. Las correcciones chicas no lo vuelven a mostrar.</summary>
        public const string Version = "0.13.3";

        public static void Draw(StackPanel body, System.Action done)
        {
            var title = Ui.Text((Lang.English?"What’s new in ":"Novedades de la ") + Version, "Text", 17, true);
            title.Margin = new Thickness(0, 0, 0, 8);
            body.Children.Add(title);

            var how = new StackPanel();
            bool en=Lang.English;
            how.Children.Add(Ui.Title(en?"Character refresh":"Actualizar personaje", "Gold"));
            how.Children.Add(Line("\uE721",en?"Ctrl+C compares equipment and checks asking prices. Similar matches may use wider ranges.":"Ctrl+C compara equipo y consulta ofertas. Las coincidencias aproximadas pueden tener rangos más amplios."));
            how.Children.Add(Line("\uE734",en?"Refresh only syncs your character. Use the star in Guide to save market searches.":"Actualizar solo sincroniza el personaje. Usá la estrella de Guía para guardar búsquedas en el mercado."));
            how.Children.Add(Line("\uE8EC",en?"One price per seller. The sample is drawn from the cheapest listings, not completed sales.":"Un precio por vendedor. La muestra usa las ofertas más económicas. No registra ventas cerradas."));
            how.Children.Add(Line("\uE707",en?"In Profile, check projected resistances and find gear for each gap.":"En Perfil, revisá resistencias proyectadas y buscá equipo para cubrir lo que falta."));
            how.Children.Add(Line("\uE707",en?"Copy a waystone to check marked modifiers. Edit your build rules in Settings.":"Copiá una piedra de mapa para ver alertas. Editá las reglas de tu build en Ajustes."));
            how.Children.Add(Line("\uE916",en?"Expand Session in Profile for map times and XP. Optional live XP is in Settings.":"Desplegá Sesión en Perfil para ver tiempos de mapas y XP. Activá la lectura en vivo en Ajustes."));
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
