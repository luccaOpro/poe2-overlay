using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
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

    class Compared
    {
        public string Text, Name, Title, Base, Rarity, Slot;
        public double Dps, Ehp, Score;
    }

    class App : Application
    {
        public Settings Settings { get; } = Settings.Load();
        public Engine Engine { get; }
        public Node State { get; internal set; }
        /// <summary>Sube cada vez que se carga un personaje: las vistas que dependen de él se enteran.</summary>
        public int StateVersion { get; private set; }
        string stateLeague = "";
        public string Problem { get; private set; }
        public bool Quitting { get; private set; }
        public List<Compared> History { get; } = new List<Compared>();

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
        public string League => Settings.TradeLeague != "" ? Settings.TradeLeague : stateLeague != "" ? stateLeague : "Standard";
        public readonly Updater Updater = new Updater();
        public Prices Prices { get; }
        Native.WinEventProc onForeground;
        IntPtr hook;
        bool hotkeyOn;
        int loadId, compareId;

        readonly string[] shots;

        public App(bool anyWindow, string[] shots = null)
        {
            this.anyWindow = anyWindow;
            this.shots = shots;
            Engine = new Engine(Settings.FindPob);
            Prices = new Prices(() => League, () => Settings.Prices);
            ShutdownMode = ShutdownMode.OnExplicitShutdown;
        }

        protected override void OnStartup(StartupEventArgs e)
        {
            base.OnStartup(e);
            DispatcherUnhandledException += (s, x) => { Log.Write(x.Exception.ToString()); panel?.Status(x.Exception.Message); x.Handled = true; };
            Ui.Apply(Settings.Theme, Settings.Opacity);
            Icons.On = Settings.Icons;
            compare = new CompareWindow();
            panel = new PanelWindow(this);
            dock = new DockWindow();
            if (shots != null) { RunShots(); return; }
            messages = new HwndSource(new HwndSourceParameters("PobOverlayMessages") { ParentWindow = new IntPtr(-3), Width = 0, Height = 0, WindowStyle = 0 });
            messages.AddHook(OnMessage);
            dock.Clicked += TogglePanel;
            dock.Dragged += DragDock;
            panel.GuideChanged += () => { dock.SetNext(panel.GuideNext()); Arrange(); };
            dock.DragEnded += () => { Settings.Save(); Arrange(); };
            if (!Native.AddClipboardFormatListener(messages.Handle)) Log.Write("no se pudo escuchar el portapapeles");

            onForeground = (a, b, c, d, f, g, h) => ForegroundChanged();
            hook = Native.SetWinEventHook(Native.EVENT_SYSTEM_FOREGROUND, Native.EVENT_SYSTEM_FOREGROUND, IntPtr.Zero, onForeground, 0, 0, 0);

            tray = new Forms.NotifyIcon { Text = "PoB Overlay", Icon = MakeIcon(), Visible = true, ContextMenuStrip = new Forms.ContextMenuStrip() };
            tray.ContextMenuStrip.Items.Add("Abrir panel", null, (s, x) => ShowPanel(true));
            tray.ContextMenuStrip.Items.Add("Cerrar", null, (s, x) => Quit());
            tray.MouseClick += (s, x) => { if (x.Button == Forms.MouseButtons.Left) ShowPanel(true); };

            reloadSoon.Tick += (s, x) => { reloadSoon.Stop(); if (Engine.Running) Reload(); };
            gameCheck.Tick += (s, x) =>
            {
                if (Engine.Running && !panel.IsVisible && !anyWindow && !Native.GameRunning()) { State = null; Engine.Stop(); }
            };
            gameCheck.Start();
            Watch(Settings.BuildsFolder, "*.xml", true);
            Watch(Settings.FindPob(), Settings.ImportFile, false);
            ForegroundChanged();
            if (anyWindow) ShowPanel(false);
            Updater.CleanLeftovers();
            LookForUpdate();
        }

        public bool Checking { get; private set; }
        /// <summary>Lo que se le muestra al jugador junto al botón de buscar actualizaciones.</summary>
        public string UpdateNote { get; private set; } = "";
        readonly DispatcherTimer updateCheck = new DispatcherTimer { Interval = TimeSpan.FromHours(6) };

        /// <summary>Una consulta al abrir y otra cada 6 horas. La descarga queda lista y se instala cuando el jugador acepta o al cerrar.</summary>
        public async void LookForUpdate(bool manual = false)
        {
            if (Checking || Quitting) return;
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
            State = null;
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
            FileSystemEventHandler changed = (s, x) => Dispatcher.BeginInvoke(new Action(() => { reloadSoon.Stop(); reloadSoon.Start(); }));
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
            return args;
        }

        /// <summary>Un Ctrl+C del jugador, una lectura. Todo lo que no sea un item del juego se ignora.</summary>
        async void ClipboardChanged()
        {
            if (!anyWindow && !Native.IsGame(Native.ForegroundProcess())) return;
            string text;
            try { text = Clipboard.ContainsText() ? Clipboard.GetText() : null; }
            catch (System.Runtime.InteropServices.COMException) { return; }
            if (text == null || text.Length > 20000 || !text.StartsWith("Item Class:", StringComparison.Ordinal)) return;
            Native.GetCursorPos(out var at);
            int id = ++compareId;
            try
            {
                if (State == null) { compare.Message(at, "Cargando tu personaje…"); await LoadBuild(); if (id != compareId) return; }
                var r = await Engine.Call("compare", CompareArgs(text));
                if (id != compareId) return;
                if (!r["recognized"].True) { await ShowPrice(text, at, id); return; }
                Remember(text, r);
                compare.Result(at, r);
                if (r["item"]["rarity"].Text == "UNIQUE") UniquePrice(text, id);
            }
            catch (Exception e) { Log.Write("comparar: " + e.Message); if (id == compareId) compare.Message(at, e.Message); }
        }

        /// <summary>PoB no reconoce el item: si es moneda, runa, gema o algo con precio en poe.ninja, se muestra el precio.</summary>
        async Task ShowPrice(string text, Native.POINT at, int id)
        {
            const string unknown = "Path of Building no reconoce este item.";
            var item = ItemText.Parse(text);
            if (!Settings.Prices || item.Name == "") { compare.Message(at, unknown); return; }
            var found = Prices.Peek(item.Name);
            if (found == null)
            {
                compare.Message(at, "Buscando el precio…");
                found = await Prices.Find(item.Name, item.Class, item.Rarity == "Unique");
                if (id != compareId) return;
            }
            if (found == null) { compare.Message(at, unknown); return; }
            compare.Info(at, found.Name, PriceLines(found, item.Stack), Icons.Priced(found, 40));
        }

        internal static List<string> PriceLines(Price p, int stack)
        {
            var lines = new List<string> { p.Text };
            if (stack > 1) lines.Add("Las " + stack + ": " + p.Times(stack));
            if (p.Week != null && Math.Abs(p.Week.Value) >= 0.05) lines.Add(Prices.Percent(p.Week.Value) + " en la semana");
            return lines;
        }

        /// <summary>El precio del único, sin demorar la comparación: aparece cuando llega.</summary>
        async void UniquePrice(string text, int id)
        {
            if (!Settings.Prices) return;
            try
            {
                var item = ItemText.Parse(text);
                var found = Prices.Peek(item.Name) ?? await Prices.Find(item.Name, item.Class, true);
                if (found != null && id == compareId) compare.SetPrice(found.Text);
            }
            catch (Exception e) { Log.Write("precio: " + e.Message); }
        }

        void StateChanged()
        {
            dock.SetLevel(State?["level"].Int ?? 0);
            panel.Changed();
        }

        public void Remember(string text, Node r)
        {
            if (r["equippedIn"].Exists || r["results"].Count == 0) return;
            var best = r["results"].Select(x => new Compared
            {
                Text = text, Name = r["item"]["name"].Text, Title = r["item"]["title"].Text, Base = r["item"]["base"].Text, Rarity = r["item"]["rarity"].Text, Slot = x["slot"].Text,
                Dps = x["dpsPct"].Number ?? 0, Ehp = x["ehpPct"].Number ?? 0, Score = x["score"].Number ?? 0,
            }).OrderByDescending(x => x.Score).First();
            History.RemoveAll(x => x.Text == text);
            History.Add(best);
            if (History.Count > 50) History.RemoveAt(0);
            StateChanged();
        }

        public bool Importing { get; private set; }
        /// <summary>Cómo va la importación, para mostrarlo junto al botón.</summary>
        public string ImportNote { get; private set; } = "";
        /// <summary>Path of Building está abierto por fuera de la app y hay que volver a abrirlo para poder pedirle algo.</summary>
        public bool PobSeparate { get; private set; }

        void Note(string text, bool busy) { ImportNote = text; Importing = busy; panel.Redraw(); }

        /// <summary>Trae el personaje de ahora con Path of Building y pone al día lo que depende de él.</summary>
        public async void Import()
        {
            if (Importing) return;
            PobSeparate = false;
            try
            {
                var pob = Settings.FindPob() ?? throw new Exception("No encontramos Path of Building.");
                var character = Settings.ReadCharacter(out _) ?? throw new Exception("La primera vez, importá tu personaje desde Path of Building.");
                var state = PobLink.StateOf(pob);
                if (state == PobLink.State.Separate) { PobSeparate = true; Note("Path of Building está abierto sin conectar.", false); return; }
                Note(state == PobLink.State.Connected ? "Importando…" : "Importando, tarda unos 20 segundos…", true);
                await PobLink.Import(pob, Json.Read(character)["character"]["name"].Text);
                Note("Calculando…", true);
                await Task.Delay(400); // el aviso de que cambió el archivo llega antes que esto y lo cubre la carga de abajo
                reloadSoon.Stop();
                await LoadBuild();
                StateChanged();
                Note("Pasando la guía al market…", true);
                bool market = await panel.RefreshMarket();
                Note("Actualizado a las " + DateTime.Now.ToString("HH:mm") + "." + (market ? " Falta recargar el market." : ""), false);
            }
            catch (Exception e) { Log.Write("importar: " + e.Message); Note(e.Message, false); }
        }

        public async void OpenPob()
        {
            if (Importing) return;
            PobSeparate = false;
            try
            {
                var pob = Settings.FindPob() ?? throw new Exception("No encontramos Path of Building.");
                var state = PobLink.StateOf(pob);
                if (state == PobLink.State.Connected) { Note("Path of Building ya está abierto y conectado.", false); return; }
                if (state == PobLink.State.Closed) { PobLink.Open(pob); Note("Abriendo Path of Building…", false); return; }
                Note("Cerrando Path of Building. Si te pregunta por cambios sin guardar, contestale.", true);
                bool done = await PobLink.Reopen(pob);
                PobSeparate = !done;
                Note(done ? "Abriendo Path of Building, conectado." : "Path of Building sigue abierto.", false);
            }
            catch (Exception e) { Log.Write("abrir PoB: " + e.Message); Note(e.Message, false); }
        }

        public async void Reload()
        {
            Problem = null;
            StateChanged();
            try { await LoadBuild(); }
            catch (Exception e) { Log.Write("cargar: " + e.Message); Problem = e.Message; panel.Status(e.Message); }
            StateChanged();
        }

        public async Task LoadBuild()
        {
            int id = ++loadId;
            panel.Status("Actualizando tu personaje…");
            Node s;
            string key, text, note;
            var args = new Dictionary<string, object>();
            if (Settings.Source != "" && File.Exists(Settings.Source))
            {
                var file = key = Settings.Source;
                using (var f = new StreamReader(new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))) text = await f.ReadToEndAsync();
                var name = Path.GetFileNameWithoutExtension(file);
                note = $"Build guardada: {name}, {File.GetLastWriteTime(file):d/M/yyyy HH:mm}";
                args["xml"] = text; args["name"] = name;
                Remembered(key, args);
                s = await Engine.Call("load", args);
            }
            else
            {
                text = Settings.ReadCharacter(out var when) ?? throw new Exception("Todavía no hay un personaje importado. En Path of Building, entrá a Import/Export e importá tu personaje. No hace falta guardarlo.");
                key = Json.Read(text)["character"]["name"].Text;
                note = $"{key}, importado en PoB el {when:d/M} a las {when:HH:mm}";
                args["json"] = text;
                Remembered(key, args);
                s = await Engine.Call("loadCharacter", args);
            }
            if (id != loadId) return;
            State = s;
            StateVersion++;
            stateLeague = s["league"].Text;
            owner = key;
            if (loaded != text) { History.Clear(); loaded = text; } // se midieron contra otro equipo
            Problem = null;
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
            if (act == 0) { Settings.Acts.Remove(owner); Settings.Save(); History.Clear(); Reload(); return; }
            try
            {
                State = await Engine.Call("setAct", new Dictionary<string, object> { ["act"] = act, ["league"] = stateLeague });
                Settings.Acts[owner] = act;
                Settings.Save();
                History.Clear(); // se midieron con otras resistencias
            }
            catch (Exception e) { panel.Status(e.Message); }
            StateChanged();
        }

        async Task SetSkill(int index)
        {
            State = await Engine.Call("setMainSkill", new Dictionary<string, object> { ["index"] = index, ["league"] = stateLeague });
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
                History.Clear(); // se midieron con otra habilidad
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
                Settings.FullDpsSkills[owner] = State["skills"].Where(x => indexes.Contains(x["index"].Int)).Select(x => x["label"].Text).ToList();
                Settings.Save();
                History.Clear();
                panel.Status("Sumamos el daño de " + indexes.Count + " habilidades.");
            }
            catch (Exception e) { panel.Status("No pudimos sumar: " + e.Message); }
            StateChanged();
        }

        /// <summary>Un clic, un "/exit": al volver a entrar con el personaje, el juego lee los favoritos nuevos.</summary>
        public async void ReloadMarket()
        {
            try { await GameChat.Exit(gameWindow); panel.Status("Entrá de nuevo con tu personaje."); }
            catch (Exception e) { Log.Write("recargar: " + e.Message); panel.Status(e.Message); }
        }

        /// <summary>Manda la búsqueda al market del juego (con nombre) o la abre en la web (sin nombre).</summary>
        public async Task RunTrade(string cmd, Dictionary<string, object> args, string leagueOverride, string market)
        {
            panel.Status("Armando la búsqueda…");
            try
            {
                if (market != null)
                {
                    if (!System.IO.Directory.Exists(LootView.GameFolder)) throw new System.IO.IOException("No encontramos la carpeta de Path of Exile 2 en Documentos.");
                    var query = (await Engine.Call(cmd, args))["query"].Text;
                    MarketSaves.Add(MarketSaves.Folder, market, MarketSaves.FromQuery(query, market));
                    panel.Status("Lista en favoritos: " + market + ". Falta recargar.");
                    return;
                }
                var league = leagueOverride != "" ? leagueOverride : League;
                Trade.Open((await Engine.Call(cmd, args))["query"].Text, league);
                panel.Status("Búsqueda abierta en el navegador, liga " + league + ".");
            }
            catch (Exception e) { panel.Status(e.Message); }
        }

        public void Quit()
        {
            Quitting = true;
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
