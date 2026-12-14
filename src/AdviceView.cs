using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace PobOverlay
{
    /// <summary>Consejos de mejora en contexto: runas y propiedades de un item, soportes de una habilidad. Se calculan al pedirlos y se guardan hasta que cambia el personaje.</summary>
    class AdviceView
    {
        class Entry { public Node Result; public string Error; public bool Busy = true; }

        const int Shown = 8;
        static readonly string[] runeTypes = { "Runes", "SoulCores", "Idols" };

        readonly App app;
        readonly Action redraw;
        readonly Func<List<object>> weights;
        readonly Action<string, Node> search;
        readonly Dictionary<string, Entry> cache = new Dictionary<string, Entry>();
        readonly HashSet<string> expanded = new HashSet<string>();
        int version = -1;

        /// <param name="weights">Los pesos del personaje, como los manda la tienda.</param>
        /// <param name="search">Abre la tienda con una propiedad ya elegida: lugar y propiedad.</param>
        public AdviceView(App app, Action redraw, Func<List<object>> weights, Action<string, Node> search)
        {
            this.app = app; this.redraw = redraw; this.weights = weights; this.search = search;
        }

        public bool Busy => cache.Values.Any(e => e.Busy);

        public static bool HasRunes(string slot) => slot == "Weapon 1" || slot == "Weapon 2" || slot == "Helmet" || slot == "Body Armour" || slot == "Gloves" || slot == "Boots";

        Entry Get(string cmd, string arg, Dictionary<string, object> args, bool weighted)
        {
            if (version != app.StateVersion) { cache.Clear(); version = app.StateVersion; }
            List<object> w = null;
            if (weighted) { w = weights(); if (w.Count > 0) args["weights"] = w; }
            var key = cmd + "|" + arg + "|" + (w == null ? "" : Json.Write(w));
            if (cache.TryGetValue(key, out var e)) return e;
            e = cache[key] = new Entry();
            Run(e, key, cmd, args);
            return e;
        }

        async void Run(Entry e, string key, string cmd, Dictionary<string, object> args)
        {
            int v = app.StateVersion;
            try { e.Result = await app.Engine.Call(cmd, args); }
            catch (Exception x) { e.Error = x.Message; Log.Write(cmd + ": " + x.Message); }
            e.Busy = false;
            if (v != app.StateVersion) { if (cache.TryGetValue(key, out var pending) && pending == e) cache.Remove(key); return; } // el personaje cambió: el resultado ya no vale
            redraw();
        }

        static UIElement Waiting(Entry e) => e.Busy ? Ui.Text("Calculando…", "Soft", 12) : Ui.Text(e.Error, "Soft", 12);

        Button More(string key, int count)
        {
            bool open = expanded.Contains(key);
            var b = Ui.Button(open ? "Ver menos" : "Ver más (" + (count - Shown) + ")", () => { if (open) expanded.Remove(key); else expanded.Add(key); redraw(); }, true);
            b.HorizontalAlignment = HorizontalAlignment.Left;
            return b;
        }

        static UIElement Pair(string label, double pct)
        {
            var p = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
            var l = Ui.Text(label + " ", "Soft", 12);
            p.Children.Add(l);
            p.Children.Add(PanelWindow.Delta(pct));
            return p;
        }

        // ---------------------------------------------------------------- Runas

        public UIElement Runes(string slot)
        {
            var w = new StackPanel { Margin = new Thickness(0, 8, 0, 0) };
            var e = Get("runes", slot, new Dictionary<string, object> { ["slot"] = slot }, true);
            if (e.Result == null) { w.Children.Add(Waiting(e)); return w; }
            var _ = app.Prices.Ensure(runeTypes);
            var r = e.Result;
            string note = r["sockets"].Int == 0 ? "Sin engarces: se calcula como si tuviera uno." : r["replaces"].Text != "" ? "Reemplazaría a " + r["replaces"].Text + "." : "";
            if (note != "") w.Children.Add(Ui.Text(note, "Soft", 12));
            var list = r["list"].ToList();
            if (list.Count == 0) w.Children.Add(Ui.Text("Nada mejora este item.", "Soft", 12));
            string key = "runes|" + slot;
            foreach (var x in list.Take(expanded.Contains(key) ? 40 : Shown)) w.Children.Add(RuneRow(x));
            if (list.Count > Shown) w.Children.Add(More(key, list.Count));
            return w;
        }

        UIElement RuneRow(Node x)
        {
            var name = x["name"].Text;
            var left = new StackPanel();
            left.Children.Add(Ui.Text(name + (x["type"].Text == "SoulCore" ? "  (Soul Core)" : x["type"].Text == "Idol" ? "  (ídolo)" : ""), "Text", 12.5, true));
            foreach (var l in x["lines"]) left.Children.Add(Words.Rich(l.Text, "Soft", 12));
            var right = new StackPanel();
            right.Children.Add(Pair("Daño", x["dpsPct"].Number ?? 0));
            right.Children.Add(Pair("Vida ef.", x["ehpPct"].Number ?? 0));
            var price = app.Prices.Peek(name, runeTypes);
            if (price != null) { var t = Ui.Text(price.Text, "Soft", 12); t.TextAlignment = TextAlignment.Right; right.Children.Add(t); }
            var row = (FrameworkElement)Ui.Row(Ui.Beside(Icons.Item(null, name, "NORMAL", 28), left, 6), right);
            row.Margin = new Thickness(0, 4, 0, 4);
            return row;
        }

        // ---------------------------------------------------------------- Propiedades

        public UIElement Mods(string slot)
        {
            var w = new StackPanel { Margin = new Thickness(0, 8, 0, 0) };
            var e = Get("topMods", slot, new Dictionary<string, object> { ["slot"] = slot }, true);
            if (e.Result == null) { w.Children.Add(Waiting(e)); return w; }
            var list = e.Result["list"].ToList();
            if (list.Count == 0) w.Children.Add(Ui.Text("Sin propiedades para mostrar.", "Soft", 12));
            string key = "mods|" + slot;
            foreach (var m in list.Take(expanded.Contains(key) ? 40 : Shown)) w.Children.Add(ModRow(slot, m));
            if (list.Count > Shown) w.Children.Add(More(key, list.Count));
            return w;
        }

        UIElement ModRow(string slot, Node m)
        {
            var v = m["value"].Number;
            var text = v == null ? m["text"].Text : m["text"].Text.Replace("# to #", "#").Replace("#", v.Value.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture));
            var left = new StackPanel();
            left.Children.Add(Words.Rich(text, "Text", 12.5, true));
            left.Children.Add(Bar(Math.Max(0, Math.Min(100, m["gain"].Number ?? 0)) / 100));
            var go = Ui.Icon("\uE721", "Buscar", () => search(slot, m));
            go.VerticalAlignment = VerticalAlignment.Center;
            var g = new Grid { Margin = new Thickness(0, 3, 0, 3) };
            g.ColumnDefinitions.Add(new ColumnDefinition());
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.Children.Add(left);
            Grid.SetColumn(go, 1);
            g.Children.Add(go);
            return g;
        }

        static UIElement Bar(double fraction)
        {
            var g = new Grid { Height = 4, Margin = new Thickness(0, 3, 0, 0) };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Math.Max(0.0001, fraction), GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Math.Max(0.0001, 1 - fraction), GridUnitType.Star) });
            var back = new Border { CornerRadius = new CornerRadius(2) }.Res(Border.BackgroundProperty, "Line");
            Grid.SetColumnSpan(back, 2);
            g.Children.Add(back);
            g.Children.Add(new Border { CornerRadius = new CornerRadius(2) }.Res(Border.BackgroundProperty, "Spirit"));
            return g;
        }

        // ---------------------------------------------------------------- Soportes

        public UIElement Supports(int index)
        {
            var w = new StackPanel { Margin = new Thickness(0, 4, 0, 0) };
            var e = Get("supports", index.ToString(), new Dictionary<string, object> { ["index"] = index }, false);
            if (e.Result == null) { w.Children.Add(Waiting(e)); return w; }
            var r = e.Result;
            var current = r["current"].ToList();
            if (current.Count > 0)
            {
                w.Children.Add(Ui.Title("Puestos"));
                foreach (var c in current)
                {
                    double p = c["pct"].Number ?? 0;
                    var value = Math.Abs(p) < 0.05 ? Ui.Text("—", "Soft", 12.5, true) : Ui.Text(Prices.Percent(p), p < 0 ? "Bad" : "Good", 12.5, true);
                    value.TextAlignment = TextAlignment.Right;
                    var row = (FrameworkElement)Ui.Row(Ui.Beside(Icons.Gem(c["name"].Text, 18), Ui.Text(c["name"].Text, "Text", 12.5), 6), value);
                    row.Margin = new Thickness(0, 1, 0, 1);
                    w.Children.Add(row);
                }
            }
            var list = r["list"].ToList();
            if (list.Count > 0)
            {
                if (list.Any(x => x["lineage"].True)) { var _ = app.Prices.Ensure("LineageSupportGems"); }
                var t = Ui.Title(r["free"].True ? "Para sumar" : "Para cambiar (ya tiene 5)");
                t.Margin = new Thickness(0, 8, 0, 4);
                w.Children.Add(t);
                string key = "sup|" + index;
                // Los lineage son únicos y caros: van aparte para no tapar a los que se consiguen
                var common = list.Where(x => !x["lineage"].True).ToList();
                foreach (var s in common.Take(expanded.Contains(key) ? 30 : Shown)) w.Children.Add(SupportRow(s));
                if (common.Count > Shown) w.Children.Add(More(key, common.Count));
                var lineage = list.Where(x => x["lineage"].True).Take(3).ToList();
                if (lineage.Count > 0)
                {
                    var lt = Ui.Title("Lineage");
                    lt.Margin = new Thickness(0, 8, 0, 4);
                    w.Children.Add(lt);
                    foreach (var s in lineage) w.Children.Add(SupportRow(s));
                }
            }
            else w.Children.Add(Ui.Text("No encontramos soportes que mejoren el daño.", "Soft", 12));
            return w;
        }

        UIElement SupportRow(Node s)
        {
            var name = s["name"].Text;
            var left = new StackPanel();
            left.Children.Add(Ui.Text(name, "Text", 12.5));
            var facts = new List<string>();
            if (s["tier"].Int > 0) facts.Add("nivel " + s["tier"].Int);
            if (s["lineage"].True) { var price = app.Prices.Peek(name, new[] { "LineageSupportGems" }); facts.Add(price != null ? price.Text : "lineage"); }
            if (s["replaces"].Text != "") facts.Add("reemplaza a " + s["replaces"].Text);
            if (facts.Count > 0) left.Children.Add(Ui.Text(string.Join(", ", facts), "Soft", 12));
            var gain = Ui.Text(Prices.Percent(s["pct"].Number ?? 0) + " daño", "Good", 12.5, true);
            gain.TextAlignment = TextAlignment.Right;
            var row = (FrameworkElement)Ui.Row(Ui.Beside(Icons.Gem(name, 22), left, 6), gain);
            row.Margin = new Thickness(0, 2, 0, 2);
            return row;
        }
    }
}
