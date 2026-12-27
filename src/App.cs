using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;
using Forms = System.Windows.Forms;

namespace PobOverlay
{
    static class Hotkey
    {
        public static bool TryParse(string s, out uint mods, out uint vk)
        {
            mods = 0; vk = 0;
            foreach (var raw in (s ?? "").Split('+'))
            {
                var p = raw.Trim().ToLowerInvariant();
                if (p == "alt") mods |= 1;
                else if (p == "ctrl") mods |= 2;
                else if (p == "shift") mods |= 4;
                else if (vk == 0 && p.Length > 0 && Enum.TryParse(p.Length == 1 && char.IsDigit(p[0]) ? "D" + p : p, true, out Key k) && k != Key.None) vk = (uint)KeyInterop.VirtualKeyFromKey(k);
                else return false;
            }
            return vk != 0;
        }
    }

    partial class App : Application
    {
        public Settings Settings { get; } = Settings.Load();
        public Engine Engine { get; }
        public Node State { get; internal set; }
        /// <summary>Sube cada vez que se carga un personaje: las vistas que dependen de él se enteran.</summary>
        public int StateVersion { get; private set; }
        public string SourceNote { get; private set; } = "";
        string stateLeague = "";
        public string Problem { get; private set; }
        public bool Quitting { get; private set; }
        public List<Compared> History { get; } = new List<Compared>();

        /// <summary>Recién actualizada: se abre sola para mostrar las novedades.</summary>
        public bool JustUpdated { get; set; }
        readonly bool anyWindow;
        readonly DispatcherTimer reloadSoon = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
        readonly DispatcherTimer gameCheck = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromSeconds(30) };
        CompareWindow compare;
        PanelWindow panel;
        DockWindow dock;
        IntPtr gameWindow;
        bool panelOpen, pinned, front;
        Forms.NotifyIcon tray;
        HwndSource messages;
        readonly List<FileSystemWatcher> watchers = new List<FileSystemWatcher>();
        string owner = "", loaded = "";
        /// <summary>Clave del personaje cargado: guarda sus elecciones en los ajustes.</summary>
        public string Owner => owner;
        internal string LastStone,StoneOwner;
        public string League => Settings.TradeLeague != "" ? Settings.TradeLeague : stateLeague != "" ? stateLeague : "Standard";
        public readonly Updater Updater = new Updater();
        public Prices Prices { get; }
        Native.WinEventProc onForeground;
        IntPtr hook;
        bool hotkeyOn;
        int compareId;
        readonly SemaphoreSlim loadGate = new SemaphoreSlim(1);

        readonly string[] shots;

        public App(bool anyWindow, string[] shots = null)
        {
            this.anyWindow = anyWindow;
            this.shots = shots;
            Engine = new Engine(Settings.FindPob);
            Engine.Failed += () => Dispatcher.BeginInvoke(new Action(() =>
            {
                if (Quitting) return;
                bool recover = State != null && !Importing && (panel.IsVisible || Native.GameRunning());
                InvalidateState();
                StateChanged();
                if (recover) { reloadSoon.Stop(); reloadSoon.Start(); }
            }));
            Prices = new Prices(() => League, () => Settings.Prices, Engine);
            ShutdownMode = ShutdownMode.OnExplicitShutdown;
        }

        protected override void OnStartup(StartupEventArgs e)
        {
            base.OnStartup(e);
            DispatcherUnhandledException += (s, x) => { Log.Write(x.Exception.ToString()); panel?.Status(x.Exception.Message); x.Handled = true; };
            Lang.English = Settings.Language == "en";
            Ui.Apply(Settings.Theme, Settings.Opacity);
            Icons.On = Settings.Icons;
            MarketQuote.RestorePause(System.IO.Path.Combine(PobOverlay.Settings.Folder,"trade-wait.txt"));
            compare = new CompareWindow();
            compare.Dismissed += () => ++compareId;
            panel = new PanelWindow(this);
            dock = new DockWindow();
            dock.SetShortcuts(Settings.Shortcuts);
            sync.Schedule(DateTime.UtcNow, Settings.SyncMinutes);
            if (shots != null) { RunShots(); return; }
            messages = new HwndSource(new HwndSourceParameters("PobOverlayMessages") { ParentWindow = new IntPtr(-3), Width = 0, Height = 0, WindowStyle = 0 });
            messages.AddHook(OnMessage);
            dock.Clicked += TogglePanel;
            dock.Navigate += page => { panel.Select(page); ShowPanel(false); };
            dock.Dragged += DragDock;
            panel.GuideChanged += () => { dock.SetNext(panel.GuideNext()); Arrange(); };
            dock.DragEnded += () => { Settings.Save(); Arrange(); };
            if (!Native.AddClipboardFormatListener(messages.Handle)) Log.Write("no se pudo escuchar el portapapeles");

            onForeground = (a, b, c, d, f, g, h) => ForegroundChanged();
            hook = Native.SetWinEventHook(Native.EVENT_SYSTEM_FOREGROUND, Native.EVENT_SYSTEM_FOREGROUND, IntPtr.Zero, onForeground, 0, 0, 0);

            tray = new Forms.NotifyIcon { Text = "PoB Overlay", Icon = MakeIcon(), Visible = true, ContextMenuStrip = new Forms.ContextMenuStrip() };
            tray.ContextMenuStrip.Items.Add("Abrir panel", null, (s, x) => ShowPanel(true));
            tray.ContextMenuStrip.Items.Add("Cerrar", null, (s, x) => Quit());
            tray.ContextMenuStrip.Opening += (_, e) =>
            {
                tray.ContextMenuStrip.Items[0].Text = Lang.T("Abrir panel");
                tray.ContextMenuStrip.Items[1].Text = Lang.T("Cerrar");
            };
            tray.MouseClick += (s, x) => { if (x.Button == Forms.MouseButtons.Left) ShowPanel(true); };

            reloadSoon.Tick += (s, x) => { reloadSoon.Stop(); if (!Importing && (Engine.Running || panel.IsVisible || Native.GameRunning())) Reload(); };
            gameCheck.Tick += (s, x) =>
            {
                CheckSync();
                if (Engine.Running && !Importing && !panel.IsVisible && !anyWindow && !Native.GameRunning()) { Engine.Stop(); InvalidateState(); }
            };
            gameCheck.Start();
            playTimer.Tick+=PollSession; playTimer.Start();
            Watch(Settings.BuildsFolder, "*.xml", true);
            Watch(Settings.FindPob(), Settings.ImportFile, false);
            ForegroundChanged();
            if (JustUpdated) ShowPanel(true);
            else if (anyWindow || panel.HasNews) ShowPanel(false); // con novedades, se muestra una vez al entrar al juego
            Updater.CleanLeftovers();
            LookForUpdate();
        }

        public bool ManualUpdate { get; private set; }
        public bool Checking { get; private set; }
        /// <summary>Lo que se le muestra al jugador junto al botón de buscar actualizaciones.</summary>
        public string UpdateNote { get; private set; } = "";
        readonly DispatcherTimer updateCheck = new DispatcherTimer { Interval = TimeSpan.FromHours(6) };

        /// <summary>Una consulta al abrir y otra cada 6 horas. La descarga queda lista y se instala cuando el jugador acepta o al cerrar.</summary>
        public async void LookForUpdate(bool manual = false)
        {
            if (Checking || Quitting) return;
            ManualUpdate = manual;
            if (Updater.Ready) { UpdateNote = manual ? "Ya hay una versión lista." : ""; panel.Redraw(); return; }
            Checking = true; UpdateNote = manual ? "Buscando…" : "";
            panel.Redraw();
            try
            {
                var found = await Updater.Check();
                if (found == null) UpdateNote = !manual ? "" : Updater.Failed ? "No pudimos consultar. Revisá tu conexión." : "Ya tenés la última versión.";
                else
                {
                    if (manual) { UpdateNote = "Bajando la " + found.Version + "…"; panel.Redraw(); }
                    await Updater.Download(found);
                    UpdateNote = "";
                }
            }
            finally { Checking = false; panel.Redraw(); }
        }

        public void InstallUpdate()
        {
            Engine.Stop(); // usa los mismos archivos que se reemplazan
            tray.Visible = false;
            if (Updater.ApplyAndRestart()) return;
            tray.Visible = true;
            InvalidateState();
            Reload();
        }

        async void RunShots()
        {
            try { await Shots.Run(this, panel, compare, dock, shots[0], shots[1]); }
            catch (Exception e) { Log.Write(e.ToString()); }
            Engine.Dispose();
            Environment.Exit(0);
        }

        void Watch(string folder, string filter, bool deep)
        {
            if (folder == null || !Directory.Exists(folder)) return;
            var watcher = new FileSystemWatcher(folder, filter) { IncludeSubdirectories = deep };
            FileSystemEventHandler changed = (s, x) => Dispatcher.BeginInvoke(new Action(() =>
            {
                if (Importing) return;
                reloadSoon.Stop();
                reloadSoon.Start();
            }));
            watcher.Changed += changed;
            watcher.Created += changed;
            watcher.Renamed += (s, x) => changed(s, x);
            watcher.EnableRaisingEvents = true;
            watchers.Add(watcher);
        }

        static Icon MakeIcon()
        {
            using (var file = typeof(App).Assembly.GetManifestResourceStream("app.ico")) return new Icon(file, Forms.SystemInformation.SmallIconSize);
        }

        void ForegroundChanged()
        {
            bool game = Native.IsGame(Native.ForegroundProcess());
            if (game) gameWindow = Native.GetForegroundWindow();
            front = game || anyWindow || OwnForeground();
            SetHotkey(game || panel.IsActive || anyWindow);
            if (!game && compare.IsVisible && !anyWindow) compare.Dismiss();
            if (game && State == null && Problem == null && !Engine.Running) Reload();
            Arrange();
        }

        static bool OwnForeground()
        {
            Native.GetWindowThreadProcessId(Native.GetForegroundWindow(), out var pid);
            return pid == (uint)System.Diagnostics.Process.GetCurrentProcess().Id;
        }

        bool Detached
        {
            get
            {
                var c = Settings;
                var v = new Rect(SystemParameters.VirtualScreenLeft, SystemParameters.VirtualScreenTop, SystemParameters.VirtualScreenWidth, SystemParameters.VirtualScreenHeight);
                return c.PanelLeft != null && c.PanelTop != null && v.Contains(new Rect(c.PanelLeft.Value, c.PanelTop.Value, 100, 60));
            }
        }

        /// <summary>Muestra u oculta solapa y panel, y los acomoda en el borde del monitor del juego. Sin animaciones.</summary>
        public void Arrange()
        {
            if (shots != null) return;
            bool showDock = front, showPanel = panelOpen && (front || pinned), detached = Detached;
            if (showDock && !dock.IsVisible) dock.Show();
            if (showPanel) panel.Present(detached);
            if (showDock || showPanel && !detached)
            {
                var monitor = Native.MonitorOf(gameWindow);
                Placement p = default;
                for (int i = 0; i < 2; i++) // dos veces: al cambiar de monitor cambia la escala, y con ella el tamaño
                {
                    p = DockMath.Place(monitor, Settings.DockSide == "left", Settings.DockAt, (int)Math.Round(Ui.DockWidth * dock.Dpi), (int)Math.Round(dock.WantedHeight * dock.Dpi), panel.PhysicalWidth, panel.PhysicalHeight);
                    if (showDock) dock.Put(p.Dock);
                    if (showPanel && !detached) panel.Put(p.Panel);
                }
                dock.SetSide(p.Left, showPanel);
                dock.Highlight(showPanel ? panel.ActivePage : null);
            }
            if (!showDock && dock.IsVisible) dock.Hide();
            if (!showPanel && panel.IsVisible) panel.Hide();
        }

        /// <summary>La solapa se agarra y se mueve a lo largo del borde; pasando la mitad del monitor salta al otro.</summary>
        void DragDock(Native.POINT at, int grabY)
        {
            DockMath.Drag(Native.MonitorOf(gameWindow), at.X, at.Y, grabY, (int)Math.Round(dock.WantedHeight * dock.Dpi), out var left, out var y);
            Settings.DockSide = left ? "left" : "right";
            Settings.DockAt = y;
            Arrange();
        }

        public void TogglePanel()
        {
            panelOpen = !panelOpen || !panel.IsVisible;
            pinned = false;
            if (panelOpen && State == null) Reload();
            Arrange();
        }

        public void HidePanel() { panelOpen = pinned = false; Arrange(); }

        void ShowPanel(bool pin)
        {
            panelOpen = true; pinned = pin;
            if (State == null) Reload();
            Arrange();
        }

        public void Detach(double left, double top) { Settings.PanelLeft = left; Settings.PanelTop = top; Settings.Save(); Arrange(); }
        public void Reattach() { Settings.PanelLeft = Settings.PanelTop = null; Settings.Save(); Arrange(); }

        void SetHotkey(bool on)
        {
            if (on == hotkeyOn) return;
            if (!on) { Native.UnregisterHotKey(messages.Handle, 1); hotkeyOn = false; return; }
            if (!Hotkey.TryParse(Settings.PanelKey, out var mods, out var vk)) return;
            hotkeyOn = Native.RegisterHotKey(messages.Handle, 1, mods | 0x4000, vk);
            if (!hotkeyOn) panel.Status("Otra aplicación ya usa " + Settings.PanelKey + ".");
        }

        public void RefreshHotkey() { SetHotkey(false); SetHotkey(true); }

        IntPtr OnMessage(IntPtr h, int msg, IntPtr w, IntPtr l, ref bool handled)
        {
            if (msg == Native.WM_HOTKEY) { TogglePanel(); }
            else if (msg == Native.WM_CLIPBOARDUPDATE) ClipboardChanged();
            return IntPtr.Zero;
        }

        public List<object> Weights() => panel.Weights();

        /// <summary>El puntaje usa los pesos que el jugador eligió en la Tienda.</summary>
        internal Dictionary<string, object> CompareArgs(string text)
        {
            var args = new Dictionary<string, object> { ["text"] = text };
            var weights = Weights();
            if (weights.Count > 0) args["weights"] = weights;
            if (GameText.TitleOf(text) != null) args["translated"] = true;
            return args;
        }

        int copyId;

        /// <summary>El Ctrl+C llegó pero no se puede usar: se explica junto al cursor y queda escrito en el panel.</summary>
        void CopyProblem(string why)
        {
            ++compareId;
            Native.GetCursorPos(out var at);
            compare.Message(at, why);
            panel.Status(why);
        }

        /// <summary>Un Ctrl+C del jugador, una lectura. Todo lo que no sea un item del juego se ignora.</summary>
        async void ClipboardChanged()
        {
            if (!anyWindow && !Native.IsGame(Native.ForegroundProcess())) return;
            int copy = ++copyId;
            string text = null;
            for (int attempt = 1; ; attempt++)
            {
                try { text = Clipboard.ContainsText() ? Clipboard.GetText() : null; break; }
                catch (System.Runtime.InteropServices.COMException e)
                {
                    if (attempt == 3)
                    {
                        Log.Write("portapapeles: " + e.Message);
                        CopyProblem(Lang.English ? "Another program is blocking the clipboard. Close clipboard managers or remote desktop apps and copy again."
                            : "Otro programa está bloqueando el portapapeles. Cerrá los administradores de portapapeles o de escritorio remoto y volvé a copiar.");
                        return;
                    }
                }
                await Task.Delay(150);
                if (copy != copyId || !anyWindow && !Native.IsGame(Native.ForegroundProcess())) return;
            }
            if (text == null || text.Length > 20000) return;
            if(text.StartsWith("Clase de objeto:") || text.StartsWith("Clase de objetos:"))
            {
                var category=text.Split('\n')[0].Split(':').Last().Trim();
                if(MapRules.IsMap(category) && Settings.MapAlerts) text="Item Class: "+category+text.Substring(text.Split('\n')[0].Length);
            }
            var spanish = SpanishItem.Read(text);
            string untranslated = null;
            if (spanish != null)
            {
                text = spanish.Text;
                GameText.ShowAs(text, spanish.Title);
                if (spanish.Missing.Count > 0)
                {
                    untranslated = Lang.English ? spanish.Missing.Count + " lines not translated: they don’t count" : spanish.Missing.Count == 1 ? "1 propiedad sin traducir: no se cuenta" : spanish.Missing.Count + " propiedades sin traducir: no se cuentan";
                    foreach (var line in spanish.Missing) Log.Write("sin traducir: " + line);
                }
            }
            if (GameText.IsForeignItem(text))
            {
                Log.Write("item en un idioma que no leemos");
                CopyProblem(Lang.English ? "This item is in a language we can’t read. Set the game to English or Spanish in its options and copy again."
                    : "No podemos leer objetos en este idioma. Poné el juego en español o en inglés desde sus opciones y volvé a copiar.");
                return;
            }
            if (!GameText.IsItem(text)) return;
            Native.GetCursorPos(out var at);
            if ((Keyboard.Modifiers & (ModifierKeys.Control | ModifierKeys.Shift)) == (ModifierKeys.Control | ModifierKeys.Shift))
            {
                var normal = ItemText.Parse(text);
                if (normal.Rarity == "Normal" && normal.Name.Length > 0 && normal.Name.Length <= 100)
                {
                    try { Trade.Open(Trade.NormalBase(normal.Name), League); }
                    catch (Exception e) { compare.Message(at,e.Message); }
                    return;
                }
            }
            int id = ++compareId;
            var item = ItemText.Parse(text);
            if(Settings.MapAlerts && MapRules.IsMap(item.Class))
            {
                LastStone=text;StoneOwner=RuleKey;
                compare.Waystone(at,text,MapRules.Review(text,Rules(),Lang.English,State));
                panel?.Changed();
                return;
            }
            string price = Lang.English ? "Checking price…" : "Consultando precio…";
            panel.CraftCopy(text,item,price);
            compare.Copied(at,text,price,untranslated);
            string completedQuote=null;
            async Task Check()
            {
                string lg = League;
                SaleSignal signal=null;double? current=null;
                try
                {
                    await Task.Yield();
                    if(id!=compareId || !compare.IsVisible || lg!=League)return;
                    string quote = await Prices.Lookup(text,()=>id==compareId && compare.IsVisible,History,value=>{if(id==compareId && lg==League) {current=value;panel.CraftValue(text,value);}},read=>signal=read,
                        stage=>{if(id==compareId && lg==League && compare.IsVisible){price=stage;compare.SetPrice(stage);}});
                    if (id != compareId || lg != League) return;
                    if (quote != null) price = quote;
                }
                catch (Exception e)
                {
                    price = Lang.English ? "Price lookup failed" : "No se pudo consultar el precio";
                    Log.Write("precio: "+e.Message);
                }
                if (id == compareId && lg==League)
                {
                    panel.CraftQuote(text,price);
                    completedQuote=price;
                    compare.SetPrice(price);
                    if(item.Rarity=="Normal" || item.Rarity=="Magic" || item.Rarity=="Rare")
                        _=panel.AdviseDrop(text,signal,current,()=>id==compareId && lg==League && compare.IsVisible,compare);
                    var entry=History.LastOrDefault(x=>x.Text==text && x.League==lg);
                    if(entry!=null){entry.Quote=price;StateChanged();}
                }
            }
            string initialLeague = League;
            var checking = Check();
            try
            {
                if (State == null) await LoadBuild();
                if (id != compareId || !compare.IsVisible) return;
                if (League != initialLeague) {completedQuote=null; checking = Check();}
                int version = StateVersion;
                var key = ComparisonKey;
                var r = await Engine.Call("compare", CompareArgs(text));
                if (id != compareId || version != StateVersion || !compare.IsVisible) return;
                if (r["recognized"].True)
                {
                    if (key != ComparisonKey || r["fallback"].True || Weights().Count == 0)
                    {
                        compare.SetPrice(Lang.T("Revisá los pesos en Market y volvé a copiar."));
                        return;
                    }
                    Remember(text,r,completedQuote,key);
                    compare.Result(at,r,compact:Settings.CompactCompare,copiedText:text,protect:panel.Protect);
                    compare.SetPrice(price);
                }
            }
            catch (Exception e)
            {
                Log.Write("comparar: " + e.Message);
                if (id == compareId) compare.Problem(e.Message);
            }
            await checking;
        }

        public void ShowPair(Node result)
        {
            ++compareId;
            Native.GetCursorPos(out var at);
            compare.Result(at, result, compact: Settings.CompactCompare, protect:panel.Protect);
        }

        internal static List<string> PriceLines(Price p, int stack)
        {
            var lines = new List<string> { p.Text };
            if (stack > 1) lines.Add("Las " + stack + ": " + p.Times(stack));
            if (p.Week != null && Math.Abs(p.Week.Value) >= 0.05) lines.Add(Prices.Percent(p.Week.Value) + " en la semana");
            return lines;
        }


        void StateChanged()
        {
            UpdateSession();
            panel.Changed();
        }

        void InvalidateState()
        {
            State = null;
            SourceNote = "";
            StateVersion++;
        }

        public string ComparisonKey => StateVersion + "|" + League + "|" + Json.Write(Weights());

        static bool Measure(Compared item, Node result, string key)
        {
            if (result["equippedIn"].Exists || result["fallback"].True) return false;
            var positions = Shopping.OrderComparison(result, false).Select(OfferPosition.Read).ToList();
            if (positions.Count == 0) return false;
            item.Positions = positions;
            item.WeightKey = key;
            return true;
        }

        public void Remember(string text, Node r, string quote = null, string key = null)
        {
            var item = History.FirstOrDefault(x => x.Text == text && x.League == League) ?? new Compared {
                League = League, Text = text, Name = r["item"]["name"].Text, Title = r["item"]["title"].Text,
                Base = r["item"]["base"].Text, Rarity = r["item"]["rarity"].Text,
                Currency = string.IsNullOrEmpty(Settings.TradeCurrency) ? "chaos" : Settings.TradeCurrency
            };
            if (!Measure(item, r, key ?? ComparisonKey)) return;
            item.Quote = quote;
            History.Remove(item);
            History.Add(item);
            if (History.Count > 50) History.RemoveAt(0);
            StateChanged();
        }

        public bool Measuring { get; private set; }
        public async void RefreshOffers()
        {
            if (Measuring || State == null) return;
            if (Weights().Count == 0) { panel.Status("Elegí al menos un peso en Market."); return; }
            Measuring = true;
            var key = ComparisonKey;
            int missed = 0;
            panel.Redraw();
            try
            {
                foreach (var item in History.Where(h => h.League == League && h.WeightKey != key).ToArray())
                {
                    if (key != ComparisonKey || State == null) break;
                    if (!History.Contains(item)) continue;
                    var result = await Engine.Call("compare", CompareArgs(item.Text));
                    if (key != ComparisonKey || State == null) break;
                    if (!Measure(item, result, key)) missed++;
                }
                if (missed > 0) panel.Status("Sin medición válida para " + missed + " objeto(s). Revisá pesos y equipo.");
            }
            catch (Exception e) { panel.Status("No se pudo recalcular. " + e.Message); }
            finally { Measuring = false; panel.Redraw(); }
        }

        public enum NextStep { None, Login, Connect }
        public bool Importing { get; private set; }
        /// <summary>Cómo va la importación, para mostrarlo junto al botón.</summary>
        public string ImportNote { get; private set; } = "";
        public bool ImportFailed { get; private set; }
        /// <summary>Lo que el jugador puede hacer ahora, además de actualizar.</summary>
        public NextStep ImportNext { get; private set; }
        /// <summary>Parte hecha, de 0 a 1.</summary>
        public double ImportDone { get; private set; }
        /// <summary>Cómo está Path of Building; null mientras no se sepa.</summary>
        public PobLink.State? Pob { get; private set; }
        public bool CanCancel => cancel != null;
        CancellationTokenSource cancel;
        bool looking;

        void Note(string text, bool busy, double part = 0, NextStep next = NextStep.None, bool failed = false)
        {
            ImportNote = text; Importing = busy; ImportDone = part; ImportNext = next; ImportFailed = failed;
            if (!busy) cancel = null;
            panel.Status(text);
            panel.Redraw();
        }

        /// <summary>Mira si Path of Building está abierto y conectado. Se llama seguido mientras el panel está a la vista.</summary>
        public async void LookAtPob()
        {
            if (looking || shots != null) return;
            looking = true;
            try
            {
                var pob = Settings.FindPob();
                var now = pob == null ? (PobLink.State?)null : await Task.Run(() => PobLink.StateOf(pob));
                if (now != Pob) { Pob = now; panel.UpdateConnection(); }
            }
            catch (Exception e) { Log.Write("estado de PoB: " + e.Message); }
            finally { looking = false; }
        }

        string PobDir() => Settings.FindPob() ?? throw new PobLink.Failed("No encontramos Path of Building instalado.");

        public void CancelImport() => cancel?.Cancel();

        /// <summary>Trae el personaje de ahora con Path of Building y pone al día lo que depende de él. Si hace falta conectarlo, también lo hace.</summary>
        public void Import() => StartImport(false);

        static string EquipmentKey(string json)
        {
            if(string.IsNullOrWhiteSpace(json) || !json.TrimStart().StartsWith("{")) return "";
            return Json.Write(Json.Read(json)["character"]["equipment"].OrderBy(i=>i["inventoryId"].Text).Select(i=>new {
                slot=i["inventoryId"].Text,id=i["id"].Text,name=i["name"].Text,baseType=i["baseType"].Text,
                lines=new[]{"implicitMods","explicitMods","runeMods","enchantMods","craftedMods","fracturedMods"}.Select(k=>i[k].Select(m=>m.Text).ToArray()).ToArray(),
                properties=i["properties"].Select(p=>p["values"].SelectMany(v=>v.Select(x=>x.Text)).ToArray()).ToArray()
            }).ToArray());
        }

        async void StartImport(bool automatic)
        {
            if (Importing) return;
            hiddenImport = false;
            using var attempt = new CancellationTokenSource();
            cancel = attempt;
            Note("Importando…", true, 0.05);
            try
            {
                var pob = PobDir();
                var text = Settings.ReadCharacter(out _) ?? throw new PobLink.Failed("La primera vez, importá tu personaje desde Path of Building, en Import/Export.", PobLink.Why.Login);
                var name = Json.Read(text)["character"]["name"].Text;
                if (string.IsNullOrWhiteSpace(name)) throw new PobLink.Failed("Importá tu personaje desde Path of Building, en Import/Export.", PobLink.Why.Login);
                Note("Importando a " + name + "…", true, 0.15);
                if (automatic && name != owner) { Reload(); throw new OperationCanceledException(); }
                var work = PobLink.Import(pob, name, attempt.Token, () => { hiddenImport = true; Note("Importando a " + name + " en segundo plano…", true, 0.25); });
                for (int i = 1; !work.IsCompleted; i++)
                {
                    await Task.WhenAny(work, Task.Delay(500));
                    ImportDone = Math.Max(ImportDone, Math.Min(0.7, 0.15 + i * 0.02));
                    panel.ImportPart();
                }
                var fresh = await work;
                attempt.Token.ThrowIfCancellationRequested();
                cancel = null;
                var when = DateTime.Now;
                if (automatic && (Settings.Source != "" || name != owner || Settings.SyncMinutes == 0))
                    throw new OperationCanceledException();
                Settings.CacheCharacter(fresh, when);
                if (fresh == loaded && name == owner && Settings.Source == "" && State != null && Engine.Running && Problem == null)
                {
                    Session.Record(name,Json.Read(fresh)["character"]["experience"].Number,when.ToUniversalTime());
                    SourceNote = $"{name}, verificado el {when:d/M} a las {when:HH:mm}";
                    UpdateSession();
                    Note((Lang.English ? "PoB returned the same equipment · " : "PoB devolvió el mismo equipo · ") + when.ToString("HH:mm:ss"), false, 1);
                    return;
                }
                bool sameEquipment = State != null && name == owner && Settings.Source == "" && loaded != null
                    && EquipmentKey(loaded)==EquipmentKey(fresh);
                Note("Calculando…", true, 0.75);
                reloadSoon.Stop();
                await LoadFreshBuild(fresh, when);
                StateChanged();
                Note((sameEquipment
                    ? (Lang.English ? "PoB returned the same equipment · " : "PoB devolvió el mismo equipo · ")
                    : (Lang.English ? "Character updated · " : "Personaje actualizado · ")) + when.ToString("HH:mm:ss"), false, 1);
            }
            catch (OperationCanceledException) { Note("Cancelado.", false); }
            catch (Exception e)
            {
                Log.Write("importar: " + e.Message);
                var why = (e as PobLink.Failed)?.Why ?? PobLink.Why.Other;
                string reason=why==PobLink.Why.Login && State!=null
                    ? (Lang.English ? "Old gear shown · sign in to PoB and import in Import/Export." : "Equipo anterior · iniciá sesión en PoB e importá desde Import/Export.")
                    : e.Message;
                Note(reason, false, 0, why == PobLink.Why.Login ? NextStep.Login : why == PobLink.Why.NotListening ? NextStep.Connect : NextStep.None, true);
            }
            finally
            {
                hiddenImport = false;
                sync.Schedule(DateTime.UtcNow, Settings.SyncMinutes, ImportFailed, ImportNext == NextStep.Login);
                LookAtPob();
                panel.UpdateConnection();
            }
        }

        /// <summary>Lo cierra como con su cruz y lo vuelve a abrir desde acá. Si venís del juego, queda minimizado.</summary>
        async Task Connect(string pob)
        {
            bool fromGame = Native.IsGame(Native.ForegroundProcess());
            cancel = new CancellationTokenSource();
            var stop = cancel.Token;
            Note("Conectando: cerramos Path of Building y lo abrimos de nuevo…", true, 0.1);
            if (!await PobLink.Reopen(pob, fromGame, stop, () => Note("Path of Building te pregunta por los cambios sin guardar. Contestale y seguimos.", true, 0.1)))
                throw new PobLink.Failed("Path of Building sigue abierto sin conectar.", PobLink.Why.NotListening);
            cancel = null;
            Note("Abriendo Path of Building, unos 15 segundos…", true, 0.2);
            if (!await PobLink.Listening(pob, CancellationToken.None)) throw new PobLink.Failed("Path of Building no terminó de abrir.", PobLink.Why.NotListening);
            Pob = PobLink.State.Connected;
        }

        /// <summary>Cuando quedó sin responder: lo vuelve a abrir conectado y sigue con la importación.</summary>
        public async void Reconnect()
        {
            if (Importing) return;
            Note("Conectando…", true, 0.05);
            try { await Connect(PobDir()); }
            catch (OperationCanceledException) { Note("Cancelado.", false); return; }
            catch (Exception e) { Log.Write("conectar: " + e.Message); Note(e.Message, false, 0, NextStep.Connect, true); return; }
            Importing = false;
            Import();
        }

        /// <summary>Muestra Path of Building: si está cerrado, lo abre ya conectado.</summary>
        public void OpenPob()
        {
            if (Importing) return;
            try
            {
                var pob = PobDir();
                if (PobLink.StateOf(pob) != PobLink.State.Closed) { PobLink.BringUp(pob); return; }
                PobLink.Open(pob);
                Note("Abriendo Path of Building, ya conectado.", false);
            }
            catch (Exception e) { Log.Write("abrir PoB: " + e.Message); Note(e.Message, false, 0, NextStep.None, true); }
        }

        public async void Reload()
        {
            Problem = null;
            StateChanged();
            try { await LoadBuild(); }
            catch (Exception e) { Log.Write("cargar: " + e.Message); Problem = e.Message; panel.Status(e.Message); }
            StateChanged();
        }

        public Task LoadBuild() => LoadFreshBuild(null, default(DateTime));

        async Task LoadFreshBuild(string fresh, DateTime importedAt)
        {
            await loadGate.WaitAsync();
            try { await LoadBuildCore(fresh, importedAt); }
            finally { loadGate.Release(); }
        }

        async Task LoadBuildCore(string fresh, DateTime importedAt)
        {
            panel.Status("Actualizando tu personaje…");
            Node s;
            string key, text, note;
            var args = new Dictionary<string, object>();
            if (Settings.Source != "" && File.Exists(Settings.Source))
            {
                if (fresh != null) throw new InvalidOperationException("Guardamos el personaje actualizado. Seleccionalo para ver sus datos.");
                var file = key = Settings.Source;
                using (var f = new StreamReader(new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))) text = await f.ReadToEndAsync();
                var name = Path.GetFileNameWithoutExtension(file);
                note = $"Build guardada: {name}, {File.GetLastWriteTime(file):d/M/yyyy HH:mm}";
                args["xml"] = text; args["name"] = name;
                Remembered(key, args);
                s = await Engine.Call("load", args);
                Session.Record(key,null,DateTime.MinValue);
            }
            else
            {
                var when = importedAt;
                text = fresh ?? Settings.ReadCharacter(out when) ?? throw new Exception("Todavía no hay un personaje importado. En Path of Building, entrá a Import/Export e importá tu personaje. No hace falta guardarlo.");
                key = Json.Read(text)["character"]["name"].Text;
                note = $"{key}, importado en PoB el {when:d/M} a las {when:HH:mm}";
                args["json"] = text;
                Remembered(key, args);
                s = await Engine.Call("loadCharacter", args);
                Session.Record(key,Json.Read(text)["character"]["experience"].Number,when.ToUniversalTime());
            }
            State = s;
            StateVersion++;
            if (owner != key || stateLeague != s["league"].Text) History.Clear();
            stateLeague = s["league"].Text;
            owner = key;
            if (loaded != text) { RecentTrades.Clear(); loaded = text; } // se midieron contra otro equipo
            Problem = null;
            SourceNote = note;
            panel.Status(note);
        }

        /// <summary>Lo que el jugador eligió para este personaje viaja con la carga: el motor calcula una sola vez.</summary>
        void Remembered(string key, Dictionary<string, object> args)
        {
            if (Settings.MainSkills.TryGetValue(key, out var label)) args["mainSkill"] = label;
            if (Settings.FullDpsSkills.TryGetValue(key, out var labels) && labels.Count > 1) args["fullDps"] = labels.Cast<object>().ToList();
            if (Settings.Acts.TryGetValue(key, out var act)) args["act"] = act;
        }

        /// <summary>Acto para la penalidad de resistencias. 0: el que estima el motor.</summary>
        public async void SetAct(int act)
        {
            if (act == 0) { Settings.Acts.Remove(owner); Settings.Save(); Reload(); return; }
            try
            {
                State = await Engine.Call("setAct", new Dictionary<string, object> { ["act"] = act, ["league"] = stateLeague });
                StateVersion++;
                Settings.Acts[owner] = act;
                Settings.Save();
            }
            catch (Exception e) { panel.Status(e.Message); }
            StateChanged();
        }

        async Task SetSkill(int index)
        {
            State = await Engine.Call("setMainSkill", new Dictionary<string, object> { ["index"] = index, ["league"] = stateLeague });
            StateVersion++;
        }

        /// <summary>Mide solo esta habilidad y se olvida de las que se sumaban.</summary>
        public async void UseOnly(int index)
        {
            try
            {
                await SetSkill(index);
                Settings.MainSkills[owner] = State["skills"].First(x => x["index"].Int == index)["label"].Text;
                Settings.FullDpsSkills.Remove(owner);
                Settings.Save();
            }
            catch (Exception e) { panel.Status(e.Message); }
            StateChanged();
        }

        /// <summary>Suma el daño de varias habilidades de una vez.</summary>
        public async void ApplyFullDps(List<int> indexes)
        {
            if (indexes.Count == 0) { panel.Status("Elegí al menos una habilidad."); return; }
            if (indexes.Count == 1) { UseOnly(indexes[0]); return; }
            try
            {
                State = await Engine.Call("setFullDps", new Dictionary<string, object> { ["indexes"] = indexes.Cast<object>().ToList(), ["league"] = stateLeague });
                StateVersion++;
                Settings.FullDpsSkills[owner] = State["skills"].Where(x => indexes.Contains(x["index"].Int)).Select(x => x["label"].Text).ToList();
                Settings.Save();
                panel.Status("Sumamos el daño de " + indexes.Count + " habilidades.");
            }
            catch (Exception e) { panel.Status("No pudimos sumar: " + e.Message); }
            StateChanged();
        }

        /// <summary>Un clic, un "/exit": al volver a entrar con el personaje, el juego lee los favoritos nuevos.</summary>
        bool reloadingMarket;
        public async void ReloadMarket()
        {
            if (reloadingMarket) return;
            reloadingMarket = true;
            try
            {
                var game = gameWindow;
                await GameChat.Exit(game);

                panel.Status("Entrá de nuevo con tu personaje.");
                if (Settings.Reenter && await GameChat.ConfirmSelection(game))
                    panel.Status("Enter enviado al juego.");
            }
            catch (Exception e) { Log.Write("recargar: " + e.Message); panel.Status(e.Message); }
            finally { reloadingMarket = false; }
        }

        /// <summary>Manda la búsqueda al market del juego (con nombre) o la abre en la web (sin nombre).</summary>
        public readonly List<(string Name, string Query, string League)> RecentTrades = new List<(string, string, string)>();
        public void TradeStatus(string text) => panel.Status(text);
        public void RememberTrade(string name, string query, string league)
        {
            RecentTrades.RemoveAll(t => t.Name == name && t.League == league);
            RecentTrades.Insert(0, (name, query, league));
            if (RecentTrades.Count > 20) RecentTrades.RemoveAt(20);
        }

        public void SaveFavorite(string market, string query, string league)
        {
            try
            {
                if (!System.IO.Directory.Exists(LootView.GameFolder)) throw new System.IO.IOException("No encontramos la carpeta de Path of Exile 2 en Documentos.");
                string json = MarketSaves.FromQuery(query, market);
                MarketSaves.Add(MarketSaves.Folder, market, json);
                if (!MarketSaves.Mine(MarketSaves.Folder).Any(f => System.IO.File.ReadAllText(f) == json))
                    throw new System.IO.IOException(Lang.English ? "The game changed the favourite. Check the list." : "El juego cambió el favorito. Revisá la lista.");
                RememberTrade(market, query, league);
                panel.Status((Lang.English ? "Saved in PoE · " : "Guardado en PoE · ") + market + (Lang.English ? " · Reload Market" : " · Recargá Market"));
            }
            catch (Exception e) { panel.Status(e.Message); }
        }

        public async Task RunTrade(string cmd, Dictionary<string, object> args, string leagueOverride, string market, TradeTarget target, SavedTrades saved)
        {
            panel.Status("Armando la búsqueda…");
            try
            {
                var league = leagueOverride != "" ? leagueOverride : League;
                int revision = StateVersion;
                var query = (await Engine.Call(cmd, args))["query"].Text;
                if (revision != StateVersion) { panel.Status("Cambió tu personaje. Volvé a buscar."); return; }
                if (string.IsNullOrWhiteSpace(query)) throw new InvalidOperationException("No hay filtros disponibles para esta búsqueda.");
                if (target == TradeTarget.Saved)
                {
                    saved.Store(market, query, league);
                    return;
                }
                if (target == TradeTarget.Favorites)
                {
                    SaveFavorite(market, query, league);
                    return;
                }
                bool window = target == TradeTarget.Window && Trade.OpenWindow(query, league);
                if (target == TradeTarget.Browser) Trade.Open(query, league);
                RememberTrade(market, query, league);
                panel.Status((window ? "Ventana de comercio solicitada · " : "Búsqueda en el navegador · ") + league);
            }
            catch (Exception e) { panel.Status(e.Message); }
        }

        public void Quit()
        {
            Quitting = true;
            playTimer.Stop();
            CancelImport();
            dock.Close();
            tray.Visible = false;
            tray.Dispose();
            foreach (var w in watchers) w.Dispose();
            Native.UnhookWinEvent(hook);
            Native.RemoveClipboardFormatListener(messages.Handle);
            SetHotkey(false);
            Engine.Dispose();
            if (Updater.Ready) Updater.ApplyAtExit();
            Shutdown();
        }
    }
}
