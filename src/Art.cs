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

        public static void Theme(ResourceDictionary r, bool light)
        {
            r["Gold"] = new SolidColorBrush(light ? Color.FromRgb(104,69,23) : Color.FromRgb(224,196,137));
            r["Edge"] = new SolidColorBrush(light ? Color.FromRgb(112,94,69) : Color.FromRgb(141,114,69));
            foreach (var pair in new[] { "Metal:metalnormal", "MetalOver:metalhover", "MetalDown:metalpressed",
                "Square:squarenormal", "SquareOver:squarehover", "SquareDown:squarepressed",
                "Active:marketbrowsertabactive", "Idle:marketbrowsertabinactive", "Rail:marketbrowsermainsearchbotbg",
                "Filter:marketbrowserfilterlongbg", "Band:marketbrowsersubtitlebg" })
            {
                var parts = pair.Split(':');
                r[parts[0]] = light ? r[parts[0].EndsWith("Over") || parts[0].EndsWith("Down") ? "Line" : "Raised"] : Paint(parts[1]);
            }
        }

        public static void Key(Button button, string name)
        {
            button.Content = new Image { Source = Paint(name).ImageSource, Width = 19, Height = 19, Stretch = Stretch.Uniform };
            button.Padding = new Thickness(5);
            button.BorderThickness = new Thickness(0);
            button.Res(Control.BackgroundProperty, "Square");
            button.Template = Ui.Flat("SquareOver", "SquareDown");
        }
    }
}
