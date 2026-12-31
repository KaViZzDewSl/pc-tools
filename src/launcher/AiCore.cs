// The AI on the PC itself: Google's Gemma 4 E2B (Apache 2.0) in llama.cpp (MIT). Nothing it is asked leaves the PC.
// The files come once from their makers and are used only when their SHA-256 is exactly the one written here.
// The model is started for a question and closed again after three quiet minutes, so it costs no memory in between.
// Made by Yuwan Kavindu.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading;

namespace PCToolsLink
{
    class AiPart { public string Url, Sha, Name; public long Size; }
    static class AiFiles
    {
        public static AiPart Engine = new AiPart { Name = "engine.zip", Size = 0, Sha = "896b05d7afcf36fafa42406372928e2fde16f20084d7972c94c6dfbb804826f4", Url = "https://github.com/ggml-org/llama.cpp/releases/download/b13709/llama-b13709-bin-win-cpu-x64.zip" };
        public static AiPart Model = new AiPart { Name = "model.gguf", Size = 3349516256, Sha = "fa401b55b07ee70a54c6dae3903c783a6e65064312529ea57175cb5f8dec6634", Url = "https://huggingface.co/google/gemma-4-E2B-it-qat-q4_0-gguf/resolve/main/gemma-4-E2B_q4_0-it.gguf" };
        public static string PerPc { get { return Path.Combine(Environment.GetEnvironmentVariable("ProgramW6432") ?? Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Link", "ai"); } }
        public static string PerUser { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AI"); } }
        public static bool Ready(string dir) { return File.Exists(Path.Combine(dir, "ready")) && File.Exists(Path.Combine(dir, "model.gguf")) && File.Exists(Path.Combine(dir, "engine", "llama-server.exe")); }
        public static string Find() { var t = Environment.GetEnvironmentVariable("PT_AI"); return (string.IsNullOrEmpty(t) ? new[] { PerPc, PerUser } : new[] { t }).FirstOrDefault(Ready); }

        [StructLayout(LayoutKind.Sequential)] class Mem { public uint len = 64, load; public ulong total, free, a, b, c, d, e; }
        [DllImport("kernel32.dll")] static extern bool GlobalMemoryStatusEx([In, Out] Mem m);
        public static double FreeGb() { var m = new Mem(); GlobalMemoryStatusEx(m); return m.free / 1073741824.0; }
        public static double TotalGb() { var m = new Mem(); GlobalMemoryStatusEx(m); return m.total / 1073741824.0; }

        static string Hash(string f) { using (var s = new FileStream(f, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 20)) using (var h = SHA256.Create()) return BitConverter.ToString(h.ComputeHash(s)).Replace("-", "").ToLowerInvariant(); }
        // from: a folder that may hold the same two files already (the Launchpad kit), or null
        public static void Install(string dir, string from, Action<int> pct, Func<bool> stop)
        {
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12; Directory.CreateDirectory(dir);
            var root = new DriveInfo(Path.GetPathRoot(Path.GetFullPath(dir))); if (root.AvailableFreeSpace < Model.Size + 2L * 1073741824) throw new Exception("There isn't enough space. The AI needs 3.4 GB and has to leave 2 GB free.");
            foreach (var f in new[] { Engine, Model })
            {
                string to = Path.Combine(dir, f.Name), kit = from == null ? null : Path.Combine(from, f.Name); if (File.Exists(to) && Hash(to) == f.Sha) continue;
                if (kit != null && File.Exists(kit)) File.Copy(kit, to, true); else Get(f, to, p => { if (f == Model) pct(p); }, stop);
                if (Hash(to) != f.Sha) { File.Delete(to); throw new Exception("The download was damaged or changed, so it was thrown away. Try again."); }
            }
            string e = Path.Combine(dir, "engine"); Directory.CreateDirectory(e);
            using (var z = ZipFile.OpenRead(Path.Combine(dir, Engine.Name))) foreach (var x in z.Entries)
            {
                string n = x.Name.ToLowerInvariant(); if (n == "" || !(n == "llama-server.exe" || n == "license" || n.StartsWith("license-") || (n.EndsWith(".dll") && (n.StartsWith("ggml") && !n.Contains("rpc") || n == "llama.dll" || n == "llama-common.dll" || n == "llama-server-impl.dll" || n == "mtmd.dll" || n == "libomp.dll")))) continue;
                x.ExtractToFile(Path.Combine(e, n), true);
            }
            File.WriteAllText(Path.Combine(dir, "ready"), Model.Sha); File.Delete(Path.Combine(dir, Engine.Name)); pct(100);
        }
        static void Get(AiPart f, string to, Action<int> pct, Func<bool> stop)   // carries on where it stopped
        {
            string part = to + ".part"; int fails = 0, last = -1;
            for (; ; )
            {
                long have = File.Exists(part) ? new FileInfo(part).Length : 0, total = f.Size;
                try
                {
                    if (f.Size == 0 || have < f.Size)
                    {
                        var q = (HttpWebRequest)WebRequest.Create(f.Url); q.UserAgent = "Mozilla/5.0"; q.Timeout = 30000; q.ReadWriteTimeout = 60000; if (f.Size > 0 && have > 0) q.AddRange(have); else have = 0;
                        using (var r = (HttpWebResponse)q.GetResponse()) using (var s = r.GetResponseStream())
                        {
                            if (have > 0 && r.StatusCode != HttpStatusCode.PartialContent) have = 0; if (total == 0) total = Math.Max(1, r.ContentLength);
                            using (var o = new FileStream(part, have > 0 ? FileMode.Append : FileMode.Create, FileAccess.Write, FileShare.None, 1 << 20))
                            {
                                var b = new byte[1 << 18]; int n; while ((n = s.Read(b, 0, b.Length)) > 0) { if (stop()) throw new OperationCanceledException("Stopped."); o.Write(b, 0, n); have += n; fails = 0; int p = (int)(99 * Math.Min(have, total) / total); if (p != last) pct(last = p); }
                            }
                        }
                        if (have < total) throw new IOException("the connection was cut");
                    }
                    if (File.Exists(to)) File.Delete(to); File.Move(part, to); return;
                }
                catch (OperationCanceledException) { throw; }
                catch (Exception ex) { if (++fails > 8) throw new Exception("The download stopped: " + ex.Message + " It carries on from here next time."); for (int i = 0; i < 10 * Math.Min(fails, 6) && !stop(); i++) Thread.Sleep(500); if (stop()) throw new OperationCanceledException("Stopped."); }
            }
        }
    }

    class AiServer : IDisposable
    {
        [StructLayout(LayoutKind.Sequential)] struct JobLimit { public long a, b; public uint Flags; public UIntPtr c, d; public uint e; public UIntPtr f; public uint g, h; public ulong i1, i2, i3, i4, i5, i6; public UIntPtr j, k, l, m; }
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern IntPtr CreateJobObject(IntPtr a, string n);
        [DllImport("kernel32.dll")] static extern bool SetInformationJobObject(IntPtr j, int c, ref JobLimit l, int n);
        [DllImport("kernel32.dll")] static extern bool AssignProcessToJobObject(IntPtr j, IntPtr p);
        static IntPtr job;   // when the app closes or crashes, Windows closes the model too
        readonly object gate = new object(); Process p; int port; string key; Timer idle; volatile HttpWebRequest current; volatile bool cancelled; public Action<string> Log = s => { };
        public const double NeedGb = 2.0;

        void Start()
        {
            if (p != null && !p.HasExited) return; string dir = AiFiles.Find(); if (dir == null) throw new Exception("The AI isn't on this PC yet.");
            double free = AiFiles.FreeGb(); if (free < NeedGb) throw new Exception(string.Format("Only {0:0.0} GB of memory is free. The AI needs {1:0} GB. Close an app and try again.", free, NeedGb));
            var l = new TcpListener(IPAddress.Loopback, 0); l.Start(); port = ((IPEndPoint)l.LocalEndpoint).Port; l.Stop(); var rb = new byte[24]; using (var r = RandomNumberGenerator.Create()) r.GetBytes(rb); key = BitConverter.ToString(rb).Replace("-", "");
            int cores = Math.Max(2, Math.Min(8, Environment.ProcessorCount / 2)); string e = Path.Combine(dir, "engine");
            var i = new ProcessStartInfo(Path.Combine(e, "llama-server.exe"), "-m \"" + Path.Combine(dir, "model.gguf") + "\" --host 127.0.0.1 --port " + port + " -c 4096 -np 1 -t " + cores + " -ngl 0 --no-webui --cache-ram 0 --no-warmup --offline") { UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = e };
            i.EnvironmentVariables["LLAMA_API_KEY"] = key; p = Process.Start(i); // normal priority: somebody is waiting for the answer
            if (job == IntPtr.Zero) { job = CreateJobObject(IntPtr.Zero, null); var jl = new JobLimit { Flags = 0x2000 }; SetInformationJobObject(job, 9, ref jl, Marshal.SizeOf(typeof(JobLimit))); } AssignProcessToJobObject(job, p.Handle);
            for (var t = Stopwatch.StartNew(); ; Thread.Sleep(150))
            {
                if (p.HasExited) throw new Exception("The AI couldn't start (" + p.ExitCode + ")."); if (cancelled) throw new OperationCanceledException();
                try { var q = (HttpWebRequest)WebRequest.Create("http://127.0.0.1:" + port + "/health"); q.Proxy = null; q.Timeout = 2000; using (q.GetResponse()) return; } catch (WebException) { }
                if (t.Elapsed.TotalSeconds > 120) { Kill(); throw new Exception("The AI took too long to start. This PC is too busy right now."); }
            }
        }
        // messages: [{role, content}]. grammar: the only answers allowed (GBNF), or empty. say: gets each new piece.
        public string Ask(object[] messages, string grammar, int max, Action<string> say)
        {
            lock (gate)
            {
                cancelled = false; if (idle != null) idle.Dispose(); var all = new StringBuilder();
                try
                {
                    Start(); var body = new Dictionary<string, object> { { "messages", messages }, { "temperature", 0 }, { "max_tokens", max }, { "stream", true }, { "cache_prompt", true }, { "repeat_penalty", 1.1 }, { "chat_template_kwargs", new { enable_thinking = false } } };
                    if (!string.IsNullOrEmpty(grammar)) body["grammar"] = grammar;
                    var q = (HttpWebRequest)WebRequest.Create("http://127.0.0.1:" + port + "/v1/chat/completions"); q.Proxy = null; q.Method = "POST"; q.ContentType = "application/json"; q.Headers["Authorization"] = "Bearer " + key; q.Timeout = 240000; q.ReadWriteTimeout = 120000; current = q;
                    var b = Encoding.UTF8.GetBytes(Core.Json.Serialize(body)); using (var s = q.GetRequestStream()) s.Write(b, 0, b.Length);
                    using (var r = q.GetResponse()) using (var s = new StreamReader(r.GetResponseStream(), Encoding.UTF8))
                    {
                        string x; while ((x = s.ReadLine()) != null) { if (!x.StartsWith("data: {")) continue; var c = Core.Arr(Core.Parse(x.Substring(6)), "choices").FirstOrDefault() as Dictionary<string, object>; string t = Core.Str(Core.Obj(c, "delta"), "content"); if (t != "") { all.Append(t); say(t); } }
                    }
                    return all.ToString();
                }
                catch (Exception) { if (cancelled) return all.ToString(); throw; }
                finally { current = null; idle = new Timer(o => { lock (gate) Kill(); }, null, 180000, Timeout.Infinite); }
            }
        }
        // one question from a page: pieces go back as {type:"ai", id, text}, then {done:true} or {error}
        public void FromPage(Dictionary<string, object> m, Action<object> send)
        {
            string id = Core.Str(m, "id"); var msgs = Core.Arr(m, "messages").Take(8).ToArray(); int max = (int)Math.Max(8, Math.Min(400, Core.Num(m, "max"))); string grammar = Core.Str(m, "grammar");
            new Thread(() =>
            {
                try { var buf = new StringBuilder(); var t = Stopwatch.StartNew(); string all = Ask(msgs, grammar, max, x => { buf.Append(x); if (t.ElapsedMilliseconds > 90) { send(new { type = "ai", id = id, text = buf.ToString() }); buf.Clear(); t.Restart(); } }); send(new { type = "ai", id = id, done = true, all = all }); }
                catch (Exception ex) { Log("ai: " + ex.Message); send(new { type = "ai", id = id, error = ex is WebException ? "The AI stopped answering. Try again." : ex.Message }); }
            }) { IsBackground = true }.Start();
        }
        // reads the facts while the question is still being typed, so the answer starts sooner
        public void Warm(Dictionary<string, object> m) { new Thread(() => { try { Ask(Core.Arr(m, "messages").Take(1).ToArray(), null, 1, x => { }); } catch (Exception ex) { Log("ai warm: " + ex.Message); } }) { IsBackground = true }.Start(); }
        public void Cancel() { cancelled = true; var c = current; if (c != null) try { c.Abort(); } catch { } }
        void Kill() { try { if (p != null && !p.HasExited) p.Kill(); } catch { } p = null; }
        public void Dispose() { Cancel(); Kill(); if (idle != null) idle.Dispose(); }
    }
}
