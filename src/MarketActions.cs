using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;

namespace PobOverlay
{
    static class MarketActions
    {
        public static Button Exit(App app)
        {
            var button = Ui.Button("Exit", app.ReloadMarket);
            button.ToolTip = "Enviar /exit al juego y volver al selector de personaje";
            System.Windows.Automation.AutomationProperties.SetName(button, "Exit · Salir al selector de personaje");
            return button;
        }

        public static Button Clear(App app)
        {
            Button button = null;
            button = Ui.Icon("\uE74D", "Borrar todos los favoritos del market", () =>
            {
                try
                {
                    var folder = MarketSaves.Folder;
                    int count = MarketSaves.CountAll(folder);
                    if (count == 0) { app.TradeStatus("No hay favoritos guardados."); return; }
                    var root = Path.Combine(Settings.Folder, "market-backups");
                    if (MessageBox.Show(Window.GetWindow(button),
                        "¿Borrar todos los favoritos del market (" + count + "), incluidos los que guardaste a mano?\n\n" +
                        "Se guardará una copia en " + root + ".\nSi ya abriste el market, usá Exit y volvé a entrar.",
                        "Borrar favoritos", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes) return;
                    if (MarketSaves.CountAll(folder) != count) { app.TradeStatus("Cambió la lista. Revisala y probá de nuevo."); return; }
                    var backup = MarketSaves.ClearAll(folder, root);
                    app.TradeStatus(backup == null ? "No hay favoritos guardados." : "Favoritos borrados · Si abriste el market, usá Exit y volvé a entrar.");
                }
                catch (Exception e) { app.TradeStatus("No se completó el borrado. " + e.Message); }
            });
            button.HorizontalAlignment = HorizontalAlignment.Left;
            return button;
        }

        public static FrameworkElement Row(App app, Action save, Action web, bool enabled, Action keep = null, Action reset = null, Action search = null)
        {
            var row = new Grid { Margin = new Thickness(10, 7, 10, 7) };
            var left = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Left };
            var right = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
            var favorite = Ui.Primary(search == null ? "Guardar favorito" : "Buscar", search ?? save);
            favorite.Width = search == null ? 166 : 198;
            favorite.FontSize = search == null ? 12 : 14;
            favorite.HorizontalAlignment = HorizontalAlignment.Center;
            favorite.ToolTip = search == null ? "Guardar en los favoritos del Market" : "Buscar en la ventana de comercio";
            favorite.IsEnabled = enabled;
            row.Children.Add(favorite);
            row.Children.Add(left);
            row.Children.Add(right);
            var globe = Ui.Icon("\uE774", "Abrir en la web oficial y guardar en Recientes", web);
            Art.Key(globe, "optionsiconweb");
            globe.IsEnabled = enabled;
            if (reset != null)
            {
                var broom = Ui.Icon("\uE75C", "Limpiar modificadores y restablecer filtros de equipo. Conserva presupuesto y vendedor", reset);
                Art.Key(broom, "fouriconclear");
                right.Children.Add(broom);
            }
            right.Children.Add(globe);
            if (keep != null)
            {
                var local = Ui.Icon("\uE74E", "Guardar en la Biblioteca local", keep);
                local.IsEnabled = enabled;
                left.Children.Add(local);
            }
            if (search != null)
            {
                var star = Ui.Icon("\uE734", "Guardar en favoritos del Market", save);
                star.IsEnabled = enabled;
                left.Children.Add(star);
            }
            else left.Children.Add(Exit(app));
            foreach (var group in new[] { left, right })
                foreach (Button b in group.Children)
                {
                    b.Margin = new Thickness(2,0,2,0);
                    b.MinHeight = b.MinWidth = 33;
                }
            return new Border { Child = row }.Res(Border.BackgroundProperty, "Rail");
        }

        public static FrameworkElement Recent(App app, string name, string query, string league)
        {
            var panel = new StackPanel { Margin = new Thickness(0, 6, 0, 4) };
            panel.Children.Add(Ui.Text(name + " · " + league, "Text", 12, true));
            panel.Children.Add(Row(app, () => app.SaveFavorite(name, query, league), () =>
            {
                try { Trade.Open(query, league); }
                catch (Exception e) { app.TradeStatus(e.Message); }
            }, true));
            return panel;
        }
    }
}
