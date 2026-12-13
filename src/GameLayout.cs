using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows.Interop;
using System.Windows.Threading;

namespace PobOverlay
{
    enum LeftPanel { None, Character, Skills, Social }
    enum FullScreen { None, Passives, World, Atlas }

    /// <summary>
    /// Qué paneles del juego están abiertos, inferido de las teclas del jugador. Lógica pura, sin Windows.
    /// Límites: cerrar un panel con la X del mouse, o abrir el alijo con un clic, no se ve; Resync() lo corrige.
    /// </summary>
    sealed class PanelState
    {
        public const int VK_RETURN = 0x0D, VK_ESCAPE = 0x1B;
        public bool Right, Typing;
        public LeftPanel Left;
        public FullScreen Full;
        public bool Hidden => Full != FullScreen.None;

        /// <summary>ctrl: si Ctrl está apretada. Devuelve true si cambió algo que afecta la ubicación.</summary>
        public bool OnKey(int vk, bool ctrl, Dictionary<string, KeyBinding> keys)
        {
            if (vk == VK_ESCAPE)
            {
                if (Typing) { Typing = false; return false; }
                return CloseAll();
            }
            if (Typing)
            {
                if (vk == VK_RETURN || Is(keys, "chat", vk, ctrl)) Typing = false;
                return false;
            }
            if (Is(keys, "chat", vk, ctrl)) { Typing = true; return false; }
            foreach (var k in keys)
            {
                if (!Is(keys, k.Key, vk, ctrl)) continue;
                switch (k.Key)
                {
                    case "inventory": Right = !Right; return true;
                    case "character": return ToggleLeft(LeftPanel.Character);
                    case "skills": return ToggleLeft(LeftPanel.Skills);
                    case "social": return ToggleLeft(LeftPanel.Social);
                    case "passives": return ToggleFull(FullScreen.Passives);
                    case "world": return ToggleFull(FullScreen.World);
                    case "atlas": return ToggleFull(FullScreen.Atlas);
                    case "closeall": return CloseAll();
                }
            }
            return false;
        }

        // Sin modificador la tecla vale solo sin Ctrl; con Ctrl asignado vale solo con Ctrl.
        static bool Is(Dictionary<string, KeyBinding> keys, string action, int vk, bool ctrl) =>
            keys.TryGetValue(action, out var b) && b.Vk == vk && (b.Mod == GameKeys.Ctrl) == ctrl;

        bool ToggleLeft(LeftPanel p) { Left = Left == p ? LeftPanel.None : p; return true; }
        bool ToggleFull(FullScreen f) { Full = Full == f ? FullScreen.None : f; return true; }

        bool CloseAll()
        {
            bool was = Right || Left != LeftPanel.None || Full != FullScreen.None;
            Right = false; Left = LeftPanel.None; Full = FullScreen.None;
            return was;
        }

        /// <summary>Resync: todo cerrado. Devuelve true si algo estaba abierto.</summary>
        public bool Reset() { Typing = false; return CloseAll(); }
    }

    /// <summary>Geometría pura: dónde van el dock y el panel dado el rectángulo del juego y los paneles abiertos.</summary>
    static class LayoutMath
    {
        // Los paneles laterales de PoE escalan solo con el alto de la ventana: ancho = alto * 370/600.
        public const double SideRatio = 370.0 / 600;
        public const double DockCenter = 0.38;      // centro vertical del dock, como fracción del alto
        public const double GlobeZone = 0.22;       // franja inferior libre en los costados (globos de vida y maná)
        public const int MinPanel = 360;

        public static int SideWidth(int gameHeight) => (int)Math.Round(gameHeight * SideRatio);

        public static Placement Compute(Native.RECT game, Native.RECT work, bool rightOpen, bool leftOpen, bool hidden, bool dockLeft,
            int dockW, int dockH, int panelW, int panelH)
        {
            int gw = game.Right - game.Left, gh = game.Bottom - game.Top;
            int sw = SideWidth(gh);
            int leftEdge = game.Left + (leftOpen ? sw : 0);
            int rightEdge = game.Right - (rightOpen ? sw : 0);

            int dockTop = game.Top + (int)(gh * DockCenter) - dockH / 2;
            int maxBottom = game.Bottom - (int)(gh * GlobeZone);
            if (dockTop + dockH > maxBottom) dockTop = maxBottom - dockH;
            if (dockTop < game.Top) dockTop = game.Top;
            int dockLeftX = dockLeft ? leftEdge : rightEdge - dockW;
            var dock = new Native.RECT { Left = dockLeftX, Top = dockTop, Right = dockLeftX + dockW, Bottom = dockTop + dockH };

            // El panel sale del dock hacia el centro y llega como mucho hasta el panel del juego del otro lado.
            int ph = Math.Min(panelH, gh);
            int panelTop = Math.Min(dock.Top, game.Bottom - ph);
            int pl, pr;
            if (dockLeft)
            {
                pl = dock.Right;
                int limit = rightOpen ? game.Right - sw : game.Right;
                pr = pl + Math.Max(Math.Min(panelW, limit - pl), Math.Min(MinPanel, Math.Min(panelW, game.Right - pl)));
            }
            else
            {
                pr = dock.Left;
                int limit = leftOpen ? game.Left + sw : game.Left;
                pl = pr - Math.Max(Math.Min(panelW, pr - limit), Math.Min(MinPanel, Math.Min(panelW, pr - game.Left)));
            }
            var panel = new Native.RECT { Left = pl, Top = panelTop, Right = pr, Bottom = panelTop + ph };

            // Si la ventana ocupa más que el área de trabajo (borderless sobre la barra de tareas), no pisar la barra.
            var area = Intersect(game, work);
            return new Placement { Dock = Fit(dock, area), Panel = Fit(panel, area), DockOnLeftEdge = dockLeft, Hidden = hidden };
        }

        static Native.RECT Intersect(Native.RECT a, Native.RECT b)
        {
            var r = new Native.RECT { Left = Math.Max(a.Left, b.Left), Top = Math.Max(a.Top, b.Top), Right = Math.Min(a.Right, b.Right), Bottom = Math.Min(a.Bottom, b.Bottom) };
            return r.Right > r.Left && r.Bottom > r.Top ? r : a;
        }

        // Desplaza (sin deformar) el rectángulo para que entre; si es más grande que el área, lo achica.
        static Native.RECT Fit(Native.RECT r, Native.RECT a)
        {
            int w = Math.Min(r.Right - r.Left, a.Right - a.Left), h = Math.Min(r.Bottom - r.Top, a.Bottom - a.Top);
            int x = Math.Max(a.Left, Math.Min(r.Left, a.Right - w)), y = Math.Max(a.Top, Math.Min(r.Top, a.Bottom - h));
            return new Native.RECT { Left = x, Top = y, Right = x + w, Bottom = y + h };
        }
    }

    /// <summary>
    /// Sigue la ventana del juego (eventos de Windows, sin sondeo) y las teclas del jugador (Raw Input pasivo,
    /// nunca bloquea ni inyecta) para ubicar el dock y el panel sin tapar los paneles del juego.
    /// </summary>
    sealed class GameLayout : IGameLayout
    {
        const int WM_INPUT = 0x00FF, WM_KEYDOWN = 0x100, WM_SYSKEYDOWN = 0x104;
        const uint RID_INPUT = 0x10000003, RIDEV_INPUTSINK = 0x100, RIDEV_REMOVE = 1, EVENT_OBJECT_LOCATIONCHANGE = 0x800B;
        const uint OUT_OF_CONTEXT = 0, SKIP_OWN_PROCESS = 2;

        [StructLayout(LayoutKind.Sequential)] struct RAWINPUTDEVICE { public ushort UsagePage, Usage; public uint Flags; public IntPtr Target; }
        [DllImport("user32")] static extern bool RegisterRawInputDevices(RAWINPUTDEVICE[] d, uint n, uint size);
        [DllImport("user32")] static extern uint GetRawInputData(IntPtr h, uint cmd, byte[] data, ref uint size, uint headerSize);
        [DllImport("user32")] static extern bool GetClientRect(IntPtr h, out Native.RECT r);
        [DllImport("user32")] static extern bool ClientToScreen(IntPtr h, ref Native.POINT p);
        [DllImport("user32")] static extern bool IsWindow(IntPtr h);

        readonly IntPtr msgWindow;
        readonly HwndSource source;
        readonly GameKeysFile keysFile = new GameKeysFile(GameKeys.DefaultPath);
        readonly Func<string> dockSide;
        readonly PanelState state = new PanelState();
        readonly HashSet<int> down = new HashSet<int>();
        // Los delegados se guardan en campos para que el recolector no los libere mientras Windows los llama.
        readonly Native.WinEventProc fgProc, locProc;
        // Botones del mouse asignados a paneles: no hay evento pasivo sin escuchar todo movimiento, así que se consulta cada 50 ms,
        // pero el timer existe solo con el juego al frente y algún panel en un botón del mouse.
        DispatcherTimer mouseTimer;
        readonly Dictionary<int, bool> mouseDown = new Dictionary<int, bool>();
        IntPtr fgHook, locHook, gameWnd;
        uint hookedPid;
        bool inGame, hasRect;
        Native.RECT rect;
        string last = "";

        public event Action Changed;

        public GameLayout(IntPtr messageWindow, HwndSource source, Func<string> dockSide)
        {
            msgWindow = messageWindow; this.source = source; this.dockSide = dockSide;
            fgProc = (h, ev, hwnd, obj, child, thread, time) => Refresh(hwnd);
            locProc = (h, ev, hwnd, obj, child, thread, time) => { if (obj == 0 && hwnd == gameWnd && ReadRect()) Notify(); };
            fgHook = Native.SetWinEventHook(Native.EVENT_SYSTEM_FOREGROUND, Native.EVENT_SYSTEM_FOREGROUND, IntPtr.Zero, fgProc, 0, 0, OUT_OF_CONTEXT | SKIP_OWN_PROCESS);
            source.AddHook(WndProc);
            var dev = new[] { new RAWINPUTDEVICE { UsagePage = 1, Usage = 6, Flags = RIDEV_INPUTSINK, Target = msgWindow } };
            RegisterRawInputDevices(dev, 1, (uint)Marshal.SizeOf(typeof(RAWINPUTDEVICE)));
            Refresh(Native.GetForegroundWindow());
        }

        public Placement Current(int dockWidth, int dockHeight, int panelWidth, int panelHeight)
        {
            var game = rect;
            if (!hasRect) { Native.GetCursorPos(out var c); game = Native.WorkArea(c); }
            var work = Native.WorkArea(new Native.POINT { X = (game.Left + game.Right) / 2, Y = (game.Top + game.Bottom) / 2 });
            var side = dockSide() ?? "";
            bool left = side.StartsWith("l", StringComparison.OrdinalIgnoreCase) || side.StartsWith("i", StringComparison.OrdinalIgnoreCase);
            return LayoutMath.Compute(game, work, state.Right, state.Left != LeftPanel.None, state.Hidden, left, dockWidth, dockHeight, panelWidth, panelHeight);
        }

        public void Resync() { if (state.Reset()) Notify(); }

        public void Dispose()
        {
            source.RemoveHook(WndProc);
            RegisterRawInputDevices(new[] { new RAWINPUTDEVICE { UsagePage = 1, Usage = 6, Flags = RIDEV_REMOVE } }, 1, (uint)Marshal.SizeOf(typeof(RAWINPUTDEVICE)));
            StopMouseTimer();
            if (fgHook != IntPtr.Zero) Native.UnhookWinEvent(fgHook);
            if (locHook != IntPtr.Zero) Native.UnhookWinEvent(locHook);
            fgHook = locHook = IntPtr.Zero;
        }

        void Refresh(IntPtr fg)
        {
            Native.GetWindowThreadProcessId(fg, out uint pid);
            if (pid != 0 && IsGameProcess(pid))
            {
                if (fg != gameWnd || pid != hookedPid) HookLocation(fg, pid);
                if (!inGame) { inGame = true; keysFile.Refresh(); }   // el juego vuelve al frente: ¿cambió la configuración?
                down.Clear();
                ReadRect();
            }
            else if (inGame)
            {
                // Al perder el foco se termina el chat: no sabemos qué pasó mientras tanto.
                inGame = false; state.Typing = false; down.Clear();
            }
            UpdateMouseTimer();
            Notify();
        }

        static bool IsGameProcess(uint pid)
        {
            try { using (var p = Process.GetProcessById((int)pid)) return Native.IsGame(p.ProcessName); }
            catch (Exception) { return false; }
        }

        void HookLocation(IntPtr wnd, uint pid)
        {
            if (locHook != IntPtr.Zero) Native.UnhookWinEvent(locHook);
            gameWnd = wnd; hookedPid = pid;
            locHook = Native.SetWinEventHook(EVENT_OBJECT_LOCATIONCHANGE, EVENT_OBJECT_LOCATIONCHANGE, IntPtr.Zero, locProc, pid, 0, OUT_OF_CONTEXT);
        }

        bool ReadRect()
        {
            if (!IsWindow(gameWnd) || !GetClientRect(gameWnd, out var c)) return false;
            var o = new Native.POINT();
            ClientToScreen(gameWnd, ref o);
            var r = new Native.RECT { Left = o.X, Top = o.Y, Right = o.X + c.Right, Bottom = o.Y + c.Bottom };
            if (r.Right <= r.Left || r.Bottom <= r.Top) return false; // minimizada
            bool changed = !hasRect || r.Left != rect.Left || r.Top != rect.Top || r.Right != rect.Right || r.Bottom != rect.Bottom;
            rect = r; hasRect = true;
            return changed;
        }

        IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (msg == WM_INPUT) OnRawInput(lParam);
            return IntPtr.Zero;
        }

        void OnRawInput(IntPtr handle)
        {
            uint header = (uint)(8 + IntPtr.Size * 2), size = 0;
            var buf = new byte[64];
            size = (uint)buf.Length;
            if (GetRawInputData(handle, RID_INPUT, buf, ref size, header) == uint.MaxValue || buf[0] != 1) return; // 1 = teclado
            int o = (int)header;
            ushort flags = BitConverter.ToUInt16(buf, o + 2), vk = BitConverter.ToUInt16(buf, o + 6);
            uint message = BitConverter.ToUInt32(buf, o + 8);
            if (vk == 0 || vk == 0xFF) return;
            if ((flags & 1) != 0) { down.Remove(vk); return; }   // soltó la tecla
            if (message != WM_KEYDOWN && message != WM_SYSKEYDOWN) return;
            if (!down.Add(vk) || !inGame) return;                // auto-repetición o fuera del juego
            if (down.Contains(0x12) || down.Contains(0x5B) || down.Contains(0x5C)) return; // Alt, Win
            HandleKey(vk, down.Contains(0x11));
        }

        // Solo se mira si la tecla es una de las configuradas, Enter o Escape; nada se guarda.
        void HandleKey(int vk, bool ctrl)
        {
            if (vk == PanelState.VK_ESCAPE && keysFile.Refresh()) UpdateMouseTimer();
            if (state.OnKey(vk, ctrl, keysFile.Keys)) Notify();
        }

        static bool IsMouseButton(int vk) => vk >= 4 && vk <= 6;   // medio, lateral 1 y lateral 2 (1 y 2 se ignoran siempre)

        void UpdateMouseTimer()
        {
            bool need = inGame;
            if (need) { need = false; foreach (var b in keysFile.Keys.Values) if (IsMouseButton(b.Vk)) need = true; }
            if (need && mouseTimer == null)
            {
                mouseDown.Clear();
                mouseTimer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(50) };
                mouseTimer.Tick += (s, e) => PollMouse();
                mouseTimer.Start();
            }
            else if (!need) StopMouseTimer();
        }

        void StopMouseTimer() { if (mouseTimer != null) { mouseTimer.Stop(); mouseTimer = null; } }

        void PollMouse()
        {
            foreach (var b in keysFile.Keys.Values)
            {
                if (!IsMouseButton(b.Vk)) continue;
                bool now = (Native.GetAsyncKeyState(b.Vk) & 0x8000) != 0;
                mouseDown.TryGetValue(b.Vk, out bool was);
                mouseDown[b.Vk] = now;
                if (!now || was) continue;
                bool blocked = (Native.GetAsyncKeyState(0x12) & 0x8000) != 0 || (Native.GetAsyncKeyState(0x5B) & 0x8000) != 0 || (Native.GetAsyncKeyState(0x5C) & 0x8000) != 0;
                if (!blocked) HandleKey(b.Vk, (Native.GetAsyncKeyState(0x11) & 0x8000) != 0);
            }
        }

        void Notify()
        {
            string now = string.Join(",", rect.Left, rect.Top, rect.Right, rect.Bottom, state.Right, state.Left, state.Full);
            if (now == last) return;
            last = now;
            Changed?.Invoke();
        }
    }
}
