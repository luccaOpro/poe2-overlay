using System;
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
        readonly TextBlock level = Ui.Text("–", "Text", 17, true);
        readonly Path mark = new Path { Data = Geometry.Parse("M7,2 L2,8 L7,14"), StrokeThickness = 2, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, StrokeLineJoin = PenLineJoin.Round, Width = 10, Height = 16, Stretch = Stretch.None, HorizontalAlignment = HorizontalAlignment.Center, RenderTransformOrigin = new Point(0.5, 0.5) };
        readonly Border frame;
        bool left, open;

        /// <summary>Menos que esto (en píxeles físicos) es un clic y no un arrastre.</summary>
        const int DragStart = 5;
        Native.POINT pressed;
        int grabY;
        bool pressing, dragging;

        public event Action Clicked;
        /// <summary>Arrastrando: posición del cursor y cuántos píxeles hay del borde de arriba de la solapa al cursor.</summary>
        public event Action<Native.POINT, int> Dragged;
        public event Action DragEnded;

        public DockWindow()
        {
            Ui.Base(this);
            Title = "PoB Overlay: solapa";
            Width = Ui.DockWidth; Height = Ui.DockHeight;
            Left = Top = -10000;
            mark.SetResourceReference(Shape.StrokeProperty, "Text");
            level.HorizontalAlignment = HorizontalAlignment.Center;
            level.TextAlignment = TextAlignment.Center;
            var nv = Ui.Text("Nv", "Soft", 12);
            nv.HorizontalAlignment = HorizontalAlignment.Center;
            var stack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            mark.Margin = new Thickness(0, 0, 0, 14);
            stack.Children.Add(mark);
            stack.Children.Add(nv);
            stack.Children.Add(level);
            frame = Ui.Frame(stack);
            frame.Cursor = Cursors.Hand;
            frame.ToolTip = "Clic para abrir o cerrar. Mantené apretado para moverla.";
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
            frame.BorderThickness = left ? new Thickness(0, 1, 1, 1) : new Thickness(1, 1, 0, 1); // sin borde del lado pegado a la pantalla
            // La flecha apunta hacia donde se abre el panel, y al revés cuando ya está abierto.
            bool pointsLeft = left ? open : !open;
            mark.RenderTransform = new ScaleTransform(pointsLeft ? 1 : -1, 1);
        }

        public void Put(Native.RECT r)
        {
            var h = new WindowInteropHelper(this).EnsureHandle();
            Native.SetWindowPos(h, Native.TopMost, r.Left, r.Top, r.Right - r.Left, r.Bottom - r.Top, Native.SWP_NOACTIVATE);
        }
    }
}
