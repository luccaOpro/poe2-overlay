using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace PobOverlay
{
    /// <summary>De la Tienda: el item exacto (base o único) y las propiedades que tiene que tener o no puede tener.</summary>
    class TradeChoices
    {
        public class Pick { public string Name, BaseType; public bool Unique; }
        class Prop { public string Id, Text, Kind, Min = "", Max = ""; }

        const int MaxProps = 5, MaxRows = 40;

        readonly App app;
        readonly Action redraw;
        string slot = "", filter = "", error, adding;
        bool choosingItem, loading;
        // Se recuerdan por lugar mientras la app está abierta.
        readonly Dictionary<string, List<Prop>> required = new Dictionary<string, List<Prop>>(), blocked = new Dictionary<string, List<Prop>>();
        readonly Dictionary<string, List<Prop>> modLists = new Dictionary<string, List<Prop>>();
        readonly Dictionary<string, Node> baseLists = new Dictionary<string, Node>();

        public Pick Chosen;
        public async System.Threading.Tasks.Task<List<Pick>> Catalog(string key)
        {
            if (!baseLists.TryGetValue(key, out var d))
                baseLists[key] = d = await app.Engine.Call("tradeBases", new Dictionary<string, object> { ["slot"] = key });
            return d["bases"].Select(b => new Pick { Name = b["name"].Text })
                .Concat(d["uniques"].Select(u => new Pick { Name = u["name"].Text, BaseType = u["base"].Text, Unique = true })).ToList();
        }

        public TradeChoices(App app, Action redraw) { this.app = app; this.redraw = redraw; }

        /// <summary>Cambiar de lugar limpia el item elegido; las propiedades quedan guardadas por lugar.</summary>
        public void SetSlot(string s)
        {
            if (s == slot) return;
            slot = s ?? ""; Chosen = null; choosingItem = false; adding = null; filter = ""; error = null;
        }

        public void Choose(Pick p) { Chosen = p; choosingItem = false; redraw(); }

        List<Prop> Of(Dictionary<string, List<Prop>> d)
        {
            if (!d.TryGetValue(slot, out var l)) d[slot] = l = new List<Prop>();
            return l;
        }

        string ModsType => Chosen == null ? "" : Chosen.Unique ? Chosen.BaseType ?? "" : Chosen.Name;

        public bool RequireMinimum(string id, string text, int min, bool exactMinimum=false)
        {
            var list = Of(required);
            var prop = list.FirstOrDefault(x => x.Id == id);
            if (prop == null && list.Count >= MaxProps) return false;
            if (Of(blocked).Any(x => x.Id == id)) return false;
            if (prop == null) list.Add(prop = new Prop { Id = id, Text = text, Kind = "pseudo" });
            prop.Min = (exactMinimum ? min : Math.Max(TradeView.Num(prop.Min) ?? 0, min)).ToString(System.Globalization.CultureInfo.InvariantCulture);
            return true;
        }

        public void Require(string id, string text, string kind)
        {
            var list = Of(required);
            Of(blocked).RemoveAll(x => x.Id == id);
            if (list.Any(x => x.Id == id)) return;
            if (list.Count >= MaxProps) list.RemoveAt(0);
            list.Add(new Prop { Id = id, Text = text, Kind = kind });
        }

        /// <summary>Suma lo elegido a los argumentos de una búsqueda.</summary>
        public void Apply(Dictionary<string, object> a, bool type = true, bool includeRequired = true, bool includeBlocked = true)
        {
            if (type && Chosen != null && Chosen.Unique) a["name"] = Chosen.Name;
            if (type && Chosen != null && ModsType != "") a["type"] = ModsType;
            object Entry(Prop p)
            {
                var d = new Dictionary<string, object> { ["id"] = p.Id };
                var n = TradeView.Num(p.Min);
                if (n != null) d["min"] = n.Value;
                var max = TradeView.Num(p.Max);
                if (max != null) d["max"] = max.Value;
                return d;
            }
            if (includeRequired && Of(required).Count > 0) a["required"] = Of(required).Select(Entry).ToList();
            if (includeBlocked && Of(blocked).Count > 0) a["blocked"] = Of(blocked).Select(Entry).ToList();
        }

        /// <summary>Solo para las capturas de desarrollo: elige un item, agrega propiedades y deja abierto un buscador ("item" o "must").</summary>
        public async System.Threading.Tasks.Task Sample(string open)
        {
            var d = baseLists[slot] = await app.Engine.Call("tradeBases", new Dictionary<string, object> { ["slot"] = slot });
            var u = d["uniques"].FirstOrDefault();
            Chosen = u != null ? new Pick { Name = u["name"].Text, BaseType = u["base"].Text, Unique = true } : new Pick { Name = d["bases"].First()["name"].Text };
            var type = ModsType;
            var a = new Dictionary<string, object> { ["slot"] = slot };
            if (type != "") a["type"] = type;
            var all = modLists[slot + "|" + type] = (await app.Engine.Call("tradeMods", a))["mods"].Select(m => new Prop { Id = m["id"].Text, Text = m["text"].Text, Kind = m["kind"].Text }).ToList();
            Of(required).Clear(); Of(blocked).Clear();
            foreach (var m in all.Where(m => m.Kind == "explicit").Take(2)) Of(required).Add(new Prop { Id = m.Id, Text = m.Text, Kind = m.Kind, Min = "10" });
            foreach (var m in all.Where(m => m.Kind == "implicit" || m.Kind == "pseudo").Take(1)) Of(blocked).Add(new Prop { Id = m.Id, Text = m.Text, Kind = m.Kind });
            choosingItem = open == "item";
            adding = open == "must" ? "required" : null;
            filter = "";
        }

        // ---------------------------------------------------------------- Item específico

        public UIElement ItemCard(string quickBase)
        {
            var p = new StackPanel();
            var left = new DockPanel();
            var title = Ui.Text("Base o único", "Soft", 13);
            title.VerticalAlignment = VerticalAlignment.Center;
            title.Margin = new Thickness(0, 0, 8, 0);
            left.Children.Add(title);
            var value = Ui.Text(Chosen?.Name ?? "Cualquiera", Chosen == null ? "Text" : Chosen.Unique ? "Unique" : "Text", 12.5, Chosen != null);
            var shown = Chosen == null ? value : Ui.Beside(Icons.Item(Chosen.Unique ? Chosen.Name : null, Chosen.Unique ? Chosen.BaseType : Chosen.Name, Chosen.Unique ? "UNIQUE" : "NORMAL", 24), value, 6);
            shown.VerticalAlignment = VerticalAlignment.Center;
            shown.HorizontalAlignment = HorizontalAlignment.Right;
            value.TextTrimming = TextTrimming.CharacterEllipsis;
            left.Children.Add(shown);
            var buttons = new StackPanel { Orientation = Orientation.Horizontal };
            var pick = Ui.Button(choosingItem ? "Cerrar" : Chosen == null ? "Elegir" : "Cambiar", () => { choosingItem = !choosingItem; adding = null; filter = ""; redraw(); });
            pick.Padding = new Thickness(8, 2, 8, 3);
            buttons.Children.Add(pick);
            if (Chosen != null)
            {
                var x = Ui.Button("×", () => { Chosen = null; redraw(); }, true);
                x.Padding = new Thickness(7, 2, 7, 3);
                x.ToolTip = Lang.T("Quitar");
                buttons.Children.Add(x);
            }
            var row = Ui.Row(left, buttons);
            buttons.VerticalAlignment = VerticalAlignment.Center;
            p.Children.Add(row);
            if (Chosen == null && quickBase != null && !choosingItem)
            {
                var chip = Ui.Chip("Misma base: " + quickBase, false, () => Choose(new Pick { Name = quickBase }));
                chip.HorizontalAlignment = HorizontalAlignment.Left;
                chip.Margin = new Thickness(0, 6, 0, 0);
                p.Children.Add(chip);
            }
            if (choosingItem) p.Children.Add(ItemPicker());
            p.Margin = new Thickness(0,5,0,5);
            return p;
        }

        async void LoadBases()
        {
            var s = slot;
            loading = true; error = null;
            try { baseLists[s] = await app.Engine.Call("tradeBases", new Dictionary<string, object> { ["slot"] = s }); }
            catch (Exception e) { error = e.Message; Log.Write("bases: " + e.Message); }
            loading = false;
            redraw();
        }

        UIElement ItemPicker()
        {
            var p = new StackPanel { Margin = new Thickness(0, 6, 0, 0) };
            if (!baseLists.TryGetValue(slot, out var d))
            {
                if (error != null) p.Children.Add(Ui.Text(error, "Bad", 12));
                else { if (!loading) LoadBases(); p.Children.Add(Ui.Text("Cargando…", "Soft", 12)); }
                return p;
            }
            var box = Ui.Box(filter, 220);
            box.HorizontalAlignment = HorizontalAlignment.Left;
            p.Children.Add(Ui.Search(box));
            var list = new StackPanel();
            void Fill()
            {
                list.Children.Clear();
                var q = filter.Trim();
                bool Has(string s) => q == "" || s.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0;
                var bases = d["bases"].Where(b => Has(b["name"].Text) || Has(b["type"].Text)).ToList();
                var uniques = d["uniques"].Where(u => Has(u["name"].Text) || Has(u["base"].Text)).ToList();
                string last = null;
                foreach (var b in bases.Take(25))
                {
                    if (b["type"].Text != last)
                    {
                        last = b["type"].Text;
                        var t = Ui.Title(last);
                        t.Margin = new Thickness(0, 8, 0, 2);
                        list.Children.Add(t);
                    }
                    var name = b["name"].Text;
                    list.Children.Add(Option(Icons.Item(null, name, "NORMAL", 32), name, b["level"].Int > 0 ? "nivel " + b["level"].Int : "", () => Choose(new Pick { Name = name })));
                }
                if (uniques.Count > 0)
                {
                    var t = Ui.Title("Únicos");
                    t.Margin = new Thickness(0, 8, 0, 2);
                    list.Children.Add(t);
                }
                foreach (var u in uniques.Take(MaxRows - Math.Min(25, bases.Count)))
                {
                    string name = u["name"].Text, bt = u["base"].Text;
                    var price = app.Prices.Peek(name, Prices.TypesOf("Únicos"));
                    list.Children.Add(Option(Icons.Item(name, bt, "UNIQUE", 32), name, price == null ? bt : bt + "  " + price.Text, () => Choose(new Pick { Name = name, BaseType = bt, Unique = true })));
                }
                if (bases.Count + uniques.Count == 0) list.Children.Add(Ui.Text("No hay nada con ese nombre.", "Soft", 12));
                else if (bases.Count > 25 || bases.Count + uniques.Count > MaxRows) list.Children.Add(Ui.Text("Seguí escribiendo para ver más.", "Soft", 12));
            }
            box.TextChanged += (s, e) => { filter = box.Text; Fill(); };
            Fill();
            p.Children.Add(list);
            return p;
        }

        static Button Option(FrameworkElement icon, string name, string detail, Action pick)
        {
            var b = Ui.Button("", pick, true);
            b.Content = Ui.Beside(icon, Ui.Row(Ui.Text(name, "Text", 12.5), Ui.Text(detail, "Soft", 12)), 6);
            b.HorizontalContentAlignment = HorizontalAlignment.Stretch;
            b.Padding = new Thickness(4, 2, 4, 2);
            return b;
        }

        // ---------------------------------------------------------------- Obligatorio / Prohibido

        public void ClearProps()
        {
            Of(required).Clear();
            Of(blocked).Clear();
            adding = null;
            filter = "";
        }

        public bool InvalidRange(bool includeRequired = true, bool includeBlocked = true) => Of(required).Where(x => includeRequired).Concat(Of(blocked).Where(x => includeBlocked)).Any(p =>
        {
            var min = TradeView.Num(p.Min);
            var max = TradeView.Num(p.Max);
            return (!string.IsNullOrWhiteSpace(p.Min) && (!min.HasValue || double.IsNaN(min.Value) || double.IsInfinity(min.Value))) ||
                (!string.IsNullOrWhiteSpace(p.Max) && (!max.HasValue || double.IsNaN(max.Value) || double.IsInfinity(max.Value))) || min > max;
        });

        public UIElement PropsCard(string title, bool must)
        {
            var list = Of(must ? required : blocked);
            var key = must ? "required" : "blocked";
            var rivals = Of(must ? blocked : required);
            var p = new StackPanel();
            bool open = adding == key;
            var add = Ui.Button(open ? "Cerrar" : "+   Añadir modificador", () => { adding = open ? null : key; choosingItem = false; filter = ""; redraw(); });
            add.Padding = new Thickness(8, 2, 8, 3);
            add.IsEnabled = list.Count < MaxProps || open;

            foreach (var prop in list) p.Children.Add(PropRow(prop, list));
            add.FontFamily = Ui.Heading;
            add.MinHeight = 28;
            add.Margin = new Thickness(0,3,0,5);
            p.Children.Add(add);
            if (list.Count >= MaxProps) p.Children.Add(Ui.Text("Máximo " + MaxProps + ".", "Soft", 12));
            if (open) p.Children.Add(PropPicker(list, rivals));
            return p;
        }

        static string KindNote(string kind) => kind == "implicit" ? "implícito" : kind == "corrupted" ? "corrupto" : kind == "pseudo" ? "total" : "";

        UIElement PropRow(Prop prop, List<Prop> list)
        {
            var g = new Grid { Margin = new Thickness(0, 2, 0, 2) };
            g.ColumnDefinitions.Add(new ColumnDefinition());
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var text = Label(prop);
            text.Margin = new Thickness(7,0,0,0);
            text.VerticalAlignment = VerticalAlignment.Center;
            g.Children.Add(text);
            var min = Ui.Box(prop.Min, 52, 12.5);
            min.Padding = new Thickness(5, 1, 5, 2);
            min.Margin = new Thickness(8, 0, 0, 0);
            min.ToolTip = Lang.T("Mínimo");
            min.TextChanged += (s, e) => prop.Min = min.Text;
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var lower = Ui.Limit(min, "Mín.");
            Grid.SetColumn(lower, 2);
            g.Children.Add(lower);
            var max = Ui.Box(prop.Max, 52, 12.5);
            max.Margin = new Thickness(3,0,0,0);
            max.ToolTip = Lang.T("Máximo");
            max.TextChanged += (s,e) => prop.Max = max.Text;
            var upper = Ui.Limit(max, "Máx.");
            Grid.SetColumn(upper, 3);
            g.Children.Add(upper);
            g.Res(Grid.BackgroundProperty, "Filter");
            var x = Ui.Button("×", () => { list.Remove(prop); redraw(); }, true);
            x.Padding = new Thickness(7, 1, 7, 2);
            x.ToolTip = Lang.T("Quitar");
            Grid.SetColumn(x, 1);
            g.Children.Add(x);
            return g;
        }

        static TextBlock Label(Prop prop)
        {
            var t = Words.Rich(prop.Text, "Text", 12.5, false);
            var note = KindNote(prop.Kind);
            if (note != "")
            {
                var r = new System.Windows.Documents.Run("  " + note);
                r.SetResourceReference(System.Windows.Documents.TextElement.ForegroundProperty, "Soft");
                t.Inlines.Add(r);
            }
            return t;
        }

        async void LoadMods(string key, string type)
        {
            var s = slot;
            loading = true; error = null;
            try
            {
                var a = new Dictionary<string, object> { ["slot"] = s };
                if (type != "") a["type"] = type;
                modLists[key] = (await app.Engine.Call("tradeMods", a))["mods"].Select(m => new Prop { Id = m["id"].Text, Text = m["text"].Text, Kind = m["kind"].Text }).ToList();
            }
            catch (Exception e) { error = e.Message; Log.Write("propiedades: " + e.Message); }
            loading = false;
            redraw();
        }

        UIElement PropPicker(List<Prop> list, List<Prop> rivals)
        {
            var p = new StackPanel { Margin = new Thickness(0, 6, 0, 0) };
            var type = ModsType;
            var key = slot + "|" + type;
            if (!modLists.TryGetValue(key, out var all))
            {
                if (error != null) p.Children.Add(Ui.Text(error, "Bad", 12));
                else { if (!loading) LoadMods(key, type); p.Children.Add(Ui.Text("Cargando…", "Soft", 12)); }
                return p;
            }
            var box = Ui.Box(filter, 220);
            box.HorizontalAlignment = HorizontalAlignment.Left;
            p.Children.Add(Ui.Search(box));
            var rows = new StackPanel();
            void Fill()
            {
                rows.Children.Clear();
                var q = filter.Trim();
                var found = all.Where(m => !list.Concat(rivals).Any(x => x.Id == m.Id) && (q == "" || m.Text.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0))
                    .OrderBy(m => q != "" && m.Text.StartsWith(q, StringComparison.OrdinalIgnoreCase) ? 0 : 1).ToList();
                foreach (var m in found.Take(MaxRows))
                {
                    var b = Ui.Button("", () => { list.Add(new Prop { Id = m.Id, Text = m.Text, Kind = m.Kind }); adding = null; redraw(); }, true);
                    b.Content = Label(m);
                    b.HorizontalContentAlignment = HorizontalAlignment.Left;
                    b.Padding = new Thickness(4, 2, 4, 2);
                    rows.Children.Add(b);
                }
                if (found.Count == 0) rows.Children.Add(Ui.Text("No hay ninguna con ese nombre.", "Soft", 12));
                else if (found.Count > MaxRows) rows.Children.Add(Ui.Text("Seguí escribiendo para ver más.", "Soft", 12));
            }
            box.TextChanged += (s, e) => { filter = box.Text; Fill(); };
            Fill();
            p.Children.Add(rows);
            return p;
        }
    }
}
