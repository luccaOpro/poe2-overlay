using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace PobOverlay
{
    /// <summary>Pestaña Guía: compara tu personaje con una guía del planificador de builds del juego.</summary>
    class GuideView
    {
        readonly App app;
        readonly Action redraw;
        readonly Func<Dictionary<string, object>, bool, Task> trade;
        readonly LootView loot;
        Node result;
        string error;
        bool loading, stale = true, choosing;

        public static string Folder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "My Games", "Path of Exile 2", "BuildPlanner");

        public GuideView(App app, Action redraw, Func<Dictionary<string, object>, bool, Task> trade) { this.app = app; this.redraw = redraw; this.trade = trade; loot = new LootView(app, redraw, () => result); }

        // Niveles que cubre cada archivo: del primero al último que nombra. Se lee una vez por archivo y fecha.
        static readonly Dictionary<string, (DateTime When, int From, int To)> ranges = new Dictionary<string, (DateTime, int, int)>();

        static (int From, int To) LevelRange(FileInfo f)
        {
            if (ranges.TryGetValue(f.FullName, out var known) && known.When == f.LastWriteTime) return (known.From, known.To);
            int from = int.MaxValue, to = 0;
            try
            {
                var json = Json.Read(File.ReadAllText(f.FullName));
                foreach (var key in new[] { "passives", "skills", "inventory_slots" })
                    foreach (var x in json[key])
                    {
                        var interval = x["level_interval"].ToList();
                        if (interval.Count != 2) continue;
                        from = Math.Min(from, interval[0].Int); to = Math.Max(to, interval[1].Int);
                    }
            }
            catch (Exception e) { Log.Write("niveles de la guía: " + e.Message); }
            if (from == int.MaxValue) { from = 1; to = 100; } // sin datos, que no estorbe
            ranges[f.FullName] = (f.LastWriteTime, from, to);
            return (from, to);
        }

        /// <summary>El personaje cambió: hay que volver a medir contra la guía.</summary>
        public void Stale() { if (seen != app.StateVersion) stale = true; }
        int seen = -1;

        /// <summary>Carga un resultado ya calculado. Lo usan las capturas de desarrollo.</summary>
        public void Show(Node r) { result = r; stale = false; }
        public Task<FilterResult> MakeFilter(string file, string basePath) => loot.Create(file, basePath);
        public UIElement LootCard() => loot.Card();

        /// <summary>Llegó el resultado de medir contra la guía (o se quedó sin guía).</summary>
        public event Action Loaded;

        /// <summary>Mide contra la guía sin que la pestaña esté abierta: lo necesita la solapa.</summary>
        public void Warm()
        {
            if (stale && !loading && app.State != null && app.Settings.GuideFile != "") { var _ = Fetch(); }
            else if (app.Settings.GuideFile == "") Loaded?.Invoke();
        }

        /// <summary>Lo próximo que la guía pide en habilidades y que el personaje todavía no tiene: el escalón más cercano, hasta 3.</summary>
        public List<(string Name, bool Support, int From)> Next()
        {
            var list = new List<(string Name, bool Support, int From)>();
            if (result == null) return list;
            foreach (var k in result["skills"])
            {
                if (!k["have"].True) list.Add((k["name"].Text, false, k["from"].Int));
                foreach (var s in k["supports"].Where(s => !s["have"].True)) list.Add((s["name"].Text, true, s["from"].Int));
            }
            if (list.Count == 0) return list;
            int first = list.Min(x => x.From);
            return list.Where(x => x.From == first).GroupBy(x => x.Name).Select(g => g.First()).Take(3).ToList();
        }

        /// <summary>Con el personaje nuevo, vuelve a pasar las piezas al market. Solo si el jugador ya las había pasado.</summary>
        public async Task<bool> RefreshMarket(Action<int, int> step)
        {
            if (app.Settings.GuideFile == "" || !MarketSaves.HasGuide(MarketSaves.Folder)) return false;
            if (stale && !loading) await Fetch();
            while (loading) await Task.Delay(100);
            var slots = result?["slots"].ToList();
            if (slots == null || slots.Count == 0 || marketBusy) return false;
            return await SaveMarket(slots, step);
        }

        public IEnumerable<string> Priorities()
        {
            if (stale || loading || result == null) yield break;
            var passives = result["passives"];
            var next = passives["next"].FirstOrDefault();
            if (next != null) yield return "Pasiva  ·  " + next["name"].Text;
            if (passives["unknown"].Int > 0) yield return "Pasivas sin identificar  ·  " + passives["unknown"].Int;
            var gem = Next().FirstOrDefault();
            if (gem.Name != null) yield return (gem.Support ? "Soporte" : "Gema") + "  ·  " + gem.Name + "  ·  nivel " + gem.From;
            var gear = result["slots"].FirstOrDefault(x => x["unique"].Text != "" || x["base"].Text != "");
            if (gear != null) yield return Names.Slot(gear["slot"].Text) + " de la guía  ·  " +
                (gear["unique"].Text != "" ? gear["unique"].Text : gear["base"].Text);
        }

        async Task Fetch()
        {
            var file = app.Settings.GuideFile;
            stale = false; error = null; seen = app.StateVersion;
            if (file == "" || !File.Exists(file)) { result = null; Loaded?.Invoke(); return; }
            loading = true;
            try
            {
                // Solo se lee el archivo que el jugador eligió.
                var json = File.ReadAllText(file);
                result = await app.Engine.Call("guide", new Dictionary<string, object> { ["json"] = json });
            }
            catch (Exception e) { error = e.Message; Log.Write("guía: " + e.Message); result = null; }
            loading = false;
            if (seen != app.StateVersion || file != app.Settings.GuideFile)
            {
                result = null;
                stale = true;
                Warm();
                return;
            }
            redraw();
            Loaded?.Invoke();
        }

        static FileInfo[] Files()
        {
            var d = new DirectoryInfo(Folder);
            return d.Exists ? d.GetFiles("*.build").OrderByDescending(f => f.LastWriteTime).ToArray() : new FileInfo[0];
        }

        void Pick(string file)
        {
            app.Settings.GuideFile = file; app.Settings.Save();
            choosing = false; stale = true; result = null;
            redraw();
            Warm();
        }

        public void Draw(StackPanel body)
        {
            var file = app.Settings.GuideFile;
            if (choosing || (result == null && (file == "" || !File.Exists(file)))) { DrawPicker(body); return; }
            if (app.State == null) { body.Children.Add(Ui.Text("Cargando tu personaje…", "Soft")); return; }
            if (stale && !loading) { var _ = Fetch(); }
            if (loading) { body.Children.Add(Ui.Text("Leyendo la guía…", "Soft")); return; }
            if (error != null)
            {
                body.Children.Add(Ui.Text(error, "Bad"));
                body.Children.Add(Ui.Button("Elegir otra guía", () => { choosing = true; redraw(); }));
                return;
            }
            if (result == null) { body.Children.Add(Ui.Text("No pudimos leer la guía.", "Soft")); return; }
            DrawResult(body);
        }

        void DrawPicker(StackPanel body)
        {
            var files = Files();
            body.Children.Add(Ui.Text("Elegí una guía.", "Soft"));
            if (files.Length == 0) { body.Children.Add(Ui.Text("No hay guías en " + Folder + ".", "Soft")); return; }
            body.Children.Add(new Border { Height = 8 });
            foreach (var f in files)
            {
                var full = f.FullName;
                var (from, to) = LevelRange(f);
                body.Children.Add(FileButton(f, from, to, full == app.Settings.GuideFile, () => Pick(full)));
            }
        }

        // Una lista vacía no se lee como texto: Node.Text de un arreglo es el nombre del tipo.
        static IEnumerable<string> Lines(Node n) => n.Select(x => x.Text);

        /// <summary>Una guía de la carpeta: el nombre, que puede ser largo, y los niveles que cubre.</summary>
        static Button FileButton(FileInfo f, int from, int to, bool current, Action click)
        {
            var p = new StackPanel();
            p.Children.Add(Ui.Text(Path.GetFileNameWithoutExtension(f.Name), "Text", 12.5, current));
            p.Children.Add(Ui.Text("niveles " + from + " – " + to, "Soft", 12));
            var b = Ui.Button("", click);
            b.Content = p;
            b.HorizontalContentAlignment = HorizontalAlignment.Left;
            b.Margin = new Thickness(0, 0, 0, 4);
            return b;
        }

        /// <summary>Si la guía elegida es de otro nivel que el personaje, dice cuál y ofrece las de la carpeta que sí lo cubren.</summary>
        void DrawLevelNotice(StackPanel body)
        {
            var file = app.Settings.GuideFile;
            if (!File.Exists(file)) return;
            int level = app.State["level"].Int;
            var (from, to) = LevelRange(new FileInfo(file));
            if (level >= from && level <= to) return;
            var p = new StackPanel();
            p.Children.Add(Ui.Text("Esta guía es para el nivel " + from + " – " + to + " y tu personaje es nivel " + level + ".", "Bad", 12.5, true));
            var fit = Files().Where(f => f.FullName != file).Select(f => (File: f, Range: LevelRange(f))).Where(x => level >= x.Range.From && level <= x.Range.To).OrderByDescending(x => x.Range.From).ToList();
            if (fit.Count == 0) p.Children.Add(Ui.Text("Ninguna guía cubre tu nivel.", "Soft", 12));
            else
            {
                p.Children.Add(Ui.Text("Para tu nivel:", "Soft", 12));
                foreach (var x in fit)
                {
                    var full = x.File.FullName;
                    p.Children.Add(FileButton(x.File, x.Range.From, x.Range.To, false, () => Pick(full)));
                }
            }
            body.Children.Add(Ui.Card(p));
        }

        void DrawResult(StackPanel body)
        {
            var r = result;
            DrawLevelNotice(body);
            body.Children.Add(new Border { Height = 12, Margin = new Thickness(0,0,0,6), Background = Art.Paint("questmappaneldivider") });
            var head = new StackPanel();
            head.Children.Add(Ui.Text(r["name"].Text, "Text", 15, true));
            var by = new List<string>();
            if (r["author"].Text != "") by.Add("de " + r["author"].Text);
            if (by.Count > 0) head.Children.Add(Ui.Text(string.Join(", ", by), "Soft"));
            if (r["sameClass"].Exists && !r["sameClass"].True) head.Children.Add(Ui.Text("La guía es de otra clase que tu personaje.", "Bad", 12));
            var buttons = new WrapPanel { Margin = new Thickness(0, 8, 0, 0) };
            var change = Ui.Button("Cambiar de guía", () => { choosing = true; redraw(); });
            change.Margin = new Thickness(0, 0, 8, 0);
            buttons.Children.Add(change);
            buttons.Children.Add(Ui.Icon("\uE72C", "Volver a medir", () => { stale = true; redraw(); }));
            head.Children.Add(buttons);
            body.Children.Add(Ui.Card(head));

            var pas = r["passives"];
            int taken = pas["taken"].Int, total = pas["total"].Int;
            var pc = new StackPanel();
            pc.Children.Add(Ui.Row(Ui.Title("Pasivas de la guía"), Ui.Text(taken + " de " + total + (pas["unknown"].Int > 0 ? " identificadas" : ""), "Text", 12.5, true)));
            pc.Children.Add(Bar(total > 0 ? (double)taken / total : 0));
            var next = pas["next"].ToList();
            if (next.Count > 0)
            {
                var t = Ui.Title("Próximas pasivas");
                t.Margin = new Thickness(0, 8, 0, 4);
                pc.Children.Add(t);
                pc.Children.Add(PassiveRow(next[0]));
                if (next.Count > 1)
                {
                    var pending = new StackPanel();
                    foreach (var n in next.Skip(1)) pending.Children.Add(PassiveRow(n));
                    pc.Children.Add(Fold(Badge("◇", "Ver " + (next.Count - 1) + " pasos más"), pending));
                }
            }
            int extra = pas["extra"].Count, unknown = pas["unknown"].Int;
            if (extra > 0)
                pc.Children.Add(Fold(Badge("◈", "Asignadas fuera de la guía"), Ui.Text(string.Join(" · ", Lines(pas["extra"])), "Soft", 12)));
            if (unknown > 0)
                pc.Children.Add(Fold(Badge("?", unknown + " pasivas sin identificar"), Ui.Text(string.Join(" · ", Lines(pas["unresolved"])), "Soft", 12)));
            body.Children.Add(Ui.Card(pc));

            int level = app.State["level"].Int;
            var skills = r["skills"].ToList();
            // Lo que falta primero. Lo que ya tenés queda en una sola línea.
            var missing = skills.Where(k => !k["have"].True || k["supports"].Any(s => !s["have"].True)).OrderBy(k => k["have"].True).ThenBy(k => k["from"].Int).ToList();
            var have = skills.Count - missing.Count;
            var sc = new StackPanel();
            sc.Children.Add(Ui.Title("Habilidades y soportes que faltan"));
            if (missing.Count == 0) sc.Children.Add(Ui.Text("No te falta nada para tu nivel.", "Soft"));
            foreach (var k in missing)
            {
                var row = new StackPanel { Margin = new Thickness(0, 0, 0, 4) };
                bool skillMissing = !k["have"].True;
                row.Children.Add(Line(Icons.Gem(k["name"].Text, 20), Ui.Text(k["name"].Text, skillMissing ? "Text" : "Soft", 12.5, true), skillMissing ? Levels(k, level) : "la tenés"));
                var supports = new WrapPanel { Margin = new Thickness(20, 0, 0, 0) };
                foreach (var s in k["supports"].Where(s => !s["have"].True))
                {
                    var t = Ui.Beside(Icons.Gem(s["name"].Text, 15), Ui.Text(s["name"].Text, "Text", 12), 4);
                    t.Margin = new Thickness(0, 0, 9, 1);
                    t.ToolTip = Levels(s, level);
                    supports.Children.Add(t);
                }
                if (supports.Children.Count > 0) row.Children.Add(supports);
                if (k["notes"].Text != "") row.Children.Add(Fold(Ui.Text("Notas", "Soft", 12), Ui.Text(k["notes"].Text, "Soft", 12)));
                sc.Children.Add(row);
            }
            if (have > 0) sc.Children.Add(Ui.Text(have == 1 ? "1 habilidad ya completa." : have + " habilidades ya completas.", "Soft", 12));
            var up = r["upcoming"].ToList();
            if (up.Count > 0)
            {
                var t = Ui.Title("Más adelante");
                t.Margin = new Thickness(0, 6, 0, 4);
                sc.Children.Add(t);
                foreach (var u in up.Take(6)) sc.Children.Add(Ui.Row(Ui.Text(u["name"].Exists ? u["name"].Text : u.Text, "Soft", 12), Ui.Text(u["level"].Exists ? "nivel " + u["level"].Int : "", "Soft", 12)));
            }
            body.Children.Add(Ui.Card(sc));

            var slots = r["slots"].ToList();
            if (slots.Count > 0)
            {
                var worn = app.State["items"].ToDictionary(i => i["slot"].Text.ToLowerInvariant(), i => i, StringComparer.OrdinalIgnoreCase);
                var ic = new StackPanel();
                ic.Children.Add(Ui.Title("Qué buscar en cada lugar"));
                ic.Children.Add(Market(slots));
                foreach (var s in slots)
                {
                    var name = s["slot"].Text;
                    var row = new StackPanel { Margin = new Thickness(0, 0, 0, 3) };
                    var target = s["unique"].Text != "" ? s["unique"].Text : s["base"].Text;
                    foreach (var l in Lines(s["required"])) { var t = Words.Rich(l); t.Margin = new Thickness(10, 0, 0, 0); row.Children.Add(t); }
                    foreach (var l in Lines(s["optional"])) { var t = Words.Rich(l, "Soft", 12); t.Margin = new Thickness(10, 0, 0, 0); row.Children.Add(t); }
                    if (s["notes"].Text != "") row.Children.Add(Ui.Text(s["notes"].Text, "Soft", 12));
                    var line = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(10, 2, 0, 0) };
                    line.Children.Add(Ui.Text("Llevás: ", "Soft", 12));
                    if (worn.TryGetValue(name, out var item)) line.Children.Add(Ui.Text(item["name"].Text, Ui.Rarity(item["rarity"].Text), 12, true));
                    else line.Children.Add(Ui.Text("nada", "Bad", 12));
                    row.Children.Add(line);
                    var go = new WrapPanel { Margin = new Thickness(10, 4, 0, 0) };
                    if (target != "") go.Children.Add(Ui.Icon("\uE8C8", "Copiar el nombre, para pegarlo en el market", () => Copy(target)));
                    go.Children.Add(Ui.Button("Mejoras", () => { var _ = trade(Args(s), true); }, true));
                    row.Children.Add(go);
                    var icon = Icons.Item(s["unique"].Text, s["base"].Text, s["unique"].Text != "" ? "UNIQUE" : "RARE", 23);
                    var label = new StackPanel();
                    label.Children.Add(Ui.Text(Names.Slot(name), "Text", 12.5, true));
                    if (target != "") label.Children.Add(Ui.Text(target, "Soft", 11.5));
                    var header = Ui.Beside(icon, label, 6);
                    var search = Ui.Search(() => { var _ = trade(Args(s), false); }, "Buscar " + Names.Slot(name) + " en la tienda");
                    search.VerticalAlignment = VerticalAlignment.Top;
                    ic.Children.Add(Ui.Row(Fold(header, row), search));
                }
                body.Children.Add(Ui.Card(ic));
            }
        }

        static FrameworkElement Fold(FrameworkElement header, UIElement content)
        {
            var group = new StackPanel { Margin = new Thickness(0,3,0,3) };
            var marker = Ui.Text("+", "Gold", 16);
            var button = Ui.Button("", () =>
            {
                bool open = content.Visibility != Visibility.Visible;
                marker.Text = open ? "−" : "+";
                content.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
            }, true);
            button.Padding = new Thickness(3,3,6,3);
            button.HorizontalContentAlignment = HorizontalAlignment.Stretch;
            button.Content = Ui.Row(header, marker);
            content.Visibility = Visibility.Collapsed;
            group.Children.Add(button);
            group.Children.Add(content);
            return group;
        }

        static FrameworkElement Badge(string icon, string title) =>
            Ui.Text(title, icon == "◆" ? "Gold" : "Text", 13);

        static UIElement PassiveRow(Node node)
        {
            string title = (node["step"].Exists ? node["step"].Text + ". " : "") + node["name"].Text;
            var header = Badge(node["notable"].True ? "◆" : "◇", title);
            var stats = new StackPanel { Margin = new Thickness(16, 0, 0, 2) };
            foreach (var stat in Lines(node["stats"])) stats.Children.Add(Words.Rich(stat, "Soft", 12));
            return stats.Children.Count > 0 ? Fold(header, stats) : (UIElement)header;
        }

        string marketNote = "";
        bool marketBusy;

        /// <summary>Pasa las piezas a los favoritos del market del juego, o las saca.</summary>
        UIElement Market(List<Node> slots)
        {
            var p = new StackPanel { Margin = new Thickness(0, 0, 0, 10) };
            var row = new WrapPanel();
            var go = Ui.Icon("\uE734", "Guardar en favoritos", () => { var _ = SaveMarket(slots); });
            go.ToolTip = Lang.T("Guarda estas piezas como favoritos del market del juego");
            go.IsEnabled = !marketBusy;
            go.Margin = new Thickness(0, 0, 8, 0);
            row.Children.Add(go);
            row.Children.Add(TradeView.Reload(app));
            row.Children.Add(MarketActions.Clear(app));
            if (MarketSaves.Mine(MarketSaves.Folder).Count > 0)
            {
                row.Children.Add(Ui.Button("Quitar solo los de la app", ClearMarket, true));
            }
            p.Children.Add(row);
            if (marketNote != "") { var t = Ui.Text(marketNote, "Text", 12); t.Margin = new Thickness(0, 4, 0, 0); p.Children.Add(t); }
            return p;
        }

        async Task<bool> SaveMarket(List<Node> slots, Action<int, int> step = null)
        {
            bool saved = false;
            marketBusy = true;
            redraw();
            try
            {
                if (!Directory.Exists(LootView.GameFolder)) throw new IOException("No encontramos la carpeta de Path of Exile 2 en Documentos.");
                int version = app.StateVersion;
                var links = new List<(string Name, string Query)>();
                var list = await MarketSearches(app, slots, app.Weights(), (i, n) => { marketNote = "Armando " + i + " de " + n + "…"; if (step != null) step(i, n); else redraw(); }, links);
                if (version != app.StateVersion) throw new IOException("Cambió tu personaje. Volvé a pasar la guía.");
                int n = MarketSaves.Write(MarketSaves.Folder, list);
                foreach (var link in links.Take(n).Reverse()) app.RememberTrade(link.Name, link.Query, app.League);
                marketNote = (n < list.Count ? "Entraron " + n + " de " + list.Count + ": no quedan lugares." : n + " piezas listas.") + " Usá Exit si ya abriste el market.";
                saved = n > 0;
            }
            catch (Exception e) { marketNote = e.Message; Log.Write("market: " + e.Message); }
            marketBusy = false;
            redraw();
            return saved;
        }

        internal static async Task<List<string>> MarketSearches(App app, List<Node> slots, List<object> weights, Action<int, int> progress = null, List<(string Name, string Query)> links = null)
        {
            var list = new List<string>();
            for (int i = 0; i < slots.Count; i++)
            {
                var s = slots[i];
                progress?.Invoke(i + 1, slots.Count);
                var a = Args(s);
                if (weights.Count > 0) a["weights"] = weights;
                var query = (await app.Engine.Call("marketSave", a))["query"].Text;
                if (query == "") continue; // frascos y charms sin nada que filtrar no gastan uno de los 20 lugares
                // La base solo va en el nombre si se busca esa base.
                var what = s["unique"].Text != "" ? s["unique"].Text : Json.Read(query)["type"].Text;
                var name = MarketSaves.NameFor(Names.Slot(s["slot"].Text), what);
                list.Add(MarketSaves.FromQuery(query, name));
                links?.Add((name, query));
            }
            return list;
        }

        void ClearMarket()
        {
            try { MarketSaves.Clear(MarketSaves.Folder); marketNote = "Listo. Usá Exit si ya abriste el market."; }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { marketNote = e.Message; Log.Write("market: " + e.Message); }
            redraw();
        }

        static void Copy(string text)
        {
            try { Clipboard.SetDataObject(text, true); }
            catch (System.Runtime.InteropServices.COMException e) { Log.Write("copiar: " + e.Message); }
        }

        /// <summary>Un icono con su nombre a la izquierda y un dato a la derecha, todo centrado en vertical.</summary>
        static FrameworkElement Line(FrameworkElement icon, TextBlock name, string right, double gap = 8)
        {
            var r = Ui.Text(right, "Soft", 12);
            var g = (FrameworkElement)Ui.Row(Ui.Beside(icon, name, gap), r);
            r.VerticalAlignment = VerticalAlignment.Center;
            return g;
        }

        /// <summary>Lo que pide la guía para un lugar, tal como lo entiende el motor.</summary>
        static Dictionary<string, object> Args(Node s) => new Dictionary<string, object>
        {
            ["slot"] = s["slot"].Text, ["base"] = s["base"].Text, ["unique"] = s["unique"].Text,
            ["required"] = Lines(s["required"]).Cast<object>().ToList(), ["optional"] = Lines(s["optional"]).Cast<object>().ToList(),
        };

        static string Levels(Node n, int level)
        {
            int from = n["from"].Int, to = n["to"].Int;
            if (from > level) return "desde el nivel " + from;
            return to > 0 ? "niveles " + from + " a " + to : "ya";
        }

        static UIElement Bar(double fraction)
        {
            var g = new Grid { Height = 8, Margin = new Thickness(0, 2, 0, 0) };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Math.Max(0.0001, fraction), GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Math.Max(0.0001, 1 - fraction), GridUnitType.Star) });
            var back = new Border { CornerRadius = new CornerRadius(4) }.Res(Border.BackgroundProperty, "Line");
            Grid.SetColumnSpan(back, 2);
            g.Children.Add(back);
            var fill = new Border { CornerRadius = new CornerRadius(4) }.Res(Border.BackgroundProperty, "Edge");
            g.Children.Add(fill);
            return g;
        }
    }
}
