using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace PobOverlay
{
    static class Art
    {
        static readonly Dictionary<string, ImageBrush> cache = new Dictionary<string, ImageBrush>();
        public static ImageBrush Paint(string name)
        {
            if (cache.TryGetValue(name, out var brush)) return brush;
            using (var stream = typeof(Art).Assembly.GetManifestResourceStream("art." + name + ".png"))
            {
                if (stream == null) return null;
                var image = BitmapFrame.Create(stream, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
                image.Freeze();
                brush = new ImageBrush(image) { Stretch = Stretch.Fill };
                brush.Freeze();
                cache.Add(name, brush);
                return brush;
            }
        }

        static Brush Tab(bool active, bool light)
        {
            var shape = Geometry.Parse("M0,31 L8,6 Q10,1 14,1 L98,1 Q102,1 104,6 L112,31 Z");
            var fill = Paint(active ? "marketbrowsertabactive" : "marketbrowsertabinactive").Clone();
            fill.Viewbox = new Rect(.10,.10,.80,.86);
            Brush face = light ? (active ? Brushes.White : Brushes.WhiteSmoke) : (Brush)fill;
            var edge = new SolidColorBrush(ParseEdge(active, light));
            var drawing = new GeometryDrawing(face, new Pen(edge, .8), shape);
            var result = new DrawingBrush(drawing) { Stretch = Stretch.Fill };
            result.Freeze();
            return result;
        }

        static Color ParseEdge(bool active, bool light) => light ? Color.FromRgb(155,140,119) :
            active ? Color.FromRgb(147,118,72) : Color.FromRgb(66,57,46);

        public static void Theme(ResourceDictionary r, bool light)
        {
            r["Close"] = Paint("buttonclosenormal");
            r["CloseHover"] = Paint("buttonclosehover");
            r["CloseDown"] = Paint("buttonclosedown");
            r["Active"] = Tab(true, light);
            r["Idle"] = Tab(false, light);
            r["Gold"] = new SolidColorBrush(light ? Color.FromRgb(104,69,23) : Color.FromRgb(224,196,137));
            r["Edge"] = new SolidColorBrush(light ? Color.FromRgb(112,94,69) : Color.FromRgb(141,114,69));
            foreach (var pair in new[] { "Metal:metalnormal", "MetalOver:metalhover", "MetalDown:metalpressed",
                "Square:squarenormal", "SquareOver:squarehover", "SquareDown:squarepressed",
                "Rail:marketbrowsermainsearchbotbg",
                "Tray:marketbrowsermainsearchtopbg", "SearchField:marketbrowsermainsearchbar", "Filter:marketbrowserfilterlongbg", "Band:marketbrowsersubtitlebg" })
            {
                var parts = pair.Split(':');
                r[parts[0]] = light ? r[parts[0].EndsWith("Over") || parts[0].EndsWith("Down") ? "Line" : "Raised"] : Paint(parts[1]);
            }
        }

        public static void Key(Button button, string name)
        {
            if (name != null) button.Content = new Image { Source = Paint(name).ImageSource, Width = 19, Height = 19, Stretch = Stretch.Uniform };
            button.Padding = new Thickness(5);
            button.BorderThickness = new Thickness(0);
            button.Res(Control.BackgroundProperty, "Square");
            button.Template = Ui.Flat("SquareOver", "SquareDown");
        }
    }
}
