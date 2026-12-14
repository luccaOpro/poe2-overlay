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
        readonly object gate = new object();
        Session current;
        int lastId;

        sealed class Session
        {
            public Process Process;
            public StreamWriter Input;
            public readonly SemaphoreSlim Writing = new SemaphoreSlim(1);
            public readonly TaskCompletionSource<bool> Ready = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            public readonly ConcurrentDictionary<int, TaskCompletionSource<Node>> Waiting = new ConcurrentDictionary<int, TaskCompletionSource<Node>>();
        }

        public Engine(Func<string> pobDir) { this.pobDir = pobDir; }
        public bool Running { get { lock (gate) return current != null; } }
        public event Action Failed;

        Session Start()
        {
            lock (gate)
            {
                if (current != null) return current;
                var pob = pobDir() ?? throw new InvalidOperationException("No encontramos Path of Building (PoE2) instalado.");
                var p = new Process
                {
                    StartInfo = new ProcessStartInfo(Assembly.GetExecutingAssembly().Location, $"--engine \"{pob}\" \"{Path.Combine(Settings.Folder, "engine")}\"")
                    {
                        UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true, RedirectStandardOutput = true,
                        StandardOutputEncoding = Encoding.UTF8,
                    },
                    EnableRaisingEvents = true,
                };
                var session = new Session { Process = p };
                p.OutputDataReceived += (s, e) => { if (e.Data != null) Receive(session, e.Data); };
                p.Exited += (s, e) => Close(session, new IOException("El motor se cerró."), true);
                try
                {
                    p.Start();
                    session.Input = new StreamWriter(p.StandardInput.BaseStream, new UTF8Encoding(false)) { NewLine = "\n" };
                    current = session;
                    p.BeginOutputReadLine();
                    return session;
                }
                catch
                {
                    current = null;
                    Terminate(session);
                    throw;
                }
            }
        }

        void Receive(Session session, string line)
        {
            Node m;
            try { m = Json.Read(line); } catch (Exception) { return; }
            if (m["event"].Text == "ready") session.Ready.TrySetResult(true);
            else if (m["event"].Text == "fatal") Close(session, new IOException(m["error"].Text), true);
            else if (session.Waiting.TryRemove(m["id"].Int, out var t))
            {
                if (m["error"].Exists) t.TrySetException(new Exception(m["error"].Text));
                else t.TrySetResult(m["result"]);
            }
        }

        void Close(Session session, Exception error, bool failed)
        {
            lock (gate)
            {
                if (current != session) return;
                current = null;
                if (failed) Failed?.Invoke();
            }
            session.Ready.TrySetException(error);
            foreach (var id in session.Waiting.Keys)
                if (session.Waiting.TryRemove(id, out var t)) t.TrySetException(error);
            Terminate(session);
        }

        static void Terminate(Session session)
        {
            try
            {
                if (!session.Process.HasExited)
                {
                    session.Process.Kill();
                    session.Process.WaitForExit(500);
                }
            }
            catch (Exception e) when (e is InvalidOperationException || e is System.ComponentModel.Win32Exception) { }
            try { session.Input?.BaseStream.Dispose(); } catch (IOException) { }
            session.Process.Dispose();
        }

        async Task<T> Within<T>(Session session, Task<T> work, int seconds, string message)
        {
            using (var timer = new CancellationTokenSource())
            {
                if (await Task.WhenAny(work, Task.Delay(TimeSpan.FromSeconds(seconds), timer.Token)).ConfigureAwait(false) != work)
                    Close(session, new TimeoutException(message), true);
                timer.Cancel();
                return await work.ConfigureAwait(false);
            }
        }

        async Task Write(Session session, string text)
        {
            await session.Writing.WaitAsync().ConfigureAwait(false);
            try
            {
                await session.Input.WriteLineAsync(text).ConfigureAwait(false);
                await session.Input.FlushAsync().ConfigureAwait(false);
            }
            catch (Exception e) when (e is IOException || e is InvalidOperationException)
            {
                Close(session, e, true);
            }
            finally { session.Writing.Release(); }
        }

        public async Task<Node> Call(string cmd, Dictionary<string, object> args = null)
        {
            var session = Start();
            await Within(session, session.Ready.Task, 35, "El motor tardó demasiado en iniciar. Probá de nuevo.").ConfigureAwait(false);
            var m = args == null ? new Dictionary<string, object>() : new Dictionary<string, object>(args);
            int id = Interlocked.Increment(ref lastId);
            m["id"] = id;
            m["cmd"] = cmd;
            var t = new TaskCompletionSource<Node>(TaskCreationOptions.RunContinuationsAsynchronously);
            var text = Json.Write(m);
            lock (gate)
            {
                if (current != session) throw new IOException("El motor se cerró.");
                session.Waiting[id] = t;
            }
            _ = Write(session, text);
            return await Within(session, t.Task, 90, "El motor tardó demasiado en responder. Probá de nuevo.").ConfigureAwait(false);
        }

        public void Stop()
        {
            Session session;
            lock (gate) session = current;
            if (session != null) Close(session, new IOException("El motor se cerró."), false);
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
