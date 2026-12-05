using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.NetworkInformation;
using System.ServiceProcess;
using System.Text.RegularExpressions;
using System.Threading;
using FrameX.Core;

namespace FrameX.Tweaks
{
    /// <summary>
    /// สิ่งที่ Auto mode ทำเพิ่มตอนเล่น: สลับ power plan / พักอัปเดต / สรุปหลังเล่น / ล้าง cache เมื่อ driver เปลี่ยน
    /// ตั้งค่าใน config\autoplay.json (อ่านใหม่ทุกครั้งที่เกมเริ่ม — เปลี่ยนจากหน้าโปรแกรมได้ไม่ต้อง restart Auto mode)
    /// </summary>
    public static class AutoPlay
    {
        public sealed class Settings
        {
            public string PowerPlan = "";     // GUID ของ plan ที่ใช้ตอนเล่น ("" = ไม่สลับ)
            public bool PauseUpdates;         // หยุด Windows Update / BITS / Delivery Optimization ระหว่างเล่น
            public bool Summary = true;       // แจ้งสรุปหลังเล่นจบ
            public bool DriverWatch = true;   // driver การ์ดจอเปลี่ยน -> ล้าง shader cache + cache FiveM
        }

        private static string SettingsFile => Path.Combine(Fmo.Root, "config", "autoplay.json");
        private static string StateFile => Path.Combine(Fmo.Root, "config", "autoplay-state.json");

        public static Settings Load()
        {
            var s = new Settings();
            try
            {
                if (File.Exists(SettingsFile) && Json.ReadFile(SettingsFile) is JObj o)
                {
                    string g = (o.Str("PowerPlan") ?? "").ToLowerInvariant();
                    s.PowerPlan = PowerPlans.GuidRx.IsMatch(g) ? g : "";
                    s.PauseUpdates = P.ToBool(o["PauseUpdates"]);
                    if (o["Summary"] != null) s.Summary = P.ToBool(o["Summary"]);
                    if (o["DriverWatch"] != null) s.DriverWatch = P.ToBool(o["DriverWatch"]);
                }
            }
            catch { }
            return s;
        }

        public static void Save(Settings s) => Json.WriteFile(SettingsFile, new JObj
        {
            ["PowerPlan"] = s.PowerPlan ?? "", ["PauseUpdates"] = s.PauseUpdates, ["Summary"] = s.Summary, ["DriverWatch"] = s.DriverWatch
        });

        // ---------------------------------------------------------------- power plan ตอนเล่น
        private static void SaveState(string prev)
        {
            try { if (prev == null) File.Delete(StateFile); else Json.WriteFile(StateFile, new JObj { ["PrevPlan"] = prev }); } catch { }
        }

        private static string StatePrev()
        {
            try { return File.Exists(StateFile) && Json.ReadFile(StateFile) is JObj o && PowerPlans.GuidRx.IsMatch(o.Str("PrevPlan") ?? "") ? o.Str("PrevPlan") : null; }
            catch { return null; }
        }

        public static void GameStarted(Settings s)
        {
            if (!string.IsNullOrEmpty(s.PowerPlan))
            {
                try
                {
                    string cur = Ops.ActiveScheme();
                    if (cur != null && cur != s.PowerPlan && Ops.SchemeExists(s.PowerPlan))
                    {
                        if (StatePrev() == null) SaveState(cur);   // จำ plan ก่อนเล่นไว้คืนตอนเลิก (ถ้าค้างจากรอบก่อนให้คงของเดิม)
                        Native.Exec("powercfg.exe", "/setactive", s.PowerPlan);
                        Fmo.Log("ตอนเล่น: สลับ power plan -> " + s.PowerPlan, LogLevel.OK);
                    }
                }
                catch (Exception e) { Fmo.Log("สลับ power plan ไม่ได้: " + e.Message, LogLevel.WARN); }
            }
            if (s.PauseUpdates) new Thread(PauseUpdates) { IsBackground = true }.Start();
        }

        public static void GameEnded()
        {
            string prev = StatePrev();
            if (prev == null) return;
            try
            {
                if (Ops.SchemeExists(prev)) { Native.Exec("powercfg.exe", "/setactive", prev); Fmo.Log("เลิกเล่น: คืน power plan -> " + prev, LogLevel.OK); }
            }
            catch (Exception e) { Fmo.Log("คืน power plan ไม่ได้: " + e.Message, LogLevel.WARN); }
            SaveState(null);
        }

        /// <summary>Auto mode เพิ่งเริ่ม (เช่นเครื่องดับกลางเกม) และไม่ได้เล่นอยู่ -> คืน plan ที่ค้าง</summary>
        public static void Recover()
        {
            if (StatePrev() != null && FiveM.GameProcesses().Select(p => { p.Dispose(); return 1; }).Count() == 0) GameEnded();
        }

        /// <summary>หยุดบริการที่ดาวน์โหลดเบื้องหลัง (Windows เปิดเองอีกครั้งเมื่อต้องใช้ — ไม่ได้ปิดถาวร)</summary>
        private static void PauseUpdates()
        {
            foreach (var name in new[] { "wuauserv", "BITS", "DoSvc", "UsoSvc" })
            {
                try
                {
                    using (var sc = new ServiceController(name))
                    {
                        if (sc.Status != ServiceControllerStatus.Running || !sc.CanStop) continue;
                        sc.Stop();
                        sc.WaitForStatus(ServiceControllerStatus.Stopped, TimeSpan.FromSeconds(15));
                        Fmo.Log("ตอนเล่น: พัก " + name + " (ดาวน์โหลดเบื้องหลัง)");
                    }
                }
                catch { }
            }
        }

        // ---------------------------------------------------------------- สรุปหลังเล่น
        public static void NotifySummary(MonSummary m, FrameMeter.Result fps, DateTime start, DateTime end, Stutter.Report stutter = null)
        {
            double minutes = (end - start).TotalMinutes;
            if (minutes < PlayStats.MinMinutes) return;
            // ใช้ผลของ PlayStats เฉพาะถ้าเป็นการเล่นรอบนี้ (บันทึกด้วยเวลาเริ่มเดียวกัน)
            var last = PlayStats.History().LastOrDefault(x => x.Str("Time") == start.ToString("s", Fmo.IC));
            string label = last?.Str("Label") ?? "";
            var flags = (last?["Flags"] as List<object> ?? new List<object>()).Select(x => Convert.ToString(x, Fmo.IC)).ToList();
            var parts = new List<string>();
            if (fps != null && fps.Frames > 100) parts.Add($"FPS เฉลี่ย {fps.AvgFps:0} · 1% low {fps.Low1Fps:0}" + (fps.CpuBoundPct >= 60 ? " · ติด CPU" : fps.GpuBoundPct >= 60 ? " · ติดการ์ดจอ" : ""));
            if (stutter != null && stutter.PerMin >= 1) parts.Add(Stutter.Short(stutter));
            if (m != null)
            {
                if (m.GpuTempMax > 0) parts.Add($"การ์ดจอสูงสุด {m.GpuTempMax:0}°C");
                if (m.VramUsedMaxMB > 0 && m.VramTotalMB > 0) parts.Add($"VRAM สูงสุด {m.VramUsedMaxMB / 1024:0.0}/{m.VramTotalMB / 1024:0} GB");
                if (m.CpuUtilAvg > 0) parts.Add($"CPU เฉลี่ย {m.CpuUtilAvg:0}%");
            }
            var names = new Dictionary<string, string> { ["VramFull"] = "VRAM เต็ม", ["Thermal"] = "การ์ดจอร้อนจนลดความเร็ว", ["CpuThrottle"] = "CPU ลดความเร็ว", ["NuiHeavy"] = "UI ของเซิร์ฟเวอร์กินเครื่อง", ["DpcHigh"] = "driver แย่ง CPU", ["RamLow"] = "RAM เครื่องใกล้เต็ม" };
            string problems = flags.Count == 0 ? "ไม่พบปัญหา 👍" : "พบ: " + string.Join(", ", flags.Select(f => names.TryGetValue(f, out var n) ? n : f)) + " — ดูวิธีแก้ที่ สุขภาพเครื่อง";
            string title = $"เล่น {minutes:0} นาที" + (string.IsNullOrEmpty(label) ? "" : " · " + label);
            string body = (parts.Count > 0 ? string.Join(" · ", parts) + "\n" : "") + problems;
            Fmo.Log("สรุปการเล่น: " + title + " — " + body.Replace("\n", " | "), flags.Count == 0 ? LogLevel.OK : LogLevel.WARN);
            Toast.Show(title, body, warn: flags.Count > 0);
        }

        // ---------------------------------------------------------------- driver การ์ดจอเปลี่ยน
        private const string DriverValue = "GpuDriverSeen";

        public static string CurrentDrivers()
        {
            try
            {
                return string.Join("|", Wmi.TryQuery("SELECT Name, DriverVersion FROM Win32_VideoController")
                    .Select(o => $"{o["Name"]}={o["DriverVersion"]}")
                    .Where(x => !Diagnostics.VirtualGpu.IsMatch(x)).OrderBy(x => x));
            }
            catch { return ""; }
        }

        /// <summary>คืนข้อความถ้า driver เปลี่ยนจากครั้งก่อน (ครั้งแรก = จำไว้เฉย ๆ) — act=true ล้าง cache ให้ (เฉพาะตอนเกมปิด)</summary>
        public static string CheckDriver(bool act)
        {
            string now = CurrentDrivers();
            if (now == "") return null;
            string seen = Reg.Get(Tools.AppRegKey, DriverValue) as string;
            if (seen == now) return null;
            if (seen == null) { Reg.Write(Tools.AppRegKey, DriverValue, Microsoft.Win32.RegistryValueKind.String, now); return null; }
            if (!act) return "driver การ์ดจอเปลี่ยน: " + now;
            if (FiveM.Running()) return null;   // รอไว้ทำตอนเกมปิด
            Fmo.Log("driver การ์ดจอเปลี่ยน (" + seen + " -> " + now + ") — ล้าง shader cache + cache FiveM", LogLevel.HEAD);
            try { Engine.RunSingle("sys.temp", new JObj { ["ClearShaderCache"] = true }, false); } catch (Exception e) { Fmo.Log("ล้าง shader cache ไม่ได้: " + e.Message, LogLevel.WARN); }
            try { Engine.RunSingle("fivem.cache", null, false); } catch (Exception e) { Fmo.Log("ล้าง cache FiveM ไม่ได้: " + e.Message, LogLevel.WARN); }
            Reg.Write(Tools.AppRegKey, DriverValue, Microsoft.Win32.RegistryValueKind.String, now);
            Toast.Show("อัปเดต driver การ์ดจอแล้ว", "ล้าง shader cache + cache FiveM ให้แล้ว — เข้าเซิร์ฟเวอร์ครั้งแรกอาจโหลดนานขึ้นและกระตุกช่วงแรกระหว่างสร้าง shader ใหม่", warn: false);
            return "ล้าง cache หลัง driver เปลี่ยนแล้ว";
        }
    }

    /// <summary>โปรแกรมที่รู้กันว่าทำให้ FiveM crash / FPS ตก / ping แกว่ง</summary>
    public static class Conflicts
    {
        private static FileVersionInfo Ver(Process p) { try { return p.MainModule.FileVersionInfo; } catch { return null; } }

        public static List<Finding> Scan()
        {
            var f = new List<Finding>();
            var procs = Process.GetProcesses();
            try
            {
                var names = new HashSet<string>(procs.Select(p => { try { return p.ProcessName; } catch { return ""; } }), StringComparer.OrdinalIgnoreCase);
                Process Find(string n) => procs.FirstOrDefault(p => { try { return p.ProcessName.Equals(n, StringComparison.OrdinalIgnoreCase); } catch { return false; } });

                // RTSS (มากับ MSI Afterburner): เวอร์ชันเก่า hook DirectX ของ FiveM แล้ว crash ตอนเข้าเซิร์ฟเวอร์
                var rtss = Find("RTSS");
                if (rtss != null)
                {
                    var v = Ver(rtss);
                    var ver = v == null ? null : new Version(v.FileMajorPart, v.FileMinorPart, v.FileBuildPart);
                    if (ver != null && ver < new Version(7, 3, 4)) f.Add(new Finding("BAD", "RTSS", $"RivaTuner Statistics Server {ver} เก่า — เวอร์ชันก่อน 7.3.4 ทำให้ FiveM crash ตอนโหลด", "อัปเดต MSI Afterburner/RTSS เป็นเวอร์ชันล่าสุด"));
                    else f.Add(new Finding("INFO", "RTSS", "RivaTuner (OSD ของ MSI Afterburner) เปิดอยู่ — ปกติใช้กับ FiveM ได้", "ถ้า crash ตอนเข้าเซิร์ฟเวอร์: ตั้ง Application detection level = None ให้ FiveM_*GTAProcess.exe"));
                }
                if (names.Contains("RazerCortex") || names.Contains("CortexLauncherService"))
                    f.Add(new Finding("WARN", "Razer Cortex", "Razer Cortex (game booster อีกตัว) ทำงานอยู่ — ปิดโปรแกรม/เปลี่ยน priority ทับกับ FrameX", "ปิด Razer Cortex หรือปิด 'Boost' ในนั้น"));
                foreach (var n in new[] { "ProcessLasso", "ProcessGovernor", "ParkControl" })
                    if (names.Contains(n)) f.Add(new Finding("WARN", n, $"{n} ปรับ priority/affinity/core parking ทับกับ Auto mode", "เลือกใช้ตัวใดตัวหนึ่ง หรือยกเว้น FiveM ใน " + n));
                if (names.Contains("wallpaper32") || names.Contains("wallpaper64"))
                    f.Add(new Finding("WARN", "Wallpaper Engine", "Wallpaper Engine เปิดอยู่ — แย่ง GPU ระหว่างเล่น", "Settings > Performance > Other application focused/fullscreen = Pause (หรือ Stop)"));
                foreach (var n in new[] { "Overwolf", "Medal", "Outplayed", "Insights Capture" })
                    if (names.Contains(n)) f.Add(new Finding("INFO", n, $"{n} บันทึกวิดีโอ/overlay เบื้องหลัง — กิน FPS และ VRAM", "ปิดตอนเล่นถ้าไม่ได้ใช้"));
                if (names.Contains("Discord"))
                {
                    bool hw = true;
                    try
                    {
                        string s = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "discord", "settings.json");
                        if (File.Exists(s) && new FileInfo(s).Length < 1024 * 1024 && Json.ReadFile(s) is JObj o && o["enableHardwareAcceleration"] is bool b) hw = b;
                    }
                    catch { }
                    if (hw) f.Add(new Finding("INFO", "Discord", "Discord เปิด Hardware Acceleration — ใช้ GPU ด้วย (โดยเฉพาะตอนดู/แชร์จอ)", "ถ้า FPS ตกตอนเปิด Discord: Settings > Advanced > ปิด Hardware Acceleration"));
                }

                // antivirus ตัวอื่นนอกจาก Defender: สแกนไฟล์ cache ของ FiveM -> โหลดช้า/กระตุก หรือบล็อก FiveM
                try
                {
                    foreach (var av in Wmi.TryQuery("SELECT displayName FROM AntiVirusProduct", "root\\SecurityCenter2").Select(o => Convert.ToString(o["displayName"], Fmo.IC)).Distinct())
                        if (!string.IsNullOrEmpty(av) && av.IndexOf("Defender", StringComparison.OrdinalIgnoreCase) < 0)
                            f.Add(new Finding("INFO", "Antivirus", $"ใช้ {av} — มักสแกนไฟล์ cache ของ FiveM (โหลดช้า/กระตุก) หรือบล็อก FiveM", $"เพิ่มโฟลเดอร์ {FiveMInsight.Redact(FiveM.Paths().Root)} เป็นข้อยกเว้นใน {av}"));
                }
                catch { }

                // อินเทอร์เน็ต: Wi-Fi
                try
                {
                    var wifi = NetworkInterface.GetAllNetworkInterfaces().FirstOrDefault(n => n.OperationalStatus == OperationalStatus.Up && n.NetworkInterfaceType == NetworkInterfaceType.Wireless80211
                        && n.GetIPProperties().GatewayAddresses.Count > 0);
                    bool lan = NetworkInterface.GetAllNetworkInterfaces().Any(n => n.OperationalStatus == OperationalStatus.Up && n.NetworkInterfaceType == NetworkInterfaceType.Ethernet && n.GetIPProperties().GatewayAddresses.Count > 0);
                    if (wifi != null && !lan)
                    {
                        f.Add(new Finding("WARN", "Wi-Fi", $"เล่นผ่าน Wi-Fi ({wifi.Description}) — ping แกว่ง/packet loss ง่ายกว่าสาย LAN", "ใช้สาย LAN ถ้าทำได้ / อยู่ใกล้ router / ใช้คลื่น 5 GHz"));
                        string plan = Ops.ActiveScheme();
                        var r = Native.Exec("powercfg.exe", "/q", plan, "19cbb8fa-5279-450e-9fac-8a3d5fedd0c1", "12bbebe6-58d6-4636-95bb-3217ef867c1a");
                        var m = Regex.Match(r.Output, @"Current AC Power Setting Index:\s*0x([0-9a-f]+)", RegexOptions.IgnoreCase);
                        if (m.Success && Convert.ToInt32(m.Groups[1].Value, 16) != 0)
                            f.Add(new Finding("WARN", "Wi-Fi", "Wi-Fi ตั้งโหมดประหยัดพลังงาน (ใน power plan) — ping กระโดดเป็นช่วง ๆ", "Power plan (เมนูด้านซ้าย) > ใช้ plan ของ FrameX (ตั้ง Wi-Fi = Maximum Performance ให้)"));
                    }
                }
                catch { }
            }
            finally { foreach (var p in procs) p.Dispose(); }
            if (f.Count == 0) f.Add(new Finding("OK", "โปรแกรมที่ชน", "ไม่พบโปรแกรมที่รู้ว่าชนกับ FiveM"));
            return f;
        }
    }
}
