using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

namespace PobOverlay
{
    /// <summary>Tarjeta de la pestaña Guía: arma un filtro de loot nuevo con lo que pide la guía, sobre el filtro base que elijas.</summary>
    class LootView
    {
        class BaseFile { public string Path, Name; public DateTime When; }

        readonly App app;
        readonly Action redraw;
        readonly Func<Node> guide;
        string message = "";
        bool busy;

        public LootView(App app, Action redraw, Func<Node> guide) { this.app = app; this.redraw = redraw; this.guide = guide; }

        public static string GameFolder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "My Games", "Path of Exile 2");
        public static string OutFile => Path.Combine(GameFolder, LootFilter.FileName);

        /// <summary>Filtros que se pueden usar de base: los online (sin extensión) y los .filter de la carpeta, menos el nuestro. El más nuevo primero.</summary>
        static List<BaseFile> Bases()
        {
            var list = new List<BaseFile>();
            try
            {
                var online = Path.Combine(GameFolder, "OnlineFilters");
                if (Directory.Exists(online))
                    foreach (var f in new DirectoryInfo(online).GetFiles().Where(f => f.Extension == "" && f.Length < 8 << 20))
                    {
                        string head;
                        using (var r = new StreamReader(f.FullName)) { var buf = new char[2048]; head = new string(buf, 0, r.Read(buf, 0, buf.Length)); }
                        var name = LootFilter.NameOf(head);
                        list.Add(new BaseFile { Path = f.FullName, Name = name != "" ? name : f.Name, When = f.LastWriteTime });
                    }
                if (Directory.Exists(GameFolder))
                    foreach (var f in new DirectoryInfo(GameFolder).GetFiles("*.filter").Where(f => !f.Name.Equals(LootFilter.FileName, StringComparison.OrdinalIgnoreCase) && f.Length < 8 << 20))
                        list.Add(new BaseFile { Path = f.FullName, Name = System.IO.Path.GetFileNameWithoutExtension(f.Name), When = f.LastWriteTime });
            }
            catch (IOException e) { Log.Write("filtros: " + e.Message); }
            return list.OrderByDescending(f => f.When).ToList();
        }

        /// <summary>La base elegida: "none" ninguna, vacío o una que ya no está, la más nueva.</summary>
        BaseFile Chosen(List<BaseFile> all)
        {
            var c = app.Settings.FilterBase;
            if (c == "none") return null;
            return all.FirstOrDefault(f => f.Path == c) ?? all.FirstOrDefault();
        }

        FilterRules Rules(bool withPrices)
        {
            var s = app.Settings;
            var r = new FilterRules { Bases = s.FilterBases, Uniques = s.FilterUniques, Valuable = s.FilterValuable, MinEx = s.FilterMin };
            var slots = guide()?["slots"];
            if (slots != null)
                foreach (var x in slots)
                {
                    if (x["unique"].Text != "") r.GuideUniques.Add((x["unique"].Text, x["base"].Text));
                    else if (x["base"].Text != "") r.GuideBases.Add(x["base"].Text);
                }
            if (withPrices) r.Priced = app.Prices.All(Prices.Valuable).Select(p => (p.Name, p.Ex)).ToList();
            return r;
        }

        /// <summary>Arma el filtro y lo escribe en un solo archivo nuevo. El destino se puede cambiar para las pruebas.</summary>
        public async Task<FilterResult> Create(string outFile, string basePath = null)
        {
            var all = Bases();
            var b = basePath != null ? all.FirstOrDefault(f => f.Path == basePath) : Chosen(all);
            var text = b == null ? null : File.ReadAllText(b.Path);
            var rules = Rules(false);
            if (rules.Valuable && text != null)
            {
                await app.Prices.Ensure(Prices.Valuable);
                rules.Priced = app.Prices.All(Prices.Valuable).Select(p => (p.Name, p.Ex)).ToList();
            }
            var res = LootFilter.Build(DateTime.Now, b?.Name ?? "", text, rules, Icons.KnownBase);
            LootFilter.Save(outFile, res.Text);
            return res;
        }

        async void Click()
        {
            busy = true; message = "Creando…";
            redraw();
            try
            {
                if (!Directory.Exists(GameFolder)) throw new IOException("No encontramos la carpeta de Path of Exile 2 en Documentos.");
                var r = await Create(OutFile);
                message = "Listo: " + r.Bases + " bases, " + r.Uniques + " únicos, " + r.Valuable + " valiosos." + (r.Skipped.Count > 0 ? " Sin " + r.Skipped.Count + " que el juego no reconoce." : "");
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { message = e.Message; Log.Write("filtro: " + e.Message); }
            busy = false;
            redraw();
        }

        public UIElement Card()
        {
            var s = app.Settings;
            var p = new StackPanel();
            p.Children.Add(Ui.Title("Filtro de loot"));
            var all = Bases();
            var chosen = Chosen(all);
            p.Children.Add(Ui.Text("Filtro base", "Soft", 12));
            var chips = new WrapPanel();
            foreach (var f in all) { var path = f.Path; chips.Children.Add(Ui.Chip(f.Name, chosen == f, () => { s.FilterBase = path; s.Save(); redraw(); })); }
            chips.Children.Add(Ui.Chip("Ninguno", chosen == null, () => { s.FilterBase = "none"; s.Save(); redraw(); }));
            p.Children.Add(chips);

            var rules = Rules(false);
            void Check(string label, bool on, bool enabled, Action<bool> set)
            {
                var c = Ui.Check(label, on, v => { set(v); s.Save(); redraw(); });
                c.IsEnabled = enabled;
                c.Margin = new Thickness(0, 3, 0, 3);
                p.Children.Add(c);
            }
            Check("Bases que pide la guía (" + rules.GuideBases.Count + ")", s.FilterBases, true, v => s.FilterBases = v);
            Check("Únicos que pide la guía (" + rules.GuideUniques.Count + ")", s.FilterUniques, true, v => s.FilterUniques = v);
            bool canPrice = chosen != null && s.Prices;
            Check("Moneda y runas valiosas" + (canPrice ? "" : chosen == null ? " (hace falta un filtro base)" : " (precios apagados)"), s.FilterValuable && canPrice, canPrice, v => s.FilterValuable = v);
            if (canPrice && s.FilterValuable)
            {
                var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(24, 0, 0, 4) };
                var lead = Ui.Text("Desde", "Soft", 12); lead.VerticalAlignment = VerticalAlignment.Center; lead.Margin = new Thickness(0, 0, 6, 0);
                row.Children.Add(lead);
                var box = Ui.Box(s.FilterMin.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture), 56, 12.5);
                void Commit() { var v = TradeView.Num(box.Text); if (v != null && v > 0 && v != s.FilterMin) { s.FilterMin = v.Value; s.Save(); } }
                box.LostKeyboardFocus += (a, b) => Commit();
                box.KeyDown += (a, b) => { if (b.Key == System.Windows.Input.Key.Enter) Commit(); };
                row.Children.Add(box);
                var unit = Ui.Text("ex", "Soft", 12); unit.VerticalAlignment = VerticalAlignment.Center; unit.Margin = new Thickness(6, 0, 0, 0);
                row.Children.Add(unit);
                p.Children.Add(row);
            }

            var info = File.Exists(OutFile) ? LootFilter.ReadInfo(OutFile) : ("", "");
            var go = Ui.Primary(info.Item1 != "" ? "Volver a crear" : "Crear filtro", Click);
            go.IsEnabled = !busy;
            go.HorizontalAlignment = HorizontalAlignment.Left;
            go.Margin = new Thickness(0, 6, 0, 4);
            p.Children.Add(go);
            if (message != "") p.Children.Add(Ui.Text(message, "Text", 12));
            if (info.Item1 != "") p.Children.Add(Ui.Text("Creado el " + info.Item1 + ", base " + (info.Item2 == "" ? "ninguna" : info.Item2) + ".", "Soft", 12));
            p.Children.Add(Ui.Text("En el juego: Opciones → Interfaz → Filtro de items → PoB Overlay. Si ya lo tenías puesto, tocá recargar.", "Soft", 12));
            return Ui.Card(p);
        }
    }
}
