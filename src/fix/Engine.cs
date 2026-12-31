// Fix: puts the findings together and does the fixes. After every fix it looks again, and only then says it worked.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;

namespace PTFix
{
    class Finding
    {
        public string id, kind, name, what, why, fix, label, state = "bad", link; public string[] facts = new string[0];   // state: bad, warn, info
    }
    class Outcome { public bool ok, restart; public string message, link; }

    class Engine
    {
        public Action<string, double> Say = (t, p) => { }; public Action<string> Log = s => { };
        public string KitDrivers;      // folder with drivers IT keeps, or null
        public static readonly bool Admin = new System.Security.Principal.WindowsPrincipal(System.Security.Principal.WindowsIdentity.GetCurrent()).IsInRole(System.Security.Principal.WindowsBuiltInRole.Administrator);
        // as administrator only in a folder that others can't write to, so nobody can swap a checked driver
        static string Work { get { return Admin ? Path.Combine(Environment.GetEnvironmentVariable("ProgramW6432") ?? Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Fix", "work") : Path.Combine(Path.GetTempPath(), "pt-fix"); } }
        List<NetPrinter> net = new List<NetPrinter>(); bool point;

        // ================================================================ find
        public List<Finding> Scan()
        {
            Say("Looking at every device", .2); var f = new List<Finding>(); var dev = Devices.All();
            foreach (var d in dev)
            {
                if (d.Code == 0 && !d.Generic || d.Code == 45 || d.Code == 24 || d.Code == 47) continue;
                var x = new Finding { id = "dev:" + d.Id, kind = Devices.Kind(d), name = d.Name, why = Devices.Why(d), what = d.Generic ? "Slow display driver" : d.Code == 28 ? "Driver missing" : "Not working", facts = new[] { Ids.Maker(d) ?? d.Maker, d.Version == null ? null : "Driver " + d.Version, d.Hardware.FirstOrDefault() }.Where(s => !string.IsNullOrEmpty(s) && !s.StartsWith("(")).ToArray() };
                if (d.Code == 22) { x.state = "info"; x.what = "Turned off"; x.fix = "enable"; x.label = "Turn it on"; }
                else if (d.Code == 14) { x.state = "warn"; x.what = "Restart needed"; x.fix = "restart"; x.label = "Restart"; }
                else if (d.Broken || d.Generic) { x.fix = "driver"; x.label = "Fix"; if (d.Generic) x.state = "warn"; }
                else { x.state = "warn"; x.what = "Has a problem"; x.fix = "driver"; x.label = "Fix"; }
                f.Add(x);
            }
            Say("Looking at the printers", .6); f.AddRange(PrinterFindings(dev)); return f;
        }
        List<Finding> PrinterFindings(List<Device> dev)
        {
            var f = new List<Finding>(); var queues = Printers.Queues(); var usb = dev.Where(d => d.UsbPort != null).ToList();
            if (!Printers.Spooler()) f.Add(new Finding { id = "spooler", kind = "Printer", name = "Printing", what = "Printing is turned off", why = "Windows' print service isn't running, so no printer works.", fix = "spooler", label = "Turn it on" });
            foreach (var d in usb.Where(d => d.Code == 0))
            {
                var here = queues.Where(q => string.Equals(q.Port, d.UsbPort, StringComparison.OrdinalIgnoreCase)).ToList();
                if (here.Count == 0)
                {
                    var moved = queues.FirstOrDefault(q => q.Kind == "usb" && !usb.Any(u => string.Equals(u.UsbPort, q.Port, StringComparison.OrdinalIgnoreCase)) && Fits(q, d));
                    f.Add(moved != null ? new Finding { id = "move:" + moved.Name + "|" + d.UsbPort, kind = "Printer", name = moved.Name, what = "Prints go to the wrong USB port", why = "The printer is on " + d.UsbPort + " now, but Windows still sends to " + moved.Port + ". This happens after using another USB socket.", fix = "move", label = "Fix" }
                        : new Finding { id = "usb:" + d.Id, kind = "Printer", name = d.Name, what = "Plugged in, but not added", why = "Windows sees the printer on " + d.UsbPort + " but there is nothing to print to.", fix = "usbprinter", label = "Add it" });
                }
                else foreach (var q in here.Where(q => !q.DriverMissing && !Fits(q, d) && Printers.SameModel(d.Name, d.Name)))
                    f.Add(new Finding { id = "usb:" + d.Id, kind = "Printer", name = q.Name, state = "warn", what = "Has another printer's driver", why = "The printer is a " + d.Name + ", but it prints with \"" + q.Driver + "\". That gives blank pages, strange letters or nothing.", fix = "usbprinter", label = "Fix" });
            }
            foreach (var q in queues)
            {
                if (q.DriverMissing) f.Add(new Finding { id = "queue:" + q.Name, kind = "Printer", name = q.Name, what = "Driver missing", why = "The printer is added, but its driver (" + (q.Driver == "" ? "none" : q.Driver) + ") isn't on this PC.", fix = "queue", label = "Fix" });
                else if (q.Kind == "tcp" && !string.IsNullOrEmpty(q.Host) && !Printers.Open(q.Host, q.HostPort, 1500) && !Printers.Open(q.Host, 631, 800)) f.Add(new Finding { id = "queue:" + q.Name, kind = "Printer", name = q.Name, state = "warn", what = "Can't be reached", why = "Nothing answers at " + q.Host + ". The printer is off, on another network, or the router gave it a new address.", fix = "queue", label = "Find it" });
                else if (q.Kind == "wsd" && !dev.Any(d => d.Id.EndsWith("\\" + q.Port, StringComparison.OrdinalIgnoreCase))) f.Add(new Finding { id = "queue:" + q.Name, kind = "Printer", name = q.Name, state = "warn", what = "Can't be reached", why = "Windows lost this Wi-Fi printer. It's off, on another network, or has a new address.", fix = "queue", label = "Find it" });
                else if (q.Offline && (q.Kind != "usb" || usb.Any(u => string.Equals(u.UsbPort, q.Port, StringComparison.OrdinalIgnoreCase)))) f.Add(new Finding { id = "online:" + q.Name, kind = "Printer", name = q.Name, state = "warn", what = "Set to work offline", why = "\"Use printer offline\" is on, so prints wait and never come out.", fix = "online", label = "Turn it off" });
            }
            return f;
        }
        static bool Fits(Queue q, Device d)
        {
            if (Regex.IsMatch(q.Driver, "Universal|Class Driver|Generic|UPD", RegexOptions.IgnoreCase)) return true;   // made for many models
            if (Printers.SameModel(q.Driver, d.Name) || Printers.SameModel(q.Driver, string.Join(" ", d.Hardware))) return true;
            string h = Printers.Drivers().Where(x => x.Name.Equals(q.Driver, StringComparison.OrdinalIgnoreCase)).Select(x => x.Hardware).FirstOrDefault(); return !string.IsNullOrEmpty(h) && d.AllIds.Contains(h, StringComparer.OrdinalIgnoreCase);
        }
        // how each added printer is doing right now
        public List<Queue> AddedPrinters()
        {
            var dev = Devices.All(); var l = Printers.Queues(); bool on = Printers.Spooler();
            System.Threading.Tasks.Parallel.ForEach(l, q => q.State = q.DriverMissing ? "Driver missing" : !on ? "Printing is turned off" : q.Kind == "usb" && !dev.Any(d => string.Equals(d.UsbPort, q.Port, StringComparison.OrdinalIgnoreCase)) ? "Not plugged in"
                : q.Kind == "wsd" && !dev.Any(d => d.Id.EndsWith("\\" + q.Port, StringComparison.OrdinalIgnoreCase)) || q.Kind == "tcp" && !string.IsNullOrEmpty(q.Host) && !Printers.Open(q.Host, q.HostPort, 1500) && !Printers.Open(q.Host, 631, 800) ? "Can't be reached" : q.Offline ? "Set to work offline" : "Ready");
            return l;
        }
        public List<NetPrinter> FindNetwork() { Say("Looking for printers on this network", 0); net = Printers.Discover((n, all) => Say("Asked " + n + " of " + all + " addresses", (double)n / all)); return net; }
        public bool AlreadyAdded(NetPrinter p, List<Queue> q) { return q.Any(x => x.Host == p.Ip) || q.Any(x => x.Kind == "wsd" && x.Hardware != null && p.Ids().Contains(x.Hardware, StringComparer.OrdinalIgnoreCase)); }

        // ================================================================ fix
        public Outcome Fix(string id)
        {
            if (!Admin) return No("Fixing needs an administrator."); int c = id.IndexOf(':'); string what = c < 0 ? id : id.Substring(0, c), arg = c < 0 ? "" : id.Substring(c + 1); Log("fix " + id); Outcome o;
            try
            {
                switch (what)
                {
                    case "dev": o = FixDevice(arg); break;
                    case "usb": o = FixUsbPrinter(arg); break;
                    case "queue": o = FixQueue(arg); break;
                    case "net": o = AddNetwork(arg); break;
                    case "move": { int b = arg.LastIndexOf('|'); string q = arg.Substring(0, b), port = arg.Substring(b + 1); Run.Ps("Set-Printer -Name $env:DGF1 -PortName $env:DGF2", 90, q, port); o = Printers.Queues().Any(x => x.Name == q && x.Port == port) ? Yes(q + " prints to the right socket again.") : No("Windows didn't change the port."); break; }
                    case "online": Run.Ps("$p=Get-CimInstance Win32_Printer -OperationTimeoutSec 60|?{$_.Name -eq $env:DGF1};if(-not $p){throw 'The printer is gone.'};$p.WorkOffline=$false;Set-CimInstance $p", 90, arg); o = Printers.Queues().Any(x => x.Name == arg && x.Offline) ? No("Windows didn't change it.") : Yes(arg + " is online again."); break;
                    case "spooler": { string x; Run.Exe("sc.exe", "config Spooler start= auto", 30, out x); Run.Exe("net.exe", "start Spooler", 60, out x); o = Printers.Spooler() ? Yes("Printing is on again.") : No("The print service didn't start."); break; }
                    default: o = No("Unknown fix."); break;
                }
            }
            catch (Exception ex) { while (ex is AggregateException && ex.InnerException != null) ex = ex.InnerException; Log(ex.ToString()); o = No(ex.Message); }
            Log((o.ok ? "done: " : "not fixed: ") + o.message); return o;
        }
        static Outcome Yes(string m, bool restart = false) { return new Outcome { ok = true, message = m, restart = restart }; }
        static Outcome No(string m, string link = null) { return new Outcome { message = m, link = link }; }
        static bool Works(Device d) { return d != null && d.Code == 0 && !d.Generic; }
        static string WebSearch(string what) { return "https://www.google.com/search?q=" + Uri.EscapeDataString(what + " driver Windows " + (Catalog.Build >= 22000 ? "11" : "10")); }

        [StructLayout(LayoutKind.Sequential, Pack = 1, CharSet = CharSet.Unicode)] struct RestorePoint { public int Event, Type; public long Seq; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string Text; }
        [StructLayout(LayoutKind.Sequential, Pack = 1)] struct RestoreStatus { public int Status; public long Seq; }
        [DllImport("srclient.dll", CharSet = CharSet.Unicode, EntryPoint = "SRSetRestorePointW")] static extern bool SetRestorePoint(ref RestorePoint p, out RestoreStatus s);
        void SafePoint()
        {
            if (point) return; point = true; Say("Making a restore point", 0);
            var t = new System.Threading.Thread(() => { try { RestoreStatus s; var p = new RestorePoint { Event = 100, Type = 10, Text = "Before drivers (Fix)" }; bool ok = SetRestorePoint(ref p, out s); if (ok) { p.Event = 101; p.Seq = s.Seq; SetRestorePoint(ref p, out s); } Log("restore point: " + ok); } catch (Exception ex) { Log("restore point: " + ex.Message); } }) { IsBackground = true };
            t.Start(); t.Join(90000);   // off on many PCs; never holds up the fix
        }

        // installs a driver package; true when Windows took it. 3010: a restart finishes it. 259: Windows already has it
        bool Install(string inf, bool onDevices, out bool restart, out string why)
        {
            int c = Run.Exe("pnputil.exe", "/add-driver \"" + inf + "\"" + (onDevices ? " /install" : ""), 900, out why); restart = c == 3010 || c == 1641; Log("pnputil " + inf + " -> " + c + " " + why.Trim()); return c == 0 || c == 3010 || c == 1641 || c == 259;
        }
        IEnumerable<Inf> Kept(IEnumerable<string> ids) { var l = ids.ToList(); return string.IsNullOrEmpty(KitDrivers) ? new Inf[0] : Inf.Folder(KitDrivers).Where(i => i.Main && i.Model(l) != null).ToArray(); }

        // gets a driver for these ids and hands each one to 'use' until it says yes. First what IT keeps, then Microsoft's catalogue
        string TryDrivers(IEnumerable<string> queries, List<string> ids, Func<Inf, bool> use)
        {
            foreach (var i in Kept(ids)) { Say("Using the driver in the company folder", .5); SafePoint(); if (use(i)) return "the company folder"; }
            foreach (var p in Catalog.Best(queries, ids, s => Say(s, 0)))
            {
                string dir = Path.Combine(Work, Guid.NewGuid().ToString("N"));
                try
                {
                    SafePoint(); Say("Downloading " + p.Title, 0); string files = Catalog.Download(p, dir, Say); var inf = Inf.Folder(files).Where(i => i.Main && i.Model(ids) != null).ToList(); if (inf.Count == 0) { Log("no matching inf in " + p.Title); continue; }
                    Say("Installing " + p.Title, 1); if (use(inf[0])) return "Microsoft's catalogue (" + p.Title + ")";
                }
                finally { try { Directory.Delete(dir, true); } catch { } }
            }
            return null;
        }

        Outcome FixDevice(string id)
        {
            var d = Devices.Find(id); if (d == null) return No("The device isn't connected any more."); string o; if (Works(d)) return Yes(d.Name + " is working.");
            if (d.Code == 22) { Run.Exe("pnputil.exe", "/enable-device \"" + id + "\"", 90, out o); return Works(Devices.Find(id)) ? Yes(d.Name + " is on.") : No("Windows didn't turn it on."); }
            if (d.Code == 14) return new Outcome { message = "Restart the PC to finish.", restart = true };
            if (d.Code != 28 && !d.Generic) { Say("Restarting the device", 0); Run.Exe("pnputil.exe", "/restart-device \"" + id + "\"", 90, out o); System.Threading.Thread.Sleep(3000); if (Works(Devices.Find(id))) return Yes(d.Name + " works after a restart of the device."); }
            else { Say("Asking Windows to look again", 0); Run.Exe("pnputil.exe", "/scan-devices", 120, out o); System.Threading.Thread.Sleep(2000); if (Works(Devices.Find(id))) return Yes(d.Name + " has its driver now."); }
            bool restart = false; string from = TryDrivers(Ids.Queries(d), d.AllIds.ToList(), i => { bool r; string w; bool ok = Install(i.Path, true, out r, out w); restart |= r; if (!ok) return false; for (int n = 0; n < 8; n++) { var now = Devices.Find(id); if (now == null || Works(now) || now.Code == 14) return true; System.Threading.Thread.Sleep(1500); } return r; });
            var end = Devices.Find(id); if (Works(end)) return Yes(end.Name + " is working. The driver came from " + from + ".", restart); if (from != null) return new Outcome { ok = true, restart = true, message = "The driver is installed. Restart the PC to finish." };
            if (d.Code == 43 || d.Code == 10) return No("No driver change helped. Try another USB socket or cable; if it's built in, the part itself may be broken.", WebSearch(d.Name));
            return No("No safe driver was found for this exact device. Get it from the maker, then scan again.", WebSearch((Ids.Maker(d) ?? "") + " " + d.Name));
        }

        // puts a printer driver on the PC and gives its Windows name
        string PrinterDriver(string name, List<string> ids, out string from)
        {
            from = "this PC"; var have = Printers.Drivers(); var hit = have.FirstOrDefault(d => d.Hardware != "" && ids.Contains(d.Hardware, StringComparer.OrdinalIgnoreCase)) ?? have.FirstOrDefault(d => Printers.SameModel(name, d.Name)); if (hit != null) return hit.Name;
            string got = null; Func<Inf, bool> use = i => { bool r; string w; string model = i.Model(ids); if (!Install(i.Path, false, out r, out w)) return false; Say("Adding the driver " + model, 1); Run.Ps("Add-PrinterDriver -Name $env:DGF1", 240, model); got = model; return true; };
            var q = ids.Where(x => x.IndexOf("1284_CID", StringComparison.OrdinalIgnoreCase) < 0).Take(3).Concat(ids.Where(x => x.IndexOf("1284_CID", StringComparison.OrdinalIgnoreCase) >= 0).Take(1)).ToList(); from = TryDrivers(q, ids, use); return got;
        }
        string ClassDriver(string commands)   // Windows' own drivers for printers that speak a standard language
        {
            string n = Regex.IsMatch(commands, @"PCL ?XL|PCL ?6") ? "Microsoft PCL6 Class Driver" : Regex.IsMatch(commands, "POSTSCRIPT|(^|,) ?PS") ? "Microsoft PS Class Driver" : null; if (n == null) return null;
            try { Run.Ps("Add-PrinterDriver -Name $env:DGF1", 180, n); return n; } catch (Exception ex) { Log(n + ": " + ex.Message); return null; }
        }
        Outcome FixUsbPrinter(string id)
        {
            var d = Devices.Find(id); if (d == null) return No("The printer isn't connected any more."); if (d.Code != 0) { var o = FixDevice(id); if (!o.ok) return o; d = Devices.Find(id) ?? d; }
            string port = d.UsbPort; var old = Printers.Queues().FirstOrDefault(q => string.Equals(q.Port, port, StringComparison.OrdinalIgnoreCase)); if (old != null && Fits(old, d) && !old.DriverMissing) return Yes(old.Name + " is ready.");
            string from, drv = PrinterDriver(d.Name, d.AllIds.ToList(), out from); if (drv == null) return No("No safe driver was found for " + d.Name + ". Install the maker's driver once, then use \"Keep this PC's printer drivers\" so the other PCs get it by themselves.", WebSearch(d.Name));
            Say("Adding the printer", 1); if (old != null) Run.Ps("Set-Printer -Name $env:DGF1 -DriverName $env:DGF2", 120, old.Name, drv); else Run.Ps("Add-Printer -Name $env:DGF1 -DriverName $env:DGF2 -PortName $env:DGF3", 120, Free(d.Name), drv, port);
            return Printers.Queues().Any(q => string.Equals(q.Port, port, StringComparison.OrdinalIgnoreCase) && q.Driver == drv) ? Yes(d.Name + " is ready. Print a test page.") : No("Windows didn't add the printer.");
        }
        static string Free(string name) { name = Regex.Replace(name, @"[\\,!]", " ").Trim(); var used = Printers.Queues().Select(q => q.Name).ToList(); string n = name; for (int i = 2; used.Contains(n, StringComparer.OrdinalIgnoreCase); i++) n = name + " (" + i + ")"; return n; }

        string TcpPort(NetPrinter p) { string port = "IP_" + p.Ip; Run.Ps("if(-not(Get-PrinterPort -Name $env:DGF1 -ErrorAction SilentlyContinue)){" + (p.Raw ? "Add-PrinterPort -Name $env:DGF1 -PrinterHostAddress $env:DGF2 -PortNumber 9100" : "Add-PrinterPort -Name $env:DGF1 -LprHostAddress $env:DGF2 -LprQueueName lp -LprByteCounting") + "}", 120, port, p.Ip); return port; }
        Outcome AddNetwork(string ip)
        {
            System.Net.IPAddress a; if (!System.Net.IPAddress.TryParse(ip, out a) || a.AddressFamily != System.Net.Sockets.AddressFamily.InterNetwork) return No("That isn't a printer's address. It looks like 192.168.1.50.");
            ip = a.ToString(); Say("Asking the printer what it is", 0); var p = net.FirstOrDefault(n => n.Ip == ip); if (p == null) { bool raw = Printers.Open(ip, 9100, 2500), ipp = Printers.Open(ip, 631, 2500), lpr = Printers.Open(ip, 515, 2500); if (raw || ipp || lpr) p = Printers.Ask(ip, raw, ipp, lpr); } if (p == null) return No("No printer answers at " + ip + ". Check that it's on and on the same Wi-Fi.");
            var before = new HashSet<string>(Printers.Queues().Select(q => q.Name)); if (Printers.Queues().Any(q => q.Host == ip && !q.DriverMissing)) return Yes(p.Name + " is already added.");
            if (p.Driverless) try
                {
                    Say("Adding it with Windows' own driver", .5); Run.Ps("Add-Printer -IppURL $env:DGF1", 180, p.IppUrl); var q = Printers.Queues().FirstOrDefault(x => !before.Contains(x.Name) && !x.DriverMissing); if (q != null) return Yes(q.Name + " is ready. It needed no download. Print a test page.");
                }
                catch (Exception ex) { Log("ipp: " + ex.Message); }
            if (!p.Raw && !p.Lpr) return No("The printer only takes its own app's connection. Get the maker's driver.", WebSearch(p.Name));
            string from, drv = PrinterDriver(p.Name, p.Ids(), out from) ?? ClassDriver(p.Commands); if (drv == null) return No("No safe driver was found for " + p.Name + ". Install the maker's driver once, then use \"Keep this PC's printer drivers\" so the other PCs get it by themselves.", WebSearch(p.Name));
            Say("Adding the printer", 1); string port = TcpPort(p), name = Free(p.Name); Run.Ps("Add-Printer -Name $env:DGF1 -DriverName $env:DGF2 -PortName $env:DGF3", 120, name, drv, port);
            return Printers.Queues().Any(q => q.Name == name && !q.DriverMissing) ? Yes(name + " is ready. Print a test page.") : No("Windows didn't add the printer.");
        }
        // an added printer that lost its driver or its address
        Outcome FixQueue(string name)
        {
            var q = Printers.Queues().FirstOrDefault(x => x.Name == name); if (q == null) return No("The printer isn't on this PC any more.");
            if (q.DriverMissing)
            {
                var dev = Devices.All().FirstOrDefault(d => string.Equals(d.UsbPort, q.Port, StringComparison.OrdinalIgnoreCase)); var ids = dev != null ? dev.AllIds.ToList() : new List<string>(); if (q.Hardware != null) ids.Add(q.Hardware); string label = q.Driver != "" ? q.Driver : name;
                if (q.Kind == "tcp" && !string.IsNullOrEmpty(q.Host)) { var p = Printers.Ask(q.Host, Printers.Open(q.Host, 9100, 2000), Printers.Open(q.Host, 631, 2000), false); if (p != null && p.Model != null) { ids.AddRange(p.Ids()); label = p.Name; } }
                if (ids.Count == 0) return No("Turn the printer on and connect it first, so its model can be read.");
                string from, drv = PrinterDriver(label, ids, out from); if (drv == null) return No("No safe driver was found for " + label + ".", WebSearch(label)); Run.Ps("Set-Printer -Name $env:DGF1 -DriverName $env:DGF2", 120, name, drv); return Printers.Queues().Any(x => x.Name == name && !x.DriverMissing) ? Yes(name + " has its driver again. Print a test page.") : No("Windows didn't change the driver.");
            }
            var same = FindNetwork().Where(p => q.Hardware != null && p.Ids().Contains(q.Hardware, StringComparer.OrdinalIgnoreCase) || Printers.SameModel(q.Driver, p.Name)).ToList();
            if (same.Count == 0) return No("It isn't on this network. Turn the printer on, check it's on the same Wi-Fi as this PC, then try again."); if (same.Count > 1) return No("There are " + same.Count + " printers of this model here. Pick the right one under Printers.");
            if (!same[0].Raw && !same[0].Lpr) return No("It's at " + same[0].Ip + ". Add it again under Printers."); string port = TcpPort(same[0]); Run.Ps("Set-Printer -Name $env:DGF1 -PortName $env:DGF2", 120, name, port);
            return Printers.Queues().Any(x => x.Name == name && x.Port == port) ? Yes("Found it at " + same[0].Ip + ". " + name + " prints again.") : No("Windows didn't change the address.");
        }
        public Outcome TestPage(string name)
        {
            if (!Printers.Queues().Any(q => q.Name == name)) return No("The printer isn't on this PC any more.");
            try { Run.Ps("$p=Get-CimInstance Win32_Printer -OperationTimeoutSec 60|?{$_.Name -eq $env:DGF1};$r=Invoke-CimMethod $p -MethodName PrintTestPage;if($r.ReturnValue -ne 0){throw 'Windows could not send the page.'}", 90, name); return Yes("Sent a test page to " + name + "."); } catch (Exception ex) { return No(ex.Message); }
        }
        // copies this PC's own printer drivers to a folder, so other PCs get them without the internet
        public Outcome Keep(string to)
        {
            int n = 0; var names = new List<string>();
            foreach (var g in Printers.Drivers().Where(d => d.Folder != null && Directory.Exists(d.Folder) && !Regex.IsMatch(d.Name, "^Microsoft|PDF|OneNote|AnyDesk|Universal Print Class|XPS Document", RegexOptions.IgnoreCase)).GroupBy(d => d.Folder, StringComparer.OrdinalIgnoreCase))
            {
                string leaf = Path.GetFileName(g.Key); if (Regex.IsMatch(leaf, "^(prn|ntprint)", RegexOptions.IgnoreCase)) continue;   // comes with Windows
                string dir = Path.Combine(to, leaf); Say("Copying " + g.First().Name, (double)n / 10); foreach (string f in Directory.GetFiles(g.Key, "*", SearchOption.AllDirectories)) { string x = Path.Combine(dir, f.Substring(g.Key.Length + 1)); Directory.CreateDirectory(Path.GetDirectoryName(x)); File.Copy(f, x, true); }
                n++; names.AddRange(g.Select(d => d.Name));
            }
            return n == 0 ? No("This PC has no printer drivers of its own to keep.") : Yes("Kept " + string.Join(", ", names) + ".");
        }

        // when something is plugged in, without a window (scheduled, as SYSTEM): only what is missing, nothing that already works
        public int Auto()
        {
            int fixedN = 0; foreach (var f in Scan().Where(f => f.state == "bad" && (f.fix == "driver" && f.what == "Driver missing" || f.fix == "usbprinter" || f.fix == "spooler")).ToList()) if (Fix(f.id).ok) fixedN++; return fixedN;
        }
    }
}
