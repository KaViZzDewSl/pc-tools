// Fix: the printers added to this PC, and the ones it can see on its own network.
// Added printers are read from the registry: asking the print service hangs when a network printer is switched off.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Win32;

namespace PTFix
{
    class PDriver { public string Name, Hardware, Folder; }
    class Queue { public string Name, Driver, Port, Kind, Host, State; public int HostPort = 9100; public bool Offline, DriverMissing; public string Hardware; }
    class NetPrinter
    {
        public string Ip, Name, Maker, Model, Commands = "", IppUrl; public bool Raw, Lpr, Driverless;
        public List<string> Ids() { var l = new List<string>(); if (Maker != null && Model != null) { string h = PTFix.Ids.PrinterId(Maker, Model); l.AddRange(new[] { "USBPRINT\\" + h, "WSDPRINT\\" + h, "LPTENUM\\" + h, h }); } return l; }
    }

    static class Printers
    {
        const string Print = @"SYSTEM\CurrentControlSet\Control\Print\";
        static readonly Regex Virtual = new Regex(@"PDF|XPS Document|OneNote|\bFax\b|AnyDesk|Universal Print Class|Remote Desktop|TeamViewer|RustDesk|Snagit", RegexOptions.IgnoreCase);

        public static List<PDriver> Drivers()
        {
            var l = new List<PDriver>(); string env = Print + @"Environments\Windows " + (Catalog.Arm ? "ARM64" : "x64") + @"\Drivers";
            foreach (string v in new[] { "Version-3", "Version-4" }) using (var k = Registry.LocalMachine.OpenSubKey(env + "\\" + v)) if (k != null) foreach (string n in k.GetSubKeyNames()) using (var d = k.OpenSubKey(n))
                { string inf = d.GetValue("InfPath") as string; l.Add(new PDriver { Name = n, Hardware = d.GetValue("HardwareID") as string ?? "", Folder = string.IsNullOrEmpty(inf) ? null : Path.GetDirectoryName(inf) }); }
            return l;
        }
        public static List<Queue> Queues()
        {
            var l = new List<Queue>(); var have = new HashSet<string>(Drivers().Select(d => d.Name), StringComparer.OrdinalIgnoreCase);
            using (var k = Registry.LocalMachine.OpenSubKey(Print + "Printers")) if (k != null) foreach (string n in k.GetSubKeyNames()) using (var p = k.OpenSubKey(n))
            {
                var q = new Queue { Name = p.GetValue("Name") as string ?? n, Driver = p.GetValue("Printer Driver") as string ?? "", Port = (p.GetValue("Port") as string ?? "").Split(',')[0] };
                if (q.Port.Equals("PORTPROMPT:", StringComparison.OrdinalIgnoreCase) || q.Port.Equals("nul:", StringComparison.OrdinalIgnoreCase) || (Virtual.IsMatch(q.Name + " " + q.Driver) && !Regex.IsMatch(q.Port, @"^(USB|WSD|IP_|\d+\.)", RegexOptions.IgnoreCase))) continue;
                q.Offline = (Convert.ToInt64(p.GetValue("Attributes") ?? 0) & 0x400) != 0; q.DriverMissing = q.Driver == "" || !have.Contains(q.Driver);
                if (Regex.IsMatch(q.Port, @"^USB\d+$", RegexOptions.IgnoreCase)) q.Kind = "usb";
                else if (q.Port.StartsWith("WSD", StringComparison.OrdinalIgnoreCase)) { q.Kind = "wsd"; using (var e = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Enum\SWD\PRINTENUM\" + q.Port)) { var h = e == null ? null : e.GetValue("HardwareID") as string[]; if (h != null && h.Length > 0) q.Hardware = h[0]; } }
                else using (var t = Registry.LocalMachine.OpenSubKey(Print + @"Monitors\Standard TCP/IP Port\Ports\" + q.Port))
                    if (t != null) { q.Kind = "tcp"; q.Host = t.GetValue("HostName") as string; if (string.IsNullOrEmpty(q.Host)) q.Host = t.GetValue("IPAddress") as string; q.HostPort = Convert.ToInt32(t.GetValue("PortNumber") ?? 9100); } else q.Kind = "other";
                l.Add(q);
            }
            return l;
        }
        public static bool Spooler() { try { using (var s = new System.ServiceProcess.ServiceController("Spooler")) return s.Status == System.ServiceProcess.ServiceControllerStatus.Running; } catch { return false; } }

        // "Canon LBP6030/6040/6018L XPS" and "Canon LBP6030/6040/6018L" are the same printer; "Adobe PDF Converter" isn't. Compares the model numbers.
        public static bool SameModel(string a, string b)
        {
            Func<string, HashSet<string>> nums = s => new HashSet<string>(Regex.Matches(s ?? "", @"(?=[A-Za-z\-]*\d)[A-Za-z0-9\-]{3,}").Cast<Match>().Select(m => m.Value.Replace("-", "").ToUpperInvariant()));
            var x = nums(a); return x.Count > 0 && nums(b).Overlaps(x);
        }

        // ---------------------------------------------------------------- this PC's own network
        public static List<IPAddress> Neighbours()
        {
            var l = new List<IPAddress>();
            foreach (var n in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (n.OperationalStatus != OperationalStatus.Up || n.NetworkInterfaceType == NetworkInterfaceType.Loopback || n.NetworkInterfaceType == NetworkInterfaceType.Tunnel || n.NetworkInterfaceType == NetworkInterfaceType.Ppp) continue;
                if (Regex.IsMatch(n.Description, "Hyper-V|VirtualBox|VMware|TAP|WireGuard|Wintun|VPN", RegexOptions.IgnoreCase)) continue;
                var p = n.GetIPProperties(); if (!p.GatewayAddresses.Any(g => g.Address.AddressFamily == AddressFamily.InterNetwork && !g.Address.Equals(IPAddress.Any))) continue;
                foreach (var a in p.UnicastAddresses.Where(a => a.Address.AddressFamily == AddressFamily.InterNetwork))
                {
                    var b = a.Address.GetAddressBytes(); if (!(b[0] == 10 || b[0] == 192 && b[1] == 168 || b[0] == 172 && b[1] >= 16 && b[1] < 32)) continue;   // home and office networks only
                    for (int i = 1; i < 255; i++) if (i != b[3]) { var x = new IPAddress(new[] { b[0], b[1], b[2], (byte)i }); if (!l.Contains(x)) l.Add(x); }
                }
            }
            return l.Take(508).ToList();
        }
        public static bool Open(string host, int port, int ms)
        {
            using (var c = new TcpClient()) try { var t = c.ConnectAsync(host, port); return t.Wait(ms) && c.Connected; } catch { return false; }
        }
        static async Task<bool> OpenAsync(IPAddress ip, int port, int ms)
        {
            using (var c = new TcpClient()) try { var t = c.ConnectAsync(ip, port); if (await Task.WhenAny(t, Task.Delay(ms)) != t) { var ignore = t.ContinueWith(x => x.Exception); return false; } await t; return true; } catch { return false; }
        }
        public static List<NetPrinter> Discover(Action<int, int> say)
        {
            var all = Neighbours(); var found = new List<NetPrinter>(); int done = 0; var gate = new SemaphoreSlim(48);
            var work = all.Select(async ip =>
            {
                await gate.WaitAsync(); bool raw, ipp, lpr;
                try { var r = await Task.WhenAll(OpenAsync(ip, 9100, 900), OpenAsync(ip, 631, 900), OpenAsync(ip, 515, 900)); raw = r[0]; ipp = r[1]; lpr = r[2]; } finally { gate.Release(); }
                int n = Interlocked.Increment(ref done); if (n % 16 == 0) say(n, all.Count); if (!raw && !ipp && !lpr) return;
                var p = await Task.Run(() => Ask(ip.ToString(), raw, ipp, lpr)); if (p != null) lock (found) found.Add(p);
            }).ToArray();
            Task.WaitAll(work, 90000); lock (found) return found.OrderBy(p => p.Name).ToList();
        }
        public static NetPrinter Ask(string ip, bool raw, bool ipp, bool lpr)
        {
            var p = new NetPrinter { Ip = ip, Raw = raw, Lpr = lpr };
            if (ipp) foreach (string path in new[] { "/ipp/print", "/ipp/printer", "/ipp" })
            {
                var a = Ipp.Attributes("http://" + ip + ":631" + path); if (a == null) continue;
                Func<string, string> one = k => a.ContainsKey(k) ? a[k].FirstOrDefault() : null; p.IppUrl = "http://" + ip + ":631" + path; p.Name = one("printer-make-and-model"); Device1284(p, one("printer-device-id"));
                var f = a.ContainsKey("document-format-supported") ? a["document-format-supported"] : new List<string>(); p.Driverless = f.Any(x => x == "image/pwg-raster" || x == "image/urf" || x == "application/pdf" || x == "application/oxps") && a.ContainsKey("ipp-versions-supported") && a["ipp-versions-supported"].Any(v => v.StartsWith("2")); break;
            }
            if (p.Model == null) Device1284(p, Snmp.Get(ip, "1.3.6.1.4.1.2699.1.2.1.2.1.1.3.1")); if (p.Name == null) p.Name = Snmp.Get(ip, "1.3.6.1.2.1.25.3.2.1.3.1");
            if (p.Name == null && p.Model != null) p.Name = p.Model.StartsWith(p.Maker ?? "", StringComparison.OrdinalIgnoreCase) ? p.Model : p.Maker + " " + p.Model;
            if (p.Name == null && !raw) return null;   // a computer or a router that only shares something
            p.Name = Clean(p.Name) ?? "Printer that doesn't say its name"; return p;
        }
        static string Clean(string s) { s = Regex.Replace(s ?? "", @"[^\x20-\x7E]", "").Trim(); s = s.Split(';')[0].Trim(); return s == "" ? null : s.Length > 80 ? s.Substring(0, 80) : s; }
        // MFG:Canon;MDL:LBP6030;CMD:PCL6;
        public static void Device1284(NetPrinter p, string id)
        {
            if (id == null) return; foreach (string x in id.Split(';'))
            {
                int c = x.IndexOf(':'); if (c < 1) continue; string k = x.Substring(0, c).Trim().ToUpperInvariant(), v = x.Substring(c + 1).Trim();
                if (k == "MFG" || k == "MANUFACTURER") p.Maker = v; else if (k == "MDL" || k == "MODEL") p.Model = v; else if (k == "CMD" || k == "COMMAND SET") p.Commands = v.ToUpperInvariant();
            }
        }
    }

    static class Ipp   // asks a printer about itself (Get-Printer-Attributes); prints nothing
    {
        public static byte[] Question(string url)
        {
            var m = new MemoryStream(); Action<int, string, string> at = (tag, n, v) => { m.WriteByte((byte)tag); foreach (string s in new[] { n, v }) { var b = Encoding.ASCII.GetBytes(s); m.WriteByte((byte)(b.Length >> 8)); m.WriteByte((byte)b.Length); m.Write(b, 0, b.Length); } };
            m.Write(new byte[] { 1, 1, 0, 0x0B, 0, 0, 0, 1, 1 }, 0, 9); at(0x47, "attributes-charset", "utf-8"); at(0x48, "attributes-natural-language", "en"); at(0x45, "printer-uri", url.Replace("http://", "ipp://"));
            string f = "requested-attributes"; foreach (string a in new[] { "printer-make-and-model", "printer-device-id", "document-format-supported", "ipp-versions-supported" }) { at(0x44, f, a); f = ""; }
            m.WriteByte(3); return m.ToArray();
        }
        public static Dictionary<string, List<string>> Attributes(string url)
        {
            try
            {
                var q = (HttpWebRequest)WebRequest.Create(url); q.Method = "POST"; q.ContentType = "application/ipp"; q.Timeout = 4000; q.ReadWriteTimeout = 4000; q.Proxy = null; q.AllowAutoRedirect = false; q.ServicePoint.Expect100Continue = false;
                var b = Question(url); using (var s = q.GetRequestStream()) s.Write(b, 0, b.Length); using (var r = q.GetResponse()) using (var s = r.GetResponseStream()) { var m = new MemoryStream(); var x = new byte[8192]; int n; while ((n = s.Read(x, 0, x.Length)) > 0 && m.Length < 1 << 20) m.Write(x, 0, n); return Parse(m.ToArray()); }
            }
            catch { return null; }
        }
        public static Dictionary<string, List<string>> Parse(byte[] b)
        {
            if (b.Length < 9 || b[2] != 0) return null; var d = new Dictionary<string, List<string>>(); int i = 8; string name = null;
            while (i < b.Length)
            {
                int tag = b[i++]; if (tag == 3) break; if (tag < 0x10) continue; if (i + 2 > b.Length) break;
                int n = b[i] << 8 | b[i + 1]; i += 2; if (i + n + 2 > b.Length) break; if (n > 0) name = Encoding.UTF8.GetString(b, i, n); i += n;
                int v = b[i] << 8 | b[i + 1]; i += 2; if (i + v > b.Length) break; if (name != null && tag >= 0x40) { List<string> l; if (!d.TryGetValue(name, out l)) d[name] = l = new List<string>(); l.Add(Encoding.UTF8.GetString(b, i, v)); } i += v;
            }
            return d.Count > 0 ? d : null;
        }
    }

    static class Snmp   // one question with the public read name every printer comes with
    {
        static byte[] Tlv(byte tag, params byte[][] parts) { var v = parts.SelectMany(x => x).ToArray(); var h = v.Length < 128 ? new[] { tag, (byte)v.Length } : new[] { tag, (byte)0x82, (byte)(v.Length >> 8), (byte)v.Length }; return h.Concat(v).ToArray(); }
        public static byte[] Question(string oid)
        {
            var n = oid.Split('.').Select(int.Parse).ToArray(); var o = new List<byte> { (byte)(n[0] * 40 + n[1]) };
            foreach (int x in n.Skip(2)) { var t = new List<byte> { (byte)(x & 127) }; for (int y = x >> 7; y > 0; y >>= 7) t.Insert(0, (byte)(y & 127 | 128)); o.AddRange(t); }
            return Tlv(0x30, Tlv(2, new byte[] { 0 }), Tlv(4, Encoding.ASCII.GetBytes("public")), Tlv(0xA0, Tlv(2, new byte[] { 1 }), Tlv(2, new byte[] { 0 }), Tlv(2, new byte[] { 0 }), Tlv(0x30, Tlv(0x30, Tlv(6, o.ToArray()), Tlv(5)))));
        }
        public static string Get(string ip, string oid)
        {
            try { using (var u = new UdpClient()) { u.Client.ReceiveTimeout = 1200; u.Connect(ip, 161); var q = Question(oid); u.Send(q, q.Length); IPEndPoint from = null; return Answer(u.Receive(ref from)); } } catch { return null; }
        }
        public static string Answer(byte[] b)   // the last value in the reply, when it's text
        {
            int i = 0; Func<int> len = () => { int l = b[i++]; if (l < 128) return l; int n = l & 127, r = 0; while (n-- > 0) r = r << 8 | b[i++]; return r; };
            try
            {
                Action<int> into = tag => { if (b[i++] != tag) throw new FormatException(); len(); }; Action skip = () => { i++; int l = len(); i += l; };
                into(0x30); skip(); skip(); into(0xA2); skip(); if (b[i] == 2 && b[i + 2] != 0) return null; skip(); skip(); into(0x30); into(0x30); skip(); if (b[i++] != 4) return null; int m = len(); string s = Encoding.ASCII.GetString(b, i, m).Trim('\0', ' '); return s == "" ? null : s;
            }
            catch { return null; }
        }
    }
}
