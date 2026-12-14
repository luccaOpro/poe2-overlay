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
                    Under(box, Ui.Text("Tu máximo es " + caps[resists[i]].Text + "%. El filtro suma lo que te falta hoy. Ajustalo en Tienda según la pieza que vas a reemplazar.", "Soft", 12));
                    var slots = new WrapPanel();
                    foreach (string slot in new[] { "Ring 1", "Ring 2", "Belt", "Boots", "Helmet", "Gloves", "Body Armour", "Amulet" })
                        slots.Children.Add(Ui.Chip(Names.Slot(slot), false, () =>
                        {
                            OpenTradeSlot(slot);
                            if (!trade.RequireMinimum("pseudo.pseudo_total_" + resists[i] + "_resistance",
                                "+#% total " + resistKeys[i] + " Resistance", gap))
                                Status("Revisá las propiedades excluidas o quitá un filtro antes de agregar otro.");
                            Draw();
                        }));
                    Under(box, slots);
                }
                body.Children.Add(Ui.Card(box, 6));
            }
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
            pair.RemoveAll(h => !app.History.Contains(h));
            var card = new StackPanel();
            var action = Ui.Primary(calculatingPair ? "Calculando…" : "Probar juntas", ComparePair);
            action.IsEnabled = pair.Count >= 2 && !calculatingPair && app.State != null;
            card.Children.Add(Ui.Row(Ui.Title("Equipo combinado  ·  " + pair.Count + "/" + MaxCombinedItems), action));
            Under(card, Ui.Text(pair.Count == 0 ? "Fijá dos o tres piezas para probarlas juntas en PoB." :
                string.Join("  +  ", pair.Select(item => item.Name)), "Soft", 12));
            body.Children.Add(Ui.Card(card));
        }

        async void ComparePair()
        {
            if (calculatingPair || pair.Count < 2 || app.State == null) return;
            int revision = app.StateVersion;
            var args = app.CompareArgs(pair[0].Text);
            args["secondText"] = pair[1].Text;
            if (pair.Count == MaxCombinedItems) args["thirdText"] = pair[2].Text;
            calculatingPair = true;
            Draw();
            try
            {
                var result = await app.Engine.Call("comparePair", args);
                if (revision != app.StateVersion || !IsVisible || tab != "Comparados") return;
                if (result["results"].Count == 0) { Status("No se pueden equipar juntas esas piezas."); return; }
                app.ShowPair(result);
            }
            catch (Exception e) { Status("No se pudo comparar el conjunto. " + e.Message); }
            finally { calculatingPair = false; Redraw(); }
        }
    }
}
