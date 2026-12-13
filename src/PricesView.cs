using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace PobOverlay
{
    /// <summary>Pestaña Precios: lo que vale cada cosa en poe.ninja, con búsqueda y grupos.</summary>
    class PricesView
    {
        const int MaxRows = 60;
        readonly App app;
        readonly Action redraw;
        string group = "Moneda", query = "";
        Action fill;

        public PricesView(App app, Action redraw)
        {
            this.app = app; this.redraw = redraw;
            app.Prices.Changed += () => fill?.Invoke();
        }

        /// <summary>Se dejó la pestaña: lo que llegue después no hace falta dibujarlo.</summary>
        public void Leave() => fill = null;

        string[] Types => Prices.TypesOf(group);

        public void Draw(StackPanel body)
        {
            var prices = app.Prices;
            var chips = new WrapPanel();
            chips.Children.Add(Ui.Chip("Todo", group == null, () => { group = null; redraw(); }));
            foreach (var g in Prices.Groups) { var name = g; chips.Children.Add(Ui.Chip(g, group == g, () => { group = name; redraw(); })); }
            body.Children.Add(chips);

            var box = Ui.Box(query);
            box.Margin = new Thickness(0, 4, 0, 8);
            body.Children.Add(Ui.Search(box));
            var list = new StackPanel();
            var foot = new StackPanel();
            body.Children.Add(list);
            body.Children.Add(foot);

            var types = Types;
            var _ = prices.Ensure(types);
            fill = () =>
            {
                list.Children.Clear(); foot.Children.Clear();
                var q = query.Trim();
                var rows = prices.All(types).Where(p => q == "" || p.Name.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0).OrderByDescending(p => p.Ex).ToList();
                if (rows.Count == 0)
                {
                    var error = prices.Error(types);
                    list.Children.Add(Ui.Text(prices.Loading(types) ? "Cargando…" : error ?? (q != "" ? "Nada con ese nombre." : "Sin precios para la liga " + app.League + "."), error != null && !prices.Loading(types) ? "Bad" : "Soft"));
                }
                else
                {
                    var card = new StackPanel();
                    foreach (var p in rows.Take(MaxRows)) card.Children.Add(Row(p));
                    if (rows.Count > MaxRows) card.Children.Add(Ui.Text("Seguí escribiendo para ver más.", "Soft", 12));
                    list.Children.Add(Ui.Card(card, 6));
                }
                var at = prices.OldestAt(types, out var offline);
                var age = at == null ? "" : DateTime.Now - at.Value < TimeSpan.FromMinutes(1) ? "recién" : "hace " + Ago(DateTime.Now - at.Value);
                var line = Ui.Text("Precios de poe.ninja" + (age != "" ? ", " + (offline ? "sin conexión, de " : "actualizado ") + age : ""), "Soft", 12);
                var refresh = Ui.Icon("\uE72C", "Actualizar", () => { var __ = prices.Ensure(types, true); fill?.Invoke(); });
                refresh.IsEnabled = !prices.Loading(types);
                foot.Children.Add(Ui.Row(line, refresh));
            };
            box.TextChanged += (s, e) => { query = box.Text; fill(); };
            fill();
        }

        static string Ago(TimeSpan t) => t.TotalMinutes < 60 ? (int)t.TotalMinutes + " min" : t.TotalHours < 48 ? (int)t.TotalHours + " h" : (int)t.TotalDays + " días";

        static UIElement Row(Price p)
        {
            bool unique = Prices.IsUnique(p.Type);
            var icon = unique ? Icons.Item(p.Name, p.Base, "UNIQUE", 28) : p.Type == "UncutGems" || p.Type == "LineageSupportGems" ? Icons.Gem(p.Name, 28) : null;
            var name = new StackPanel();
            name.Children.Add(Ui.Text(p.Name, unique ? "Unique" : "Text", 12.5));
            if (unique && p.Base != "") name.Children.Add(Ui.Text(p.Base, "Soft", 12));
            var right = new StackPanel();
            var price = Ui.Text(p.Text, "Text", 12.5, true);
            price.TextAlignment = TextAlignment.Right;
            right.Children.Add(price);
            if (p.Week != null)
            {
                var w = p.Week.Value;
                var week = Ui.Text(Math.Abs(w) < 0.05 ? "0%" : Prices.Percent(w), Math.Abs(w) < 0.05 ? "Soft" : w > 0 ? "Good" : "Bad", 12);
                week.TextAlignment = TextAlignment.Right;
                right.Children.Add(week);
            }
            var row = (FrameworkElement)Ui.Row(Ui.Beside(icon, name, 6), right);
            row.Margin = new Thickness(0, 2, 0, 2);
            return row;
        }
    }
}
