using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Security.Principal;
using System.Text;

namespace FrameX.Core
{
    public enum LogLevel { INFO, OK, WARN, ERR, DRY, HEAD }

    /// <summary>สถานะกลางของโปรแกรม (เทียบเท่า $global:FMO เดิม)</summary>
    public static class Fmo
    {
        // ชื่อภายใน (โฟลเดอร์ติดตั้ง / ชื่อ exe / task / registry) — เวอร์ชันก่อน 2.2 ใช้ "5M Optimizer" (Legacy*)
        // ตัวติดตั้งย้ายของเดิมมาให้เอง: โฟลเดอร์ข้อมูล, scheduled task, registry และกุญแจลายเซ็น backup (Installer.MigrateLegacy)
        public const string AppName = "FrameX";
        public const string LegacyAppName = "5M Optimizer";
        public const string Brand = "FrameX";           // ชื่อที่ผู้ใช้เห็น
        public const string LegacyBrand = "FRAME X";    // ชื่อที่ผู้ใช้เห็นของเวอร์ชัน 2.0.0 (shortcut / ProductName ของไฟล์อัปเดต)
        public const string PlanGuid = "f1e5a7c0-5f00-4d00-9e00-0000000005a1";   // power plan ของโปรแกรมเอง
        public const string TaskFolder = "\\FrameX\\";
        public const string LegacyTaskFolder = "\\5M Optimizer\\";
        public static readonly CultureInfo IC = CultureInfo.InvariantCulture;

        public static string Root;          // โฟลเดอร์ข้อมูล (backups / logs / config) = โฟลเดอร์ของ exe
        public static string ExePath;
        public static volatile bool DryRun;
        public static string FiveMRoot;     // override %LOCALAPPDATA%\FiveM
        public static string CurrentTweak;
        public static WinInfo Win;
        public static bool Quiet;           // โหมดเบื้องหลัง: ไม่เขียน console

        /// <summary>ตัวรับ log ของ GUI (ห้ามคืนค่า / ห้าม throw)</summary>
        public static Action<string, LogLevel> LogSink;
        public static Action<string, LogLevel> ConsoleSink;

        private static readonly object _logLock = new object();
        private static string _logDay;
        private static string _logFile;

        public static void Init(string root)
        {
            Root = root;
            foreach (var d in new[] { "logs", "backups", "backups\\files", "config" })
                Directory.CreateDirectory(Path.Combine(root, d));
            // โหมด portable: โฟลเดอร์ข้อมูลอยู่ในที่ผู้ใช้เขียนได้ — ถ้าเป็น junction แปลว่าการเขียนไฟล์ด้วยสิทธิ์ admin ถูกพาไปที่อื่น
            foreach (var d in new[] { "", "logs", "backups", "backups\\files", "config", "benchmarks" })
            {
                string p = Path.Combine(root, d);
                if (Directory.Exists(p) && (File.GetAttributes(p) & FileAttributes.ReparsePoint) != 0)
                    throw new FmoException($"โฟลเดอร์ข้อมูล '{p}' เป็น junction/symlink — ไม่ทำงานต่อเพื่อความปลอดภัย (ลบ link นั้นออกก่อน)");
            }
            Win = WinInfo.Detect();
        }

        public static string LogFile
        {
            get
            {
                // เปลี่ยนไฟล์ log ตามวัน (watcher ที่รันข้ามวัน)
                string day = DateTime.Now.ToString("yyyyMMdd", IC);
                if (day != _logDay) { _logDay = day; _logFile = Root == null ? null : Path.Combine(Root, "logs", "framex_" + day + ".log"); }
                return _logFile;
            }
        }

        /// <summary>ปิด log ทั้งหมดของ thread นี้ (ใช้ตอนตรวจสถานะ)</summary>
        [ThreadStatic] public static bool Silent;

        public static void Log(string message, LogLevel level = LogLevel.INFO)
        {
            if (Silent) return;
            string line = $"[{DateTime.Now.ToString("HH:mm:ss", IC)}] [{level,-4}] {message}";
            lock (_logLock)
            {
                try { var f = LogFile; if (f != null) File.AppendAllText(f, line + "\r\n", new UTF8Encoding(false)); } catch { }
            }
            var sink = LogSink;
            if (sink != null) { try { sink(line, level); } catch { } }
            else if (!Quiet) { try { ConsoleSink?.Invoke(line, level); } catch { } }
        }

        public static bool IsAdmin()
        {
            using (var id = WindowsIdentity.GetCurrent())
                return new WindowsPrincipal(id).IsInRole(WindowsBuiltInRole.Administrator);
        }

        public static string CurrentUser()
        {
            using (var id = WindowsIdentity.GetCurrent()) return id.Name;
        }

        public static string CurrentUserSid()
        {
            using (var id = WindowsIdentity.GetCurrent()) return id.User?.Value;
        }

        /// <summary>true เมื่อ process รันด้วยบัญชีคนละคนกับคนที่ log on อยู่ (UAC ด้วยรหัส admin คนอื่น)</summary>
        public static bool UserMismatch()
        {
            try
            {
                string interactive = Wmi.First("SELECT UserName FROM Win32_ComputerSystem")?["UserName"] as string;
                string me = CurrentUser();
                return !string.IsNullOrEmpty(interactive) && !string.IsNullOrEmpty(me) && !string.Equals(interactive, me, StringComparison.OrdinalIgnoreCase);
            }
            catch { return false; }
        }

        public static string InstallDir =>
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), AppName);

        /// <summary>โฟลเดอร์ติดตั้งของเวอร์ชันก่อน 2.2 (C:\Program Files\5M Optimizer)</summary>
        public static string LegacyInstallDir =>
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), LegacyAppName);

        public static bool IsInstalledCopy =>
            ExePath != null && string.Equals(Path.GetDirectoryName(Path.GetFullPath(ExePath)).TrimEnd('\\'), InstallDir.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>ข้อยกเว้นที่ทำให้ tweak เป็น Failed พร้อมข้อความภาษาไทย</summary>
    public sealed class FmoException : Exception
    {
        public FmoException(string m) : base(m) { }
    }

    public sealed class WinInfo
    {
        public int Build;
        public bool IsWin11;
        public string OSName, Edition, Display;
        public int RamGB;
        public string Gpu = "", Cpu = "";
        public bool IsLaptop;

        public static WinInfo Detect()
        {
            var w = new WinInfo();
            using (var k = Reg.Open("HKLM\\SOFTWARE\\Microsoft\\Windows NT\\CurrentVersion"))
            {
                int.TryParse(Convert.ToString(k?.GetValue("CurrentBuildNumber"), Fmo.IC), out w.Build);
                w.Edition = Convert.ToString(k?.GetValue("EditionID"), Fmo.IC);
                w.Display = Convert.ToString(k?.GetValue("DisplayVersion") ?? k?.GetValue("ReleaseId"), Fmo.IC);
            }
            w.IsWin11 = w.Build >= 22000;
            w.OSName = w.IsWin11 ? "Windows 11" : "Windows 10";
            try
            {
                var cs = Wmi.First("SELECT TotalPhysicalMemory, PCSystemType FROM Win32_ComputerSystem");
                if (cs != null)
                {
                    w.RamGB = (int)Math.Round(Convert.ToDouble(cs["TotalPhysicalMemory"], Fmo.IC) / (1024.0 * 1024 * 1024));
                    // UPS ก็โผล่ใน Win32_Battery -> ใช้ประเภทเครื่อง/ตัวถังแทน
                    if (Convert.ToInt32(cs["PCSystemType"] ?? 0, Fmo.IC) == 2) w.IsLaptop = true;
                }
                foreach (var e in Wmi.Query("SELECT ChassisTypes FROM Win32_SystemEnclosure"))
                    if (e["ChassisTypes"] is ushort[] ct)
                        foreach (var c in ct) if (c == 8 || c == 9 || c == 10 || c == 14 || c == 30 || c == 31 || c == 32) w.IsLaptop = true;
            }
            catch { }
            try
            {
                var names = new List<string>();
                foreach (var g in Wmi.Query("SELECT Name FROM Win32_VideoController")) names.Add(Convert.ToString(g["Name"], Fmo.IC));
                w.Gpu = string.Join(" | ", names);
                w.Cpu = (Convert.ToString(Wmi.First("SELECT Name FROM Win32_Processor")?["Name"], Fmo.IC) ?? "").Trim();
            }
            catch { }
            return w;
        }
    }
}
