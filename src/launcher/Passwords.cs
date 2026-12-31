// Passwords - the company's password app (like Passwords on iPhone).
// Unlocks with Windows Hello (PIN, fingerprint, face) or the Windows password. Runs in the tray from sign-in;
// in any browser or app, Ctrl+Alt+L on a login page shows the saved logins for that site and types the chosen one.
// Made by Yuwan Kavindu.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Text;
using System.Threading;
using System.Windows.Automation;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
using Windows.Security.Credentials.UI;

[assembly: System.Reflection.AssemblyTitle("Passwords")]
[assembly: System.Reflection.AssemblyProduct("PC Tools")]
[assembly: System.Reflection.AssemblyCompany("Yuwan Kavindu")]
[assembly: System.Reflection.AssemblyCopyright("Made by Yuwan Kavindu")]
[assembly: System.Reflection.AssemblyVersion("1.0.0.0")]

namespace PCTools
{
    static class PasswordsProgram
    {
        [STAThread]
        static void Main(string[] args)
        {
            if (args.Any(a => a == "--hello-check")) { Console.Out.Write(Hello.SelfCheck()); try { File.WriteAllText(Path.Combine(Path.GetTempPath(), "pt-hello-check.txt"), Hello.SelfCheck()); } catch { } return; }
            bool tray = args.Any(a => a.Equals("--tray", StringComparison.OrdinalIgnoreCase));
            bool created; var mutex = new Mutex(true, "Local\\PTPasswords", out created);
            if (!created) { try { EventWaitHandle.OpenExisting("Local\\PTPasswordsShow").Set(); } catch { } return; }   // already running: bring it up
            var show = new EventWaitHandle(false, EventResetMode.AutoReset, "Local\\PTPasswordsShow");
            Application.EnableVisualStyles();
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
            Application.ThreadException += (s, e) => { try { File.AppendAllText(Path.Combine(Path.GetTempPath(), "pt-passwords-error.log"), DateTime.Now.ToString("s") + " " + e.Exception + Environment.NewLine); } catch { } };
            if (!HostForm.CheckRuntime("Passwords")) return;
            var form = new PasswordsForm();
            new Thread(() => { while (true) { show.WaitOne(); try { form.BeginInvoke((Action)form.ShowMain); } catch { } } }) { IsBackground = true }.Start();
            if (!tray) form.ShowMain(); else form.StartHidden();
            Application.Run();
            GC.KeepAlive(mutex); GC.KeepAlive(show);
        }
    }

    // ---------------- Windows Hello and Windows password ----------------
    static class Hello
    {
        [ComImport, Guid("39E050C3-4E74-441A-8DC0-B81104DF949C"), InterfaceType(ComInterfaceType.InterfaceIsIInspectable)]
        interface IUserConsentVerifierInterop
        {
            [return: MarshalAs(UnmanagedType.IInspectable)]
            object RequestVerificationForWindowAsync(IntPtr appWindow, [MarshalAs(UnmanagedType.HString)] string message, [In] ref Guid riid);
        }
        [DllImport("combase.dll")] static extern int RoGetActivationFactory(IntPtr classId, [In] ref Guid iid, out IntPtr factory);
        [DllImport("combase.dll", CharSet = CharSet.Unicode)] static extern int WindowsCreateString(string s, int length, out IntPtr hstring);
        [DllImport("combase.dll")] static extern int WindowsDeleteString(IntPtr hstring);

        static T Wait<T>(Windows.Foundation.IAsyncOperation<T> op)
        {
            while (op.Status == Windows.Foundation.AsyncStatus.Started) Thread.Sleep(15);
            if (op.Status != Windows.Foundation.AsyncStatus.Completed) throw new Exception("Windows Hello: " + (op.ErrorCode != null ? op.ErrorCode.Message : op.Status.ToString()));
            return op.GetResults();
        }

        // Windows Hello's interop interface (lets a desktop app show the prompt over its own window)
        static IUserConsentVerifierInterop Interop()
        {
            object factory = System.Runtime.InteropServices.WindowsRuntime.WindowsRuntimeMarshal.GetActivationFactory(typeof(UserConsentVerifier));
            return (IUserConsentVerifierInterop)factory;   // QueryInterface for the interop interface
        }
        // check the connection to Windows Hello without showing any prompt (Passwords.exe --hello-check)
        public static string SelfCheck() { try { var i = Interop(); return "interop ok (" + Availability() + ")"; } catch (Exception ex) { return "interop FAILED: " + ex.Message; } }

        // "Available", "DeviceNotPresent", "NotConfiguredForUser", "DisabledByPolicy", "DeviceBusy", "Error"
        public static string Availability()
        {
            try { return Wait(UserConsentVerifier.CheckAvailabilityAsync()).ToString(); } catch { return "Error"; }
        }

        // shows the Windows Hello prompt (PIN / fingerprint / face) over the given window; call from a background thread
        public static bool Verify(IntPtr owner, string message, Action<string> log)
        {
            var interop = Interop();
            Exception last = null;
            foreach (var iidOpt in new[] { typeof(Windows.Foundation.IAsyncOperation<UserConsentVerificationResult>).GUID, new Guid("fd596ffd-2318-558f-9dbe-d21df43764a5") })
            {
                try
                {
                    Guid opIid = iidOpt;
                    var op = (Windows.Foundation.IAsyncOperation<UserConsentVerificationResult>)interop.RequestVerificationForWindowAsync(owner, message, ref opIid);
                    var r = Wait(op);
                    if (log != null) log("hello: " + r);
                    return r == UserConsentVerificationResult.Verified;
                }
                catch (InvalidCastException ex) { last = ex; }
                catch (COMException ex) { last = ex; if (ex.HResult != unchecked((int)0x80004002)) throw; }   // E_NOINTERFACE: try the other IID
            }
            throw last ?? new Exception("Windows Hello is not available.");
        }

        // ----- Windows password (for PCs without a PIN or fingerprint) -----
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct CREDUI_INFO { public int cbSize; public IntPtr hwndParent; public string pszMessageText; public string pszCaptionText; public IntPtr hbmBanner; }
        [DllImport("credui.dll", CharSet = CharSet.Unicode)]
        static extern int CredUIPromptForWindowsCredentials(ref CREDUI_INFO info, int authError, ref uint authPackage, IntPtr inBuf, uint inSize, out IntPtr outBuf, out uint outSize, ref bool save, int flags);
        [DllImport("credui.dll", CharSet = CharSet.Unicode)]
        static extern bool CredUnPackAuthenticationBuffer(int flags, IntPtr buf, uint size, StringBuilder user, ref int userLen, StringBuilder domain, ref int domainLen, StringBuilder pass, ref int passLen);
        [DllImport("credui.dll", CharSet = CharSet.Unicode)]
        static extern bool CredPackAuthenticationBuffer(int flags, string user, string pass, IntPtr buf, ref int size);
        [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        static extern bool LogonUser(string user, string domain, string pass, int type, int provider, out IntPtr token);
        [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
        [DllImport("ole32.dll")] static extern void CoTaskMemFree(IntPtr p);

        // asks for the signed-in user's Windows password and checks it is really theirs; call on the UI thread
        public static bool VerifyPassword(IntPtr owner, string caption, string message)
        {
            var info = new CREDUI_INFO { cbSize = Marshal.SizeOf(typeof(CREDUI_INFO)), hwndParent = owner, pszCaptionText = caption, pszMessageText = message };
            string me = WindowsIdentity.GetCurrent().Name;   // DOMAIN\user
            int size = 0; CredPackAuthenticationBuffer(0, me, "", IntPtr.Zero, ref size);
            IntPtr inBuf = Marshal.AllocCoTaskMem(size);
            try
            {
                if (!CredPackAuthenticationBuffer(0, me, "", inBuf, ref size)) { size = 0; }
                for (int attempt = 0; attempt < 5; attempt++)
                {
                    uint pkg = 0; IntPtr outBuf; uint outSize; bool save = false;
                    int rc = CredUIPromptForWindowsCredentials(ref info, attempt == 0 ? 0 : 1326, ref pkg, size > 0 ? inBuf : IntPtr.Zero, (uint)size, out outBuf, out outSize, ref save, 0x1 /* GENERIC */ | 0x20 /* IN_CRED_ONLY */);
                    if (rc != 0) return false;   // cancelled
                    var u = new StringBuilder(256); var d = new StringBuilder(256); var p = new StringBuilder(256); int ul = 256, dl = 256, pl = 256;
                    bool ok = CredUnPackAuthenticationBuffer(0, outBuf, outSize, u, ref ul, d, ref dl, p, ref pl);
                    for (int i = 0; i < outSize; i++) Marshal.WriteByte(outBuf, i, 0); CoTaskMemFree(outBuf);
                    if (!ok) continue;
                    string user = u.ToString(), domain = d.ToString();
                    if (domain == "" && user.Contains("\\")) { domain = user.Substring(0, user.IndexOf('\\')); user = user.Substring(user.IndexOf('\\') + 1); }
                    IntPtr tok; bool good = LogonUser(user, domain == "" ? "." : domain, p.ToString(), 2 /* INTERACTIVE */, 0, out tok);
                    p.Clear(); for (int i = 0; i < p.Capacity; i++) p.Append('\0'); p.Clear();
                    if (good)
                    {
                        try { using (var id = new WindowsIdentity(tok)) if (id.User == WindowsIdentity.GetCurrent().User) return true; }
                        finally { CloseHandle(tok); }
                    }
                }
                return false;
            }
            finally { Marshal.FreeCoTaskMem(inBuf); }
        }
    }

    // ---------------- reading the page address and typing into it ----------------
    static class Filler
    {
        static readonly string[] Browsers = { "chrome", "msedge", "firefox", "brave", "opera", "vivaldi", "arc", "browser", "iexplore" };
        public static bool IsBrowser(string proc) { return proc != null && Browsers.Contains(proc); }

        // the address bar text of a browser window (UI Automation; skips the web page itself)
        public static string BrowserUrl(IntPtr hwnd, string proc)
        {
            if (!IsBrowser(proc)) return null;
            try
            {
                var root = AutomationElement.FromHandle(hwnd); var walker = TreeWalker.ControlViewWalker;
                var q = new Queue<KeyValuePair<AutomationElement, int>>(); q.Enqueue(new KeyValuePair<AutomationElement, int>(root, 0));
                string fallback = null; int seen = 0;
                while (q.Count > 0 && seen < 700)
                {
                    var kv = q.Dequeue(); var el = kv.Key; seen++;
                    ControlType ct; try { ct = el.Current.ControlType; } catch { continue; }
                    if (ct == ControlType.Document) continue;
                    if (ct == ControlType.Edit)
                    {
                        object vp;
                        if (el.TryGetCurrentPattern(ValuePattern.Pattern, out vp))
                        {
                            string v = ((ValuePattern)vp).Current.Value ?? "", name = el.Current.Name ?? "", aid = el.Current.AutomationId ?? "";
                            if (v.Length > 3 && !v.Contains(" ") && v.Contains("."))
                            {
                                if (aid == "urlbar-input" || name.IndexOf("address", StringComparison.OrdinalIgnoreCase) >= 0 || name.IndexOf("url", StringComparison.OrdinalIgnoreCase) >= 0) return v;
                                if (fallback == null) fallback = v;
                            }
                        }
                    }
                    if (kv.Value < 16)
                    {
                        AutomationElement c = null; try { c = walker.GetFirstChild(el); } catch { }
                        while (c != null) { q.Enqueue(new KeyValuePair<AutomationElement, int>(c, kv.Value + 1)); try { c = walker.GetNextSibling(c); } catch { c = null; } }
                    }
                }
                return fallback;
            }
            catch { return null; }
        }

        [StructLayout(LayoutKind.Sequential)] struct INPUT { public uint type; public InputUnion u; }
        [StructLayout(LayoutKind.Explicit)] struct InputUnion { [FieldOffset(0)] public KEYBDINPUT ki; [FieldOffset(0)] public MOUSEINPUT mi; }
        [StructLayout(LayoutKind.Sequential)] struct KEYBDINPUT { public ushort wVk; public ushort wScan; public uint dwFlags; public uint time; public IntPtr dwExtraInfo; }
        [StructLayout(LayoutKind.Sequential)] struct MOUSEINPUT { public int dx; public int dy; public uint mouseData; public uint dwFlags; public uint time; public IntPtr dwExtraInfo; }
        [DllImport("user32.dll", SetLastError = true)] static extern uint SendInput(uint n, INPUT[] inputs, int size);
        [DllImport("user32.dll")] static extern short GetAsyncKeyState(int vk);
        [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
        [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();

        static INPUT Key(ushort vk, ushort scan, uint flags) { return new INPUT { type = 1, u = new InputUnion { ki = new KEYBDINPUT { wVk = vk, wScan = scan, dwFlags = flags } } }; }
        static void Send(List<INPUT> l) { if (l.Count > 0) SendInput((uint)l.Count, l.ToArray(), Marshal.SizeOf(typeof(INPUT))); l.Clear(); }

        static void WaitForKeysUp()
        {
            var sw = Stopwatch.StartNew();
            while (sw.ElapsedMilliseconds < 3000 && new[] { 0x10, 0x11, 0x12, 0x5B, 0x5C, 0x4C }.Any(k => (GetAsyncKeyState(k) & 0x8000) != 0)) Thread.Sleep(20);
        }

        public static void TypeText(string s)
        {
            var l = new List<INPUT>();
            foreach (char c in s ?? "")
            {
                l.Add(Key(0, c, 0x4)); l.Add(Key(0, c, 0x4 | 0x2));   // KEYEVENTF_UNICODE down/up
                if (l.Count >= 40) { Send(l); Thread.Sleep(8); }
            }
            Send(l);
        }
        public static void Press(ushort vk) { var l = new List<INPUT> { Key(vk, 0, 0), Key(vk, 0, 0x2) }; Send(l); }

        // mode: "both" (user name, Tab, password), "user", "pass". Returns null when typed, else why it stopped.
        // Types only into the window the hotkey was pressed in, and (in a browser) only while it still shows the same site.
        public static string Fill(IntPtr target, string proc, string site, string user, string pass, string mode)
        {
            WaitForKeysUp();
            SetForegroundWindow(target); Thread.Sleep(160);
            if (GetForegroundWindow() != target) return "the window changed";
            if (IsBrowser(proc))
            {
                string now = PwTools.Site(BrowserUrl(target, proc));
                if (now == null || now != site) return "the page changed";
                if (GetForegroundWindow() != target) return "the window changed";   // reading the address takes a moment
            }
            if (mode != "pass" && !string.IsNullOrEmpty(user)) TypeText(user);
            if (mode == "both" && !string.IsNullOrEmpty(user))
            {
                Thread.Sleep(40); Press(0x09); Thread.Sleep(80);
                if (GetForegroundWindow() != target) return "the window changed";
            }
            if (mode != "user") TypeText(pass);
            return null;
        }
    }

    // ---------------- the small popup Ctrl+Alt+L shows over the login page ----------------
    class FillPopup : Form
    {
        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h, int attr, ref int val, int size);
        readonly List<PwEntry> items; readonly string site; readonly Color accent; readonly string appName;
        int hover = -1, sel = 0; readonly int rowH, headH, footH, pad;
        public Action<PwEntry, string> OnFill; public Action OnAdd; public Action OnOpen;
        Rectangle addRect, openRect;

        public FillPopup(List<PwEntry> items, string site, Color accent, string appName, Point at)
        {
            this.items = items; this.site = site; this.accent = accent; this.appName = appName;
            FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; TopMost = true; StartPosition = FormStartPosition.Manual; KeyPreview = true;
            BackColor = Color.White; DoubleBuffered = true; Font = new Font("Segoe UI", 9.5f);
            float k = DeviceDpi / 96f; rowH = (int)(52 * k); headH = (int)(46 * k); footH = (int)(42 * k); pad = (int)(12 * k);
            int w = (int)(360 * k), h = headH + footH + Math.Max(1, Math.Min(items.Count, 6)) * rowH + (items.Count == 0 ? (int)(20 * k) : 0);
            var wa = Screen.FromPoint(at).WorkingArea;
            Bounds = new Rectangle(Math.Max(wa.Left + 8, Math.Min(at.X - 20, wa.Right - w - 8)), at.Y + 18 + h > wa.Bottom ? Math.Max(wa.Top + 8, at.Y - h - 12) : at.Y + 18, w, h);
            Deactivate += (s, e) => Close();
        }
        // made once, freed with the popup (OnPaint used to create new fonts on every repaint)
        readonly Font fIcon = new Font("Segoe MDL2 Assets", 9f), fTitle = new Font("Segoe UI Semibold", 10f), fSmall = new Font("Segoe UI", 8.5f),
                      fAvatar = new Font("Segoe UI Semibold", 11f), fUser = new Font("Segoe UI Semibold", 9.5f);
        protected override void Dispose(bool disposing)
        {
            if (disposing) { fIcon.Dispose(); fTitle.Dispose(); fSmall.Dispose(); fAvatar.Dispose(); fUser.Dispose(); var f = Font; base.Dispose(disposing); try { f.Dispose(); } catch { } return; }
            base.Dispose(disposing);
        }
        protected override CreateParams CreateParams { get { var c = base.CreateParams; c.ClassStyle |= 0x20000; return c; } }   // drop shadow
        protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); int v = 2; try { DwmSetWindowAttribute(Handle, 33, ref v, 4); } catch { } }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias; g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
            float k = DeviceDpi / 96f;
            using (var b = new SolidBrush(Color.FromArgb(245, 247, 251))) g.FillRectangle(b, 0, 0, Width, headH);
            using (var key = new SolidBrush(accent)) g.FillEllipse(key, pad, (headH - 22 * k) / 2, 22 * k, 22 * k);
            TextRenderer.DrawText(g, "", fIcon, new Rectangle(pad, 0, (int)(22 * k), headH), Color.White, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            TextRenderer.DrawText(g, appName, fTitle, new Rectangle(pad + (int)(30 * k), (int)(6 * k), Width, (int)(20 * k)), Color.FromArgb(20, 32, 51), TextFormatFlags.Left);
            TextRenderer.DrawText(g, site ?? "This app", fSmall, new Rectangle(pad + (int)(30 * k), (int)(24 * k), Width - pad * 3, (int)(18 * k)), Color.FromArgb(102, 114, 138), TextFormatFlags.Left | TextFormatFlags.EndEllipsis);
            if (items.Count == 0)
                TextRenderer.DrawText(g, "No saved login for this site yet.", Font, new Rectangle(pad, headH, Width - pad * 2, rowH), Color.FromArgb(102, 114, 138), TextFormatFlags.VerticalCenter | TextFormatFlags.Left);
            for (int i = 0; i < Math.Min(items.Count, 6); i++)
            {
                var r = new Rectangle(0, headH + i * rowH, Width, rowH);
                if (i == sel || i == hover) using (var b = new SolidBrush(i == sel ? Color.FromArgb(32, accent) : Color.FromArgb(246, 248, 252))) g.FillRectangle(b, r);
                var e1 = items[i]; string t = string.IsNullOrEmpty(e1.Title) ? (PwTools.Site(e1.Url) ?? "Login") : e1.Title;
                int av = (int)(32 * k);
                using (var b = new SolidBrush(Avatar(t))) g.FillEllipse(b, pad, r.Top + (rowH - av) / 2, av, av);
                TextRenderer.DrawText(g, t.Substring(0, 1).ToUpper(), fAvatar, new Rectangle(pad, r.Top, av, rowH), Color.White, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
                int tx = pad + av + (int)(12 * k);
                TextRenderer.DrawText(g, string.IsNullOrEmpty(e1.Username) ? "(no user name)" : e1.Username, fUser, new Rectangle(tx, r.Top + (int)(8 * k), Width - tx - pad, (int)(20 * k)), Color.FromArgb(20, 32, 51), TextFormatFlags.Left | TextFormatFlags.EndEllipsis);
                TextRenderer.DrawText(g, t + "  ·  ••••••••", fSmall, new Rectangle(tx, r.Top + (int)(28 * k), Width - tx - pad, (int)(18 * k)), Color.FromArgb(102, 114, 138), TextFormatFlags.Left | TextFormatFlags.EndEllipsis);
            }
            int fy = Height - footH;
            using (var p = new Pen(Color.FromArgb(226, 231, 240))) g.DrawLine(p, 0, fy, Width, fy);
            string add = items.Count == 0 ? "+ Add a login for this site" : "+ Add another login";
            var asz = TextRenderer.MeasureText(add, Font); addRect = new Rectangle(pad, fy, asz.Width, footH);
            TextRenderer.DrawText(g, add, Font, addRect, accent, TextFormatFlags.VerticalCenter | TextFormatFlags.Left);
            string open = items.Count > 0 ? "Shift+Enter: password only" : "Open app";
            var osz = TextRenderer.MeasureText(open, fSmall); openRect = new Rectangle(Width - pad - osz.Width, fy, osz.Width, footH);
            TextRenderer.DrawText(g, open, fSmall, openRect, items.Count > 0 ? Color.FromArgb(140, 150, 168) : accent, TextFormatFlags.VerticalCenter | TextFormatFlags.Left);
        }
        static Color Avatar(string t)
        {
            var cs = new[] { Color.FromArgb(44, 111, 208), Color.FromArgb(13, 138, 95), Color.FromArgb(122, 77, 219), Color.FromArgb(224, 138, 0), Color.FromArgb(194, 24, 91), Color.FromArgb(11, 140, 168), Color.FromArgb(84, 110, 122) };
            int h = 0; foreach (char c in t.ToLowerInvariant()) h = h * 31 + c; return cs[Math.Abs(h) % cs.Length];
        }
        int RowAt(Point p) { if (p.Y < headH || p.Y >= Height - footH) return -1; int i = (p.Y - headH) / rowH; return i < Math.Min(items.Count, 6) ? i : -1; }
        protected override void OnMouseMove(MouseEventArgs e) { int h = RowAt(e.Location); if (h != hover) { hover = h; Invalidate(); } Cursor = h >= 0 || addRect.Contains(e.Location) || (items.Count == 0 && openRect.Contains(e.Location)) ? Cursors.Hand : Cursors.Default; }
        protected override void OnMouseLeave(EventArgs e) { hover = -1; Invalidate(); }
        protected override void OnMouseClick(MouseEventArgs e)
        {
            int i = RowAt(e.Location);
            if (i >= 0)
            {
                if (e.Button == MouseButtons.Right)
                {
                    var m = new ContextMenuStrip();
                    m.Items.Add("Fill user name and password", null, (s, a) => Pick(i, "both"));
                    m.Items.Add("Fill password only", null, (s, a) => Pick(i, "pass"));
                    m.Items.Add("Fill user name only", null, (s, a) => Pick(i, "user"));
                    m.Show(this, e.Location); return;
                }
                Pick(i, "both"); return;
            }
            if (addRect.Contains(e.Location)) { Close(); if (OnAdd != null) OnAdd(); }
            else if (items.Count == 0 && openRect.Contains(e.Location)) { Close(); if (OnOpen != null) OnOpen(); }
        }
        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Escape) Close();
            else if (e.KeyCode == Keys.Down && items.Count > 0) { sel = Math.Min(sel + 1, Math.Min(items.Count, 6) - 1); Invalidate(); }
            else if (e.KeyCode == Keys.Up && items.Count > 0) { sel = Math.Max(sel - 1, 0); Invalidate(); }
            else if (e.KeyCode == Keys.Enter && items.Count > 0) Pick(sel, e.Shift ? "pass" : "both");
            else if (e.KeyCode == Keys.Enter) { Close(); if (OnAdd != null) OnAdd(); }
        }
        void Pick(int i, string mode) { var e = items[i]; Hide(); Close(); if (OnFill != null) OnFill(e, mode); }
    }

    // ---------------- the app window (WebView2 page) + tray + hotkey + lock ----------------
    class PasswordsForm : HostForm
    {
        [DllImport("user32.dll")] static extern bool RegisterHotKey(IntPtr h, int id, uint mods, uint vk);
        [DllImport("user32.dll")] static extern bool UnregisterHotKey(IntPtr h, int id);
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowText(IntPtr h, StringBuilder s, int n);

        PwData data;                       // null while locked
        DateTime lastUse = DateTime.Now;
        bool quitting, pageReady, hotkeyOk;
        NotifyIcon tray;
        FillPopup popup;
        readonly System.Windows.Forms.Timer lockTimer = new System.Windows.Forms.Timer { Interval = 15000 };
        readonly System.Windows.Forms.Timer recoveryTimer = new System.Windows.Forms.Timer { Interval = 1500 };
        readonly System.Windows.Forms.Timer clipTimer = new System.Windows.Forms.Timer { Interval = 30000 };
        readonly System.Windows.Forms.Timer releaseTimer = new System.Windows.Forms.Timer { Interval = 60000 };
        string clipText; object pendingMsg;
        readonly HashSet<string> exported = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        const string HotkeyText = "Ctrl+Alt+L";

        public PasswordsForm() : base("passwords", "Passwords", "pw.ico", new Size(1100, 720))
        {
            FormClosing += (s, e) => { if (!quitting && e.CloseReason == CloseReason.UserClosing) { e.Cancel = true; Hide(); releaseTimer.Stop(); releaseTimer.Start(); } };
            // closed to the tray: after a minute the page engine is unloaded, so the app sits in the tray using very little memory
            releaseTimer.Tick += (s, e) => { releaseTimer.Stop(); if (!Visible) { pageReady = false; ReleaseWebView(); GC.Collect(); Log("window engine released"); } };
            lockTimer.Tick += (s, e) => { if (data != null && (DateTime.Now - lastUse).TotalMinutes >= Math.Max(1, data.AutoLock)) Lock(); };
            lockTimer.Start();
            recoveryTimer.Tick += (s, e) => { recoveryTimer.Stop(); WriteRecoveryCopy(); };
            clipTimer.Tick += (s, e) => ClearClipboard();
            Microsoft.Win32.SystemEvents.SessionSwitch += (s, e) => { if (e.Reason == Microsoft.Win32.SessionSwitchReason.SessionLock) OnUi(Lock); };
            Microsoft.Win32.SystemEvents.UserPreferenceChanged += (s, e) => { if (IsHandleCreated) BeginInvoke((Action)ApplyTheme); };   // light/dark switched in Settings
            ApplyTheme();

            tray = new NotifyIcon { Text = AppTitle, Visible = true };
            try { var ico = Path.Combine(BrandDir, "pw.ico"); tray.Icon = File.Exists(ico) ? new Icon(ico, 16, 16) : Icon; } catch { tray.Icon = SystemIcons.Shield; }
            var menu = new ContextMenuStrip();
            menu.Items.Add("Open " + AppTitle, null, (s, e) => ShowMain());
            menu.Items.Add("Lock now", null, (s, e) => Lock());
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("Quit", null, (s, e) =>
            {
                quitting = true;
                recoveryTimer.Stop(); WriteRecoveryCopy();   // a change made in the last moments still reaches the recovery copy
                ClearClipboard();
                tray.Visible = false; Application.Exit();
            });
            tray.ContextMenuStrip = menu;
            tray.MouseClick += (s, e) => { if (e.Button == MouseButtons.Left) ShowMain(); };
        }

        public void StartHidden()
        {
            var h = Handle;   // creates the window (for the hotkey) without showing it
            string flag = Path.Combine(Vault.Dir, "tip-shown");
            if (!File.Exists(flag)) { try { Directory.CreateDirectory(Vault.Dir); File.WriteAllText(flag, DateTime.Now.ToString("s")); } catch { } tray.ShowBalloonTip(6000, AppTitle, "Your passwords, in any browser. On a login page, press " + HotkeyText + ".", ToolTipIcon.Info); }
        }
        public void ShowMain()
        {
            releaseTimer.Stop();
            Show(); if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
            if (!WebViewStarted) { ApplyTheme(); StartWebView(); }
            Activate(); BringToFront();
        }

        protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); hotkeyOk = RegisterHotKey(Handle, 1, 0x2 | 0x1 | 0x4000, (uint)Keys.L); Log("start: hotkey " + HotkeyText + (hotkeyOk ? " ok" : " taken by another app") + ", hello " + Hello.Availability() + ", op iid " + typeof(Windows.Foundation.IAsyncOperation<UserConsentVerificationResult>).GUID); }
        protected override void OnHandleDestroyed(EventArgs e) { UnregisterHotKey(Handle, 1); base.OnHandleDestroyed(e); }

        // Windows 11 look: the title bar takes the app's background colour (light or dark, following Windows)
        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h, int attr, ref int val, int size);
        static bool DarkMode() { try { object v = Microsoft.Win32.Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "AppsUseLightTheme", 1); return v is int && (int)v == 0; } catch { return false; } }
        void ApplyTheme()
        {
            bool dark = DarkMode();
            Color bg = dark ? Color.FromArgb(32, 32, 32) : Color.FromArgb(243, 243, 243);
            BackColor = bg; ui.DefaultBackgroundColor = bg;   // no white flash while the page loads
            try
            {
                int d = dark ? 1 : 0; DwmSetWindowAttribute(Handle, 20, ref d, 4);                 // dark title bar text and buttons
                int cap = bg.R | (bg.G << 8) | (bg.B << 16); DwmSetWindowAttribute(Handle, 35, ref cap, 4);   // caption colour
            }
            catch { }
        }
        protected override void OnShown(EventArgs e) { base.OnShown(e); ApplyTheme(); }
        protected override void WndProc(ref Message m) { if (m.Msg == 0x0312 && (int)m.WParam == 1) OnFillHotkey(); base.WndProc(ref m); }

        protected override void OnReady(CoreWebView2 w)
        {
            w.Settings.AreDefaultContextMenusEnabled = false;
            w.Settings.IsPasswordAutosaveEnabled = false; w.Settings.IsGeneralAutofillEnabled = false;
        }

        // ---------- unlocking ----------
        void EnsureUnlocked(IntPtr owner, string why, Action<string> then)   // then("open" | "recover" | "new" | null when cancelled)
        {
            if (data != null) { lastUse = DateTime.Now; then("open"); return; }
            string avail = Hello.Availability();
            if (avail == "Available")
            {
                new Thread(() =>
                {
                    bool ok = false;
                    try { ok = Hello.Verify(owner, why, Log); }
                    catch (Exception ex) { Log("hello failed: " + ex.Message); BeginInvoke((Action)(() => then(Hello.VerifyPassword(Handle, AppTitle, why) ? OpenVault() : null))); return; }
                    BeginInvoke((Action)(() => then(ok ? OpenVault() : null)));
                }) { IsBackground = true }.Start();
            }
            else then(Hello.VerifyPassword(owner, AppTitle, why + "\n\nTip: set up a PIN or fingerprint in Settings > Accounts > Sign-in options to unlock faster.") ? OpenVault() : null);
        }
        // set only when an unlock in this session (Hello / Windows password passed) found a vault it can't open:
        // recovering or starting fresh is allowed only then
        bool recoverAllowed;
        string OpenVault()
        {
            lastUse = DateTime.Now; recoverAllowed = false;
            if (Vault.Exists)
            {
                try { data = Vault.Load(); return "open"; }
                catch (Exception ex) { Log("vault: " + ex.Message); recoverAllowed = true; return "recover"; }   // e.g. the Windows password was reset by an admin
            }
            if (Vault.RecoveryExists) { recoverAllowed = true; return "recover"; }   // new PC / reinstalled: Documents came back from the backup
            data = new PwData { RecoveryKey = Vault.NewRecoveryKey() };
            SaveAll(); WriteRecoveryCopy();
            return "new";
        }
        void Lock()
        {
            if (data == null) return;
            if (recoveryTimer.Enabled) { recoveryTimer.Stop(); WriteRecoveryCopy(); }
            foreach (var e in data.Items) e.Password = null;
            data = null; recoverAllowed = false;
            ClearClipboard();
            if (popup != null && !popup.IsDisposed) popup.Close();
            if (pageReady) Send(new { type = "locked" });
        }
        void SaveAll() { Vault.Save(data); recoveryTimer.Stop(); recoveryTimer.Start(); }
        void WriteRecoveryCopy()
        {
            if (data == null || string.IsNullOrEmpty(data.RecoveryKey)) return;
            try
            {
                string path = Vault.RecoveryPath, tmp = path + ".tmp";
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                File.WriteAllBytes(tmp, Vault.Seal(data, Vault.RecoverySecret(data.RecoveryKey)));
                // swap in one step: there is never a moment with no recovery copy on disk
                if (File.Exists(path)) File.Replace(tmp, path, null, true); else File.Move(tmp, path);
            }
            catch (Exception ex) { Log("recovery copy: " + ex.Message); }
        }

        // clears the clipboard if it still holds something this app copied
        void ClearClipboard()
        {
            clipTimer.Stop();
            try { if (clipText != null && Clipboard.ContainsText() && Clipboard.GetText() == clipText) Clipboard.Clear(); } catch { }
            clipText = null;
        }

        // ---------- Ctrl+Alt+L in any browser or app ----------
        void OnFillHotkey()
        {
            IntPtr target = Filler.GetForegroundWindow();
            if (target == IntPtr.Zero || target == Handle || (popup != null && !popup.IsDisposed && target == popup.Handle)) return;
            Point at = Cursor.Position;
            uint pid; GetWindowThreadProcessId(target, out pid);
            string proc = ""; try { proc = Process.GetProcessById((int)pid).ProcessName.ToLowerInvariant(); } catch { }
            var sb = new StringBuilder(512); GetWindowText(target, sb, 512); string title = sb.ToString();
            new Thread(() =>
            {
                string url = Filler.BrowserUrl(target, proc);
                Log("fill: " + proc + " " + (PwTools.Host(url) ?? "(no address)"));
                BeginInvoke((Action)(() => EnsureUnlocked(target, "Unlock " + AppTitle + " to fill in your password", st =>
                {
                    if (st == null) return;
                    if (st != "open") { ShowMain(); return; }
                    bool browser = Filler.IsBrowser(proc);
                    var list = data.Items.Where(e => PwTools.Matches(e, url, title, browser)).OrderByDescending(e => e.Updated).ToList();
                    string fillSite = PwTools.Site(url);
                    string site = PwTools.Host(url) ?? (title.Length > 40 ? title.Substring(0, 40) + "..." : title);
                    if (popup != null && !popup.IsDisposed) popup.Close();
                    popup = new FillPopup(list, site, Accent(), AppTitle, at);
                    popup.OnFill = (e, mode) =>
                    {
                        lastUse = DateTime.Now;
                        string u = e.Username, p = e.Password, code = null; int rem;
                        if (!string.IsNullOrEmpty(e.Totp)) code = PwTools.Code(e.Totp, DateTimeOffsetNow(), out rem);
                        new Thread(() =>
                        {
                            string stop = Filler.Fill(target, proc, fillSite, u, p, mode);
                            if (stop != null)
                            {
                                Log("fill stopped: " + stop);
                                OnUi(() => tray.ShowBalloonTip(3000, AppTitle, "Nothing was typed because " + stop + ". Press " + HotkeyText + " again on the login page.", ToolTipIcon.Warning));
                                return;
                            }
                            if (code != null) OnUi(() => { CopySecure(code); tray.ShowBalloonTip(3000, AppTitle, "Verification code " + code + " copied. Paste it when the site asks.", ToolTipIcon.Info); });
                        }) { IsBackground = true }.Start();
                    };
                    popup.OnAdd = () => { ShowMain(); PostToPage(new { type = "newEntry", url = url == null ? "" : (url.Contains("://") ? url : "https://" + url), title = PwTools.Site(url) ?? title }); };
                    popup.OnOpen = ShowMain;
                    popup.Show(); popup.Activate();
                })));
            }) { IsBackground = true }.Start();
        }
        static long DateTimeOffsetNow() { return (long)(DateTime.UtcNow - new DateTime(1970, 1, 1)).TotalSeconds; }
        Color Accent() { try { return brand.Primary != null ? ColorTranslator.FromHtml(brand.Primary) : Color.FromArgb(44, 111, 208); } catch { return Color.FromArgb(44, 111, 208); } }
        void PostToPage(object o) { if (pageReady) Send(o); else pendingMsg = o; }

        // clipboard: kept out of Windows clipboard history and cleared after 30 seconds
        void CopySecure(string text)
        {
            var d = new DataObject(); d.SetData(DataFormats.UnicodeText, text);
            d.SetData("CanIncludeInClipboardHistory", new MemoryStream(BitConverter.GetBytes(0)));
            d.SetData("CanUploadToCloudClipboard", new MemoryStream(BitConverter.GetBytes(0)));
            d.SetData("ExcludeClipboardContentFromMonitorProcessing", new MemoryStream(new byte[] { 0 }));
            try { Clipboard.SetDataObject(d, true, 5, 60); clipText = text; clipTimer.Stop(); clipTimer.Start(); } catch (Exception ex) { Log("clipboard: " + ex.Message); }
        }

        // ---------- the page ----------
        object Summary()
        {
            var live = data.Items.Where(e => e.Deleted == 0 && !string.IsNullOrEmpty(e.Password)).ToList();
            var reused = new HashSet<string>(live.GroupBy(e => e.Password).Where(g => g.Count() > 1).SelectMany(g => g.Select(e => e.Id)));
            return data.Items.OrderBy(e => (e.Title ?? "").ToLowerInvariant()).Select(e => new
            {
                id = e.Id, title = e.Title, url = e.Url, username = e.Username, notes = e.Notes, hasTotp = !string.IsNullOrEmpty(e.Totp),
                strength = PwTools.Strength(e.Password), reused = reused.Contains(e.Id), updated = e.Updated, created = e.Created, deleted = e.Deleted, site = PwTools.Site(e.Url)
            }).ToArray();
        }
        object State(string st)
        {
            return new { type = "state", req = (string)null, state = st, hello = Hello.Availability(), hotkey = HotkeyText, hotkeyOk = hotkeyOk, autoLock = data != null ? data.AutoLock : 5,
                         items = data != null ? Summary() : null, recoveryCopy = Vault.RecoveryPath };
        }
        PwEntry Find(Dictionary<string, object> m) { string id = Str(m, "id"); return data == null || id == null ? null : data.Items.FirstOrDefault(e => e.Id == id); }

        protected override void OnCommand(string cmd, Dictionary<string, object> m)
        {
            string req = Str(m, "req");
            if (cmd == "init")
            {
                pageReady = true;
                var info = BrandInfo(); info["icon"] = "https://brand.local/pw.png"; info["state"] = data != null ? "open" : "locked"; info["hello"] = Hello.Availability(); info["hotkey"] = HotkeyText;
                info["hasVault"] = Vault.Exists || Vault.RecoveryExists; info["noAuto"] = Environment.GetEnvironmentVariable("PT_NO_AUTO_UNLOCK") == "1";
                info["items"] = data != null ? Summary() : null; info["autoLock"] = data != null ? data.AutoLock : 5;
                Send(info);
                if (pendingMsg != null) { Send(pendingMsg); pendingMsg = null; }
                return;
            }
            if (cmd == "unlock")
            {
                Func<IntPtr> owner = () => Handle;
                Action<string> done = st =>
                {
                    var r = new Dictionary<string, object> { { "type", "unlock" }, { "req", req }, { "state", st } };
                    if (st == "new") r["recoveryKey"] = data.RecoveryKey;
                    if (st == "open" || st == "new") { r["items"] = Summary(); r["autoLock"] = data.AutoLock; }
                    Send(r);
                };
                if (Str(m, "method") == "password") done(Hello.VerifyPassword(Handle, AppTitle, "Enter your Windows password to unlock " + AppTitle + ".") ? OpenVault() : null);
                else EnsureUnlocked(owner(), "Unlock " + AppTitle, done);
                return;
            }
            if ((cmd == "recover" || cmd == "startFresh") && !recoverAllowed)
            {
                Log(cmd + " refused: no unlock asked for recovery");
                Send(new { type = "unlock", req = req, state = data != null ? "open" : "locked", error = "Unlock first." });
                return;
            }
            if (cmd == "recover")   // after Hello/password: open the recovery copy with the recovery key
            {
                try
                {
                    string file = Str(m, "file"); byte[] bytes = file != null ? Convert.FromBase64String(file) : File.ReadAllBytes(Vault.RecoveryPath);
                    var d = Vault.Open(bytes, Vault.RecoverySecret(Str(m, "key")));
                    if (string.IsNullOrEmpty(d.RecoveryKey)) d.RecoveryKey = Vault.NewRecoveryKey();
                    data = d; lastUse = DateTime.Now; recoverAllowed = false;
                    if (Vault.Exists) try { File.Copy(Vault.FilePath, Vault.FilePath + ".old-" + DateTime.Now.ToString("yyyyMMdd-HHmm"), true); } catch { }
                    SaveAll();
                    Send(new { type = "unlock", req = req, state = "open", items = Summary(), autoLock = data.AutoLock });
                }
                catch (Exception ex) { Send(new { type = "unlock", req = req, state = "recover", error = ex is System.Security.Cryptography.CryptographicException ? "That recovery key doesn't match. Check it and try again." : ex.Message }); }
                return;
            }
            if (cmd == "startFresh")   // lost recovery key: keep the old files aside and start an empty vault
            {
                foreach (var f in new[] { Vault.FilePath, Vault.RecoveryPath }) if (File.Exists(f)) try { File.Move(f, f + ".old-" + DateTime.Now.ToString("yyyyMMdd-HHmm")); } catch { }
                data = new PwData { RecoveryKey = Vault.NewRecoveryKey() }; lastUse = DateTime.Now; recoverAllowed = false; SaveAll();
                Send(new { type = "unlock", req = req, state = "new", recoveryKey = data.RecoveryKey, items = Summary(), autoLock = data.AutoLock });
                return;
            }
            if (cmd == "helloSettings") { Process.Start(new ProcessStartInfo("ms-settings:signinoptions") { UseShellExecute = true }); return; }
            if (cmd == "openUrl") { string u = Str(m, "url"); if (u != null && (u.StartsWith("http://") || u.StartsWith("https://"))) Process.Start(new ProcessStartInfo(u) { UseShellExecute = true }); return; }
            if (cmd == "lock") { Lock(); return; }

            // everything below needs the vault open
            if (data == null) { Send(new { type = "locked", req = req }); return; }
            if (cmd != "codes" && cmd != "list") lastUse = DateTime.Now;   // the page polls these on a timer: that isn't the user using the app
            switch (cmd)
            {
                case "list": Send(new { type = "list", req = req, items = Summary() }); break;
                case "get":
                {
                    var e = Find(m);
                    Send(new { type = "entry", req = req, entry = e == null ? null : new { id = e.Id, title = e.Title, url = e.Url, username = e.Username, password = e.Password, notes = e.Notes, totp = e.Totp, created = e.Created, updated = e.Updated } });
                    break;
                }
                case "save":
                {
                    // check the verification code key before touching anything, so a bad key leaves the entry as it was
                    string totp = (Str(m, "totp") ?? "").Trim();
                    if (totp != "") { int r; if (PwTools.Code(totp, 0, out r) == null) { Send(new { type = "saved", req = req, error = "The verification code setup key isn't valid. Paste the key or the otpauth:// link the site shows." }); return; } }
                    var e = Find(m); bool isNew = e == null;
                    if (isNew) { e = new PwEntry { Id = Guid.NewGuid().ToString("N"), Created = Vault.Now() }; data.Items.Add(e); }
                    e.Title = Str(m, "title") ?? ""; e.Url = Str(m, "url") ?? ""; e.Username = Str(m, "username") ?? ""; e.Password = Str(m, "password") ?? "";
                    e.Notes = Str(m, "notes") ?? ""; e.Totp = totp; e.Updated = Vault.Now();
                    if (string.IsNullOrWhiteSpace(e.Title)) e.Title = PwTools.Site(e.Url) ?? "Login";
                    SaveAll();
                    Send(new { type = "saved", req = req, id = e.Id, items = Summary() });
                    break;
                }
                case "delete": { var e = Find(m); if (e != null) { e.Deleted = Vault.Now(); SaveAll(); } Send(new { type = "list", req = req, items = Summary() }); break; }
                case "restore": { var e = Find(m); if (e != null) { e.Deleted = 0; SaveAll(); } Send(new { type = "list", req = req, items = Summary() }); break; }
                case "purge": { var e = Find(m); if (e != null) { data.Items.Remove(e); SaveAll(); } Send(new { type = "list", req = req, items = Summary() }); break; }
                case "copy":
                {
                    var e = Find(m); string f = Str(m, "field"), v = null; int rem;
                    if (e != null) v = f == "username" ? e.Username : f == "password" ? e.Password : f == "code" ? PwTools.Code(e.Totp, DateTimeOffsetNow(), out rem) : null;
                    if (!string.IsNullOrEmpty(v)) CopySecure(v);
                    Send(new { type = "copied", req = req, ok = !string.IsNullOrEmpty(v) });
                    break;
                }
                case "codes":
                {
                    long now = DateTimeOffsetNow();
                    var codes = data.Items.Where(e => e.Deleted == 0 && !string.IsNullOrEmpty(e.Totp)).Select(e => { int rem; string c = PwTools.Code(e.Totp, now, out rem); return new { id = e.Id, code = c, remain = rem }; }).ToArray();
                    Send(new { type = "codes", req = req, codes = codes });
                    break;
                }
                case "settings": { int v; if (int.TryParse(Str(m, "autoLock"), out v) && v > 0) { data.AutoLock = v; SaveAll(); } Send(new { type = "ok", req = req }); break; }
                case "recoveryKey": Send(new { type = "key", req = req, key = data.RecoveryKey, path = Vault.RecoveryPath }); break;
                case "import":
                {
                    try
                    {
                        string name = Str(m, "name") ?? ""; byte[] bytes = Convert.FromBase64String(Str(m, "data"));
                        List<PwEntry> got;
                        if (name.EndsWith(".ptpw", StringComparison.OrdinalIgnoreCase))
                        {
                            string pw = Str(m, "password") ?? "";
                            PwData d; try { d = Vault.Open(bytes, pw); } catch (System.Security.Cryptography.CryptographicException) { d = Vault.Open(bytes, Vault.RecoverySecret(pw)); }   // backup password or a recovery key
                            got = d.Items.Where(e => e.Deleted == 0).ToList();
                        }
                        else got = PwTools.ParseCsv(Encoding.UTF8.GetString(bytes));
                        int added = 0, skipped = 0;
                        foreach (var e in got)
                        {
                            if (data.Items.Any(x => x.Deleted == 0 && PwTools.Site(x.Url) == PwTools.Site(e.Url) && x.Username == e.Username && x.Password == e.Password && x.Title == e.Title)) { skipped++; continue; }
                            e.Id = Guid.NewGuid().ToString("N"); if (e.Created == 0) e.Created = Vault.Now(); e.Updated = Vault.Now(); data.Items.Add(e); added++;
                        }
                        SaveAll();
                        Send(new { type = "imported", req = req, added = added, skipped = skipped, items = Summary() });
                    }
                    catch (Exception ex) { Send(new { type = "imported", req = req, error = ex is System.Security.Cryptography.CryptographicException ? "Wrong password for that backup file." : ex.Message }); }
                    break;
                }
                case "export":
                {
                    bool csv = Str(m, "kind") == "csv";
                    using (var d = new SaveFileDialog { Filter = csv ? "CSV file (not encrypted)|*.csv" : brand.AppName("Passwords") + " backup|*.ptpw", FileName = brand.Short + " Passwords " + DateTime.Now.ToString("yyyy-MM-dd") + (csv ? ".csv" : ".ptpw"), InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments) })
                    {
                        if (d.ShowDialog(this) != DialogResult.OK) { Send(new { type = "exported", req = req }); return; }
                        var live = data.Items.Where(e => e.Deleted == 0).ToList();
                        if (csv) File.WriteAllText(d.FileName, PwTools.ToCsv(live), new UTF8Encoding(true));
                        else File.WriteAllBytes(d.FileName, Vault.Seal(new PwData { Items = live, AutoLock = data.AutoLock }, Str(m, "password")));   // the recovery key stays out of backups
                        exported.Add(d.FileName);
                        Send(new { type = "exported", req = req, path = d.FileName, count = live.Count });
                    }
                    break;
                }
                case "reveal":   // the recovery copy or a file exported this session
                {
                    string p = Str(m, "path") ?? Vault.RecoveryPath;
                    if (!string.Equals(p, Vault.RecoveryPath, StringComparison.OrdinalIgnoreCase) && !exported.Contains(p)) { Log("reveal refused"); break; }
                    Process.Start("explorer.exe", "/select,\"" + p + "\"");
                    break;
                }
            }
        }
    }
}
