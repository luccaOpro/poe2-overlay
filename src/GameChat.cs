using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;

namespace PobOverlay
{
    /// <summary>
    /// Recargar Market envía /exit una vez y permite confirmar la selección con Enter.
    /// No se llama desde ningún otro lado ni se repite.
    /// </summary>
    static class GameChat
    {
        const ushort Enter = 13;

        [StructLayout(LayoutKind.Sequential)] struct KEYBDINPUT { public ushort Vk, Scan; public uint Flags, Time; public IntPtr Extra; }
        // La unión de Windows mide lo que su miembro más grande (MOUSEINPUT, 32 bytes en 64 bits).
        [StructLayout(LayoutKind.Explicit, Size = 40)] struct INPUT { [FieldOffset(0)] public uint Type; [FieldOffset(8)] public KEYBDINPUT Key; }

        [DllImport("user32", SetLastError = true)] static extern uint SendInput(uint n, INPUT[] inputs, int size);
        [DllImport("user32")] static extern uint MapVirtualKey(uint code, uint type);
        [DllImport("user32")] static extern bool SetForegroundWindow(IntPtr h);

        static INPUT Key(ushort vk, bool up) => new INPUT { Type = 1, Key = new KEYBDINPUT { Vk = vk, Scan = (ushort)MapVirtualKey(vk, 0), Flags = up ? 2u : 0 } };
        static INPUT Char(char c, bool up) => new INPUT { Type = 1, Key = new KEYBDINPUT { Scan = c, Flags = 4 | (up ? 2u : 0) } };

        static void Send(params INPUT[] keys)
        {
            if (!Native.IsGame(Native.ForegroundProcess())) throw new InvalidOperationException("El juego dejó de estar adelante.");
            if (SendInput((uint)keys.Length, keys, Marshal.SizeOf(typeof(INPUT))) != keys.Length) throw new InvalidOperationException("Windows no dejó escribir en el juego.");
        }

        /// <summary>La tecla de chat que eligió el jugador. Si no es una tecla sola, Enter.</summary>
        static ushort ChatKey()
        {
            try
            {
                var line = File.ReadLines(Path.Combine(LootView.GameFolder, "poe2_production_Config.ini")).SkipWhile(l => l.Trim() != "[ACTION_KEYS]").FirstOrDefault(l => l.StartsWith("chat="));
                return line != null && ushort.TryParse(line.Substring(5).Trim(), out var vk) && vk > 7 && vk < 255 ? vk : Enter;
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { return Enter; }
        }

        // One optional confirmation. Cancel on focus change or manual input.
        public static async Task<bool> ConfirmSelection(IntPtr game)
        {
            var last = new LastInput { Size = (uint)Marshal.SizeOf(typeof(LastInput)) };
            if (!GetLastInputInfo(ref last)) return false;
            uint start = last.Tick;
            for (int i = 0; i < 40; ++i)
            {
                await Task.Delay(100);
                if (Native.GetForegroundWindow() != game || !GetLastInputInfo(ref last) || last.Tick != start) return false;
            }
            Send(Key(Enter, false), Key(Enter, true));
            return true;
        }

        [StructLayout(LayoutKind.Sequential)] struct LastInput { public uint Size, Tick; }
        [DllImport("user32.dll")] static extern bool GetLastInputInfo(ref LastInput info);

        public static async Task Exit(IntPtr game)
        {
            if (game == IntPtr.Zero || !Native.IsWindow(game)) throw new InvalidOperationException("Abrí el juego primero.");
            var chat = ChatKey();
            SetForegroundWindow(game);
            for (int i = 0; i < 20 && !Native.IsGame(Native.ForegroundProcess()); i++) await Task.Delay(50);
            await Task.Delay(100);
            Send(Key(chat, false)); await Task.Delay(40);
            Send(Key(chat, true)); await Task.Delay(150);
            Send("/exit".SelectMany(c => new[] { Char(c, false), Char(c, true) }).ToArray()); await Task.Delay(100);
            Send(Key(Enter, false)); await Task.Delay(40);
            Send(Key(Enter, true));
        }
    }
}
