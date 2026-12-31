// Fix: finds the driver for a hardware id in Microsoft's Update Catalog, downloads it and checks it.
// A driver is used only when: the catalogue lists this exact device, it's for this processor and this Windows, the file comes from
// Microsoft's download servers, and its SHA-256 (or SHA-1) is the one the catalogue gives. Windows checks the signature again when it installs.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace PTFix
{
    class Package { public string Id, Title, Products, Class, Version, Arch, Model; public DateTime Date; public long Size; public List<string> Hardware = new List<string>(); }

    static class Catalog
    {
        const string Root = "https://www.catalog.update.microsoft.com/";
        public static readonly bool Arm = string.Equals(Environment.GetEnvironmentVariable("PROCESSOR_ARCHITEW6432") ?? Environment.GetEnvironmentVariable("PROCESSOR_ARCHITECTURE"), "ARM64", StringComparison.OrdinalIgnoreCase);
        static Catalog() { ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12; ServicePointManager.DefaultConnectionLimit = 16; }

        static string Get(string url, string post = null)
        {
            for (int n = 0; ; n++)
                try
                {
                    var q = (HttpWebRequest)WebRequest.Create(url); q.UserAgent = "Mozilla/5.0"; q.Timeout = 40000; q.ReadWriteTimeout = 40000; q.AutomaticDecompression = DecompressionMethods.GZip;
                    if (post != null) { q.Method = "POST"; q.ContentType = "application/x-www-form-urlencoded"; var b = Encoding.UTF8.GetBytes(post); using (var s = q.GetRequestStream()) s.Write(b, 0, b.Length); }
                    using (var r = q.GetResponse()) using (var s = new StreamReader(r.GetResponseStream(), Encoding.UTF8)) return s.ReadToEnd();
                }
                catch (WebException ex) { if (n >= 1) throw new Exception("Microsoft's driver catalogue can't be reached. Check the internet and try again.", ex); System.Threading.Thread.Sleep(1500); }
        }
        static string Text(string html) { return Regex.Replace(WebUtility.HtmlDecode(Regex.Replace(html, "<[^>]*>", " ")), @"\s+", " ").Trim(); }

        public static List<Package> Search(string what) { return ParseSearch(Get(Root + "Search.aspx?q=" + Uri.EscapeDataString(what))); }
        public static List<Package> ParseSearch(string html)
        {
            var list = new List<Package>();
            foreach (Match m in Regex.Matches(html, @"id=['""]([0-9a-f-]{36})_link['""][^>]*>(.*?)</a>", RegexOptions.Singleline | RegexOptions.IgnoreCase))
            {
                string id = m.Groups[1].Value; Func<int, string> cell = n => { var c = Regex.Match(html, "id=\"" + id + "_C" + n + "_R\\d+\"[^>]*>(.*?)</td>", RegexOptions.Singleline); return c.Success ? Text(c.Groups[1].Value) : ""; };
                DateTime d; long size; DateTime.TryParse(cell(4), CultureInfo.GetCultureInfo("en-US"), DateTimeStyles.None, out d);
                long.TryParse(Regex.Match(html, "id=\"" + id + "_originalSize\">(\\d+)<").Groups[1].Value, out size);
                list.Add(new Package { Id = id, Title = Text(m.Groups[2].Value), Products = cell(2), Class = cell(3), Date = d, Version = cell(5), Size = size });
            }
            return list;
        }
        public static void Details(Package p) { ParseDetails(p, Get(Root + "ScopedViewInline.aspx?updateid=" + p.Id)); }
        public static void ParseDetails(Package p, string html)
        {
            string all = Text(Regex.Replace(html, "<script.*?</script>", "", RegexOptions.Singleline | RegexOptions.IgnoreCase));
            p.Arch = Regex.Match(all, @"Architecture:\s*(\S+)").Groups[1].Value.ToUpperInvariant();
            p.Model = Regex.Match(all, @"Driver Model:\s*(.*?)\s*Driver Provider:").Groups[1].Value;
            var h = Regex.Match(html, "id=\"driverhwIDs\"[^>]*>(.*?)<div[^>]*id=\"(?!driverhwIDs)", RegexOptions.Singleline); string part = h.Success ? h.Groups[1].Value : Regex.Match(html, "id=\"driverhwIDs\"[^>]*>(.*)", RegexOptions.Singleline).Groups[1].Value;
            p.Hardware = Regex.Split(part, "<[^>]*>|\r|\n").Select(x => WebUtility.HtmlDecode(x).Trim()).Where(x => x.Length > 3 && !x.Contains(" ") || x.IndexOf('\\') > 0).Distinct().ToList();
        }

        // the oldest Windows build this driver is for; int.MaxValue when it isn't for a desktop Windows at all
        public static int MinBuild(string products)
        {
            int best = int.MaxValue;
            foreach (Match m in Regex.Matches(products, @"Windows (?!Server)(?:- Client|11|10|8\.1|8|7)[^,]*(?:,\s*version (\w+))?[^,]*", RegexOptions.IgnoreCase))
            {
                string v = (m.Groups[1].Success ? m.Groups[1].Value : Regex.Match(m.Value, @"version (\w+)", RegexOptions.IgnoreCase).Groups[1].Value).ToUpperInvariant(); bool eleven = m.Value.IndexOf("Windows 11", StringComparison.OrdinalIgnoreCase) >= 0; int b;
                switch (v) { case "1507": b = 10240; break; case "1511": b = 10586; break; case "1607": b = 14393; break; case "1703": b = 15063; break; case "1709": b = 16299; break; case "1803": b = 17134; break; case "1809": b = 17763; break; case "1903": b = 18362; break; case "1909": b = 18363; break; case "2004": b = 19041; break; case "20H2": b = 19042; break; case "21H1": b = 19043; break;
                    case "21H2": b = eleven || m.Value.IndexOf("- Client", StringComparison.OrdinalIgnoreCase) > 0 ? 22000 : 19044; break; case "22H2": b = eleven ? 22621 : 19045; break; case "23H2": b = 22631; break; case "24H2": b = 26100; break; case "25H2": b = 26200; break; case "26H1": b = 28000; break; case "26H2": b = 26300; break; case "": b = eleven ? 22000 : 1; break; default: b = 30000; break; }
                best = Math.Min(best, b);
            }
            return best;
        }
        public static int Build { get { return Environment.OSVersion.Version.Build >= 10240 ? Environment.OSVersion.Version.Build : int.Parse((string)Microsoft.Win32.Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows NT\CurrentVersion", "CurrentBuildNumber", "19045")); } }
        public static Version Ver(string s) { Version v; return Version.TryParse(s ?? "", out v) ? v : new Version(0, 0); }

        static bool Has(Package p, IEnumerable<string> ids) { return ids.Any(i => p.Hardware.Any(h => string.Equals(h, i, StringComparison.OrdinalIgnoreCase))); }
        // the best drivers for these ids, best first (at most three: the second is tried when the first doesn't take)
        public static List<Package> Best(IEnumerable<string> queries, IEnumerable<string> ids, Action<string> say)
        {
            var good = new List<Package>(); var seen = new HashSet<string>(); int build = Build; var all = ids.ToList();
            foreach (string q in queries)
            {
                say("Looking for " + q);
                var rows = Search(q).Where(p => p.Class.StartsWith("Drivers") && MinBuild(p.Products) <= build && seen.Add(p.Id)).OrderByDescending(p => p.Date).ThenByDescending(p => Ver(p.Version)).Take(16).ToList();
                System.Threading.Tasks.Parallel.ForEach(rows, new System.Threading.Tasks.ParallelOptions { MaxDegreeOfParallelism = 6 }, p => { try { Details(p); } catch (Exception) { p.Arch = ""; } });
                foreach (var p in rows)
                {
                    if (p.Arch != (Arm ? "ARM64" : "AMD64") || !Has(p, all)) continue;
                    if (good.Any(g => g.Version == p.Version && g.Title == p.Title)) continue;
                    good.Add(p); if (good.Count == 3) return good;
                }
                if (good.Count > 0) return good;   // an exact match beats a newer general one
            }
            return good;
        }

        public static string Download(Package p, string dir, Action<string, double> say)
        {
            string j = "[{\"size\":0,\"languages\":\"\",\"uidInfo\":\"" + p.Id + "\",\"updateID\":\"" + p.Id + "\"}]", html = Get(Root + "DownloadDialog.aspx", "updateIDs=" + Uri.EscapeDataString(j));
            string url = Regex.Match(html, @"files\[0\]\.url\s*=\s*'([^']+)'").Groups[1].Value, s256 = Regex.Match(html, @"files\[0\]\.sha256\s*=\s*'([^']+)'").Groups[1].Value, s1 = Regex.Match(html, @"files\[0\]\.digest\s*=\s*'([^']+)'").Groups[1].Value;
            Uri u; if (!Uri.TryCreate(url, UriKind.Absolute, out u) || !Trusted(u.Host)) throw new Exception("The catalogue gave no download from Microsoft for this driver.");
            if (s256 == "" && s1 == "") throw new Exception("The catalogue gave no checksum for this driver, so it wasn't used.");
            Directory.CreateDirectory(dir); string cab = Path.Combine(dir, "driver.cab");
            var free = new DriveInfo(Path.GetPathRoot(Path.GetFullPath(dir))).AvailableFreeSpace; if (free < p.Size * 4 + 500L * 1048576) throw new Exception("There isn't enough free space for this driver (" + (p.Size >> 20) + " MB).");
            var q = (HttpWebRequest)WebRequest.Create(new UriBuilder(u) { Scheme = "https", Port = 443 }.Uri); q.UserAgent = "Mozilla/5.0"; q.Timeout = 40000; q.ReadWriteTimeout = 60000; q.AllowAutoRedirect = false;
            using (var r = (HttpWebResponse)q.GetResponse()) using (var s = r.GetResponseStream()) using (var o = File.Create(cab))
            {
                if (r.StatusCode != HttpStatusCode.OK) throw new Exception("Microsoft's download server answered " + (int)r.StatusCode + ".");
                long total = Math.Max(1, r.ContentLength), have = 0; int n; var b = new byte[1 << 17]; var t = Stopwatch.StartNew();
                while ((n = s.Read(b, 0, b.Length)) > 0) { o.Write(b, 0, n); have += n; if (t.ElapsedMilliseconds > 300) { t.Restart(); say(string.Format("Downloading {0:0} of {1:0} MB", have / 1048576.0, Math.Ceiling(total / 1048576.0)), (double)have / total); } }
                if (r.ContentLength > 0 && have != r.ContentLength) throw new Exception("The download was cut off. Try again.");
            }
            using (var s = File.OpenRead(cab)) using (var h = s256 != "" ? (HashAlgorithm)SHA256.Create() : SHA1.Create())
                if (Convert.ToBase64String(h.ComputeHash(s)) != (s256 != "" ? s256 : s1)) { s.Close(); File.Delete(cab); throw new Exception("The download was damaged or changed, so it was thrown away. Try again."); }
            say("Unpacking the driver", 1); string to = Path.Combine(dir, "files"); Directory.CreateDirectory(to);
            string x; int code = Run.Exe("expand.exe", "-F:* \"" + cab + "\" \"" + to + "\"", 600, out x); File.Delete(cab); if (code != 0) throw new Exception("The driver package couldn't be unpacked.");
            foreach (string inner in Directory.GetFiles(to, "*.cab")) { if (Directory.GetFiles(to, "*.inf", SearchOption.AllDirectories).Length > 0) break; string sub = Path.Combine(to, Path.GetFileNameWithoutExtension(inner)); Directory.CreateDirectory(sub); Run.Exe("expand.exe", "-F:* \"" + inner + "\" \"" + sub + "\"", 600, out x); }
            return to;
        }
        public static bool Trusted(string host) { host = host.ToLowerInvariant(); return host.EndsWith(".windowsupdate.com") || host.EndsWith(".update.microsoft.com") || host.EndsWith(".delivery.mp.microsoft.com"); }
    }

    static class Run
    {
        static readonly string Sys = Environment.GetFolderPath(Environment.SpecialFolder.System);
        // Windows' own tools, by full path, always with a time limit
        public static int Exe(string exe, string args, int seconds, out string output, Dictionary<string, string> env = null)
        {
            var i = new ProcessStartInfo(exe == "powershell.exe" ? Path.Combine(Sys, @"WindowsPowerShell\v1.0\powershell.exe") : Path.Combine(Sys, exe), args) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true, WorkingDirectory = Sys };
            if (env != null) foreach (var e in env) i.EnvironmentVariables[e.Key] = e.Value ?? "";
            var sb = new StringBuilder(); using (var p = new Process { StartInfo = i })
            {
                p.OutputDataReceived += (s, e) => { if (e.Data != null) lock (sb) sb.AppendLine(e.Data); }; p.ErrorDataReceived += (s, e) => { if (e.Data != null) lock (sb) sb.AppendLine(e.Data); };
                p.Start(); p.BeginOutputReadLine(); p.BeginErrorReadLine();
                if (!p.WaitForExit(seconds * 1000)) { try { p.Kill(); } catch { } lock (sb) output = sb.ToString(); return -1; }
                p.WaitForExit(); lock (sb) output = sb.ToString(); return p.ExitCode;
            }
        }
        // values go in as environment variables, never into the script text: printer names come from the network
        public static void Ps(string script, int seconds, params string[] values)
        {
            var env = new Dictionary<string, string>(); for (int n = 0; n < values.Length; n++) env["DGF" + (n + 1)] = values[n];
            string o, full = "$ErrorActionPreference='Stop';$ProgressPreference='SilentlyContinue';try{" + script + ";exit 0}catch{[Console]::Out.WriteLine($_.Exception.Message);exit 1}";
            int c = Exe("powershell.exe", "-NoProfile -NonInteractive -ExecutionPolicy Bypass -EncodedCommand " + Convert.ToBase64String(Encoding.Unicode.GetBytes(full)), seconds, out o, env);
            if (c == -1) throw new Exception("Windows took too long to answer. Restart the PC and try again."); if (c != 0) throw new Exception(o.Trim().Length > 0 ? o.Trim() : "Windows refused (" + c + ").");
        }
    }

    // reads a driver's .inf: which models it has and for which hardware ids
    class Inf
    {
        public string Path, Class; public List<KeyValuePair<string, string>> Models = new List<KeyValuePair<string, string>>();   // hardware id -> model name
        public static Inf Read(string file)
        {
            var r = new Inf { Path = file, Class = "" }; var str = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase); var rows = new List<string[]>(); string sec = ""; string[] lines;
            try { lines = File.ReadAllLines(file, Encoding.Default); } catch { return r; }
            if (lines.Length > 0 && lines[0].IndexOf('\0') >= 0) lines = File.ReadAllLines(file, Encoding.Unicode);
            var models = new HashSet<string>(StringComparer.OrdinalIgnoreCase); var bySec = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
            foreach (string raw in lines)
            {
                string l = raw.Trim(); if (l.Length == 0 || l[0] == ';') continue;
                if (l[0] == '[') { int e = l.IndexOf(']'); sec = e > 0 ? l.Substring(1, e - 1).Trim() : ""; continue; }
                List<string> b; if (!bySec.TryGetValue(sec, out b)) bySec[sec] = b = new List<string>(); b.Add(l);
            }
            Func<string, string> val = x => { x = x.Trim(); int q = x.StartsWith("\"") ? x.IndexOf('"', 1) : -1; if (q > 0) return x.Substring(1, q - 1); int c = x.IndexOf(';'); return (c >= 0 ? x.Substring(0, c) : x).Trim(); };
            foreach (var k in bySec.Where(k => k.Key.StartsWith("Strings", StringComparison.OrdinalIgnoreCase)).OrderBy(k => k.Key.Length)) foreach (string l in k.Value) { int e = l.IndexOf('='); if (e > 0) { string n = l.Substring(0, e).Trim(' ', '\t', '"'); if (!str.ContainsKey(n)) str[n] = val(l.Substring(e + 1)); } }
            Func<string, string> sub = x => Regex.Replace(x, "%([^%]+)%", m => { string v; return str.TryGetValue(m.Groups[1].Value, out v) ? v : m.Value; });
            List<string> ver, man; if (bySec.TryGetValue("Version", out ver)) foreach (string l in ver) if (Regex.IsMatch(l, @"^Class\s*=", RegexOptions.IgnoreCase)) r.Class = sub(val(l.Substring(l.IndexOf('=') + 1)));
            if (!bySec.TryGetValue("Manufacturer", out man)) return r; string cpu = Catalog.Arm ? "NTarm64" : "NTamd64";
            foreach (string l in man)
            {
                var a = val(l.Substring(l.IndexOf('=') + 1)).Split(',').Select(x => x.Trim()).ToArray(); if (a.Length < 2) continue;
                foreach (string t in a.Skip(1).Where(t => t.StartsWith(cpu, StringComparison.OrdinalIgnoreCase)))
                {
                    var need = Regex.Match(t, @"\.10\.0\.[^.]*\.[^.]*\.(\d+)$"); if (need.Success && int.Parse(need.Groups[1].Value) > Catalog.Build) continue;   // for a newer Windows than this one
                    List<string> m; if (!bySec.TryGetValue(a[0] + "." + t, out m)) continue;
                    foreach (string x in m)
                    {
                        var g = Regex.Match(x, "^(\"[^\"]*\"|[^=]+?)\\s*=\\s*(.+)$"); if (!g.Success) continue; string name = sub(g.Groups[1].Value.Trim(' ', '"'));
                        foreach (string id in sub(g.Groups[2].Value).Split(',').Skip(1)) { string h = val(id); if (h != "") r.Models.Add(new KeyValuePair<string, string>(h, name)); }
                    }
                }
            }
            return r;
        }
        public string Model(IEnumerable<string> ids) { foreach (string i in ids) foreach (var m in Models) if (string.Equals(m.Key, i, StringComparison.OrdinalIgnoreCase)) return m.Value; return null; }
        public bool Main { get { return !Regex.IsMatch(Class, "^(Extension|SoftwareComponent)$", RegexOptions.IgnoreCase); } }

        public static List<Inf> Folder(string dir) { var l = new List<Inf>(); if (Directory.Exists(dir)) foreach (string f in Directory.GetFiles(dir, "*.inf", SearchOption.AllDirectories)) l.Add(Read(f)); return l; }
    }
}
