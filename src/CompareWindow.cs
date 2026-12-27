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
        bool protectionOn;
        List<Node> ranked = new List<Node>();
        bool columns, compact;
        string copied;
        SaleSignal offers;
        CraftRoute suggestion;
        double? profit;
        bool adviceReady,noSlots,checkingOrb;

        public void SetAdvice(string text,SaleSignal market,CraftRoute orb,double? delta,bool full,bool checking)
        {
            if(copied!=text || !IsVisible || lines==null)return;
            adviceReady=true;offers=market;suggestion=orb;profit=delta;noSlots=full;checkingOrb=checking;
            Build();Place(origin);
        }
        void DropVerdict(Color tint)
        {
            if(!adviceReady || copied==null)return;
            string L(string es,string en)=>Lang.English?en:es;
            string Ex(double x)=>x.ToString("0.##",System.Globalization.CultureInfo.InvariantCulture)+" ex";
            var m=offers;
            bool upgrade=scores.Count>0 && scores[0].Value>0 && (!protectionOn || OfferPosition.Read(ranked[0]).Safe);
            bool inferior=scores.Count!=0 && scores.All(x=>x.Value<0);
            string action,detail="";
            string color="^xD8C290";
            FrameworkElement icon=null;
            if(suggestion!=null && profit>0)
            {
                action=suggestion.Orb+"   ≈ +"+Ex(profit.Value);
                detail=L("Por intento · ","Per attempt · ")+suggestion.Batches.Where(b=>b.Sale?.TryList==true && b.Price.HasValue).Sum(b=>b.Percent).ToString("0.#")+L("% tasado · anuncios","% priced · listings");
                icon=Icons.Priced(new Price{Name=suggestion.Orb,Type=suggestion.Orb.Contains("Essence")?"Essences":"Currency"},32);
                color="^x86DCA3";
            }
            else if(upgrade){action=L("Guardar · mejora tu equipo","Keep · gear upgrade");color="^x86DCA3";}
            else if(m==null)action=L("Revisar · sin referencia fiable","Review · no reliable quote");
            else if(m.Recommended!=null)action=L("Probar venta","Try listing");
            else if(m.Spread || m.Partial || m.Sellers<4)
                action=m.Spread?L("No invertir · precios dispersos","Hold · wide price spread"):L("Revisar · pocos comparables","Review · weak matches");
            else if(m.Crowded && inferior && noSlots)
                action=L("Dejar o desarmar · sin huecos","Skip or salvage · no free slots");
            else if(m.Crowded && inferior)action=L("Dejar · mucha oferta barata","Skip · crowded low end");
            else if(m.Crowded || m.Stale)
                action=L("No publicaría · mucha competencia","Skip listing · heavy competition");
            else if(m.Minimum==null && m.TryList)action=L("Probar venta · ","Try listing · ")+Ex(m.Typical);
            else action=L("Esperar · venta incierta","Hold · uncertain sale");
            if(m!=null && detail=="")
            {
                if(m.Recommended!=null)detail=m.Support+L(" ofertas recientes similares"," similar recent listings");
                else if(m.Spread)detail=L("Precios muy dispares","Wide price spread");
                else if(m.Timed>0)detail=m.Old+"/"+m.Timed+L(" ofertas bajas con ≥48 h"," low asks indexed ≥48h ago");
                else detail=m.Near+L(" ofertas bajas · sin antigüedad"," low asks · age unknown");
                if(checkingOrb)detail+=L(" · Evaluando orbes…"," · Checking orbs…");
                else if(m.Spread || m.Stale || m.Crowded)detail+=L(" · Sin ventas verificadas"," · Sales unverified");
                else if(profit.HasValue && profit<=0)detail+=L(" · Sin margen confirmado"," · No confirmed margin");
            }
            var line=Ui.Beside(icon,Summary(color+action,16),3);
            line.HorizontalAlignment=HorizontalAlignment.Center;
            body.Children.Add(line);
            if(detail!="")body.Children.Add(Summary("^xB8B3A9"+detail,12));
            body.Children.Add(ItemCard.Rule(tint));
        }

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

        public event Action Dismissed;
        TextBlock priceLabel;
        public void Dismiss() { Dismissed?.Invoke(); watch.Stop(); Hide(); body.Children.Clear(); lines = null; }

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
        public void Result(Native.POINT at, Node r, bool place = true, bool sideBySide = false, bool compact = false, string copiedText = null, bool protect = false)
        {
            if(copiedText==null || copiedText!=copied){price=null;adviceReady=false;}
            copied = copiedText;
            lines = r["tooltip"].Select(l => new Entry { Sep = l["sep"].True, Text = l["text"].Text, Size = l["size"].Number ?? 14, Block = l["block"].Int }).ToList();
            protectionOn = protect;
            ranked = Shopping.OrderComparison(r, protect);
            scores = ranked.Select(x => (SlotLabel(x), x["score"].Number.Value)).ToList();
            note = r["equippedIn"].Exists ? "Lo tenés equipado." : r["results"].Count == 0
                ? r["items"].Exists ? "No se pueden equipar juntas con tu personaje." : "Este item no se puede comparar con tu personaje."
                : null;
            columns = sideBySide;
            this.compact = compact;
            frame.Background = new SolidColorBrush(Color.FromArgb(PobText.BackAlpha, PobText.Back.R, PobText.Back.G, PobText.Back.B));
            frame.BorderBrush = new SolidColorBrush(Color.FromRgb(58, 63, 71));
            if (copied != null) Skin();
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
            if (priceLabel != null) priceLabel.Text = PriceCaption(text); else Build();
            if (place) Place(origin);
        }

        /// <summary>No se pudo comparar: se dice por qué debajo del precio.</summary>
        public void Problem(string why)
        {
            if (lines == null || lines.Count > 0 || !IsVisible) return;
            note = why;
            Build(); Place(origin);
        }

        string PriceCaption(string value)
        {
            if(!adviceReady || offers?.Minimum==null || value==null)return value;
            int end=value.IndexOf('\n');
            string caption=offers.Sellers+(Lang.English?" sellers":" vendedores")+
                (offers.Partial?(Lang.English?" · partial match":" · coincidencia parcial"):"")+
                (offers.Cached?(Lang.English?" · cached":" · caché"):"");
            return caption+(end<0?"":value.Substring(end));
        }

        void PriceStrip(SaleSignal market)
        {
            var row=new System.Windows.Controls.Primitives.UniformGrid{Rows=1,Columns=3,Margin=new Thickness(3,4,3,2)};
            void Cell(string title,ListingPrice ask,bool main=false)
            {
                var col=new StackPanel{MinWidth=100};
                var heading=Summary("^xB8B3A9"+title,12);
                heading.HorizontalAlignment=HorizontalAlignment.Center;
                col.Children.Add(heading);
                var label=Summary((main?"^x86DCA3":"^xE0CCA1")+(ask?.Label??"—"),main?16:14);
                label.Margin=new Thickness(1,2,1,2);
                var icon=ask==null?null:Icons.Priced(new Price{Name=ask.Name,Type="Currency"},21);
                var line=Ui.Beside(icon,label,4);
                line.HorizontalAlignment=HorizontalAlignment.Center;
                col.Children.Add(line);row.Children.Add(col);
            }
            Cell(Lang.English?"Minimum":"Mínimo",market.Minimum);
            Cell(Lang.English?"Suggested":"Sugerido",market.Recommended,true);
            Cell(Lang.English?"Maximum":"Máximo",market.Maximum);
            body.Children.Add(row);
        }

        void Skin()
        {
            frame.Background = new SolidColorBrush(Color.FromArgb(226,3,3,4));
            frame.BorderBrush = Brushes.Transparent;
            frame.CornerRadius = new CornerRadius(0);
        }

        public void Waystone(Native.POINT at,string text,string report)
        {
            copied=null; lines=null;price=null;priceLabel=null;
            Skin();body.Children.Clear();
            var tint=ItemCard.Draw(body,text);
            foreach(string line in report.Split('\n'))
            {
                if(body.Children.Count>1) body.Children.Add(ItemCard.Rule(tint));
                body.Children.Add(Summary(line,14));
            }
            Place(at);
        }

        string warning;
        public void Copied(Native.POINT at, string text, string quote, string warn = null)
        {
            warning = warn;
            adviceReady=false; scores.Clear();ranked.Clear();note=null;
            copied = text; lines = new List<Entry>(); price = quote;
            Skin(); Build(); Place(at);
        }

        void Build()
        {
            body.Children.Clear();
            priceLabel = null;
            Color? rarity = copied == null ? (Color?)null : ItemCard.Draw(body,copied);
            DropVerdict(rarity??Colors.Gray);
            void Market()
            {
                if (warning != null && copied != null) body.Children.Add(Summary("^xFF7370" + warning, 13));
                if (price == null) return;
                if (body.Children.Count > 1 && !(adviceReady && lines.Count==0)) body.Children.Add(ItemCard.Rule(rarity ?? Colors.Gray));
                var label = priceLabel = Summary("",14);
                label.Foreground=PobText.Brush(Color.FromRgb(216,194,144));
                if(adviceReady && offers?.Minimum!=null)PriceStrip(offers);
                label.Text=PriceCaption(price);
                label.Margin = new Thickness(5,4,5,2);
                body.Children.Add(label);
            }
            if (lines.Count == 0)
            {
                Market();
                if (note != null) body.Children.Add(Summary("^xFF7370" + Lang.T(note), 14));
                return;
            }
            int firstSep = lines.FindIndex(l => l.Sep);
            int head = firstSep < 0 ? lines.Count : firstSep;
            var rule = rarity ?? PobText.First(lines[0].Text ?? "");
            if (copied == null) body.Children.Add(Header(lines.Take(head), rule));

            int scoreCount = compact ? 1 : ranked.FirstOrDefault()?["thirdSlot"].Exists == true ? 3 : scores.Count;
            for (int i = 0; i < Math.Min(scoreCount, scores.Count); i++)
            {
                var (place, value) = scores[i];
                bool excluded = protectionOn && !OfferPosition.Read(ranked[i]).Safe;
                var color = excluded || Math.Round(value) == 0 ? "^8" : ChangeColor(value > 0);
                var verdict = Lang.T(Math.Round(value) == 0 ? "Puntaje parejo" : value > 0 ? "Mejora" : "Empeora");
                body.Children.Add(Summary("^xD8D5CA" + place + "   " + color + Points(value) + " pts  ·  " + (excluded ? (Lang.English ? "Fails protection" : "Fuera de protección") : verdict), i == 0 ? 18 : 15));
            }
            if (ranked.Count > 0)
            {
                foreach (var line in GearSummary.Lines(ranked[0])) body.Children.Add(Summary(line, 14));
                var best = OfferPosition.Read(ranked[0]);
                if (!best.Safe) body.Children.Add(Ui.Text(best.Warning, "Bad", 13, true));
                BuildHighlights(ranked[0], rule);
            }
            Market();
            if (compact)
            {
                if (note != null) body.Children.Add(Summary("^8" + Lang.T(note), 14));
                return;
            }
            // Lo de antes del primer "Equipping" va arriba, a lo ancho; los lugares después.
            var top = lines.Skip(head).Where(l => l.Block <= 1).ToList();
            var places = lines.Skip(head).Where(l => l.Block > 1).GroupBy(l => l.Block).ToList();
            if (copied == null) foreach (var l in top) body.Children.Add(View(l, rule));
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
                body.Children.Add(Summary("^8" + Lang.T(note), 14));
            }
        }

        static string SlotLabel(Node result)
        {
            return string.Join(" + ", new[] { result["slot"], result["secondSlot"], result["thirdSlot"] }
                .Where(slot => slot.Exists).Select(slot => Lang.T(Names.Slot(slot.Text))));
        }

        static TextBlock Summary(string line, double size)
        {
            var t = PobText.Line(line,size);
            t.FontFamily = Ui.Heading;
            t.TextWrapping = TextWrapping.Wrap;
            t.MaxWidth = 460;
            t.Margin = new Thickness(6,2,6,2);
            return t;
        }

        static string ChangeColor(bool good) => good ? "^x86DCA3" : "^xFF7370";

        static string HighlightName(string label) => Lang.English ? label : label switch
        {
            "Strength" => "Fuerza", "Dexterity" => "Destreza", "Intelligence" => "Inteligencia",
            "Fire Resistance" => "Res. al fuego", "Cold Resistance" => "Res. al frío",
            "Lightning Resistance" => "Res. al rayo", "Chaos Resistance" => "Res. al caos",
            "Phys Max Hit" => "Golpe físico máximo", "Energy Shield" => "Escudo de energía",
            "Life" => "Vida", "Total Life" => "Vida", "Effective Hit Pool" => "Vida efectiva",
            "Full DPS" => "DPS", _ => label
        };

        void BuildHighlights(Node result, Color rule)
        {
            var changes = new List<string>();
            var contributions = result["contributions"].ToList();
            var gain = contributions.FirstOrDefault(x => x["points"].Number > 0);
            var loss = contributions.FirstOrDefault(x => x["points"].Number < 0);
            string Reason(Node item) => ChangeColor(item["points"].Number > 0) +
                Signed(item["points"].Number.Value) + " pts ^7" + HighlightName(item["label"].Text);
            body.Children.Add(ItemCard.Rule(rule));
            if (gain != null && loss != null)
                body.Children.Add(Summary(Reason(gain) + "  ^8·  " + Reason(loss), 14));

            bool AddPercent(string label, double? value)
            {
                if (!value.HasValue || Math.Abs(value.Value) < 0.05) return false;
                changes.Add(ChangeColor(value.Value > 0) + Signed(value.Value) + "%  ^xC3D5E5" + Lang.T(label));
                return true;
            }
            bool dps = AddPercent("DPS", result["dpsPct"].Number);
            bool ehp = AddPercent("Vida efectiva", result["ehpPct"].Number);
            bool life = AddPercent("Vida", result["lifePct"].Number);
            bool es = AddPercent("Escudo de energía", result["esPct"].Number);

            foreach (var (key, label) in new[] { ("fire", "Res. al fuego"), ("cold", "Res. al frío"),
                ("lightning", "Res. al rayo"), ("chaos", "Res. al caos") })
            {
                var resist = result["resists"][key];
                if (!resist["from"].Number.HasValue || !resist["to"].Number.HasValue) continue;
                var current = resist["from"].Number.Value;
                var next = resist["to"].Number.Value;
                var cap = resist["fromCap"].Number;
                var nextCap = resist["toCap"].Number;
                var reserve = resist["fromTotal"].Number - cap;
                var nextReserve = resist["toTotal"].Number - nextCap;
                double spare = Math.Max(0, reserve ?? 0);
                double nextSpare = Math.Max(0, nextReserve ?? 0);
                if (current == next && cap == nextCap && spare == nextSpare) continue;
                double delta = next != current ? next - current : (nextCap - cap) ?? (nextSpare - spare);
                if (delta == 0) delta = nextSpare - spare;
                string limits = cap.HasValue && nextCap.HasValue
                    ? cap == nextCap ? $"  ^8(máx. {nextCap}%)" : $"  ^8(máx. {cap}% → {nextCap}%)"
                    : "";
                if (spare != nextSpare) limits += $"  ^8(reserva {spare}% → {nextSpare}%)";
                changes.Add(ChangeColor(delta > 0) + $"{current}% → {next}%  ^xC3D5E5" + Lang.T(label) + (Lang.English ? limits.Replace("máx.","cap").Replace("reserva","overcap") : limits));
            }

            var details = result["player"].Concat(result["minion"]).Where(x => x["label"].Exists && x["value"].Exists)
                .Where(x => !x["label"].Text.Contains("Resistance"))
                .Where(x => !(dps && x["label"].Text.Contains("DPS")) && !(ehp && x["label"].Text == "Effective Hit Pool")
                    && !(life && x["label"].Text == "Life") && !(es && x["label"].Text == "Energy Shield")).ToList();
            // Deja lugar a mejoras y pérdidas, incluso cuando PoB lista muchas estadísticas.
            int remaining = Math.Max(0, 5 - changes.Count);
            bool showLoss = remaining > 0 && details.Any(x => !x["good"].True);
            var selected = details.Where(x => x["good"].True).Take(remaining - (showLoss ? 1 : 0)).ToList();
            selected.AddRange(details.Where(x => !x["good"].True).Take(remaining - selected.Count));
            foreach (var change in selected)
                changes.Add(ChangeColor(change["good"].True) + change["value"].Text + "  ^xC3D5E5" + HighlightName(change["label"].Text));

            if (changes.Count == 0) body.Children.Add(Summary("^8" + Lang.T("Sin cambios destacados"), 14));
            else foreach (var change in changes) body.Children.Add(Summary(change, 15));
        }

        static string Signed(double value) => value.ToString("+0.#;-0.#;0", System.Globalization.CultureInfo.InvariantCulture);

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
            body.LayoutTransform = Transform.Identity;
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
                if (i == 1 && copied != null)
                {
                    double scale = Math.Min((area.Bottom-area.Top-16d)/Math.Max(1,r.Bottom-r.Top),(area.Right-area.Left-16d)/Math.Max(1,r.Right-r.Left));
                    if (scale < 1) { body.LayoutTransform = new ScaleTransform(scale,scale); UpdateLayout(); Native.GetWindowRect(h,out r); }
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
