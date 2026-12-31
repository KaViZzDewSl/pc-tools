// Fix: every device Windows sees right now, straight from the device tree (SetupAPI). Takes well under a second,
// also on PCs where WMI and PowerShell take half a minute.
// Made by Yuwan Kavindu.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32;

namespace PTFix
{
    class Device
    {
        public string Id, Name, Class, Maker, Version, Date, Provider, Inf; public int Code;
        public List<string> Hardware = new List<string>(), Compatible = new List<string>();
        public IEnumerable<string> AllIds { get { return Hardware.Concat(Compatible); } }
        // a graphics card on Windows' plain picture driver works, but slowly and without a second screen
        public bool Generic { get { return Code == 0 && Class == "Display" && Id.StartsWith("PCI\\") && string.Equals(Inf, "display.inf", StringComparison.OrdinalIgnoreCase); } }
        public bool Broken { get { return Array.IndexOf(Devices.DriverCodes, Code) >= 0; } }
        // USB001 and so on: the port is the end of a USB printer's own id
        public string UsbPort { get { int i = Id.LastIndexOf("&USB", StringComparison.OrdinalIgnoreCase); return Id.StartsWith("USBPRINT\\", StringComparison.OrdinalIgnoreCase) && i > 0 ? Id.Substring(i + 1).ToUpperInvariant() : null; } }
    }

    static class Devices
    {
        public static readonly int[] DriverCodes = { 1, 3, 10, 18, 19, 28, 31, 32, 37, 39, 40, 41, 43, 48, 52 };

        [StructLayout(LayoutKind.Sequential)] struct Info { public int size; public Guid cls; public uint inst; public IntPtr res; }
        [StructLayout(LayoutKind.Sequential)] struct PropKey { public Guid id; public uint pid; }
        [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern IntPtr SetupDiGetClassDevs(IntPtr cls, string en, IntPtr wnd, int flags);
        [DllImport("setupapi.dll", SetLastError = true)] static extern bool SetupDiEnumDeviceInfo(IntPtr set, int i, ref Info d);
        [DllImport("setupapi.dll")] static extern bool SetupDiDestroyDeviceInfoList(IntPtr set);
        [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool SetupDiGetDeviceInstanceId(IntPtr set, ref Info d, StringBuilder s, int n, out int need);
        [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool SetupDiGetDeviceRegistryProperty(IntPtr set, ref Info d, int prop, out int type, byte[] buf, int n, out int need);
        [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool SetupDiGetDeviceProperty(IntPtr set, ref Info d, ref PropKey k, out uint type, byte[] buf, int n, out int need, int flags);
        [DllImport("cfgmgr32.dll")] static extern int CM_Get_DevNode_Status(out uint status, out uint problem, uint inst, int flags);

        static string[] Reg(IntPtr set, ref Info d, int prop)
        {
            int t, need; var b = new byte[8192]; if (!SetupDiGetDeviceRegistryProperty(set, ref d, prop, out t, b, b.Length, out need)) return new string[0];
            return Encoding.Unicode.GetString(b, 0, Math.Min(need, b.Length)).Split(new[] { '\0' }, StringSplitOptions.RemoveEmptyEntries);
        }
        static string First(string[] a) { return a.Length > 0 ? a[0].Trim() : null; }

        public static List<Device> All()
        {
            var list = new List<Device>(); IntPtr set = SetupDiGetClassDevs(IntPtr.Zero, null, IntPtr.Zero, 2 | 4);   // present, all classes
            if (set == (IntPtr)(-1)) throw new Exception("Windows didn't give the list of devices.");
            try
            {
                var bus = new PropKey { id = new Guid("540b947e-8b40-45bc-a8a2-6a0b894cbda2"), pid = 4 };   // the name the device gives itself
                var d = new Info(); d.size = Marshal.SizeOf(typeof(Info));
                for (int i = 0; SetupDiEnumDeviceInfo(set, i, ref d); i++)
                {
                    var sb = new StringBuilder(1024); int need; if (!SetupDiGetDeviceInstanceId(set, ref d, sb, sb.Capacity, out need)) continue;
                    var v = new Device { Id = sb.ToString(), Class = First(Reg(set, ref d, 7)) ?? "", Maker = First(Reg(set, ref d, 0xB)) };
                    v.Hardware.AddRange(Reg(set, ref d, 1)); v.Compatible.AddRange(Reg(set, ref d, 2));
                    uint st, pr; if (CM_Get_DevNode_Status(out st, out pr, d.inst, 0) == 0 && (st & 0x400) != 0) v.Code = (int)pr;
                    v.Name = First(Reg(set, ref d, 0xC)) ?? First(Reg(set, ref d, 0));
                    if (v.Code != 0 || v.Name == null)
                    {
                        uint t; var b = new byte[1024]; if (SetupDiGetDeviceProperty(set, ref d, ref bus, out t, b, b.Length, out need, 0)) { string own = Encoding.Unicode.GetString(b, 0, need).Trim('\0', ' '); if (own.Length > 1) v.Name = own; }
                    }
                    string key = First(Reg(set, ref d, 9));
                    if (key != null) try { using (var k = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Class\" + key))
                        if (k != null) { v.Version = k.GetValue("DriverVersion") as string; v.Date = k.GetValue("DriverDate") as string; v.Provider = k.GetValue("ProviderName") as string; v.Inf = k.GetValue("InfPath") as string; } } catch (System.Security.SecurityException) { }   // a few system devices keep theirs closed
                    if (string.IsNullOrEmpty(v.Name)) v.Name = Ids.Guess(v);
                    list.Add(v);
                }
            }
            finally { SetupDiDestroyDeviceInfoList(set); }
            return list;
        }
        public static Device Find(string id) { return All().FirstOrDefault(d => string.Equals(d.Id, id, StringComparison.OrdinalIgnoreCase)); }

        public static string Why(Device d)
        {
            if (d.Generic) return "Running on Windows' plain display driver, so it's slow and may not find a second screen.";
            switch (d.Code)
            {
                case 28: return "No driver is installed.";
                case 1: case 18: return "The driver has to be installed again.";
                case 3: return "The driver is damaged, or memory ran out.";
                case 10: return "The device can't start.";
                case 14: return "Waiting for a restart.";
                case 22: return "Turned off in Windows.";
                case 43: return "The device reported a fault and Windows stopped it.";
                case 48: return "Windows blocked the driver because it's known to cause trouble.";
                case 52: return "The driver isn't signed, so Windows won't load it.";
                default: return "The driver isn't working (code " + d.Code + ").";
            }
        }
        public static string Kind(Device d)
        {
            switch ((d.Class ?? "").ToUpperInvariant())
            {
                case "DISPLAY": return "Graphics"; case "NET": return "Network"; case "MEDIA": case "AUDIOENDPOINT": return "Sound"; case "CAMERA": case "IMAGE": return "Camera or scanner";
                case "BLUETOOTH": return "Bluetooth"; case "PRINTER": case "PRINTQUEUE": return "Printer"; case "HDC": case "SCSIADAPTER": case "DISKDRIVE": return "Storage"; case "USB": case "USBDEVICE": return "USB";
                case "SYSTEM": return "Chipset"; case "FIRMWARE": return "Firmware"; case "BIOMETRIC": return "Fingerprint and face"; case "KEYBOARD": case "MOUSE": case "HIDCLASS": return "Keyboard and mouse"; case "MONITOR": return "Monitor"; case "PORTS": return "Serial port";
            }
            if (d.Id.StartsWith("USBPRINT\\", StringComparison.OrdinalIgnoreCase)) return "Printer";
            return d.Id.StartsWith("USB\\", StringComparison.OrdinalIgnoreCase) ? "USB" : "Other";
        }
    }

    static class Ids
    {
        static readonly Dictionary<string, string> Makers = new Dictionary<string, string> {
            { "8086", "Intel" }, { "8087", "Intel" }, { "10DE", "NVIDIA" }, { "0955", "NVIDIA" }, { "1002", "AMD" }, { "1022", "AMD" }, { "10EC", "Realtek" }, { "0BDA", "Realtek" }, { "14C3", "MediaTek" }, { "0E8D", "MediaTek" }, { "14E4", "Broadcom" }, { "0A5C", "Broadcom" },
            { "168C", "Qualcomm" }, { "17CB", "Qualcomm" }, { "0CF3", "Qualcomm" }, { "1969", "Qualcomm" }, { "05C6", "Qualcomm" }, { "1B21", "ASMedia" }, { "174C", "ASMedia" }, { "0B95", "ASIX" }, { "1A86", "WCH" }, { "0403", "FTDI" }, { "10C4", "Silicon Labs" }, { "067B", "Prolific" },
            { "04A9", "Canon" }, { "04B8", "Epson" }, { "03F0", "HP" }, { "04F9", "Brother" }, { "04E8", "Samsung" }, { "0482", "Kyocera" }, { "05CA", "Ricoh" }, { "0924", "Xerox" }, { "0A5F", "Zebra" }, { "2D84", "Pantum" }, { "232B", "Pantum" }, { "04DA", "Panasonic" }, { "0519", "Star" },
            { "17EF", "Lenovo" }, { "413C", "Dell" }, { "1028", "Dell" }, { "046D", "Logitech" }, { "045E", "Microsoft" }, { "17E9", "DisplayLink" }, { "2357", "TP-Link" }, { "2001", "D-Link" }, { "06CB", "Synaptics" }, { "27C6", "Goodix" }, { "04F3", "Elan" }, { "144D", "Samsung" }, { "15B7", "SanDisk" }, { "1217", "O2 Micro" } };
        static string Part(string id, string tag, int n) { int i = id.IndexOf(tag, StringComparison.OrdinalIgnoreCase); return i >= 0 && id.Length >= i + tag.Length + n ? id.Substring(i + tag.Length, n).ToUpperInvariant() : null; }
        public static string Maker(Device d) { string id = d.Hardware.FirstOrDefault() ?? d.Id, v = Part(id, "VEN_", 4) ?? Part(id, "VID_", 4), m; return v != null && Makers.TryGetValue(v, out m) ? m : null; }
        public static string Guess(Device d) { string m = Maker(d); return m != null ? m + " device" : "Unknown device"; }

        // what to ask the catalogue for, the most exact id first
        public static List<string> Queries(Device d)
        {
            var q = new List<string>();
            foreach (string h in d.Hardware)
            {
                string x = System.Text.RegularExpressions.Regex.Replace(h, @"&REV_[0-9A-F]+", "", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
                if (x.IndexOf("&CC_", StringComparison.OrdinalIgnoreCase) > 0 || x.StartsWith("USB\\Class", StringComparison.OrdinalIgnoreCase) || x.StartsWith("SWD\\") || x.StartsWith("ROOT\\", StringComparison.OrdinalIgnoreCase)) continue;
                if (!q.Contains(x, StringComparer.OrdinalIgnoreCase)) q.Add(x);
            }
            return q.Take(4).ToList();
        }

        // Windows names a printer: maker + model, first 20 letters, spaces as _, then a CRC-16 of the whole name
        public static string PrinterId(string maker, string model)
        {
            string all = maker + model; ushort c = 0; foreach (byte b in Encoding.GetEncoding(28591).GetBytes(all)) { c ^= b; for (int i = 0; i < 8; i++) c = (ushort)((c & 1) != 0 ? (c >> 1) ^ 0xA001 : c >> 1); }
            return (all.Length > 20 ? all.Substring(0, 20) : all).Replace(' ', '_') + c.ToString("X4");
        }
    }
}
