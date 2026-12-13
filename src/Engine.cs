using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace PobOverlay
{
    /// <summary>Lado ventana del motor: lo prende cuando hace falta y lo apaga para liberar memoria.</summary>
    class Engine : IDisposable
    {
        readonly Func<string> pobDir;
        readonly ConcurrentDictionary<int, TaskCompletionSource<Node>> waiting = new ConcurrentDictionary<int, TaskCompletionSource<Node>>();
        readonly object gate = new object();
        Process process;
        StreamWriter input;
        TaskCompletionSource<bool> ready;
        int lastId;

        public Engine(Func<string> pobDir) { this.pobDir = pobDir; }
        public bool Running => process != null;

        public Task Start()
        {
            lock (gate)
            {
                if (process != null) return ready.Task;
                var pob = pobDir() ?? throw new InvalidOperationException("No encontramos Path of Building (PoE2) instalado.");
                var started = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
                var p = new Process
                {
                    StartInfo = new ProcessStartInfo(Assembly.GetExecutingAssembly().Location, $"--engine \"{pob}\" \"{Path.Combine(Settings.Folder, "engine")}\"")
                    {
                        UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true, RedirectStandardOutput = true,
                        StandardOutputEncoding = Encoding.UTF8,
                    },
                    EnableRaisingEvents = true,
                };
                p.OutputDataReceived += (s, e) => { if (e.Data != null) Receive(e.Data, started); };
                p.Exited += (s, e) => Ended(p, started);
                p.Start();
                input = new StreamWriter(p.StandardInput.BaseStream, new UTF8Encoding(false)) { AutoFlush = true, NewLine = "\n" };
                p.BeginOutputReadLine();
                process = p;
                ready = started;
                return started.Task;
            }
        }

        void Receive(string line, TaskCompletionSource<bool> started)
        {
            Node m;
            try { m = Json.Read(line); } catch (Exception) { return; }
            if (m["event"].Text == "ready") started.TrySetResult(true);
            else if (m["event"].Text == "fatal") { Log.Write("motor: " + m["error"].Text); started.TrySetException(new Exception(m["error"].Text)); }
            else if (waiting.TryRemove(m["id"].Int, out var t))
            {
                if (m["error"].Exists) t.TrySetException(new Exception(m["error"].Text));
                else t.TrySetResult(m["result"]);
            }
        }

        void Ended(Process p, TaskCompletionSource<bool> started)
        {
            lock (gate) { if (process == p) process = null; }
            var gone = new Exception("El motor se cerró.");
            started.TrySetException(gone);
            foreach (var id in new List<int>(waiting.Keys)) if (waiting.TryRemove(id, out var t)) t.TrySetException(gone);
        }

        public async Task<Node> Call(string cmd, Dictionary<string, object> args = null)
        {
            await Start().ConfigureAwait(false);
            var m = args == null ? new Dictionary<string, object>() : new Dictionary<string, object>(args);
            int id = Interlocked.Increment(ref lastId);
            m["id"] = id;
            m["cmd"] = cmd;
            var t = new TaskCompletionSource<Node>(TaskCreationOptions.RunContinuationsAsynchronously);
            waiting[id] = t;
            lock (gate)
            {
                if (process == null) { waiting.TryRemove(id, out _); throw new Exception("El motor se cerró."); }
                input.WriteLine(Json.Write(m));
            }
            return await t.Task.ConfigureAwait(false);
        }

        public void Stop()
        {
            Process p;
            lock (gate) { p = process; process = null; }
            if (p == null) return;
            try { input.Close(); if (!p.WaitForExit(500)) p.Kill(); } catch (Exception) { }
        }

        public void Dispose() => Stop();
    }

    static class Log
    {
        static readonly object gate = new object();
        public static void Write(string s)
        {
            try
            {
                lock (gate)
                {
                    Directory.CreateDirectory(Settings.Folder);
                    var f = Path.Combine(Settings.Folder, "log.txt");
                    if (File.Exists(f) && new FileInfo(f).Length > 512 * 1024) File.Delete(f);
                    File.AppendAllText(f, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss ") + s + Environment.NewLine);
                }
            }
            catch (IOException) { }
        }
    }
}
