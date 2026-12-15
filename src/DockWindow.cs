using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shapes;

namespace PobOverlay
{
    /// <summary>Solapa pegada al borde de la pantalla donde está el juego: muestra el nivel y abre o cierra el panel. Nunca toma el foco.</summary>
    class DockWindow : Window
    {
        public static readonly (string Page, string Icon)[] Pages = new[] { (Page: "Personaje", Icon: "\uE77B"), (Page: "Tienda", Icon: "\uE7BF"),
                (Page: "Items", Icon: "\uE8B7"), (Page: "Habilidades", Icon: "\uE945"), (Page: "Comparados", Icon: "\uE8FD"),
                (Page: "Guía", Icon: "\uE736"), (Page: "Precios", Icon: "\uE8EC"), (Page: "Sesión", Icon: "\uE916"), (Page: "Ajustes", Icon: "\uE713") };
        readonly StackPanel shortcuts = new StackPanel();
        readonly TextBlock nv = Ui.Text("Nv", "Soft", 11);
        readonly Border meter=new Border { Height=3,Width=0,HorizontalAlignment=HorizontalAlignment.Left };
        readonly TextBlock clock = Ui.Text("", "Gold", 11);
        readonly TextBlock level = Ui.Text("–", "Text", 17, true);
        readonly Path mark = new Path { Data = Geometry.Parse("M7,2 L2,8 L7,14"), StrokeThickness = 2, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, StrokeLineJoin = PenLineJoin.Round, Width = 10, Height = 16, Stretch = Stretch.None, HorizontalAlignment = HorizontalAlignment.Center, RenderTransformOrigin = new Point(0.5, 0.5) };
        readonly Border frame;
        readonly StackPanel next = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 4, 0, 0) };
        bool left, open;

        /// <summary>Menos que esto (en píxeles físicos) es un clic y no un arrastre.</summary>
        const int DragStart = 5;
        Native.POINT pressed;
        int grabY;
        bool pressing, dragging;

        public event Action Clicked;
        public event Action<string> Navigate;
        /// <summary>Arrastrando: posición del cursor y cuántos píxeles hay del borde de arriba de la solapa al cursor.</summary>
        public event Action<Native.POINT, int> Dragged;
        public event Action DragEnded;

        public DockWindow()
        {
            Ui.Base(this);
            Title = "PoB Overlay: solapa";
            Width = Ui.DockWidth; Height = Ui.DockHeight;
            Left = Top = -10000;
            mark.SetResourceReference(Shape.StrokeProperty, "Gold");
            level.HorizontalAlignment = HorizontalAlignment.Center;
            level.TextAlignment = TextAlignment.Center;
            nv.Text = Lang.English ? "Lv" : "Nv";
            level.FontFamily = Ui.Heading;
            level.FontWeight = FontWeights.Normal;
            nv.HorizontalAlignment = HorizontalAlignment.Center;
            var stack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            mark.Margin = new Thickness(0, 0, 0, 5);
            stack.Children.Add(mark);
            stack.Children.Add(nv);
            stack.Children.Add(level);
            meter.Res(Border.BackgroundProperty,"Gold");
            stack.Children.Add(new Border { Width=29, Height=3,Child=meter,Margin=new Thickness(0,2,0,1) }.Res(Border.BackgroundProperty,"Line"));
            clock.Visibility=Visibility.Collapsed;
            clock.TextAlignment=TextAlignment.Center;
            clock.TextWrapping=TextWrapping.NoWrap;
            clock.Margin=new Thickness(0,2,0,2);
            stack.Children.Add(clock);
            var rule = Ui.Rule(3);
            rule.Width = 20;
            stack.Children.Add(rule);
            stack.Children.Add(shortcuts);
            stack.Children.Add(next);
            frame = Ui.Frame(stack).Res(Border.BackgroundProperty, "Raised"); // más firme que el panel: es chica y siempre se ve
            frame.Cursor = Cursors.Hand;
            frame.ToolTip = Lang.T("Clic para abrir o cerrar. Mantené apretado para moverla.");
            Content = frame;
            frame.MouseLeftButtonDown += (s, e) =>
            {
                Native.GetCursorPos(out pressed);
                Native.GetWindowRect(new WindowInteropHelper(this).Handle, out var r);
                grabY = pressed.Y - r.Top;
                pressing = true; dragging = false;
                frame.CaptureMouse();
            };
            frame.MouseMove += (s, e) =>
            {
                if (!pressing) return;
                Native.GetCursorPos(out var at);
                if (!dragging && Math.Abs(at.X - pressed.X) < DragStart && Math.Abs(at.Y - pressed.Y) < DragStart) return;
                dragging = true;
                Dragged?.Invoke(at, grabY);
            };
            frame.MouseLeftButtonUp += (s, e) =>
            {
                if (!pressing) return;
                bool moved = dragging;
                pressing = dragging = false;
                frame.ReleaseMouseCapture();
                if (moved) DragEnded?.Invoke(); else Clicked?.Invoke();
            };
            frame.LostMouseCapture += (s, e) => { if (pressing) { pressing = false; if (dragging) { dragging = false; DragEnded?.Invoke(); } } };
            Corners();
        }

        protected override void OnSourceInitialized(EventArgs e)
        {
            base.OnSourceInitialized(e);
            var h = new WindowInteropHelper(this).Handle;
            Native.SetWindowLong(h, Native.GWL_EXSTYLE, Native.GetWindowLong(h, Native.GWL_EXSTYLE) | Native.WS_EX_NOACTIVATE | Native.WS_EX_TOOLWINDOW);
        }

        public double Dpi => VisualTreeHelper.GetDpi(this).DpiScaleX;

        const double IconSize = 22, IconStep = 26;
        /// <summary>Alto que pide la solapa: más alta si muestra iconos de lo próximo que pide la guía.</summary>
        public double WantedHeight { get; private set; } = Ui.DockHeight;

        /// <summary>Iconos de lo próximo de la guía, debajo del nivel. Los que no tienen dibujo no se muestran.</summary>
        public void SetNext(List<(string Name, bool Support, int From)> list)
        {
            next.Children.Clear();
            foreach (var x in list)
            {
                var icon = Icons.Gem(x.Name, IconSize);
                if (icon == null) continue;
                // El Border transparente recibe el mouse (para el ToolTip); el clic y el arrastre suben a la solapa.
                var cell = new Border { Child = icon, Background = Brushes.Transparent, Margin = new Thickness(0, 2, 0, 2), ToolTip = x.Name + (x.Support ? " (soporte)" : "") + ", nivel " + x.From };
                next.Children.Add(cell);
            }
            ResizeDock();
        }

        public void Experience(double? xp,double? rate,bool live)
        {
            if(!xp.HasValue) {meter.Width=0;level.ToolTip=null;return;}
            int lv=LevelCurve.Level(xp.Value);
            var fraction=LevelCurve.Fraction(lv,xp.Value);
            meter.Width=29*fraction;
            level.ToolTip=(live?"≈ ":"")+(100*fraction).ToString("0.0")+"%  ·  "+LevelCurve.Eta(xp.Value,rate);
        }

        public bool ShowClock(string value)
        {
            var visible=value==null?Visibility.Collapsed:Visibility.Visible;
            if(clock.Text!=(value??"")) clock.Text=value??"";
            if(clock.Visibility==visible) return false;
            clock.Visibility=visible;ResizeDock();return true;
        }

        void ResizeDock()
        {
            WantedHeight = Ui.DockHeight + 6 + (clock.Visibility==Visibility.Visible ? 20 : 0) + (shortcuts.Children.Count - 2) * 30 + next.Children.Count * IconStep;
            Height = WantedHeight;
        }

        public void SetShortcuts(List<string> enabled)
        {
            shortcuts.Children.Clear();
            foreach (var item in Pages)
            {
                if (!enabled.Contains(item.Page)) continue;
                var button = Ui.Icon(item.Icon, item.Page, () => Navigate?.Invoke(item.Page));
                button.Width = button.Height = 30;
                button.Tag = item.Page;
                button.Focusable = false;
                button.HorizontalAlignment = HorizontalAlignment.Center;
                shortcuts.Children.Add(button);
            }
            ResizeDock();
        }

        public void Highlight(string current)
        {
            string unit = Lang.English ? "Lv" : "Nv";
            if (nv.Text != unit) nv.Text = unit;
            foreach (Button b in shortcuts.Children)
            {
                var page = (string)b.Tag;
                bool active = page == current;
                if ((b.Opacity == 1) != active || b.FontSize == 14)
                {
                    b.Opacity = active ? 1 : .78;
                    b.FontSize = active ? 17 : 13;
                    b.SetResourceReference(Control.ForegroundProperty, active ? "Gold" : "Soft");
                }
                var tip = Lang.T(page == "Personaje" ? "Perfil" : page);
                if (!Equals(b.ToolTip, tip)) b.ToolTip = tip;
            }
        }

        public void SetLevel(int n) => level.Text = n > 0 ? n.ToString() : "–";

        /// <summary>El borde pegado al juego va recto; el de adentro, redondeado.</summary>
        public void SetSide(bool onLeftEdge, bool panelOpen)
        {
            left = onLeftEdge; open = panelOpen;
            Corners();
        }

        void Corners()
        {
            frame.CornerRadius = left ? new CornerRadius(0, 6, 6, 0) : new CornerRadius(6, 0, 0, 6);
            frame.BorderThickness = left ? new Thickness(0, 1, 1, 1) : new Thickness(1, 1, 0, 1); // sin borde del lado pegado a la pantalla
            // La flecha apunta hacia donde se abre el panel, y al revés cuando ya está abierto.
            bool pointsLeft = left ? open : !open;
            mark.SetResourceReference(Shape.StrokeProperty, open ? "Good" : "Text");
            mark.RenderTransform = new ScaleTransform(pointsLeft ? 1 : -1, 1);
        }

        public void Put(Native.RECT r)
        {
            var h = new WindowInteropHelper(this).EnsureHandle();
            Native.SetWindowPos(h, Native.TopMost, r.Left, r.Top, r.Right - r.Left, r.Bottom - r.Top, Native.SWP_NOACTIVATE);
        }
    }
}
