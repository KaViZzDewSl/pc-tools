// PDF - read, edit, sign, merge/split and convert PDFs. The editor is Kit\app\pdf (pdf.js + pdf-lib);
// Word/Excel/PowerPoint conversions use the Microsoft Office installed on the PC (convert.ps1).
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
using Microsoft.Web.WebView2.Core;

[assembly: System.Reflection.AssemblyTitle("PDF")]
[assembly: System.Reflection.AssemblyProduct("PC Tools")]
[assembly: System.Reflection.AssemblyCompany("Yuwan Kavindu")]
[assembly: System.Reflection.AssemblyCopyright("Made by Yuwan Kavindu")]
[assembly: System.Reflection.AssemblyVersion("1.0.0.0")]

namespace PCTools
{
    static class PdfProgram
    {
        [STAThread]
        static void Main(string[] args)
        {
            Application.EnableVisualStyles();
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
            Application.ThreadException += (s, e) => { try { File.AppendAllText(Path.Combine(Path.GetTempPath(), "pt-pdf-error.log"), DateTime.Now.ToString("s") + " " + e.Exception + Environment.NewLine); } catch { } };
            if (!HostForm.CheckRuntime("PDF")) return;
            Application.Run(new PdfForm(args.FirstOrDefault(a => File.Exists(a))));
        }
    }

    class PdfForm : HostForm
    {
        readonly string startFile;
        string Work { get { var d = Path.Combine(DataDir, "work"); Directory.CreateDirectory(d); return d; } }
        static readonly string Docs = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
        string lastDir = Docs;

        bool isDirty;

        public PdfForm(string file) : base("pdf", "PDF", "pdf.ico", new Size(1320, 860))
        {
            startFile = file;
            FormClosing += (s, e) =>
            {
                if (!isDirty) return;
                var r = MessageBox.Show(this, "Save your changes before closing?", AppTitle, MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question);
                if (r == DialogResult.Cancel) e.Cancel = true;
                else if (r == DialogResult.Yes) { e.Cancel = true; Send(new { type = "saveThenClose" }); }
            };
            WindowState = FormWindowState.Maximized;
            try { foreach (var f in Directory.GetFiles(Work)) if (File.GetLastWriteTime(f) < DateTime.Now.AddDays(-1)) File.Delete(f); } catch { }
        }

        protected override void OnReady(CoreWebView2 w)
        {
            w.Settings.AreDefaultContextMenusEnabled = false;   // new-window links go to the default browser (http/https only) in HostForm
        }
        protected override bool AllowDrop_ { get { return true; } }   // the page opens dropped PDFs itself; navigation away is blocked in HostForm

        // paths the page may ask for: files the user opened or saved here (dialogs, the start file) and the recent list
        readonly HashSet<string> known = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        readonly HashSet<string> launchable = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        string RecentFile { get { return Path.Combine(DataDir, "recent.txt"); } }
        static string Full(string p) { try { return string.IsNullOrWhiteSpace(p) ? null : Path.GetFullPath(p); } catch { return null; } }
        void Remember(string path)
        {
            path = Full(path); if (path == null) return;
            known.Add(path);
            try
            {
                var list = RecentPaths(); list.RemoveAll(x => string.Equals(x, path, StringComparison.OrdinalIgnoreCase)); list.Insert(0, path);
                File.WriteAllLines(RecentFile, list.Take(30).ToArray(), Encoding.UTF8);
            }
            catch { }
        }
        List<string> RecentPaths() { try { return File.Exists(RecentFile) ? File.ReadAllLines(RecentFile, Encoding.UTF8).Where(l => l.Length > 0).ToList() : new List<string>(); } catch { return new List<string>(); } }
        bool IsKnown(string p) { p = Full(p); return p != null && (known.Contains(p) || RecentPaths().Contains(p, StringComparer.OrdinalIgnoreCase)); }
        static readonly string[] ConvertIn = { ".pdf", ".doc", ".docx", ".rtf", ".odt", ".txt", ".xls", ".xlsx", ".xlsm", ".csv", ".ods", ".ppt", ".pptx", ".odp" };
        static readonly string[] SaveExt = { ".pdf", ".docx", ".txt", ".png", ".jpg" };

        // hands an opened file to the page
        object Stage(string path)
        {
            string ext = Path.GetExtension(path).ToLowerInvariant();
            lastDir = Path.GetDirectoryName(path);
            Remember(path);
            // the bytes travel in the message itself (no web request, so no browser rule can block it)
            byte[] bytes = File.ReadAllBytes(path);
            string mime = ext == ".png" ? "image/png" : ext == ".jpg" || ext == ".jpeg" ? "image/jpeg" : ext == ".gif" ? "image/gif" : ext == ".bmp" ? "image/bmp" : ext == ".webp" ? "image/webp" : null;
            if (mime != null) return new { name = Path.GetFileName(path), path = path, url = "data:" + mime + ";base64," + Convert.ToBase64String(bytes), ext = ext };
            if (ext == ".pdf") return new { name = Path.GetFileName(path), path = path, data = Convert.ToBase64String(bytes), ext = ext };
            return new { name = Path.GetFileName(path), path = path, ext = ext };
        }

        protected override void OnCommand(string cmd, Dictionary<string, object> m)
        {
            switch (cmd)
            {
                case "init":
                    var info = BrandInfo();
                    info["office"] = OfficeInstalled(); info["test"] = Environment.GetEnvironmentVariable("PT_PDFTEST") == "1";
                    if (startFile != null) info["file"] = Stage(startFile);
                    Send(info);
                    break;

                case "open":   // {multi, kind: pdf|images|office|any}
                {
                    string kind = Str(m, "kind") ?? "pdf";
                    using (var d = new OpenFileDialog { Multiselect = m.ContainsKey("multi") && (bool)m["multi"], InitialDirectory = lastDir, Title = "Open" })
                    {
                        d.Filter = kind == "images" ? "Images|*.png;*.jpg;*.jpeg;*.bmp;*.gif;*.webp" :
                                   kind == "office" ? "Word, Excel, PowerPoint|*.docx;*.doc;*.rtf;*.odt;*.xlsx;*.xls;*.csv;*.pptx;*.ppt|All files|*.*" :
                                   kind == "any" ? "PDF and images|*.pdf;*.png;*.jpg;*.jpeg;*.bmp;*.webp|All files|*.*" : "PDF files|*.pdf";
                        if (d.ShowDialog(this) != DialogResult.OK) { Send(new { type = "opened", req = Str(m, "req"), files = new object[0] }); return; }
                        Send(new { type = "opened", req = Str(m, "req"), files = d.FileNames.Select(Stage).ToArray() });
                    }
                    break;
                }

                case "save":   // {data (base64), name, ext, req}
                {
                    string ext = (Str(m, "ext") ?? ".pdf").ToLowerInvariant();
                    if (!SaveExt.Contains(ext)) ext = ".pdf";
                    string path = AskSave(Str(m, "name"), ext);
                    if (path == null) { Send(new { type = "saved", req = Str(m, "req"), path = (string)null }); return; }
                    File.WriteAllBytes(path, Convert.FromBase64String(Str(m, "data")));
                    Remember(path); launchable.Add(Full(path));
                    Send(new { type = "saved", req = Str(m, "req"), path = path, name = Path.GetFileName(path) });
                    break;
                }

                case "saveMany":   // {files:[{name,data}]} -> a folder the user picks
                {
                    using (var d = new FolderBrowserDialog { Description = "Choose a folder for the files", SelectedPath = lastDir })
                    {
                        if (d.ShowDialog(this) != DialogResult.OK) { Send(new { type = "saved", req = Str(m, "req"), path = (string)null }); return; }
                        foreach (var o in (object[])m["files"])
                        {
                            var f = (Dictionary<string, object>)o;
                            File.WriteAllBytes(Unique(Path.Combine(d.SelectedPath, Safe(Str(f, "name")))), Convert.FromBase64String(Str(f, "data")));
                        }
                        lastDir = d.SelectedPath; launchable.Add(Full(d.SelectedPath));
                        Send(new { type = "saved", req = Str(m, "req"), path = d.SelectedPath, folder = true });
                    }
                    break;
                }

                case "convert":   // {to: docx|pdf, data (base64), name, ext, req}  - uses Microsoft Office
                {
                    string to = Str(m, "to"), name = Str(m, "name") ?? "document", ext = (Str(m, "ext") ?? ".pdf").ToLowerInvariant(), req = Str(m, "req");
                    if (to != "docx" && to != "pdf") { Send(new { type = "converted", req = req, error = "That conversion isn't available." }); return; }
                    if (!ConvertIn.Contains(ext)) { Send(new { type = "converted", req = req, error = "Can't convert " + ext + " files." }); return; }
                    string input = Path.Combine(Work, Guid.NewGuid().ToString("N") + ext), src = Str(m, "path");
                    if (src != null && IsKnown(src) && File.Exists(src)) File.Copy(src, input, true);
                    else File.WriteAllBytes(input, Convert.FromBase64String(Str(m, "data") ?? ""));
                    string output = Path.ChangeExtension(input, "." + to);
                    new Thread(() =>
                    {
                        string err = RunConvert(input, output);
                        OnUi(() =>
                        {
                            try
                            {
                                if (err != null || !File.Exists(output)) { Send(new { type = "converted", req = req, error = err ?? "The conversion did not produce a file." }); return; }
                                string path = AskSave(Path.GetFileNameWithoutExtension(name), "." + to);
                                if (path == null) { Send(new { type = "converted", req = req, path = (string)null }); return; }
                                File.Copy(output, path, true);
                                Remember(path); launchable.Add(Full(path));
                                if (to == "pdf") Send(new { type = "converted", req = req, path = path, name = Path.GetFileName(path), data = Convert.ToBase64String(File.ReadAllBytes(output)) });
                                else Send(new { type = "converted", req = req, path = path, name = Path.GetFileName(path) });
                            }
                            catch (Exception ex) { Log("convert: " + ex); Send(new { type = "converted", req = req, error = ex.Message }); }
                        });
                    }) { IsBackground = true }.Start();
                    break;
                }

                case "launch":   // open a saved file / show it in its folder
                {
                    string p = Full(Str(m, "path"));
                    if (p == null || !launchable.Contains(p)) { Log("launch refused: " + Str(m, "path")); return; }   // only what was saved here this session
                    if (m.ContainsKey("reveal") && true.Equals(m["reveal"])) Process.Start("explorer.exe", "/select,\"" + p + "\"");
                    else Process.Start(new ProcessStartInfo(p) { UseShellExecute = true });
                    break;
                }

                case "saveTo":   // Ctrl+S on a file that came from disk: write it back in place
                {
                    string path = Str(m, "path");
                    if (!IsKnown(path) || !string.Equals(Path.GetExtension(path), ".pdf", StringComparison.OrdinalIgnoreCase)) { Send(new { type = "saved", req = Str(m, "req"), error = "Use Save a copy to pick where this file goes." }); return; }
                    try { File.WriteAllBytes(path, Convert.FromBase64String(Str(m, "data"))); launchable.Add(Full(path)); Send(new { type = "saved", req = Str(m, "req"), path = path, name = Path.GetFileName(path) }); }
                    catch (Exception ex) { Send(new { type = "saved", req = Str(m, "req"), error = ex.Message.Contains("being used") ? "The file is open in another program. Close it there, or use Save a copy." : ex.Message }); }
                    break;
                }
                case "openPath":   // the Recent list: files opened or saved here before, or any PDF / picture (read only)
                {
                    string p = Str(m, "path"), pe = Path.GetExtension(p ?? "").ToLowerInvariant();
                    bool ok = p != null && (IsKnown(p) || new[] { ".pdf", ".png", ".jpg", ".jpeg", ".gif", ".bmp", ".webp" }.Contains(pe));
                    if (ok && File.Exists(p)) Send(new { type = "opened", req = Str(m, "req"), file = Stage(p) });
                    else Send(new { type = "opened", req = Str(m, "req"), error = "missing" });
                    break;
                }
                case "dirty": isDirty = m.ContainsKey("value") && (bool)m["value"]; break;
                case "quit": isDirty = false; Close(); break;
                case "ocr":   // {data: PNG of a page (base64)} -> lines/words with boxes, from the OCR built into Windows
                {
                    string req = Str(m, "req"); byte[] png = Convert.FromBase64String(Str(m, "data"));
                    new Thread(() =>
                    {
                        object res;
                        try { res = Ocr.Read(png); } catch (Exception ex) { Log("ocr: " + ex); res = new { error = (ex.InnerException ?? ex).Message }; }
                        Send(new Dictionary<string, object> { { "type", "ocr" }, { "req", req }, { "result", res } });
                    }) { IsBackground = true }.Start();
                    break;
                }
                case "newWindow": Process.Start(Application.ExecutablePath); break;
                case "title": Text = (Str(m, "doc") != null ? Str(m, "doc") + " - " : "") + AppTitle; break;
            }
        }

        string AskSave(string name, string ext)
        {
            string filter = ext == ".docx" ? "Word document|*.docx" : ext == ".txt" ? "Text|*.txt" : ext == ".png" ? "PNG image|*.png" : ext == ".jpg" ? "JPEG image|*.jpg" : "PDF file|*.pdf";
            using (var d = new SaveFileDialog { Filter = filter, InitialDirectory = lastDir, FileName = Safe(Path.GetFileNameWithoutExtension(name ?? "document")) + ext, OverwritePrompt = true, AddExtension = true })
            {
                if (d.ShowDialog(this) != DialogResult.OK) return null;
                lastDir = Path.GetDirectoryName(d.FileName);
                return d.FileName;
            }
        }

        static string Safe(string n) { foreach (var c in Path.GetInvalidFileNameChars()) n = n.Replace(c, '_'); return string.IsNullOrWhiteSpace(n) ? "document" : n; }
        static string Unique(string p)
        {
            if (!File.Exists(p)) return p;
            string dir = Path.GetDirectoryName(p), b = Path.GetFileNameWithoutExtension(p), e = Path.GetExtension(p);
            for (int i = 2; ; i++) { var q = Path.Combine(dir, b + " (" + i + ")" + e); if (!File.Exists(q)) return q; }
        }

        static bool OfficeInstalled()
        {
            foreach (var root in new[] { Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86) })
                if (File.Exists(Path.Combine(root, @"Microsoft Office\root\Office16\WINWORD.EXE")) || File.Exists(Path.Combine(root, @"Microsoft Office\Office16\WINWORD.EXE"))) return true;
            return false;
        }

        string RunConvert(string input, string output)
        {
            try
            {
                var psi = new ProcessStartInfo("powershell.exe", "-NoProfile -ExecutionPolicy Bypass -File \"" + Path.Combine(UiDir, "convert.ps1") + "\" -In \"" + input + "\" -Out \"" + output + "\"")
                { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true, StandardOutputEncoding = Encoding.UTF8 };
                // Office runs as its own COM process (not a child of PowerShell): note what was running before, so a hung one can be found
                var before = new HashSet<int>(OfficeProcs().Select(x => x.Id));
                DateTime started = DateTime.Now;
                var o = new StringBuilder(); var e = new StringBuilder();
                using (var p = Process.Start(psi))
                {
                    p.OutputDataReceived += (s, a) => { if (a.Data != null) lock (o) o.AppendLine(a.Data); };
                    p.ErrorDataReceived += (s, a) => { if (a.Data != null) lock (e) e.AppendLine(a.Data); };
                    p.BeginOutputReadLine(); p.BeginErrorReadLine();
                    if (!p.WaitForExit(120000))
                    {
                        Log("convert: timed out after 120 s");
                        KillTree(p.Id);
                        foreach (var x in OfficeProcs())   // hidden Office instance started for this conversion
                            try { if (!before.Contains(x.Id) && x.StartTime >= started.AddSeconds(-2) && x.MainWindowHandle == IntPtr.Zero) KillTree(x.Id); } catch { }
                        return "Office took too long to convert this file. Try again, or open it in Office and save it as PDF there.";
                    }
                    p.WaitForExit();   // flush the async readers
                    string so, se; lock (o) so = o.ToString(); lock (e) se = e.ToString();
                    if (p.ExitCode != 0) { Log("convert: " + so + se); return (so + " " + se).Trim(); }
                }
                return null;
            }
            catch (Exception ex) { return ex.Message; }
        }
        static IEnumerable<Process> OfficeProcs() { return new[] { "WINWORD", "EXCEL", "POWERPNT" }.SelectMany(n => { try { return Process.GetProcessesByName(n); } catch { return new Process[0]; } }).ToList(); }
        static void KillTree(int pid)
        {
            try
            {
                using (var k = Process.Start(new ProcessStartInfo("taskkill.exe", "/PID " + pid + " /T /F") { UseShellExecute = false, CreateNoWindow = true })) k.WaitForExit(10000);
            }
            catch { try { Process.GetProcessById(pid).Kill(); } catch { } }
        }
    }
}

namespace PCTools
{
    // Windows' own OCR (Windows.Media.Ocr): reads text from pages that are pictures (scans, "print as image")
    static class Ocr
    {
        // waits for a WinRT async call (runs on a background thread)
        static T Wait<T>(Windows.Foundation.IAsyncOperation<T> op)
        {
            while (op.Status == Windows.Foundation.AsyncStatus.Started) Thread.Sleep(5);
            if (op.Status != Windows.Foundation.AsyncStatus.Completed) throw new Exception("Windows OCR: " + (op.ErrorCode != null ? op.ErrorCode.Message : op.Status.ToString()));
            return op.GetResults();
        }

        public static object Read(byte[] png)
        {
            var engine = Windows.Media.Ocr.OcrEngine.TryCreateFromUserProfileLanguages()
                         ?? Windows.Media.Ocr.OcrEngine.TryCreateFromLanguage(new Windows.Globalization.Language("en-US"));
            if (engine == null) return new { error = "Windows text recognition isn't installed. Settings > Time & language > Language > English > Language options > add Optical character recognition." };
            using (var ms = new Windows.Storage.Streams.InMemoryRandomAccessStream())
            {
                var w = new Windows.Storage.Streams.DataWriter(ms);
                w.WriteBytes(png); Wait(w.StoreAsync()); w.DetachStream(); ms.Seek(0);
                var dec = Wait(Windows.Graphics.Imaging.BitmapDecoder.CreateAsync(ms));
                var bmp = Wait(dec.GetSoftwareBitmapAsync(Windows.Graphics.Imaging.BitmapPixelFormat.Bgra8, Windows.Graphics.Imaging.BitmapAlphaMode.Premultiplied));
                var r = Wait(engine.RecognizeAsync(bmp));
                var lines = new List<object>();
                foreach (var l in r.Lines)
                    lines.Add(new { text = l.Text, words = l.Words.Select(x => new { t = x.Text, x = x.BoundingRect.X, y = x.BoundingRect.Y, w = x.BoundingRect.Width, h = x.BoundingRect.Height }).ToArray() });
                return new { lang = engine.RecognizerLanguage.LanguageTag, w = dec.PixelWidth, h = dec.PixelHeight, lines = lines };
            }
        }
    }
}