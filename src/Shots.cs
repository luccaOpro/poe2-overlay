using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace PobOverlay
{
    /// <summary>Desarrollo: "--shots carpeta item.txt" guarda una imagen de cada vista, fuera de pantalla.</summary>
    static class Shots
    {
        // Cetro mágico como lo copia el juego; coincide con el de la captura de PoB.
        const string Sceptre = "Item Class: Sceptres\nRarity: Magic\nCoercive Stoic Sceptre\n--------\nQuality: +20% (augmented)\nSpirit: 100\n--------\nRequires: Level 6, 12 Int\n--------\nGrants Skill: Level 7 Discipline\n--------\nAllies in your Presence deal 30% increased Damage\n";

        public static async Task Run(App app, PanelWindow panel, CompareWindow compare, DockWindow dock, string folder, string itemFile)
        {
            Directory.CreateDirectory(folder);
            var text = File.ReadAllText(itemFile);
            app.Settings.Source = "";
            await app.LoadBuild();
            var r = await app.Engine.Call("compare", app.CompareArgs(text));
            app.Remember(text, r);
            // La captura de PoB tiene solo Wild Protector como habilidad principal: se prepara igual y se devuelve todo después.
            var skills = app.State["skills"].ToList();
            var marked = skills.Where(k => k["inFullDps"].True).Select(k => (object)k["index"].Int).ToList();
            var main = app.State["mainSkill"].Int;
            var wild = skills.First(k => k["label"].Text.Contains("Wild Protector"))["index"].Int;
            await app.Engine.Call("setFullDps", new Dictionary<string, object> { ["indexes"] = new List<object>() });
            await app.Engine.Call("setMainSkill", new Dictionary<string, object> { ["index"] = wild });
            var sceptre = await app.Engine.Call("compare", app.CompareArgs(Sceptre));
            await app.Engine.Call("setFullDps", new Dictionary<string, object> { ["indexes"] = marked });
            app.State = await app.Engine.Call("setMainSkill", new Dictionary<string, object> { ["index"] = main });
            var picked = app.State["skills"].Where(k => k["enabled"].True).Take(3).Select(k => (object)k["index"].Int).ToList();
            app.State = await app.Engine.Call("setFullDps", new Dictionary<string, object> { ["indexes"] = picked });
            var filters = await app.Engine.Call("tradeFilters", new Dictionary<string, object> { ["text"] = text, ["slot"] = r["results"].First()["slot"].Text });
            var guides = Directory.Exists(GuideView.Folder) ? Directory.GetFiles(GuideView.Folder, "*level 22*.build") : new string[0];
            var guide = guides.Length == 0 ? null : await app.Engine.Call("guide", new Dictionary<string, object> { ["json"] = File.ReadAllText(guides[0]) });
            // Precios de verdad (poe.ninja), para ver la pestaña y los precios dentro de los consejos.
            await app.Prices.Ensure(Prices.TypesOf("Moneda").Concat(Prices.TypesOf("Runas")).Concat(Prices.TypesOf("Soul Cores")).Concat(Prices.TypesOf("Únicos")).Concat(Prices.TypesOf("Gemas")));
            var gearSlot = (app.State["items"].FirstOrDefault(i => i["slot"].Text == "Weapon 1") ?? app.State["items"].First())["slot"].Text;
            var firstSkill = app.State["skills"].First(k => k["enabled"].True)["index"].Int;
            const string unique = "Item Class: Belts\r\nRarity: Unique\r\nHeadhunter\r\nHeavy Belt\r\n--------\r\nItem Level: 80\r\n--------\r\n+45 to maximum Life\r\n+30 to Strength\r\n";
            var belt = await app.Engine.Call("compare", app.CompareArgs(unique));
            var beltPrice = await app.Prices.Find("Headhunter", "Belts", true);
            var chaos = await app.Prices.Find("Chaos Orb", "Stackable Currency");
            if (guide != null) File.WriteAllLines(Path.Combine(folder, "market.txt"), await GuideView.MarketSearches(app, guide["slots"].ToList(), app.Weights()));
            panel.Left = panel.Top = -10000;
            panel.ShowActivated = false;
            panel.Show();
            dock.Left = dock.Top = -10000;
            dock.SetLevel(app.State["level"].Int);
            dock.Show();
            foreach (var theme in new[] { "dark", "light" })
            {
                Ui.Apply(theme, app.Settings.Opacity);
                foreach (var tab in new[] { "Personaje", "Items", "Habilidades", "Comparados", "Tienda", "Guía", "Precios", "Ajustes" })
                {
                    if (tab == "Items") panel.OpenItem(gearSlot, "runes");
                    if (tab == "Habilidades") panel.OpenSupports(firstSkill);
                    if (tab == "Tienda") panel.Sample(tab, filters);
                    else if (tab == "Guía" && guide != null) panel.Sample(tab, guide);
                    else panel.Select(tab);
                    await Settled(app, panel);
                    if (tab == "Guía" && guide != null)
                    {
                        panel.ScrollPart(0.3); await Settled(app, panel);
                        Save(panel, Path.Combine(folder, theme + "-Guía-piezas.png"));
                        panel.ScrollEnd(); await Settled(app, panel);
                    }
                    Save(panel, Path.Combine(folder, theme + "-" + tab + ".png"));
                    panel.Select("Personaje");
                }
                if (theme == "dark")
                    foreach (var (name, mode, open) in new[] { ("mejoras", "upgrades", "none"), ("especifico", "specific", "none"), ("especifico-buscador", "specific", "item"), ("propiedades-buscador", "specific", "must") })
                    {
                        await panel.SampleTrade("Weapon 1", mode, open);
                        await Settled(app, panel);
                        Save(panel, Path.Combine(folder, "dark-Tienda-" + name + ".png"));
                    }
                if (theme == "dark")
                {
                    panel.OpenItem(gearSlot, "mods");
                    panel.Select("Items");
                    await Settled(app, panel);
                    Save(panel, Path.Combine(folder, "dark-Items-propiedades.png"));
                    panel.OpenItem("");
                    if (guide != null)
                    {
                        var made = await panel.MakeFilter(Path.Combine(folder, "PoB Overlay.filter"));
                        File.WriteAllText(Path.Combine(folder, "filtro-resumen.txt"), made.Bases + " bases, " + made.Uniques + " únicos, " + made.Valuable + " valiosos. Sin reconocer: " + string.Join(", ", made.Skipped) + "\n");
                    }
                }
                panel.Select("Personaje");
                Ui.Apply(theme, 55);
                await Idle(app);
                Save(panel, Path.Combine(folder, theme + "-Personaje-transparente.png"));
                Ui.Apply(theme, app.Settings.Opacity);
                compare.Result(new Native.POINT { X = 200, Y = 200 }, r, false);
                await Idle(app);
                Save(compare, Path.Combine(folder, theme + "-comparar.png"));
                compare.Result(new Native.POINT { X = 200, Y = 200 }, r, false, compact: true);
                await Idle(app);
                Save(compare, Path.Combine(folder, theme + "-resumen.png"));
                var argsPair = app.CompareArgs(text);
                argsPair["secondText"] = unique;
                var pair = await app.Engine.Call("comparePair", argsPair);
                if (pair["results"].Count > 0)
                {
                    compare.Result(new Native.POINT { X = 200, Y = 200 }, pair, false, compact: true);
                    await Idle(app);
                    Save(compare, Path.Combine(folder, theme + "-conjunto.png"));
                }
                compare.Result(new Native.POINT { X = 200, Y = 200 }, sceptre, false);
                await Idle(app);
                Save(compare, Path.Combine(folder, theme + "-comparar-cetro.png"));
                compare.Result(new Native.POINT { X = 200, Y = 200 }, r, false, true);
                await Idle(app);
                Save(compare, Path.Combine(folder, theme + "-comparar-columnas.png"));
                compare.Result(new Native.POINT { X = 200, Y = 200 }, belt, false);
                if (beltPrice != null) compare.SetPrice(beltPrice.Text, false);
                await Idle(app);
                Save(compare, Path.Combine(folder, theme + "-comparar-unico.png"));
                compare.Info(new Native.POINT { X = 200, Y = 200 }, chaos.Name, App.PriceLines(chaos, 7), Icons.Priced(chaos, 40), false);
                await Settled(app, panel);
                Save(compare, Path.Combine(folder, theme + "-precio-moneda.png"));
                dock.SetNext(panel.GuideNext());
                dock.SetSide(false, false);
                await Settled(app, panel);
                Save(dock, Path.Combine(folder, theme + "-solapa.png"));
                dock.SetSide(true, true);
                await Idle(app);
                Save(dock, Path.Combine(folder, theme + "-solapa-izquierda.png"));
            }
            await Task.Delay(1000);
            using (var me = Process.GetCurrentProcess())
            {
                var before = me.TotalProcessorTime;
                await Task.Delay(5000);
                me.Refresh();
                File.WriteAllText(Path.Combine(folder, "consumo.txt"), $"ventana: {me.PrivateMemorySize64 >> 20} MB privada, {me.WorkingSet64 >> 20} MB en uso, CPU en 5 s: {(me.TotalProcessorTime - before).TotalMilliseconds} ms\n");
            }
            foreach (var p in Process.GetProcessesByName("PobOverlay"))
                using (p) File.AppendAllText(Path.Combine(folder, "consumo.txt"), $"proceso {p.Id}: {p.PrivateMemorySize64 >> 20} MB privada\n");
        }

        /// <summary>Espera a que se dibuje todo, incluidos los iconos que se están bajando.</summary>
        static async Task Settled(App app, PanelWindow panel = null)
        {
            await Idle(app);
            for (int i = 0; i < 150 && (Icons.Busy || (panel != null && panel.Calculating) || app.Prices.Loading(Prices.Kinds.Select(k => k.Type))); i++) await Task.Delay(200);
            await Task.Delay(300);
            await Idle(app);
        }

        static Task Idle(App app) => app.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ContextIdle).Task;

        /// <summary>Fondo de prueba: arriba claro y ruidoso, abajo oscuro y ruidoso, como una escena del juego.</summary>
        static void Backdrop(DrawingContext d, double w, double h)
        {
            var rnd = new Random(7);
            d.DrawRectangle(new SolidColorBrush(Color.FromRgb(236, 228, 200)), null, new Rect(0, 0, w, h / 2));
            d.DrawRectangle(new SolidColorBrush(Color.FromRgb(14, 18, 22)), null, new Rect(0, h / 2, w, h / 2));
            Color[] bright = { Colors.White, Color.FromRgb(255, 245, 150), Color.FromRgb(150, 230, 255), Color.FromRgb(255, 190, 120), Color.FromRgb(190, 120, 70), Color.FromRgb(90, 90, 90) };
            Color[] dark = { Color.FromRgb(200, 40, 40), Color.FromRgb(40, 160, 70), Color.FromRgb(60, 90, 220), Color.FromRgb(240, 240, 240), Color.FromRgb(120, 60, 160), Color.FromRgb(40, 40, 46) };
            for (int i = 0; i < 260; i++)
            {
                bool top = i % 2 == 0;
                var c = (top ? bright : dark)[rnd.Next(6)];
                double x = rnd.NextDouble() * w, y = (top ? 0 : h / 2) + rnd.NextDouble() * h / 2;
                if (i % 3 == 0) d.DrawLine(new Pen(new SolidColorBrush(c), 1 + rnd.Next(2)), new Point(x, y), new Point(x + rnd.Next(-60, 60), y + rnd.Next(-30, 30)));
                else d.DrawRectangle(new SolidColorBrush(c), null, new Rect(x, y, 4 + rnd.Next(40), 3 + rnd.Next(14)));
            }
        }

        static void Save(Window w, string file)
        {
            var e = (FrameworkElement)w.Content;
            e.UpdateLayout();
            const double scale = 1.5;
            var v = new DrawingVisual();
            using (var d = v.RenderOpen())
            {
                Backdrop(d, e.ActualWidth, e.ActualHeight);
                d.DrawRectangle(new VisualBrush(e), null, new Rect(0, 0, e.ActualWidth, e.ActualHeight));
            }
            var b = new RenderTargetBitmap((int)(e.ActualWidth * scale), (int)(e.ActualHeight * scale), 96 * scale, 96 * scale, PixelFormats.Pbgra32);
            b.Render(v);
            var png = new PngBitmapEncoder();
            png.Frames.Add(BitmapFrame.Create(b));
            using (var f = File.Create(file)) png.Save(f);
        }
    }
}
