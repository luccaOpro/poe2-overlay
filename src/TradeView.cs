using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace PobOverlay
{
    /// <summary>Pestaña Tienda: editor de los filtros de una búsqueda en la tienda oficial.</summary>
    partial class TradeView
    {
        class Row { public Node N; public bool On = true; public string Min = "", Max = ""; }
        class Stat { public string Id, Label; public bool Minion; }

        static readonly string[] currencyIds = { "", "divine", "exalted", "chaos", "regal", "annul" };
        static readonly string[] currencyNames = { "Cualquiera", "Divine", "Exalted", "Chaos", "Regal", "Annul" };
        static readonly string[] statusIds = { "securable", "online", "available", "any" };
        static readonly string[] statusNames = { "Compra inmediata", "En línea", "Disponible", "Cualquiera" };
        static readonly string[] rarityIds = { "any", "normal", "magic", "rare", "unique" };
        static readonly string[] rarityNames = { "Cualquiera", "Normal", "Mágico", "Raro", "Único" };

        // Los lugares que siempre se ofrecen para buscar mejoras, más los que el personaje tenga puestos.
        static readonly string[] runeSlots = { "Weapon 1", "Weapon 2", "Helmet", "Body Armour", "Gloves", "Boots" };
        static readonly string[] mainSlots = { "Weapon 1", "Weapon 2", "Helmet", "Body Armour", "Gloves", "Boots", "Amulet", "Ring 1", "Ring 2", "Belt" };

        static readonly string[] anyBase = { "Helmet", "Body Armour", "Gloves", "Boots", "Belt", "Amulet", "Ring 1", "Ring 2", "Ring 3" };

        static readonly (string Name, (string Stat, double Weight)[] Weights)[] presets =
        {
            ("Daño", new[] { ("FullDPS", 1.0) }),
            ("Defensa", new[] { ("TotalEHP", 1.0) }),
            ("Equilibrado", new[] { ("FullDPS", 1.0), ("TotalEHP", 0.5) }),
        };

        readonly App app;
        readonly Action redraw;
        readonly Action<string> go;
        Node data;
        string slot, text, error, mode = "upgrades";
        bool loading, refreshing;
        int seenState;
        // Lo que pide la guía para el lugar (lugar, base y único). Sin guía, la búsqueda sale de un item.
        Dictionary<string, object> guide;
        bool requireGuide;
        List<Row> mods = new List<Row>(), defs = new List<Row>();
        bool anyOf;
        int atLeast = 1;
        readonly TradeChoices choices;
        string mirrored = "any";
        bool runes, searching;
        string rarity = "any", ilvlMin = "", levelMax = "", sockets = "", quality = "", corrupted = "any", league = "";
        // Qué mejorar: la lista de PoB y los pesos del personaje.
        List<Stat> stats;
        string statsError;
        bool loadingStats, picking;
        string pickFilter = "";
        Dictionary<string, double> weights;
        string weightsOwner;

        public TradeView(App app, Action redraw, Action<string> go) { this.app = app; this.redraw = redraw; this.go = go; choices = new TradeChoices(app, redraw); saved = new SavedTrades(app, redraw); }

        /// <summary>Filtros de un item copiado o del que está puesto en el lugar.</summary>
        public async Task Load(string slot, string text, bool refresh = false)
        {
            if (!refresh) { simulation = null; section = "Buscar"; groups.UnionWith(new[] { "type", "ranking" }); }
            this.slot = slot; this.text = text; guide = null;
            error = null; loading = true; seenState = app.StateVersion;
            if (!refresh) { StopRank(); expanded = false; data = null; choices.SetSlot(slot); choices.Chosen = null; }
            refreshing = refresh;
            try
            {
                var a = new Dictionary<string, object> { ["slot"] = slot };
                if (text != null) a["text"] = text;
                var keep = mode;
                Show(await app.Engine.Call("tradeFilters", a));
                mode = refresh ? keep : "similar";
            }
            catch (Exception e) { error = e.Message; Log.Write("filtros: " + e.Message); }
            loading = false; refreshing = false;
            redraw();
        }

        /// <summary>Filtros que arma la guía para un lugar. Con mejoras, la pestaña arranca en esa búsqueda.</summary>
        public async Task LoadGuide(Dictionary<string, object> g, bool upgrades)
        {
            simulation = null; section = "Buscar"; groups.UnionWith(new[] { "type", "ranking" });
            slot = (string)g["slot"]; text = null;
            choices.SetSlot(slot); choices.Chosen = null;
            guide = new Dictionary<string, object> { ["slot"] = g["slot"], ["base"] = g["base"], ["unique"] = g["unique"] };
            error = null; data = null; loading = true;
            try
            {
                Show(await app.Engine.Call("tradeGuide", g));
                mode = upgrades ? "upgrades" : "similar";
            }
            catch (Exception e) { error = e.Message; Log.Write("filtros de la guía: " + e.Message); }
            loading = false;
            redraw();
        }

        /// <summary>Mejoras para un lugar, sin partir de un item.</summary>
        public void OpenSlot(string slot)
        {
            section = "Buscar";
            simulation = null;
            this.slot = slot; text = null; guide = null; data = null; error = null; mode = "upgrades";
            choices.SetSlot(slot); choices.Chosen = null;
            mods = new List<Row>(); defs = new List<Row>();
            ResetFilters();
            redraw();
        }

        void ResetFilters()
        {
            rarity = "any"; corrupted = "any"; league = "";
            ilvlMin = sockets = quality = "";
            mirrored = "any"; runes = false;
            levelMax = app.State != null ? app.State["level"].Int.ToString() : "";
            requireGuide = picking = false;
        }

        /// <summary>Solo para las capturas de desarrollo.</summary>
        public async Task Sample(string mode, string open)
        {
            this.mode = mode; groups.UnionWith(new[] { "type", "ranking" });
            await choices.Sample(open);
            redraw();
        }

        /// <summary>Carga los filtros ya calculados. También lo usan las capturas de desarrollo.</summary>
        public void Show(Node d)
        {
            data = d;
            bool fromGuide = d["guide"].True;
            double preset = app.Settings.TradePreset / 100.0;
            if (fromGuide)
            {
                // Lo obligatorio de la guía va marcado; sin obligatorios, alcanza con que cumpla algunas de las opcionales.
                bool any = d["mods"].Concat(d["defences"]).Any(m => m["required"].True);
                mods = d["mods"].Select(m => new Row { N = m, On = !any || m["required"].True, Min = Exact(m["value"].Number) }).ToList();
                defs = d["defences"].Select(m => new Row { N = m, On = !any || m["required"].True }).ToList();
                anyOf = !any && mods.Count > 1;
                atLeast = Math.Min(2, Math.Max(1, mods.Count));
            }
            else
            {
                // Con todo marcado la búsqueda casi nunca encuentra nada: arrancan solo las propiedades del item.
                mods = d["mods"].Select(m => new Row { N = m, On = m["kind"].Text == "explicit" || m["kind"].Text == "implicit", Min = Prefill(m["value"].Number, preset) }).ToList();
                defs = d["defences"].Select(m => new Row { N = m, On = false, Min = Prefill(m["value"].Number, preset) }).ToList();
                anyOf = false;
                atLeast = Math.Max(1, mods.Count(m => m.On) - 1);
            }
            bool unique = d["item"]["rarity"].Text == "UNIQUE";
            ResetFilters();
            if (!refreshing) choices.Chosen = Preset(d, unique);
            rarity = unique ? "unique" : "any";
            slot = slot ?? "";
        }

        /// <summary>Lo que ya viene elegido: lo que pide la guía, o el único del que se parte.</summary>
        TradeChoices.Pick Preset(Node d, bool unique)
        {
            var baseName = d["item"]["base"].Text;
            if (guide != null && guide["unique"] is string u && u != "") return new TradeChoices.Pick { Name = u, BaseType = baseName, Unique = true };
            if (unique) return new TradeChoices.Pick { Name = d["item"]["name"].Text, BaseType = baseName, Unique = true };
            // En armadura y joyas la base de la guía es un ejemplo: se busca cualquiera y queda a un clic elegirla.
            return guide != null && baseName != "" && !anyBase.Contains(slot) ? new TradeChoices.Pick { Name = baseName } : null;
        }

        static string Prefill(double? v, double ratio) => v == null ? "" : Fmt(v.Value >= 10 ? Math.Floor(v.Value * ratio) : Math.Floor(v.Value * ratio * 10) / 10);
        static string Exact(double? v) => v == null ? "" : Fmt(v.Value);
        static string Fmt(double v) => v.ToString("0.##", CultureInfo.InvariantCulture);
        internal static double? Num(string s) => double.TryParse((s ?? "").Trim().Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : (double?)null;

        bool recentOpen;
        string section = "Buscar";
        // Display and query use the same group keys. Disabled groups retain their draft values.
        readonly HashSet<string> groups = new HashSet<string>();

        string[] Slots() => mainSlots.Concat(app.State["items"].Select(i => i["slot"].Text)
            .Where(x => x != "" && !x.StartsWith("Jewel"))).Distinct().ToArray();

        TextBox queryBox;
        public bool IsQuery(TextBox box) => box == queryBox && box.Text != (choices.Chosen?.Name ?? "");
        FrameworkElement ItemSearch()
        {
            var host = new StackPanel();
            var box = queryBox = Ui.Box(choices.Chosen?.Name ?? "", 0, 15);
            box.FontStyle = FontStyles.Italic;
            box.HorizontalAlignment = HorizontalAlignment.Stretch;
            host.Margin = new Thickness(0,0,6,0);
            host.Children.Add(Ui.Search(box, "Buscar objetos", false));
            var results = new StackPanel { Background = new SolidColorBrush(Color.FromRgb(9,9,10)), Margin = new Thickness(3,0,3,0) };
            host.Children.Add(results);
            int version = 0;
            Action first = null;
            box.GotKeyboardFocus += (_, e) => box.SelectAll();
            box.PreviewMouseLeftButtonDown += (_, e) => { if (!box.IsKeyboardFocusWithin && box.Text.Length > 0) { e.Handled = true; box.Focus(); box.SelectAll(); } };
            box.PreviewKeyDown += (_, e) =>
            {
                if (e.Key == Key.Enter) { e.Handled = true; first?.Invoke(); }
                if (e.Key == Key.Escape) { e.Handled = true; box.Text = choices.Chosen?.Name ?? ""; }
            };
            box.TextChanged += async (_, e) =>
            {
                int request = ++version;
                results.Children.Clear(); first = null;
                string term = box.Text.Trim();
                if (term == "") { if (choices.Chosen != null) { choices.Chosen = null; mode = "upgrades"; redraw(); } return; }
                if (term == choices.Chosen?.Name) return;
                await Task.Delay(180);
                if (request != version || box != queryBox || !box.IsLoaded) return;
                var matches = new List<(string key, TradeChoices.Pick item)>();
                bool Has(string value) => value?.IndexOf(term, StringComparison.OrdinalIgnoreCase) >= 0;
                bool failed = false;
                results.Children.Add(Ui.Text("Buscando…", "Soft", 12));
                foreach (var key in Slots().OrderBy(k => k != slot))
                {
                    try
                    {
                        var items = await choices.Catalog(key);
                        matches.AddRange(items.Where(i => Has(i.Name) || Has(i.BaseType)).Select(i => (key, i)));
                    }
                    catch (Exception ex) { failed = true; System.Diagnostics.Debug.WriteLine(ex.Message); }
                    if (request != version || box != queryBox || !box.IsLoaded) return;
                }
                results.Children.Clear();
                foreach (var hit in matches.OrderBy(m => !string.Equals(m.item.Name,term,StringComparison.OrdinalIgnoreCase))
                    .ThenBy(m => !m.item.Name.StartsWith(term,StringComparison.OrdinalIgnoreCase)).GroupBy(m => m.item.Name).Select(g => g.First()).Take(6))
                {
                    void SelectHit()
                    {
                        if (slot != hit.key) OpenSlot(hit.key);
                        mode = "specific"; groups.Add("type"); choices.Choose(hit.item);
                    }
                    if (first == null) first = SelectHit;
                    var option = Ui.Button(hit.item.Name, SelectHit, true);
                    option.Resources["MatchHover"] = new SolidColorBrush(Color.FromRgb(33,34,36));
                    option.Template = Ui.Flat("MatchHover");
                    option.Background = Brushes.Transparent;
                    option.BorderThickness = new Thickness(0);
                    option.Margin = new Thickness(0);
                    option.Padding = new Thickness(10,5,10,5);
                    var name = Ui.Text(hit.item.Name,hit.item.Unique ? "Unique" : "Text",14);
                    name.FontFamily = Ui.Heading;
                    name.TextTrimming = TextTrimming.CharacterEllipsis;
                    name.TextWrapping = TextWrapping.NoWrap;
                    var hint = Ui.Text(Names.Slot(hit.key), "Soft",11);
                    option.Content = Ui.Row(name,hint);
                    option.HorizontalContentAlignment = HorizontalAlignment.Stretch;
                    option.ToolTip = Lang.T(Names.Slot(hit.key));
                    results.Children.Add(option);
                }
                if (first == null) results.Children.Add(Ui.Text(failed ? "No se pudo cargar el catálogo" : "Sin resultados", "Soft", 12));
            };
            return host;
        }

        FrameworkElement SearchLine()
        {
            var modes = new[] { "Buscar", "Mejoras", "Ofertas", "Biblioteca" };
            var selector = Ui.Menu(section == "Buscar" ? "Filtros" : section, new[] { "Filtros", "Mejoras", "Ofertas", "Biblioteca" }, i => { section = modes[i]; redraw(); });
            selector.Width = 129; selector.Height = 34; selector.VerticalAlignment = VerticalAlignment.Top;
            var line = new DockPanel { Margin = new Thickness(0,0,0,5) };
            DockPanel.SetDock(selector, Dock.Right);
            line.Children.Add(selector);
            if (section == "Buscar")
            {
                line.Children.Add(ItemSearch());
            }
            else line.Children.Add(Ui.Title("Tienda"));
            return new Border { Child = line, Padding = new Thickness(6,6,6,1), Margin = new Thickness(-5,0,-5,6) }.Res(Border.BackgroundProperty, "Tray");
        }

        FrameworkElement BudgetLine()
        {
            var settings = app.Settings;
            var amount = Ui.Box(settings.TradePriceMax, 66, 14);
            amount.ToolTip = Lang.T("Presupuesto máximo");
            amount.TextAlignment = TextAlignment.Center;
            amount.TextChanged += (_, e) => settings.TradePriceMax = amount.Text;
            var currency = Ui.Menu(currencyNames[Math.Max(0, Array.IndexOf(currencyIds, settings.TradeCurrency))],
                currencyNames, i => { settings.TradeCurrency = currencyIds[i]; redraw(); });
            currency.Width = 145;
            var line = new DockPanel { Margin = new Thickness(0,0,0,6) }.Res(Panel.BackgroundProperty, "Filter");
            foreach (var child in new FrameworkElement[] { amount, currency })
            {
                DockPanel.SetDock(child, Dock.Right);
                line.Children.Add(child);
            }
            var label = Ui.Title("Presupuesto máximo", "Text");
            label.Margin = new Thickness(6,0,0,0);
            label.VerticalAlignment = VerticalAlignment.Center;
            line.Children.Add(label);
            return line;
        }


        public void Draw(StackPanel body, Border actionRail)
        {
            if (string.IsNullOrEmpty(slot) && data == null && !loading)
            {
                slot = mainSlots.FirstOrDefault(x => app.State["items"].Any(i => i["slot"].Text == x)) ?? mainSlots[0];
                choices.SetSlot(slot);
                ResetFilters();
            }
            if (DrawSimulation(body, actionRail)) return;
            body.Children.Add(SearchLine());
            if (section == "Biblioteca")
            {
                body.Children.Add(saved.Draw());
                DrawRecent(body);
                actionRail.Child = Ui.Row(MarketActions.Clear(app), MarketActions.Exit(app));
                return;
            }
            if (section == "Ofertas")
            {
                var offers = new StackPanel();
                OfferPanel(offers);
                body.Children.Add(Ui.Card(offers));
                return;
            }
            if (section == "Mejoras") { body.Children.Add(SmartShop()); return; }
            // El item puesto en el lugar viene del personaje: si se cargó otro, se piden de nuevo los filtros sin borrar lo que se ve.
            if (!loading && data != null && text == null && guide == null && !string.IsNullOrEmpty(slot) && seenState != app.StateVersion) { var _ = Load(slot, null, true); }
            if (loading && !refreshing) { body.Children.Add(Ui.Text("Armando los filtros…", "Soft")); return; }
            if (error != null)
            {
                body.Children.Add(Ui.Text(error, "Bad"));
                if (!string.IsNullOrEmpty(slot)) { var b = Ui.Button("Ver mejoras para este lugar", () => OpenSlot(slot)); b.HorizontalAlignment = HorizontalAlignment.Left; b.Margin = new Thickness(0, 8, 0, 0); body.Children.Add(b); }
                return;
            }
            if (data != null)
            {
                var item = new StackPanel();
                ItemHeader(item);
                body.Children.Add(item);
            }
            actionRail.Child = Actions();
            var simulate = Ui.Button(Lang.English ? "Test in PoB · up to 10 listings" : "Probar en PoB · hasta 10 anuncios", () => Search(TradeTarget.Simulate));
            simulate.IsEnabled = !searching && app.State != null;
            body.Children.Add(simulate);
            Fold(body, "type", "Tipo de objeto", () =>
            {
                var slots = Slots();
                var slotMenu = Ui.Menu(Names.Slot(slot), slots.Select(Names.Slot).ToArray(), i => OpenSlot(slots[i]));
                slotMenu.Width = 194;
                body.Children.Add(Ui.Row(Ui.Title("Equipo"), slotMenu));
                var method = Ui.Menu(mode == "similar" ? "Parecidos" : mode == "specific" ? "Ítem específico" : "Por pesos",
                    new[] { "Parecidos", "Por pesos", "Ítem específico" }, i =>
                    {
                        if (i == 0 && data == null) { var _ = Load(slot, null); return; }
                        mode = i == 0 ? "similar" : i == 1 ? "upgrades" : "specific";
                        redraw();
                    });
                method.Width = 194;
                var label = Ui.Text("Tipo de búsqueda", "Soft", 13);
                label.VerticalAlignment = VerticalAlignment.Center;
                body.Children.Add(Ui.Row(label, method));


                body.Children.Add(choices.ItemCard(mode == "similar" && data != null ? data["item"]["base"].Text : null));
                if (mode == "similar" && data != null)
                    body.Children.Add(Chips(rarityIds, rarityNames, () => rarity, v => rarity = v));
            });
            Fold(body, "equipment", "Filtros de equipo", () =>
            {
                var c = new StackPanel();

                var limits = new WrapPanel();
                limits.Children.Add(Field("Nivel de item mín.", ilvlMin, v => ilvlMin = v));
                limits.Children.Add(Field("Nivel máx.", levelMax, v => levelMax = v));
                limits.Children.Add(Field("Engarces mín.", sockets, v => sockets = v));
                if (mode == "similar") limits.Children.Add(Field("Calidad mín.", quality, v => quality = v));
                c.Children.Add(limits);
                c.Children.Add(Label("Corrupción"));
                c.Children.Add(Chips(new[] { "any", "no", "yes" }, new[] { "Cualquiera", "No", "Sí" }, () => corrupted, v => corrupted = v));
                c.Children.Add(Label("Espejado"));
                c.Children.Add(Chips(new[] { "any", "no" }, new[] { "Cualquiera", "No" }, () => mirrored, v => mirrored = v));
                body.Children.Add(c);
            });
            Fold(body, "ranking", "Prioridad de mejora", () =>
            {
                if (groups.Contains("type") && mode == "similar" && data != null)
                {
                    if (mods.Count > 0) body.Children.Add(Rows("Propiedades", mods, true));
                    if (defs.Count > 0) body.Children.Add(Rows("Defensas", defs, false));

                }
                else if (!groups.Contains("type") || mode == "upgrades")
                {
                    body.Children.Add(Improve());
                    if (runeSlots.Contains(slot))
                    {
                        var r = new StackPanel();
                        r.Children.Add(Ui.Title("Runas"));
                        r.Children.Add(Chips(new[] { "no", "yes" }, new[] { "No contarlas", "Contarlas" }, () => runes ? "yes" : "no", v => runes = v == "yes"));
                        body.Children.Add(r);
                    }
                    var req = GuideRequired();
                    if (req.Count > 0)
                    {
                        var g = new StackPanel();
                        g.Children.Add(Ui.Check("Exigir lo que pide la guía", requireGuide, v => requireGuide = v));
                        foreach (var m in req) { var t = Words.Rich(m["text"].Text, "Soft", 12); t.Margin = new Thickness(24, 1, 0, 0); g.Children.Add(t); }
                        body.Children.Add(g);
                    }
                }
                else body.Children.Add(Ui.Text("Elegí Por pesos o Parecidos en Tipo de objeto.", "Soft"));
            });
            Fold(body, "price", "Precio y vendedor", () =>
            {
                body.Children.Add(BudgetLine());
                var p = new StackPanel();

                var price = new WrapPanel();
                price.Children.Add(Field("Precio mín.", app.Settings.TradePriceMin, v => app.Settings.TradePriceMin = v));
                p.Children.Add(price);
                var budgets = new WrapPanel { Margin = new Thickness(0, 2, 0, 0) };
                budgets.Children.Add(Label("Tope rápido"));
                foreach (var amount in new[] { "1", "5", "10", "20" })
                {
                    var cap = amount;
                    budgets.Children.Add(Ui.Chip(cap, app.Settings.TradePriceMax == cap, () => { app.Settings.TradePriceMax = cap; app.Settings.Save(); redraw(); }));
                }
                budgets.Children.Add(Ui.Chip("Sin tope", string.IsNullOrEmpty(app.Settings.TradePriceMax), () => { app.Settings.TradePriceMax = ""; app.Settings.Save(); redraw(); }));
                p.Children.Add(budgets);
                p.Children.Add(Label("Vendedor"));
                p.Children.Add(Chips(statusIds, statusNames, () => app.Settings.TradeStatus, v => app.Settings.TradeStatus = v));
                p.Children.Add(Label("Liga (vacío: " + app.League + ")"));
                var lg = Ui.Box(league, 160);
                lg.TextChanged += (s, e) => league = lg.Text;
                lg.HorizontalAlignment = HorizontalAlignment.Left;
                p.Children.Add(lg);
                body.Children.Add(p);
            });
            Fold(body, "required", "Modificadores", () => body.Children.Add(choices.PropsCard("Modificadores", true)));
            Fold(body, "blocked", "Modificadores excluidos", () => body.Children.Add(choices.PropsCard("Prohibido", false)));
        }

        void Fold(StackPanel body, string key, string caption, Action draw)
        {
            bool active = groups.Contains(key);
            var toggle = Ui.Button("", () =>
            {
                if (!groups.Add(key)) groups.Remove(key);
                redraw();
            });
            var mark = Ui.Text(active ? "✓" : "", "Gold", 15, true);
            mark.FontFamily = new FontFamily("Segoe UI Symbol");
            mark.TextAlignment = TextAlignment.Center;
            mark.VerticalAlignment = VerticalAlignment.Center;
            var box = new Border { Width = 22, Height = 22, Child = mark }.Res(Border.BackgroundProperty, active ? "SquareOver" : "Square");
            var label = Ui.Text(caption, "Text", 15);
            label.VerticalAlignment = VerticalAlignment.Center;
            label.FontFamily = Ui.Heading;
            label.FontWeight = FontWeights.Normal;
            toggle.Content = Ui.Row(label, box);
            toggle.HorizontalContentAlignment = HorizontalAlignment.Stretch;
            toggle.Res(Control.BackgroundProperty, "Band");
            toggle.Padding = new Thickness(7, 1, 4, 1);
            toggle.MinHeight = 35;
            toggle.Margin = new Thickness(0,3,0,6);
            System.Windows.Automation.AutomationProperties.SetName(toggle, Lang.T(caption));
            System.Windows.Automation.AutomationProperties.SetItemStatus(toggle, Lang.T(active ? "Activado" : "Desactivado"));
            body.Children.Add(toggle);
            if (active) draw();
        }

        void DrawRecent(StackPanel body)
        {
            if (app.RecentTrades.Count > 0)
            {
                var recent = new StackPanel();
                recent.Children.Add(Ui.Button("Búsquedas recientes  ·  " + app.RecentTrades.Count + (recentOpen ? "  −" : "  +"), () => { recentOpen = !recentOpen; redraw(); }, true));
                if (recentOpen)
                {
                    foreach (var entry in app.RecentTrades)
                    {
                        var entryPanel = new StackPanel();
                        entryPanel.Children.Add(MarketActions.Recent(app, entry.Name, entry.Query, entry.League));
                        entryPanel.Children.Add(saved.Save(entry.Name, entry.Query, entry.League));
                        recent.Children.Add(entryPanel);
                    }
                }
                body.Children.Add(recent);
            }
        }

        void ItemHeader(StackPanel head)
        {
            var item = data["item"];
            var who = new StackPanel();
            who.Children.Add(Ui.Text(item["name"].Text, Ui.Rarity(item["rarity"].Text), 14, true));
            head.Children.Add(Ui.Beside(Icons.Item(item["name"].Text, item["base"].Text, item["rarity"].Text, 36), who));
            var facts = new List<string>();
            if (guide != null) facts.Add("según la guía, " + Names.Slot(slot).ToLowerInvariant());
            if (data["category"]["label"].Text != "") facts.Add(data["category"]["label"].Text);
            if (item["ilvl"].Int > 0) facts.Add("nivel de item " + item["ilvl"].Int);
            if (item["quality"].Int > 0) facts.Add("calidad " + item["quality"].Int + "%");
            if (item["sockets"].Int > 0) facts.Add(item["sockets"].Int + " engarces");
            who.Children.Add(Ui.Text(string.Join(", ", facts), "Soft"));
            var un = data["unsupported"].Select(x => x.Text).ToList();
            if (un.Count > 0)
            {
                head.Children.Add(Ui.Text("La tienda no tiene filtro para:", "Soft"));
                foreach (var u in un) { var t = Words.Rich(u, "Soft"); t.Margin = new Thickness(10, 0, 0, 0); head.Children.Add(t); }
            }
        }

        /// <summary>Sin item: se elige el lugar y se buscan mejoras para el personaje.</summary>
        FrameworkElement Actions() => MarketActions.Row(app, () => Search(TradeTarget.Favorites),
            () => Search(TradeTarget.Browser), !searching && (!groups.Contains("type") || mode != "specific" || choices.Chosen != null), () => Search(TradeTarget.Saved));

        /// <summary>Después de pasar búsquedas, el juego las lee al volver a entrar con el personaje.</summary>
        public static Button Reload(App app) => MarketActions.Exit(app);

        string MarketName()
        {
            var what = !groups.Contains("type") ? "" : choices.Chosen?.Name != null ? choices.Chosen.Name : mode == "upgrades" ? (groups.Contains("ranking") ? "mejoras" : "") : (guide != null ? "guia" : data != null ? data["item"]["name"].Text : "");
            if (choices.Chosen != null && groups.Contains("type") && slot.StartsWith("Weapon "))
                return MarketSaves.NameFor("Buscar " + slot.Substring(7), choices.Chosen.Name);
            return MarketSaves.NameFor(MarketSaves.SearchPrefix.Substring(MarketSaves.Prefix.Length) + Names.Slot(slot), what);
        }

        static TextBlock Label(string s) { var t = Ui.Text(s, "Soft", 12); t.Margin = new Thickness(0, 8, 0, 3); return t; }

        FrameworkElement Chips(string[] ids, string[] names, Func<string> get, Action<string> set)
        {
            var w = new WrapPanel();
            for (int i = 0; i < ids.Length; i++)
            {
                var id = ids[i];
                w.Children.Add(Ui.Chip(names[i], get() == id, () => { set(id); redraw(); }));
            }
            return w;
        }

        static FrameworkElement Field(string label, string value, Action<string> set)
        {
            var p = new StackPanel { Margin = new Thickness(0, 0, 12, 4) };
            p.Children.Add(Ui.Text(label, "Soft", 12));
            var b = Ui.Box(value, 100);
            b.HorizontalAlignment = HorizontalAlignment.Left;
            b.TextChanged += (s, e) => set(b.Text);
            p.Children.Add(b);
            return p;
        }

        // ---------------------------------------------------------------- Qué mejorar

        /// <summary>Pesos del personaje: los guardados, o daño y vida efectiva si nunca los tocó.</summary>
        Dictionary<string, double> Weights()
        {
            if (weights == null || weightsOwner != app.Owner)
            {
                weightsOwner = app.Owner;
                weights = app.Settings.TradeWeights.TryGetValue(app.Owner, out var saved) && saved.Count > 0
                    ? new Dictionary<string, double>(saved)
                    : presets[2].Weights.ToDictionary(w => w.Stat, w => w.Weight);
            }
            return weights;
        }

        /// <summary>Los pesos del personaje como los pide el motor.</summary>
        public List<object> WeightArgs() => Weights().Where(x => x.Value > 0).OrderBy(x => x.Key, StringComparer.Ordinal).Select(x => (object)new Dictionary<string, object> { ["stat"] = x.Key, ["weight"] = x.Value }).ToList();

        /// <summary>Pone una propiedad en "Obligatorio" de la búsqueda de mejoras que se acaba de abrir.</summary>
        public bool RequireMinimum(string id, string text, int min, bool exactMinimum=false) { groups.Add("required"); return choices.RequireMinimum(id, text, min, exactMinimum); }

        public void Require(string id, string text, string kind) { groups.Add("required"); choices.Require(id, text, kind); }

        void SaveWeights()
        {
            app.Settings.TradeWeights[app.Owner] = new Dictionary<string, double>(Weights());
            app.Settings.Save();
        }

        async void LoadStats()
        {
            loadingStats = true;
            try { stats = (await app.Engine.Call("tradeStats"))["stats"].Select(s => new Stat { Id = s["stat"].Text, Label = s["label"].Text, Minion = s["minion"].True }).ToList(); }
            catch (Exception e) { statsError = e.Message; Log.Write("estadísticas: " + e.Message); }
            loadingStats = false;
            redraw();
        }

        UIElement Improve()
        {
            var p = new StackPanel();
            p.Margin = new Thickness(0, 8, 0, 8);

            if (stats == null)
            {
                if (statsError != null) p.Children.Add(Ui.Text(statsError, "Bad"));
                else { if (!loadingStats) LoadStats(); p.Children.Add(Ui.Text("Cargando…", "Soft")); }
                return p;
            }
            var w = Weights();
            var chips = new WrapPanel();
            foreach (var pre in presets)
            {
                var want = pre.Weights.ToDictionary(x => x.Stat, x => x.Weight);
                bool same = want.Count == w.Count(x => x.Value > 0) && want.All(x => w.TryGetValue(x.Key, out var v) && Math.Abs(v - x.Value) < 0.001);
                chips.Children.Add(Ui.Chip(pre.Name, same, () => { weights = want; SaveWeights(); redraw(); }));
            }
            p.Children.Add(chips);

            Skills(p);

            p.Children.Add(Label("Peso por estadística"));
            foreach (var s in stats.Where(s => w.ContainsKey(s.Id))) p.Children.Add(WeightRow(s, w));
            if (!w.Any(x => x.Value > 0)) p.Children.Add(Ui.Text("Poné un peso mayor a 0 en alguna estadística.", "Bad", 12));
            var add = Ui.Button(picking ? "Cerrar" : "Agregar otra", () => { picking = !picking; redraw(); }, true);
            add.HorizontalAlignment = HorizontalAlignment.Left;
            add.Margin = new Thickness(0, 4, 0, 0);
            p.Children.Add(add);
            if (picking) p.Children.Add(Picker(w));
            return p;
        }

        /// <summary>Con qué habilidades se mide el daño: se cambia acá o, si son varias, en Habilidades.</summary>
        void Skills(StackPanel p)
        {
            var s = app.State;
            var marked = s["skills"].Count(k => k["inFullDps"].True);
            p.Children.Add(Label("Habilidades para calcular el daño"));
            if (marked > 1)
            {
                var line = new WrapPanel();
                var t = Ui.Text("Suma de " + marked + " habilidades", "Text", 12.5, true);
                t.VerticalAlignment = VerticalAlignment.Center;
                t.Margin = new Thickness(0, 0, 8, 4);
                line.Children.Add(t);
                var link = Ui.Button("Cambiar en Habilidades", () => go("Habilidades"), true);
                link.Margin = new Thickness(0, 0, 0, 4);
                line.Children.Add(link);
                p.Children.Add(line);
            }
            var w = new WrapPanel { Margin = new Thickness(0, 2, 0, 0) };
            foreach (var k in s["skills"].Where(k => k["enabled"].True))
            {
                int index = k["index"].Int;
                string label = k["label"].Text;
                string gem = k["gems"].FirstOrDefault(g => !g["support"].True)?["name"].Text ?? label;
                var pick = Ui.Chip("", marked <= 1 && index == s["mainSkill"].Int, () => app.UseOnly(index));
                pick.Content = Icons.GemLabel(gem, label, 35);
                  pick.Padding = new Thickness(3);
                  ToolTipService.SetInitialShowDelay(pick, 100);
                pick.ToolTip = Lang.T("Usar solo " + label);
                System.Windows.Automation.AutomationProperties.SetName(pick, pick.ToolTip.ToString());
                w.Children.Add(pick);
            }
            p.Children.Add(w);
        }

        UIElement WeightRow(Stat s, Dictionary<string, double> w)
        {
            var g = new Grid { Margin = new Thickness(0, 2, 0, 2) };
            g.ColumnDefinitions.Add(new ColumnDefinition());
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var name = Words.Rich(s.Label, w[s.Id] > 0 ? "Text" : "Soft", 12.5, false);
            name.VerticalAlignment = VerticalAlignment.Center;
            g.Children.Add(name);
            var box = Ui.Box(Fmt(w[s.Id]), 44, 12.5);
            box.Padding = new Thickness(4, 1, 4, 2);
            box.Margin = new Thickness(8, 0, 0, 0);
            box.HorizontalContentAlignment = HorizontalAlignment.Center;
            void Commit()
            {
                var v = Num(box.Text);
                if (v == null || Math.Round(v.Value, 2) == w[s.Id]) { box.Text = Fmt(w[s.Id]); return; }
                w[s.Id] = Step(v.Value);
                SaveWeights();
                redraw();
            }
            box.LostKeyboardFocus += (a, b) => Commit();
            box.KeyDown += (a, b) => { if (b.Key == Key.Enter) Commit(); };
            var slider = Slide(w[s.Id], v => { w[s.Id] = v; box.Text = Fmt(v); }, () => { SaveWeights(); redraw(); });
            slider.Margin = new Thickness(8, 0, 0, 0);
            Grid.SetColumn(slider, 1); Grid.SetColumn(box, 2);
            g.Children.Add(slider); g.Children.Add(box);
            var x = Ui.Button("×", () => { w.Remove(s.Id); SaveWeights(); redraw(); }, true);
            x.Padding = new Thickness(7, 1, 7, 2);
            x.ToolTip = Lang.T("Quitar");
            Grid.SetColumn(x, 3);
            g.Children.Add(x);
            return g;
        }

        static double Step(double v) => Math.Round(Math.Round(Math.Max(0, Math.Min(1, v)) / 0.05) * 0.05, 2);

        /// <summary>Barra de 0 a 1 de a 0,05. Se mueve con el mouse; no hace falta el foco del teclado.</summary>
        static FrameworkElement Slide(double value, Action<double> live, Action done)
        {
            const double thumb = 11;
            var g = new Grid { Height = 22, Width = 150, Background = Brushes.Transparent, Cursor = Cursors.Hand };
            var track = new Border { Height = 3, CornerRadius = new CornerRadius(1), VerticalAlignment = VerticalAlignment.Center }.Res(Border.BackgroundProperty, "Line");
            var fill = new Border { Height = 3, CornerRadius = new CornerRadius(1), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center }.Res(Border.BackgroundProperty, "Edge");
            var knob = new Border { Width = thumb, Height = thumb, CornerRadius = new CornerRadius(thumb / 2), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center, BorderThickness = new Thickness(1) }
                .Res(Border.BackgroundProperty, "Gold").Res(Border.BorderBrushProperty, "Edge");
            g.Children.Add(track); g.Children.Add(fill); g.Children.Add(knob);
            void Put(double v)
            {
                double room = g.Width - thumb;
                fill.Width = thumb / 2 + v * room;
                knob.Margin = new Thickness(v * room, 0, 0, 0);
            }
            void From(double x) { var v = Step((x - thumb / 2) / (g.Width - thumb)); Put(v); live(v); }
            Put(value);
            g.MouseLeftButtonDown += (s, e) => { g.CaptureMouse(); From(e.GetPosition(g).X); };
            g.MouseMove += (s, e) => { if (g.IsMouseCaptured) From(e.GetPosition(g).X); };
            g.MouseLeftButtonUp += (s, e) => { if (g.IsMouseCaptured) { g.ReleaseMouseCapture(); done(); } };
            return g;
        }

        /// <summary>La lista completa de PoB, con filtro. Escribir no vuelve a armar la pantalla, solo la lista.</summary>
        UIElement Picker(Dictionary<string, double> w)
        {
            var p = new StackPanel { Margin = new Thickness(0, 6, 0, 0) };
            var filter = Ui.Box(pickFilter, 220);
            filter.HorizontalAlignment = HorizontalAlignment.Left;
            p.Children.Add(Ui.Search(filter));
            var list = new StackPanel();
            void Fill()
            {
                list.Children.Clear();
                var q = pickFilter.Trim();
                foreach (var group in new[] { false, true })
                {
                    var found = stats.Where(s => s.Minion == group && !w.ContainsKey(s.Id) && (q == "" || s.Label.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0)).ToList();
                    if (found.Count == 0) continue;
                    var title = Ui.Title(group ? "Esbirro" : "Personaje");
                    title.Margin = new Thickness(0, 8, 0, 3);
                    list.Children.Add(title);
                    var wrap = new WrapPanel();
                    foreach (var s in found)
                    {
                        var id = s.Id;
                        var chip = Ui.Chip("", false, () => { w[id] = 0.5; SaveWeights(); redraw(); });
                        chip.Content = Words.Rich(s.Label, "Soft", 12.5, false);
                        wrap.Children.Add(chip);
                    }
                    list.Children.Add(wrap);
                }
                if (list.Children.Count == 0) list.Children.Add(Ui.Text("No hay ninguna con ese nombre.", "Soft", 12));
            }
            filter.TextChanged += (s, e) => { pickFilter = filter.Text; Fill(); };
            Fill();
            p.Children.Add(list);
            return p;
        }

        /// <summary>Lo que la guía exige para este lugar, para sumarlo a la búsqueda de mejoras.</summary>
        List<Node> GuideRequired() => guide == null || data == null ? new List<Node>() : data["mods"].Where(m => m["required"].True && !m["invert"].True && m["ids"].Count > 0).ToList();

        // ---------------------------------------------------------------- Propiedades

        UIElement Rows(string title, List<Row> rows, bool isMods)
        {
            var p = new StackPanel();
            p.Children.Add(Ui.Title(title));
            if (!data["guide"].True)
            {
                var presetRow = new WrapPanel { Margin = new Thickness(0, 0, 0, 4) };
                var lead = Ui.Text("Mínimo al", "Soft", 12); lead.VerticalAlignment = VerticalAlignment.Center; lead.Margin = new Thickness(0, 0, 6, 4); presetRow.Children.Add(lead);
                foreach (var pct in new[] { 70, 80, 90, 100 })
                {
                    int v = pct;
                    var chip = Ui.Chip(v + "%", app.Settings.TradePreset == v, () => Preset(v));
                    chip.Margin = new Thickness(0, 0, 4, 0);
                    presetRow.Children.Add(chip);
                }
                p.Children.Add(presetRow);
            }
            if (isMods && rows.Count > 1)
            {
                var m = new WrapPanel { Margin = new Thickness(0, 0, 0, 4) };
                m.Children.Add(Ui.Chip("Todos", !anyOf, () => { anyOf = false; redraw(); }));
                m.Children.Add(Ui.Chip("Al menos " + atLeast + " de los elegidos", anyOf, () => { anyOf = true; redraw(); }));
                if (anyOf)
                {
                    m.Children.Add(Ui.Button("−", () => { atLeast = Math.Max(1, atLeast - 1); redraw(); }));
                    m.Children.Add(Ui.Button("+", () => { atLeast = Math.Min(rows.Count, atLeast + 1); redraw(); }));
                }
                p.Children.Add(m);
            }
            var g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition());
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(58) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(58) });
            int r = 0;
            void Add(UIElement e, int col) { Grid.SetRow(e, r); Grid.SetColumn(e, col); g.Children.Add(e); }
            g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var mn = Ui.Text("mín", "Soft", 12); var mx = Ui.Text("máx", "Soft", 12);
            mn.Margin = new Thickness(4, 0, 0, 2); mx.Margin = new Thickness(4, 0, 0, 2);
            Add(mn, 1); Add(mx, 2);
            foreach (var row in rows)
            {
                r++;
                g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                var n = row.N;
                var label = isMods ? n["text"].Text : n["label"].Text + (n["value"].Number != null ? " " + Fmt(n["value"].Number.Value) : "");
                var check = Ui.Check("", row.On, v => row.On = v);
                check.Content = Words.Rich(label);
                check.Margin = new Thickness(0, 3, 6, 3);
                Add(check, 0);
                var min = Ui.Box(row.Min, 52, 12.5); var max = Ui.Box(row.Max, 52, 12.5);
                min.Padding = max.Padding = new Thickness(5, 1, 5, 2);
                min.TextChanged += (s, e) => row.Min = min.Text;
                max.TextChanged += (s, e) => row.Max = max.Text;
                min.Margin = new Thickness(3, 2, 3, 2); max.Margin = new Thickness(3, 2, 0, 2);
                Add(min, 1); Add(max, 2);
            }
            p.Children.Add(g);
            return p;
        }

        void Preset(int pct)
        {
            app.Settings.TradePreset = pct;
            foreach (var row in mods.Concat(defs)) row.Min = Prefill(row.N["value"].Number, pct / 100.0);
            redraw();
        }

        static void Put(Dictionary<string, object> a, string key, string value, bool integer)
        {
            var n = Num(value);
            if (n == null) return;
            a[key] = integer ? (object)(int)n.Value : n.Value;
        }

        async void Search(TradeTarget target)
        {
            var c = app.Settings;
            if (searching) return;
            if (section == "Buscar" && queryBox != null && queryBox.Text.Trim() != (choices.Chosen?.Name ?? ""))
            { app.TradeStatus(Lang.English ? "Select an item from the results." : "Elegí un objeto de los resultados."); queryBox.Focus(); return; }
            bool price = groups.Contains("price"), gear = groups.Contains("equipment"), type = groups.Contains("type");
            bool ranking = groups.Contains("ranking"), required = groups.Contains("required"), blocked = groups.Contains("blocked");
            string mode = type ? this.mode : "upgrades";
            if (choices.InvalidRange(required, blocked)) { app.TradeStatus("Revisá los mínimos y máximos de los modificadores."); return; }
            var min = Num(c.TradePriceMin);
            var max = Num(c.TradePriceMax);
            if (price && ((!string.IsNullOrWhiteSpace(c.TradePriceMin) && !min.HasValue) ||
                (!string.IsNullOrWhiteSpace(c.TradePriceMax) && !max.HasValue) ||
                min < 0 || max < 0 || min > max || double.IsNaN(min ?? 0) || double.IsNaN(max ?? 0) || double.IsInfinity(min ?? 0) || double.IsInfinity(max ?? 0)))
            {
                app.TradeStatus("Revisá el presupuesto. Usá importes positivos y un máximo igual o mayor al mínimo.");
                return;
            }
            c.Save();
            var a = new Dictionary<string, object> { ["slot"] = slot, ["status"] = price ? c.TradeStatus : "securable" };
            if (price)
            {
                Put(a, "priceMin", c.TradePriceMin, false); Put(a, "priceMax", c.TradePriceMax, false);
                if (c.TradeCurrency != "") a["currency"] = c.TradeCurrency;
            }
            if (gear)
            {
                Put(a, "levelMax", levelMax, true); Put(a, "ilvlMin", ilvlMin, true); Put(a, "sockets", sockets, true);
                if (corrupted != "any") a["corrupted"] = corrupted == "yes";
                if (mirrored == "no") a["mirrored"] = false;
            }
            choices.Apply(a, type, required, blocked);
            string cmd;
            if (mode == "upgrades")
            {
                cmd = "tradeUpgrades";
                if (!ranking) a["unweighted"] = true;
                else a["weights"] = Weights().Where(x => x.Value > 0).Select(x => (object)new Dictionary<string, object> { ["stat"] = x.Key, ["weight"] = x.Value }).ToList();
                if (ranking && runes && runeSlots.Contains(slot)) a["runes"] = true;
                if (ranking && requireGuide)
                    a["requiredMods"] = GuideRequired().Select(m =>
                    {
                        var d = new Dictionary<string, object> { ["ids"] = m["ids"].Select(x => (object)x.Text).ToList() };
                        if (m["value"].Number != null) d["min"] = m["value"].Number.Value;
                        return (object)d;
                    }).ToList();
            }
            else if (mode == "specific")
            {
                cmd = "tradeSearch";
                a["category"] = true;
            }
            else
            {
                cmd = "tradeSearch";
                if (text != null) a["text"] = text;
                if (guide != null) a["guide"] = guide;
                a["category"] = true;
                a["base"] = false; // la base y el nombre exactos se eligen en "Item específico"
                if (choices.Chosen?.Unique != true) a["name"] = false;
                a["rarity"] = rarity;
                if (gear) Put(a, "qualityMin", quality, true);
                var chosen = mods.Where(m => ranking && m.On).ToList();
                if (anyOf && chosen.Count > 0) a["count"] = Math.Min(atLeast, chosen.Count);
                a["mods"] = chosen.Select(m =>
                {
                    var d = new Dictionary<string, object> { ["ids"] = m.N["ids"].Select(x => (object)x.Text).ToList(), ["invert"] = m.N["invert"].True, ["isOption"] = m.N["isOption"].True };
                    Put(d, "min", m.Min, false); Put(d, "max", m.Max, false);
                    return d;
                }).ToList();
                a["defences"] = defs.Where(m => ranking && m.On).Select(m =>
                {
                    var d = new Dictionary<string, object> { ["id"] = m.N["id"].Text };
                    Put(d, "min", m.Min, false); Put(d, "max", m.Max, false);
                    return d;
                }).ToList();
            }
            // Lo que pide la guía y las bases elegidas salen ordenados por la suma, como las mejoras.
            if (ranking && cmd == "tradeSearch" && choices.Chosen?.Unique != true && (guide != null || mode == "specific"))
            {
                var weights = WeightArgs();
                a["sum"] = true;
                if (weights.Count > 0) a["weights"] = weights;
            }
            searching = true;
            redraw();
            try { if (target == TradeTarget.Simulate) await Simulate(cmd, a, price ? league.Trim() : "");
                  else await app.RunTrade(cmd, a, price ? league.Trim() : "", MarketName(), target, saved); }
            finally { searching = false; redraw(); }
        }
    }
}
