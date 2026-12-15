using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;

namespace PobOverlay
{
    /// <summary>Colores y piezas de interfaz. Dos temas, sin animaciones.</summary>
    static class Ui
    {
        // Bg y Raised llevan transparencia (ver Apply); el resto es opaco, para que el texto se lea siempre.
        static readonly string[] keys =
        {
            "Line", "Text", "Soft", "Ink", "Good", "Bad", "Normal", "Magic", "Rare", "Unique",
            "Life", "Mana", "Shield", "Spirit", "Fire", "Cold", "Lightning", "Chaos", "Physical", "Strength", "Dexterity", "Intelligence", "Armour", "Evasion", "Minion", "Critical",
        };
        static readonly string[] dark =
        {
            "#504535", "#EFE6D1", "#C6BBA5", "#080B0B", "#7FD39A", "#F08478", "#ECEBE7", "#8FA6E8", "#E3D27A", "#D99A5B",
            "#E86A6E", "#6C9BF5", "#86D8F2", "#66D3B5", "#F08A52", "#7BBEF5", "#F0D255", "#D97BCE", "#CDBB9E", "#E77C74", "#84CC7E", "#86A5F5", "#CFAE80", "#84CC7E", "#AFCF82", "#F2BC55",
        };
        // Todos con contraste de al menos 4,5:1 sobre el fondo claro y sobre los bloques blancos.
        static readonly string[] light =
        {
            "#BFC3C8", "#171B20", "#484F59", "#F7F6F2", "#1F7A3F", "#B3362B", "#1B1C1E", "#3A54A8", "#7A6200", "#95500F",
            "#B42A31", "#2B5BC4", "#0E6F8C", "#0B7A62", "#B8501A", "#1F6FB0", "#7F6A00", "#A2379A", "#6E5A38", "#B03A32", "#2E7A2A", "#3B54B8", "#7E5C1E", "#2E7A2A", "#4F7418", "#8F5E00",
        };

        public static readonly FontFamily Heading = new FontFamily(new Uri("pack://application:,,,/"), "./Fonts/#FrizQuadrataITC");
        public static readonly FontFamily Reading = new FontFamily(new Uri("pack://application:,,,/"), "./Fonts/#Fontin");

        public static Button Menu(string value, string[] labels, Action<int> choose)
        {
            Button button = null;
            button = Button("", () =>
            {
                var list = new StackPanel();
                var popup = new Popup { PlacementTarget = button, Placement = PlacementMode.Bottom, StaysOpen = false,
                    Child = Frame(new Border { Child = new ScrollViewer { Content = list, MaxHeight = 280, VerticalScrollBarVisibility = ScrollBarVisibility.Auto }, Padding = new Thickness(2), MinWidth = button.ActualWidth }.Res(Border.BackgroundProperty, "Raised")) };
                for (int i = 0; i < labels.Length; i++)
                {
                    int index = i;
                    var option = Button(labels[i], () => { popup.IsOpen = false; choose(index); });
                    option.HorizontalContentAlignment = HorizontalAlignment.Left;
                    option.FontFamily = Reading;
                    list.Children.Add(option);
                }
                popup.IsOpen = true;
            });
            var label = Text(value, "Text", 13);
            label.FontFamily = Heading;
            label.TextWrapping = TextWrapping.NoWrap;
            label.TextTrimming = TextTrimming.CharacterEllipsis;
            var arrow = Text("▼", "Gold", 12);
            arrow.FontFamily = Reading;
            button.Content = Row(label, arrow);
            button.HorizontalContentAlignment = HorizontalAlignment.Stretch;
            button.Padding = new Thickness(7, 2, 7, 2);
            button.MinHeight = 31;
            System.Windows.Automation.AutomationProperties.SetName(button, Lang.T(value));
            return button;
        }

        public const double DockWidth = 40, DockHeight = 154;

        const string xmlns = "xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'";

        const string scrollBar = "<Style " + xmlns + @" TargetType='ScrollBar'>
<Setter Property='Width' Value='8'/><Setter Property='MinWidth' Value='8'/><Setter Property='Template'><Setter.Value><ControlTemplate TargetType='ScrollBar'>
<Track x:Name='PART_Track' IsDirectionReversed='True'>
<Track.DecreaseRepeatButton><RepeatButton Command='ScrollBar.PageUpCommand' Opacity='0' Focusable='False'/></Track.DecreaseRepeatButton>
<Track.IncreaseRepeatButton><RepeatButton Command='ScrollBar.PageDownCommand' Opacity='0' Focusable='False'/></Track.IncreaseRepeatButton>
<Track.Thumb><Thumb><Thumb.Template><ControlTemplate TargetType='Thumb'><Border CornerRadius='3' Margin='1,0,2,0' Background='{DynamicResource Soft}' Opacity='0.55'/></ControlTemplate></Thumb.Template></Thumb></Track.Thumb>
</Track></ControlTemplate></Setter.Value></Setter></Style>";

        const string checkBox = "<Style " + xmlns + @" TargetType='CheckBox'>
<Setter Property='FocusVisualStyle' Value='{x:Null}'/><Setter Property='Cursor' Value='Hand'/><Setter Property='Template'><Setter.Value><ControlTemplate TargetType='CheckBox'>
<Grid Background='Transparent'><Grid.ColumnDefinitions><ColumnDefinition Width='Auto'/><ColumnDefinition Width='*'/></Grid.ColumnDefinitions>
<Border x:Name='box' Width='16' Height='16' CornerRadius='3' BorderThickness='1' BorderBrush='{DynamicResource Soft}' Background='{DynamicResource Raised}' VerticalAlignment='{TemplateBinding VerticalContentAlignment}' Margin='0,1,8,0'>
<Path x:Name='tick' Data='M3,8 L6.5,11.5 L13,4.5' Stroke='{DynamicResource Text}' StrokeThickness='2' Visibility='Collapsed'/></Border>
<ContentPresenter Grid.Column='1' VerticalAlignment='{TemplateBinding VerticalContentAlignment}'/></Grid>
<ControlTemplate.Triggers>
<Trigger Property='IsChecked' Value='True'><Setter TargetName='tick' Property='Visibility' Value='Visible'/><Setter TargetName='box' Property='BorderBrush' Value='{DynamicResource Text}'/></Trigger>
<Trigger Property='IsMouseOver' Value='True'><Setter TargetName='box' Property='BorderBrush' Value='{DynamicResource Text}'/></Trigger>
<Trigger Property='IsKeyboardFocused' Value='True'><Setter TargetName='box' Property='BorderThickness' Value='2'/><Setter TargetName='box' Property='BorderBrush' Value='{DynamicResource Text}'/></Trigger>
</ControlTemplate.Triggers></ControlTemplate></Setter.Value></Setter></Style>";

        const string textBox = "<Style " + xmlns + @" TargetType='TextBox'>
<Setter Property='FocusVisualStyle' Value='{x:Null}'/><Setter Property='Template'><Setter.Value><ControlTemplate TargetType='TextBox'>
<Border x:Name='b' Background='{TemplateBinding Background}' BorderBrush='{TemplateBinding BorderBrush}' BorderThickness='{TemplateBinding BorderThickness}' CornerRadius='3'>
<ScrollViewer x:Name='PART_ContentHost' Margin='{TemplateBinding Padding}' VerticalScrollBarVisibility='Disabled' HorizontalScrollBarVisibility='Disabled'/></Border>
<ControlTemplate.Triggers><Trigger Property='IsKeyboardFocused' Value='True'><Setter TargetName='b' Property='BorderBrush' Value='{DynamicResource Text}'/></Trigger></ControlTemplate.Triggers>
</ControlTemplate></Setter.Value></Setter></Style>";

        static Color Parse(string s) => (Color)ColorConverter.ConvertFromString(s);

        static SolidColorBrush Brush(Color c)
        {
            var b = new SolidColorBrush(c);
            b.Freeze();
            return b;
        }

        /// <summary>Opacidad de 50 a 100: solo el fondo se vuelve translúcido. Los bloques con contenido quedan más opacos.</summary>
        public static void Apply(string theme, int opacity = 84)
        {
            var light = false;
            var c = light ? Ui.light : dark;
            var res = Application.Current.Resources;
            for (int i = 0; i < keys.Length; i++) res[keys[i]] = Brush(Parse(c[i]));
            double o = Math.Max(50, Math.Min(100, opacity)) / 100.0;
            var bg = Parse(light ? "#F7F6F2" : "#080B0B");
            var raised = Parse(light ? "#FFFFFF" : "#141311");
            bg.A = (byte)Math.Round(255 * o);
            raised.A = (byte)Math.Round(255 * Math.Min(1, o + (1 - o) * 0.74));
            res["Bg"] = Brush(bg);
            res["Raised"] = Brush(raised);
            Art.Theme(res, light);
            if (theme == "classic")
            {
                res["Bg"] = Brush(Color.FromArgb(bg.A, 6, 8, 11));
                res["Raised"] = Brush(Parse("#101318"));
                res["Line"] = Brush(Parse("#31343A"));
                res["Text"] = Brush(Parse("#E8E8E4"));
                res["Soft"] = Brush(Parse("#B1B4B9"));
                res["Gold"] = Brush(Parse("#E0CEAA"));
                foreach (string key in new[] { "Filter", "Tray", "Rail", "SearchField", "Idle" })
                    res[key] = Brush(Parse("#0B0E12"));
                foreach (string key in new[] { "Metal", "Square", "Band", "Active" })
                    res[key] = Brush(Parse("#24272C"));
                foreach (string key in new[] { "SquareOver", "MetalOver" }) res[key] = Brush(Parse("#43474A"));
                foreach (string key in new[] { "MetalDown", "SquareDown" }) res[key] = res["Bg"];
            }
            res["Hover"] = Brush(Parse(theme == "classic" ? "#282C30" : "#27231C"));
            if (!res.Contains(typeof(ScrollBar)))
            {
                res[typeof(ScrollBar)] = (Style)XamlReader.Parse(scrollBar);
                res[typeof(CheckBox)] = (Style)XamlReader.Parse(checkBox);
                res[typeof(TextBox)] = (Style)XamlReader.Parse(textBox);
            }
        }

        public static T Res<T>(this T e, DependencyProperty p, string key) where T : FrameworkElement { e.SetResourceReference(p, key); return e; }

        public static TextBlock Text(string s, string color = "Text", double size = 12.5, bool bold = false) =>
            new TextBlock { Text = Lang.T(s), FontSize = Math.Max(12, size), FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal, TextWrapping = TextWrapping.Wrap }.Res(TextBlock.ForegroundProperty, color);

        public static string Rarity(string r) => r == "MAGIC" ? "Magic" : r == "RARE" ? "Rare" : r == "UNIQUE" || r == "RELIC" ? "Unique" : "Normal";

        /// <summary>Un estado: punto de color y su nombre. El color nunca va solo.</summary>
        public static FrameworkElement Dot(string color, string name)
        {
            var dot = new Border { Width = 8, Height = 8, CornerRadius = new CornerRadius(4), Margin = new Thickness(0, 5, 7, 0), VerticalAlignment = VerticalAlignment.Top }.Res(Border.BackgroundProperty, color);
            var p = new StackPanel { Orientation = Orientation.Horizontal };
            p.Children.Add(dot);
            p.Children.Add(Text(name));
            return p;
        }

        public static Border Rule(double margin = 8) => new Border { Height = 1, Margin = new Thickness(0, margin, 0, margin) }.Res(Border.BackgroundProperty, "Line");

        public static Grid Row(FrameworkElement left, FrameworkElement right)
        {
            var g = new Grid { Margin = new Thickness(0, 1.5, 0, 1.5) };
            g.ColumnDefinitions.Add(new ColumnDefinition());
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.Children.Add(left);
            Grid.SetColumn(right, 1);
            right.Margin = new Thickness(12, 0, 0, 0);
            right.VerticalAlignment = VerticalAlignment.Top;
            g.Children.Add(right);
            return g;
        }

        /// <summary>Un icono a la izquierda y el contenido centrado en vertical a su lado. Sin icono (apagado o desconocido), solo el contenido.</summary>
        public static FrameworkElement Beside(FrameworkElement icon, FrameworkElement content, double gap = 8)
        {
            if (icon == null) return content;
            var g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.ColumnDefinitions.Add(new ColumnDefinition());
            icon.Margin = new Thickness(0, 0, gap, 0);
            content.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(content, 1);
            g.Children.Add(icon);
            g.Children.Add(content);
            return g;
        }

        /// <summary>Bloque levantado: agrupa contenido sobre un fondo más opaco que el de la ventana.</summary>
        public static Border Card(UIElement child, double bottom = 8, double pad = 10)
        {
            var b = new Border { Child = child, Padding = new Thickness(pad, pad - 2, pad, pad - 2), Margin = new Thickness(0, 0, 0, bottom), CornerRadius = new CornerRadius(1), BorderThickness = new Thickness(1) };
            return b.Res(Border.BackgroundProperty, "Raised").Res(Border.BorderBrushProperty, "Line");
        }

        public static TextBlock Title(string s, string color = "Soft")
        {
            var t = Text(s, color == "Soft" ? "Gold" : color, 14);
            t.FontFamily = Heading;
            t.Margin = new Thickness(0, 0, 0, 4);
            return t;
        }

        /// <summary>Botón plano: responde al mouse y al teclado.</summary>
        public static Button Button(string label, Action click, bool quiet = false) => Make(label, click, quiet ? "Soft" : "Text", quiet ? "Bg" : "Filter", quiet, quiet ? "Line" : "Band");

        /// <summary>Botón de un solo icono (Segoe MDL2 Assets, viene con Windows 10). Siempre con ToolTip.</summary>
        public static Button Search(Action click, string tip) => Icon("\uE721", tip, click);

        public static Button Icon(string glyph, string tip, Action click)
        {
            var b = Make(glyph, click, "Soft", "Bg", true, "Line");
            b.FontFamily = new FontFamily("Segoe MDL2 Assets");
            b.FontSize = 14;
            b.MinWidth = b.MinHeight = 28;
            b.Padding = new Thickness(4);
            b.HorizontalContentAlignment = HorizontalAlignment.Center;
            Art.Key(b, null);
            b.ToolTip = Lang.T(tip);
            System.Windows.Automation.AutomationProperties.SetName(b, Lang.T(tip));
            return b;
        }

        /// <summary>La acción principal de una vista.</summary>
        public static Button Primary(string label, Action click) { var b = Make(label, click, "Text", "Metal", false, "MetalOver"); b.BorderThickness = new Thickness(0); b.MinHeight = 31; b.FontFamily = Heading; b.FontWeight = FontWeights.Normal; b.FontSize = 14; return b; }

        /// <summary>Opción que se prende y se apaga, dentro de un grupo.</summary>
        public static Button Chip(string label, bool on, Action click)
        {
            var b = Make(label, click, on ? "Gold" : "Soft", on ? "Hover" : "Bg", false, "Hover");
            b.Padding = new Thickness(10,5,10,5);
            b.Margin = new Thickness(0,0,3,3);
            b.MinHeight = 29;
            b.FontSize = 13;
            b.BorderThickness = new Thickness(0,0,0,on ? 2 : 1);
            b.Res(Control.BorderBrushProperty, on ? "Edge" : "Line");
            return b;
        }

        public static FrameworkElement Switch(string title, bool on, Action<bool> apply)
        {
            var b = Button("", () => apply(!on), true);
            var label = Text(title, "Text", 13);
            label.VerticalAlignment = VerticalAlignment.Center;
            var track = new Border { Width = 38, Height = 19, CornerRadius = new CornerRadius(10), Padding = new Thickness(3) }
                .Res(Border.BackgroundProperty, on ? "Edge" : "Line");
            track.Child = new Border { Width = 13, Height = 13, CornerRadius = new CornerRadius(7),
                HorizontalAlignment = on ? HorizontalAlignment.Right : HorizontalAlignment.Left }.Res(Border.BackgroundProperty, on ? "Text" : "Soft");
            b.Content = Row(label,track);
            b.HorizontalContentAlignment = HorizontalAlignment.Stretch;
            b.Padding = new Thickness(2,4,2,4);
            System.Windows.Automation.AutomationProperties.SetName(b, Lang.T(title));
            System.Windows.Automation.AutomationProperties.SetItemStatus(b, Lang.T(on ? "Activado" : "Desactivado"));
            return b;
        }

        static Button Make(string label, Action click, string fore, string back, bool quiet, string hover)
        {
            var b = new Button { HorizontalContentAlignment = HorizontalAlignment.Center, Content = Lang.T(label), FontSize = 12.5, Padding = new Thickness(10, 5, 10, 5), Cursor = Cursors.Hand, Template = Flat(hover), BorderThickness = new Thickness(1), FocusVisualStyle = null };
            b.Res(Control.ForegroundProperty, fore);
            if (quiet) b.Background = Brushes.Transparent; else b.Res(Control.BackgroundProperty, back);
            if (quiet) b.BorderBrush = Brushes.Transparent; else b.Res(Control.BorderBrushProperty, "Line");
            b.Click += (s, e) => click();
            return b;
        }

        internal static ControlTemplate Flat(string hoverKey, string down = null)
        {
            var t = new ControlTemplate(typeof(Button));
            var border = new FrameworkElementFactory(typeof(Border), "b");
            border.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Control.BackgroundProperty));
            border.SetValue(Border.BorderBrushProperty, new TemplateBindingExtension(Control.BorderBrushProperty));
            border.SetValue(Border.BorderThicknessProperty, new TemplateBindingExtension(Control.BorderThicknessProperty));
            border.SetValue(Border.PaddingProperty, new TemplateBindingExtension(Control.PaddingProperty));
            border.SetValue(Border.CornerRadiusProperty, new CornerRadius(1));
            var content = new FrameworkElementFactory(typeof(ContentPresenter));
            content.SetValue(FrameworkElement.HorizontalAlignmentProperty, new TemplateBindingExtension(Control.HorizontalContentAlignmentProperty));
            content.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            border.AppendChild(content);
            t.VisualTree = border;
            var over = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
            over.Setters.Add(new Setter(Border.BackgroundProperty, new DynamicResourceExtension(hoverKey), "b"));
            t.Triggers.Add(over);
            var pressed = new Trigger { Property = ButtonBase.IsPressedProperty, Value = true };
            pressed.Setters.Add(new Setter(Border.BackgroundProperty, new DynamicResourceExtension(down ?? (hoverKey == "MetalOver" ? "MetalDown" : "Line")), "b"));
            pressed.Setters.Add(new Setter(Border.BorderBrushProperty, new DynamicResourceExtension("Edge"), "b"));
            t.Triggers.Add(pressed);
            // El foco del teclado se ve como un borde claro, además del fondo.
            var focus = new Trigger { Property = UIElement.IsKeyboardFocusedProperty, Value = true };
            focus.Setters.Add(new Setter(Border.BackgroundProperty, new DynamicResourceExtension(hoverKey), "b"));
            focus.Setters.Add(new Setter(Border.BorderBrushProperty, new DynamicResourceExtension("Text"), "b"));
            t.Triggers.Add(focus);
            var off = new Trigger { Property = UIElement.IsEnabledProperty, Value = false };
            off.Setters.Add(new Setter(UIElement.OpacityProperty, 0.5));
            t.Triggers.Add(off);
            return t;
        }

        public static TextBox Box(string value, double width = 0, double size = 12.5)
        {
            var i = new TextBox { Text = value ?? "", FontSize = size, Padding = new Thickness(6, 3, 6, 3), BorderThickness = new Thickness(0,0,0,1), VerticalContentAlignment = VerticalAlignment.Center };
            if (width > 0) i.Width = width;
            i.Res(Control.BackgroundProperty, "Bg").Res(Control.ForegroundProperty, "Text").Res(Control.BorderBrushProperty, "Line").Res(TextBox.CaretBrushProperty, "Text");
            i.SelectionBrush = new SolidColorBrush(Color.FromArgb(150, 108, 155, 245));
            return i;
        }

        /// <summary>Campo de entrada con un límite.</summary>
        public static Grid Limit(TextBox box, string placeholder)
        {
            var grid = new Grid { Margin = new Thickness(3, 0, 0, 0) };
            var hint = Text(placeholder, "Soft", 12);
            hint.HorizontalAlignment = HorizontalAlignment.Center;
            hint.VerticalAlignment = VerticalAlignment.Center;
            hint.IsHitTestVisible = false;
            hint.Opacity = .74;
            box.Margin = new Thickness(0);
            box.TextAlignment = TextAlignment.Center;
            box.Res(Control.BorderBrushProperty, "Line");
            box.Res(Control.BackgroundProperty, "Bg");
            box.MinHeight = 27;
            void Update() => hint.Visibility = string.IsNullOrEmpty(box.Text) && !box.IsKeyboardFocused ? Visibility.Visible : Visibility.Collapsed;
            box.TextChanged += (s,e) => Update();
            box.IsKeyboardFocusedChanged += (s,e) => Update();
            Update();
            grid.Children.Add(box);
            grid.Children.Add(hint);
            return grid;
        }

        public static UIElement Search(TextBox box, string hint = null, bool tray = true)
        {
            var glass = Text("\uE721", "Soft", 12.5);
            glass.FontFamily = new FontFamily("Segoe MDL2 Assets");
            glass.IsHitTestVisible = false;
            glass.HorizontalAlignment = HorizontalAlignment.Left;
            glass.VerticalAlignment = VerticalAlignment.Center;
            glass.Margin = new Thickness(13, 0, 0, 0);
            var g = new Grid { HorizontalAlignment = box.HorizontalAlignment, Margin = box.Margin };
            box.Margin = new Thickness(0);
            g.Children.Add(box);
            g.Children.Add(glass);
            if (hint != null)
            {
                var cue = Text(hint, "Soft", 15);
                cue.FontStyle = FontStyles.Italic;
                cue.IsHitTestVisible = false;
                cue.Margin = new Thickness(35,0,10,0);
                cue.VerticalAlignment = VerticalAlignment.Center;
                void Show() => cue.Visibility = box.Text.Length == 0 && !box.IsKeyboardFocusWithin ? Visibility.Visible : Visibility.Collapsed;
                box.TextChanged += (_, e) => Show();
                box.IsKeyboardFocusWithinChanged += (_, e) => {
                    Show();
                    glass.Res(TextBlock.ForegroundProperty, box.IsKeyboardFocusWithin ? "Gold" : "Soft");
                    glass.FontSize = box.IsKeyboardFocusWithin ? 15 : 12.5;
                };
                Show();
                g.Children.Add(cue);
                System.Windows.Automation.AutomationProperties.SetName(box, Lang.T(hint));
            }
            box.Background = Brushes.Transparent;
            box.SelectionBrush = new SolidColorBrush(Color.FromRgb(157,135,86));
            g.Res(Panel.BackgroundProperty, "SearchField");
            var template = new ControlTemplate(typeof(TextBox));
            var scroll = new FrameworkElementFactory(typeof(ScrollViewer), "PART_ContentHost");
            scroll.SetValue(FrameworkElement.MarginProperty, new Thickness(35,0,13,0));
            scroll.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            template.VisualTree = scroll;
            box.Template = template;
            box.Cursor = Cursors.IBeam;
            g.MouseLeftButtonDown += (_, e) => { if (!box.IsKeyboardFocusWithin) box.Focus(); };
            box.Padding = new Thickness(0);
            box.BorderThickness = new Thickness(0);
            box.MinHeight = 34; box.VerticalContentAlignment = VerticalAlignment.Center;
            if (!tray) return g;
            return new Border { Child = g, Padding = new Thickness(4), HorizontalAlignment = g.HorizontalAlignment }.Res(Border.BackgroundProperty, "Tray");
        }

        public static CheckBox Check(string label, bool on, Action<bool> changed)
        {
            var c = new CheckBox { IsChecked = on, Content = Lang.T(label), FontSize = 12.5 };
            c.Res(Control.ForegroundProperty, "Text");
            c.Click += (s, e) => changed(c.IsChecked == true);
            return c;
        }

        /// <summary>Ventana sin marco, translúcida y que no toma el foco al mostrarse. El fondo lo pone Frame.</summary>
        public static void Base(Window w)
        {
            w.WindowStyle = WindowStyle.None;
            w.AllowsTransparency = true;
            w.Background = Brushes.Transparent;
            w.ResizeMode = ResizeMode.NoResize;
            w.ShowInTaskbar = false;
            w.Topmost = true;
            w.ShowActivated = false;
            w.FontFamily = new FontFamily("Segoe UI");
            w.UseLayoutRounding = true;
            TextOptions.SetTextFormattingMode(w, TextFormattingMode.Ideal);
        }

        public static Border Frame(UIElement child, CornerRadius? corners = null)
        {
            var f = new Border { BorderThickness = new Thickness(1), Child = child, CornerRadius = corners ?? new CornerRadius(0) };
            return f.Res(Border.BackgroundProperty, "Bg").Res(Border.BorderBrushProperty, "Line");
        }
    }
}
