// Shared window for the company apps (PDF, Recorder): a WebView2 page from Kit\app\<key>,
// the company's logo and colours from config\identity.json, and a JSON message channel to C#.
// Made by Yuwan Kavindu.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace PCTools
{
    class Brand
    {
        public string Company = "PC Tools", Id = "default", User = Environment.UserName, Primary;
        public object Colors;

        public static Brand Load(string baseDir)
        {
            var b = new Brand();
            try
            {
                var js = new JavaScriptSerializer();
                var id = js.DeserializeObject(File.ReadAllText(Path.Combine(baseDir, "config", "identity.json"), Encoding.UTF8)) as Dictionary<string, object>;
                if (id != null)
                {
                    if (id.ContainsKey("companyName")) b.Company = id["companyName"].ToString();
                    if (id.ContainsKey("company")) b.Id = id["company"].ToString();
                    if (id.ContainsKey("fullName") && id.ContainsKey("user") && string.Equals(id["user"].ToString(), Environment.UserName, StringComparison.OrdinalIgnoreCase)) b.User = id["fullName"].ToString();
                    if (id.ContainsKey("startColors")) b.Colors = id["startColors"];
                    var c = id.ContainsKey("colors") ? id["colors"] as Dictionary<string, object> : null;
                    if (c != null && c.ContainsKey("primary")) b.Primary = c["primary"].ToString();
                }
            }
            catch { }
            return b;
        }

        // the default brand adds no name in front
        public string AppName(string suffix)
        {
            if (Id == "default") return suffix;
            return Company + " " + suffix;
        }
        public string Short { get { return Id == "default" ? "PC Tools" : Company; } }
    }

    abstract class HostForm : Form
    {
        protected static readonly string Base = AppDomain.CurrentDomain.BaseDirectory.TrimEnd('\\');
        protected readonly JavaScriptSerializer json = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };
        protected WebView2 ui = new WebView2();
        bool webStarted;
        protected readonly Brand brand = Brand.Load(Base);
        protected readonly string Key, Suffix;
        protected string AppTitle;

        // installed: C:\ProgramData\PC Tools\<key> + brand ; in the kit: Kit\app\<key> + Kit\brand\default
        protected string UiDir { get { var p = Path.Combine(Base, Key); return Directory.Exists(p) ? p : Path.Combine(Base, "app", Key); } }
        protected string BrandDir { get { var p = Path.Combine(Base, "brand"); return File.Exists(Path.Combine(p, "logo-dark.png")) ? p : Path.Combine(Base, "brand", "default"); } }
        protected string DataDir { get { var t = Environment.GetEnvironmentVariable("PT_DATA"); var d = !string.IsNullOrEmpty(t) ? Path.Combine(t, Key) : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "PC Tools", Key); Directory.CreateDirectory(d); return d; } }

        protected HostForm(string key, string suffix, string icon, Size size)
        {
            Key = key; Suffix = suffix; AppTitle = brand.AppName(suffix);
            Text = AppTitle; StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size((int)(size.Width * DeviceDpi / 96.0), (int)(size.Height * DeviceDpi / 96.0)); MinimumSize = NormalMinimumSize;
            try { var ico = Path.Combine(BrandDir, icon); if (File.Exists(ico)) Icon = new Icon(ico); } catch { }
            ui.Dock = DockStyle.Fill; ui.AllowExternalDrop = AllowDrop_; Controls.Add(ui);
            Load += (s, e) => StartWebView();
            Resize += (s, e) => Perf.Quiet(webStarted ? ui.CoreWebView2 : null, WindowState == FormWindowState.Minimized);
        }

        protected const string Origin = "https://app.local/";
        protected static bool IsOwnOrigin(string uri) { return uri != null && uri.StartsWith(Origin, StringComparison.OrdinalIgnoreCase); }
        // files dropped on the page: off unless the app reads them itself (PDF opens dropped files in the page)
        protected virtual bool AllowDrop_ { get { return false; } }
        protected Size NormalMinimumSize { get { return new Size((int)(760 * DeviceDpi / 96.0), (int)(520 * DeviceDpi / 96.0)); } }

        protected static void OpenExternal(string uri)
        {
            Uri u;
            if (uri == null || !Uri.TryCreate(uri, UriKind.Absolute, out u) || (u.Scheme != Uri.UriSchemeHttp && u.Scheme != Uri.UriSchemeHttps)) return;
            try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(u.AbsoluteUri) { UseShellExecute = true }); } catch { }
        }

        // the page engine (WebView2) starts with the window; ReleaseWebView frees it again (about 100 MB) while the window is hidden
        protected async void StartWebView()
        {
            if (webStarted) return; webStarted = true;
                try
                {
                    var env = await CoreWebView2Environment.CreateAsync(null, Path.Combine(DataDir, "WebView2"));
                    await ui.EnsureCoreWebView2Async(env);
                    var w = ui.CoreWebView2;
                    // after an update, show the new pages, not the ones WebView2 cached from the old version
                    await Perf.FreshCache(w, UiDir, DataDir);
                    w.SetVirtualHostNameToFolderMapping("app.local", UiDir, CoreWebView2HostResourceAccessKind.Allow);
                    w.SetVirtualHostNameToFolderMapping("brand.local", BrandDir, CoreWebView2HostResourceAccessKind.Allow);
                    w.Settings.AreDevToolsEnabled = Environment.GetEnvironmentVariable("PT_DEVTOOLS") == "1";
                    w.Settings.IsStatusBarEnabled = false;
                    // the window only ever shows its own page: anything else (a dropped file or link, a stray link) is stopped
                    w.NavigationStarting += (o, a) => { if (!IsOwnOrigin(a.Uri)) { a.Cancel = true; Log("blocked navigation: " + a.Uri); } };
                    w.NewWindowRequested += (o, a) => { a.Handled = true; OpenExternal(a.Uri); };   // links meant for a new window -> default browser (http/https only)
                    w.WebMessageReceived += (o, a) =>
                    {
                        if (!IsOwnOrigin(a.Source)) return;   // messages only from the app's own page
                        Dictionary<string, object> m = null; string cmd = null;
                        try
                        {
                            m = json.DeserializeObject(a.WebMessageAsJson) as Dictionary<string, object>;
                            if (m == null || !m.ContainsKey("cmd")) return;
                            cmd = m["cmd"] as string; if (cmd == null) return;
                            if (cmd == "log") { Log("page: " + Str(m, "msg")); return; }
                            OnCommand(cmd, m);
                        }
                        catch (Exception ex) { Log((cmd ?? "message") + ": " + ex); try { Send(new { type = "error", cmd = cmd, req = m != null ? Str(m, "req") : null, message = ex.Message, error = ex.Message }); } catch { } }
                    };
                    OnReady(w);
                    w.Navigate("https://app.local/index.html");
                }
                catch (Exception ex) { Log("start: " + ex); MessageBox.Show("Could not start: " + ex.Message, AppTitle); }
        }
        protected void ReleaseWebView()
        {
            if (!webStarted) return;
            var old = ui; var bg = old.DefaultBackgroundColor;
            ui = new WebView2 { Dock = DockStyle.Fill, DefaultBackgroundColor = bg, AllowExternalDrop = AllowDrop_ };
            Controls.Add(ui); Controls.Remove(old); old.Dispose();
            webStarted = false;
        }
        protected bool WebViewStarted { get { return webStarted; } }

        protected virtual void OnReady(CoreWebView2 w) { }
        protected abstract void OnCommand(string cmd, Dictionary<string, object> m);

        protected Dictionary<string, object> BrandInfo()
        {
            return new Dictionary<string, object> {
                { "type", "init" }, { "company", brand.Company }, { "companyId", brand.Id }, { "name", AppTitle }, { "short", brand.Short },
                { "user", brand.User }, { "colors", brand.Colors }, { "primary", brand.Primary },
                { "logo", "https://brand.local/logo-dark.png" }, { "icon", "https://brand.local/" + Key.Substring(0, 3) + ".png" } };
        }

        protected void Send(object o)
        {
            string s = json.Serialize(o);
            Action post = () => { try { if (!IsDisposed && ui.CoreWebView2 != null) ui.CoreWebView2.PostWebMessageAsJson(s); } catch (Exception ex) { Log("send: " + ex.Message); } };
            if (InvokeRequired) { if (IsHandleCreated && !IsDisposed) try { BeginInvoke(post); } catch (InvalidOperationException) { } }   // window already closing
            else post();
        }

        // runs on the UI thread from a worker thread; does nothing once the window is gone
        protected void OnUi(Action a)
        {
            if (!IsHandleCreated || IsDisposed) return;
            try { BeginInvoke(a); } catch (InvalidOperationException) { }
        }

        protected static string Str(Dictionary<string, object> m, string k) { return m.ContainsKey(k) && m[k] != null ? m[k].ToString() : null; }

        protected void Log(string s)
        {
            string line = DateTime.Now.ToString("s") + " " + s + Environment.NewLine;
            try { File.AppendAllText(Path.Combine(DataDir, Key + ".log"), line); } catch { }
            try { var kitLogs = Path.Combine(Base, "app", "logs"); if (Directory.Exists(kitLogs)) File.AppendAllText(Path.Combine(kitLogs, Key + ".log"), line); } catch { }
        }

        // borderless mini windows: drag from the page
        [DllImport("user32.dll")] static extern bool ReleaseCapture();
        [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr h, int msg, IntPtr w, IntPtr l);
        protected void DragWindow() { ReleaseCapture(); SendMessage(Handle, 0xA1, (IntPtr)2, IntPtr.Zero); }

        public static bool CheckRuntime(string name)
        {
            try { CoreWebView2Environment.GetAvailableBrowserVersionString(); return true; }
            catch { MessageBox.Show("Microsoft Edge WebView2 Runtime is missing on this PC.", name); return false; }
        }
    }
}
