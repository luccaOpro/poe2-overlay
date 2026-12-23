using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace PobOverlay
{
    partial class PanelWindow
    {
        bool Compact => app.Settings.CompactPanel && tab == "Personaje" && !news;
        readonly List<Compared> pair = new List<Compared>();
        bool calculatingPair;
        const int MaxCombinedItems = 3;
        int selectedResistance = -1;

        void DrawPriorities(Node sum)
        {
            var plan = new StackPanel();
            var hasGuide = app.Settings.GuideFile != "";
            var heading = Ui.Title("Progresión", "Text");
            heading.VerticalAlignment = VerticalAlignment.Center;
            plan.Children.Add(Ui.Row(heading, Ui.Button(hasGuide ? "Ver guía" : "Elegir guía", () => Select("Guía"), true)));
            var steps = guide.Priorities().ToArray();
            if (!hasGuide)
                Under(plan, Ui.Text("Cargá una guía para ver las próximas mejoras.", "Soft", 12));
            foreach (string step in steps)
            {
                int split = step.IndexOf("  ·  ", StringComparison.Ordinal);
                if (split < 0) { Under(plan, Ui.Text(step)); continue; }
                var entry = new StackPanel();
                entry.Children.Add(Ui.Text(step.Substring(0, split), "Soft", 12, true));
                entry.Children.Add(Ui.Text(step.Substring(split + 5), "Text", 13));
                Under(plan, entry);
            }
            body.Children.Add(Ui.Card(plan));

            var caps = app.State["resistCaps"];
            double? Gap(int i) => caps[resists[i]].Number - sum[resists[i]].Number;
            var gaps = Enumerable.Range(0, 4).Where(i => Gap(i) > 0)
                .OrderByDescending(i => Gap(i)).ToArray();
            if (gaps.Length > 0)
            {
                var box = new StackPanel();
                box.Children.Add(Ui.Title("Reforzar resistencias", "Text"));
                var options = new WrapPanel();
                foreach (int i in gaps)
                {
                    int gap = (int)Math.Ceiling(Gap(i).Value);
                    options.Children.Add(Ui.Chip(resistNames[i] + " +" + gap + "%", selectedResistance == i,
                        () => { selectedResistance = selectedResistance == i ? -1 : i; Draw(); }));
                }
                Under(box, options);
                if (gaps.Contains(selectedResistance))
                {
                    int i = selectedResistance;
                    int gap = (int)Math.Ceiling(Gap(i).Value);
                    Under(box, Ui.Text("Tu máximo es " + caps[resists[i]].Text + "%. Elegí qué reemplazar. PoB estima el mínimo sin esa pieza. Confirmá el resultado con Ctrl+C.", "Soft", 12));
                    var slots = new WrapPanel();
                    foreach (string slot in new[] { "Ring 1", "Ring 2", "Belt", "Boots", "Helmet", "Gloves", "Body Armour", "Amulet" })
                        slots.Children.Add(Ui.Chip(Names.Slot(slot), false, () => SearchResistance(slot, i, gap)));
                    Under(box, slots);
                }
                body.Children.Add(Ui.Card(box, 6));
            }
        }

        int resistanceRequest;
        async void SearchResistance(string slot, int index, int gap)
        {
            int id = ++resistanceRequest, revision = app.StateVersion;
            Status("Midiendo sin " + Names.Slot(slot) + "…");
            int minimum = gap;
            string note = "Sin simulación · revisá el mínimo manual de " + gap + "%.";
            try
            {
                var result = await app.Engine.Call("withoutSlot", new Dictionary<string, object> { ["slot"] = slot });
                var r = result[resists[index]];
                if (r["minimum"].Number.HasValue)
                {
                    minimum = r["minimum"].Int;
                    note = $"Sin {Names.Slot(slot)} · {resistNames[index]} {r["total"].Text}% de {r["cap"].Text}% · mínimo estimado +{minimum}%";
                }
            }
            catch (Exception e) { Log.Write("Resistencia sin pieza: " + e.Message); }
            if (id != resistanceRequest || revision != app.StateVersion || !IsVisible || tab != "Personaje" || index != selectedResistance) return;
            OpenTradeSlot(slot);
            if (minimum > 0 && !trade.RequireMinimum("pseudo.pseudo_total_" + resists[index] + "_resistance",
                "+#% total " + resistKeys[index] + " Resistance", minimum))
                note = "No se agregó el mínimo. Revisá las exclusiones o quitá un filtro.";
            Status(note);
            Draw();
        }

        TextBlock pairTotal;
        void UpdateTotal()
        {
            if (pairTotal != null) pairTotal.Text = Lang.T(Shopping.Total(pair, app.Settings.TradeCurrency, app.Settings.TradePriceMax));
        }

        void TogglePair(Compared item)
        {
            if (calculatingPair) return;
            if (!pair.Remove(item))
            {
                if (pair.Count == MaxCombinedItems) pair.RemoveAt(0);
                pair.Add(item);
            }
            Draw();
        }

        void DrawPair()
        {
            pair.RemoveAll(h => h.League != app.League || !app.History.Contains(h));
            var card = new StackPanel();
            var action = Ui.Primary(calculatingPair ? "Calculando…" : "Probar juntas", ComparePair);
            action.IsEnabled = pair.Count >= 2 && !calculatingPair && app.State != null;
            card.Children.Add(Ui.Row(Ui.Title("Equipo combinado  ·  " + pair.Count + "/" + MaxCombinedItems), action));
            Under(card, Ui.Text(pair.Count == 0 ? "Fijá dos o tres piezas para probarlas juntas en PoB." :
                string.Join("  +  ", pair.Select(item => item.Name)), "Soft", 12));
            pairTotal = pair.Count >= 2 ? Ui.Text("", "Text", 13, true) : null;
            if (pairTotal != null) { UpdateTotal(); Under(card, pairTotal); }
            body.Children.Add(Ui.Card(card));
        }

        async void ComparePair()
        {
            if (calculatingPair || pair.Count < 2 || app.State == null) return;
            if (app.Weights().Count == 0) { Status("Elegí al menos un peso en Market."); return; }
            var key = app.ComparisonKey;
            var selection = pair.ToArray();
            var args = app.CompareArgs(pair[0].Text);
            args["secondText"] = pair[1].Text;
            if (pair.Count == MaxCombinedItems) args["thirdText"] = pair[2].Text;
            calculatingPair = true;
            Draw();
            try
            {
                var result = await app.Engine.Call("comparePair", args);
                if (key != app.ComparisonKey || !selection.SequenceEqual(pair) || !IsVisible || tab != "Comparados") return;
                if (result["fallback"].True) { Status("Revisá los pesos en Tienda."); return; }
                if (result["results"].Count == 0) { Status("No se pueden equipar juntas esas piezas."); return; }
                app.ShowPair(result);
            }
            catch (Exception e) { Status("No se pudo comparar el conjunto. " + e.Message); }
            finally { calculatingPair = false; Redraw(); }
        }
    }
}
