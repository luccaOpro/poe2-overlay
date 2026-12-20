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
            var button = Ui.Icon("\uE72C", "Recargar Market", app.ReloadMarket);
            button.ToolTip = Lang.T(app.Settings.Reenter ? "Recargar Market · /exit y Enter" : "Recargar Market · /exit");
            System.Windows.Automation.AutomationProperties.SetName(button, Lang.T("Exit · Salir al selector de personaje"));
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
                        Lang.English ? "Delete all " + count + " market favourites, including manually saved entries?\n\nBackup: " + root + ". Reload the market afterwards." : "¿Borrar todos los favoritos del market (" + count + "), incluidos los que guardaste a mano?\n\n" +
                        "Se guardará una copia en " + root + ".\nSi ya abriste el market, usá Exit y volvé a entrar.",
                        Lang.T("Borrar favoritos"), MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes) return;
                    if (MarketSaves.CountAll(folder) != count) { app.TradeStatus("Cambió la lista. Revisala y probá de nuevo."); return; }
                    var backup = MarketSaves.ClearAll(folder, root);
                    app.TradeStatus(backup == null ? "No hay favoritos guardados." : "Favoritos borrados · Si abriste el market, usá Exit y volvé a entrar.");
                }
                catch (Exception e) { app.TradeStatus("No se completó el borrado. " + e.Message); }
            });
            Art.Key(button, "fouriconclear");
            button.HorizontalAlignment = HorizontalAlignment.Left;
            return button;
        }

        public static FrameworkElement Row(App app, Action save, Action web, bool enabled, Action keep = null)
        {
            var row = new Grid { Margin = new Thickness(10, 7, 10, 7) };
            var left = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Left };
            var right = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
            var search = Ui.Primary("Buscar", web);
            search.Width = keep == null ? 138 : 198;
            search.FontSize = 15;
            search.HorizontalAlignment = HorizontalAlignment.Center;
            search.ToolTip = Lang.T("Buscar en el navegador oficial");
            search.IsEnabled = enabled;
            row.Children.Add(search);
            row.Children.Add(left);
            row.Children.Add(right);
            var star = Ui.Button("", save);
            var symbol = Ui.Text("★", "Gold", 16);
            symbol.FontFamily = new System.Windows.Media.FontFamily("Segoe UI Symbol");
            star.Content = Ui.Beside(symbol, Ui.Text("PoE", "Text", 13), 4);
            star.Padding = new Thickness(6, 1, 6, 1);
            star.ToolTip = Lang.English ? "Save to in-game favourites" : "Guardar en favoritos del juego";
            System.Windows.Automation.AutomationProperties.SetName(star, star.ToolTip.ToString());
            star.IsEnabled = enabled;
            right.Children.Add(star);
            if (keep != null)
            {
                var local = Ui.Icon("\uE74E", "Guardar en la Biblioteca local", keep);
                local.ToolTip = Lang.English ? "Local library only" : "Solo Biblioteca local";
                local.IsEnabled = enabled;
                left.Children.Add(local);
                left.Children.Add(Exit(app));
                right.Children.Add(Clear(app));
            }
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
