using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Management;
using System.Text.RegularExpressions;
using FrameX.Core;

namespace FrameX.Tweaks
{
    public sealed class GpuInfo
    {
        public string Name, DriverVersion;
        public DateTime? DriverDate;
        public bool Integrated;
        public int RefreshNow, RefreshMax, ResX, ResY;
    }

    public sealed class Hardware
    {
        public string CpuName = "", CpuVendor = "", CpuGen = "";
        public int Cores, Logical = Environment.ProcessorCount;
        public bool IsX3D, IsDualCcdX3D, CpuOld;
        public int RamGB, RamModules, RamSpeed; public string RamType = "";
        public List<GpuInfo> Gpus = new List<GpuInfo>();
        public bool HasNvidia, HasAmdGpu, HasDedicated, GpuReadOk;
        public bool IsLaptop, OnBattery;
        public string FiveMDrive = "", DiskType = "Unknown", DiskBus = ""; public long FreeGB = -1;
        public bool VbsRunning, HvciRunning;
        public double VramMB = -1;
        public bool DisplayOnIgpu;                 // เดสก์ท็อปที่มีการ์ดแยก แต่จอต่อกับการ์ดออนบอร์ด
        public string GtaPath = "", GtaDrive = "", GtaDiskType = "Unknown";
        public bool PagefileOff; public long PagefileMB = -1; public bool PagefileAuto;
        public int Bar1MB = -1;
    }

    public sealed class Finding
    {
        public string Level, Area, Message, Fix;
        /// <summary>ปุ่มแก้ในหน้าสุขภาพเครื่อง (เช่น "apply:power.plan", "cleanbuilds", "admin") — null = ไม่มีปุ่ม</summary>
        public string ActionId, ActionLabel;
        public Finding(string l, string a, string m, string f = "") { Level = l; Area = a; Message = m; Fix = f ?? ""; }
    }

    public static class Diagnostics
    {
        // ---------------------------------------------------------------- regex ที่ทดสอบกับชื่อจริง (ดู SelfTest)
        public static readonly Regex VirtualGpu = new Regex(@"Microsoft Basic|Remote Display|Virtual|Parsec|Meta Virtual|IddSample|Hyper-V|Citrix|VMware SVGA|VirtualBox", RegexOptions.IgnoreCase);
        public static readonly Regex IntegratedGpu = new Regex(
            @"Intel\(R\) (UHD|HD|Iris)|Intel\(R\) Arc\(TM\) Graphics|\bArc\(TM\)? \d{3}V\b|\bArc \d{3}V\b|Radeon(\(TM\))?\s+(RX\s+)?Vega\s*\d*\s+Graphics|Radeon(\(TM\))?\s+\d{3,4}[MS]\b|AMD Radeon\(TM\) Graphics|^AMD Radeon Graphics$",
            RegexOptions.IgnoreCase);

        public static bool IsIntegrated(string name) => VirtualGpu.IsMatch(name) || IntegratedGpu.IsMatch(name);

        /// <summary>Intel gen: 5 หลัก หรือ 4 หลักขึ้นต้น 1 (i7-1165G7) = 2 หลักแรก, อื่น ๆ = หลักแรก ; Core Ultra = series 1/2</summary>
        public static int IntelGen(string cpu)
        {
            var m = Regex.Match(cpu ?? "", @"i[3579]-(\d{4,5})");
            if (m.Success)
            {
                string n = m.Groups[1].Value;
                return n.Length == 5 || n.StartsWith("1") ? int.Parse(n.Substring(0, 2)) : int.Parse(n.Substring(0, 1));
            }
            var u = Regex.Match(cpu ?? "", @"Core\(?T?M?\)? Ultra \d+ (\d)\d{2}");
            if (u.Success) return 100 + int.Parse(u.Groups[1].Value);   // Core Ultra series 1 / 2
            return 0;
        }

        public static Hardware Detect()
        {
            var hw = new Hardware();
            try
            {
                var cpu = Wmi.First("SELECT Name, NumberOfCores, Manufacturer FROM Win32_Processor");
                hw.CpuName = (cpu?["Name"] as string ?? "").Trim();
                hw.Cores = Convert.ToInt32(cpu?["NumberOfCores"] ?? 0);
                string man = cpu?["Manufacturer"] as string ?? "";
                hw.CpuVendor = man.Contains("AMD") ? "AMD" : man.Contains("Intel") ? "Intel" : man;
            }
            catch { }
            string n = hw.CpuName;
            hw.IsX3D = n.IndexOf("X3D", StringComparison.OrdinalIgnoreCase) >= 0;
            hw.IsDualCcdX3D = Booster.IsDualCcdX3D(n);
            int gen = IntelGen(n);
            if (gen >= 100) hw.CpuGen = "Intel Core Ultra series " + (gen - 100);
            else if (gen > 0) { hw.CpuGen = "Intel gen " + gen; hw.CpuOld = gen <= 9; }
            else
            {
                var r = Regex.Match(n, @"Ryzen\s+\d\s+(?:PRO\s+)?(\d)\d{3}");
                if (r.Success) { int ser = int.Parse(r.Groups[1].Value); hw.CpuGen = $"Ryzen {ser}000"; hw.CpuOld = ser <= 2; }
            }

            try
            {
                var mods = Wmi.Query("SELECT Capacity, Speed, ConfiguredClockSpeed, SMBIOSMemoryType FROM Win32_PhysicalMemory");
                hw.RamModules = mods.Count;
                hw.RamGB = (int)Math.Round(mods.Sum(m => Convert.ToDouble(m["Capacity"] ?? 0)) / (1024.0 * 1024 * 1024));
                var speeds = mods.Select(m =>
                {
                    int c = Convert.ToInt32(m["ConfiguredClockSpeed"] ?? 0), sp = Convert.ToInt32(m["Speed"] ?? 0);
                    if (c > 0 && sp > 0 && c * 2 <= sp) return c * 2;   // บอร์ดเก่ารายงานเป็น MHz (ครึ่งหนึ่งของ MT/s)
                    return c > 0 ? c : sp;
                }).Where(x => x > 0).ToList();
                hw.RamSpeed = speeds.Count > 0 ? speeds.Min() : 0;
                int t = mods.Count > 0 ? Convert.ToInt32(mods[0]["SMBIOSMemoryType"] ?? 0) : 0;
                hw.RamType = t == 26 ? "DDR4" : t == 34 ? "DDR5" : t == 24 ? "DDR3" : "";
            }
            catch { }

            try
            {
                foreach (var g in Wmi.Query("SELECT Name, DriverVersion, DriverDate, CurrentRefreshRate, MaxRefreshRate, CurrentHorizontalResolution, CurrentVerticalResolution FROM Win32_VideoController"))
                {
                    string name = g["Name"] as string ?? "";
                    DateTime? dd = null;
                    if (g["DriverDate"] is string ds && ds.Length >= 8) { try { dd = ManagementDateTimeConverter.ToDateTime(ds); } catch { } }
                    hw.Gpus.Add(new GpuInfo
                    {
                        Name = name, DriverVersion = g["DriverVersion"] as string ?? "", DriverDate = dd, Integrated = IsIntegrated(name),
                        RefreshNow = Convert.ToInt32(g["CurrentRefreshRate"] ?? 0), RefreshMax = Convert.ToInt32(g["MaxRefreshRate"] ?? 0),
                        ResX = Convert.ToInt32(g["CurrentHorizontalResolution"] ?? 0), ResY = Convert.ToInt32(g["CurrentVerticalResolution"] ?? 0)
                    });
                }
                hw.GpuReadOk = hw.Gpus.Count > 0;
                hw.HasNvidia = hw.Gpus.Any(g => g.Name.IndexOf("NVIDIA", StringComparison.OrdinalIgnoreCase) >= 0);
                hw.HasAmdGpu = hw.Gpus.Any(g => g.Name.IndexOf("Radeon", StringComparison.OrdinalIgnoreCase) >= 0 && !g.Integrated);
                hw.HasDedicated = hw.Gpus.Any(g => !g.Integrated);
            }
            catch { }

            hw.IsLaptop = Fmo.Win.IsLaptop;
            if (hw.IsLaptop)
            {
                try { hw.OnBattery = Wmi.Query("SELECT BatteryStatus FROM Win32_Battery").Any(b => Convert.ToInt32(b["BatteryStatus"] ?? 0) == 1); } catch { }
            }

            try
            {
                var fm = FiveM.Paths();
                string probe = Directory.Exists(fm.Root) ? fm.Root : Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
                string letter = Path.GetPathRoot(probe).Substring(0, 1).ToUpperInvariant();
                hw.FiveMDrive = letter + ":";
                hw.FreeGB = new DriveInfo(letter).AvailableFreeSpace / (1024L * 1024 * 1024);
                var part = Wmi.First($"SELECT DiskNumber FROM MSFT_Partition WHERE DriveLetter='{letter}'", "root\\Microsoft\\Windows\\Storage");
                if (part != null)
                {
                    string dn = Convert.ToString(part["DiskNumber"], Fmo.IC);
                    var pd = Wmi.First($"SELECT MediaType, BusType FROM MSFT_PhysicalDisk WHERE DeviceId='{dn}'", "root\\Microsoft\\Windows\\Storage");
                    if (pd != null)
                    {
                        int mt = Convert.ToInt32(pd["MediaType"] ?? 0), bt = Convert.ToInt32(pd["BusType"] ?? 0);
                        hw.DiskType = mt == 3 ? "HDD" : mt == 4 ? "SSD" : mt == 5 ? "SCM" : "Unknown";
                        hw.DiskBus = bt == 17 ? "NVMe" : bt == 11 ? "SATA" : bt == 7 ? "USB" : bt == 8 ? "RAID" : bt == 10 ? "SAS" : "";
                        if (hw.DiskBus == "NVMe" && hw.DiskType == "Unknown") hw.DiskType = "SSD";
                    }
                }
            }
            catch { }

            try
            {
                var dg = Wmi.First("SELECT VirtualizationBasedSecurityStatus, SecurityServicesRunning FROM Win32_DeviceGuard", "root\\Microsoft\\Windows\\DeviceGuard");
                if (dg != null)
                {
                    hw.VbsRunning = Convert.ToInt32(dg["VirtualizationBasedSecurityStatus"] ?? 0) == 2;
                    hw.HvciRunning = (dg["SecurityServicesRunning"] as uint[] ?? new uint[0]).Contains(2u);
                }
            }
            catch { }

            // ---- VRAM จริง + จอเสียบผิดช่อง (เดสก์ท็อป: การ์ดแยกไม่มีจอ แต่ออนบอร์ดมีจอ)
            try { hw.VramMB = Vram.TotalMB(); } catch { }
            if (!hw.IsLaptop && hw.HasDedicated)
            {
                bool dActive = hw.Gpus.Any(g => !g.Integrated && g.ResX > 0);
                bool iActive = hw.Gpus.Any(g => g.Integrated && !VirtualGpu.IsMatch(g.Name) && g.ResX > 0);
                hw.DisplayOnIgpu = iActive && !dActive;
            }

            // ---- ที่อยู่ GTA V (CitizenFX.ini: IVPath=)
            try
            {
                var fm = FiveM.Paths();
                string ini = Path.Combine(fm.App, "CitizenFX.ini");
                if (File.Exists(ini))
                {
                    var m = Regex.Match(File.ReadAllText(ini), @"^\s*IVPath\s*=\s*(.+?)\s*$", RegexOptions.Multiline | RegexOptions.IgnoreCase);
                    if (m.Success && Directory.Exists(m.Groups[1].Value))
                    {
                        hw.GtaPath = m.Groups[1].Value;
                        string gl = Path.GetPathRoot(hw.GtaPath).Substring(0, 1).ToUpperInvariant();
                        hw.GtaDrive = gl + ":";
                        hw.GtaDiskType = gl + ":" == hw.FiveMDrive ? hw.DiskType : DiskOf(gl).type;
                    }
                }
            }
            catch { }

            // ---- pagefile
            try
            {
                var cs = Wmi.First("SELECT AutomaticManagedPagefile FROM Win32_ComputerSystem");
                hw.PagefileAuto = cs != null && cs["AutomaticManagedPagefile"] is bool b && b;
                var pf = Wmi.Query("SELECT AllocatedBaseSize FROM Win32_PageFileUsage");
                hw.PagefileOff = !hw.PagefileAuto && pf.Count == 0;
                hw.PagefileMB = pf.Sum(x => Convert.ToInt64(x["AllocatedBaseSize"] ?? 0L));
            }
            catch { }

            if (hw.HasNvidia) hw.Bar1MB = NvidiaSmi.Bar1TotalMB();
            return hw;
        }

        /// <summary>ชนิดดิสก์ของไดรฟ์ (HDD/SSD/...) + bus</summary>
        public static (string type, string bus) DiskOf(string letter)
        {
            try
            {
                var part = Wmi.First($"SELECT DiskNumber FROM MSFT_Partition WHERE DriveLetter='{letter}'", "root\\Microsoft\\Windows\\Storage");
                if (part == null) return ("Unknown", "");
                string dn = Convert.ToString(part["DiskNumber"], Fmo.IC);
                var pd = Wmi.First($"SELECT MediaType, BusType FROM MSFT_PhysicalDisk WHERE DeviceId='{dn}'", "root\\Microsoft\\Windows\\Storage");
                if (pd == null) return ("Unknown", "");
                int mt = Convert.ToInt32(pd["MediaType"] ?? 0), bt = Convert.ToInt32(pd["BusType"] ?? 0);
                string type = mt == 3 ? "HDD" : mt == 4 ? "SSD" : mt == 5 ? "SCM" : "Unknown";
                string bus = bt == 17 ? "NVMe" : bt == 11 ? "SATA" : bt == 7 ? "USB" : bt == 8 ? "RAID" : bt == 10 ? "SAS" : "";
                if (bus == "NVMe" && type == "Unknown") type = "SSD";
                return (type, bus);
            }
            catch { return ("Unknown", ""); }
        }

        /// <summary>วัด % DPC / ISR ทั้งระบบ (วินาที)</summary>
        public static (double dpc, double isr, double dpcMax) SampleDpc(int seconds = 3)
        {
            try
            {
                using (var d = new PerformanceCounter("Processor", "% DPC Time", "_Total", true))
                using (var i = new PerformanceCounter("Processor", "% Interrupt Time", "_Total", true))
                {
                    d.NextValue(); i.NextValue();
                    var ds = new List<double>(); var iss = new List<double>();
                    for (int k = 0; k < seconds * 2; k++) { System.Threading.Thread.Sleep(500); ds.Add(d.NextValue()); iss.Add(i.NextValue()); }
                    return (ds.Average(), iss.Average(), ds.Max());
                }
            }
            catch { return (-1, -1, -1); }
        }

        public static List<Finding> Run(Hardware hw)
        {
            var f = new List<Finding>();
            var w = Fmo.Win;
            if (w.IsWin11) f.Add(new Finding("OK", "Windows", $"{w.OSName} {w.Display} build {w.Build}"));
            else if ((w.Edition ?? "").EndsWith("S", StringComparison.Ordinal))   // EnterpriseS / IoTEnterpriseS = LTSC
                f.Add(new Finding("INFO", "Windows", $"Windows 10 LTSC ({w.Edition}) {w.Display} build {w.Build} — ยังได้รับ security update ตามรอบ LTSC", "Windows 10 ไม่มี Windowed optimizations / scheduler ของ CPU hybrid แบบ Win11"));
            else f.Add(new Finding("WARN", "Windows", $"Windows 10 {w.Edition} {w.Display} build {w.Build} — หมดการสนับสนุนแล้ว (ต.ค. 2025)", "พิจารณา Windows 11 (หรือ ESU) เพื่อรับ security update และ scheduler/driver ใหม่"));

            f.Add(new Finding("OK", "CPU", $"{hw.CpuName} ({hw.Cores}C/{hw.Logical}T) {hw.CpuGen}".Trim()));
            if (hw.IsDualCcdX3D) f.Add(new Finding("WARN", "CPU", "CPU เป็น X3D แบบ 2 CCD — เกมควรวิ่งบน CCD ที่มี 3D V-Cache", "เปิด booster.live / auto.watch (Affinity=auto) และติดตั้ง AMD chipset driver + Game Mode"));
            if (!w.IsWin11 && Booster.IsHybrid())
                f.Add(new Finding("WARN", "CPU", "CPU แบบ P-core + E-core บน Windows 10 — Windows 10 ไม่มี Thread Director เกมอาจไปวิ่งบน E-core (ช้ากว่า) เป็นช่วง ๆ",
                    "เปิด booster.live / auto.watch (Affinity=auto = ใช้เฉพาะ P-core) แล้วยืนยันผลด้วย A/B test"));
            if (hw.CpuOld) f.Add(new Finding("INFO", "CPU", "CPU รุ่นเก่า — mitigations Spectre/Meltdown มีผลต่อ FPS มากกว่าปกติ", "พิจารณา cpu.mitigations (ความเสี่ยงสูง)"));

            if (hw.RamGB > 0)
            {
                string lvl = hw.RamGB < 12 ? "BAD" : hw.RamGB < 16 ? "WARN" : "OK";
                f.Add(new Finding(lvl, "RAM", $"{hw.RamGB} GB {hw.RamType} @ {hw.RamSpeed} MT/s, {hw.RamModules} แถว", lvl != "OK" ? "FiveM + เซิร์ฟเวอร์ที่มี MLO เยอะควรมี 16GB ขึ้นไป (แนะนำ 32GB)" : ""));
                if (hw.RamModules == 1 && !hw.IsLaptop) f.Add(new Finding("BAD", "RAM", "ใส่ RAM แถวเดียว = Single channel (bandwidth ครึ่งเดียว FPS หายได้มากในเกม CPU-bound)", "ใส่ RAM 2 แถวในช่องตามคู่มือเมนบอร์ด (ปกติช่อง A2/B2)"));
                else if (hw.RamModules == 1) f.Add(new Finding("INFO", "RAM", "RAM แถวเดียว (โน้ตบุ๊กบางรุ่นมี RAM บนบอร์ดอีกชุด — ตรวจใน Task Manager > Memory)"));
                bool slow = (hw.RamType == "DDR4" && hw.RamSpeed > 0 && hw.RamSpeed <= 2666) || (hw.RamType == "DDR5" && hw.RamSpeed > 0 && hw.RamSpeed <= 4800);
                if (slow)
                {
                    if (hw.IsLaptop) f.Add(new Finding("INFO", "RAM", $"RAM วิ่งที่ {hw.RamSpeed} MT/s (โน้ตบุ๊กส่วนใหญ่ล็อกความเร็ว ปรับใน BIOS ไม่ได้)"));
                    else f.Add(new Finding("WARN", "RAM", $"RAM วิ่งที่ {hw.RamSpeed} MT/s — อาจยังไม่ได้เปิด XMP/EXPO", "เข้า BIOS เปิด XMP (Intel) / EXPO หรือ DOCP (AMD) ถ้าแรมรองรับ (บอร์ด Intel H410/H510/B460 + CPU non-K จะล็อก 2666)"));
                }
            }

            foreach (var g in hw.Gpus)
            {
                f.Add(new Finding("OK", "GPU", $"{g.Name}  driver {g.DriverVersion}{(g.Integrated ? "  (ออนบอร์ด/virtual)" : "")}"));
                if (g.DriverDate.HasValue && !g.Integrated)
                {
                    int age = (int)(DateTime.Now - g.DriverDate.Value).TotalDays;
                    if (age > 180) f.Add(new Finding("WARN", "GPU", $"driver ของ {g.Name} อายุ {age} วัน", "อัปเดต driver จากเว็บ NVIDIA/AMD/Intel (แนะนำ clean install)"));
                }
            }
            if (hw.GpuReadOk && !hw.HasDedicated) f.Add(new Finding("WARN", "GPU", "ไม่พบการ์ดจอแยก — FiveM จะใช้การ์ดออนบอร์ด", "ตั้งกราฟิกต่ำสุด (fivem.graphics Profile=FPS) และลดความละเอียด"));
            if (hw.IsLaptop && hw.HasDedicated) f.Add(new Finding("INFO", "GPU", "โน้ตบุ๊กที่มีการ์ดจอแยก", "เปิด fivem.gpupref เพื่อบังคับใช้การ์ดแยก และเสียบสายชาร์จตอนเล่น / เปิดโหมด MUX (dGPU only) ถ้าเครื่องรองรับ"));

            if (hw.OnBattery) f.Add(new Finding("BAD", "พลังงาน", "กำลังใช้แบตเตอรี่ — CPU/GPU ถูกจำกัดพลังงาน", "เสียบสายชาร์จก่อนเล่น"));
            string ap = Ops.ActiveScheme();
            if (ap == "a1841308-3541-4fab-bc81-f71556f20b4a") f.Add(new Finding("BAD", "พลังงาน", "Power plan = Power saver", "เปิด power.plan"));
            else if (ap == "381b4222-f694-41f0-9685-ff5bb260df2e") f.Add(new Finding("WARN", "พลังงาน", "Power plan = Balanced", "เปิด power.plan (Ultimate Performance)"));
            else if (ap == Fmo.PlanGuid) f.Add(new Finding("OK", "พลังงาน", "ใช้ power plan ของ FrameX อยู่"));
            else if (ap != null) f.Add(new Finding("OK", "พลังงาน", "Power plan: " + ap));

            if (hw.DiskType == "HDD") f.Add(new Finding("BAD", "ดิสก์", $"FiveM อยู่บนไดรฟ์ {hw.FiveMDrive} ซึ่งเป็น HDD — สาเหตุหลักของ texture loss และกระตุกตอนขับรถ", "ย้าย FiveM (และ GTA V) ไปไว้บน SSD/NVMe"));
            else if (hw.DiskType != "Unknown") f.Add(new Finding("OK", "ดิสก์", $"FiveM อยู่บน {hw.FiveMDrive} ({hw.DiskType} {hw.DiskBus})".Trim()));
            if (hw.FreeGB >= 0 && hw.FreeGB < 30) f.Add(new Finding("WARN", "ดิสก์", $"ไดรฟ์ {hw.FiveMDrive} เหลือพื้นที่ {hw.FreeGB} GB", "ควรเหลืออย่างน้อย 30GB สำหรับ cache + pagefile (ใช้ fivem.cache / sys.temp)"));

            if (hw.VbsRunning) f.Add(new Finding("WARN", "ระบบ", "VBS กำลังทำงาน" + (hw.HvciRunning ? " (รวม Memory Integrity)" : ""), "ถ้าต้องการ FPS สูงสุดพิจารณา sys.vbs (ลดความปลอดภัย)"));

            object gm = Reg.Get("HKCU\\Software\\Microsoft\\GameBar", "AutoGameModeEnabled");
            if (gm != null && Reg.ToLong(gm) == 0) f.Add(new Finding("WARN", "เกม", "Game Mode ปิดอยู่", "เปิด game.gamemode"));
            object dvr = Reg.Get("HKCU\\System\\GameConfigStore", "GameDVR_Enabled");
            if (dvr == null || Reg.ToLong(dvr) != 0) f.Add(new Finding("WARN", "เกม", "Game DVR (บันทึกเบื้องหลัง) อาจเปิดอยู่", "เปิด game.gamedvr"));

            var fm = FiveM.Paths();
            if (!fm.Exists) f.Add(new Finding("WARN", "FiveM", "ไม่พบ FiveM ที่ " + fm.Root, "ติดตั้ง FiveM หรือกำหนดโฟลเดอร์ FiveM เอง"));
            else
            {
                double cache = SafeDelete.SizeMB(Path.Combine(fm.Data, "cache")) + SafeDelete.SizeMB(Path.Combine(fm.Data, "server-cache")) + SafeDelete.SizeMB(Path.Combine(fm.Data, "server-cache-priv"));
                string lvl = cache > 8192 ? "WARN" : "OK";
                f.Add(new Finding(lvl, "FiveM", $"Cache FiveM ขนาด {Math.Round(cache / 1024, 1)} GB", lvl == "WARN" ? "กด 'ล้าง Cache FiveM'" : ""));
                if (!File.Exists(fm.Settings[0])) f.Add(new Finding("INFO", "FiveM", "ยังไม่พบ gta5_settings.xml", "เข้าเกม 1 ครั้งเพื่อให้สร้างไฟล์ ก่อนใช้ fivem.graphics"));
            }
            double tmp = SafeDelete.SizeMB(Path.GetTempPath());
            if (tmp > 2048) f.Add(new Finding("WARN", "ระบบ", $"โฟลเดอร์ Temp ขนาด {Math.Round(tmp / 1024, 1)} GB", "เปิด sys.temp"));

            try
            {
                int st = Startup.Items().Count(x => x.Enabled);
                if (st > 8) f.Add(new Finding("WARN", "ระบบ", $"มีโปรแกรมเปิดพร้อม Windows {st} ตัว", "หน้า เครื่องมือ > โปรแกรมเปิดพร้อม Windows"));
            }
            catch { }

            try
            {
                var skip = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "Memory Compression", "System", "MsMpEng", "MsMpEngCP", "dwm", "explorer", "svchost", "csrss", "lsass", "audiodg", "Registry", "services", "wininit", "Idle", "FrameX", "5M Optimizer" };
                var heavy = Process.GetProcesses()
                    .Select(p => { try { var r = new { Name = p.ProcessName, WS = p.WorkingSet64 }; p.Dispose(); return r; } catch { p.Dispose(); return null; } })
                    .Where(x => x != null && !skip.Contains(x.Name) && !x.Name.StartsWith("vmmem", StringComparison.OrdinalIgnoreCase) && !x.Name.StartsWith("FiveM", StringComparison.OrdinalIgnoreCase))
                    .GroupBy(x => x.Name).Select(g => new { g.Key, MB = g.Sum(x => x.WS) / 1048576 })
                    .Where(x => x.MB > 800).OrderByDescending(x => x.MB).Take(5);
                foreach (var h in heavy) f.Add(new Finding("INFO", "โปรแกรม", $"{h.Key} ใช้ RAM {h.MB} MB", "ปิดก่อนเล่น หรือเพิ่มใน booster.killbg"));
            }
            catch { }

            // ---- ตรวจเชิงลึก
            if (hw.VramMB > 0)
            {
                string lvl = hw.VramMB < 3500 ? "WARN" : "OK";
                f.Add(new Finding(lvl, "VRAM", $"การ์ดจอแยกมี VRAM {hw.VramMB / 1024:0.#} GB", lvl == "WARN" ? "VRAM น้อยสำหรับเซิร์ฟเวอร์ที่มี MLO/รถ addon — ใช้กราฟิก 'Auto (ตาม VRAM)' และ TextureQuality Normal" : "ดูการใช้ VRAM จริงระหว่างเล่นด้วย 'วัด FPS' หรือ 'Live monitor'"));
            }
            if (hw.DisplayOnIgpu) f.Add(new Finding("BAD", "จอ", "จอต่อกับการ์ดจอออนบอร์ด (ช่องเมนบอร์ด) ไม่ใช่การ์ดจอแยก", "ย้ายสาย HDMI/DisplayPort ไปเสียบที่การ์ดจอแยก (ช่องแนวนอนด้านล่างของเคส) — FPS ต่างกันหลายเท่า"));
            if (hw.GtaPath != "")
            {
                if (hw.GtaDiskType == "HDD") f.Add(new Finding("BAD", "ดิสก์", $"GTA V อยู่บน {hw.GtaDrive} ซึ่งเป็น HDD ({hw.GtaPath})", "ย้าย GTA V ไป SSD (Steam/Epic: ย้ายโฟลเดอร์เกมได้จาก launcher) แล้วตั้ง path ใหม่ใน FiveM — ไฟล์ texture ของเกมอ่านจาก GTA V"));
                else if (hw.GtaDiskType != "Unknown") f.Add(new Finding("OK", "ดิสก์", $"GTA V อยู่บน {hw.GtaDrive} ({hw.GtaDiskType})"));
            }
            if (hw.PagefileOff) f.Add(new Finding("BAD", "RAM", "ปิด pagefile อยู่ — FiveM crash ง่ายเมื่อ RAM เต็ม (ERR_MEM_*)", "เปิด sys.pagefile (System managed) — ปิด pagefile ไม่ได้ทำให้เร็วขึ้น"));
            else if (!hw.PagefileAuto && hw.PagefileMB > 0 && hw.PagefileMB < 8192 && hw.RamGB < 32) f.Add(new Finding("WARN", "RAM", $"pagefile ถูกจำกัดไว้ {hw.PagefileMB / 1024.0:0.#} GB", "เปิด sys.pagefile (System managed หรือ fixed อย่างน้อย 16GB)"));

            // ---- จอที่ตั้งต่ำกว่าที่รองรับ (อ่านจาก mode list ของจอจริง — แม่นกว่า WMI)
            try
            {
                foreach (var s in Display.Screens().Where(x => x.MaxHz > x.Hz + 5))
                    f.Add(new Finding("BAD", "จอ", $"{s.Name}: ตั้งไว้ {s.Hz}Hz แต่จอรองรับถึง {s.MaxHz}Hz ที่ {s.Width}x{s.Height}", "เปิด sys.refresh — เห็นผลทันที (เกมแสดงบนจอได้ไม่เกิน refresh rate)"));
            }
            catch { }
            // ---- TRIM
            try
            {
                object tr = Reg.Get("HKLM\\SYSTEM\\CurrentControlSet\\Control\\FileSystem", "DisableDeleteNotification");
                if (tr != null && Reg.ToLong(tr) != 0 && hw.DiskType != "HDD") f.Add(new Finding("WARN", "ดิสก์", "TRIM ของ SSD ถูกปิดอยู่ — SSD จะเขียนช้าลงเรื่อย ๆ", "เปิด sys.trim"));
            }
            catch { }
            // ---- Fault Tolerant Heap ค้างกับ FiveM
            try
            {
                var fth = Fth.FiveMState();
                if (fth.Count > 0) f.Add(new Finding("WARN", "FiveM", $"Windows เปิดโหมดกันพัง (Fault Tolerant Heap) ให้ FiveM อยู่ {fth.Count} รายการ — ทำให้ช้าลงถาวร", "เปิด fivem.fth (เกิดจาก FiveM เคย crash บ่อย — ดู 'ตรวจ crash' ด้วย)"));
            }
            catch { }
            if (hw.Bar1MB > 0 && hw.VramMB > 2048)
            {
                if (hw.Bar1MB <= 256) f.Add(new Finding("INFO", "GPU", "Resizable BAR ปิดอยู่ (BAR1 = 256 MB)", "เปิดใน BIOS: Above 4G Decoding + Resizable BAR (ปิด CSM) — ผลกับ GTA V/FiveM ไม่แน่นอน บางเครื่องดีขึ้นเล็กน้อย วัด FPS เทียบก่อน/หลัง"));
                else f.Add(new Finding("OK", "GPU", $"Resizable BAR เปิดอยู่ (BAR1 {hw.Bar1MB / 1024.0:0.#} GB)"));
            }
            var (dpc, isr, dpcMax) = SampleDpc(3);
            if (dpc >= 0)
            {
                if (dpc >= 2 || isr >= 2 || dpcMax >= 5) f.Add(new Finding("WARN", "DPC", $"ตอนเครื่องว่าง driver ใช้ CPU สูง: DPC {dpc:0.0}% (สูงสุด {dpcMax:0.0}%) / ISR {isr:0.0}%", "มักเป็น driver Wi-Fi/LAN/เสียง/USB/RGB — อัปเดต driver chipset และ LAN/Wi-Fi จากเว็บผู้ผลิตเมนบอร์ด, ใช้ LatencyMon หาตัว driver"));
                else f.Add(new Finding("OK", "DPC", $"DPC {dpc:0.0}% / ISR {isr:0.0}% ตอนเครื่องว่าง (ปกติ)"));
            }
            try { f.AddRange(Doctor.ConflictFindings()); } catch { }
            try { f.AddRange(FiveMInsight.ExtraFindings()); } catch { }
            return f;
        }

        /// <summary>config แนะนำ: เริ่มจาก Balanced แล้วปรับตามเครื่อง</summary>
        public static (JObj config, List<string> notes) Recommend(Hardware hw)
        {
            var cfg = Engine.LoadPreset("balanced");
            cfg["name"] = "Recommended";
            cfg["description"] = "ปรับจาก Balanced ตามสเป็กเครื่องนี้";
            var tw = cfg.Obj("tweaks");
            var notes = new List<string>();
            void T(string id, bool on, string why)
            {
                if (!(tw[id] is JObj)) tw[id] = new JObj { ["enabled"] = false };
                tw.Obj(id)["enabled"] = on;
                notes.Add($"{(on ? "+" : "-")} {id} : {why}");
            }
            void Pm(string id, string k, object v)
            {
                if (!(tw[id] is JObj)) tw[id] = new JObj { ["enabled"] = false };
                if (!(tw.Obj(id)["params"] is JObj)) tw.Obj(id)["params"] = new JObj();
                tw.Obj(id).Obj("params")[k] = v;
            }

            if (hw.DiskType == "HDD") { T("sys.sysmain", false, "ใช้ HDD — SysMain ช่วยโหลดเร็วขึ้น"); T("sys.search", false, "HDD"); }
            else if (hw.DiskType == "SSD" && hw.RamGB >= 16) T("sys.sysmain", true, "ใช้ SSD — SysMain ไม่จำเป็นและทำให้เกิด I/O spike");
            if (hw.RamGB > 0 && hw.RamGB < 16) T("sys.memcompress", false, $"RAM {hw.RamGB}GB — Memory compression ยังช่วยอยู่");
            if (hw.RamGB >= 16) T("booster.memory", true, $"RAM {hw.RamGB}GB — ล้าง standby ช่วยลด stutter หลังเล่นนาน");
            if (hw.IsLaptop)
            {
                Pm("power.plan", "ApplyOnBattery", false); Pm("power.plan", "DisableIdle", false);
                T("fivem.gpupref", true, "โน้ตบุ๊ก — บังคับใช้การ์ดจอแยก");
                notes.Add("  power.plan : โน้ตบุ๊ก ไม่ปรับค่าตอนใช้แบตเตอรี่ / power.hibernate ข้ามบนโน้ตบุ๊ก");
            }
            if (hw.IsDualCcdX3D)
            {
                T("booster.live", true, "X3D 2 CCD — ผูก FiveM กับ CCD ที่มี V-Cache");
                if (Fmo.IsInstalledCopy || File.Exists(AutoMode.InstalledExe)) T("auto.watch", true, "X3D 2 CCD — ตั้ง affinity อัตโนมัติทุกครั้งที่เปิดเกม");
            }
            if (!Fmo.Win.IsWin11 && Booster.IsHybrid() && (Fmo.IsInstalledCopy || File.Exists(AutoMode.InstalledExe)))
                T("auto.watch", true, "CPU P-core + E-core บน Windows 10 — ให้เกมใช้เฉพาะ P-core ทุกครั้งที่เปิดเกม (Affinity=auto)");
            if (hw.HasNvidia) notes.Add("  gpu.nvidia : มีการ์ด NVIDIA — ดาวน์โหลดที่หน้า เครื่องมือ > NVIDIA Profile Inspector แล้วติ๊กเอง");
            if (hw.HasAmdGpu) T("gpu.amd", true, "มีการ์ด AMD Radeon แยก — ปิด ULPS/FRTC (ค่า community)");
            if (hw.PagefileOff || (!hw.PagefileAuto && hw.PagefileMB > 0 && hw.PagefileMB < 8192)) T("sys.pagefile", true, "pagefile ถูกปิด/เล็กเกินไป — กัน FiveM crash เมื่อ RAM เต็ม");
            try { if (Display.Screens().Any(x => x.MaxHz > x.Hz + 5)) T("sys.refresh", true, "จอตั้งไว้ต่ำกว่า refresh rate ที่รองรับ"); } catch { }
            try { if (Fth.FiveMState().Count > 0) T("fivem.fth", true, "Windows เปิด Fault Tolerant Heap ให้ FiveM (ทำให้ช้า)"); } catch { }
            // ถ้าอ่านการ์ดจอไม่ได้ อย่าลดกราฟิก
            if (hw.GpuReadOk && !hw.HasDedicated) { T("fivem.graphics", true, "ไม่มีการ์ดจอแยก — ลดกราฟิกในเกม"); Pm("fivem.graphics", "Profile", "FPS"); }
            else if (!hw.GpuReadOk) notes.Add("  fivem.graphics : อ่านข้อมูลการ์ดจอไม่ได้ — ไม่ปรับกราฟิกอัตโนมัติ");
            if (hw.VbsRunning) notes.Add("  sys.vbs : VBS ทำงานอยู่ — ถ้ายอมลดความปลอดภัย ติ๊กเองเพื่อ FPS เพิ่ม");
            if (hw.CpuOld) notes.Add("  cpu.mitigations : CPU รุ่นเก่า — ติ๊กเองได้ถ้ายอมรับความเสี่ยง");
            if (Fmo.IsInstalledCopy || File.Exists(AutoMode.InstalledExe)) T("fivem.autoclean", true, "ล้าง cache อัตโนมัติทุกสัปดาห์");
            else T("fivem.autoclean", false, "ยังไม่ได้ติดตั้งโปรแกรม — ตั้งเวลาไม่ได้");
            return (cfg, notes);
        }

        // ---------------------------------------------------------------- self-test regex (เรียกด้วย --selftest)
        public static List<string> SelfTest()
        {
            var fails = new List<string>();
            void Gen(string cpu, int want) { int g = IntelGen(cpu); if (g != want) fails.Add($"IntelGen('{cpu}') = {g} (ต้องเป็น {want})"); }
            Gen("13th Gen Intel(R) Core(TM) i7-13700K", 13);
            Gen("11th Gen Intel(R) Core(TM) i7-1165G7 @ 2.80GHz", 11);
            Gen("12th Gen Intel(R) Core(TM) i5-1240P", 12);
            Gen("Intel(R) Core(TM) i7-9700K CPU @ 3.60GHz", 9);
            Gen("Intel(R) Core(TM) Ultra 7 265K", 102);
            void Gpu(string name, bool integrated) { if (IsIntegrated(name) != integrated) fails.Add($"IsIntegrated('{name}') = {!integrated} (ต้องเป็น {integrated})"); }
            Gpu("Intel(R) UHD Graphics 770", true);
            Gpu("Intel(R) HD Graphics 620", true);
            Gpu("Intel(R) Iris(R) Xe Graphics", true);
            Gpu("Intel(R) Arc(TM) Graphics", true);
            Gpu("Intel(R) Arc(TM) 140V GPU (16GB)", true);
            Gpu("Radeon(TM) Vega 8 Graphics", true);
            Gpu("AMD Radeon(TM) Vega 8 Graphics", true);
            Gpu("AMD Radeon 780M Graphics", true);
            Gpu("AMD Radeon(TM) Graphics", true);
            Gpu("Microsoft Basic Display Adapter", true);
            Gpu("Parsec Virtual Display Adapter", true);
            Gpu("AMD Radeon RX 7800 XT", false);
            Gpu("AMD Radeon RX 7600", false);
            Gpu("Radeon RX Vega 64", false);
            Gpu("AMD Radeon RX Vega 64", false);
            Gpu("Intel(R) Arc(TM) A770 Graphics", false);
            Gpu("NVIDIA GeForce RTX 4070", false);
            if (!Booster.IsDualCcdX3D("AMD Ryzen 9 7950X3D 16-Core Processor")) fails.Add("X3D 7950X3D");
            if (Booster.IsDualCcdX3D("AMD Ryzen 7 7800X3D 8-Core Processor")) fails.Add("X3D 7800X3D ต้องไม่ใช่ 2 CCD");

            // รหัสเซิร์ฟเวอร์
            void Code(string inp, string want) { string g = ServerProfiles.NormalizeCode(inp); if (g != want) fails.Add($"NormalizeCode('{inp}') = {g ?? "null"} (ต้องเป็น {want ?? "null"})"); }
            Code("cfx.re/join/abc123", "cfx.re/join/abc123");
            Code("https://cfx.re/join/AbC123/", "cfx.re/join/abc123");
            Code("abc123", "cfx.re/join/abc123");
            Code("1.2.3.4:30120", "1.2.3.4:30120");
            Code("1.2.3.4:99999", null);
            Code("abc123&calc", null);
            Code("../../x", null);

            // โค้ดแชร์: เข้ารหัส-ถอดกลับได้ และไม่พา path ติดไป
            try
            {
                var cfg = Engine.LoadPreset("Balanced");
                var fd = cfg.Obj("tweaks").Obj("fivem.defender");
                if (fd != null) { fd["enabled"] = true; fd["params"] = new JObj { ["ExtraPaths"] = new List<object> { "C:\\secret" } }; }
                string code = Share.Encode(cfg);
                var (back, _) = Share.Decode("ข้อความ " + code + " \n");
                int want = Catalog.All.Count(t => Engine.Enabled(cfg, t.Id)), got = Catalog.All.Count(t => Engine.Enabled(back, t.Id));
                if (want != got) fails.Add($"Share round-trip: เปิด {got} จาก {want}");
                if (Json.Serialize(back, false).Contains("secret")) fails.Add("Share: path ส่วนตัวหลุดไปในโค้ด");
                try { Share.Decode("5MO1-%%%"); fails.Add("Share: โค้ดเสียต้อง error"); } catch (FmoException) { }
                // โค้ดใหม่ขึ้นต้น FX1- และโค้ดเดิม (5MO1-, ก่อน 2.2) ยังนำเข้าได้
                if (!code.StartsWith("FX1-", StringComparison.Ordinal)) fails.Add("Share: โค้ดใหม่ต้องขึ้นต้นด้วย FX1-");
                var (old, _) = Share.Decode("5MO1-" + code.Substring("FX1-".Length));
                if (Catalog.All.Count(t => Engine.Enabled(old, t.Id)) != want) fails.Add("Share: โค้ดเดิม 5MO1- นำเข้าไม่ได้");
            }
            catch (Exception e) { fails.Add("Share: " + e.Message); }
            CrosshairSelfTest.Run(fails);   // crosshair: ค่าเสีย / โค้ดแชร์ / โค้ด Valorant

            // ตัวคำนวณ FPS: 990 เฟรม 10 ms + 10 เฟรม 50 ms -> avg ≈ 92.6 FPS, 1% low = 20 FPS
            using (var fm = new FrameMeter("selftest"))
            {
                fm.Feed("Application,ProcessID,SwapChainAddress,Runtime,SyncInterval,PresentFlags,MsBetweenPresents");
                for (int i = 0; i < 990; i++) fm.Feed("FiveM_GTAProcess.exe,1,0x0,DXGI,0,0,10.0");
                for (int i = 0; i < 10; i++) fm.Feed("FiveM_GTAProcess.exe,1,0x0,DXGI,0,0,50.0");
                fm.Feed("garbage,line");
                var r = fm.Summary();
                if (r.Frames != 1000 || Math.Abs(r.AvgFps - 1000.0 * 1000 / (990 * 10 + 10 * 50)) > 0.5 || Math.Abs(r.Low1Fps - 20) > 0.5)
                    fails.Add($"FrameMeter: frames {r.Frames} avg {r.AvgFps:0.0} low {r.Low1Fps:0.0}");
            }

            // เฟรมกระตุก: 10 ms ปกติ, แทรก 40 ms 3 ครั้ง (นับ) + 20 ms 1 ครั้ง (ไม่ถึง 25 ms ไม่นับ) + 40 ms ตอนต้น (ยังไม่มีค่าปกติ ไม่นับ)
            using (var fm = new FrameMeter("selftest"))
            {
                fm.Feed("Application,MsBetweenPresents");
                long t = 0;
                void F(double ms) { t += (long)ms; fm.FakeNow = t; fm.Feed("x," + ms.ToString(Fmo.IC)); }
                F(40);
                for (int i = 0; i < 300; i++) { F(i == 100 || i == 200 || i == 250 ? 40 : i == 150 ? 20 : 10); }
                if (fm.HitchCount != 3 || fm.Hitches().Count != 3) fails.Add($"FrameMeter hitch: นับได้ {fm.HitchCount} (ต้อง 3)");
            }

            // สาเหตุกระตุก: Defender ใช้ CPU เฉพาะวินาทีที่กระตุก -> ต้องเป็นผู้ต้องสงสัย, Discord ใช้ GPU ตลอด -> ไม่ใช่
            try
            {
                var t0 = new DateTime(2026, 1, 1, 20, 0, 0);
                var samples = new List<MonSample>(); var hitches = new List<DateTime>();
                for (int i = 0; i < 120; i++)
                {
                    bool bad = i % 10 == 5;
                    var s = new MonSample { Time = t0.AddSeconds(i), CpuUtil = 40, Others = new List<ProcLoad> { new ProcLoad { Name = "Discord", Cpu = 1, Gpu = 12, IoMBps = 0 } } };
                    if (bad) { s.Others.Add(new ProcLoad { Name = "MsMpEng", Cpu = 30, Gpu = 0, IoMBps = 40 }); hitches.Add(t0.AddSeconds(i).AddMilliseconds(-400)); }
                    samples.Add(s);
                }
                var rep = Stutter.Analyze(samples, hitches, hitches.Count, 2);
                if (!rep.Suspects.Any(x => x.Key == "cpu:msmpeng")) fails.Add("Stutter: ไม่เจอ MsMpEng ที่ใช้ CPU ตอนกระตุก");
                if (rep.Suspects.Any(x => x.Key.EndsWith(":discord", StringComparison.Ordinal))) fails.Add("Stutter: Discord ที่ทำงานตลอดไม่ควรถูกสงสัย");
                if (rep.HitchSeconds != 12) fails.Add($"Stutter: วินาทีที่กระตุก {rep.HitchSeconds} (ต้อง 12)");
                var back = Stutter.Report.From(Json.Parse(Json.Serialize(rep.ToJObj(), false)) as JObj);
                if (back == null || back.Suspects.Count != rep.Suspects.Count) fails.Add("Stutter: JSON round-trip");
            }
            catch (Exception e) { fails.Add("Stutter: " + e.Message); }

            // profiler: X + B/E, ชื่อ resource จาก url / "(res)" / args.resource, event ซ้อนไม่นับซ้ำ, เฟรมจาก event "Frame"
            try
            {
                var ev = new List<object>();
                JObj E(string ph, string name, double ts, double dur = -1, JObj args = null)
                {
                    var o = new JObj { ["ph"] = ph, ["name"] = name, ["ts"] = ts, ["pid"] = 1L, ["tid"] = 1L };
                    if (dur >= 0) o["dur"] = dur; if (args != null) o["args"] = args; return o;
                }
                for (int i = 0; i < 20; i++)
                {
                    double f0 = i * 10000;   // เฟรมละ 10 ms (µs)
                    ev.Add(E("X", "Frame", f0, 10000));
                    ev.Add(E("X", "tick (heavyhud)", f0 + 100, 2000));
                    ev.Add(E("X", "inner", f0 + 200, 1000, new JObj { ["data"] = new JObj { ["url"] = "@heavyhud/client.lua" } }));   // ซ้อนใน tick เดียวกัน
                    ev.Add(E("B", "event: x", f0 + 3000, -1, new JObj { ["resource"] = "phone" }));
                    ev.Add(E("E", "", f0 + 3500));
                }
                var r = ScriptProfiler.AnalyzeJson(new JObj { ["traceEvents"] = ev }, 500);
                var hud = r.Resources.FirstOrDefault(x => x.Name == "heavyhud"); var ph2 = r.Resources.FirstOrDefault(x => x.Name == "phone");
                if (!r.FramesFromFile || r.Frames != 20) fails.Add($"Profiler: frames {r.Frames}");
                if (hud == null || Math.Abs(hud.MsPerFrame - 2.0) > 0.01) fails.Add($"Profiler: heavyhud {hud?.MsPerFrame:0.000} ms/เฟรม (ต้อง 2.0)");
                if (ph2 == null || Math.Abs(ph2.MsPerFrame - 0.5) > 0.01) fails.Add($"Profiler: phone {ph2?.MsPerFrame:0.000} ms/เฟรม (ต้อง 0.5)");
                if (Math.Abs(r.AvgFrameMs - 10) > 0.01 || Math.Abs(r.ScriptMsPerFrame - 2.5) > 0.01) fails.Add($"Profiler: frame {r.AvgFrameMs:0.00} script {r.ScriptMsPerFrame:0.00}");
                // .cpuprofile: node 2 (@mapres) ได้ 2 sample, node 3 (ไม่มี url — ใช้ของ parent = mapres) 1 sample
                var cp = new JObj
                {
                    ["nodes"] = new List<object>
                    {
                        new JObj { ["id"] = 1L, ["callFrame"] = new JObj { ["functionName"] = "(root)", ["url"] = "" }, ["children"] = new List<object> { 2L } },
                        new JObj { ["id"] = 2L, ["callFrame"] = new JObj { ["functionName"] = "tick", ["url"] = "@mapres/c.lua" }, ["children"] = new List<object> { 3L } },
                        new JObj { ["id"] = 3L, ["callFrame"] = new JObj { ["functionName"] = "draw", ["url"] = "" } },
                    },
                    ["samples"] = new List<object> { 2L, 3L, 2L, 1L },
                    ["timeDeltas"] = new List<object> { 0L, 1000L, 1000L, 1000L }
                };
                var r2 = ScriptProfiler.AnalyzeJson(cp, 1);
                var map = r2.Resources.FirstOrDefault(x => x.Name == "mapres");
                if (map == null || Math.Abs(map.TotalMs - 3.0) > 0.01) fails.Add($"Profiler cpuprofile: mapres {map?.TotalMs:0.00} ms (ต้อง 3.0)");
            }
            catch (Exception e) { fails.Add("Profiler: " + e.Message); }

            // คอขวด: GPUBusy/frame ≥ 0.9 = ติดการ์ดจอ, ≤ 0.7 = ติด CPU (PresentMon 2 มีคอลัมน์ GPUBusy)
            using (var fm = new FrameMeter("selftest"))
            {
                fm.Feed("Application,FrameTime,CPUBusy,GPUBusy");
                for (int i = 0; i < 300; i++) fm.Feed(i < 200 ? "x,10.0,9.5,5.0" : "x,10.0,4.0,9.8");   // 200 ติด CPU, 100 ติดการ์ดจอ
                var r = fm.Summary();
                if (Math.Abs(r.CpuBoundPct - 66.7) > 0.5 || Math.Abs(r.GpuBoundPct - 33.3) > 0.5) fails.Add($"FrameMeter bound: CPU {r.CpuBoundPct:0.0}% GPU {r.GpuBoundPct:0.0}%");
            }

            // P-core: class สูงสุด = P-core, CPU ที่ทุก core class เดียวกัน = ไม่ใช่ hybrid
            {
                var hybrid = new List<(int, int)> { (0, 1), (1, 1), (2, 1), (3, 1), (4, 0), (5, 0) };
                if (Booster.PCoreMask(hybrid) != 0xF) fails.Add($"PCoreMask hybrid: 0x{Booster.PCoreMask(hybrid) ?? 0:X}");
                if (Booster.PCoreMask(new List<(int, int)> { (0, 0), (1, 0) }) != null) fails.Add("PCoreMask: CPU ธรรมดาต้องได้ null");
            }

            // FPS เป้าหมาย: ต่ำกว่าเป้า -> ลด 1 ขั้น / รอบถัดไปดีขึ้น -> เก็บ / ไม่ดีขึ้น -> คืนค่าเดิม / ติด CPU ที่กราฟิกต่ำแล้ว -> หยุด
            try
            {
                var st = new AutoTune.State();
                var (m1, g1) = AutoTune.Decide(st, "S", "Balanced", "Balanced", 45, 30, 60, true);
                if (g1 != "Competitive" || st.PendTo != "Competitive" || m1 == null) fails.Add($"AutoTune step: {g1}");
                var (_, g2) = AutoTune.Decide(st, "S", "Competitive", "Competitive", 52, 30, 60, false);   // ไม่ได้เข้าผ่าน FrameX -> ยังไม่ตัดสิน
                if (g2 != null || st.PendTo == null) fails.Add("AutoTune: ต้องรอเล่นผ่าน FrameX");
                var (_, g3) = AutoTune.Decide(st, "S", "Competitive", "Competitive", 52, 30, 60, true);   // +15% แต่ยังไม่ถึงเป้า -> เก็บแล้วลดต่อ
                if (g3 != "FPS" || st.PendFrom != "Competitive") fails.Add($"AutoTune keep+step: {g3} from {st.PendFrom}");
                var (_, g4) = AutoTune.Decide(st, "S", "FPS", "FPS", 53, 30, 60, true);                   // +2% -> คืนค่า Competitive แล้วหยุด
                if (g4 != "Competitive" || !st.Done) fails.Add($"AutoTune revert: {g4} done={st.Done}");
                var st2 = new AutoTune.State();
                var (_, g5) = AutoTune.Decide(st2, "S", "Competitive", "Competitive", 40, 85, 60, true);
                if (g5 != null || !st2.Done) fails.Add("AutoTune: ติด CPU ที่ Competitive ต้องหยุด ไม่ลดต่อ");
                var (m6, g6) = AutoTune.Decide(new AutoTune.State(), "S", "Balanced", "Balanced", 70, 30, 60, true);
                if (g6 != null || m6 != null) fails.Add("AutoTune: ถึงเป้าแล้วต้องไม่เปลี่ยน");
            }
            catch (Exception e) { fails.Add("AutoTune: " + e.Message); }

            // แถบปุ่มกด: scan code -> ปุ่ม (ปุ่ม E0 ฝั่งขวา/ลูกศร ได้ชื่อของตัวเอง ไม่ไปติดไฟปุ่มฝั่งซ้าย · มีเดีย/numpad ไม่แสดง)
            void Scan(int make, bool e0, string want) { string k = RawInput.KeyFromScan(make, e0, false); if (k != want) fails.Add($"KeyFromScan(0x{make:X2}, e0={e0}) = {k ?? "null"} (ต้องเป็น {want ?? "null"})"); }
            Scan(0x11, false, "W"); Scan(0x1E, false, "A"); Scan(0x1F, false, "S"); Scan(0x20, false, "D");
            Scan(0x01, false, "Esc"); Scan(0x02, false, "1"); Scan(0x06, false, "5"); Scan(0x07, false, "6"); Scan(0x0B, false, "0");
            Scan(0x2A, false, "Shift"); Scan(0x36, false, "RShift");
            Scan(0x1D, false, "Ctrl"); Scan(0x1D, true, "RCtrl");
            Scan(0x38, false, "Alt"); Scan(0x38, true, "RAlt");
            Scan(0x5B, true, "Win"); Scan(0x39, false, "Space");
            Scan(0x48, true, "Up"); Scan(0x4B, true, "Left"); Scan(0x50, true, "Down"); Scan(0x4D, true, "Right");   // ลูกศร
            Scan(0x48, false, "Num8"); Scan(0x52, false, "Num0"); Scan(0x37, false, "Num*"); Scan(0x35, true, "Num/"); Scan(0x45, false, "NumLock");   // numpad
            Scan(0x37, true, "PrtSc"); Scan(0x46, false, "ScrLk");
            Scan(0x3B, false, "F1"); Scan(0x44, false, "F10"); Scan(0x57, false, "F11"); Scan(0x58, false, "F12");
            Scan(0x29, false, "`"); Scan(0x2B, false, "\\"); Scan(0x23, false, "H"); Scan(0x32, false, "M"); Scan(0x0E, false, "Back");
            Scan(0x5C, true, "RWin"); Scan(0x53, true, "Del"); Scan(0x47, true, "Home");
            foreach (var fk in FrameX.Ui.InputOverlayWindow.FullBoard) if (fk.id == null) fails.Add("FullBoard: id ว่าง");
            Scan(0x2A, true, null); Scan(0x36, true, null);          // Shift ปลอมที่มากับลูกศร
            Scan(0x20, true, null); Scan(0x22, true, null);          // ปุ่มมีเดีย (Mute / Play) ต้องไม่กลายเป็น D / G
            Scan(0x1C, false, "Enter"); Scan(0x1C, true, "NumEnter");
            if (RawInput.KeyFromScan(0x1D, false, true) != "Pause") fails.Add("KeyFromScan: E1 1D ต้องได้ Pause");
            {
                // ทุกปุ่มบนแผงต้องมี scan code ที่ส่งมาถึง (ไม่งั้นเลือกแล้วไม่มีวันติดไฟ)
                var reach = new HashSet<string>();
                for (int mc = 0; mc < 0x80; mc++) foreach (bool e0 in new[] { false, true }) { var k = RawInput.KeyFromScan(mc, e0, false); if (k != null) reach.Add(k); }
                reach.Add("Pause");
                foreach (var fk in FrameX.Ui.InputOverlayWindow.FullBoard) if (!reach.Contains(fk.id)) fails.Add("FullBoard: ปุ่ม " + fk.id + " ไม่มี scan code");
            }

            // ซ่อนตอนพิมพ์แชท: T -> ซ่อน · Enter / Esc -> แสดงต่อ · ปุ่มปล่อยผ่านเสมอ
            {
                var g = new RawInput.ChatGate();
                if (!g.Allow("W", true)) fails.Add("ChatGate: ก่อนกด T ต้องแสดง");
                if (g.Allow("T", true) || !g.Hidden) fails.Add("ChatGate: กด T ต้องซ่อน");
                if (g.Allow("A", true)) fails.Add("ChatGate: ระหว่างพิมพ์แชทต้องไม่แสดง");
                if (!g.Allow("W", false)) fails.Add("ChatGate: ปล่อยปุ่มต้องผ่านเสมอ");
                if (g.Allow("Enter", true) || g.Hidden) fails.Add("ChatGate: Enter ต้องกลับมาแสดง");
                g.Allow("T", true);
                if (g.Allow("NumEnter", true) || g.Hidden) fails.Add("ChatGate: Enter ของ numpad ต้องกลับมาแสดง");
                if (!g.Allow("D", true)) fails.Add("ChatGate: หลัง Enter ต้องแสดง");
                g.Allow("T", true);
                if (g.Allow("Esc", true) || g.Hidden) fails.Add("ChatGate: Esc ต้องกลับมาแสดง");
                var off = new RawInput.ChatGate { Enabled = false };
                if (!off.Allow("T", true) || !off.Allow("A", true) || off.Hidden) fails.Add("ChatGate: ปิดตัวเลือกแล้วต้องแสดงทุกปุ่ม");
            }

            // ค่าตั้งแถบปุ่มกด: ไฟล์ไม่มี / ค่าเสีย -> ค่าเริ่มต้น หรือบีบให้อยู่ในช่วง
            try
            {
                var d = FrameX.Ui.InputOverlaySettings.FromJson(null);
                if (d.Enabled || d.Layout != "full" || d.Corner != "BR" || d.Scale != 1.0 || !d.HideChat || d.Chroma || d.PressColor != FrameX.Ui.InputOverlaySettings.DefaultColor || d.Always || !d.ShowMouse || !d.ShowBg || d.Keys.Count != 17) fails.Add("InputOverlaySettings: ค่าเริ่มต้นผิด");
                var bad = FrameX.Ui.InputOverlaySettings.FromJson(Json.Parse("{\"Enabled\":\"yes\",\"Layout\":\"huge\",\"Corner\":\"Custom\",\"Scale\":\"abc\",\"Opacity\":7,\"PressColor\":\"red\",\"HideChat\":false,\"X\":null}"));
                if (!bad.Enabled || bad.Layout != "full" || bad.Corner != "BR" || bad.Scale != 1.0 || bad.Opacity != 1.0 || bad.PressColor != FrameX.Ui.InputOverlaySettings.DefaultColor || bad.HideChat)
                    fails.Add($"InputOverlaySettings ค่าเสีย: {bad.Layout} {bad.Corner} {bad.Scale} {bad.Opacity} {bad.PressColor} hide={bad.HideChat}");
                var ok = FrameX.Ui.InputOverlaySettings.FromJson(Json.Parse("{\"Layout\":\"custom\",\"Corner\":\"Custom\",\"X\":100,\"Y\":50,\"Scale\":9,\"Opacity\":0,\"PressColor\":\"#3ba7ff\",\"Chroma\":true,\"Always\":1,\"ShowMouse\":false,\"ShowBg\":0,\"Keys\":[\"W\",\"Up\",\"nope\",99,\"W\"]}"));
                if (ok.Layout != "custom" || ok.Corner != "Custom" || ok.X != 100 || ok.Y != 50 || ok.Scale != 2.0 || ok.Opacity != 0.2 || ok.PressColor != "#3BA7FF" || !ok.Chroma || !ok.HideChat || ok.ShowMouse || ok.ShowBg || string.Join(",", ok.Keys) != "W,Up")
                    fails.Add($"InputOverlaySettings: {ok.Layout} {ok.Corner} {ok.X},{ok.Y} {ok.Scale} {ok.Opacity} {ok.PressColor}");
                var rt = FrameX.Ui.InputOverlaySettings.FromJson(ok.ToJson());
                if (rt.Corner != "Custom" || rt.X != 100 || rt.Layout != "custom" || rt.PressColor != "#3BA7FF" || !rt.Always || rt.ShowMouse || rt.ShowBg || string.Join(",", rt.Keys) != "W,Up") fails.Add("InputOverlaySettings: บันทึกแล้วอ่านกลับไม่ตรง");
            }
            catch (Exception e) { fails.Add("InputOverlaySettings: " + e.Message); }
            return fails;
        }

        // ---------------------------------------------------------------- compat check (เครื่องที่ผู้พัฒนาไม่มี: Win11 / NVIDIA / laptop)
        /// <summary>อ่านสถานะ + จำลอง (dry-run) ทุก tweak ที่รองรับเครื่องนี้ บันทึก error จริงไว้ — ไม่แก้ไขเครื่อง</summary>
        public static List<string> CompatCheck(Action<string> step = null)
        {
            var outp = new List<string>();
            var w = Fmo.Win;
            outp.Add($"เครื่อง: {w.OSName} build {w.Build} | FrameX {Installer.Version}");
            try { var hw = Detect(); outp.Add($"GPU: {string.Join(" + ", hw.Gpus.Select(g => g.Name))} | CPU: {hw.CpuName}"); } catch (Exception e) { outp.Add("FAIL Detect: " + e.Message); }
            int na = 0, ok = 0, fail = 0;
            var oldSink = Fmo.ConsoleSink;
            try
            {
                foreach (var t in Catalog.All)
                {
                    if (!t.Supported(w)) { na++; continue; }
                    step?.Invoke(t.Id);
                    var p = new P(Engine.MergeParams(t, null));
                    // 1) อ่านสถานะ (เหมือน Engine.State แต่เก็บ exception)
                    bool saveDry = Fmo.DryRun, saveSilent = Fmo.Silent;
                    string stErr = null;
                    try
                    {
                        Fmo.DryRun = true; Fmo.Silent = true;
                        if (t.Test != null) t.Test(p);
                        else if (t.Registry != null) t.Registry(p).ToList();
                    }
                    catch (Exception e) { e = Engine.Unwrap(e); if (!(e is SkipException)) stErr = e.GetType().Name + ": " + e.Message; }
                    finally { Fmo.DryRun = saveDry; Fmo.Silent = saveSilent; }
                    // 2) จำลอง apply (Booster/Auto = งานจริงครั้งเดียว ข้าม)
                    string dryErr = null, dryRes = "-";
                    if (t.Category != "Booster" && !t.Id.StartsWith("auto.", StringComparison.Ordinal))
                    {
                        var errs = new List<string>();
                        var oldLog = Fmo.LogSink;
                        // เก็บข้อความ error ระหว่างจำลอง (CLI: ไม่พิมพ์ log จำลองยาว ๆ / GUI: ยังส่งต่อเข้าแท็บบันทึก)
                        Fmo.ConsoleSink = (line, lv) => { if (lv == LogLevel.ERR) errs.Add(line); };
                        if (oldLog != null) Fmo.LogSink = (line, lv) => { if (lv == LogLevel.ERR) errs.Add(line); oldLog(line, lv); };
                        bool q = Fmo.Quiet; Fmo.Quiet = false;
                        try { dryRes = Engine.RunSingle(t.Id, null, true); }
                        catch (Exception e) { dryErr = Engine.Unwrap(e).Message; }
                        finally { Fmo.ConsoleSink = oldSink; Fmo.LogSink = oldLog; Fmo.Quiet = q; }
                        if (dryRes == "Failed" && dryErr == null) dryErr = errs.LastOrDefault() ?? "Failed";
                    }
                    if (stErr == null && dryErr == null) { ok++; continue; }
                    fail++;
                    if (stErr != null) outp.Add($"FAIL {t.Id} สถานะ: {stErr}");
                    if (dryErr != null) outp.Add($"FAIL {t.Id} จำลอง: {FiveMInsight.Redact(dryErr)}");
                }
            }
            finally { Fmo.ConsoleSink = oldSink; }
            outp.Add($"สรุป: ผ่าน {ok} · ผิดพลาด {fail} · ไม่รองรับเครื่องนี้ {na}");
            try
            {
                string f = Path.Combine(Fmo.Root, "logs", $"compat_{DateTime.Now:yyyyMMdd_HHmm}.txt");
                File.WriteAllLines(f, outp, new System.Text.UTF8Encoding(true));
                outp.Add("บันทึกผลไว้ที่ " + f);
            }
            catch { }
            return outp;
        }
    }
}
