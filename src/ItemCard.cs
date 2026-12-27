using System;
using System.Linq;
using System.Collections.Generic;
using System.Globalization;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Documents;

namespace PobOverlay
{
    static class ItemCard
    {
        static readonly Regex Split = new Regex(@"(?m)^-{6,}\s*$");
        static readonly Regex Numbers = new Regex(@"\d+(?:\.\d+)?");
        static Color Tint(string hex) => (Color)ColorConverter.ConvertFromString("#" + hex);
        public static Color ColorOf(string kind) => Tint(kind switch {
            "rare" => "FFDF68", "magic" => "879FFF", "unique" => "FC822E",
            "foil" => "7DDFCC", "gem" => "48DCCA", "currency" => "B7D9EC", _ => "D5D4CD" });
        public static string Kind(string rarity) => rarity.ToLowerInvariant() switch {
            "unique" => "unique", "rare" => "rare", "magic" => "magic", "relic" => "foil",
            "gem" => "gem", "currency" => "currency", _ => "white" };
        public static FrameworkElement Title(IEnumerable<string> names, string kind)
        {
            var rows = names.Where(n => !string.IsNullOrWhiteSpace(n)).ToArray();
            var style = kind;
            if (rows.Length == 1 && (kind == "unique" || kind == "rare" || kind == "foil")) style += "singleline";
            if (rows.Length > 1 && kind == "magic") style = "doublemagic";
            var key = "itemsheader" + style;
            var grid = new Grid { MinHeight = rows.Length > 1 ? 54 : 36, Margin = new Thickness(-12,-10,-12,4) };
            var frame = new DockPanel();
            foreach (var side in new[] { "left","right","middle" })
            {
                var paint = Art.Paint(key + side).Clone();
                var bitmap = (System.Windows.Media.Imaging.BitmapSource)paint.ImageSource;
                paint.ViewboxUnits = BrushMappingMode.Absolute;
                paint.Viewbox = new Rect(0,0,bitmap.Width*(bitmap.PixelWidth-9)/bitmap.PixelWidth,bitmap.Height*(bitmap.PixelHeight == 64 ? 55 : 88)/bitmap.PixelHeight);
                if (side == "middle")
                {
                    paint.TileMode = TileMode.Tile;
                    paint.ViewportUnits = BrushMappingMode.Absolute;
                    paint.Viewport = new Rect(0,0,grid.MinHeight,grid.MinHeight);
                }
                var part = new Border { Background = paint };
                if (side != "middle") { part.Width = rows.Length > 1 ? 48 : 35; DockPanel.SetDock(part, side == "left" ? Dock.Left : Dock.Right); }
                frame.Children.Add(part);
            }
            grid.Children.Add(frame);
            var stack = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(rows.Length > 1 ? 50 : 38,4,rows.Length > 1 ? 50 : 38,5) };
            foreach (var line in rows)
            {
                var title = Label("",ColorOf(kind),19);
                foreach (Match segment in Regex.Matches(line, @"[a-z]+|[^a-z]+"))
                    title.Inlines.Add(new Run(segment.Value.ToUpperInvariant()) { FontSize = char.IsLower(segment.Value[0]) ? 15 : 19 });
                stack.Children.Add(title);
            }
            grid.SizeChanged += (_,e) => {
                var center = (ImageBrush)((Border)frame.Children[2]).Background;
                center.Viewport = new Rect(0,0,grid.MinHeight,Math.Max(1,e.NewSize.Height));
            };
            grid.Children.Add(stack);
            return grid;
        }
        static TextBlock Label(string text, Color color, double size = 15) => new TextBlock {
            Text = text, FontFamily = Ui.Heading, FontSize = size, Foreground = new SolidColorBrush(color),
            TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap, MaxWidth = 475, Margin = new Thickness(0,1,0,1) };
        public static Border Rule(Color color)
        {
            var clear = Color.FromArgb(0,color.R,color.G,color.B);
            var fade = new LinearGradientBrush(clear,clear,0);
            fade.GradientStops.Add(new GradientStop(color,.5));
            return new Border { Height = 1.5, Background = fade, Margin = new Thickness(20,4,20,4), Opacity = .68 };
        }
        public static Color Draw(StackPanel body, string text)
        {
            var raw = text.Replace("\r","").Trim();
            var sections = Split.Split(raw);
            string[] Rows(string section) => section.Split(new[]{'\n'},StringSplitOptions.RemoveEmptyEntries).Select(x=>x.Trim()).Where(x=>x.Length>0).ToArray();
            var item = ItemText.Parse(raw);
            var kind = Kind(item.Rarity);
            var tint = ColorOf(kind);
            var names = GameText.TitleOf(text) ?? Rows(sections[0]).Skip(2).Take(2).ToArray();
            body.Children.Add(Title(names.Length == 0 ? new[]{item.Class} : names,kind));
            return tint;
        }
        // Compare only matching modifier sets and similar rolls from this session.
        public static string Reference(string text, IEnumerable<Compared> history, string league)
        {
            var item = ItemText.Parse(text);
            if (item.Rarity != "Normal" && item.Rarity != "Rare" && item.Rarity != "Magic") return null;
            string[] Parts(string t) => Split.Split(t.Replace("\r",""));
            var parts = Parts(text);
            if (parts.Length < 3 || text.Contains("Unidentified")) return null;
            string Base(string[] p) => p[0].Trim().Split('\n').Last().Trim();
            string Stats(string[] p) => string.Join("\n",p.Skip(1).SelectMany(x=>x.Split('\n')).Select(x=>x.Trim()).Where(x=>x!="" && !x.StartsWith("Note:")).OrderBy(x=>Numbers.Replace(x,"#"),StringComparer.Ordinal));
            if (item.Rarity == "Normal")
            {
                var exact = history.FirstOrDefault(h=>h.Text == text && h.League == league);
                if (exact != null && decimal.TryParse(exact.Price?.Replace(',','.'),NumberStyles.AllowDecimalPoint,CultureInfo.InvariantCulture,out var amount) && amount > 0)
                    return (Lang.English ? "Recorded" : "Registrado") + "  " + amount + " " + exact.Currency;
            }
            var stats = Stats(parts);
            double[] Rolls(string s) => Numbers.Matches(s).Cast<Match>().Select(m=>double.Parse(m.Value,CultureInfo.InvariantCulture)).ToArray();
            var rolls = Rolls(stats);
            if (item.Rarity != "Normal" && rolls.Length < 3) return null;
            var entries = new List<(string currency,double price)>();
            foreach (var h in history.Where(h=>h.Text != text && h.League == league && h.Rarity == item.Rarity.ToUpperInvariant() && !string.IsNullOrEmpty(h.Price)))
            {
                var p = Parts(h.Text);
                if (Base(parts) != Base(p) || ItemText.Parse(h.Text).Class != item.Class) continue;
                var other = Stats(p);
                if (Numbers.Replace(stats,"#") != Numbers.Replace(other,"#")) continue;
                if (!rolls.Zip(Rolls(other),(a,b)=>Math.Abs(a-b)<=a*.15).All(v=>v)) continue;
                if (double.TryParse(h.Price.Replace(',','.'),NumberStyles.AllowDecimalPoint,CultureInfo.InvariantCulture,out var price) && price > 0)
                    entries.Add((h.Currency,price));
            }
            var group = entries.GroupBy(e=>e.currency).OrderByDescending(g=>g.Count()).FirstOrDefault();
            if (group == null || group.Count()<3) return null;
            var values = group.Select(e=>e.price).OrderBy(x=>x).ToArray();
            var median = (values[(values.Length-1)/2]+values[values.Length/2])/2;
            return (Lang.English ? "Your records" : "Tus registros") + " ("+values.Length+")  ≈ "+median.ToString("0.##")+" "+group.Key;
        }
    }
}
