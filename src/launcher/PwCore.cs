// Passwords - the vault: storage, encryption, verification codes, password checks, import and site matching.
// The vault file is encrypted with the signed-in Windows account (DPAPI, the same protection browsers use for saved
// passwords). A recovery copy encrypted with the user's recovery key sits in Documents so a password reset or a
// reinstall (Documents is backed up) doesn't lose anything.
// Made by Yuwan Kavindu.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Web.Script.Serialization;

namespace PCTools
{
    class PwEntry
    {
        public string Id { get; set; }
        public string Title { get; set; }
        public string Url { get; set; }
        public string Username { get; set; }
        public string Password { get; set; }
        public string Notes { get; set; }
        public string Totp { get; set; }          // setup key (base32) or otpauth:// link
        public long Created { get; set; }
        public long Updated { get; set; }
        public long Deleted { get; set; }         // 0 = not deleted; else unix ms (Recently Deleted keeps 30 days)
    }

    class PwData
    {
        public List<PwEntry> Items { get; set; }
        public string RecoveryKey { get; set; }
        public int AutoLock { get; set; }         // minutes
        public PwData() { Items = new List<PwEntry>(); AutoLock = 5; }
    }

    static class Vault
    {
        public static readonly string Dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Passwords");
        public static string FilePath { get { return Path.Combine(Dir, "vault.dat"); } }
        public static string RecoveryPath { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Passwords", "Recovery copy.ptpw"); } }
        static readonly byte[] Entropy = Encoding.UTF8.GetBytes("Passwords vault v1");
        static JavaScriptSerializer Js() { return new JavaScriptSerializer { MaxJsonLength = int.MaxValue }; }

        public static bool Exists { get { return File.Exists(FilePath); } }
        public static bool RecoveryExists { get { return File.Exists(RecoveryPath); } }

        public static PwData Load(string path = null)
        {
            byte[] raw = ProtectedData.Unprotect(File.ReadAllBytes(path ?? FilePath), Entropy, DataProtectionScope.CurrentUser);
            try { return Fix(Js().Deserialize<PwData>(Encoding.UTF8.GetString(raw))); }
            finally { Array.Clear(raw, 0, raw.Length); }
        }

        public static void Save(PwData d, string path = null)
        {
            path = path ?? FilePath;
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            byte[] raw = Encoding.UTF8.GetBytes(Js().Serialize(d));
            byte[] enc = ProtectedData.Protect(raw, Entropy, DataProtectionScope.CurrentUser);
            Array.Clear(raw, 0, raw.Length);
            string tmp = path + ".tmp";
            File.WriteAllBytes(tmp, enc);
            if (File.Exists(path)) File.Replace(tmp, path, path + ".bak", true); else File.Move(tmp, path);
        }

        static PwData Fix(PwData d)
        {
            if (d == null) d = new PwData();
            if (d.Items == null) d.Items = new List<PwEntry>();
            if (d.AutoLock <= 0) d.AutoLock = 5;
            long cut = Now() - 30L * 24 * 3600 * 1000;
            d.Items.RemoveAll(e => e.Deleted > 0 && e.Deleted < cut);   // Recently Deleted empties itself after 30 days
            return d;
        }

        public static long Now() { return (long)(DateTime.UtcNow - new DateTime(1970, 1, 1)).TotalMilliseconds; }

        // ---------- password-protected file (recovery copy, backups): "PTPW1" | salt | iv | AES-256-CBC | HMAC-SHA256 ----------
        public static byte[] Seal(PwData d, string secret)
        {
            byte[] raw = Encoding.UTF8.GetBytes(Js().Serialize(d));
            byte[] salt = Rand(16), iv = Rand(16), key = Kdf(secret, salt), ct;
            using (var aes = Aes.Create())
            {
                aes.Key = key.Take(32).ToArray(); aes.IV = iv;
                using (var e = aes.CreateEncryptor()) ct = e.TransformFinalBlock(raw, 0, raw.Length);
            }
            Array.Clear(raw, 0, raw.Length);
            byte[] body = Cat(Encoding.ASCII.GetBytes("PTPW1"), salt, iv, ct), mac;
            using (var h = new HMACSHA256(key.Skip(32).ToArray())) mac = h.ComputeHash(body);
            return Cat(body, mac);
        }

        public static PwData Open(byte[] file, string secret)
        {
            if (file.Length < 5 + 16 + 16 + 16 + 32 || Encoding.ASCII.GetString(file, 0, 5) != "PTPW1") throw new InvalidDataException("This isn't a Passwords file.");
            byte[] salt = file.Skip(5).Take(16).ToArray(), iv = file.Skip(21).Take(16).ToArray(), key = Kdf(secret, salt);
            byte[] body = file.Take(file.Length - 32).ToArray(), mac = file.Skip(file.Length - 32).ToArray(), check;
            using (var h = new HMACSHA256(key.Skip(32).ToArray())) check = h.ComputeHash(body);
            int diff = 0; for (int i = 0; i < 32; i++) diff |= mac[i] ^ check[i];
            if (diff != 0) throw new CryptographicException("Wrong key or password.");
            byte[] raw;
            using (var aes = Aes.Create())
            {
                aes.Key = key.Take(32).ToArray(); aes.IV = iv;
                using (var dcr = aes.CreateDecryptor()) raw = dcr.TransformFinalBlock(body, 37, body.Length - 37);
            }
            try { return Fix(Js().Deserialize<PwData>(Encoding.UTF8.GetString(raw))); }
            finally { Array.Clear(raw, 0, raw.Length); }
        }

        static byte[] Kdf(string secret, byte[] salt)
        {
            using (var k = new Rfc2898DeriveBytes(Encoding.UTF8.GetBytes(secret ?? ""), salt, 310000, HashAlgorithmName.SHA256)) return k.GetBytes(64);
        }
        public static byte[] Rand(int n) { var b = new byte[n]; using (var r = RandomNumberGenerator.Create()) r.GetBytes(b); return b; }
        static byte[] Cat(params byte[][] parts) { var o = new byte[parts.Sum(p => p.Length)]; int i = 0; foreach (var p in parts) { Buffer.BlockCopy(p, 0, o, i, p.Length); i += p.Length; } return o; }

        // recovery key: 25 letters/digits in 5 groups, e.g. K7Q2M-9XWRT-...  (no 0/O/1/I to avoid mix-ups)
        public static string NewRecoveryKey()
        {
            const string A = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";
            var b = Rand(25); var s = new StringBuilder();
            for (int i = 0; i < 25; i++) { if (i > 0 && i % 5 == 0) s.Append('-'); s.Append(A[b[i] % A.Length]); }
            return s.ToString();
        }
        // typed keys may have spaces, dashes or lower case
        public static string RecoverySecret(string key) { return "recovery:" + new string((key ?? "").ToUpperInvariant().Where(char.IsLetterOrDigit).ToArray()); }
    }

    static class PwTools
    {
        // ---------- verification codes (TOTP, RFC 6238) ----------
        public static string Code(string setup, long unixSeconds, out int remain)
        {
            remain = 0;
            if (string.IsNullOrWhiteSpace(setup)) return null;
            string secret = setup.Trim(); int digits = 6, period = 30; string algo = "SHA1";
            if (secret.StartsWith("otpauth://", StringComparison.OrdinalIgnoreCase))
            {
                // a broken link (bad characters, repeated parameters) means "no code", never an exception
                Uri uri; if (!Uri.TryCreate(secret, UriKind.Absolute, out uri)) return null;
                var q = new Dictionary<string, string>();
                try
                {
                    foreach (var p in uri.Query.TrimStart('?').Split('&').Select(x => x.Split(new[] { '=' }, 2)).Where(x => x.Length == 2))
                    {
                        string k = p[0].ToLowerInvariant(); if (!q.ContainsKey(k)) q[k] = Uri.UnescapeDataString(p[1]);
                    }
                }
                catch { return null; }
                if (!q.TryGetValue("secret", out secret)) return null;
                string v; if (q.TryGetValue("digits", out v)) int.TryParse(v, out digits); if (q.TryGetValue("period", out v)) int.TryParse(v, out period); if (q.TryGetValue("algorithm", out v)) algo = v.ToUpperInvariant();
            }
            byte[] key = Base32(secret); if (key == null || key.Length == 0) return null;
            if (period <= 0) period = 30; if (digits < 6 || digits > 8) digits = 6;
            long counter = unixSeconds / period; remain = (int)(period - unixSeconds % period);
            byte[] msg = BitConverter.GetBytes(counter); if (BitConverter.IsLittleEndian) Array.Reverse(msg);
            HMAC h = algo == "SHA256" ? (HMAC)new HMACSHA256(key) : algo == "SHA512" ? (HMAC)new HMACSHA512(key) : new HMACSHA1(key);
            byte[] hash; using (h) hash = h.ComputeHash(msg);
            int o = hash[hash.Length - 1] & 0xF;
            int bin = ((hash[o] & 0x7F) << 24) | (hash[o + 1] << 16) | (hash[o + 2] << 8) | hash[o + 3];
            return (bin % (int)Math.Pow(10, digits)).ToString().PadLeft(digits, '0');
        }
        public static byte[] Base32(string s)
        {
            s = new string((s ?? "").ToUpperInvariant().Where(c => c != ' ' && c != '-' && c != '=').ToArray());
            const string A = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";
            var o = new List<byte>(); int buf = 0, bits = 0;
            foreach (char c in s) { int v = A.IndexOf(c); if (v < 0) return null; buf = (buf << 5) | v; bits += 5; if (bits >= 8) { o.Add((byte)(buf >> (bits - 8))); bits -= 8; } }
            return o.ToArray();
        }

        // ---------- password strength: 0 weak, 1 fair, 2 strong ----------
        static readonly HashSet<string> Common = new HashSet<string>(StringComparer.OrdinalIgnoreCase) {
            "123456","123456789","12345678","password","qwerty","123123","111111","abc123","password1","1234567","12345","1234567890","000000","iloveyou","admin","welcome","letmein","monkey","dragon","sunshine","princess","football","qwerty123","1q2w3e4r","zaq12wsx","passw0rd","Password@123","Admin@123","Welcome@123","srilanka","colombo","default" };
        public static int Strength(string p)
        {
            if (string.IsNullOrEmpty(p)) return -1;
            if (Common.Contains(p) || p.Distinct().Count() <= 3) return 0;
            int pool = 0;
            if (p.Any(char.IsLower)) pool += 26; if (p.Any(char.IsUpper)) pool += 26; if (p.Any(char.IsDigit)) pool += 10; if (p.Any(c => !char.IsLetterOrDigit(c))) pool += 33;
            double per = Math.Log(Math.Max(pool, 10), 2), bits = p.Length * per;
            string low = p.ToLowerInvariant();
            // a known word or a year is guessed as one unit, not letter by letter
            foreach (var w in Common) if (w.Length >= 5 && low.Contains(w.ToLowerInvariant())) bits -= w.Length * per - 10;
            foreach (System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(p, "(19|20)\\d\\d")) bits -= 4 * per - 7;
            return bits < 45 ? 0 : bits < 70 ? 1 : 2;
        }

        // ---------- matching a page to saved logins ----------
        public static string Host(string url)
        {
            if (string.IsNullOrWhiteSpace(url)) return null;
            url = url.Trim();
            if (!url.Contains("://")) url = "https://" + url;
            Uri u; if (!Uri.TryCreate(url, UriKind.Absolute, out u) || string.IsNullOrEmpty(u.Host) || !u.Host.Contains('.')) return null;
            string h = u.Host.ToLowerInvariant(); return h.StartsWith("www.") ? h.Substring(4) : h;
        }
        // "accounts.google.com" -> "google.com", "portal.ird.gov.lk" -> "ird.gov.lk"
        // hosting services where every customer gets their own subdomain (alice.github.io and bob.github.io are different sites)
        static readonly string[] SharedHosts = {
            "github.io", "githubusercontent.com", "gitlab.io", "pages.dev", "workers.dev", "web.app", "firebaseapp.com", "appspot.com", "azurewebsites.net",
            "azurestaticapps.net", "azureedge.net", "cloudapp.net", "cloudapp.azure.com", "trafficmanager.net", "blob.core.windows.net", "sharepoint.com",
            "netlify.app", "netlify.com", "vercel.app", "now.sh", "herokuapp.com", "blogspot.com", "cloudfront.net", "amazonaws.com",
            "elasticbeanstalk.com", "onrender.com", "fly.dev", "railway.app", "glitch.me", "repl.co", "replit.app", "surge.sh", "bitbucket.io",
            "myshopify.com", "wixsite.com", "webflow.io", "notion.site", "ngrok.io", "ngrok-free.app", "duckdns.org", "on.aws" };

        // "accounts.google.com" -> "google.com", "portal.ird.gov.lk" -> "ird.gov.lk", "alice.github.io" -> "alice.github.io"
        public static string Site(string url)
        {
            string h = Host(url); if (h == null) return null;
            foreach (var s in SharedHosts)
                if (h == s || h.EndsWith("." + s, StringComparison.Ordinal)) return h;   // the full host is the site
            var p = h.Split('.'); if (p.Length <= 2) return h;
            string sld = p[p.Length - 2];
            bool two = p[p.Length - 1].Length == 2 && new[] { "co", "com", "org", "net", "ac", "gov", "edu", "ltd", "plc", "sch", "nic" }.Contains(sld);
            return string.Join(".", p.Skip(p.Length - (two ? 3 : 2)));
        }
        // isBrowser: in a browser only the page address counts; if it can't be read, nothing matches (a page title can say anything)
        public static bool Matches(PwEntry e, string pageUrl, string windowTitle, bool isBrowser = false)
        {
            if (e.Deleted > 0) return false;
            string site = Site(pageUrl);
            if (site != null) return Site(e.Url) == site;
            if (isBrowser) return false;
            // desktop apps: the saved title appears in the window title (e.g. "AnyDesk", "Outlook")
            return !string.IsNullOrWhiteSpace(e.Title) && !string.IsNullOrEmpty(windowTitle) && e.Title.Trim().Length >= 3
                   && windowTitle.IndexOf(e.Title.Trim(), StringComparison.OrdinalIgnoreCase) >= 0;
        }

        // ---------- CSV import (Chrome, Edge, Google, Firefox, Bitwarden, 1Password, Safari exports) ----------
        public static List<PwEntry> ParseCsv(string text)
        {
            var rows = CsvRows(text); var o = new List<PwEntry>();
            if (rows.Count < 2) return o;
            var head = rows[0].Select(h => h.Trim().ToLowerInvariant()).ToList();
            Func<string[], int> col = names => { foreach (var n in names) { int i = head.IndexOf(n); if (i >= 0) return i; } return -1; };
            int cName = col(new[] { "name", "title", "login_name" }), cUrl = col(new[] { "url", "login_uri", "website", "web site", "origin_url" }),
                cUser = col(new[] { "username", "login_username", "user name", "email", "login" }), cPass = col(new[] { "password", "login_password" }),
                cNote = col(new[] { "note", "notes", "extra", "comments" }), cTotp = col(new[] { "totp", "login_totp", "otpauth", "otp" });
            if (cPass < 0) throw new InvalidDataException("No password column found. Export the passwords as CSV from the browser and pick that file.");
            Func<List<string>, int, string> get = (r, i) => i >= 0 && i < r.Count ? r[i].Trim() : "";
            foreach (var r in rows.Skip(1))
            {
                string pass = get(r, cPass); if (pass == "" && get(r, cUser) == "") continue;
                string url = get(r, cUrl), name = get(r, cName);
                if (name == "") name = Site(url) ?? url;
                o.Add(new PwEntry { Id = Guid.NewGuid().ToString("N"), Title = name, Url = url, Username = get(r, cUser), Password = pass, Notes = get(r, cNote), Totp = get(r, cTotp), Created = Vault.Now(), Updated = Vault.Now() });
            }
            return o;
        }
        static List<List<string>> CsvRows(string t)
        {
            var rows = new List<List<string>>(); var row = new List<string>(); var cell = new StringBuilder(); bool q = false;
            t = (t ?? "").TrimStart('﻿');
            for (int i = 0; i < t.Length; i++)
            {
                char c = t[i];
                if (q) { if (c == '"') { if (i + 1 < t.Length && t[i + 1] == '"') { cell.Append('"'); i++; } else q = false; } else cell.Append(c); }
                else if (c == '"') q = true;
                else if (c == ',') { row.Add(cell.ToString()); cell.Clear(); }
                else if (c == '\n' || c == '\r') { if (c == '\r' && i + 1 < t.Length && t[i + 1] == '\n') i++; row.Add(cell.ToString()); cell.Clear(); if (row.Any(x => x != "")) rows.Add(row); row = new List<string>(); }
                else cell.Append(c);
            }
            row.Add(cell.ToString()); if (row.Any(x => x != "")) rows.Add(row);
            return rows;
        }
        public static string ToCsv(IEnumerable<PwEntry> items)
        {
            Func<string, string> f = s => "\"" + (s ?? "").Replace("\"", "\"\"") + "\"";
            var sb = new StringBuilder("name,url,username,password,note,totp\r\n");
            foreach (var e in items) sb.Append(string.Join(",", new[] { f(e.Title), f(e.Url), f(e.Username), f(e.Password), f(e.Notes), f(e.Totp) })).Append("\r\n");
            return sb.ToString();
        }
    }
}
