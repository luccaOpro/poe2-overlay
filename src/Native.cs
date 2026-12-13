using System;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace PobOverlay
{
    static class Native
    {
        public const int WM_CLIPBOARDUPDATE = 0x031D, WM_HOTKEY = 0x0312;
        public const int GWL_EXSTYLE = -20, WS_EX_NOACTIVATE = 0x08000000, WS_EX_TOOLWINDOW = 0x80;
        public const uint SWP_NOSIZE = 1, SWP_NOACTIVATE = 0x10, EVENT_SYSTEM_FOREGROUND = 3;
        public static readonly IntPtr TopMost = new IntPtr(-1);

        [StructLayout(LayoutKind.Sequential)] public struct POINT { public int X, Y; }
        [StructLayout(LayoutKind.Sequential)] public struct RECT { public int Left, Top, Right, Bottom; }
        [StructLayout(LayoutKind.Sequential)] public struct MONITORINFO { public int Size; public RECT Monitor, Work; public int Flags; }
        public delegate void WinEventProc(IntPtr hook, uint ev, IntPtr hwnd, int obj, int child, uint thread, uint time);

        [DllImport("user32", SetLastError = true)] public static extern bool AddClipboardFormatListener(IntPtr h);
        [DllImport("user32")] public static extern bool RemoveClipboardFormatListener(IntPtr h);
        [DllImport("user32", SetLastError = true)] public static extern bool RegisterHotKey(IntPtr h, int id, uint mods, uint vk);
        [DllImport("user32")] public static extern bool UnregisterHotKey(IntPtr h, int id);
        [DllImport("user32")] public static extern IntPtr GetForegroundWindow();
        [DllImport("user32")] public static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
        [DllImport("user32")] public static extern bool GetCursorPos(out POINT p);
        [DllImport("user32")] public static extern short GetAsyncKeyState(int vk);
        [DllImport("user32")] public static extern int GetWindowLong(IntPtr h, int i);
        [DllImport("user32")] public static extern int SetWindowLong(IntPtr h, int i, int v);
        [DllImport("user32")] public static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint flags);
        [DllImport("user32")] public static extern bool GetWindowRect(IntPtr h, out RECT r);
        [DllImport("user32")] public static extern IntPtr MonitorFromPoint(POINT p, uint flags);
        [DllImport("user32")] public static extern IntPtr MonitorFromWindow(IntPtr h, uint flags);
        [DllImport("user32")] public static extern bool IsWindow(IntPtr h);
        [DllImport("user32", CharSet = CharSet.Auto)] public static extern bool GetMonitorInfo(IntPtr m, ref MONITORINFO i);
        [DllImport("user32")] public static extern IntPtr SetWinEventHook(uint min, uint max, IntPtr mod, WinEventProc cb, uint pid, uint tid, uint flags);
        [DllImport("user32")] public static extern bool UnhookWinEvent(IntPtr hook);

        public static string ForegroundProcess()
        {
            GetWindowThreadProcessId(GetForegroundWindow(), out var pid);
            try { using (var p = Process.GetProcessById((int)pid)) return p.ProcessName; }
            catch (Exception) { return ""; }
        }

        public static bool IsGame(string process) => process.StartsWith("PathOfExile", StringComparison.OrdinalIgnoreCase);

        public static bool GameRunning()
        {
            bool found = false;
            foreach (var p in Process.GetProcesses()) { if (IsGame(p.ProcessName)) found = true; p.Dispose(); }
            return found;
        }

        /// <summary>El monitor completo (no el área de trabajo) donde está la ventana; sin ventana, el principal.</summary>
        public static RECT MonitorOf(IntPtr window)
        {
            var i = new MONITORINFO { Size = Marshal.SizeOf(typeof(MONITORINFO)) };
            GetMonitorInfo(window != IntPtr.Zero && IsWindow(window) ? MonitorFromWindow(window, 2) : MonitorFromPoint(new POINT(), 1), ref i);
            return i.Monitor;
        }

        public static RECT WorkArea(POINT p)
        {
            var i = new MONITORINFO { Size = Marshal.SizeOf(typeof(MONITORINFO)) };
            GetMonitorInfo(MonitorFromPoint(p, 2), ref i);
            return i.Work;
        }
    }
}
