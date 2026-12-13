using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace PobOverlay
{
    /// <summary>Modo motor: carga el LuaJIT de PoB y atiende JSON por stdin/stdout. Termina al cerrarse stdin.</summary>
    static class EngineHost
    {
        const string Lua = "lua51.dll";
        const CallingConvention C = CallingConvention.Cdecl;
        const int Globals = -10002;

        [DllImport("kernel32", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool SetDllDirectory(string path);
        [DllImport(Lua, CallingConvention = C)] static extern IntPtr luaL_newstate();
        [DllImport(Lua, CallingConvention = C)] static extern void luaL_openlibs(IntPtr s);
        [DllImport(Lua, CallingConvention = C)] static extern int luaL_loadbuffer(IntPtr s, byte[] buf, UIntPtr len, string name);
        [DllImport(Lua, CallingConvention = C)] static extern int lua_pcall(IntPtr s, int args, int results, int err);
        [DllImport(Lua, CallingConvention = C)] static extern void lua_pushlstring(IntPtr s, byte[] v, UIntPtr len);
        [DllImport(Lua, CallingConvention = C)] static extern void lua_setfield(IntPtr s, int i, string k);
        [DllImport(Lua, CallingConvention = C)] static extern void lua_getfield(IntPtr s, int i, string k);
        [DllImport(Lua, CallingConvention = C)] static extern void lua_settop(IntPtr s, int i);
        [DllImport(Lua, CallingConvention = C)] static extern IntPtr lua_tolstring(IntPtr s, int i, out UIntPtr len);

        public static int Run(string pobDir, string engineDir, string dataDir)
        {
            int code = 1;
            // PoB usa mucha pila al armar el árbol; 64 MB son de reserva, no de uso.
            var t = new Thread(() => code = Loop(pobDir, engineDir, dataDir), 64 << 20);
            t.Start();
            t.Join();
            return code;
        }

        static void Push(IntPtr s, string v)
        {
            var b = Encoding.UTF8.GetBytes(v);
            lua_pushlstring(s, b, (UIntPtr)b.Length);
        }

        static string Top(IntPtr s)
        {
            var p = lua_tolstring(s, -1, out var len);
            if (p == IntPtr.Zero) return "";
            var b = new byte[(int)len];
            Marshal.Copy(p, b, 0, b.Length);
            return Encoding.UTF8.GetString(b);
        }

        static int Loop(string pobDir, string engineDir, string dataDir)
        {
            var utf8 = new UTF8Encoding(false);
            var input = new StreamReader(Console.OpenStandardInput(), utf8);
            var output = new StreamWriter(Console.OpenStandardOutput(), utf8) { AutoFlush = true, NewLine = "\n" };
            try
            {
                using (var me = Process.GetCurrentProcess()) me.PriorityClass = ProcessPriorityClass.BelowNormal;
                Directory.CreateDirectory(dataDir);
                SetDllDirectory(pobDir);
                Directory.SetCurrentDirectory(pobDir);
                var s = luaL_newstate();
                luaL_openlibs(s);
                Push(s, engineDir.Replace('\\', '/')); lua_setfield(s, Globals, "ENGINE_DIR");
                Push(s, dataDir.Replace('\\', '/')); lua_setfield(s, Globals, "DATA_DIR");
                var boot = File.ReadAllBytes(Path.Combine(engineDir, "boot.lua"));
                if (luaL_loadbuffer(s, boot, (UIntPtr)boot.Length, "@boot.lua") != 0 || lua_pcall(s, 0, 0, 0) != 0)
                {
                    output.WriteLine("{\"event\":\"fatal\",\"error\":" + Json.Write(Top(s)) + "}");
                    return 2;
                }
                output.WriteLine("{\"event\":\"ready\"}");
                string line;
                while ((line = input.ReadLine()) != null)
                {
                    lua_settop(s, 0);
                    lua_getfield(s, Globals, "handle");
                    Push(s, line);
                    if (lua_pcall(s, 1, 1, 0) != 0)
                    {
                        output.WriteLine("{\"event\":\"fatal\",\"error\":" + Json.Write(Top(s)) + "}");
                        return 3;
                    }
                    output.WriteLine(Top(s));
                    lua_getfield(s, Globals, "idle");
                    lua_pcall(s, 0, 0, 0);
                }
                return 0;
            }
            catch (Exception e)
            {
                try { output.WriteLine("{\"event\":\"fatal\",\"error\":" + Json.Write(e.Message) + "}"); } catch (IOException) { }
                return 4;
            }
        }
    }
}
