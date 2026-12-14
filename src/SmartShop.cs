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
        bool planning, expanded, showAll, offersOpen;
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
            if (!expanded)
            {
                if (app.History.Any(h => !string.IsNullOrWhiteSpace(h.Price)))
                {
                    p.Children.Add(Ui.Button("Mis ofertas  " + (offersOpen ? "−" : "+"), () => { offersOpen = !offersOpen; redraw(); }, true));
                    if (offersOpen) Offers(p);
                }
                return Ui.Card(p);
            }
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
                Offers(p);
                p.Children.Add(Ui.Button("Volver a calcular", Rank, true));
            }
            return Ui.Card(p);
        }

        public UIElement OfferCost(Compared item)
        {
            var row = new WrapPanel { Margin = new Thickness(0, 4, 0, 0) };
            row.Children.Add(Ui.Text("Precio   ", "Soft", 12));
            var input = Ui.Box(item.Price, 70);
            input.ToolTip = "Precio de la oferta para el análisis de Tienda";
            input.TextChanged += (s, e) => item.Price = input.Text;
            row.Children.Add(input);
            var menu = new ContextMenu();
            var money = Ui.Button(item.Currency + " ▾", () => menu.IsOpen = true, true);
            money.ToolTip = "Elegir moneda";
            menu.PlacementTarget = money;
            foreach (var id in currencyIds.Skip(1))
            {
                var entry = new MenuItem { Header = id };
                entry.Click += (s, e) => { item.Currency = id; money.Content = id + " ▾"; };
                menu.Items.Add(entry);
            }
            row.Children.Add(money);
            return row;
        }

        void Offers(StackPanel p)
        {
            var c = app.Settings;
            p.Children.Add(Ui.Title("Ofertas dentro de tu presupuesto", "Text"));
            var tools = new WrapPanel();
            tools.Children.Add(Field("Tope", c.TradePriceMax, v => c.TradePriceMax = v));
            var apply = Ui.Button("Aplicar", () => { c.Save(); redraw(); });
            apply.VerticalAlignment = VerticalAlignment.Bottom;
            apply.Margin = new Thickness(0, 0, 0, 4);
            tools.Children.Add(apply);
            p.Children.Add(tools);
            p.Children.Add(Chips(currencyIds, currencyNames, () => c.TradeCurrency, v => { c.TradeCurrency = v; c.Save(); }));
            var budget = Num(c.TradePriceMax);
            if (!string.IsNullOrWhiteSpace(c.TradePriceMax) && !(budget > 0 && budget < double.PositiveInfinity))
            { p.Children.Add(Ui.Text("Revisá el tope.", "Bad", 12)); return; }
            var key = Json.Write(WeightArgs());
            var candidates = app.History.Where(h => h.WeightKey == key && h.Score > 0 && Num(h.Price) > 0 && Num(h.Price) < double.PositiveInfinity
                && (!budget.HasValue || Num(h.Price) <= budget) && (c.TradeCurrency == "" || h.Currency == c.TradeCurrency))
                .OrderByDescending(h => h.Score).Take(3).ToList();
            if (budget.HasValue && c.TradeCurrency == "")
            { p.Children.Add(Ui.Text("Elegí la moneda del presupuesto.", "Soft", 12)); return; }
            if (candidates.Count == 0)
                p.Children.Add(Ui.Text("Sin mejoras con precio para estos pesos. Copiá una oferta en el juego y anotá su precio en Comparados.", "Soft", 12));
            foreach (var h in candidates)
            {
                p.Children.Add(Ui.Text(h.Name + " · " + h.Price + " " + h.Currency, "Text", 13, true));
                p.Children.Add(Ui.Text(Names.Slot(h.Slot) + " · Daño " + Prices.Percent(h.Dps) + " · Vida efectiva " + Prices.Percent(h.Ehp), "Soft", 12));
            }
        }
    }
}
