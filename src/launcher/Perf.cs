// Shared by the apps that show a page (WebView2): keeps their memory and processor use low.
using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.Web.WebView2.Core;

namespace PCTools
{
    static class Perf
    {
        // After an update the page cache must go, so the new pages show. On every other start it stays: the window opens faster.
        public static async Task FreshCache(CoreWebView2 w, string pages, string data)
        {
            string stamp = Path.Combine(data, "pages.txt"), now = "";
            try { now = Directory.GetFiles(pages, "*", SearchOption.AllDirectories).Select(f => File.GetLastWriteTimeUtc(f).Ticks).DefaultIfEmpty(0).Max().ToString(); if (now == (File.Exists(stamp) ? File.ReadAllText(stamp) : null)) return; } catch { }
            try { await w.Profile.ClearBrowsingDataAsync(CoreWebView2BrowsingDataKinds.DiskCache); File.WriteAllText(stamp, now); } catch { }
        }
        // A page nobody is looking at: hand memory back to Windows. It goes on working.
        public static void Quiet(CoreWebView2 w, bool quiet)
        {
            try { if (w != null) w.MemoryUsageTargetLevel = quiet ? CoreWebView2MemoryUsageTargetLevel.Low : CoreWebView2MemoryUsageTargetLevel.Normal; } catch { }
        }
        // A hidden page that has nothing to do in the background: stop it completely. Showing it again wakes it up.
        public static async void Sleep(CoreWebView2 w) { try { if (w != null) await w.TrySuspendAsync(); } catch { } }
    }
}
