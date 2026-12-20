using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace PobOverlay
{
    /// <summary>Persistent saved searches, stored in the overlay data folder and independent of the game market.</summary>
    sealed class SavedTrades
    {
        sealed class Entry { public string Name { get; set; } public string Query { get; set; } public string League { get; set; } }
        readonly App app;
        readonly Action redraw;
        readonly string path = Path.Combine(Settings.Folder, "saved-trades.json");
        List<Entry> entries;
        bool invalid;
        bool open, favorites;

        public SavedTrades(App app, Action redraw)
        {
            this.app = app; this.redraw = redraw;
            try { entries = Json.Read<List<Entry>>(File.Exists(path) ? File.ReadAllText(path) : "[]") ?? new List<Entry>(); }
            catch { entries = new List<Entry>(); invalid = true; }
        }

        void Persist(List<Entry> updated)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            var tmp = path + ".tmp-" + Guid.NewGuid().ToString("N");
            if (invalid) throw new IOException("No se pudo leer la lista guardada. Se conservó el archivo.");
            try
            {
                File.WriteAllText(tmp, Json.Write(updated));
                if (File.Exists(path)) File.Replace(tmp, path, null); else File.Move(tmp, path);
                entries = updated;
            }
            finally { if (File.Exists(tmp)) File.Delete(tmp); }
        }

        public void Store(string name, string query, string league)
        {
            var updated = entries.Where(x => x.Name != name || x.League != league || x.Query != query).ToList();
            updated.Insert(0, new Entry { Name = name, Query = query, League = league });
            Persist(updated);
            app.TradeStatus(Lang.English ? "Saved locally. Use ★ PoE for in-game favourites." : "Guardada en Biblioteca. Usá ★ PoE para favoritos del juego.");
            redraw();
        }

        public Button Save(string name, string query, string league)
        {
            var button = Ui.Button("Guardar búsqueda", () =>
            {
                try { Store(name, query, league); }
                catch (Exception e) { app.TradeStatus("No se pudo guardar la búsqueda. " + e.Message); }
            });
            button.ToolTip = Lang.T("Guardar fuera del juego para usarla en otra sesión");
            return button;
        }

        public UIElement Draw()
        {
            var panel = new StackPanel();
            var tabs = new WrapPanel();
            tabs.Children.Add(Ui.Chip("Guardadas · " + entries.Count, open, () => { open = !open; favorites = false; redraw(); }));
            tabs.Children.Add(Ui.Chip("Favoritos del juego", favorites, () => { favorites = !favorites; open = false; redraw(); }));
            panel.Children.Add(tabs);
            if (favorites)
            {
                var files = MarketSaves.AllSlots(MarketSaves.Folder).ToList();
                if (files.Count == 0) panel.Children.Add(Ui.Text("Sin favoritos.", "Soft", 12));
                foreach (var file in files)
                {
                    var title = MarketSaves.NameOf(file);
                    if (string.IsNullOrEmpty(title)) title = Path.GetFileName(file);
                    var trash = Ui.Icon("\uE74D", "Quitar " + title, () =>
                    {
                        try
                        {
                            var bytes = File.ReadAllBytes(file);
                            var now = MarketSaves.NameOf(file);
                            if ((string.IsNullOrEmpty(now) ? Path.GetFileName(file) : now) != title)
                            { redraw(); app.TradeStatus("Cambió la lista. Revisá el favorito."); return; }
                            if (MessageBox.Show(Window.GetWindow(panel), Lang.T("¿Borrar «") + title + Lang.T("» del juego? Se guardará una copia."), Lang.T("Favoritos"), MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes) return;
                            MarketSaves.RemoveOne(MarketSaves.Folder, file, Path.Combine(Settings.Folder, "market-backups"), bytes);
                            redraw(); app.TradeStatus("Favorito quitado. Si abriste el market, usá Exit.");
                        }
                        catch (Exception e) { app.TradeStatus(e.Message); }
                    });
                    panel.Children.Add(Ui.Row(Ui.Text(title), trash));
                }
                panel.Children.Add(MarketActions.Exit(app));
            }
            if (open)
                foreach (var item in entries.ToList())
                {
                    var row = new StackPanel { Margin = new Thickness(0, 5, 0, 2) };
                    row.Children.Add(Ui.Text(item.Name + " · " + item.League, "Text", 12, true));
                    var restore = new WrapPanel();
                    var fav = Ui.Icon("\uE734", "Guardar en favorito", () => app.SaveFavorite(item.Name, item.Query, item.League));
                    var web = Ui.Icon("\uE774", "Abrir en la web oficial", () => { try { Trade.Open(item.Query, item.League); } catch (Exception e) { app.TradeStatus(e.Message); } });
                    restore.Children.Add(fav); restore.Children.Add(web); row.Children.Add(restore);
                    var remove = Ui.Button("Quitar", () =>
                    {
                        if (MessageBox.Show(Window.GetWindow(panel), Lang.T("¿Quitar esta búsqueda guardada?"), Lang.T("Búsquedas guardadas"), MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes) return;
                        try { Persist(entries.Where(x => x != item).ToList()); redraw(); } catch (Exception e) { app.TradeStatus("No se pudo actualizar. " + e.Message); }
                    }, true);
                    remove.HorizontalAlignment = HorizontalAlignment.Left;
                    row.Children.Add(remove); panel.Children.Add(row);
                }
            return Ui.Card(panel);
        }
    }
}
