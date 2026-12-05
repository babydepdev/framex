using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Management;
using System.Net.NetworkInformation;
using System.Text;
using System.Text.RegularExpressions;
using FrameX.Core;

namespace FrameX.Tweaks
{
    /// <summary>
    /// ข้อมูลเครื่องสำหรับหน้า "ข้อมูลเครื่อง" (ดูอย่างเดียว) — ไม่แสดงข้อมูลที่ระบุตัวตน (ชื่อเครื่อง / ผู้ใช้ / IP / MAC / serial)
    /// เพราะผู้ใช้มักแคปหน้าจอนี้ไปถามในกลุ่ม
    /// </summary>
    public static class SysInfo
    {
        public sealed class Item
        {
            public string Label, Value, Level;   // Level: null / OK / WARN / BAD (ใส่สีค่า)
            public double Score = -1;           // 0-100 = วาดเป็นแถบ (การ์ดคอขวด)
            public Item(string l, string v, string lv = null) { Label = l; Value = v; Level = lv; }
        }

        public sealed class Section
        {
            public string Title, Icon;
            public List<Item> Items = new List<Item>();
            public Section(string t, string icon) { Title = t; Icon = icon; }
            public void Add(string l, string v, string lv = null) { if (!string.IsNullOrWhiteSpace(v)) Items.Add(new Item(l, v.Trim(), lv)); }
        }

        private static string S(ManagementBaseObject o, string k) { try { return Convert.ToString(o?[k], CultureInfo.InvariantCulture)?.Trim() ?? ""; } catch { return ""; } }
        private static long L(ManagementBaseObject o, string k) { try { return o?[k] == null ? 0 : Convert.ToInt64(o[k], CultureInfo.InvariantCulture); } catch { return 0; } }
        /// <summary>"Intel(R) Core(TM) i5-14400F CPU @ 2.50GHz" -> "Intel Core i5-14400F"</summary>
        private static string Clean(string s)
        {
            s = Regex.Replace(s ?? "", @"\((R|TM)\)", "", RegexOptions.IgnoreCase);
            s = Regex.Replace(s, @"\s+CPU\s+@.*$", "");
            return Regex.Replace(s, @"\s{2,}", " ").Trim();
        }
        private static string Gb(double bytes) => bytes >= 1024d * 1024 * 1024 * 1024 ? $"{bytes / 1099511627776d:0.##} TB" : $"{bytes / 1073741824d:0.#} GB";
        private static DateTime? WmiDate(string s) { try { return string.IsNullOrEmpty(s) ? (DateTime?)null : ManagementDateTimeConverter.ToDateTime(s); } catch { return null; } }

        public static List<Section> Collect()
        {
            var list = new List<Section>();
            Hardware hw = null;
            try { hw = Diagnostics.Detect(); } catch { }

            // ---------------- ระบบ
            var sys = new Section("ระบบ", "");
            try
            {
                var os = Wmi.First("SELECT Caption, InstallDate, LastBootUpTime FROM Win32_OperatingSystem");
                var w = Fmo.Win;
                string ubr = "";
                try { using (var k = Reg.Open("HKLM\\SOFTWARE\\Microsoft\\Windows NT\\CurrentVersion")) ubr = Convert.ToString(k?.GetValue("UBR"), CultureInfo.InvariantCulture); } catch { }
                sys.Add("Windows", $"{S(os, "Caption").Replace("Microsoft ", "")} {w.Display}");
                sys.Add("Build", w.Build + (ubr != "" ? "." + ubr : ""));
                var inst = WmiDate(S(os, "InstallDate")); if (inst.HasValue) sys.Add("ติดตั้งเมื่อ", inst.Value.ToString("d MMM yyyy", new CultureInfo("th-TH")));
                var boot = WmiDate(S(os, "LastBootUpTime"));
                if (boot.HasValue) { var up = DateTime.Now - boot.Value; sys.Add("เปิดเครื่องมาแล้ว", up.TotalDays >= 1 ? $"{(int)up.TotalDays} วัน {up.Hours} ชม." : $"{up.Hours} ชม. {up.Minutes} นาที", up.TotalDays >= 7 ? "WARN" : null); }
                var cs = Wmi.First("SELECT Manufacturer, Model FROM Win32_ComputerSystem");
                string model = $"{S(cs, "Manufacturer")} {S(cs, "Model")}".Trim();
                if (!Regex.IsMatch(model, "To Be Filled|System manufacturer|System Product Name|Default string", RegexOptions.IgnoreCase)) sys.Add("รุ่นเครื่อง", model);
                var bb = Wmi.First("SELECT Manufacturer, Product FROM Win32_BaseBoard");
                sys.Add("เมนบอร์ด", $"{S(bb, "Manufacturer")} {S(bb, "Product")}");
                var bios = Wmi.First("SELECT SMBIOSBIOSVersion, ReleaseDate FROM Win32_BIOS");
                var bd = WmiDate(S(bios, "ReleaseDate"));
                sys.Add("BIOS", S(bios, "SMBIOSBIOSVersion") + (bd.HasValue ? $" ({bd.Value:yyyy-MM-dd})" : ""), bd.HasValue && (DateTime.Now - bd.Value).TotalDays > 3 * 365 ? "WARN" : null);
                sys.Add("ประเภท", w.IsLaptop ? "โน้ตบุ๊ก" : "เดสก์ท็อป");
            }
            catch { }
            list.Add(sys);

            // ---------------- CPU
            var cpu = new Section("CPU", "");
            try
            {
                var p = Wmi.First("SELECT Name, NumberOfCores, NumberOfLogicalProcessors, MaxClockSpeed, L2CacheSize, L3CacheSize, SocketDesignation FROM Win32_Processor");
                cpu.Add("รุ่น", Clean(S(p, "Name")));
                cpu.Add("Core / Thread", $"{L(p, "NumberOfCores")} core / {L(p, "NumberOfLogicalProcessors")} thread");
                if (L(p, "MaxClockSpeed") > 0) cpu.Add("ความเร็วพื้นฐาน", $"{L(p, "MaxClockSpeed") / 1000.0:0.0#} GHz");
                string cache = (L(p, "L2CacheSize") > 0 ? $"L2 {L(p, "L2CacheSize") / 1024.0:0.#} MB" : "") + (L(p, "L3CacheSize") > 0 ? $" · L3 {L(p, "L3CacheSize") / 1024.0:0.#} MB" : "");
                cpu.Add("Cache", cache.Trim(' ', '·'));
                cpu.Add("Socket", S(p, "SocketDesignation"));
                if (hw != null && hw.CpuGen != "") cpu.Add("รุ่น/เจน", hw.CpuGen + (hw.IsX3D ? " · 3D V-Cache" : ""));
            }
            catch { }
            list.Add(cpu);

            // ---------------- RAM
            var ram = new Section("RAM", "");
            try
            {
                var mods = Wmi.Query("SELECT Capacity, Speed, ConfiguredClockSpeed, Manufacturer, PartNumber, DeviceLocator FROM Win32_PhysicalMemory");
                if (hw != null && hw.RamGB > 0)
                {
                    int rated = RatedRamSpeed(mods);
                    _ramRated = rated;
                    ram.Add("รวม", $"{hw.RamGB} GB {hw.RamType}", hw.RamGB < 16 ? "WARN" : "OK");
                    if (rated > hw.RamSpeed + 100 && hw.RamSpeed > 0)
                        ram.Add("ความเร็ว", $"{hw.RamSpeed} MT/s — แรมรองรับ {rated} MT/s" + (hw.IsLaptop ? " (โน้ตบุ๊กมักล็อกไว้)" : " → ยังไม่ได้เปิด XMP/EXPO ใน BIOS"), hw.IsLaptop ? null : "WARN");
                    else ram.Add("ความเร็ว", hw.RamSpeed > 0 ? $"{hw.RamSpeed} MT/s" + (rated > 0 ? " (เต็มสเป็กแรม)" : "") : "", rated > 0 ? "OK" : null);
                    ram.Add("Channel", mods.Count >= 2 ? $"Dual channel ({mods.Count} แถว)" : mods.Count == 1 ? "Single channel (แถวเดียว)" : "", mods.Count == 1 && !hw.IsLaptop ? "BAD" : null);
                }
                foreach (var m in mods)
                {
                    string part = S(m, "PartNumber"), maker = S(m, "Manufacturer");
                    if (Regex.IsMatch(maker, "^(0+|Unknown|Undefined)$", RegexOptions.IgnoreCase)) maker = "";
                    ram.Add(S(m, "DeviceLocator").Replace("DIMM", "ช่อง DIMM").Trim(), $"{L(m, "Capacity") / 1073741824} GB {maker} {part}".Trim());
                }
            }
            catch { }
            list.Add(ram);

            // ---------------- GPU
            var gpu = new Section("การ์ดจอ", "");
            try
            {
                foreach (var g in (hw?.Gpus ?? new List<GpuInfo>()).Where(x => !Diagnostics.VirtualGpu.IsMatch(x.Name)))
                {
                    gpu.Add(g.Integrated ? "ออนบอร์ด" : "การ์ดแยก", g.Name);
                    string drv = g.DriverVersion + (g.DriverDate.HasValue ? $" ({g.DriverDate.Value:yyyy-MM-dd})" : "");
                    gpu.Add("  driver", drv, !g.Integrated && g.DriverDate.HasValue && (DateTime.Now - g.DriverDate.Value).TotalDays > 180 ? "WARN" : null);
                }
                if (hw != null && hw.VramMB > 0) gpu.Add("VRAM", $"{hw.VramMB / 1024:0.#} GB", hw.VramMB < 3500 ? "WARN" : null);
                foreach (var (name, cs, cw, ms, mw) in PcieLinks())
                {
                    string now = $"PCIe {Gen(cs)} x{cw}", max = $"PCIe {Gen(ms)} x{mw}";
                    if (cw > 0 && mw > 0 && cw < mw)
                        gpu.Add("ช่อง PCIe", $"{now} — การ์ดรองรับ x{mw}! (เสียบช่องที่ต่อกับ chipset / riser / ฝุ่นที่ขา) FPS หายได้มาก", "BAD");
                    else if (cs > 0 && ms > 0 && cs < ms)
                        gpu.Add("ช่อง PCIe", $"{now} (สูงสุด {max}) — ถ้าเห็นตอนเครื่องว่างเป็นเรื่องปกติ (ลดความเร็วเพื่อประหยัดไฟ) กดรีเฟรชตอนเล่นเกมเพื่อตรวจ", "INFO");
                    else if (cw > 0) gpu.Add("ช่อง PCIe", $"{now} (เต็มสเป็กการ์ด)", "OK");
                }
                object hags = Reg.Get("HKLM\\SYSTEM\\CurrentControlSet\\Control\\GraphicsDrivers", "HwSchMode");
                gpu.Add("HAGS", hags == null ? "ค่าเริ่มต้นของ driver" : Reg.ToLong(hags) == 2 ? "เปิด" : "ปิด");
                if (hw != null && hw.Bar1MB > 0) gpu.Add("Resizable BAR", hw.Bar1MB > 256 ? "เปิด" : "ปิด");
                if (hw != null && hw.DisplayOnIgpu) gpu.Add("สายจอ", "เสียบที่การ์ดออนบอร์ด!", "BAD");
            }
            catch { }
            list.Add(gpu);

            // ---------------- จอ
            var disp = new Section("จอ", "");
            try
            {
                int i = 1;
                foreach (var s in Display.Screens())
                {
                    string label = $"จอ {i++}";
                    if (s.Monitor != "") disp.Add(label, s.Monitor + (Regex.IsMatch(s.MonitorYear ?? "", @"^(19|20)\d\d$") ? $" (ผลิตปี {s.MonitorYear})" : ""));
                    disp.Add(s.Monitor != "" ? "" : label, $"{s.Width}×{s.Height} @ {s.Hz}Hz" + (s.MaxHz > s.Hz ? $" (รองรับถึง {s.MaxHz}Hz)" : ""), s.MaxHz > s.Hz + 5 ? "BAD" : null);
                }
            }
            catch { }
            list.Add(disp);

            // ---------------- ดิสก์
            var disk = new Section("ดิสก์", "");
            try
            {
                // SELECT * : ต้องมี __PATH ของ object ถึงจะใช้ GetRelated (S.M.A.R.T.) ได้
                foreach (var pd in Wmi.TryQuery("SELECT * FROM MSFT_PhysicalDisk", "root\\Microsoft\\Windows\\Storage"))
                {
                    long mt = L(pd, "MediaType"), bt = L(pd, "BusType");
                    string type = bt == 17 ? "NVMe" : mt == 4 ? "SSD" : mt == 3 ? "HDD" : bt == 7 ? "USB" : "";
                    disk.Add(type == "" ? "ดิสก์" : type, $"{S(pd, "FriendlyName")} · {Gb(L(pd, "Size"))}", type == "HDD" ? "WARN" : null);
                    // ---- สุขภาพ (S.M.A.R.T. ผ่าน Windows Storage — ไม่ต้องใช้ driver เพิ่ม)
                    long hs = L(pd, "HealthStatus");
                    var h = new List<string>(); string lv = hs == 2 ? "BAD" : hs == 1 ? "WARN" : "OK";
                    h.Add(hs == 0 ? "ปกติ" : hs == 1 ? "เตือน!" : hs == 2 ? "เสีย!" : "ไม่ทราบ");
                    try
                    {
                        var rc = (pd as ManagementObject)?.GetRelated("MSFT_StorageReliabilityCounter").Cast<ManagementBaseObject>().FirstOrDefault();
                        if (rc != null)
                        {
                            long temp = L(rc, "Temperature"), tmax = L(rc, "TemperatureMax"), wear = rc["Wear"] == null ? -1 : L(rc, "Wear"), poh = rc["PowerOnHours"] == null ? -1 : L(rc, "PowerOnHours");
                            long rerr = L(rc, "ReadErrorsUncorrected"), werr = L(rc, "WriteErrorsUncorrected");
                            if (temp > 0) { h.Add($"{temp}°C" + (tmax > 0 ? $" (เพดาน {tmax}°C)" : "")); if (tmax > 0 && temp >= tmax - 5) lv = "WARN"; }
                            if (wear >= 0 && type != "HDD") { h.Add($"สึก {wear}%"); if (wear >= 90) lv = "BAD"; else if (wear >= 70 && lv == "OK") lv = "WARN"; }
                            if (poh > 0) h.Add($"ใช้งาน {poh:N0} ชม.");
                            if (rerr > 0 || werr > 0) { h.Add($"error อ่าน/เขียนที่แก้ไม่ได้ {rerr + werr} ครั้ง — สำรองข้อมูล!"); lv = "BAD"; }
                        }
                    }
                    catch { }
                    disk.Add("  สุขภาพ", string.Join(" · ", h), lv);
                }
                string fmDrive = hw?.FiveMDrive ?? "", gtaDrive = hw?.GtaDrive ?? "";
                foreach (var d in DriveInfo.GetDrives().Where(x => x.DriveType == DriveType.Fixed && x.IsReady))
                {
                    string letter = d.Name.Substring(0, 2);
                    double freePct = d.TotalSize > 0 ? d.AvailableFreeSpace * 100.0 / d.TotalSize : 0;
                    var tags = new List<string>();
                    if (string.Equals(letter, fmDrive, StringComparison.OrdinalIgnoreCase)) tags.Add("FiveM");
                    if (string.Equals(letter, gtaDrive, StringComparison.OrdinalIgnoreCase)) tags.Add("GTA V");
                    if (string.Equals(letter, Path.GetPathRoot(Environment.SystemDirectory)?.Substring(0, 2), StringComparison.OrdinalIgnoreCase)) tags.Add("Windows");
                    disk.Add($"ไดรฟ์ {letter.Substring(0, 1)}",$"ว่าง {Gb(d.AvailableFreeSpace)} จาก {Gb(d.TotalSize)} ({freePct:0}%)" + (tags.Count > 0 ? "  · " + string.Join(", ", tags) : ""),
                             d.AvailableFreeSpace < 30L * 1073741824 && tags.Count > 0 ? "WARN" : null);
                }
            }
            catch { }
            list.Add(disk);

            // ---------------- เครือข่าย (ไม่แสดง IP / MAC)
            var net = new Section("เครือข่าย", "");
            try
            {
                foreach (var ni in NetworkInterface.GetAllNetworkInterfaces().Where(n => n.OperationalStatus == OperationalStatus.Up && n.NetworkInterfaceType != NetworkInterfaceType.Loopback && n.GetIPProperties().GatewayAddresses.Count > 0))
                {
                    bool wifi = ni.NetworkInterfaceType == NetworkInterfaceType.Wireless80211;
                    string speed = ni.Speed > 0 ? (ni.Speed >= 1000000000 ? $"{ni.Speed / 1e9:0.#} Gbps" : $"{ni.Speed / 1e6:0} Mbps") : "";
                    net.Add(wifi ? "Wi-Fi" : "LAN", $"{ni.Description}{(speed != "" ? " · " + speed : "")}", wifi ? "WARN" : null);
                }
                string dns = string.Join(", ", NetworkInterface.GetAllNetworkInterfaces().Where(n => n.OperationalStatus == OperationalStatus.Up && n.GetIPProperties().GatewayAddresses.Count > 0)
                                 .SelectMany(n => n.GetIPProperties().DnsAddresses).Where(a => a.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork && !IsPrivate(a)).Select(a => a.ToString()).Distinct().Take(2));
                net.Add("DNS", dns == "" ? "จากเราเตอร์ (DHCP)" : dns);
            }
            catch { }
            list.Add(net);

            // ---------------- FiveM
            var fm = new Section("FiveM", "");
            try
            {
                var p = FiveM.Paths();
                fm.Add("ติดตั้งที่", p.Exists ? p.Root.Replace(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "%USERPROFILE%") : "ไม่พบ", p.Exists ? null : "WARN");
                if (p.Exists)
                {
                    fm.Add("Update channel", FiveMInsight.Channel(), FiveMInsight.Channel() == "canary" ? "WARN" : null);
                    var builds = FiveM.Executables(warn: false).Select(Path.GetFileName).Select(n => Regex.Match(n, @"_b(\d+)_").Groups[1].Value).Where(b => b != "").Distinct().OrderBy(b => b).ToList();
                    if (builds.Count > 0) fm.Add("Game build ในเครื่อง", string.Join(", ", builds));
                    double cache = SafeDelete.SizeMB(Path.Combine(p.Data, "server-cache-priv")) + SafeDelete.SizeMB(Path.Combine(p.Data, "cache"));
                    fm.Add("Cache", $"{cache / 1024:0.0} GB", cache > 8192 ? "WARN" : null);
                    fm.Add("GTA V", hw != null && hw.GtaPath != "" ? $"{hw.GtaDrive} ({hw.GtaDiskType})" : "", hw?.GtaDiskType == "HDD" ? "BAD" : null);
                }
                fm.Add("Auto mode", Tasks.Exists(Fmo.TaskFolder, Catalog.TaskAutoBoost) ? "เปิด" : "ปิด");
            }
            catch { }
            list.Add(fm);

            // ---------------- driver อื่น ๆ (LAN / เสียง / chipset) — driver การ์ดจออยู่ในการ์ด GPU แล้ว
            var drvSec = new Section("ไดรเวอร์", "");
            try
            {
                foreach (var d in Wmi.TryQuery("SELECT DeviceClass, DeviceName, DriverProviderName, DriverVersion, DriverDate FROM Win32_PnPSignedDriver WHERE DeviceClass='NET' OR DeviceClass='MEDIA' OR DeviceClass='SYSTEM'")
                             .Where(x => !Regex.IsMatch(S(x, "DriverProviderName"), "^(Microsoft|\\(Standard)", RegexOptions.IgnoreCase) && S(x, "DeviceName") != "")
                             .GroupBy(x => S(x, "DeviceName")).Select(g => g.First()).OrderBy(x => S(x, "DeviceClass")).Take(10))
                {
                    var date = WmiDate(S(d, "DriverDate"));
                    string cls = S(d, "DeviceClass") == "NET" ? "เครือข่าย" : S(d, "DeviceClass") == "MEDIA" ? "เสียง" : "ระบบ";
                    double age = date.HasValue ? (DateTime.Now - date.Value).TotalDays : 0;
                    drvSec.Add(cls, $"{S(d, "DeviceName")} · {S(d, "DriverVersion")}" + (date.HasValue ? $" ({date.Value:yyyy-MM-dd})" : ""), age > 730 ? "WARN" : null);
                }
            }
            catch { }
            list.Add(drvSec);

            // ---------------- แบตเตอรี่ (โน้ตบุ๊ก)
            if (hw != null && hw.IsLaptop)
            {
                var bat = new Section("แบตเตอรี่", "");
                try
                {
                    long design = Wmi.TryQuery("SELECT DesignedCapacity FROM BatteryStaticData", "root\\wmi").Select(x => L(x, "DesignedCapacity")).FirstOrDefault();
                    long full = Wmi.TryQuery("SELECT FullChargedCapacity FROM BatteryFullChargedCapacity", "root\\wmi").Select(x => L(x, "FullChargedCapacity")).FirstOrDefault();
                    if (design > 0 && full > 0)
                    {
                        double pct = Math.Min(100, full * 100.0 / design);
                        bat.Add("สุขภาพ", $"{pct:0}% ของตอนใหม่ ({full / 1000.0:0.#} / {design / 1000.0:0.#} Wh)", pct < 60 ? "BAD" : pct < 80 ? "WARN" : "OK");
                    }
                    bat.Add("ตอนนี้", hw.OnBattery ? "ใช้แบตเตอรี่ — CPU/GPU ถูกจำกัดพลังงาน" : "เสียบสายชาร์จ", hw.OnBattery ? "BAD" : "OK");
                }
                catch { }
                list.Add(bat);
            }

            // ---------------- สถานะที่มีผลกับเกม
            var st = new Section("สถานะที่มีผลกับเกม", "");
            try
            {
                st.Add("Power plan", PowerPlanName(), Ops.ActiveScheme() == "a1841308-3541-4fab-bc81-f71556f20b4a" ? "BAD" : null);
                object gm = Reg.Get("HKCU\\Software\\Microsoft\\GameBar", "AutoGameModeEnabled");
                st.Add("Game Mode", gm != null && Reg.ToLong(gm) == 0 ? "ปิด" : "เปิด", gm != null && Reg.ToLong(gm) == 0 ? "WARN" : "OK");
                if (hw != null)
                {
                    st.Add("VBS / Memory Integrity", hw.VbsRunning ? ("ทำงาน" + (hw.HvciRunning ? " (รวม Memory Integrity)" : "")) : "ปิด", hw.VbsRunning ? "WARN" : "OK");
                    st.Add("Pagefile", hw.PagefileOff ? "ปิด!" : hw.PagefileAuto ? "Windows จัดการเอง" : $"{hw.PagefileMB / 1024.0:0.#} GB", hw.PagefileOff ? "BAD" : "OK");
                    if (hw.IsLaptop) st.Add("แบตเตอรี่", hw.OnBattery ? "ใช้แบตเตอรี่ (ช้าลง)" : "เสียบสายชาร์จ", hw.OnBattery ? "BAD" : "OK");
                }
            }
            catch { }
            list.Add(st);

            try { if (hw != null) list.Insert(0, Bottleneck(hw)); } catch { }
            return list.Where(s => s.Items.Count > 0).ToList();
        }

        [ThreadStatic] private static int _ramRated;

        /// <summary>ความเร็วที่แรมรองรับ: มากสุดของ Speed (SPD) กับตัวเลขใน part number (XMP/EXPO เช่น CMK32GX5M2B5600C40 / KF560C36 / F5-6000J3038)</summary>
        public static int RatedRamSpeed(List<ManagementBaseObject> mods)
        {
            int best = 0;
            var known = new[] { 2133, 2400, 2666, 2933, 3000, 3200, 3466, 3600, 3733, 4000, 4400, 4800, 5200, 5600, 6000, 6200, 6400, 6600, 6800, 7200, 7600, 8000, 8400 };
            foreach (var m in mods)
            {
                best = Math.Max(best, (int)L(m, "Speed"));
                string pn = S(m, "PartNumber");
                foreach (Match x in Regex.Matches(pn, @"(?<!\d)(\d{4})(?!\d)")) { int v = int.Parse(x.Value, Fmo.IC); if (known.Contains(v)) best = Math.Max(best, v); }
                var kf = Regex.Match(pn, @"^KF\d?(\d{3})C", RegexOptions.IgnoreCase);   // Kingston Fury: KF560C36 = 5600
                if (kf.Success) { int v = int.Parse(kf.Groups[1].Value, Fmo.IC) * 10; if (known.Contains(v)) best = Math.Max(best, v); }
            }
            return best;
        }

        private static string Gen(int speed) => speed >= 1 && speed <= 6 ? "Gen " + speed : "?";

        /// <summary>PCIe link ของการ์ดจอแยก: (ชื่อ, ปัจจุบัน Gen, ปัจจุบัน width, สูงสุด Gen, สูงสุด width)</summary>
        public static List<(string name, int cs, int cw, int ms, int mw)> PcieLinks()
        {
            var r = new List<(string, int, int, int, int)>();
            foreach (var o in Wmi.TryQuery("SELECT * FROM Win32_PnPEntity WHERE PNPClass='Display'"))
            {
                string name = S(o, "Name");
                if (Diagnostics.IsIntegrated(name) || !(o is ManagementObject mo)) continue;
                try
                {
                    var inp = mo.GetMethodParameters("GetDeviceProperties");
                    inp["devicePropertyKeys"] = new[] { "DEVPKEY_PciDevice_CurrentLinkSpeed", "DEVPKEY_PciDevice_CurrentLinkWidth", "DEVPKEY_PciDevice_MaxLinkSpeed", "DEVPKEY_PciDevice_MaxLinkWidth" };
                    var outp = mo.InvokeMethod("GetDeviceProperties", inp, null);
                    var props = (outp?["deviceProperties"] as ManagementBaseObject[]) ?? new ManagementBaseObject[0];
                    int V(string k) { var p = props.FirstOrDefault(x => S(x, "KeyName") == k); try { return p?["Data"] == null ? 0 : Convert.ToInt32(p["Data"], Fmo.IC); } catch { return 0; } }
                    int cw = V("DEVPKEY_PciDevice_CurrentLinkWidth");
                    if (cw > 0) r.Add((name, V("DEVPKEY_PciDevice_CurrentLinkSpeed"), cw, V("DEVPKEY_PciDevice_MaxLinkSpeed"), V("DEVPKEY_PciDevice_MaxLinkWidth")));
                }
                catch { }
            }
            return r;
        }

        /// <summary>
        /// ประเมินคร่าว ๆ ว่าชิ้นไหนเป็นคอขวดสำหรับ FiveM (จากสเป็ก ไม่ใช่ผลวัดจริง)
        /// FiveM หนัก CPU single-thread + VRAM (texture ของเซิร์ฟเวอร์) + ดิสก์ (stream asset) มากกว่า GTA V ปกติ
        /// </summary>
        public static Section Bottleneck(Hardware hw)
        {
            var sec = new Section("คอขวดสำหรับ FiveM (ประเมินจากสเป็ก)", "");
            var parts = new List<(string name, int score, string why)>();

            // CPU
            int cs; string cw;
            int gen = Diagnostics.IntelGen(hw.CpuName);
            var ry = Regex.Match(hw.CpuName ?? "", @"Ryzen\s+\d\s+(?:PRO\s+)?(\d)\d{3}");
            if (gen >= 100) { cs = 90; cw = "Core Ultra"; }
            else if (gen >= 12) { cs = hw.Cores >= 6 ? 90 : 75; cw = $"Intel gen {gen}"; }
            else if (gen >= 10) { cs = 72; cw = $"Intel gen {gen}"; }
            else if (gen >= 8) { cs = 58; cw = $"Intel gen {gen} — single-thread ช้ากว่ารุ่นใหม่ชัดเจน"; }
            else if (gen > 0) { cs = 40; cw = $"Intel gen {gen} — เก่า FiveM จะ CPU-bound"; }
            else if (ry.Success)
            {
                int s = int.Parse(ry.Groups[1].Value, Fmo.IC);
                cs = s >= 7 ? 92 : s == 5 ? 82 : s == 3 ? 68 : 48;
                if (hw.IsX3D) cs = Math.Min(100, cs + 8);
                cw = $"Ryzen {s}000" + (hw.IsX3D ? " X3D (cache ใหญ่ช่วย FiveM มาก)" : "");
            }
            else { cs = 65; cw = "ไม่รู้จักรุ่น"; }
            if (hw.Cores > 0 && hw.Cores < 4) { cs -= 20; cw += $" · {hw.Cores} core น้อยไป"; }
            parts.Add(("CPU", cs, cw));

            // GPU / VRAM
            double vg = hw.VramMB / 1024;
            string gname = hw.Gpus.FirstOrDefault(g => !g.Integrated)?.Name ?? "";
            int gs; string gw;
            if (!hw.HasDedicated) { gs = 20; gw = "ไม่มีการ์ดจอแยก"; }
            else
            {
                gs = vg >= 12 ? 90 : vg >= 10 ? 85 : vg >= 7.5 ? 75 : vg >= 5.5 ? 60 : vg >= 3.5 ? 45 : 30;
                if (Regex.IsMatch(gname, @"RTX\s*(40|50)\d\d|RX\s*(7|9)\d{3}", RegexOptions.IgnoreCase)) gs += 5;
                if (Regex.IsMatch(gname, @"GTX\s*(9|10)\d\d|RX\s*(4|5)\d0\b", RegexOptions.IgnoreCase)) gs -= 12;
                gw = $"{gname} · VRAM {vg:0.#} GB" + (vg < 7.5 ? " — VRAM คือข้อจำกัดหลักในเซิร์ฟเวอร์ที่มีรถ/เสื้อผ้า/MLO เยอะ" : vg < 11 ? " — พอสำหรับ 1080p, เซิร์ฟเวอร์หนัก ๆ ต้องลด texture" : "");
            }
            parts.Add(("การ์ดจอ", Math.Max(0, Math.Min(100, gs)), gw));

            // RAM
            int rs = hw.RamGB >= 32 ? 92 : hw.RamGB >= 16 ? 75 : hw.RamGB >= 12 ? 55 : 35;
            string rw = $"{hw.RamGB} GB {hw.RamType}";
            if (hw.RamModules == 1 && !hw.IsLaptop) { rs -= 25; rw += " · แถวเดียว (single channel)"; }
            if (_ramRated > hw.RamSpeed + 100 && !hw.IsLaptop) { rs -= 10; rw += " · ยังไม่เปิด XMP/EXPO"; }
            parts.Add(("RAM", Math.Max(0, Math.Min(100, rs)), rw));

            // ดิสก์ของ FiveM / GTA V
            int ds = 90; string dw = "";
            string worstType = new[] { hw.DiskType, hw.GtaDiskType }.Contains("HDD") ? "HDD" : hw.DiskBus == "NVMe" ? "NVMe" : hw.DiskType;
            if (worstType == "HDD") { ds = 30; dw = "FiveM หรือ GTA V อยู่บน HDD — texture โหลดช้า/หาย"; }
            else if (worstType == "NVMe") { ds = 95; dw = "NVMe"; }
            else if (worstType == "SSD") { ds = 85; dw = "SATA SSD"; }
            else dw = "ไม่ทราบชนิด";
            foreach (var letter in new[] { hw.FiveMDrive, hw.GtaDrive }.Where(x => !string.IsNullOrEmpty(x)).Distinct())
            {
                try { var di = new DriveInfo(letter); if (di.IsReady && di.AvailableFreeSpace < 30L * 1073741824) { ds -= 20; dw += $" · ไดรฟ์ {letter} เหลือ {di.AvailableFreeSpace / 1073741824} GB"; } } catch { }
            }
            parts.Add(("ดิสก์เกม", Math.Max(0, Math.Min(100, ds)), dw));

            // เครือข่าย
            bool wifi = NetworkInterface.GetAllNetworkInterfaces().Any(n => n.OperationalStatus == OperationalStatus.Up && n.NetworkInterfaceType == NetworkInterfaceType.Wireless80211 && n.GetIPProperties().GatewayAddresses.Count > 0);
            parts.Add(("เครือข่าย", wifi ? 60 : 90, wifi ? "Wi-Fi — jitter/loss สูงกว่าสาย LAN" : "สาย LAN"));

            var weakest = parts.OrderBy(p => p.score).First();
            foreach (var p in parts)
            {
                var it = new Item(p.name, $"{p.score} — {p.why}", p.score < 50 ? "BAD" : p.score < 70 ? "WARN" : "OK") { Score = p.score };
                sec.Items.Add(it);
            }
            sec.Items.Add(new Item("ควรอัปเกรดก่อน", weakest.score >= 85 ? "เครื่องสมดุลดีแล้ว — ถ้ากระตุกน่าจะมาจากเซิร์ฟเวอร์/การตั้งค่า (ดู สุขภาพเครื่อง)" : $"{weakest.name}: {weakest.why}", weakest.score < 50 ? "BAD" : weakest.score < 70 ? "WARN" : null));
            return sec;
        }

        private static bool IsPrivate(System.Net.IPAddress a)
        {
            var b = a.GetAddressBytes();
            return b[0] == 10 || (b[0] == 172 && b[1] >= 16 && b[1] <= 31) || (b[0] == 192 && b[1] == 168) || b[0] == 127;
        }

        private static string PowerPlanName()
        {
            try
            {
                var r = Native.Exec("powercfg.exe", "/getactivescheme");
                var m = Regex.Match(r.Output, @"\(([^)]+)\)\s*$", RegexOptions.Multiline);
                return m.Success ? m.Groups[1].Value : Ops.ActiveScheme();
            }
            catch { return ""; }
        }

        /// <summary>สเป็กแบบข้อความ (คัดลอกไปถามในกลุ่ม/ฟอรัม) — ไม่มีข้อมูลระบุตัวตน</summary>
        public static string Text(List<Section> secs)
        {
            var sb = new StringBuilder("**สเป็กเครื่อง** (FrameX)\n");
            foreach (var s in secs)
            {
                sb.Append("\n[").Append(s.Title).Append("]\n");
                foreach (var i in s.Items) sb.Append("• ").Append(i.Label.Trim()).Append(": ").Append(i.Value).Append('\n');
            }
            return sb.ToString().TrimEnd();
        }
    }
}
