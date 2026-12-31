// Recorder - screen recorder with computer sound and any number of microphones (built-in + USB/headset).
// Recording runs in WebView2 (screen capture + MediaRecorder, H.264 MP4 where available); this host writes the
// video to Videos\<Company> Recordings while it records, shows a small always-on-top bar during recording
// (hidden from the recording itself) and adds hotkeys: Ctrl+Alt+R start/stop, Ctrl+Alt+P pause.
// Made by Yuwan Kavindu.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;

[assembly: System.Reflection.AssemblyTitle("Recorder")]
[assembly: System.Reflection.AssemblyProduct("PC Tools")]
[assembly: System.Reflection.AssemblyCompany("Yuwan Kavindu")]
[assembly: System.Reflection.AssemblyCopyright("Made by Yuwan Kavindu")]
[assembly: System.Reflection.AssemblyVersion("1.0.0.0")]

namespace PCTools
{
    static class RecorderProgram
    {
        [STAThread]
        static void Main()
        {
            bool created; var mutex = new Mutex(true, "Local\\PTRecorder", out created);
            if (!created) return;
            Application.EnableVisualStyles();
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
            Application.ThreadException += (s, e) => { try { File.AppendAllText(Path.Combine(Path.GetTempPath(), "pt-recorder-error.log"), DateTime.Now.ToString("s") + " " + e.Exception + Environment.NewLine); } catch { } };
            if (!HostForm.CheckRuntime("Recorder")) return;
            Application.Run(new RecorderForm());
            GC.KeepAlive(mutex);
        }
    }

    class RecorderForm : HostForm
    {
        [DllImport("user32.dll")] static extern bool SetWindowDisplayAffinity(IntPtr h, uint a);
        [DllImport("user32.dll")] static extern bool RegisterHotKey(IntPtr h, int id, uint mods, uint vk);
        [DllImport("user32.dll")] static extern bool UnregisterHotKey(IntPtr h, int id);

        FileStream file; string filePath;
        bool recording, mini;
        Rectangle normalBounds; FormWindowState normalState;
        string Folder { get { var d = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyVideos), brand.Short + " Recordings"); Directory.CreateDirectory(d); return d; } }

        public RecorderForm() : base("recorder", "Recorder", "rec.ico", new Size(1080, 720))
        {
            FormClosing += (s, e) =>
            {
                if (!recording) return;
                e.Cancel = true;
                if (mini) SetMini(false);
                Send(new { type = "stopThenClose" });
                // the page saves and quits; if it doesn't answer (hung or crashed), keep what was written and close anyway
                if (!closeTimer.Enabled) closeTimer.Start();
            };
            closeTimer.Tick += (s, e) => { closeTimer.Stop(); Log("page did not stop the recording in time; closing"); CloseFile(); recording = false; Close(); };
            FormClosed += (s, e) => CloseFile();
        }

        readonly System.Windows.Forms.Timer closeTimer = new System.Windows.Forms.Timer { Interval = 5000 };
        readonly HashSet<string> launchable = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        void CloseFile()
        {
            var f = file; file = null;
            if (f == null) return;
            try { f.Flush(); } catch (Exception ex) { Log("flush: " + ex.Message); }
            try { f.Dispose(); } catch { }
        }
        bool InFolder(string p)
        {
            try { return p != null && File.Exists(p) && string.Equals(Path.GetDirectoryName(Path.GetFullPath(p)), Folder, StringComparison.OrdinalIgnoreCase); } catch { return false; }
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            RegisterHotKey(Handle, 1, 0x2 | 0x1 | 0x4000, (uint)Keys.R);   // Ctrl+Alt+R
            RegisterHotKey(Handle, 2, 0x2 | 0x1 | 0x4000, (uint)Keys.P);   // Ctrl+Alt+P
        }
        protected override void OnHandleDestroyed(EventArgs e) { UnregisterHotKey(Handle, 1); UnregisterHotKey(Handle, 2); base.OnHandleDestroyed(e); }
        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0x0312 && ui.CoreWebView2 != null) Send(new { type = "hotkey", key = (int)m.WParam == 1 ? "toggle" : "pause" });
            base.WndProc(ref m);
        }

        protected override void OnReady(CoreWebView2 w)
        {
            w.SetVirtualHostNameToFolderMapping("rec.local", Folder, CoreWebView2HostResourceAccessKind.Allow);
            w.Settings.AreDefaultContextMenusEnabled = false;
            // the page engine crashed: whatever reached the disk is kept, and the window goes back to normal
            w.ProcessFailed += (s, e) =>
            {
                Log("page process failed: " + e.ProcessFailedKind + " " + e.Reason);
                bool was = recording || file != null;
                CloseFile(); recording = false; filePath = null;
                if (mini) SetMini(false);
                if (closeTimer.Enabled) { closeTimer.Stop(); Close(); return; }
                if (e.ProcessFailedKind == CoreWebView2ProcessFailedKind.RenderProcessExited || e.ProcessFailedKind == CoreWebView2ProcessFailedKind.RenderProcessUnresponsive)
                    try { ui.CoreWebView2.Reload(); } catch { }
                if (was) MessageBox.Show(this, "The recording stopped because the recorder page crashed. What was recorded so far is saved in " + Folder + ".", AppTitle, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            };
            w.PermissionRequested += (s, e) =>
            {
                if (e.Uri.StartsWith("https://app.local/") && (e.PermissionKind == CoreWebView2PermissionKind.Microphone || e.PermissionKind == CoreWebView2PermissionKind.Camera))
                { e.State = CoreWebView2PermissionState.Allow; e.SavesInProfile = true; }
            };
        }

        protected override void OnCommand(string cmd, Dictionary<string, object> m)
        {
            switch (cmd)
            {
                case "init":
                    var info = BrandInfo(); info["folder"] = Folder; info["files"] = List(); info["test"] = Environment.GetEnvironmentVariable("PT_RECTEST") == "1";
                    Send(info);
                    break;

                case "begin":   // {ext}
                {
                    string ext = Str(m, "ext") == ".webm" ? ".webm" : ".mp4";
                    CloseFile();
                    filePath = Path.Combine(Folder, "Recording " + DateTime.Now.ToString("yyyy-MM-dd 'at' HH.mm.ss") + ext);
                    try { file = new FileStream(filePath, FileMode.Create, FileAccess.Write, FileShare.Read, 1 << 20); }
                    catch (Exception ex) { filePath = null; Send(new { type = "begun", req = Str(m, "req"), error = ex.Message }); return; }
                    recording = true; launchable.Add(filePath);
                    Send(new { type = "begun", req = Str(m, "req"), path = filePath });
                    break;
                }
                case "chunk":
                    if (file != null)
                    {
                        try { var b = Convert.FromBase64String(Str(m, "data") ?? ""); file.Write(b, 0, b.Length); }
                        catch (IOException ex)   // disk full, drive removed...: stop and keep what was written
                        {
                            Log("write: " + ex.Message); CloseFile();
                            Send(new { type = "writeError", message = "Couldn't write the recording to disk (" + ex.Message.Trim() + "). Recording stopped; what was saved so far is kept." });
                        }
                    }
                    break;
                case "end":
                {
                    CloseFile();
                    recording = false;
                    string p = filePath; filePath = null;
                    long size = 0; try { if (p != null && File.Exists(p)) size = new FileInfo(p).Length; } catch { }
                    if (p != null && size == 0) { try { File.Delete(p); } catch { } p = null; }
                    Send(new { type = "ended", req = Str(m, "req"), path = p, name = p == null ? null : Path.GetFileName(p), size = size, files = List() });
                    break;
                }
                case "recording": recording = m.ContainsKey("value") && (bool)m["value"]; break;
                case "list": Send(new { type = "list", req = Str(m, "req"), files = List() }); break;
                case "launch":
                {
                    string p = Str(m, "path") ?? Folder;
                    // only the recordings folder and the recordings this app listed or saved this session
                    bool ok = string.Equals(p, Folder, StringComparison.OrdinalIgnoreCase) || (launchable.Contains(p) && InFolder(p));
                    if (!ok) { Log("launch refused: " + p); break; }
                    if (m.ContainsKey("reveal") && true.Equals(m["reveal"])) Process.Start("explorer.exe", "/select,\"" + p + "\"");
                    else Process.Start(new ProcessStartInfo(p) { UseShellExecute = true });
                    break;
                }
                case "delete":
                {
                    string p = Str(m, "path");
                    if (InFolder(p))
                        Microsoft.VisualBasic.FileIO.FileSystem.DeleteFile(p, Microsoft.VisualBasic.FileIO.UIOption.OnlyErrorDialogs, Microsoft.VisualBasic.FileIO.RecycleOption.SendToRecycleBin);
                    Send(new { type = "list", req = Str(m, "req"), files = List() });
                    break;
                }
                case "rename":
                {
                    string p = Str(m, "path"), n = Str(m, "name");
                    string err = null;
                    if (InFolder(p) && n != null)
                    {
                        foreach (var c in Path.GetInvalidFileNameChars()) n = n.Replace(c, '_');
                        string q = Path.Combine(Folder, n.Trim() + Path.GetExtension(p));
                        if (File.Exists(q)) err = "A recording with that name already exists."; else try { File.Move(p, q); } catch (Exception ex) { err = ex.Message; }
                    }
                    Send(new { type = "list", req = Str(m, "req"), files = List(), error = err });
                    break;
                }
                case "mini": SetMini(m.ContainsKey("on") && (bool)m["on"]); break;
                case "drag": DragWindow(); break;
                case "show": if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal; Activate(); break;
                case "quit": recording = false; Close(); break;
            }
        }

        object[] List()
        {
            try
            {
                var files = new DirectoryInfo(Folder).GetFiles().Where(f => f.Extension == ".mp4" || f.Extension == ".webm")
                    .OrderByDescending(f => f.CreationTime).Take(60).ToList();
                foreach (var f in files) launchable.Add(f.FullName);
                return files.Select(f => (object)new { name = f.Name, path = f.FullName, size = f.Length, date = f.CreationTime.ToString("s"), url = "https://rec.local/" + Uri.EscapeDataString(f.Name) }).ToArray();
            }
            catch { return new object[0]; }
        }

        // recording bar: small, borderless, always on top, bottom centre - and left out of the recording
        void SetMini(bool on)
        {
            if (on == mini) return;
            mini = on;
            if (on)
            {
                normalState = WindowState; if (WindowState != FormWindowState.Normal) WindowState = FormWindowState.Normal;
                normalBounds = Bounds;
                MinimumSize = Size.Empty; FormBorderStyle = FormBorderStyle.None; TopMost = true; ShowInTaskbar = true;
                var wa = Screen.FromControl(this).WorkingArea;
                int w = (int)(380 * DeviceDpi / 96.0), h = (int)(60 * DeviceDpi / 96.0);
                Bounds = new Rectangle(wa.Left + (wa.Width - w) / 2, wa.Bottom - h - (int)(18 * DeviceDpi / 96.0), w, h);
                SetWindowDisplayAffinity(Handle, 0x11);   // WDA_EXCLUDEFROMCAPTURE
            }
            else
            {
                SetWindowDisplayAffinity(Handle, 0);
                TopMost = false; FormBorderStyle = FormBorderStyle.Sizable; MinimumSize = NormalMinimumSize;
                Bounds = normalBounds; WindowState = normalState; Activate();
            }
        }
    }
}
