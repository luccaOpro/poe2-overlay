using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;

namespace PobOverlay
{
    /// <summary>Cuadro junto al cursor. Nunca toma el foco y se cierra al mover el mouse o con Escape.</summary>
    class CompareWindow : Window
    {
        const int CloseDistance = 24;
        // Una línea del cuadro de PoB; Block agrupa lo de cada lugar ("Equipping this item in...").
        class Entry { public bool Sep; public string Text; public double Size; public int Block; }

        readonly Border frame;
        readonly StackPanel body = new StackPanel();
        readonly DispatcherTimer watch = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(60) };
        Native.POINT origin;
        List<Entry> lines;
        string note, price;
        List<(string Slot, double Value)> scores = new List<(string, double)>();
        List<Node> ranked = new List<Node>();
        bool columns, compact;

        public CompareWindow()
        {
            Ui.Base(this);
            ShowActivated = false;
            SizeToContent = SizeToContent.WidthAndHeight;
            Left = Top = -10000;
            Content = frame = Ui.Frame(new Border { Padding = new Thickness(12, 10, 12, 10), Child = body }, new CornerRadius(6));
            watch.Tick += (s, e) =>
            {
                Native.GetCursorPos(out var p);
                if (Math.Abs(p.X - origin.X) > CloseDistance || Math.Abs(p.Y - origin.Y) > CloseDistance || (Native.GetAsyncKeyState(0x1B) & 0x8000) != 0) Dismiss();
            };
        }

        protected override void OnSourceInitialized(EventArgs e)
        {
            base.OnSourceInitialized(e);
            var h = new WindowInteropHelper(this).Handle;
            Native.SetWindowLong(h, Native.GWL_EXSTYLE, Native.GetWindowLong(h, Native.GWL_EXSTYLE) | Native.WS_EX_NOACTIVATE | Native.WS_EX_TOOLWINDOW);
        }

        public void Dismiss() { watch.Stop(); Hide(); body.Children.Clear(); lines = null; }

        public void Message(Native.POINT at, string text)
        {
            lines = null;
            frame.Res(Border.BackgroundProperty, "Bg").Res(Border.BorderBrushProperty, "Line");
            body.Children.Clear();
            var t = Ui.Text(text, "Soft");
            t.MaxWidth = 320;
            body.Children.Add(t);
            Place(at);
        }

        /// <summary>El cuadro de item de PoB tal cual. Si no entra en la pantalla, cada lugar va en su columna.</summary>
        public void Result(Native.POINT at, Node r, bool place = true, bool sideBySide = false, bool compact = false)
        {
            lines = r["tooltip"].Select(l => new Entry { Sep = l["sep"].True, Text = l["text"].Text, Size = l["size"].Number ?? 14, Block = l["block"].Int }).ToList();
            price = null;
            // El puntaje de cada lugar, el mejor primero. Si ya lo tiene puesto no hay nada que puntuar.
            ranked = r["equippedIn"].Exists ? new List<Node>() : r["results"].Where(x => !x["equipped"].True && x["score"].Number != null)
                .OrderByDescending(x => x["score"].Number.Value).ToList();
            scores = ranked.Select(x => (SlotLabel(x), x["score"].Number.Value)).ToList();
            note = r["equippedIn"].Exists ? "Lo tenés equipado." : r["results"].Count == 0
                ? r["items"].Exists ? "No se pueden equipar juntas con tu personaje." : "Este item no se puede comparar con tu personaje."
                : null;
            columns = sideBySide;
            this.compact = compact;
            frame.Background = new SolidColorBrush(Color.FromArgb(PobText.BackAlpha, PobText.Back.R, PobText.Back.G, PobText.Back.B));
            frame.BorderBrush = new SolidColorBrush(Color.FromRgb(58, 63, 71));
            Build();
            if (place) Place(at); else Show();
        }

        /// <summary>Muestra algo que PoB no mide (moneda, runas...): el nombre y unas líneas.</summary>
        public void Info(Native.POINT at, string title, List<string> list, FrameworkElement icon = null, bool place = true)
        {
            lines = null;
            frame.Res(Border.BackgroundProperty, "Bg").Res(Border.BorderBrushProperty, "Line");
            body.Children.Clear();
            var s = new StackPanel();
            s.Children.Add(Ui.Text(title, "Text", 13.5, true));
            for (int i = 0; i < list.Count; i++) s.Children.Add(Ui.Text(list[i], i == 0 ? "Text" : "Soft", i == 0 ? 13.5 : 12));
            body.Children.Add(Ui.Beside(icon, s, 10));
            if (place) Place(at); else Show();
        }

        /// <summary>Suma el precio a una comparación que ya se muestra.</summary>
        public void SetPrice(string text, bool place = true)
        {
            if (lines == null || !IsVisible) return;
            price = text;
            Build();
            if (place) Place(origin);
        }

        void Build()
        {
            body.Children.Clear();
            if (lines.Count == 0) return;
            int firstSep = lines.FindIndex(l => l.Sep);
            int head = firstSep < 0 ? lines.Count : firstSep;
            var rule = PobText.First(lines[0].Text ?? "");
            body.Children.Add(Header(lines.Take(head), rule));
            if (price != null) body.Children.Add(PobText.Line("^xE3D27A" + price, 16, true));
            for (int i = 0; i < (compact ? Math.Min(1, scores.Count) : scores.Count); i++)
            {
                var (place, value) = scores[i];
                var color = Math.Round(value) == 0 ? "^8" : ChangeColor(value > 0);
                body.Children.Add(PobText.Line(color + Points(value) + "  ^7" + place, i == 0 ? 24 : 16, i == 0));
            }
            if (compact)
            {
                if (ranked.Count > 0) BuildHighlights(ranked[0], rule);
                if (note != null) body.Children.Add(PobText.Line("^8" + note, 14));
                return;
            }
            // Lo de antes del primer "Equipping" va arriba, a lo ancho; los lugares después.
            var top = lines.Skip(head).Where(l => l.Block <= 1).ToList();
            var places = lines.Skip(head).Where(l => l.Block > 1).GroupBy(l => l.Block).ToList();
            foreach (var l in top) body.Children.Add(View(l, rule));
            if (columns)
            {
                // Si ni así entran todos a lo ancho, los últimos bajan a otra fila.
                var area = Native.WorkArea(origin);
                var row = new WrapPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, MaxWidth = Math.Max(400, (area.Right - area.Left) / VisualTreeHelper.GetDpi(this).DpiScaleX - 60) };
                foreach (var g in places)
                {
                    var col = new StackPanel { Margin = new Thickness(0, 0, 0, 4) };
                    foreach (var l in g) col.Children.Add(View(l, rule));
                    row.Children.Add(new Border { BorderBrush = new SolidColorBrush(Color.FromArgb(120, rule.R, rule.G, rule.B)), BorderThickness = new Thickness(row.Children.Count == 0 ? 0 : 1, 0, 0, 0), Padding = new Thickness(row.Children.Count == 0 ? 0 : 14, 0, 0, 0), Margin = new Thickness(row.Children.Count == 0 ? 0 : 14, 0, 0, 0), Child = col });
                }
                body.Children.Add(row);
            }
            else foreach (var g in places) foreach (var l in g) body.Children.Add(View(l, rule));
            if (note != null)
            {
                body.Children.Add(Rule(rule));
                body.Children.Add(PobText.Line("^8" + note, 14));
            }
        }

        static string SlotLabel(Node result)
        {
            string first = Names.Slot(result["slot"].Text);
            return result["secondSlot"].Exists ? first + " + " + Names.Slot(result["secondSlot"].Text) : first;
        }

        static string ChangeColor(bool good) => good ? "^x33FF77" : "^xDD0022";

        static string HighlightName(string label) => label switch
        {
            "Strength" => "Fuerza", "Dexterity" => "Destreza", "Intelligence" => "Inteligencia",
            "Fire Resistance" => "Res. al fuego", "Cold Resistance" => "Res. al frío",
            "Lightning Resistance" => "Res. al rayo", "Chaos Resistance" => "Res. al caos",
            "Phys Max Hit" => "Golpe físico máximo", "Energy Shield" => "Escudo de energía",
            "Life" => "Vida", "Total Life" => "Vida", _ => label
        };

        void BuildHighlights(Node result, Color rule)
        {
            var changes = new List<string>();
            bool AddPercent(string label, double? value)
            {
                if (!value.HasValue || Math.Abs(value.Value) < 0.05) return false;
                string number = value.Value.ToString("+0.#;-0.#", System.Globalization.CultureInfo.InvariantCulture);
                changes.Add(ChangeColor(value.Value > 0) + number + "%  ^7" + label);
                return true;
            }
            bool dps = AddPercent("DPS", result["dpsPct"].Number);
            bool ehp = AddPercent("Vida efectiva", result["ehpPct"].Number);
            bool life = AddPercent("Vida", result["lifePct"].Number);
            bool es = AddPercent("Escudo de energía", result["esPct"].Number);

            var details = result["player"].Concat(result["minion"]).Where(x => x["label"].Exists && x["value"].Exists)
                .Where(x => !(dps && x["label"].Text.Contains("DPS")) && !(ehp && x["label"].Text == "Effective Hit Pool")
                    && !(life && x["label"].Text == "Life") && !(es && x["label"].Text == "Energy Shield")).ToList();
            // Deja lugar a mejoras y pérdidas, incluso cuando PoB lista muchas estadísticas.
            int remaining = 5 - changes.Count;
            details = details.OrderByDescending(x => x["label"].Text.Contains("Resistance") && !x["label"].Text.Contains("Over Max")).ToList();
            bool showLoss = remaining > 0 && details.Any(x => !x["good"].True);
            var selected = details.Where(x => x["good"].True).Take(remaining - (showLoss ? 1 : 0)).ToList();
            selected.AddRange(details.Where(x => !x["good"].True).Take(remaining - selected.Count));
            foreach (var change in selected)
                changes.Add(ChangeColor(change["good"].True) + change["value"].Text + "  ^7" + HighlightName(change["label"].Text));

            body.Children.Add(Rule(rule));
            if (changes.Count == 0) body.Children.Add(PobText.Line("^8Sin cambios destacados", 14));
            else foreach (var change in changes) body.Children.Add(PobText.Line(change, 14));
        }

        public static string Points(double v) => (Math.Round(v) > 0 ? "+" : "") + (Math.Round(v) + 0.0).ToString("0", System.Globalization.CultureInfo.InvariantCulture);

        static Border Header(IEnumerable<Entry> head, Color rule)
        {
            var s = new StackPanel();
            foreach (var l in head) s.Children.Add(PobText.Line(l.Text, l.Size, true));
            return new Border
            {
                BorderBrush = PobText.Brush(rule), BorderThickness = new Thickness(1.5), CornerRadius = new CornerRadius(3), Padding = new Thickness(14, 4, 14, 4), Margin = new Thickness(0, 0, 0, 6),
                Background = new SolidColorBrush(Color.FromArgb(40, rule.R, rule.G, rule.B)), Child = s,
            };
        }

        static UIElement View(Entry l, Color rule) => l.Sep ? Rule(rule) : PobText.Line(l.Text, l.Size);

        static Border Rule(Color rule) => new Border { Height = 1, Margin = new Thickness(0, 5, 0, 5), Background = new SolidColorBrush(Color.FromArgb(150, rule.R, rule.G, rule.B)) };

        void Place(Native.POINT at)
        {
            origin = at;
            if (!IsVisible) Show();
            UpdateLayout();
            var h = new WindowInteropHelper(this).Handle;
            // Dos veces: al cambiar de monitor cambia la escala, y con ella el tamaño.
            for (int i = 0; i < 2; i++)
            {
                Native.GetWindowRect(h, out var r);
                var area = Native.WorkArea(at);
                // Con la escala ya correcta (segunda vuelta), si no entra de alto se pasa a columnas.
                if (i == 1 && lines != null && !columns && r.Bottom - r.Top > area.Bottom - area.Top)
                {
                    columns = true;
                    Build();
                    UpdateLayout();
                    Native.GetWindowRect(h, out r);
                }
                int w = r.Right - r.Left, t = r.Bottom - r.Top, gap = CloseDistance + 8;
                int x = at.X + gap + w <= area.Right ? at.X + gap : Math.Max(area.Left, at.X - gap - w);
                int y = Math.Max(area.Top, Math.Min(at.Y - 40, area.Bottom - t));
                Native.SetWindowPos(h, Native.TopMost, x, y, 0, 0, Native.SWP_NOSIZE | Native.SWP_NOACTIVATE);
            }
            watch.Start();
        }
    }
}
