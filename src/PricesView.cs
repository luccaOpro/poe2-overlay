using System;
using System.Linq;
using System.Collections.Generic;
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
        readonly System.Windows.Threading.DispatcherTimer batch = new System.Windows.Threading.DispatcherTimer {
            Interval=TimeSpan.FromMilliseconds(95)
        };

        public PricesView(App app, Action redraw)
        {
            this.app = app; this.redraw = redraw;
            batch.Tick += (_,e)=>{batch.Stop(); fill?.Invoke();};
            app.Prices.TableChanged += kind => {if(fill!=null && Types.Contains(kind) && !batch.IsEnabled) batch.Start();};
        }

        /// <summary>Se dejó la pestaña: lo que llegue después no hace falta dibujarlo.</summary>
        public void Leave() { batch.Stop(); fill=null; }

        string[] Types => Prices.TypesOf(group);

        public void Draw(StackPanel body)
        {
            var prices = app.Prices;
            var chips = new System.Windows.Controls.Primitives.UniformGrid { Rows = 1, Margin = new Thickness(0,1,0,7) };
            string[] pictures = { "allprices", "currencymodvalues", "enhancerune", "newsoulcoreendurancecharge", "speedessence", "uncutskillgem", "headhunter", "deliriumsplinter" };
            int icon = 0;
            foreach (var name in new string[] { null }.Concat(Prices.Groups))
            {
                var b = Ui.Chip("", group == name, () => { group = name; redraw(); });
                b.Content = new Image { Source = Art.Paint(pictures[icon++]).ImageSource, Width = 37, Height = 33, Stretch = System.Windows.Media.Stretch.Uniform };
                b.ToolTip = Lang.T(name ?? "Todo");
                b.Padding = new Thickness(1,4,1,4);
                b.Opacity = group == name ? 1 : .83;
                ToolTipService.SetInitialShowDelay(b, 80);
                System.Windows.Automation.AutomationProperties.SetName(b, b.ToolTip.ToString());
                chips.Children.Add(b);
            }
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
            var cache = new Dictionary<Price,UIElement>();
            var card = new StackPanel();
            var frame = Ui.Card(card, 6);
            fill = () =>
            {
                foot.Children.Clear();
                var q = query.Trim();
                var rows = prices.All(types).Where(p => q == "" || p.Name.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0).OrderByDescending(p => p.Ex).ToList();
                if (rows.Count == 0)
                {
                    list.Children.Clear();
                    var error = prices.Error(types);
                    list.Children.Add(Ui.Text(prices.Loading(types) ? "Cargando…" : error ?? (q != "" ? "Nada con ese nombre." : "Sin precios para la liga " + app.League + "."), error != null && !prices.Loading(types) ? "Bad" : "Soft"));
                }
                else
                {
                    var visible=rows.Take(MaxRows).ToArray();
                    if(cache.Count>MaxRows*2)
                        foreach(var p in cache.Keys.Except(visible).ToArray()) cache.Remove(p);
                    int i=0;
                    foreach(var p in visible)
                    {
                        if(!cache.TryGetValue(p,out var row)) cache[p]=row=Row(p);
                        if(i>=card.Children.Count || card.Children[i]!=row)
                        {
                            if(card.Children.Contains(row)) card.Children.Remove(row);
                            card.Children.Insert(i,row);
                        }
                        i++;
                    }
                    if(card.Children.Count>i) card.Children.RemoveRange(i,card.Children.Count-i);
                    if(rows.Count>MaxRows) card.Children.Add(Ui.Text("Seguí escribiendo para ver más.", "Soft", 12));
                    if(!list.Children.Contains(frame)){list.Children.Clear();list.Children.Add(frame);}
                }
                var at = prices.OldestAt(types, out var offline);
                var age = at == null ? "" : DateTime.Now - at.Value < TimeSpan.FromMinutes(1) ? "recién" : "hace " + Ago(DateTime.Now - at.Value);
                var line = Ui.Text("Precios de poe.ninja" + (age != "" ? ", " + (offline ? "sin conexión, de " : "actualizado ") + age : ""), "Soft", 12);
                var refresh = Ui.Icon("\uE72C", "Actualizar", () => { var __ = prices.Ensure(types, true); fill?.Invoke(); });
                refresh.IsEnabled = !prices.Loading(types);
                foot.Children.Add(Ui.Row(line, refresh));
            };
            box.TextChanged += (s, e) => { query = box.Text; batch.Stop(); batch.Start(); };
            fill();
        }

        static string Ago(TimeSpan t) => t.TotalMinutes < 60 ? (int)t.TotalMinutes + " min" : t.TotalHours < 48 ? (int)t.TotalHours + " h" : (int)t.TotalDays + " días";

        static UIElement Row(Price p)
        {
            bool unique = Prices.IsUnique(p.Type);
            var icon = Icons.Priced(p, 28);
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
