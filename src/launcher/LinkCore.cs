// Link - what the PC service, the installer and Remote share: encryption, signing, the web calls.
// A report is encrypted on the PC with IT's public key. Only Remote holds the private key, so the Google Sheet
// in the middle stores text nobody can read. Commands go the other way: signed by Remote, checked by the PC.
// Made by Yuwan Kavindu.
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Web.Script.Serialization;

namespace PCToolsLink
{
    static class Core
    {
        public static readonly JavaScriptSerializer Json = new JavaScriptSerializer { MaxJsonLength = int.MaxValue, RecursionLimit = 60 };
        public static Dictionary<string, object> Parse(string s) { try { return Json.DeserializeObject(s) as Dictionary<string, object>; } catch { return null; } }
        public static object Get(IDictionary<string, object> d, string k) { object v; return d != null && d.TryGetValue(k, out v) ? v : null; }
        public static string Str(IDictionary<string, object> d, string k) { var v = Get(d, k); return v == null ? "" : v.ToString(); }
        public static Dictionary<string, object> Obj(IDictionary<string, object> d, string k) { return Get(d, k) as Dictionary<string, object>; }
        public static object[] Arr(IDictionary<string, object> d, string k) { return Get(d, k) as object[] ?? new object[0]; }
        public static long Num(IDictionary<string, object> d, string k) { try { return Convert.ToInt64(Get(d, k)); } catch { return 0; } }

        public static long NowMs() { return (long)(DateTime.UtcNow - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalMilliseconds; }

        public static byte[] RandomBytes(int n) { var b = new byte[n]; using (var r = new RNGCryptoServiceProvider()) r.GetBytes(b); return b; }
        public static string RandomText(int n)   // letters and digits that can't be mixed up; no modulo bias
        {
            const string set = "ABCDEFGHJKLMNPQRSTUVWXYZabcdefghijkmnpqrstuvwxyz23456789"; var sb = new StringBuilder();
            while (sb.Length < n) foreach (var b in RandomBytes(n)) if (b < set.Length * 4 && sb.Length < n) sb.Append(set[b % set.Length]);
            return sb.ToString();
        }
        public static string Sha(string s) { using (var h = SHA256.Create()) return BitConverter.ToString(h.ComputeHash(Encoding.UTF8.GetBytes(s))).Replace("-", "").ToLowerInvariant(); }

        static RSACryptoServiceProvider Rsa(string xml)
        {
            var p = new CspParameters(24) { Flags = CspProviderFlags.CreateEphemeralKey };
            var r = new RSACryptoServiceProvider(p); r.FromXmlString(xml); return r;
        }
        public static string NewKey() { using (var r = new RSACryptoServiceProvider(3072, new CspParameters(24) { Flags = CspProviderFlags.CreateEphemeralKey })) return r.ToXmlString(true); }
        public static string PublicOf(string priv) { using (var r = Rsa(priv)) return r.ToXmlString(false); }

        static bool Same(byte[] a, byte[] b) { if (a.Length != b.Length) return false; int d = 0; for (int i = 0; i < a.Length; i++) d |= a[i] ^ b[i]; return d == 0; }
        static byte[] Part(byte[] b, int from, int len) { var o = new byte[len]; Buffer.BlockCopy(b, from, o, 0, len); return o; }

        // gzip, AES-256-CBC, HMAC-SHA256 over everything; the two keys travel RSA-encrypted
        public static string Seal(string text, string pub)
        {
            byte[] plain;
            using (var ms = new MemoryStream()) { using (var z = new GZipStream(ms, CompressionLevel.Optimal, true)) { var t = Encoding.UTF8.GetBytes(text); z.Write(t, 0, t.Length); } plain = ms.ToArray(); }
            var keys = RandomBytes(64); byte[] wrapped; using (var r = Rsa(pub)) wrapped = r.Encrypt(keys, true);
            using (var a = new AesCryptoServiceProvider { KeySize = 256, Key = Part(keys, 0, 32), Mode = CipherMode.CBC, Padding = PaddingMode.PKCS7 })
            using (var o = new MemoryStream())
            {
                a.GenerateIV(); byte[] ct; using (var e = a.CreateEncryptor()) ct = e.TransformFinalBlock(plain, 0, plain.Length);
                o.WriteByte(1); o.WriteByte((byte)(wrapped.Length >> 8)); o.WriteByte((byte)wrapped.Length);
                o.Write(wrapped, 0, wrapped.Length); o.Write(a.IV, 0, 16); o.Write(ct, 0, ct.Length);
                byte[] tag; using (var h = new HMACSHA256(Part(keys, 32, 32))) tag = h.ComputeHash(o.ToArray());
                o.Write(tag, 0, 32); return Convert.ToBase64String(o.ToArray());
            }
        }
        public static string Open(string sealedText, string priv)
        {
            var b = Convert.FromBase64String(sealedText); if (b.Length < 100 || b[0] != 1) throw new CryptographicException("unknown format");
            int w = (b[1] << 8) | b[2]; int ctAt = 3 + w + 16, ctLen = b.Length - 32 - ctAt; if (ctLen <= 0) throw new CryptographicException("too short");
            byte[] keys; using (var r = Rsa(priv)) keys = r.Decrypt(Part(b, 3, w), true);
            byte[] tag; using (var h = new HMACSHA256(Part(keys, 32, 32))) tag = h.ComputeHash(b, 0, b.Length - 32);
            if (!Same(tag, Part(b, b.Length - 32, 32))) throw new CryptographicException("changed on the way");
            using (var a = new AesCryptoServiceProvider { KeySize = 256, Key = Part(keys, 0, 32), IV = Part(b, 3 + w, 16), Mode = CipherMode.CBC, Padding = PaddingMode.PKCS7 })
            using (var d = a.CreateDecryptor())
            using (var z = new GZipStream(new MemoryStream(d.TransformFinalBlock(b, ctAt, ctLen)), CompressionMode.Decompress))
            using (var o = new MemoryStream()) { z.CopyTo(o); return Encoding.UTF8.GetString(o.ToArray()); }
        }
        public static string Sign(string text, string priv) { using (var r = Rsa(priv)) return Convert.ToBase64String(r.SignData(Encoding.UTF8.GetBytes(text), "SHA256")); }
        public static bool Verify(string text, string sig, string pub) { try { using (var r = Rsa(pub)) return r.VerifyData(Encoding.UTF8.GetBytes(text), "SHA256", Convert.FromBase64String(sig)); } catch { return false; } }

        // a file only someone with the passphrase can open (the console's key backup)
        public static string LockWith(string text, string pass)
        {
            var salt = RandomBytes(16); byte[] k; using (var p = new Rfc2898DeriveBytes(pass, salt, 300000, HashAlgorithmName.SHA256)) k = p.GetBytes(64);
            using (var a = new AesCryptoServiceProvider { KeySize = 256, Key = Part(k, 0, 32) })
            using (var o = new MemoryStream())
            {
                a.GenerateIV(); var t = Encoding.UTF8.GetBytes(text); byte[] ct; using (var e = a.CreateEncryptor()) ct = e.TransformFinalBlock(t, 0, t.Length);
                o.Write(salt, 0, 16); o.Write(a.IV, 0, 16); o.Write(ct, 0, ct.Length); byte[] tag; using (var h = new HMACSHA256(Part(k, 32, 32))) tag = h.ComputeHash(o.ToArray());
                o.Write(tag, 0, 32); return "DGREMOTE1:" + Convert.ToBase64String(o.ToArray());
            }
        }
        public static string UnlockWith(string file, string pass)   // null = wrong passphrase or not one of our files
        {
            try
            {
                if (!file.StartsWith("DGREMOTE1:")) return null; var b = Convert.FromBase64String(file.Substring(10).Trim());
                byte[] k; using (var p = new Rfc2898DeriveBytes(pass, Part(b, 0, 16), 300000, HashAlgorithmName.SHA256)) k = p.GetBytes(64);
                byte[] tag; using (var h = new HMACSHA256(Part(k, 32, 32))) tag = h.ComputeHash(b, 0, b.Length - 32); if (!Same(tag, Part(b, b.Length - 32, 32))) return null;
                using (var a = new AesCryptoServiceProvider { KeySize = 256, Key = Part(k, 0, 32), IV = Part(b, 16, 16) }) using (var d = a.CreateDecryptor()) return Encoding.UTF8.GetString(d.TransformFinalBlock(b, 32, b.Length - 64));
            }
            catch { return null; }
        }

        // reports only ever travel over https (http is for tests on this machine)
        public static bool GoodUrl(string url) { Uri u; return Uri.TryCreate(url, UriKind.Absolute, out u) && (u.Scheme == "https" || (u.Scheme == "http" && u.Host == "127.0.0.1")); }
        public static Dictionary<string, object> Post(string url, object body, int timeout = 45000)
        {
            if (!GoodUrl(url)) throw new Exception("The backend address must start with https://");
            ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12 | (SecurityProtocolType)12288;
            var data = Encoding.UTF8.GetBytes(Json.Serialize(body));
            var q = (HttpWebRequest)WebRequest.Create(url); q.Method = "POST"; q.ContentType = "text/plain;charset=utf-8"; q.Timeout = q.ReadWriteTimeout = timeout; q.UserAgent = "PCToolsLink"; q.ContentLength = data.Length;
            q.ServicePoint.Expect100Continue = false; q.KeepAlive = false;
            using (var s = q.GetRequestStream()) s.Write(data, 0, data.Length);
            using (var r = q.GetResponse()) using (var t = new StreamReader(r.GetResponseStream(), Encoding.UTF8))
            {
                var o = Parse(t.ReadToEnd()); if (o == null) throw new Exception("The backend answered with a page, not data. Check that the web app is deployed for Anyone.");
                return o;
            }
        }
    }
}
