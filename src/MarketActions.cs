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

        public static FrameworkElement Row(App app, Action save, Action web, bool enabled, Action keep = null)
        {
            var row = new WrapPanel { Margin = new Thickness(0, 6, 0, 0) };
            var favorite = Ui.Primary("Guardar en favorito", save);
            var globe = Ui.Icon("\uE774", "Abrir en la web oficial y guardar en Recientes", web);
            globe.FontSize = 17;
            foreach (var b in new[] { favorite, globe, Exit(app), Clear(app) })
            {
                b.IsEnabled = enabled || b != favorite && b != globe;
                b.Margin = new Thickness(0, 0, 6, 4);
                b.MinHeight = b.MinWidth = 32;
                row.Children.Add(b);
            }
            if (keep != null)
            {
                var saveLocal = Ui.Icon("\uE74E", "Guardar búsqueda para próximas sesiones", keep);
                saveLocal.IsEnabled = enabled;
                saveLocal.MinWidth = saveLocal.MinHeight = 32;
                row.Children.Add(saveLocal);
            }
            return row;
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
