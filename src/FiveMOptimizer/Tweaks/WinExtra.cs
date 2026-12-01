using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using FiveMOptimizer.Core;
using Microsoft.Win32;

namespace FiveMOptimizer.Tweaks
{
    /// <summary>refresh rate ของจอ (ChangeDisplaySettingsEx) — ตั้งเป็นค่าสูงสุดที่จอรองรับที่ความละเอียดปัจจุบัน</summary>
    public static class Display
    {
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct DEVMODE
        {
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string dmDeviceName;
            public short dmSpecVersion, dmDriverVersion, dmSize, dmDriverExtra;
            public int dmFields;
            public int dmPositionX, dmPositionY, dmDisplayOrientation, dmDisplayFixedOutput;
            public short dmColor, dmDuplex, dmYResolution, dmTTOption, dmCollate;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string dmFormName;
            public short dmLogPixels;
            public int dmBitsPerPel, dmPelsWidth, dmPelsHeight, dmDisplayFlags, dmDisplayFrequency;
            public int dmICMMethod, dmICMIntent, dmMediaType, dmDitherType, dmReserved1, dmReserved2, dmPanningWidth, dmPanningHeight;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct DISPLAY_DEVICE
        {
            public int cb;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string DeviceName;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceString;
            public int StateFlags;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceID;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceKey;
        }

        [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern bool EnumDisplayDevices(string device, int devNum, ref DISPLAY_DEVICE dd, int flags);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern bool EnumDisplaySettings(string device, int modeNum, ref DEVMODE dm);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int ChangeDisplaySettingsEx(string device, ref DEVMODE dm, IntPtr hwnd, int flags, IntPtr param);

        private const int ENUM_CURRENT_SETTINGS = -1, CDS_UPDATEREGISTRY = 1, CDS_TEST = 2, DISP_CHANGE_SUCCESSFUL = 0;
        private const int DM_BITSPERPEL = 0x40000, DM_PELSWIDTH = 0x80000, DM_PELSHEIGHT = 0x100000, DM_DISPLAYFREQUENCY = 0x400000, DM_INTERLACED = 2;
        private static readonly Regex DevRx = new Regex(@"^\\\\\.\\DISPLAY\d{1,2}$");

        public sealed class Screen { public string Device, Name, Monitor = "", MonitorYear = "", MonitorKey = ""; public int Width, Height, Bpp, Hz, MaxHz; }

        private const int EDD_GET_DEVICE_INTERFACE_NAME = 1;

        /// <summary>ชื่อรุ่นจอจาก EDID (WmiMonitorID) — key = "MSI3BC8#7&1aaa217d&0&UID260" (ตรงกับ DeviceID ของ EnumDisplayDevices)</summary>
        private static Dictionary<string, (string name, string year)> MonitorNames()
        {
            var d = new Dictionary<string, (string, string)>(StringComparer.OrdinalIgnoreCase);
            try
            {
                foreach (var m in Wmi.TryQuery("SELECT InstanceName, ManufacturerName, UserFriendlyName, YearOfManufacture FROM WmiMonitorID", "root\\wmi"))
                {
                    string Txt(object o) => o is ushort[] u ? new string(u.Where(c => c != 0).Select(c => (char)c).ToArray()).Trim() : "";
                    string inst = Convert.ToString(m["InstanceName"], Fmo.IC) ?? "";
                    var mm = Regex.Match(inst, @"^DISPLAY\\([^\\]+)\\(.+?)(_\d+)?$", RegexOptions.IgnoreCase);
                    if (!mm.Success) continue;
                    string maker = Txt(m["ManufacturerName"]), name = Txt(m["UserFriendlyName"]);
                    if (name != "" && maker != "" && !name.StartsWith(maker, StringComparison.OrdinalIgnoreCase)) name = maker + " " + name;
                    d[mm.Groups[1].Value + "#" + mm.Groups[2].Value] = (name, Convert.ToString(m["YearOfManufacture"], Fmo.IC));
                }
            }
            catch { }
            return d;
        }

        private static DEVMODE New() => new DEVMODE { dmSize = (short)Marshal.SizeOf(typeof(DEVMODE)) };

        public static List<Screen> Screens()
        {
            var list = new List<Screen>();
            Dictionary<string, (string name, string year)> mons = null;
            for (int i = 0; i < 16; i++)
            {
                var dd = new DISPLAY_DEVICE { cb = Marshal.SizeOf(typeof(DISPLAY_DEVICE)) };
                if (!EnumDisplayDevices(null, i, ref dd, 0)) break;
                if ((dd.StateFlags & 1) == 0) continue;   // DISPLAY_DEVICE_ATTACHED_TO_DESKTOP
                var cur = New();
                if (!EnumDisplaySettings(dd.DeviceName, ENUM_CURRENT_SETTINGS, ref cur)) continue;
                var s = new Screen { Device = dd.DeviceName, Name = dd.DeviceString, Width = cur.dmPelsWidth, Height = cur.dmPelsHeight, Bpp = cur.dmBitsPerPel, Hz = cur.dmDisplayFrequency, MaxHz = cur.dmDisplayFrequency };
                // จอที่ต่อกับ output นี้: DeviceID = \\?\DISPLAY#MSI3BC8#7&1aaa217d&0&UID260#{guid}
                try
                {
                    var mon = new DISPLAY_DEVICE { cb = Marshal.SizeOf(typeof(DISPLAY_DEVICE)) };
                    if (EnumDisplayDevices(dd.DeviceName, 0, ref mon, EDD_GET_DEVICE_INTERFACE_NAME))
                    {
                        var km = Regex.Match(mon.DeviceID ?? "", @"DISPLAY#([^#]+)#([^#]+)#", RegexOptions.IgnoreCase);
                        if (km.Success)
                        {
                            s.MonitorKey = km.Groups[1].Value + "#" + km.Groups[2].Value;
                            mons = mons ?? MonitorNames();
                            if (mons.TryGetValue(s.MonitorKey, out var mn)) { s.Monitor = mn.name; s.MonitorYear = mn.year; }
                        }
                        if (s.Monitor == "" && !string.IsNullOrWhiteSpace(mon.DeviceString) && !mon.DeviceString.StartsWith("Generic", StringComparison.OrdinalIgnoreCase)) s.Monitor = mon.DeviceString;
                    }
                }
                catch { }
                var m = New();
                for (int k = 0; EnumDisplaySettings(dd.DeviceName, k, ref m); k++)
                {
                    if (m.dmPelsWidth == s.Width && m.dmPelsHeight == s.Height && m.dmBitsPerPel == s.Bpp && (m.dmDisplayFlags & DM_INTERLACED) == 0 && m.dmDisplayFrequency > s.MaxHz && m.dmDisplayFrequency < 1000)
                        s.MaxHz = m.dmDisplayFrequency;
                    m = New();
                }
                list.Add(s);
            }
            return list;
        }

        /// <summary>ตั้ง refresh rate ของจอหนึ่ง (ความละเอียดเดิม) — ทดสอบด้วย CDS_TEST ก่อนเสมอ</summary>
        public static void SetHz(string device, int hz)
        {
            if (!DevRx.IsMatch(device ?? "")) throw new FmoException("ชื่อจอไม่ถูกต้อง: " + device);
            if (hz < 24 || hz > 1000) throw new FmoException("refresh rate ไม่ถูกต้อง: " + hz);
            var cur = New();
            if (!EnumDisplaySettings(device, ENUM_CURRENT_SETTINGS, ref cur)) throw new FmoException("อ่านค่าจอไม่ได้: " + device);
            var dm = New();
            dm.dmPelsWidth = cur.dmPelsWidth; dm.dmPelsHeight = cur.dmPelsHeight; dm.dmBitsPerPel = cur.dmBitsPerPel; dm.dmDisplayFrequency = hz;
            dm.dmFields = DM_PELSWIDTH | DM_PELSHEIGHT | DM_BITSPERPEL | DM_DISPLAYFREQUENCY;
            int t = ChangeDisplaySettingsEx(device, ref dm, IntPtr.Zero, CDS_TEST, IntPtr.Zero);
            if (t != DISP_CHANGE_SUCCESSFUL) throw new FmoException($"จอ {device} ไม่รับ {hz}Hz (code {t})");
            int r = ChangeDisplaySettingsEx(device, ref dm, IntPtr.Zero, CDS_UPDATEREGISTRY, IntPtr.Zero);
            if (r != DISP_CHANGE_SUCCESSFUL) throw new FmoException($"ตั้ง {hz}Hz ที่ {device} ไม่สำเร็จ (code {r})");
        }

        public static void ApplyMax()
        {
            var screens = Screens();
            if (screens.Count == 0) throw new SkipException("ไม่พบจอที่ต่ออยู่");
            int changed = 0;
            foreach (var s in screens)
            {
                if (s.MaxHz <= s.Hz) { Fmo.Log($"  {s.Name} ({s.Device}) {s.Width}x{s.Height} @ {s.Hz}Hz = สูงสุดแล้ว"); continue; }
                if (Backup.FirstTouch("DISPLAY|" + s.Device)) Backup.Add(Backup.Action("DisplayFrequency", "Device", s.Device, "Hz", (long)s.Hz));
                if (Fmo.DryRun) { Fmo.Log($"  [จำลอง] {s.Name} ({s.Device}) : {s.Hz}Hz -> {s.MaxHz}Hz", LogLevel.DRY); continue; }
                SetHz(s.Device, s.MaxHz);
                Fmo.Log($"  {s.Name} ({s.Device}) {s.Width}x{s.Height} : {s.Hz}Hz -> {s.MaxHz}Hz", LogLevel.OK);
                changed++;
            }
            if (changed > 0) Fmo.Log("  ใช้เฉพาะโหมดที่จอรายงานว่ารองรับ (ผ่านการทดสอบของ driver แล้ว) — ถ้าภาพกระพริบ/ผิดปกติ ให้กด 'ย้อนกลับรายการนี้' หรือตั้งที่ Settings > Display > Advanced display", LogLevel.WARN);
        }

        public static bool AllAtMax() { var s = Screens(); return s.Count > 0 && s.All(x => x.Hz >= x.MaxHz); }
    }

    /// <summary>Fault Tolerant Heap: Windows เปิดโหมดกันพังให้โปรแกรมที่ crash บ่อย (ทำให้ช้าลงถาวร)</summary>
    public static class Fth
    {
        public const string Key = "HKLM\\SOFTWARE\\Microsoft\\FTH";
        public const string StateKey = Key + "\\State";

        public static bool GlobalEnabled() { try { return Reg.ToLong(Reg.Get(Key, "Enabled") ?? 1L) != 0; } catch { return true; } }

        /// <summary>ชื่อ exe ของ FiveM ทุก build ที่มีในเครื่อง (FTH จับตามชื่อไฟล์)</summary>
        public static List<string> FiveMNames()
        {
            var names = FiveM.Executables(warn: false).Select(Path.GetFileName).ToList();
            names.Add("FiveM.exe");
            return names.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        }

        public static string[] Exclusions() => Reg.Get(Key, "ExclusionList") as string[] ?? new string[0];

        /// <summary>value ใน FTH\State ที่เป็นของ FiveM (ชื่อ value = path ของ exe ที่ถูกจับ)</summary>
        public static List<string> FiveMState()
        {
            try
            {
                using (var k = Reg.Open(StateKey))
                    return k == null ? new List<string>() : k.GetValueNames().Where(n => n.IndexOf("FiveM", StringComparison.OrdinalIgnoreCase) >= 0).ToList();
            }
            catch { return new List<string>(); }
        }

        public static void Apply()
        {
            var names = FiveMNames();
            var cur = Exclusions().ToList();
            var add = names.Where(n => !cur.Contains(n, StringComparer.OrdinalIgnoreCase)).ToList();
            if (add.Count > 0) Ops.SetReg(Key, "ExclusionList", RegistryValueKind.MultiString, cur.Concat(add).ToArray());
            else Fmo.Log("  FiveM อยู่ใน ExclusionList ของ FTH แล้ว");
            foreach (var v in FiveMState())
            {
                var st = Reg.GetState(StateKey, v);
                if (Backup.FirstTouch($"REG|{StateKey}|{v}")) Backup.Add(Backup.RegItem(StateKey, v, st));
                if (Fmo.DryRun) { Fmo.Log("  [จำลอง] ลบ FTH state ของ " + v, LogLevel.DRY); continue; }
                Reg.DeleteValue(StateKey, v);
                Fmo.Log("  ลบ FTH state ของ " + v + " (เลิกโหมดกันพังที่ทำให้ช้า)", LogLevel.OK);
            }
            if (!GlobalEnabled()) Fmo.Log("  หมายเหตุ: FTH ถูกปิดทั้งระบบอยู่แล้ว (Enabled=0) — การยกเว้นนี้กันไว้เผื่อถูกเปิดกลับ");
        }

        public static bool Test()
        {
            var ex = Exclusions();
            return FiveMNames().All(n => ex.Contains(n, StringComparer.OrdinalIgnoreCase)) && FiveMState().Count == 0;
        }
    }
}
