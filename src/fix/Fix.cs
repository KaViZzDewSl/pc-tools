// Fix - finds devices and printers that don't work, gets the right driver from Microsoft and installs it.
//   (nothing)      the window (administrator)
//   --auto         no window: gives a newly plugged-in device or printer its driver (scheduled task, as SYSTEM)
//   --task         makes that scheduled task
// Made by Yuwan Kavindu.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using PTFix;
using Microsoft.Web.WebView2.Core;

[assembly: System.Reflection.AssemblyTitle("Fix")]
[assembly: System.Reflection.AssemblyProduct("PC Tools")]
[assembly: System.Reflection.AssemblyCompany("Yuwan Kavindu")]
[assembly: System.Reflection.AssemblyCopyright("Made by Yuwan Kavindu")]
[assembly: System.Reflection.AssemblyVersion("1.0.0.0")]

namespace PCTools
{
    static class FixProgram
    {
        public static readonly string Base = AppDomain.CurrentDomain.BaseDirectory.TrimEnd('\\');
        // in the kit: Kit\drivers. On a PC: next to the program, and only an administrator can write there
        public static string Drivers { get { return Path.Combine(Base, "drivers"); } }

        [STAThread]
        static int Main(string[] args)
        {
            if (args.Contains("--auto")) return Auto();
            if (args.Contains("--task")) return Task();
            Application.EnableVisualStyles(); Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
            Application.ThreadException += (s, e) => { try { File.AppendAllText(Path.Combine(Path.GetTempPath(), "pt-fix-error.log"), DateTime.Now.ToString("s") + " " + e.Exception + Environment.NewLine); } catch { } };
            if (!HostForm.CheckRuntime("Fix")) return 1;
            Application.Run(new FixForm()); return 0;
        }

        static int Auto()
        {
            bool mine; using (var m = new Mutex(true, "Global\\PTFixAuto", out mine))
            {
                if (!mine) return 0; string log = Path.Combine(Base, "auto.log");
                Action<string> write = s => { try { if (File.Exists(log) && new FileInfo(log).Length > 1 << 20) File.Delete(log); File.AppendAllText(log, DateTime.Now.ToString("s") + " " + s + Environment.NewLine); } catch { } };
                try { new Engine { KitDrivers = Drivers, Log = write }.Auto(); return 0; } catch (Exception ex) { write(ex.ToString()); return 1; }
            }
        }
        // runs when Windows finishes setting up something that was plugged in, so nothing has to stay open in the background
        static int Task()
        {
            string exe = System.Security.SecurityElement.Escape(Application.ExecutablePath), file = Path.Combine(Base, "task.xml");
            string q = System.Security.SecurityElement.Escape("<QueryList><Query Id=\"0\" Path=\"Microsoft-Windows-DeviceSetupManager/Admin\"><Select Path=\"Microsoft-Windows-DeviceSetupManager/Admin\">*[System[EventID=112]]</Select></Query></QueryList>");
            File.WriteAllText(file, "<?xml version=\"1.0\" encoding=\"UTF-16\"?><Task version=\"1.2\" xmlns=\"http://schemas.microsoft.com/windows/2004/02/mit/task\"><Triggers><EventTrigger><Delay>PT20S</Delay><Subscription>" + q + "</Subscription></EventTrigger></Triggers>"
                + "<Principals><Principal id=\"A\"><UserId>S-1-5-18</UserId><RunLevel>HighestAvailable</RunLevel></Principal></Principals><Settings><MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy><DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries><StopIfGoingOnBatteries>false</StopIfGoingOnBatteries><ExecutionTimeLimit>PT1H</ExecutionTimeLimit><Priority>8</Priority></Settings>"
                + "<Actions Context=\"A\"><Exec><Command>" + exe + "</Command><Arguments>--auto</Arguments></Exec></Actions></Task>", Encoding.Unicode);
            string o; int c = Run.Exe("schtasks.exe", "/create /f /tn \"Fix\\New devices\" /xml \"" + file + "\"", 60, out o); try { File.Delete(file); } catch { } return c;
        }
    }

    class FixForm : HostForm
    {
        readonly Engine engine; readonly object one = new object(); System.Windows.Forms.Timer plugged;
        string Doctor { get { var p = Path.Combine(Base, "agent", "doctor.ps1"); return File.Exists(p) ? p : Path.Combine(Base, "app", "agent", "doctor.ps1"); } }

        public FixForm() : base("fix", "Fix", "fix.ico", new Size(1080, 720))
        {
            engine = new Engine { KitDrivers = FixProgram.Drivers, Log = Log };
            plugged = new System.Windows.Forms.Timer { Interval = 4000 }; plugged.Tick += (s, e) => { plugged.Stop(); Send(new { type = "plugged" }); };   // Windows sends many messages for one device: wait until it's quiet
        }
        protected override void WndProc(ref Message m) { if (m.Msg == 0x219 && (int)m.WParam == 7 && plugged != null) { plugged.Stop(); plugged.Start(); } base.WndProc(ref m); }
        protected override void OnReady(CoreWebView2 w) { w.Settings.AreDefaultContextMenusEnabled = false; }

        // one job at a time, away from the window
        void Job(string req, Func<object> work)
        {
            new Thread(() =>
            {
                object data; lock (one)
                {
                    engine.Say = (t, p) => Send(new { type = "progress", forReq = req, text = t, part = p });
                    try { data = work(); } catch (Exception ex) { while (ex is AggregateException && ex.InnerException != null) ex = ex.InnerException; Log(ex.ToString()); data = new { error = ex.Message }; }
                }
                Send(new { type = "answer", req = req, data = data });
            }) { IsBackground = true }.Start();
        }

        protected override void OnCommand(string cmd, Dictionary<string, object> m)
        {
            string req = Str(m, "req"), id = Str(m, "id") ?? "";
            switch (cmd)
            {
                case "init": { var info = BrandInfo(); info["pc"] = Environment.MachineName; info["admin"] = Engine.Admin; info["kit"] = Directory.Exists(Path.Combine(Base, "app")); Send(info); break; }
                case "scan": Job(req, () => new { findings = engine.Scan(), devices = Devices.All().Count }); break;
                case "fix": Job(req, () => engine.Fix(id)); break;
                case "printers": Job(req, () => new { printers = engine.AddedPrinters() }); break;
                case "network": Job(req, () => { var l = engine.FindNetwork(); var q = engine.AddedPrinters(); return new { found = l.Select(p => new { p.Ip, p.Name, p.Driverless, added = engine.AlreadyAdded(p, q) }).ToArray() }; }); break;
                case "test": Job(req, () => engine.TestPage(id)); break;
                case "keep":
                {
                    string to = Path.Combine(FixProgram.Drivers, "printers");
                    if (!Directory.Exists(Path.Combine(Base, "app"))) using (var d = new FolderBrowserDialog { Description = "Where should the drivers go? Pick the drivers folder of the PC Tools kit." }) { if (d.ShowDialog(this) != DialogResult.OK) { Send(new { type = "answer", req = req, data = new { cancelled = true } }); break; } to = Path.Combine(d.SelectedPath, "printers"); }
                    Job(req, () => engine.Keep(to)); break;
                }
                case "doctor":
                {
                    string fix = new string((Str(m, "fix") ?? "").Where(c => char.IsLetterOrDigit(c) || c == '-').ToArray()), arg = Str(m, "arg");
                    string a = fix != "" ? "-Action fix -Id " + fix + (string.IsNullOrEmpty(arg) ? "" : " -ArgB64 " + Convert.ToBase64String(Encoding.UTF8.GetBytes(arg))) : "-Action scan -Areas memory,cpu,storage,startup,uptime,updates,network,sound,security,crashes,power,time";
                    Job(req, () => { string o; Run.Exe("powershell.exe", "-NoProfile -NonInteractive -ExecutionPolicy Bypass -File \"" + Doctor + "\" " + a, fix == "repair" ? 3600 : 420, out o); int i = o.IndexOf('{'); if (i < 0) throw new Exception("The check didn't finish. Restart the PC and try again."); return json.DeserializeObject(o.Substring(i).Trim()); }); break;
                }
                case "restart": Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "shutdown.exe"), "/r /t 30 /c \"Restarting in 30 seconds. Save your work.\"") { UseShellExecute = false, CreateNoWindow = true }); break;
                case "link": OpenExternal(Str(m, "url")); break;
                case "open":
                {
                    var tools = new Dictionary<string, string> { { "devices", "devmgmt.msc" }, { "taskmgr", "taskmgr.exe" }, { "network", "ms-settings:network" }, { "printers", "ms-settings:printers" }, { "updates", "ms-settings:windowsupdate" }, { "time", "ms-settings:dateandtime" }, { "security", "windowsdefender:" } };
                    string t; if (tools.TryGetValue(Str(m, "tool") ?? "", out t)) Process.Start(new ProcessStartInfo(t) { UseShellExecute = true }); break;
                }
            }
        }
    }
}
