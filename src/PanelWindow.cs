using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;

namespace PobOverlay
{
    static class Names
    {
        static readonly Dictionary<string, string> slots = new Dictionary<string, string>
        {
            ["Weapon 1"] = "Arma", ["Weapon 2"] = "Mano secundaria", ["Weapon 1 Swap"] = "Arma alternativa", ["Weapon 2 Swap"] = "Secundaria alternativa",
            ["Helmet"] = "Casco", ["Body Armour"] = "Armadura", ["Gloves"] = "Guantes", ["Boots"] = "Botas", ["Amulet"] = "Amuleto", ["Belt"] = "Cinturón",
            ["Ring 1"] = "Anillo 1", ["Ring 2"] = "Anillo 2", ["Ring 3"] = "Anillo 3", ["Flask 1"] = "Frasco 1", ["Flask 2"] = "Frasco 2",
            ["Charm 1"] = "Charm 1", ["Charm 2"] = "Charm 2", ["Charm 3"] = "Charm 3",
        };
        public static string Slot(string s) => slots.TryGetValue(s, out var es) ? es : s.StartsWith("Jewel ") ? "Joya" : s;
    }

    partial class PanelWindow : Window
    {
        static readonly string[] allTabs = { "Personaje", "Items", "Habilidades", "Tienda", "Guía", "Crafting", "Precios", "Comparados", "Ajustes" };
        readonly TextBlock identityTitle = Ui.Text("Personaje", "Text", 14, true);
        readonly Button portrait;
        readonly Border face = new Border { Width = 33, Height = 33 };
        string[] order => (app.Settings.TabOrder ?? "").Split('|').Concat(allTabs).Where(allTabs.Contains).Distinct().ToArray();
        string[] tabs => app.Settings.Prices ? allTabs : allTabs.Where(t => t != "Precios").ToArray();
        public const double PanelWidth = 528, PanelHeight = 696;
        readonly App app;
        readonly StackPanel body = new StackPanel { Margin = new Thickness(15, 12, 15, 14) };
        readonly Border actionRail = new Border();
        double LeftOf(int index) => nav.Children.OfType<Button>().Take(index).Sum(b => b.Width);
        readonly DispatcherTimer hold = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(400) };
        Button held;
        void CancelHold()
        {
            hold.Stop();
            if (held != null) { held.Opacity = 1; held.Cursor = Cursors.Hand; held = null; }
        }
        readonly StackPanel nav = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Bottom };
        readonly ScrollViewer strip = new ScrollViewer
        {
            Height = 31, HorizontalScrollBarVisibility = ScrollBarVisibility.Hidden,
            VerticalScrollBarVisibility = ScrollBarVisibility.Disabled, Focusable = false,
            CanContentScroll = false, ClipToBounds = true, Margin = new Thickness(4,0,4,0)
        };
        double offset, startOffset, startX;
        bool tracking, sliding;
        string lastTab;

        void Pan(double x)
        {
            double viewport = strip.ViewportWidth > 0 ? strip.ViewportWidth : PanelWidth - 10;
            offset = Math.Max(0, Math.Min(x, LeftOf(nav.Children.Count) - viewport));
            strip.ScrollToHorizontalOffset(offset);
        }

        void Reveal(int index)
        {
            double viewport = strip.ViewportWidth > 0 ? strip.ViewportWidth : PanelWidth - 10;
            double left = LeftOf(index);
            Pan(Math.Max(LeftOf(index + 1) - viewport, Math.Min(offset, left)));
        }

        FrameworkElement TabStrip()
        {
            hold.Tick += (_, e) =>
            {
                hold.Stop();
                if (held == null || !held.IsMouseCaptured || sliding) { CancelHold(); return; }
                held.Opacity = .68;
                held.Cursor = Cursors.SizeWE;
                tracking = false;
            };
            strip.Content = nav;
            strip.Res(Control.BackgroundProperty, "Bg");
            strip.PreviewMouseWheel += (_, e) => { Pan(offset - e.Delta * 100.0 / 120); e.Handled = true; };
            strip.PreviewMouseLeftButtonDown += (_, e) =>
            {
                CancelHold();
                tracking = false;
                if ((Keyboard.Modifiers & ModifierKeys.Shift) != 0) return;
                startX = e.GetPosition(strip).X;
                startOffset = offset;
                tracking = true;
                sliding = false;
            };
            strip.PreviewMouseMove += (_, e) =>
            {
                if (!tracking || e.LeftButton != MouseButtonState.Pressed) return;
                double delta = e.GetPosition(strip).X - startX;
                if (!sliding)
                {
                    if (Math.Abs(delta) < SystemParameters.MinimumHorizontalDragDistance) return;
                    // Take capture away from the button so a drag cannot also activate it.
                    CancelHold();
                    if (!strip.CaptureMouse()) return;
                    sliding = true;
                    strip.Cursor = Cursors.ScrollWE;
                }
                Pan(startOffset - delta);
                e.Handled = true;
            };
            strip.PreviewMouseLeftButtonUp += (_, e) =>
            {
                CancelHold();
                tracking = false;
                if (!sliding) return;
                e.Handled = true;
                strip.ReleaseMouseCapture();
            };
            strip.LostMouseCapture += (_, e) =>
            {
                if (e.OriginalSource != strip) return;
                tracking = sliding = false;
                strip.Cursor = null;
            };
            strip.AllowDrop = true;
            strip.PreviewDragOver += (_, e) =>
            {
                if (!e.Data.GetDataPresent("PobOverlay.Tab")) return;
                double x = e.GetPosition(strip).X;
                if (x < 20) Pan(offset - 5);
                else if (x > strip.ActualWidth - 20) Pan(offset + 5);
            };
            return strip;
        }

        readonly TextBlock source = Ui.Text("", "Soft", 12);
        readonly TextBlock status = Ui.Text("", "Gold", 12);
        readonly Button reattach, refresh, closeButton, settingsButton, pobButton;
        readonly TextBlock refreshConnection = Ui.Text("", "Soft", 11, true);
        readonly Border importBar = new Border { Height = 3, HorizontalAlignment = HorizontalAlignment.Left, CornerRadius = new CornerRadius(1.5) }.Res(Border.BackgroundProperty, "Good");
        readonly DispatcherTimer look = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromSeconds(3) };
        bool news;
        /// <summary>Hay novedades sin leer.</summary>
        public bool HasNews => app.Settings.NewsSeen != News.Version;
        readonly ScrollViewer scroll;
        readonly TradeView trade;
        readonly GuideView guide;
        readonly PricesView prices;
        readonly AdviceView advice;
        HashSet<int> supportsOpen = new HashSet<int>();
        string tipSlot, tipKind;
        public string ActivePage => tab == "Personaje" && sessionOpen ? "Sesión" : tab;
        string tab = "Personaje", openSlot;
        Dictionary<int, Node> damage;
        HashSet<int> picked;
        bool totalDamageOpen;


        public PanelWindow(App app)
        {
            this.app = app;
            Ui.Base(this);
            Title = "PoB Overlay";
            Width = PanelWidth; Height = PanelHeight;
            trade = new TradeView(app, () => Draw(), Select);
            guide = new GuideView(app, () => Redraw(), OpenTradeGuide);
            guide.Loaded += () => GuideChanged?.Invoke();
            prices = new PricesView(app, () => Draw());
            advice = new AdviceView(app, () => Draw(), trade.WeightArgs, (slot, m) => OpenTradeWith(slot, m));
            news = false;
            look.Tick += (s, e) => app.LookAtPob();
            IsVisibleChanged += (s, e) => { look.IsEnabled = IsVisible; if (IsVisible) app.LookAtPob(); };
            app.Prices.TableChanged += kind => { if (tab == "Items" && (kind=="Runes" || kind=="SoulCores" || kind=="Idols") || tab=="Habilidades" && kind=="LineageSupportGems") Redraw(); };

            var head = new DockPanel { Margin = new Thickness(15, 3, 15, 9) };
            var bar = new DockPanel { Margin = new Thickness(16, 9, 14, 6) };
            var close = closeButton = Ui.Icon("\uE711", "Ocultar", app.HidePanel);
            close.Content = null;
            close.Template = Ui.Flat("CloseHover", "CloseDown");
            close.Res(Control.BackgroundProperty, "Close");
            close.Width = close.Height = 29;
            close.VerticalAlignment = VerticalAlignment.Center;
            DockPanel.SetDock(close, Dock.Right);
            bar.Children.Add(close);
            reattach = Ui.Icon("\uE718", "Volver a pegar", app.Reattach);
            reattach.Visibility = Visibility.Collapsed;
            DockPanel.SetDock(reattach, Dock.Right);
            bar.Children.Add(reattach);
            var gear = settingsButton = Ui.Icon("\uE713", "Ajustes", () => Select("Ajustes"));
            DockPanel.SetDock(gear, Dock.Right);
            bar.Children.Add(gear);
            refresh = Ui.Primary("Actualizar", app.Import);
            refresh.Width = 134;
            refresh.Margin = new Thickness(13,0,0,0);
            refresh.Height = 35;
            DockPanel.SetDock(refresh, Dock.Right);
            head.Children.Add(refresh);
            refreshConnection.Margin = new Thickness(8, 0, 8, 0);
            refreshConnection.VerticalAlignment = VerticalAlignment.Center;
            refreshConnection.MaxWidth = 175;
            refreshConnection.TextWrapping = TextWrapping.NoWrap;
            refreshConnection.TextTrimming = TextTrimming.CharacterEllipsis;
            DockPanel.SetDock(refreshConnection, Dock.Right);

            var openPob = pobButton = Ui.Icon("\uE8A7", "Abrir o mostrar Path of Building", app.OpenPob);
            DockPanel.SetDock(openPob, Dock.Right);
            bar.Children.Add(openPob);
            foreach (var button in new[] { close, reattach, gear, openPob }) button.Margin = new Thickness(7,0,0,0);
            var brand = Ui.Text("PoB Overlay", "Gold", 15);
            brand.VerticalAlignment = VerticalAlignment.Center;
            brand.FontFamily = Ui.Heading;
            DockPanel.SetDock(brand, Dock.Left);
            bar.Children.Add(brand);
            refreshConnection.HorizontalAlignment = HorizontalAlignment.Left;
            bar.Children.Add(refreshConnection);
            portrait = Ui.Icon("\uE77B", "Personaje", () => Select("Personaje"));
            portrait.VerticalAlignment = VerticalAlignment.Center;
            portrait.Padding = new Thickness(0);
            portrait.BorderThickness = new Thickness(0);
            portrait.Template = Ui.Flat("Filter");
            portrait.Background = Brushes.Transparent;
            portrait.Margin = new Thickness(0, 0, 7, 0);

            head.Children.Add(portrait);
            var labels = new DockPanel { VerticalAlignment = VerticalAlignment.Center };
            foreach (var line in new[] { identityTitle })
            {
                line.VerticalAlignment = VerticalAlignment.Center;
                line.TextWrapping = TextWrapping.NoWrap;
                line.TextTrimming = TextTrimming.CharacterEllipsis;
                labels.Children.Add(line);
            }
            identityTitle.FontFamily = Ui.Heading;
            identityTitle.FontWeight = FontWeights.Normal;
            identityTitle.FontSize = 17;
            head.Children.Add(labels);
            var drag = new Border { Child = new StackPanel { Children = { bar, head } }, Background = Brushes.Transparent };
            drag.MouseLeftButtonDown += (s, e) =>
            {
                if (e.ButtonState != MouseButtonState.Pressed || FindUp<Button>(e.OriginalSource as DependencyObject) != null) return;
                DragMove();
                app.Detach(Left, Top);
            };
            source.FontSize = 10.5;
            source.Margin = new Thickness(15,0,12,7);
            source.TextTrimming = TextTrimming.CharacterEllipsis;
            source.TextWrapping = TextWrapping.NoWrap;
            status.Margin = new Thickness(12,2,12,5);
            status.Visibility = Visibility.Collapsed;
            scroll = new ScrollViewer { Content = body, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false };
            var all = new DockPanel();
            var top = new Border { Child = new StackPanel { Children = { drag, source, TabStrip(), status } }, BorderThickness = new Thickness(0, 0, 0, 1) }.Res(Border.BackgroundProperty, "Filter").Res(Border.BorderBrushProperty, "Line");
            DockPanel.SetDock(top, Dock.Top);
            all.Children.Add(top);

            DockPanel.SetDock(actionRail, Dock.Bottom);
            all.Children.Add(actionRail);
            all.Children.Add(scroll);
            Content = new Border { Child = all }.Res(Border.BackgroundProperty, "Bg");
            PreviewKeyDown += (s, e) => { if (e.Key == Key.Escape && !(e.OriginalSource is TextBox box && trade.IsQuery(box))) app.HidePanel(); };
            Closing += (s, e) => { if (!app.Quitting) { e.Cancel = true; Hide(); } };
            // La ventana no toma el foco, salvo que el jugador haga clic en un campo de texto para escribir.
            PreviewMouseDown += (s, e) => { if (FindUp<TextBox>(e.OriginalSource as DependencyObject) != null) Grab(true); };
            Deactivated += (s, e) => Grab(false);
        }

        static T FindUp<T>(DependencyObject d) where T : DependencyObject
        {
            while (d != null && !(d is T)) d = d is Visual || d is System.Windows.Media.Media3D.Visual3D ? VisualTreeHelper.GetParent(d) : LogicalTreeHelper.GetParent(d);
            return d as T;
        }

        void Grab(bool on)
        {
            var h = new WindowInteropHelper(this).Handle;
            if (h == IntPtr.Zero) return;
            int style = Native.GetWindowLong(h, Native.GWL_EXSTYLE);
            Native.SetWindowLong(h, Native.GWL_EXSTYLE, on ? style & ~Native.WS_EX_NOACTIVATE : style | Native.WS_EX_NOACTIVATE);
            if (on) Activate();
        }

        protected override void OnSourceInitialized(EventArgs e)
        {
            base.OnSourceInitialized(e);
            var h = new WindowInteropHelper(this).Handle;
            Native.SetWindowLong(h, Native.GWL_EXSTYLE, Native.GetWindowLong(h, Native.GWL_EXSTYLE) | Native.WS_EX_NOACTIVATE | Native.WS_EX_TOOLWINDOW);
        }

        double Dpi => VisualTreeHelper.GetDpi(this).DpiScaleX;
        public int PhysicalWidth => (int)Math.Round(Width * Dpi);
        public int PhysicalHeight => (int)Math.Round(Height * Dpi);

        public void Put(Native.RECT r)
        {
            var h = new WindowInteropHelper(this).EnsureHandle();
            Native.SetWindowPos(h, Native.TopMost, r.Left, r.Top, r.Right - r.Left, r.Bottom - r.Top, Native.SWP_NOACTIVATE);
        }

        /// <summary>Muestra el panel. Pegado a la solapa lo acomoda la app; suelto, vuelve a donde lo dejó el jugador.</summary>
        public void Present(bool detached)
        {
            Height = Math.Min(Compact ? 450 : PanelHeight, Math.Max(360, SystemParameters.WorkArea.Height - 16));
            reattach.Visibility = detached ? Visibility.Visible : Visibility.Collapsed;
            if (detached)
            {
                var c = app.Settings;
                Left = c.PanelLeft.Value; Top = c.PanelTop.Value;
            }
            if (!IsVisible) { Show(); Draw(); }
        }

        public event Action GuideChanged;
        public void Changed() { damage = null; picked = null; guide.Stale(); if (IsVisible) Draw(); guide.Warm(); }
        public List<(string Name, bool Support, int From)> GuideNext() => guide.Next();
        /// <summary>Mueve solo la barra, sin volver a dibujar el panel.</summary>
        public void ImportPart() => importBar.Width = Math.Max(0, Math.Min(1, app.ImportDone)) * BarWidth;
        const double BarWidth = 380;
        public void ShowNews() { news = true; scroll.ScrollToTop(); Draw(); }
        void NewsRead() { news = false; if (HasNews) { app.Settings.NewsSeen = News.Version; app.Settings.Save(); } }
        public void Redraw() { if (IsVisible) Draw(); }
        void UpdateSource()
        {
            string note = app.SourceNote ?? "";
            string prefix = identityTitle.Text + ", ";
            if (note.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) note = note.Substring(prefix.Length);
            if(app.Settings.Source=="" && !app.Importing && app.ImportFailed)
                note=app.ImportNext==App.NextStep.Login ? (Lang.English?"Old gear · sign in to PoB":"Equipo anterior · iniciá sesión en PoB") : (Lang.English?"Refresh failed · previous gear":"Falló la actualización · equipo anterior");
            else if(app.Settings.Source=="" && !app.Importing && (app.ImportNote.StartsWith("PoB devolvió") || app.ImportNote.StartsWith("PoB returned"))) note=app.ImportNote;
            source.Text = Lang.T(note);
            source.ToolTip = app.ImportFailed ? app.ImportNote : app.SourceNote;
        }

        public void Status(string s)
        {
            UpdateSource();

            source.Visibility = string.IsNullOrWhiteSpace(source.Text) ? Visibility.Collapsed : Visibility.Visible;
            status.Text = s == app.SourceNote ? "" : Lang.T(s);
            status.Visibility = string.IsNullOrWhiteSpace(status.Text) ? Visibility.Collapsed : Visibility.Visible;
        }
        public bool Protect => trade.Protect;
        public List<object> Weights() => trade.WeightArgs();
        public void Select(string name)
        {
            if (news) NewsRead();
            // Keep saved sidebar shortcuts working after moving Session into Profile.
            if (name == "Sesión") { sessionOpen = true; name = "Personaje"; }
            tab = name;
            scroll.ScrollToTop();
            Draw();
            app.Arrange();
        }

        /// <summary>Abre el editor de búsqueda de la tienda para un item.</summary>
        public Task OpenTrade(string slot, string text)
        {
            tab = "Tienda";
            scroll.ScrollToTop();
            var load = trade.Load(slot, text);
            Draw();
            return load;
        }

        /// <summary>Abre la tienda con lo que pide la guía para un lugar. Con mejoras, en la búsqueda de mejoras para el personaje.</summary>
        public Task OpenTradeGuide(Dictionary<string, object> slot, bool upgrades)
        {
            tab = "Tienda";
            scroll.ScrollToTop();
            var load = trade.LoadGuide(slot, upgrades);
            Draw();
            return load;
        }

        /// <summary>Abre la tienda para buscar mejoras en un lugar, sin partir de un item.</summary>
        public void OpenTradeSlot(string slot)
        {
            tab = "Tienda";
            scroll.ScrollToTop();
            trade.OpenSlot(slot);
        }

        /// <summary>La tienda en mejoras para un lugar, con una propiedad ya obligatoria.</summary>
        void OpenTradeWith(string slot, Node mod)
        {
            tab = "Tienda";
            scroll.ScrollToTop();
            trade.OpenSlot(slot);
            trade.Require(mod["id"].Text, mod["text"].Text, mod["kind"].Text);
            Draw();
        }

        /// <summary>Solo para las capturas de desarrollo.</summary>
        public void Sample(string tabName, Node data)
        {
            if (tabName == "Tienda") trade.Show(data); else guide.Show(data);
            Select(tabName);
        }

        /// <summary>Solo para las capturas de desarrollo.</summary>
        public Task SampleTrade(string slot, string mode, string open)
        {
            OpenTradeSlot(slot);
            return trade.Sample(mode, open);
        }

        /// <summary>Solo para las capturas de desarrollo.</summary>
        public void OpenItem(string slot, string tip = null) { openSlot = slot; tipSlot = tip == null ? null : slot; tipKind = tip; }

        /// <summary>Solo para las capturas de desarrollo.</summary>
        public void OpenSupports(int index) { supportsOpen = new HashSet<int> { index }; }

        /// <summary>Solo para las capturas de desarrollo.</summary>
        public bool Calculating => advice.Busy;

        /// <summary>Solo para las capturas de desarrollo.</summary>
        public void ScrollPart(double part) { scroll.UpdateLayout(); scroll.ScrollToVerticalOffset(scroll.ScrollableHeight * part); }
        public void ScrollEnd() { scroll.UpdateLayout(); scroll.ScrollToBottom(); }

        /// <summary>Solo para las capturas de desarrollo: arma el filtro de loot en otra ruta, sin tocar la carpeta del juego.</summary>
        public Task<FilterResult> MakeFilter(string file) => guide.MakeFilter(file, null);

        public void UpdateConnection()
        {
            void Apply(TextBlock indicator)
            {
                if (indicator == null) return;
                indicator.Text = Lang.T(app.ConnectionLabel);
                indicator.ToolTip = Lang.T(app.ConnectionTip);
                indicator.Res(TextBlock.ForegroundProperty, app.ConnectionColor);
            }
            Apply(refreshConnection);
            refresh.ToolTip = Lang.T("Actualizar mi personaje · " + app.ConnectionLabel);
        }

        void Draw()
        {
            Lang.English = app.Settings.Language == "en";
            Icons.Scale = Dpi;
            if (!tabs.Contains(tab)) tab = "Personaje";
            CancelHold();
            nav.Children.Clear();
            var state = app.State;
            var cls = state?["class"].Text ?? "";
            var asc = state?["ascendancy"].Text ?? "";
            var nameText = state?["name"].Text ?? "";
            var role = asc == "" || asc == "None" ? cls : asc;
            identityTitle.Text = string.IsNullOrWhiteSpace(nameText) ? (role == "" ? Lang.T("Personaje") : role) : nameText;
            closeButton.ToolTip = Lang.T("Ocultar");
            settingsButton.ToolTip = Lang.T("Ajustes");
            pobButton.ToolTip = Lang.T("Abrir o mostrar Path of Building");
            reattach.ToolTip = Lang.T("Volver a pegar");
            portrait.ToolTip = Lang.T(role == "" ? "Personaje" : "Personaje · ") + role;
            identityTitle.ToolTip = identityTitle.Text;
            face.Background = Art.Paint(cls.ToLowerInvariant());
            portrait.Content = face.Background == null ? (object)"\uE77B" : face;
            var shown = new[] { "Personaje" }.Concat(order.Where(x => tabs.Contains(x) && x != "Ajustes" && x != "Personaje")).ToArray();
            for (int i = 0; i < shown.Length; i++)
            {
                var name = shown[i];
                var caption = name == "Personaje" ? "Perfil" : name == "Items" ? "Ítems" : name;
                var b = Ui.Button(caption, () => Select(name), true);
                var measure = Ui.Text(caption, "Text", 14);
                measure.FontFamily = Ui.Heading;
                measure.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                b.Width = Math.Max(67, Math.Ceiling(measure.DesiredSize.Width) + 29);
                b.Height = 28;
                b.VerticalAlignment = VerticalAlignment.Bottom;
                b.Padding = new Thickness(2,3,2,1);
                b.BorderThickness = new Thickness(0);
                b.FontFamily = Ui.Heading;
                b.FontSize = 14;
                b.Template = Ui.Flat("Active", "Idle");
                b.ToolTip = Lang.T(caption + " · Arrastrá para desplazar · Mantené pulsado para ordenar");
                b.Res(Control.ForegroundProperty, "Soft").Res(Control.BackgroundProperty, "Idle");
                b.GotKeyboardFocus += (_, e) =>
                {
                    int index = nav.Children.IndexOf(b);
                    if (index >= 0 && Mouse.LeftButton != MouseButtonState.Pressed) Reveal(index);
                };
                Point origin = default;
                b.PreviewMouseLeftButtonDown += (_, e) =>
                {
                    origin = e.GetPosition(nav);
                    if (name != "Personaje" && tracking) { held = b; hold.Start(); }
                };
                b.PreviewMouseMove += (_, e) =>
                {
                    if (name == "Personaje" || tracking || !b.IsMouseCaptured || e.LeftButton != MouseButtonState.Pressed) return;
                    var pos = e.GetPosition(nav);
                    if (Math.Abs(pos.X - origin.X) < 8) return;
                    CancelHold();
                    b.ReleaseMouseCapture();
                    DragDrop.DoDragDrop(b, new DataObject("PobOverlay.Tab", name), DragDropEffects.Move);
                };
                b.AllowDrop = true;
                b.Drop += (_, e) =>
                {
                    var from = e.Data.GetData("PobOverlay.Tab") as string;
                    if (name == "Personaje" || from == "Personaje" || !shown.Contains(from) || from == name) return;
                    var list = order.ToList();
                    int to = list.IndexOf(name);
                    list.Remove(from);
                    list.Insert(to, from);
                    app.Settings.TabOrder = string.Join("|", list);
                    app.Settings.Save();
                    Draw();
                };
                System.Windows.Automation.AutomationProperties.SetName(b, Lang.T("Ir a " + name));
                System.Windows.Automation.AutomationProperties.SetHelpText(b, name == tab && !news ? "Pestaña actual" : "");
                if (name == tab && !news)
                {
                    b.FontWeight = FontWeights.Normal;
                    b.Height = 31;
                    b.Res(Control.ForegroundProperty, "Gold").Res(Control.BackgroundProperty, "Active");
                }
                nav.Children.Add(b);
            }
            int current = Array.IndexOf(shown, tab);
            if (lastTab != tab && current >= 0) Reveal(current);
            else Pan(offset);
            lastTab = tab;
            UpdateSource();
            source.Visibility = string.IsNullOrWhiteSpace(source.Text) ? Visibility.Collapsed : Visibility.Visible;
            actionRail.Child = null;
            body.Children.Clear();
            UpdateConnection();
            refresh.Content = Lang.T(app.Importing ? "Actualizando…" : "Actualizar");
            refresh.IsEnabled = !app.Importing; refresh.Visibility = app.Settings.Source == "" ? Visibility.Visible : Visibility.Collapsed;
            if (news) { News.Draw(body, () => { NewsRead(); tab = "Personaje"; scroll.ScrollToTop(); Draw(); }); return; }
            if (tab != "Ajustes" || !app.ManualUpdate) DrawUpdate();
            if (tab != "Precios") prices.Leave();
            if (tab == "Crafting") { DrawCraft(); return; }
            if (tab == "Precios") { prices.Draw(body); return; }
            if (tab == "Ajustes") { DrawSettings(); return; }
            if (tab == "Comparados") { DrawHistory(); return; }
            if (tab == "Guía") { guide.Draw(body); return; }
            var s = app.State;
            if (s == null)
            {
                if (tab == "Personaje") SessionFold();
                body.Children.Add(Ui.Text(app.Problem ?? "Cargando tu personaje…", "Soft"));
                if (app.Problem != null) { Actions(("Reintentar", app.Reload)); body.Children.Add(ImportRow()); }
                return;
            }
            if (tab == "Personaje") DrawCharacter(s);
            else if (tab == "Items") DrawItems(s);
            else if (tab == "Tienda") trade.Draw(body, actionRail);
            else DrawSkills(s);
        }

        void Actions(params (string, Action)[] list)
        {
            var w = new WrapPanel { Margin = new Thickness(0, 8, 0, 0) };
            foreach (var (label, act) in list) { var b = Ui.Button(label, act); b.Margin = new Thickness(0, 0, 8, 6); w.Children.Add(b); }
            body.Children.Add(w);
        }

        public static string N(double? n) => n == null ? "–" : Math.Round(n.Value).ToString("N0");

        // ---------------------------------------------------------------- Personaje

        static readonly string[] resists = { "fire", "cold", "lightning", "chaos" };
        static readonly string[] resistNames = { "Fuego", "Frío", "Rayo", "Caos" };
        static readonly string[] resistKeys = { "Fire", "Cold", "Lightning", "Chaos" };

        /// <summary>
        /// Traer el personaje de ahora sin salir del juego. Un solo botón hace lo que haga falta según cómo esté Path of Building;
        /// al lado, el paso que sigue si lo hay, y abajo qué está pasando.
        /// </summary>
        UIElement ImportRow()
        {
            var p = new StackPanel { Margin = new Thickness(0, 8, 0, 0) };
            var row = new StackPanel { Orientation = Orientation.Horizontal };
            void Add(Button b) { b.Margin = new Thickness(0, 0, 8, 0); row.Children.Add(b); }
            bool apart = app.Pob == PobLink.State.Separate;
            if (app.Settings.Source != "")
                Add(Ui.Primary("Importar personaje", app.Import));
            if (app.Importing) { if (app.CanCancel) Add(Ui.Button("Cancelar", app.CancelImport)); }
            else
            {
                if (app.ImportNext == App.NextStep.Login) Add(Ui.Button("Abrir Path of Building", app.OpenPob));
                else if (app.ImportNext == App.NextStep.Connect && !apart) Add(Ui.Button("Volver a conectar", app.Reconnect));

            }
            if (row.Children.Count > 0) p.Children.Add(row);
            if (app.Importing)
            {
                if (importBar.Parent is Border old) old.Child = null;
                ImportPart();
                p.Children.Add(new Border { Child = importBar, Width = BarWidth, Height = 3, CornerRadius = new CornerRadius(1.5), HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 8, 0, 0) }.Res(Border.BackgroundProperty, "Line"));
            }
            if (app.ImportNote != "") Under(p, Ui.Text(app.ImportNote, app.ImportFailed ? "Bad" : "Text", 12));
            return p;
        }

        static void Under(StackPanel p, FrameworkElement e) { e.Margin = new Thickness(0, 6, 0, 0); p.Children.Add(e); }

        string DpsKind(Node sum) => sum["dpsKind"].Text;

        void DrawCharacter(Node s)
        {
            var title = new StackPanel();
            if (app.Settings.Source == "")
            {
                var minutes = app.Settings.SyncMinutes;
                var cadence = Ui.Text(minutes == 0 ? "Actualización manual" : "Actualización automática · " + minutes + " min", "Soft", 12);
                cadence.ToolTip = Lang.T("Se configura en Ajustes. Solo se ejecuta mientras jugás con el panel cerrado.");
                title.Children.Add(cadence);
            }
            var sum = s["summary"];
            var kind = DpsKind(sum);
            var main = s["skills"].FirstOrDefault(k => k["index"].Int == s["mainSkill"].Int);

            if (app.Settings.Source == "" && (app.Importing || app.ImportNote != "" || app.ImportNext == App.NextStep.Login || app.ImportNext == App.NextStep.Connect)) title.Children.Add(ImportRow());
            if (title.Children.Count > 0) { title.Margin = new Thickness(4,0,4,8); body.Children.Add(title); }
            foreach (var w in s["warnings"]) { var t = Ui.Text(w.Text, "Bad", 12); t.Margin = new Thickness(0, 4, 0, 0); body.Children.Add(t); }

            var figures = new Grid { Margin = new Thickness(0, 3, 0, 0) };
            figures.ColumnDefinitions.Add(new ColumnDefinition());
            figures.ColumnDefinitions.Add(new ColumnDefinition());
            var dpsLabel = kind == "minion" ? "DPS del esbirro" : kind == "total" ? "DPS total" : "Daño por segundo";
            var dpsSource = kind == "total" ? "Habilidades seleccionadas" : main?["label"].Text ?? "Sin habilidad principal";
            figures.Children.Add(Figure(dpsLabel, N(sum["dps"].Number), dpsSource, "Good", 0));
            figures.Children.Add(Figure("Vida efectiva", N(sum["ehp"].Number), "Aguante estimado por PoB", "Text", 1));
            var overview = new StackPanel();
            overview.Children.Add(figures);
            if ((sum["dps"].Number ?? 0) == 0) overview.Children.Add(Ui.Row(
                Ui.Text("No hay daño calculado.", "Soft"), Ui.Button("Ver habilidades", () => Select("Habilidades"), true)));

            overview.Children.Add(Ui.Rule(9));
            overview.Children.Add(Ui.Title("Resistencias"));
            var cells = new UniformGrid { Columns = 4, Margin = new Thickness(-3, 0, -3, 5) };
            for (int i = 0; i < 4; i++) cells.Children.Add(ResistCell(resistNames[i], resistKeys[i], sum[resists[i]].Number, app.State["resistCaps"][resists[i]].Number ?? 75));
            overview.Children.Add(cells);
            body.Children.Add(Ui.Card(overview, 10, 14));
            MapPrep();
            SessionFold();
            StashTools();
            if (Compact) return;
            DrawAct(s["act"]);
            DrawPriorities(sum);

            var rows = s["stats"].Where(x => !IsResist(x["label"].Text) && x["label"].Text != "Effective Hit Pool").ToList();
            var minion = rows.Where(x => x["section"].Text == "minion").ToList();
            if (minion.Count > 0) body.Children.Add(Group("Esbirro", minion));
            foreach (var g in new[] { "Ataque", "Defensa", "Vida y recursos", "Atributos", "Otros" })
            {
                var list = rows.Where(x => x["section"].Text != "minion" && StatGroup(x["label"].Text) == g).ToList();
                if (list.Count > 0) body.Children.Add(Group(g, list));
            }
        }

        bool actOpen;

        /// <summary>En la campaña el juego resta menos resistencia que al final; PoB siempre importa con la del final.</summary>
        void DrawAct(Node act)
        {
            if (!act["index"].Exists) return;
            var w = new WrapPanel { Margin = new Thickness(0, 0, 0, 5) };
            void Add(UIElement e) { ((FrameworkElement)e).Margin = new Thickness(0, 0, 6, 6); w.Children.Add(e); }
            Add(Ui.Button($"Penalidad de resistencias: {act["value"].Int}%" + (act["auto"].True ? ", automática" : ""), () => { actOpen = !actOpen; Draw(); }, true));
            if (actOpen)
            {
                Add(Ui.Chip("Automática", act["auto"].True, () => { actOpen = false; app.SetAct(0); }));
                foreach (var o in act["options"])
                    Add(Ui.Chip(o["label"].Text, !act["auto"].True && o["index"].Int == act["index"].Int, () => { actOpen = false; app.SetAct(o["index"].Int); }));
            }
            body.Children.Add(w);
        }

        static bool IsResist(string label) => label == "Fire Resistance" || label == "Cold Resistance" || label == "Lightning Resistance" || label == "Chaos Resistance";

        static UIElement Figure(string label, string value, string detail, string color, int column)
        {
            var p = new StackPanel { Margin = new Thickness(column == 0 ? 0 : 6, 0, column == 0 ? 6 : 0, 0) };
            p.Children.Add(Ui.Text(label, "Soft", 12));
            p.Children.Add(Ui.Text(value, color, 26, true));
            var caption = Ui.Text(detail, "Soft", 11);
            caption.TextWrapping = TextWrapping.NoWrap;
            caption.TextTrimming = TextTrimming.CharacterEllipsis;
            caption.ToolTip = detail;
            p.Children.Add(caption);
            Grid.SetColumn(p, column);
            p.Margin = new Thickness(column == 0 ? 0 : 10, 0, column == 0 ? 10 : 0, 0);
            return p;
        }

        static UIElement ResistCell(string name, string key, double? value, double cap)
        {
            var p = new StackPanel();
            p.Children.Add(Ui.Text(name, key, 12, true));
            p.Children.Add(Ui.Text(value == null ? "–" : Math.Round(value.Value) + "%", key, 17, true));
            if (value != null)
            {
                double gap = Math.Round(value.Value) - cap;
                p.Children.Add(gap < 0 ? Ui.Text($"faltan {-gap:0}", "Bad", 12) : gap > 0 ? Ui.Text($"+{gap:0} de más", "Soft", 12) : Ui.Text("al tope", "Soft", 12));
            }
            p.Margin = new Thickness(3, 3, 3, 0);
            return p;
        }

        static string StatGroup(string label)
        {
            var l = label.ToLowerInvariant();
            bool Has(params string[] w) => w.Any(l.Contains);
            if (l == "strength" || l == "dexterity" || l == "intelligence") return "Atributos";
            if (Has("max hit", "hit pool", "resist", "armour", "evasion", "evade", "block", "suppress", "energy shield", "damage reduction", "damage taken", "deflect", "stun", "ailment", "avoid")) return "Defensa";
            if (Has("movement", "radius", "item", "rarity", "quantity", "flask", "charm")) return "Otros";
            if (Has("cost", "damage", "dps", "hit", "accuracy", "speed", "crit", "cooldown", "cast", "attack", "rate", "projectile", "duration", "bleed", "ignite", "poison", "shock", "freeze", "penetrat", "chain", "fork", "pierce", "area")) return "Ataque";
            if (Has("life", "mana", "spirit", "regen", "leech", "recoup", "reserve", "recovery")) return "Vida y recursos";
            return "Otros";
        }

        UIElement Group(string title, List<Node> rows)
        {
            var p = new StackPanel();
            p.Children.Add(Ui.Title(title));
            foreach (var row in rows)
            {
                var value = Words.Rich(row["value"].Text, "Text", 12.5, false);
                value.FontWeight = FontWeights.SemiBold;
                value.TextAlignment = TextAlignment.Right;
                p.Children.Add(Ui.Row(Words.Rich(row["label"].Text), value));
            }
            return Ui.Card(p);
        }

        // ---------------------------------------------------------------- Items

        void DrawItems(Node s)
        {
            if (s["items"].Count == 0) body.Children.Add(Ui.Text("Esta build no tiene items.", "Soft"));
            foreach (var item in s["items"])
            {
                var slot = item["slot"].Text;
                bool open = openSlot == slot;
                var line = new StackPanel();
                line.Children.Add(Ui.Text(Names.Slot(slot), "Soft", 12));
                line.Children.Add(Ui.Text(item["name"].Text, Ui.Rarity(item["rarity"].Text), 13.5, true));
                var b = Ui.Button("", () => { openSlot = open ? null : slot; Draw(); }, true);
                b.Content = Ui.Beside(Icons.Item(item["title"].Text, item["base"].Text, item["rarity"].Text, 36), line);
                b.HorizontalContentAlignment = HorizontalAlignment.Left;
                b.Padding = new Thickness(0);
                b.BorderThickness = new Thickness(0);
                var card = new StackPanel();
                card.Children.Add(b);
                if (open)
                {
                    card.Children.Add(Ui.Rule(6));
                    bool any = false;
                    foreach (var key in new[] { "enchants", "runes", "implicits", "explicits" })
                        foreach (var m in item[key])
                        {
                            any = true;
                            var t = Words.Rich(m.Text, key == "explicits" ? "Text" : "Soft");
                            t.Margin = new Thickness(0, 1, 0, 1);
                            card.Children.Add(t);
                        }
                    if (!any) card.Children.Add(Ui.Text("Sin propiedades.", "Soft"));
                    var w = new WrapPanel { Margin = new Thickness(0, 8, 0, 0) };
                    var shop = Ui.Search(() => OpenTrade(slot, null), "Buscar este objeto en la tienda");
                    shop.Margin = new Thickness(0, 0, 8, 4);
                    w.Children.Add(shop);
                    if (AdviceView.HasRunes(slot)) w.Children.Add(Tip(slot, "Runas", "runes"));
                    w.Children.Add(Tip(slot, "Propiedades", "mods"));
                    card.Children.Add(w);
                    if (tipSlot == slot) card.Children.Add(tipKind == "runes" ? advice.Runes(slot) : advice.Mods(slot));
                }
                body.Children.Add(Ui.Card(card, 6));
            }
        }

        Button Tip(string slot, string label, string kind)
        {
            bool on = tipSlot == slot && tipKind == kind;
            var b = Ui.Chip(label, on, () => { tipSlot = on ? null : slot; tipKind = on ? null : kind; Draw(); });
            return b;
        }

        // ---------------------------------------------------------------- Habilidades

        Node FullDps => app.State["fullDps"];

        void DrawSkills(Node s)
        {
            if (picked == null)
            {
                picked = new HashSet<int>(s["skills"].Where(k => k["inFullDps"].True).Select(k => k["index"].Int));
                if (picked.Count == 0) picked.Add(s["mainSkill"].Int);
            }
            var tools = new WrapPanel { Margin = new Thickness(0,0,0,7) };
            var apply = Ui.Icon("\uE73E", "Suma el daño de las habilidades tildadas", () => app.ApplyFullDps(picked.OrderBy(x => x).ToList()));
            apply.Margin = new Thickness(0,0,8,0);
            tools.Children.Add(apply);
            tools.Children.Add(Ui.Icon("\uE8EF", damage == null ? "Calcular daño" : "Recalcular", LoadDamage));
            body.Children.Add(tools);
            if (DpsKind(s["summary"]) == "total" && FullDps.Count > 0)
            {
                var p = new StackPanel();
                var fold = Ui.Button("Daño total  " + (totalDamageOpen ? "−" : "+"), () => { totalDamageOpen = !totalDamageOpen; Draw(); }, true);
                p.Children.Add(Ui.Row(fold, Ui.Text(N(s["summary"]["dps"].Number), "Good", 16, true)));
                if (totalDamageOpen)
                {
                    foreach (var f in FullDps)
                        p.Children.Add(Ui.Row(Ui.Text(f["name"].Text + (f["part"].Exists && f["part"].Text != "" ? ", " + f["part"].Text : "") + (f["count"].Int > 1 ? " ×" + f["count"].Int : ""), "Text", 12.5), Ui.Text(N(f["dps"].Number), "Text", 12.5, true)));
                }
                body.Children.Add(Ui.Card(p));
            }
            foreach (var k in s["skills"])
            {
                int index = k["index"].Int;
                bool main = index == s["mainSkill"].Int;
                Node d = null;
                damage?.TryGetValue(index, out d);
                var p = new StackPanel();
                var check = Ui.Check("", picked.Contains(index), on => { if (on) picked.Add(index); else picked.Remove(index); });
                string label = k["label"].Text;
                string gem = k["gems"].FirstOrDefault(g => !g["support"].True)?["name"].Text ?? label;
                check.Content = Icons.GemLabel(gem, label, 36, true);
                check.ToolTip = label;
                System.Windows.Automation.AutomationProperties.SetName(check, label);
                check.VerticalContentAlignment = VerticalAlignment.Center;
                var dps = Ui.Text(d != null && d["dps"].Number > 0 ? N(d["dps"].Number) + (d["minion"].True ? " (esbirro)" : "") : "", "Text", 12.5, true);
                var right = new StackPanel { Orientation = Orientation.Horizontal };
                dps.VerticalAlignment = VerticalAlignment.Center;
                right.Children.Add(dps);

                var gems = new WrapPanel();
                check.Margin = new Thickness(0, 0, 8, 0);
                gems.Children.Add(check);
                var line = Ui.Row(gems, right);
                right.VerticalAlignment = VerticalAlignment.Center;
                p.Children.Add(line);
                bool sup = supportsOpen.Contains(index);
                foreach (var g in k["gems"].Where(g => !sup && g["support"].True))
                {
                    var t = Icons.GemLabel(g["name"].Text, g["name"].Text, 26, true);
                    t.Margin = new Thickness(2, 1, 4, 1);
                    t.VerticalAlignment = VerticalAlignment.Center;
                    gems.Children.Add(t);
                }
                Action toggle = () => { if (sup) supportsOpen.Remove(index); else supportsOpen.Add(index); Draw(); };
                var more = Ui.Button(sup ? "Soportes  −" : "Soportes  +", toggle, true);
                more.HorizontalAlignment = HorizontalAlignment.Left; more.Margin = new Thickness(18, 0, 0, 0);
                p.Children.Add(more);
                if (sup) { var sw = advice.Supports(index); ((FrameworkElement)sw).Margin = new Thickness(24, 4, 0, 0); p.Children.Add(sw); }
                var note = main && DpsKind(s["summary"]) != "total" ? "En uso para calcular" : k["inFullDps"].True ? "Suma al total" : "";
                if (note != "") { var n = Ui.Text(note, "Soft", 12); n.Margin = new Thickness(24, 2, 0, 0); p.Children.Add(n); }
                body.Children.Add(Ui.Card(p, 6));
            }
        }

        async void LoadDamage()
        {
            Status("Calculando…");
            try { damage = (await app.Engine.Call("skillDamage"))["skills"].ToDictionary(x => x["index"].Int); Status(""); Draw(); }
            catch (Exception e) { Status(e.Message); }
        }

        // ---------------------------------------------------------------- Comparados

        void DrawHistory()
        {
            if (!app.History.Any(x=>x.League==app.League)) { body.Children.Add(Ui.Text("Nada comparado. En el juego: mouse sobre un item y Ctrl+C.", "Soft")); return; }
            var key = app.ComparisonKey;
            var history = app.History.Where(h => h.League == app.League).ToList();
            int pending = history.Count(h => h.WeightKey != key);
            if (pending > 0 || app.Measuring)
            {
                var refreshOffers = Ui.Button(app.Measuring ? "Calculando…" : "Recalcular", app.RefreshOffers);
                refreshOffers.IsEnabled = !app.Measuring && app.State != null;
                body.Children.Add(Ui.Row(Ui.Text(pending + " pendientes · cambió el personaje o los pesos", "Soft"), refreshOffers));
            }
            var shop = new StackPanel();
            var update = trade.OfferPanel(shop, inHistory: true);
            body.Children.Add(Ui.Card(shop));
            DrawPair();
            foreach (var h in history.OrderByDescending(x => x.WeightKey == key ? x.SelectPosition(Protect)?.Score ?? double.MinValue : double.MinValue).ToList())
            {
                var p = new StackPanel();
                var who = new StackPanel();
                who.Children.Add(Ui.Text(h.Name, Ui.Rarity(h.Rarity), 13.5, true));
                var chosen = h.SelectPosition(Protect);
                var display = chosen ?? h.Best;
                bool current = h.WeightKey == key;
                if (current) who.Children.Add(Ui.Text(Names.Slot(display.Slot), "Soft", 12));
                var score = Ui.Text(!current ? "—" : CompareWindow.Points(display.Score), !current ? "Soft" : Math.Round(display.Score) == 0 ? "Soft" : display.Score > 0 ? "Good" : "Bad", 20, true);
                score.ToolTip = Lang.T("Puntaje para tu personaje, con los pesos de Tienda. 0 es igual que ahora.");
                p.Children.Add(Ui.Row(Ui.Beside(Icons.Item(h.Title, h.Base, h.Rarity, 36), who), score));
                if (!string.IsNullOrEmpty(h.Quote)) p.Children.Add(Ui.Text(h.Quote,"Gold",12));
                if (current)
                {
                    p.Children.Add(Ui.Row(Ui.Text("Daño"), Delta(display.Dps)));
                    p.Children.Add(Ui.Row(Ui.Text("Vida efectiva"), Delta(display.Ehp)));
                    if (chosen == null) p.Children.Add(Ui.Text(Local("Sin posición segura · solo referencia", "No safe slot · reference only"), "Bad", 12, true));
                    if (!display.Safe) p.Children.Add(Ui.Text(display.Warning, "Bad", 12));
                    if (display != h.Best)
                        p.Children.Add(Ui.Text(Local("Sin protección · ", "Unprotected · ") + Names.Slot(h.Best.Slot) + " " +
                            CompareWindow.Points(h.Best.Score) + " pts · " + h.Best.Warning, "Soft", 12));
                }
                else p.Children.Add(Ui.Text("Pendiente de recalcular", "Soft", 12));
                p.Children.Add(trade.OfferCost(h, () => { update(); UpdateTotal(); }));
                var w = new WrapPanel { Margin = new Thickness(0, 6, 0, 0) };
                var buy = Ui.Search(() => OpenTrade(display.Slot, h.Text), "Buscar este objeto en la tienda");
                buy.Margin = new Thickness(0, 0, 8, 0);
                buy.IsEnabled = current && chosen != null;
                w.Children.Add(buy);
                w.Children.Add(Ui.Chip(pair.Contains(h) ? "Fijado ✓" : "Fijar", pair.Contains(h), () => TogglePair(h)));
                w.Children.Add(Ui.Button("Quitar", () => { app.History.Remove(h); Draw(); }, true));
                p.Children.Add(w);
                body.Children.Add(Ui.Card(p, 6));
            }
        }

        public static TextBlock Delta(double pct) =>
            Ui.Text(Math.Abs(pct) < 0.05 ? "0%" : Prices.Percent(pct), Math.Abs(pct) < 0.05 ? "Soft" : pct > 0 ? "Good" : "Bad", 12.5, true);

        // ---------------------------------------------------------------- Ajustes

        void DrawUpdate()
        {
            var u = app.Updater;
            if (!u.Ready && u.Message == "") return;
            var p = new StackPanel();
            if (u.Ready) p.Children.Add(Ui.Text("Versión " + u.Pending.Version + " lista.", "Text"));
            if (u.Message != "") p.Children.Add(Ui.Text(u.Message, "Soft", 12));
            if (u.Ready) { var b = Ui.Button("Actualizar ahora", app.InstallUpdate); b.HorizontalAlignment = HorizontalAlignment.Left; b.Margin = new Thickness(0, 6, 0, 0); p.Children.Add(b); }
            body.Children.Add(Ui.Card(p));
        }

        void SetAutostart(bool on)
        {
            if (on) Autostart.Enable(); else Autostart.Disable();
            Draw();
        }

        bool lootOpen;
        void DrawSettings()
        {
            var c = app.Settings;
            var languages = new WrapPanel();
            foreach (var code in new[] { "es", "en" })
            {
                var flag = Ui.Chip("", c.Language == code, () =>
                {
                    c.Language = code; lastTab = null; c.Save(); Lang.English = code == "en"; Draw();
                });
                var drawing = new DrawingGroup();
                using (var dc = drawing.Open())
                {
                    if (code == "es")
                    {
                        dc.DrawRectangle(Brushes.Firebrick, null, new Rect(0,0,27,18));
                        dc.DrawRectangle(Brushes.Gold, null, new Rect(0,4.5,27,9));
                    }
                    else
                    {
                        dc.DrawRectangle(Brushes.MidnightBlue, null, new Rect(0,0,27,18));
                        dc.PushClip(new RectangleGeometry(new Rect(0,0,27,18)));
                        foreach (var color in new[] { Brushes.White, Brushes.Firebrick })
                        {
                            var pen = new Pen(color, color == Brushes.White ? 4 : 1.5);
                            dc.DrawLine(pen,new Point(0,0),new Point(27,18));
                            dc.DrawLine(pen,new Point(0,18),new Point(27,0));
                        }
                        foreach (var color in new[] { Brushes.White, Brushes.Firebrick })
                        {
                            var pen = new Pen(color, color == Brushes.White ? 6 : 3.5);
                            dc.DrawLine(pen,new Point(0,9),new Point(27,9));
                            dc.DrawLine(pen,new Point(13.5,0),new Point(13.5,18));
                        }
                        dc.Pop();
                    }
                }
                flag.Content = new Image { Source = new DrawingImage(drawing), Width = 27, Height = 18 };
                flag.ToolTip = code == "es" ? "Español" : "English";
                System.Windows.Automation.AutomationProperties.SetName(flag, (string)flag.ToolTip);
                languages.Children.Add(flag);
            }
            body.Children.Add(Ui.Row(Ui.Title("Idioma"), languages));
            body.Children.Add(Ui.Button("Restablecer orden de pestañas", () => { c.TabOrder = ""; lastTab = null; offset = 0; c.Save(); Draw(); }, true));
            body.Children.Add(Ui.Switch("Volver a entrar con Enter tras /exit", c.Reenter, v => { c.Reenter = v; c.Save(); Draw(); }));
            var lootButton = Ui.Button("Filtro de loot  " + (lootOpen ? "−" : "+"), () => { lootOpen = !lootOpen; Draw(); }, true);
            lootButton.HorizontalAlignment = HorizontalAlignment.Left;
            body.Children.Add(lootButton);
            if (lootOpen) body.Children.Add(guide.LootCard());
            body.Children.Add(Ui.Rule());
            body.Children.Add(Ui.Title("Apariencia"));
            body.Children.Add(Ui.Switch("Tema clásico oscuro", c.Theme == "classic", on => SetTheme(on ? "classic" : "dark")));
            body.Children.Add(Ui.Switch("Perfil compacto", c.CompactPanel, on => { c.CompactPanel = on; c.Save(); Draw(); }));
            body.Children.Add(Ui.Switch("Comparación compacta", c.CompactCompare, on => { c.CompactCompare = on; c.Save(); Draw(); }));
            body.Children.Add(Ui.Switch("Iconos", c.Icons, SetIcons));
            body.Children.Add(Ui.Switch("Precios", c.Prices, SetPrices));
            body.Children.Add(Ui.Switch("Abrir con Windows", Autostart.IsEnabled(), SetAutostart));
            body.Children.Add(Ui.Rule());
            body.Children.Add(app.SyncSettings());
            MapSettings();
            Label("Personaje", null);
            var builds = Settings.Builds();
            int current = Array.FindIndex(builds, f => f.FullName == c.Source);
            var names = new[] { Lang.T("Mi personaje importado") }.Concat(builds.Select(f => Path.GetFileNameWithoutExtension(f.Name))).ToArray();
            body.Children.Add(Ui.Menu(names[current + 1], names, i => PickBuild(i == 0 ? "" : builds[i - 1].FullName)));
            Label("Liga para la tienda", "Vacío: la de tu personaje (" + app.League + ").");
            Input(c.TradeLeague, v => { c.TradeLeague = v.Trim(); c.Save(); Status("Liga guardada: " + app.League + "."); });
            Label("Tecla del panel", null);
            Input(c.PanelKey, v =>
            {
                if (!Hotkey.TryParse(v, out _, out _)) { Status("No entendimos esa tecla."); return; }
                c.PanelKey = v.Trim(); c.Save(); Status("Tecla guardada."); app.RefreshHotkey();
            });

            Label("Solapa", null);
            var side = new WrapPanel();
            side.Children.Add(Ui.Chip("Derecha", c.DockSide != "left", () => SetSide("right")));
            side.Children.Add(Ui.Chip("Izquierda", c.DockSide == "left", () => SetSide("left")));
            body.Children.Add(side);

            Label("Transparencia", null);
            var step = new StackPanel { Orientation = Orientation.Horizontal };
            var value = Ui.Text(c.Opacity + "%", "Text", 14, true);
            value.Width = 56; value.TextAlignment = TextAlignment.Center; value.VerticalAlignment = VerticalAlignment.Center;
            step.Children.Add(Ui.Button("−", () => SetOpacity(c.Opacity - 5)));
            step.Children.Add(value);
            step.Children.Add(Ui.Button("+", () => SetOpacity(c.Opacity + 5)));
            body.Children.Add(step);


            body.Children.Add(Ui.Rule(14));
            body.Children.Add(Ui.Text("This product isn't affiliated with or endorsed by Grinding Gear Games in any way.", "Soft", 12));
            body.Children.Add(Ui.Text("Cálculos de Path of Building Community (licencia MIT).", "Soft", 12));
            var ver = new WrapPanel();
            var vt = Ui.Text("PoB Overlay " + typeof(App).Assembly.GetName().Version.ToString(3), "Soft", 12);
            vt.VerticalAlignment = VerticalAlignment.Center; vt.Margin = new Thickness(0, 0, 10, 0);
            ver.Children.Add(vt);
            var look = Ui.Search(() => app.LookForUpdate(true), "Buscar actualizaciones");
            look.IsEnabled = !app.Checking;
            look.Margin = new Thickness(0, 0, 8, 0);
            ver.Children.Add(look);
            ver.Children.Add(Ui.Icon("\uE8A5", "Novedades", ShowNews));
            var result = new StackPanel { MaxWidth = 220, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10,0,0,0) };
            if (app.UpdateNote != "") result.Children.Add(Ui.Text(app.UpdateNote, "Soft", 12));
            if (app.ManualUpdate && app.Updater.Ready) result.Children.Add(Ui.Button("Actualizar ahora", app.InstallUpdate));
            if (app.ManualUpdate && app.Updater.Message != "") result.Children.Add(Ui.Text(app.Updater.Message, "Soft", 12));
            body.Children.Add(Ui.Row(ver, result));

        }

        void PickBuild(string file) { app.Settings.Source = file; app.Settings.Save(); app.Reload(); Draw(); }
        void SetIcons(bool on) { app.Settings.Icons = Icons.On = on; app.Settings.Save(); Draw(); }
        void SetPrices(bool on) { app.Settings.Prices = on; app.Settings.Save(); Draw(); }
        void SetTheme(string t) { app.Settings.Theme = t; app.Settings.Save(); Ui.Apply(t, app.Settings.Opacity); Draw(); }
        void SetSide(string side) { app.Settings.DockSide = side; app.Settings.Save(); app.Arrange(); Draw(); }

        void SetOpacity(int v)
        {
            v = Math.Max(50, Math.Min(100, v));
            app.Settings.Opacity = v; app.Settings.Save();
            Ui.Apply(app.Settings.Theme, v);
            Draw();
        }

        void Choice(string label, bool on, Action pick)
        {
            var b = Ui.Button("", pick, true);
            var line = new StackPanel { Orientation = Orientation.Horizontal };
            line.Children.Add(new TextBlock { Text = on ? "●" : "○", Width = 20 });
            line.Children.Add(Ui.Text(label, on ? "Gold" : "Soft", 13));
            b.Content = line;
            b.HorizontalContentAlignment = HorizontalAlignment.Left;
            b.Margin = new Thickness(-8, 0, -8, 0);
            b.Padding = new Thickness(8, 4, 8, 4);
            if (on) b.Res(Control.ForegroundProperty, "Text");
            body.Children.Add(b);
        }

        void Label(string title, string help, string tip = null)
        {
            var t = Ui.Text(title, "Text", 13, true);
            t.Margin = new Thickness(0, body.Children.Count == 0 ? 0 : 16, 0, 3);
            if (tip != null) t.ToolTip = tip;
            body.Children.Add(t);
            if (help == null) return;
            var h = Ui.Text(help, "Soft", 12);
            h.Margin = new Thickness(0, 0, 0, 5);
            body.Children.Add(h);
        }

        void Input(string value, Action<string> save)
        {
            var i = Ui.Box(value);
            i.Padding = new Thickness(6, 3, 6, 3);
            var last = value;
            void Commit() { if (i.Text != last) { last = i.Text; save(i.Text); } }
            i.LostKeyboardFocus += (s, e) => Commit();
            i.KeyDown += (s, e) => { if (e.Key == Key.Enter) Commit(); };
            body.Children.Add(i);
        }
    }
}
