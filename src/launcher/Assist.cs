// Assist - company AI hub + one-click PC tools. Runs as the signed-in user.
// ChatGPT / Claude / Gemini open in their own panes (users sign in with their own free accounts);
// the tools (and the PC problem finder, app\agent\doctor.ps1) run Kit\app\assist\tools.ps1 locally.
// Made by Yuwan Kavindu.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using PCToolsLink;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

[assembly: System.Reflection.AssemblyTitle("Assist")]
[assembly: System.Reflection.AssemblyProduct("PC Tools")]
[assembly: System.Reflection.AssemblyCompany("Yuwan Kavindu")]
[assembly: System.Reflection.AssemblyCopyright("Made by Yuwan Kavindu")]
[assembly: System.Reflection.AssemblyVersion("2.1.0.0")]

namespace PCTools
{
    static class AssistProgram
    {
        [STAThread]
        static void Main()
        {
            bool created; var mutex = new Mutex(true, "Local\\PTAssist", out created);
            if (!created) return;   // already open
            Application.EnableVisualStyles();
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
            Application.ThreadException += (s, e) => { try { File.AppendAllText(Path.Combine(Path.GetTempPath(), "pt-assist-error.log"), DateTime.Now.ToString("s") + " " + e.Exception + Environment.NewLine); } catch { } };
            try { CoreWebView2Environment.GetAvailableBrowserVersionString(); }
            catch { MessageBox.Show("Microsoft Edge WebView2 Runtime is missing on this PC.", "Assist"); return; }
            Application.Run(new AssistForm());
            GC.KeepAlive(mutex);
        }
    }

    class AssistForm : Form
    {
        static readonly string Base = AppDomain.CurrentDomain.BaseDirectory.TrimEnd('\\');
        readonly JavaScriptSerializer json = new JavaScriptSerializer();
        readonly WebView2 ui = new WebView2();
        readonly Dictionary<string, WebView2> sites = new Dictionary<string, WebView2>();
        CoreWebView2Environment env; readonly AiServer ai = new AiServer();
        static readonly Dictionary<string, string> Home = new Dictionary<string, string> {
            { "chatgpt", "https://chatgpt.com/" }, { "claude", "https://claude.ai/new" }, { "gemini", "https://gemini.google.com/app" } };

        // installed on a PC: C:\ProgramData\PC Tools\{assist, brand, config}; in the kit: Kit\app\assist + Kit\brand\default
        string UiDir { get { var p = Path.Combine(Base, "assist"); return Directory.Exists(p) ? p : Path.Combine(Base, "app", "assist"); } }
        string BrandDir { get { var p = Path.Combine(Base, "brand"); return File.Exists(Path.Combine(p, "logo-dark.png")) ? p : Path.Combine(Base, "brand", "default"); } }

        public AssistForm()
        {
            Text = "Assist"; StartPosition = FormStartPosition.CenterScreen;
            double k = DeviceDpi / 96.0;
            ClientSize = new Size((int)(1240 * k), (int)(800 * k)); MinimumSize = new Size((int)(900 * k), (int)(600 * k));
            var ico = Path.Combine(BrandDir, "assist.ico");   // company logo + AI sparkle
            try { if (File.Exists(ico)) Icon = new Icon(ico); } catch { }
            ui.Dock = DockStyle.Fill; ui.AllowExternalDrop = false; Controls.Add(ui);
            Load += async (s, e) =>
            {
                try
                {
                    string data = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Assist", "WebView2");
                    env = await CoreWebView2Environment.CreateAsync(null, data);   // one profile: AI sign-ins are remembered
                    await ui.EnsureCoreWebView2Async(env);
                    var w = ui.CoreWebView2;
                    // after an update, show the new pages, not the ones WebView2 cached (sign-ins are kept: only the cache goes)
                    await Perf.FreshCache(w, UiDir, Path.GetDirectoryName(data));
                    w.SetVirtualHostNameToFolderMapping("assist.local", UiDir, CoreWebView2HostResourceAccessKind.Allow);
                    w.SetVirtualHostNameToFolderMapping("brand.local", BrandDir, CoreWebView2HostResourceAccessKind.Allow);
                    w.Settings.AreDefaultContextMenusEnabled = false;
                    // the side panel only ever shows its own page (the AI sites live in their own panes)
                    w.NavigationStarting += (o, a) => { if (!IsUiOrigin(a.Uri)) { a.Cancel = true; Log("blocked navigation: " + a.Uri); } };
                    w.NewWindowRequested += (o, a) => { a.Handled = true; OpenWeb(a.Uri); };
                    w.WebMessageReceived += OnMessage;
                    w.Navigate(UiOrigin + "index.html");
                }
                catch (Exception ex)
                {
                    Log("start: " + ex);
                    MessageBox.Show(this, "Assist couldn't start: " + ex.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
            };
            Resize += (s, e) => LayoutSites(); ai.Log = Log; FormClosed += (s, e) => ai.Dispose();
        }

        const string UiOrigin = "https://assist.local/";
        static bool IsUiOrigin(string uri) { return uri != null && uri.StartsWith(UiOrigin, StringComparison.OrdinalIgnoreCase); }
        static bool IsWeb(string uri) { Uri u; return uri != null && Uri.TryCreate(uri, UriKind.Absolute, out u) && (u.Scheme == Uri.UriSchemeHttp || u.Scheme == Uri.UriSchemeHttps); }
        static void OpenWeb(string uri) { if (IsWeb(uri)) try { Process.Start(new ProcessStartInfo(uri) { UseShellExecute = true }); } catch { } }

        int SideWidth { get { return (int)Math.Round(260 * DeviceDpi / 96.0); } }
        void LayoutSites() { foreach (var w in sites.Values) w.SetBounds(SideWidth, 0, Math.Max(0, ClientSize.Width - SideWidth), ClientSize.Height); }
        void Send(object o)
        {
            string s = json.Serialize(o);
            Action post = () => { try { if (!IsDisposed && ui.CoreWebView2 != null) ui.CoreWebView2.PostWebMessageAsJson(s); } catch (Exception ex) { Log("send: " + ex.Message); } };
            if (!InvokeRequired) { post(); return; }
            if (IsHandleCreated && !IsDisposed) try { BeginInvoke(post); } catch (InvalidOperationException) { }
        }

        readonly Dictionary<string, System.Threading.Tasks.Task> ready = new Dictionary<string, System.Threading.Tasks.Task>();

        // an AI pane left alone for five minutes is stopped (not sooner: it may still be writing an answer)
        async void SleepLater(WebView2 w) { await System.Threading.Tasks.Task.Delay(300000); if (!IsDisposed && !w.IsDisposed && !w.Visible) Perf.Sleep(w.CoreWebView2); }

        async void ShowSite(string site, string url)
        {
            try
            {
                foreach (var kv in sites) { bool on = kv.Key == site; kv.Value.Visible = on; Perf.Quiet(kv.Value.CoreWebView2, !on); if (!on) SleepLater(kv.Value); }
                if (site == null || !Home.ContainsKey(site) || env == null) return;
                WebView2 w;
                if (!sites.TryGetValue(site, out w))
                {
                    w = new WebView2(); sites[site] = w; Controls.Add(w); w.BringToFront(); LayoutSites();
                    ready[site] = w.EnsureCoreWebView2Async(env);
                    await ready[site];
                    w.CoreWebView2.NewWindowRequested += (s, e) => { e.Handled = true; OpenWeb(e.Uri); };   // pop-ups/links -> default browser (http/https only)
                    w.CoreWebView2.Navigate(url != null && IsWeb(url) ? url : Home[site]);
                }
                else
                {
                    await ready[site];   // a second request can arrive while the pane is still starting
                    if (url != null && IsWeb(url)) w.CoreWebView2.Navigate(url);
                }
                w.Visible = true; w.BringToFront(); w.Focus();
            }
            catch (Exception ex) { Log("ShowSite " + site + ": " + ex.Message); }
        }

        static void Log(string s)
        {
            try
            {
                string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Assist");
                Directory.CreateDirectory(dir); File.AppendAllText(Path.Combine(dir, "assist.log"), DateTime.Now.ToString("s") + " " + s + Environment.NewLine);
            }
            catch { }
        }
        static readonly HashSet<string> Actions = new HashSet<string> { "health", "cleanScan", "clean", "sortScan", "sort", "sortUndo", "closeApp", "updates", "remindAdd", "remindList", "remindDelete", "drivers", "doctor", "doctorFix", "askIT" };
        static readonly HashSet<string> SettingsLinks = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "ms-settings:windowsupdate", "ms-actioncenter:", "ms-settings:network", "ms-settings:printers", "ms-settings:bluetooth", "ms-settings:display", "ms-settings:sound",
            "ms-settings:dateandtime", "ms-settings:startupapps", "ms-settings:storagesense", "ms-settings:privacy-microphone", "ms-settings:privacy-webcam", "windowsdefender:" };
        readonly HashSet<string> toolPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);   // folders/files a tool reported (Downloads, driver report)

        void OnMessage(object sender, CoreWebView2WebMessageReceivedEventArgs e)
        {
            try
            {
                if (!IsUiOrigin(e.Source)) return;   // only the side panel's own page
                var m = json.DeserializeObject(e.WebMessageAsJson) as Dictionary<string, object>;
                if (m == null || !m.ContainsKey("cmd")) return;
                switch (m["cmd"] as string)
                {
                    case "init": Send(Init()); break;
                    case "ai": ai.FromPage(m, Send); break;
                    case "aiStop": ai.Cancel(); break;
                    case "show": ShowSite(m.ContainsKey("site") ? m["site"] as string : null, m.ContainsKey("url") ? m["url"] as string : null); break;
                    case "open":
                    {
                        string t = m.ContainsKey("target") ? m["target"] as string : null;
                        bool ok = IsWeb(t) || (t != null && SettingsLinks.Contains(t));
                        lock (toolPaths) ok = ok || (t != null && toolPaths.Contains(t));
                        if (!ok) { Log("open refused: " + t); break; }
                        try { Process.Start(new ProcessStartInfo(t) { UseShellExecute = true }); } catch { }
                        break;
                    }
                    case "tool":
                    {
                        string action = m.ContainsKey("action") ? m["action"] as string : null, id = m.ContainsKey("id") && m["id"] != null ? m["id"].ToString() : null;
                        if (action == null || !Actions.Contains(action)) { Send(new { type = "result", action = action, id = id, data = new { error = "Unknown action" } }); break; }
                        RunTool(action, id, json.Serialize(m.ContainsKey("arg") ? m["arg"] : new object()));
                        break;
                    }
                }
            }
            catch (Exception ex) { Log("message: " + ex); }
        }

        object Init()
        {
            string company = "PC Tools", companyId = "default", user = Environment.UserName, primary = null; object colors = null;
            try
            {
                var id = json.DeserializeObject(File.ReadAllText(Path.Combine(Base, "config", "identity.json"), Encoding.UTF8)) as Dictionary<string, object>;
                if (id != null)
                {
                    if (id.ContainsKey("companyName")) company = id["companyName"].ToString();
                    if (id.ContainsKey("company")) companyId = id["company"].ToString();
                    if (id.ContainsKey("fullName") && id.ContainsKey("user") && string.Equals(id["user"].ToString(), Environment.UserName, StringComparison.OrdinalIgnoreCase)) user = id["fullName"].ToString();
                    if (id.ContainsKey("startColors")) colors = id["startColors"];
                    var c = id.ContainsKey("colors") ? id["colors"] as Dictionary<string, object> : null;
                    if (c != null && c.ContainsKey("primary")) primary = c["primary"].ToString();
                }
            }
            catch { }
            string name = AssistName(companyId, company);
            if (IsHandleCreated && !IsDisposed) BeginInvoke((Action)(() => Text = name));
            bool avatar = File.Exists(Path.Combine(BrandDir, "assist.png"));
            return new { type = "init", company = company, name = name, user = user, ai = AiFiles.Find() != null && AiFiles.TotalGb() >= 7, colors = colors, primary = primary, logo = "https://brand.local/logo-dark.png",
                         logoLight = File.Exists(Path.Combine(BrandDir, "logo.png")) ? "https://brand.local/logo.png" : "https://brand.local/logo-dark.png", logoOnDark = false,
                         avatar = avatar ? "https://brand.local/assist.png" : "https://brand.local/logo-dark.png" };
        }

        public static string AssistName(string id, string company)
        {
            if (id == "default") return "Assist";
            return company + " Assist";
        }

        void RunTool(string action, string id, string arg)
        {
            new Thread(() =>
            {
                string output = "";
                try
                {
                    // the argument travels as base64 so quotes, spaces or $ in a reminder can't break the command line
                    string b64 = Convert.ToBase64String(Encoding.UTF8.GetBytes(arg ?? "{}"));
                    var psi = new ProcessStartInfo("powershell.exe", "-NoProfile -ExecutionPolicy Bypass -File \"" + Path.Combine(UiDir, "tools.ps1") + "\" -Action " + action + " -ArgB64 " + b64)
                    { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, StandardOutputEncoding = Encoding.UTF8 };
                    using (var p = Process.Start(psi)) { output = p.StandardOutput.ReadToEnd(); p.WaitForExit(); }
                    var data = json.DeserializeObject(output.Trim());
                    var d = data as Dictionary<string, object>;
                    if (d != null) lock (toolPaths) foreach (var key in new[] { "path", "report" }) if (d.ContainsKey(key) && d[key] is string) toolPaths.Add((string)d[key]);
                    Send(new { type = "result", action = action, id = id, data = data });
                }
                catch (Exception ex) { Send(new { type = "result", action = action, id = id, data = new { error = ex.Message + " " + output } }); }
            }) { IsBackground = true }.Start();
        }
    }
}
