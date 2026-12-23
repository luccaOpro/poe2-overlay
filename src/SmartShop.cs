using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace PobOverlay
{
    partial class TradeView
    {
        readonly SavedTrades saved;
        readonly List<Node> ranking = new List<Node>();
        bool planning, expanded, showAll;
        int generation, evaluated, skipped;
        string planKey, planError;
        string RankingKey() => app.StateVersion + "|" + Json.Write(WeightArgs());

        // Cada pedido deja libre el motor entre piezas. Un cambio de personaje
        // o de pesos invalida el cálculo completo, incluso si está en curso.
        async void Rank()
        {
            if (planning) return;
            int id = ++generation;
            planKey = RankingKey();
            planning = expanded = true;
            ranking.Clear();
            planError = null;
            evaluated = skipped = 0;
            var weights = WeightArgs();
            try
            {
                if (weights.Count == 0) { planError = "Elegí al menos un peso en Mejoras."; return; }
                foreach (var place in mainSlots)
                {
                    if (id != generation || planKey != RankingKey() || app.State == null) return;
                    redraw();
                    try
                    {
                        var args = new Dictionary<string, object> { ["slot"] = place, ["weights"] = weights };
                        var result = await app.Engine.Call("tradePriority", args);
                        if (id != generation || planKey != RankingKey()) return;
                        if (result["margin"].Number.HasValue && result["mods"].Count > 0) ranking.Add(result);
                        else skipped++;
                    }
                    catch (Exception e)
                    {
                        if (id != generation) return;
                        skipped++;
                        Log.Write("prioridad " + place + ": " + e.Message);
                    }
                    evaluated++;
                }
                if (ranking.Count == 0) planError = "PoB no encontró mejoras con estos pesos. Revisá tu selección.";
            }
            finally { if (id == generation) { planning = false; redraw(); } }
        }

        void StopRank()
        {
            generation++;
            planning = false;
            planKey = null;
            ranking.Clear();
        }

        FrameworkElement SmartShop()
        {
            if (planKey != null && planKey != RankingKey()) { StopRank(); expanded = false; }
            var p = new StackPanel();
            var action = Ui.Button(planning ? "Cancelar" : expanded ? "Cerrar" : planKey == null ? "Analizar" : "Ver análisis", () =>
            {
                if (planning) { StopRank(); expanded = false; }
                else if (expanded) expanded = false;
                else if (planKey == null) { Rank(); return; }
                else expanded = true;
                redraw();
            });
            p.Children.Add(Ui.Row(Ui.Text("¿Qué conviene mejorar primero?", "Text", 14, true), action));
            if (planning) p.Children.Add(Ui.Text("Calculando en PoB · " + evaluated + " de " + mainSlots.Length, "Soft", 12));
            if (!expanded) return Ui.Card(p);
            if (!planning && planError != null) p.Children.Add(Ui.Text(planError, "Bad", 12));
            if (ranking.Count > 0)
            {
                p.Children.Add(Ui.Text("Potencial según tus pesos. Se comparan hasta tres propiedades típicas con el mínimo que PoB calcula para cada pieza.", "Soft", 12));
                int n = 0;
                foreach (var result in ranking.OrderByDescending(x => x["margin"].Number).Take(showAll ? mainSlots.Length : 3))
                {
                    var place = result["slot"].Text;
                    var item = app.State["items"].FirstOrDefault(x => x["slot"].Text == place);
                    var info = new StackPanel();
                    var name = item?["name"].Text;
                    if (string.IsNullOrEmpty(name)) name = item?["base"].Text;
                    info.Children.Add(Ui.Text(++n + ".  " + Names.Slot(place) + (string.IsNullOrEmpty(name) ? " · Sin equipar" : " · " + name), n == 1 ? "Good" : "Text", 13, true));
                    var mods = string.Join(" · ", result["mods"].Select(x => x.Text));
                    var reason = Ui.Text(result["mods"].First().Text, "Soft", 12);
                    reason.ToolTip = mods;
                    info.Children.Add(reason);
                    var search = Ui.Search(() => { if (planning) StopRank(); expanded = false; OpenSlot(place); }, "Buscar mejoras para " + Names.Slot(place));
                    p.Children.Add(Ui.Rule(5));
                    p.Children.Add(Ui.Row(info, search));
                }
                if (ranking.Count > 3) p.Children.Add(Ui.Button(showAll ? "Ver las tres primeras" : "Ver todas", () => { showAll = !showAll; redraw(); }, true));
            }
            if (!planning && skipped > 0) p.Children.Add(Ui.Text("Sin estimación en " + skipped + " lugares.", "Soft", 12));
            if (!planning)
            {
                p.Children.Add(Ui.Rule());

                p.Children.Add(Ui.Button("Volver a calcular", Rank, true));
            }
            return Ui.Card(p);
        }

        public UIElement OfferCost(Compared item, Action changed)
        {
            var row = new WrapPanel { Margin = new Thickness(0, 4, 0, 0) };
            row.Children.Add(Ui.Text("Precio   ", "Soft", 12));
            var input = Ui.Box(item.Price, 70);
            input.ToolTip = Lang.T("Precio de la oferta para el análisis de Tienda");
            input.TextChanged += (s, e) => { item.Price = input.Text; changed(); };
            row.Children.Add(input);
            var menu = new ContextMenu();
            var money = Ui.Button(item.Currency + " ▾", () => menu.IsOpen = true, true);
            money.ToolTip = Lang.T("Elegir moneda");
            menu.PlacementTarget = money;
            foreach (var id in currencyIds.Skip(1))
            {
                var entry = new MenuItem { Header = id };
                entry.Click += (s, e) => { item.Currency = id; money.Content = id + " ▾"; changed(); };
                menu.Items.Add(entry);
            }
            row.Children.Add(money);
            return row;
        }

        bool offersOpen, efficient, protect, allOffers;
        public bool Protect => protect;

        public Action OfferPanel(StackPanel parent, bool inHistory = false)
        {
            var box = new StackPanel();
            parent.Children.Add(box);
            void Update()
            {
                box.Children.Clear();
                if (inHistory) box.Children.Add(Ui.Button("Asistente de compras  " + (offersOpen ? "−" : "+"),
                    () => { offersOpen = !offersOpen; Update(); }, true));
                if (inHistory && !offersOpen) return;
                var c = app.Settings;
                box.Children.Add(Ui.Text("Ofertas de esta sesión · anotá los precios en Comparados.", "Soft", 12));
                var tools = new WrapPanel();
                tools.Children.Add(Field("Tope de Market", c.TradePriceMax, v => c.TradePriceMax = v));
                var apply = Ui.Button("Aplicar", () => { c.Save(); redraw(); });
                apply.VerticalAlignment = VerticalAlignment.Bottom;
                apply.Margin = new Thickness(0, 0, 0, 4);
                tools.Children.Add(apply);
                box.Children.Add(tools);
                box.Children.Add(Chips(currencyIds, currencyNames, () => c.TradeCurrency, v => { c.TradeCurrency = v; c.Save(); }));
                var modes = new WrapPanel();
                modes.Children.Add(Ui.Chip("Mayor mejora", !efficient, () => { efficient = false; Update(); }));
                modes.Children.Add(Ui.Chip("Puntos por moneda", efficient, () => { efficient = true; Update(); }));
                modes.Children.Add(Ui.Chip("No bajar resistencias", protect, () => { protect = !protect; redraw(); }));
                box.Children.Add(modes);
                if (app.State == null) { box.Children.Add(Ui.Text("Esperando al personaje…", "Soft")); return; }
                var history = app.History.Where(h => h.League == app.League).ToList();
                if (history.Count == 0) { box.Children.Add(Ui.Text("Copiá un objeto con Ctrl+C para empezar.", "Soft")); return; }
                bool capped = !string.IsNullOrWhiteSpace(c.TradePriceMax);
                if (capped && Shopping.Amount(c.TradePriceMax) == null)
                { box.Children.Add(Ui.Text("Usá un tope positivo o dejalo vacío.", "Bad")); return; }
                if ((capped || efficient) && c.TradeCurrency == "")
                { box.Children.Add(Ui.Text("Elegí una moneda para comparar precios.", "Soft")); return; }
                var key = app.ComparisonKey;
                var picks = Shopping.Rank(history, key, c.TradeCurrency, c.TradePriceMax, efficient, protect, out var skipped);
                int n = 0;
                foreach (var pick in picks.Take(allOffers ? picks.Count : 3))
                {
                    var h = pick.Item;
                    var x = pick.Position;
                    box.Children.Add(Ui.Rule());
                    box.Children.Add(Ui.Text(++n + ".  " + h.Name + " · " + h.Price + " " + h.Currency, n == 1 ? "Good" : "Text", 13, true));
                    box.Children.Add(Ui.Text(Names.Slot(x.Slot) + $" · +{x.Score:G3} pts" +
                        (efficient ? $" · {pick.Value:G3} pts/{h.Currency}" : ""), "Text", 13, true));
                    box.Children.Add(Ui.Text("Daño " + Prices.Percent(x.Dps) + " · Vida efectiva " + Prices.Percent(x.Ehp), "Soft", 12));
                    if (!x.Safe) box.Children.Add(Ui.Text(x.Warning, "Bad", 12));
                }
                if (picks.Count == 0) box.Children.Add(Ui.Text("Ninguna oferta cumple los criterios.", "Soft"));
                if (picks.Count > 3) box.Children.Add(Ui.Button(allOffers ? "Ver las tres primeras" : "Ver todas (" + picks.Count + ")", () => { allOffers = !allOffers; Update(); }, true));
                if (!inHistory && history.Any(h => h.WeightKey != key))
                    box.Children.Add(Ui.Button("Revisar pendientes en Comparados", () => go("Comparados"), true));
                if (skipped.Count > 0) box.Children.Add(Ui.Text("Fuera de la selección · " +
                    string.Join(" · ", skipped.Select(x => x.Value + " " + x.Key)), "Soft", 12));
            }
            Update();
            return Update;
        }
    }
}
