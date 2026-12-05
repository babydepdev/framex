using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Management;
using System.Text;
using System.Text.RegularExpressions;
using FrameX.Core;
using Microsoft.Win32;

namespace FrameX.Tweaks
{
    /// <summary>
    /// รายการ tweak ทั้งหมด
    ///   Registry : คืนรายการ registry ที่จะเขียน (engine backup/restore/ตรวจสถานะให้อัตโนมัติ) — ต้องไม่แก้ระบบเอง
    ///   Apply    : งานที่ไม่ใช่ registry (service, powercfg, ไฟล์ ...) ต้องบันทึก undo action ผ่าน Backup เอง
    ///   Test     : ตรวจสถานะ (ถ้าไม่มี Registry)
    /// </summary>
    public static class Catalog
    {
        private const string MMCSS = "HKLM\\SOFTWARE\\Microsoft\\Windows NT\\CurrentVersion\\Multimedia\\SystemProfile";
        private const string IFEO = "HKLM\\SOFTWARE\\Microsoft\\Windows NT\\CurrentVersion\\Image File Execution Options";
        private const string GpuPrefKey = "HKCU\\Software\\Microsoft\\DirectX\\UserGpuPreferences";
        private const string LayersKey = "HKCU\\Software\\Microsoft\\Windows NT\\CurrentVersion\\AppCompatFlags\\Layers";
        private const string GfxDrivers = "HKLM\\SYSTEM\\CurrentControlSet\\Control\\GraphicsDrivers";
        private const string KernelKey = "HKLM\\SYSTEM\\CurrentControlSet\\Control\\Session Manager\\kernel";
        private const string DisplayClass = "HKLM\\SYSTEM\\CurrentControlSet\\Control\\Class\\{4d36e968-e325-11ce-bfc1-08002be10318}";
        public const string TaskAutoBoost = "5M Optimizer AutoBoost";
        public const string TaskCacheClean = "5M Optimizer CacheClean";

        private static RegEntry D(string p, string n, long v) => new RegEntry(p, n, RegistryValueKind.DWord, v);
        private static RegEntry S(string p, string n, string v) => new RegEntry(p, n, RegistryValueKind.String, v);
        private static RegEntry B(string p, string n, byte[] v) => new RegEntry(p, n, RegistryValueKind.Binary, v);
        private static List<object> L(params string[] s) => s.Cast<object>().ToList();

        /// <summary>
        /// hibernate เปิดอยู่ไหม — ใช้ร่วมกันทั้ง Apply และ Test (เดิมสองที่ตีความค่าที่ไม่มีต่างกัน ทำให้ตั้งแล้วไม่มีผล)
        /// ไม่มี HibernateEnabled -> ใช้ HibernateEnabledDefault -> ไม่มีทั้งคู่ถือว่าเปิด (ค่าเริ่มต้นของ Windows)
        /// </summary>
        private static bool HibernateOn()
        {
            const string k = "HKLM\\SYSTEM\\CurrentControlSet\\Control\\Power";
            object v = Reg.Get(k, "HibernateEnabled") ?? Reg.Get(k, "HibernateEnabledDefault");
            if (v == null) return true;
            try { return Reg.ToLong(v) != 0; } catch { return true; }
        }

        /// <summary>แยก "A=1;B=2;" เป็นรายการ (คงลำดับ) แล้วรวมกลับ</summary>
        private static string MergeKv(string cur, IEnumerable<KeyValuePair<string, string>> set)
        {
            var keys = new List<string>(); var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var pair in (cur ?? "").Split(';'))
            {
                var m = Regex.Match(pair, @"^\s*([^=]+)=(.*)$");
                if (!m.Success) continue;
                string k = m.Groups[1].Value.Trim();
                if (!map.ContainsKey(k)) keys.Add(k);
                map[k] = m.Groups[2].Value.Trim();
            }
            foreach (var kv in set) { if (!map.ContainsKey(kv.Key)) keys.Add(kv.Key); map[kv.Key] = kv.Value; }
            return string.Join(";", keys.Select(k => k + "=" + map[k])) + ";";
        }

        /// <summary>PCI device ของ class ที่ต่ออยู่ (Display / Net)</summary>
        public static List<string> PciDevices(string pnpClass)
        {
            var l = new List<string>();
            foreach (var d in Wmi.TryQuery($"SELECT DeviceID, PNPClass, Present FROM Win32_PnPEntity WHERE PNPClass='{Wmi.Esc(pnpClass)}'"))
            {
                string id = d["DeviceID"] as string;
                if (id != null && id.StartsWith("PCI\\", StringComparison.OrdinalIgnoreCase) && (d["Present"] as bool? ?? true)) l.Add(id);
            }
            return l;
        }

        public static readonly List<Tweak> All = Build();

        private static List<Tweak> Build()
        {
            var c = new List<Tweak>();

            // =================================================================== POWER
            c.Add(new Tweak
            {
                Id = "power.plan", Category = "Power", Risk = "Low",
                Name = "Power Plan: Ultimate Performance (FiveM)",
                Desc = "สร้าง power plan ของโปรแกรมเอง (คัดลอกจาก Ultimate Performance ถ้าเครื่องไม่รองรับใช้ High Performance) แล้วตั้งเป็นค่าใช้งาน\n" +
                       "- MinProcessorState / MaxProcessorState: CPU ไม่ลดความถี่\n" +
                       "- DisableCoreParking: ทุก core พร้อมทำงาน ลด FPS ดรอปกะทันหัน\n" +
                       "- DisableUsbSuspend: เมาส์/คีย์บอร์ดไม่หลับ\n" +
                       "- PcieAspmOff: ปิด PCIe Link State Power Management (GPU ไม่ลด power state)\n" +
                       "- BoostMode: 0=ปิด 1=Enabled 2=Aggressive 3=Efficient 4=Efficient Aggressive\n" +
                       "- EnergyPerfPreference (EPP): 0=performance สูงสุด ... 100=ประหยัดไฟ\n" +
                       "- DisableIdle=true: ปิด C-state idle — CPU ร้อนมาก ใช้เฉพาะเดสก์ท็อประบายความร้อนดี\n" +
                       "ApplyOnBattery=false: ตอนใช้แบตเตอรี่ตั้งค่าแบบประหยัด (plan ที่คัดลอกมามีค่าตอนใช้แบตเตอรี่แรงอยู่แล้ว)\n" +
                       "ย้อนกลับ = กลับไป plan เดิมและลบ plan ของโปรแกรม",
                Params = new JObj { ["MinProcessorState"] = 100L, ["MaxProcessorState"] = 100L, ["DisableCoreParking"] = true, ["DisableUsbSuspend"] = true, ["PcieAspmOff"] = true, ["DiskNeverSleep"] = true, ["ApplyOnBattery"] = false, ["BoostMode"] = 2L, ["EnergyPerfPreference"] = 0L, ["DisableIdle"] = false, ["PlanName"] = "FiveM Ultimate (FrameX)" },
                Apply = p =>
                {
                    string g = Fmo.PlanGuid;
                    foreach (var k in new[] { "MinProcessorState", "MaxProcessorState", "EnergyPerfPreference" })
                        if (p.Has(k) && (p.Long(k) < 0 || p.Long(k) > 100)) throw new FmoException($"{k} ต้องอยู่ระหว่าง 0-100");
                    if (p.Has("BoostMode") && (p.Long("BoostMode") < 0 || p.Long("BoostMode") > 6)) throw new FmoException("BoostMode ต้องเป็น 0-6");
                    string cur = Ops.ActiveScheme();
                    if (cur != null && cur != g && Backup.FirstTouch("POWER|active")) Backup.Add(Backup.Action("PowerActive", "Guid", cur));
                    if (!Ops.SchemeExists(g))
                    {
                        if (Backup.FirstTouch("POWER|plan")) Backup.Add(Backup.Action("PowerDeletePlan"));
                        var r = Native.Try("powercfg.exe", "-duplicatescheme", "e9a42b02-d5df-448d-aa00-03f14749eb61", g);
                        if (!Fmo.DryRun && !Ops.SchemeExists(g))
                        {
                            Fmo.Log("  Ultimate Performance ไม่รองรับบนเครื่องนี้ -> ใช้ High Performance แทน", LogLevel.WARN);
                            Native.Try("powercfg.exe", "-duplicatescheme", "8c5e7fda-e8bf-4a96-9a85-a6e23a8c635c", g);
                            if (!Ops.SchemeExists(g)) throw new FmoException("สร้าง power plan ไม่ได้ (เครื่อง Modern Standby บางรุ่นซ่อน High/Ultimate Performance) — ใช้โหมด \"Best performance\" ใน Settings > Power แทน");
                        }
                    }
                    Native.Do(true, "powercfg.exe", "-changename", g, p.Str("PlanName"));
                    var modes = new List<string> { "-setacvalueindex" };
                    if (p.Bool("ApplyOnBattery")) modes.Add("-setdcvalueindex");
                    foreach (var m in modes)
                    {
                        Native.Do("powercfg.exe", m, g, "SUB_PROCESSOR", "PROCTHROTTLEMIN", p.Long("MinProcessorState").ToString(Fmo.IC));
                        Native.Do("powercfg.exe", m, g, "SUB_PROCESSOR", "PROCTHROTTLEMAX", p.Long("MaxProcessorState").ToString(Fmo.IC));
                        if (p.Bool("DisableCoreParking")) Native.Do("powercfg.exe", m, g, "SUB_PROCESSOR", "CPMINCORES", "100");
                        if (p.Bool("DisableUsbSuspend")) Native.Do("powercfg.exe", m, g, "2a737441-1930-4402-8d77-b2bebba308a3", "48e6b7a6-50f5-4782-a5d4-53bb8f07e226", "0");
                        if (p.Bool("PcieAspmOff")) Native.Do("powercfg.exe", m, g, "SUB_PCIEXPRESS", "ASPM", "0");
                        if (p.Bool("DiskNeverSleep")) Native.Do("powercfg.exe", m, g, "SUB_DISK", "DISKIDLE", "0");
                        if (m == "-setacvalueindex" && !Fmo.DryRun) Native.Try("powercfg.exe", m, g, PowerPlans.WifiSub, PowerPlans.WifiPower, "0");   // Wi-Fi ไม่ประหยัดไฟตอนเสียบสาย (เครื่องที่ไม่มี Wi-Fi อาจไม่มีค่านี้ — ไม่ถือว่าล้มเหลว)
                        if (p.Has("BoostMode")) Native.Do("powercfg.exe", m, g, "SUB_PROCESSOR", "PERFBOOSTMODE", p.Long("BoostMode").ToString(Fmo.IC));
                        if (p.Has("EnergyPerfPreference")) Native.Do("powercfg.exe", m, g, "SUB_PROCESSOR", "PERFEPP", p.Long("EnergyPerfPreference").ToString(Fmo.IC));
                        Native.Do("powercfg.exe", m, g, "SUB_PROCESSOR", "IDLEDISABLE", p.Bool("DisableIdle") ? "1" : "0");
                    }
                    if (!p.Bool("ApplyOnBattery"))
                    {
                        foreach (var dc in new[] { new[] { "SUB_PROCESSOR", "PROCTHROTTLEMIN", "5" }, new[] { "SUB_PROCESSOR", "PROCTHROTTLEMAX", "100" }, new[] { "SUB_PROCESSOR", "PERFBOOSTMODE", "1" }, new[] { "SUB_PROCESSOR", "PERFEPP", "50" }, new[] { "SUB_PROCESSOR", "IDLEDISABLE", "0" }, new[] { "SUB_PROCESSOR", "CPMINCORES", "10" }, new[] { "SUB_DISK", "DISKIDLE", "600" }, new[] { "SUB_PCIEXPRESS", "ASPM", "2" } })
                            Native.Do(true, "powercfg.exe", "-setdcvalueindex", g, dc[0], dc[1], dc[2]);
                        Fmo.Log("  ตอนใช้แบตเตอรี่: ตั้งค่าแบบประหยัด (ApplyOnBattery=false)");
                    }
                    Native.Do("powercfg.exe", "-setactive", g);
                },
                Test = p => Ops.ActiveScheme() == Fmo.PlanGuid
            });

            c.Add(new Tweak
            {
                Id = "power.throttling", Category = "Power", Risk = "Low", Reboot = true,
                Name = "ปิด Power Throttling",
                Desc = "ปิดระบบที่ Windows ลดความเร็ว CPU ให้โปรแกรมที่ทำงานเบื้องหลัง (EcoQoS) ป้องกันเกม/Discord/OBS ถูกลดความเร็วเมื่อสลับหน้าต่าง",
                Registry = p => new[] { D("HKLM\\SYSTEM\\CurrentControlSet\\Control\\Power\\PowerThrottling", "PowerThrottlingOff", 1) }
            });

            c.Add(new Tweak
            {
                Id = "power.hibernate", Category = "Power", Risk = "Low",
                Name = "ปิด Hibernate / Fast Startup",
                Desc = "ปิด hiberfil.sys (คืนพื้นที่ดิสก์เท่ากับขนาด RAM) และปิด Fast Startup ทุกครั้งที่เปิดเครื่องเป็น clean boot ของ driver จริง ๆ ลดปัญหา driver ค้าง\n" +
                       "โน้ตบุ๊ก: ข้ามอัตโนมัติ (ถ้าปิด hibernate เครื่องจะดับทันทีตอนแบตเตอรี่วิกฤต) — ตั้ง AllowOnLaptop=true ถ้าต้องการ",
                Params = new JObj { ["AllowOnLaptop"] = false },
                Apply = p =>
                {
                    if (Fmo.Win.IsLaptop && !p.Bool("AllowOnLaptop")) throw new SkipException("โน้ตบุ๊ก — ไม่ปิด hibernate (ตั้ง AllowOnLaptop=true ถ้าต้องการ)");
                    if (!HibernateOn()) { Fmo.Log("  hibernate ปิดอยู่แล้ว"); return; }
                    if (Backup.FirstTouch("POWER|hibernate")) Backup.Add(Backup.Action("HibernateOn"));
                    Native.Do("powercfg.exe", "/hibernate", "off");
                },
                Test = p => !HibernateOn()
            });

            // =================================================================== GAME
            c.Add(new Tweak
            {
                Id = "game.gamemode", Category = "Game", Risk = "Low",
                Name = "เปิด Game Mode",
                Desc = "Game Mode ของ Windows จัดลำดับ CPU/GPU ให้เกมที่อยู่หน้าจอ และหยุด Windows Update/การแจ้งเตือนระหว่างเล่น (Win10 1903+ และ Win11)",
                Params = new JObj { ["Enabled"] = true },
                Registry = p => new[]
                {
                    D("HKCU\\Software\\Microsoft\\GameBar", "AllowAutoGameMode", p.Bool("Enabled") ? 1 : 0),
                    D("HKCU\\Software\\Microsoft\\GameBar", "AutoGameModeEnabled", p.Bool("Enabled") ? 1 : 0),
                },
                // สถานะ: Windows 11 (หน้า Settings) เขียนแค่ AutoGameModeEnabled และเครื่องใหม่ไม่มีค่าเลย = เปิดอยู่โดยค่าเริ่มต้น
                Test = p => (Reg.Get("HKCU\\Software\\Microsoft\\GameBar", "AutoGameModeEnabled") is int v ? v : 1) == (p.Bool("Enabled") ? 1 : 0)
            });

            c.Add(new Tweak
            {
                Id = "game.ducking", Category = "Game", Risk = "Low",
                Name = "ไม่ลดเสียงเกมตอนคุยวอยซ์ (Communications ducking)",
                Desc = "ค่าเริ่มต้นของ Windows: เมื่อมี 'การสื่อสาร' (voice ของ FiveM/pma-voice, Discord, LINE) จะลดเสียงอื่นลง 80% — เสียงเกม/รถ/ปืนหายทุกครั้งที่มีคนพูด\n" +
                       "ตั้งเป็น 'Do nothing' (เหมือน Control Panel > Sound > Communications) — ย้อนกลับได้\n" +
                       "Mode: 3 = ไม่ลดเสียง (แนะนำ), 1 = ลด 50%, 0 = ปิดเสียงอื่นทั้งหมด, (ค่าเริ่มของ Windows = ลด 80%)",
                Params = new JObj { ["Mode"] = 3L },
                Registry = p =>
                {
                    long m = p.Long("Mode");
                    if (m < 0 || m > 3) throw new FmoException("Mode ต้องเป็น 0-3");
                    return new[] { D("HKCU\\Software\\Microsoft\\Multimedia\\Audio", "UserDuckingPreference", m) };
                }
            });

            c.Add(new Tweak
            {
                Id = "game.gamedvr", Category = "Game", Risk = "Low",
                Name = "ปิด Xbox Game Bar / Game DVR (บันทึกเบื้องหลัง)",
                Desc = "Game DVR บันทึกภาพเบื้องหลังตลอดเวลา กิน GPU encoder และทำให้เฟรมกระตุก ปิดทั้งแบบ user และ policy (ShadowPlay/OBS ไม่กระทบ)",
                Params = new JObj { ["DisableGameBarOverlay"] = true },
                Registry = p =>
                {
                    var l = new List<RegEntry>
                    {
                        D("HKCU\\System\\GameConfigStore", "GameDVR_Enabled", 0),
                        D("HKCU\\Software\\Microsoft\\Windows\\CurrentVersion\\GameDVR", "AppCaptureEnabled", 0),
                        D("HKLM\\SOFTWARE\\Policies\\Microsoft\\Windows\\GameDVR", "AllowGameDVR", 0),
                    };
                    if (p.Bool("DisableGameBarOverlay"))
                    {
                        l.Add(D("HKCU\\Software\\Microsoft\\GameBar", "UseNexusForGameBarEnabled", 0));
                        l.Add(D("HKCU\\Software\\Microsoft\\GameBar", "ShowStartupPanel", 0));
                    }
                    return l;
                }
            });

            c.Add(new Tweak
            {
                Id = "game.fse", Category = "Game", Risk = "Medium",
                Name = "ปิด Fullscreen Optimizations (ทั้งระบบ)",
                Desc = "บังคับ Exclusive Fullscreen จริงสำหรับเกม DirectX ลด input lag ในบางเครื่อง\nหมายเหตุ: บน Win11 + Windowed Optimizations บางเครื่อง Borderless ลื่นกว่า ถ้าเล่น Borderless ไม่ต้องเปิดอันนี้",
                Registry = p => new[]
                {
                    D("HKCU\\System\\GameConfigStore", "GameDVR_FSEBehaviorMode", 2),
                    D("HKCU\\System\\GameConfigStore", "GameDVR_FSEBehavior", 2),
                    D("HKCU\\System\\GameConfigStore", "GameDVR_HonorUserFSEBehaviorMode", 1),
                    D("HKCU\\System\\GameConfigStore", "GameDVR_DXGIHonorFSEWindowsCompatible", 1),
                    D("HKCU\\System\\GameConfigStore", "GameDVR_EFSEFeatureFlags", 0),
                }
            });

            c.Add(new Tweak
            {
                Id = "game.windowed", Category = "Game", Risk = "Low", OS = "11",
                Name = "Optimizations for windowed games (Win11)",
                Desc = "ใช้ flip-model กับเกม DX10/11 ที่เล่นแบบ Windowed/Borderless ลด latency และให้ VRR ทำงานในโหมด Borderless (FiveM แนะนำ Borderless + อันนี้)\nรวมกับค่าเดิมใน DirectXUserGlobalSettings (ไม่เขียนทับค่าอื่น)",
                Params = new JObj { ["SwapEffectUpgrade"] = true, ["VRROptimize"] = true },
                Registry = p =>
                {
                    string cur = Reg.Get(GpuPrefKey, "DirectXUserGlobalSettings") as string;
                    string v = MergeKv(cur, new[]
                    {
                        new KeyValuePair<string, string>("SwapEffectUpgradeEnable", p.Bool("SwapEffectUpgrade") ? "1" : "0"),
                        new KeyValuePair<string, string>("VRROptimizeEnable", p.Bool("VRROptimize") ? "1" : "0"),
                    });
                    return new[] { S(GpuPrefKey, "DirectXUserGlobalSettings", v) };
                }
            });

            c.Add(new Tweak
            {
                Id = "game.mmcss", Category = "Game", Risk = "Low", Reboot = true,
                Name = "MMCSS: จัดลำดับความสำคัญให้เกม",
                Desc = "ปรับ Multimedia Class Scheduler\n- SystemResponsiveness: % CPU สำรองให้งานเบื้องหลัง (ค่าเริ่ม 20, เกม 10; ต่ำกว่า 10 Windows ปัดเป็น 10)\n- NetworkThrottlingIndex: 4294967295 (0xFFFFFFFF) = ปิดการจำกัด packet ขณะเล่นสื่อ\n- Tasks\\Games: GPU Priority 8 / Priority 6 / Scheduling Category High / SFIO Priority High",
                Params = new JObj { ["SystemResponsiveness"] = 10L, ["NetworkThrottlingIndex"] = 4294967295L, ["GpuPriority"] = 8L, ["Priority"] = 6L, ["SchedulingCategory"] = "High", ["SFIOPriority"] = "High" },
                Registry = p =>
                {
                    string g = MMCSS + "\\Tasks\\Games";
                    return new[]
                    {
                        D(MMCSS, "SystemResponsiveness", p.Long("SystemResponsiveness")),
                        D(MMCSS, "NetworkThrottlingIndex", p.Long("NetworkThrottlingIndex")),
                        D(g, "GPU Priority", p.Long("GpuPriority")),
                        D(g, "Priority", p.Long("Priority")),
                        S(g, "Scheduling Category", p.Str("SchedulingCategory")),
                        S(g, "SFIO Priority", p.Str("SFIOPriority")),
                    };
                }
            });

            c.Add(new Tweak
            {
                Id = "game.prioritysep", Category = "Game", Risk = "Low",
                Name = "Win32PrioritySeparation (foreground boost)",
                Desc = "กำหนดว่า Windows แบ่ง time-slice ให้โปรแกรมหน้าจอมากแค่ไหน\n38 (0x26) = short, variable, foreground boost สูงสุด (นิยมสำหรับเกม)\n42 (0x2A) = short, fixed  |  2 = ค่าเริ่มต้น Windows\nลองสลับ 38/42 แล้วดูค่า 1% low FPS",
                Params = new JObj { ["Value"] = 38L },
                Registry = p => new[] { D("HKLM\\SYSTEM\\CurrentControlSet\\Control\\PriorityControl", "Win32PrioritySeparation", p.Long("Value")) }
            });

            // =================================================================== GPU
            c.Add(new Tweak
            {
                Id = "game.hags", Category = "Gpu", Risk = "Medium", Reboot = true,
                Name = "Hardware-Accelerated GPU Scheduling (HAGS)",
                Desc = "ให้ GPU จัดการคิวงานเอง ลดภาระ CPU (ต้อง GPU NVIDIA GTX 10xx+/AMD RX 5000+ และ driver ใหม่)\nHwSchMode: 2 = เปิด, 1 = ปิด\nFiveM: บางเครื่อง FPS ขึ้น บางเครื่อง stutter — ทดสอบทั้ง Enabled=true/false แล้ววัด FPS",
                Params = new JObj { ["Enabled"] = true },
                Registry = p => new[] { D(GfxDrivers, "HwSchMode", p.Bool("Enabled") ? 2 : 1) }
            });

            c.Add(new Tweak
            {
                Id = "game.mpo", Category = "Gpu", Risk = "Medium", Reboot = true,
                Name = "ปิด Multiplane Overlay (MPO)",
                Desc = "แก้อาการจอกะพริบ/stutter/จอดำแวบ ตอน Alt+Tab หรือเปิด Discord/Browser ทับเกม (พบบ่อยกับ NVIDIA และจอหลายตัว) — ถ้าไม่มีอาการไม่จำเป็นต้องเปิด\nOverlayTestMode=5 (ค่าที่ NVIDIA แนะนำ) — ⚠ Windows 11 24H2 ขึ้นไปมีรายงานว่าไม่อ่านค่านี้แล้ว ตรวจผลด้วย dxdiag > Display > MPO",
                Registry = p => new[] { D("HKLM\\SOFTWARE\\Microsoft\\Windows\\Dwm", "OverlayTestMode", 5) }
            });

            // =================================================================== FIVEM
            c.Add(new Tweak
            {
                Id = "fivem.priority", Category = "FiveM", Risk = "Medium",
                Name = "ตั้ง CPU Priority = High ให้ FiveM อัตโนมัติ",
                Desc = "ใช้ Image File Execution Options (PerfOptions\\CpuPriorityClass) ให้ Windows ตั้ง priority ทุกครั้งที่เกมเปิด\nCpuPriorityClass: 3=High, 6=Above Normal, 2=Normal (ไม่แนะนำ Realtime)\nAutoDetect: หาชื่อ process ทุก game build ที่มีในเครื่องเพิ่มให้อัตโนมัติ",
                Params = new JObj
                {
                    ["CpuPriorityClass"] = 3L, ["AutoDetect"] = true,
                    ["ProcessNames"] = L("FiveM_GTAProcess.exe", "FiveM_b2189_GTAProcess.exe", "FiveM_b2372_GTAProcess.exe", "FiveM_b2545_GTAProcess.exe", "FiveM_b2612_GTAProcess.exe", "FiveM_b2699_GTAProcess.exe", "FiveM_b2802_GTAProcess.exe", "FiveM_b2944_GTAProcess.exe", "FiveM_b3095_GTAProcess.exe", "FiveM_b3258_GTAProcess.exe", "FiveM_b3323_GTAProcess.exe", "FiveM_b3407_GTAProcess.exe", "FiveM_b3570_GTAProcess.exe")
                },
                Registry = p =>
                {
                    long cls = p.Long("CpuPriorityClass");
                    if (cls != 1 && cls != 2 && cls != 3 && cls != 5 && cls != 6) throw new FmoException("CpuPriorityClass ต้องเป็น 1,2,3,5,6 (ไม่อนุญาต Realtime=4)");
                    var names = new List<string>(p.List("ProcessNames"));
                    if (p.Bool("AutoDetect")) names.AddRange(FiveM.Executables(warn: false).Select(Path.GetFileName).Where(n => !n.Equals("FiveM.exe", StringComparison.OrdinalIgnoreCase)));
                    // จำกัดเฉพาะ process ของ FiveM — กันใช้ preset ปลอมไปตั้ง IFEO ให้โปรแกรมอื่น
                    return names.Where(n => Regex.IsMatch(n, @"^FiveM[\w\-. ]*\.exe$", RegexOptions.IgnoreCase)).Distinct(StringComparer.OrdinalIgnoreCase)
                                .Select(n => D(IFEO + "\\" + n + "\\PerfOptions", "CpuPriorityClass", cls)).ToList();
                }
            });

            c.Add(new Tweak
            {
                Id = "fivem.gpupref", Category = "FiveM", Risk = "Low",
                Name = "บังคับ FiveM ใช้ GPU แยก (High Performance GPU)",
                Desc = "ตั้ง Graphics preference ของ Windows ให้ FiveM.exe และ GTAProcess ทุก build ใช้การ์ดจอแยก (สำคัญมากกับโน้ตบุ๊ก)\nGpuPreference: 2=High performance, 1=Power saving, 0=ให้ Windows เลือก  (รวมกับค่าเดิมของ exe นั้น)",
                Params = new JObj { ["GpuPreference"] = 2L, ["ExtraExePaths"] = new List<object>() },
                Registry = p => FiveM.Executables(p.List("ExtraExePaths")).Select(exe =>
                    S(GpuPrefKey, exe, MergeKv(Reg.Get(GpuPrefKey, exe) as string, new[] { new KeyValuePair<string, string>("GpuPreference", p.Long("GpuPreference").ToString(Fmo.IC)) }))).ToList()
            });

            c.Add(new Tweak
            {
                Id = "fivem.compat", Category = "FiveM", Risk = "Low",
                Name = "Compatibility flags ให้ FiveM (FSO / High DPI)",
                Desc = "เทียบเท่าคลิกขวา > Properties > Compatibility ของไฟล์เกม\n- DisableFSO: DISABLEDXMAXIMIZEDWINDOWEDMODE (ปิด Fullscreen Optimizations เฉพาะ FiveM)\n- HighDpiAware: HIGHDPIAWARE (กัน Windows scale ภาพ เบลอ/เมาส์เพี้ยนบนจอ 125-150%)\nรวมกับ flag เดิม (เช่น RUNASADMIN) ไม่เขียนทับ",
                Params = new JObj { ["DisableFSO"] = true, ["HighDpiAware"] = true, ["ExtraExePaths"] = new List<object>() },
                Registry = p =>
                {
                    var flags = new List<string>();
                    if (p.Bool("DisableFSO")) flags.Add("DISABLEDXMAXIMIZEDWINDOWEDMODE");
                    if (p.Bool("HighDpiAware")) flags.Add("HIGHDPIAWARE");
                    if (flags.Count == 0) return new RegEntry[0];
                    return FiveM.Executables(p.List("ExtraExePaths")).Select(exe =>
                    {
                        var tok = new List<string>();
                        foreach (var x in ((Reg.Get(LayersKey, exe) as string) ?? "").Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries))
                            if (x != "~" && !tok.Contains(x)) tok.Add(x);
                        foreach (var x in flags) if (!tok.Contains(x)) tok.Add(x);
                        return S(LayersKey, exe, "~ " + string.Join(" ", tok));
                    }).ToList();
                }
            });

            c.Add(new Tweak
            {
                Id = "fivem.cache", Category = "FiveM", Risk = "Low",
                Name = "ล้าง Cache FiveM (คงไฟล์เกมไว้)",
                Desc = "ลบ data\\cache (เว้น subprocess) / server-cache / server-cache-priv / crashes / logs ที่สะสมจนโหลดช้า texture หาย หรือกระตุกตอนเข้าเมือง\nไม่ลบ game-storage (ไม่ต้องโหลดเกมใหม่) — ครั้งแรกหลังล้างจะโหลดเข้าเซิร์ฟเวอร์นานขึ้นเล็กน้อย\n*ข้ามถ้า FiveM เปิดอยู่ / ย้อนกลับไม่ได้ (เป็นแค่ cache)",
                Params = new JObj { ["Folders"] = L("cache", "server-cache", "server-cache-priv"), ["IncludeCrashes"] = true, ["IncludeLogs"] = true, ["KeepSubprocess"] = true },
                Apply = p =>
                {
                    var fm = FiveM.Paths();
                    if (!fm.Exists) throw new SkipException("ไม่พบ FiveM ที่ " + fm.App);
                    if (FiveM.Running()) throw new SkipException("FiveM กำลังทำงานอยู่ ปิดเกมก่อนแล้วลองใหม่");
                    double total = 0;
                    foreach (var f in p.List("Folders"))
                    {
                        if (Regex.IsMatch(f, @"[\\/:]|\.\.") || f.Equals("game-storage", StringComparison.OrdinalIgnoreCase)) { Fmo.Log("  ข้ามโฟลเดอร์ไม่ปลอดภัย: " + f, LogLevel.WARN); continue; }
                        string path = Path.Combine(fm.Data, f);
                        if (!Directory.Exists(path)) continue;
                        if (f.Equals("cache", StringComparison.OrdinalIgnoreCase) && p.Bool("KeepSubprocess"))
                        {
                            foreach (var it in new DirectoryInfo(path).GetFileSystemInfos())
                            {
                                if (it.Name.Equals("subprocess", StringComparison.OrdinalIgnoreCase) || it.Name.Equals("game-storage", StringComparison.OrdinalIgnoreCase)) continue;
                                if (it is DirectoryInfo) total += SafeDelete.ClearFolder(it.FullName, removeFolder: true);
                                else
                                {
                                    double mb = Math.Round(((FileInfo)it).Length / 1048576.0, 1);
                                    if (!Fmo.DryRun) { try { SafeFs.DeleteFileIn(path, it.Name); } catch { } }   // ลบผ่าน handle (กันสลับโฟลเดอร์เป็น junction)
                                    total += mb;
                                }
                            }
                        }
                        else total += SafeDelete.ClearFolder(path);
                    }
                    if (p.Bool("IncludeCrashes")) total += SafeDelete.ClearFolder(Path.Combine(fm.App, "crashes"));
                    if (p.Bool("IncludeLogs")) total += SafeDelete.ClearFolder(Path.Combine(fm.App, "logs"));
                    Fmo.Log($"  คืนพื้นที่ประมาณ {Math.Round(total, 1)} MB", LogLevel.OK);
                }
            });

            c.Add(new Tweak
            {
                Id = "fivem.graphics", Category = "FiveM", Risk = "Medium",
                Name = "ปรับกราฟิกในเกม (gta5_settings.xml)",
                Desc = "แก้ไฟล์ตั้งค่ากราฟิกของ FiveM (%AppData%\\CitizenFX\\gta5_settings.xml) โดยตรง — ปัจจัยที่เพิ่ม FPS ได้มากที่สุด\n" +
                       "Profile: Auto (เลือกตาม VRAM จริง + ความละเอียดจอ) / FPS (ต่ำสุด) / Competitive (ต่ำแต่มองเห็นชัด: AF16, FXAA, LOD กลาง) / Balanced (สวยพอดี ลื่น) / Custom (ใช้เฉพาะ Settings)\n" +
                       "Settings = ค่าที่ override ทับ profile (ชื่อ = tag ใน XML เช่น TextureQuality, ShadowQuality; 0 = Normal)\n" +
                       "IncludeGtaV=true จะแก้ Documents\\Rockstar Games\\GTA V\\settings.xml ด้วย\n" +
                       "ไฟล์เดิมถูก backup อัตโนมัติ — ต้องเปิดเกมอย่างน้อย 1 ครั้งก่อนให้ไฟล์ถูกสร้าง",
                Params = new JObj { ["Profile"] = "FPS", ["MakeReadOnly"] = false, ["IncludeGtaV"] = false, ["Settings"] = new JObj() },
                Apply = Graphics.Apply
            });

            c.Add(new Tweak
            {
                Id = "fivem.defender", Category = "FiveM", Risk = "Medium",
                Name = "Windows Defender: ยกเว้นการสแกนโฟลเดอร์/โพรเซส FiveM",
                Desc = "Defender สแกนไฟล์ cache/stream นับหมื่นไฟล์ตอนเข้าเซิร์ฟเวอร์และตอนขับรถเข้าพื้นที่ใหม่ ทำให้โหลดช้าและ stutter\nเพิ่ม exclusion โฟลเดอร์ FiveM และ process ของเกมแบบ path เต็ม (ไม่ยกเว้นไฟล์ชื่อเดียวกันที่อื่น) — ใส่ path เพิ่มได้ใน ExtraPaths\n⚠ ไฟล์ในโฟลเดอร์นี้จะไม่ถูกสแกน — ดาวน์โหลด mod/menu จากแหล่งไม่น่าเชื่อถือจะเสี่ยงขึ้น",
                Params = new JObj { ["IncludeFiveMFolder"] = true, ["IncludeProcesses"] = true, ["ExtraPaths"] = new List<object>() },
                Apply = p =>
                {
                    var fm = FiveM.Paths();
                    var paths = new List<string>();
                    if (p.Bool("IncludeFiveMFolder") && Directory.Exists(fm.Root)) paths.Add(fm.Root);
                    paths.AddRange(p.List("ExtraPaths").Select(Path.GetFullPath).Where(SafeExclusion));
                    var procs = p.Bool("IncludeProcesses") ? FiveM.Executables() : new List<string>();
                    if (paths.Count == 0 && procs.Count == 0) throw new SkipException("ไม่พบ FiveM");
                    Defender.AddExclusions(paths, procs);
                }
            });

            c.Add(new Tweak
            {
                Id = "fivem.citizenfx", Category = "FiveM", Risk = "Medium",
                Name = "CitizenFX.ini (ตั้งค่า client ระดับลึก)",
                Desc = "แก้ไฟล์ FiveM.app\\CitizenFX.ini section [Game] (backup อัตโนมัติ, คง encoding เดิมของไฟล์)\n" +
                       "- DisableNVSP: FiveM ปิด NVIDIA overlay/ShadowPlay อยู่แล้วโดยค่าเริ่มต้น (overlay ทำให้ crash) 1 = บังคับปิด (แนะนำ) / 0 = เปิด overlay + Instant Replay (อาจ crash บ่อยขึ้น)\n" +
                       "- เพิ่ม key อื่นได้เองใน Settings เช่น UpdateChannel = production / beta / canary",
                Params = new JObj { ["Section"] = "Game", ["Settings"] = new JObj { ["DisableNVSP"] = "1" } },
                Apply = p =>
                {
                    var fm = FiveM.Paths();
                    if (!fm.Exists) throw new SkipException("ไม่พบ FiveM ที่ " + fm.App);
                    if (FiveM.Running()) throw new SkipException("ปิด FiveM ก่อน");
                    string sec = p.Str("Section");
                    if (!Regex.IsMatch(sec, @"^[\w ]+$")) throw new FmoException("ชื่อ Section ไม่ถูกต้อง");
                    var vals = p.Obj("Settings").Select(kv => new KeyValuePair<string, string>(kv.Key, kv.Value is bool b ? (b ? "1" : "0") : Convert.ToString(kv.Value, Fmo.IC))).ToList();
                    foreach (var kv in vals) if (!Regex.IsMatch(kv.Key, @"^[\w.]+$") || kv.Value.Contains("\n")) throw new FmoException("key/value ไม่ถูกต้อง: " + kv.Key);
                    string ini = Path.Combine(fm.App, "CitizenFX.ini");
                    // ไฟล์ยังไม่มี: บันทึกให้ย้อนโดยลบเฉพาะ key ที่โปรแกรมใส่ (ไม่ลบทั้งไฟล์ — FiveM อาจเขียนค่าของตัวเองเพิ่มภายหลัง)
                    if (!File.Exists(ini)) { if (Backup.FirstTouch("NEWFILE|" + ini)) Backup.Add(Backup.Action("IniRemoveKeys", "Path", ini, "Section", sec, "Keys", vals.Select(kv => (object)kv.Key).ToList())); Fmo.Log("  ไม่มี CitizenFX.ini — จะสร้างใหม่"); }
                    else Ops.BackupFile(ini);
                    int n = Ops.SetIniValues(ini, sec, vals);
                    Fmo.Log($"  CitizenFX.ini : แก้ไข {n} ค่า", LogLevel.OK);
                }
            });

            c.Add(new Tweak
            {
                Id = "fivem.channel", Category = "FiveM", Risk = "Low",
                Name = "FiveM Update channel (production / beta / canary)",
                Desc = "ช่องอัปเดตของ FiveM ใน CitizenFX.ini (UpdateChannel)\n" +
                       "- production: เวอร์ชันเสถียร (แนะนำ)\n- beta: ได้ฟีเจอร์ก่อน อาจมี bug\n- canary: build ทดสอบรายวัน crash บ่อยที่สุด\n" +
                       "ต้องปิด FiveM ก่อน — FiveM จะอัปเดต/ดาวน์เกรดเองตอนเปิดครั้งถัดไป (backup ไฟล์เดิมอัตโนมัติ)",
                Params = new JObj { ["Channel"] = "production" },
                Apply = p =>
                {
                    string ch = p.Str("Channel").Trim().ToLowerInvariant();
                    if (ch != "production" && ch != "beta" && ch != "canary") throw new FmoException("Channel ต้องเป็น production / beta / canary");
                    var fm = FiveM.Paths();
                    string ini = Path.Combine(fm.App, "CitizenFX.ini");
                    if (!File.Exists(ini)) throw new SkipException("ไม่พบ CitizenFX.ini — เปิด FiveM 1 ครั้งก่อน");
                    if (FiveM.Running()) throw new SkipException("ปิด FiveM ก่อน");
                    string cur = FiveMInsight.Channel();
                    if (cur == ch) { Fmo.Log($"  UpdateChannel = {ch} (ตั้งไว้แล้ว)"); return; }
                    Ops.BackupFile(ini);
                    Ops.SetIniValues(ini, "Game", new List<KeyValuePair<string, string>> { new KeyValuePair<string, string>("UpdateChannel", ch) });
                    Fmo.Log($"  UpdateChannel : {cur} -> {ch} (FiveM จะเปลี่ยนเวอร์ชันตอนเปิดครั้งถัดไป)", LogLevel.OK);
                },
                Test = p => FiveMInsight.Channel() == p.Str("Channel").Trim().ToLowerInvariant()
            });

            // =================================================================== INPUT
            c.Add(new Tweak
            {
                Id = "input.mouse", Category = "Input", Risk = "Low",
                Name = "ปิด Mouse Acceleration (Enhance pointer precision)",
                Desc = "เมาส์ขยับ 1:1 ตามมือ เล็ง/ขับรถใน FiveM แม่นขึ้น (มีผลหลัง sign-out หรือ restart)",
                Registry = p => new[]
                {
                    S("HKCU\\Control Panel\\Mouse", "MouseSpeed", "0"),
                    S("HKCU\\Control Panel\\Mouse", "MouseThreshold1", "0"),
                    S("HKCU\\Control Panel\\Mouse", "MouseThreshold2", "0"),
                }
            });

            c.Add(new Tweak
            {
                Id = "input.sticky", Category = "Input", Risk = "Low",
                Name = "ปิด Sticky / Filter / Toggle Keys popup",
                Desc = "กัน popup เด้งเมื่อกด Shift 5 ครั้งระหว่างเล่น (ทำให้หลุดออกจากเกม)",
                Registry = p => new[]
                {
                    S("HKCU\\Control Panel\\Accessibility\\StickyKeys", "Flags", "506"),
                    S("HKCU\\Control Panel\\Accessibility\\ToggleKeys", "Flags", "58"),
                    S("HKCU\\Control Panel\\Accessibility\\Keyboard Response", "Flags", "122"),
                }
            });

            c.Add(new Tweak
            {
                Id = "input.keyboard", Category = "Input", Risk = "Low",
                Name = "Keyboard repeat delay ต่ำสุด / rate สูงสุด",
                Desc = "KeyboardDelay 0-3 (0 = เร็วสุด), KeyboardSpeed 0-31 (31 = เร็วสุด)",
                Params = new JObj { ["KeyboardDelay"] = 0L, ["KeyboardSpeed"] = 31L },
                Registry = p =>
                {
                    long d = p.Long("KeyboardDelay"), s = p.Long("KeyboardSpeed");
                    if (d < 0 || d > 3 || s < 0 || s > 31) throw new FmoException("KeyboardDelay 0-3 / KeyboardSpeed 0-31");
                    return new[] { S("HKCU\\Control Panel\\Keyboard", "KeyboardDelay", d.ToString(Fmo.IC)), S("HKCU\\Control Panel\\Keyboard", "KeyboardSpeed", s.ToString(Fmo.IC)) };
                }
            });

            // =================================================================== NETWORK
            c.Add(new Tweak
            {
                Id = "net.nagle", Category = "Network", Risk = "Low", Reboot = true,
                Name = "ปิด TCP Delayed ACK (TcpAckFrequency=1)",
                Desc = "ส่ง ACK ทันทีทุก packet แทนการรอรวม ลด latency ของการเชื่อมต่อ TCP (โหลด resource / HTTP / voice บางระบบ)\nตัวเกม FiveM ใช้ UDP เป็นหลัก ผลต่อ ping ในเกมจึงเล็กน้อย\n(Windows Vista ขึ้นไปไม่อ่านค่า TCPNoDelay ราย interface แล้ว จึงไม่ได้ตั้ง และไม่ได้ \"ปิด Nagle\" จริง)",
                Params = new JObj { ["TcpAckFrequency"] = 1L },
                Registry = p =>
                {
                    const string bas = "HKLM\\SYSTEM\\CurrentControlSet\\Services\\Tcpip\\Parameters\\Interfaces";
                    var l = new List<RegEntry>();
                    foreach (var sub in Reg.SubKeys(bas))
                    {
                        string k = bas + "\\" + sub;
                        string dhcp = Reg.Get(k, "DhcpIPAddress") as string ?? "";
                        string ip = string.Join("", (Reg.Get(k, "IPAddress") as string[]) ?? new string[0]);
                        if ((dhcp != "" && dhcp != "0.0.0.0") || (ip != "" && ip != "0.0.0.0")) l.Add(D(k, "TcpAckFrequency", p.Long("TcpAckFrequency")));
                    }
                    return l;
                }
            });

            c.Add(new Tweak
            {
                Id = "net.delivery", Category = "Network", Risk = "Low",
                Name = "ปิด Delivery Optimization (P2P Update)",
                Desc = "กัน Windows แชร์ไฟล์ update ให้เครื่องอื่นผ่านอินเทอร์เน็ตของคุณ ซึ่งกิน upload และทำให้ ping แกว่ง (DODownloadMode=0)",
                Registry = p => new[] { D("HKLM\\SOFTWARE\\Policies\\Microsoft\\Windows\\DeliveryOptimization", "DODownloadMode", 0) }
            });

            c.Add(new Tweak
            {
                Id = "net.flushdns", Category = "Network", Risk = "Low",
                Name = "Flush DNS / Reset Winsock (เลือกได้)",
                Desc = "ล้าง DNS cache แก้ปัญหาเข้าเซิร์ฟเวอร์ไม่ได้/โหลด resource ค้าง\nResetWinsock=true จะรีเซ็ต Winsock (ต้องรีสตาร์ต, ใช้เมื่ออินเทอร์เน็ตมีปัญหาเท่านั้น — ย้อนกลับไม่ได้)",
                Params = new JObj { ["ResetWinsock"] = false },
                Apply = p =>
                {
                    Native.Do("ipconfig.exe", "/flushdns");
                    if (p.Bool("ResetWinsock")) { Native.Do("netsh.exe", "winsock", "reset"); Fmo.Log("  Winsock reset แล้ว — กรุณารีสตาร์ต", LogLevel.WARN); }
                }
            });

            c.Add(new Tweak
            {
                Id = "net.adapter", Category = "Network", Risk = "Medium", Reboot = true,
                Name = "การ์ดแลน: ปิด Power Saving / EEE / Green Ethernet",
                Desc = "ปรับ Advanced properties ของการ์ดแลนจริงทุกตัวที่เชื่อมต่ออยู่ (ข้ามค่าที่ driver ไม่มี — ชื่อ keyword เทียบตรงตัว)\n" +
                       "- *EEE, EnableGreenEthernet, GigaLite, PowerSavingMode, ... = 0 : ลด ping spike จากการที่การ์ดเข้าโหมดประหยัดไฟ\n" +
                       "- DisableInterruptModeration=true: ลด latency แต่เพิ่ม CPU (ค่าเริ่ม: ไม่แตะ)\n" +
                       "- DisablePowerManagement: ปิดเฉพาะ 'Allow the computer to turn off this device' (ไม่แตะ Wake-on-LAN)\n" +
                       "*มีผลหลังรีสตาร์ต (ไม่ตัดอินเทอร์เน็ตระหว่าง Apply)",
                Params = new JObj
                {
                    ["DisablePowerManagement"] = true, ["DisableInterruptModeration"] = false,
                    ["Properties"] = new JObj { ["*EEE"] = "0", ["EEELinkAdvertisement"] = "0", ["EnableGreenEthernet"] = "0", ["GigaLite"] = "0", ["PowerSavingMode"] = "0", ["AutoPowerSaveModeEnabled"] = "0", ["EnablePME"] = "0", ["ULPMode"] = "0", ["AdvancedEEE"] = "0" }
                },
                Apply = p =>
                {
                    var ads = Nic.PhysicalUp();
                    if (ads.Count == 0) throw new SkipException("ไม่พบการ์ดแลนที่เชื่อมต่ออยู่");
                    foreach (var a in ads)
                    {
                        Fmo.Log($"  adapter: {a.Name} ({a.Desc})");
                        int hit = 0;
                        foreach (var kv in p.Obj("Properties"))
                        {
                            if (!Regex.IsMatch(kv.Key, @"^\*?[\w]+$")) { Fmo.Log("  keyword ไม่ถูกต้อง: " + kv.Key, LogLevel.WARN); continue; }
                            if (Nic.SetProperty(a, kv.Key, Convert.ToString(kv.Value, Fmo.IC))) hit++;
                        }
                        if (p.Bool("DisableInterruptModeration") && Nic.SetProperty(a, "*InterruptModeration", "0")) hit++;
                        if (p.Bool("DisablePowerManagement")) Nic.DisablePowerManagement(a);
                        if (hit == 0) Fmo.Log("  (adapter นี้ไม่มี property ประหยัดไฟที่รู้จัก)");
                    }
                }
            });

            c.Add(new Tweak
            {
                Id = "net.dns", Category = "Network", Risk = "Low",
                Name = "ตั้ง DNS เร็ว (Cloudflare / Google)",
                Desc = "เปลี่ยน DNS (IPv4) ของการ์ดแลนที่เชื่อมต่ออยู่ ช่วย resolve ชื่อเซิร์ฟเวอร์/โหลด resource จาก CDN เร็วและเสถียรขึ้น (ไม่ได้ลด ping ในเกมโดยตรง)\nServers: 1.1.1.1, 1.0.0.1 (Cloudflare) | 8.8.8.8, 8.8.4.4 (Google)\nกู้คืนจะคืนค่าเดิมราย adapter (DHCP หรือค่าที่ตั้งไว้) — ไม่แตะ DNS IPv6",
                Params = new JObj { ["Servers"] = L("1.1.1.1", "1.0.0.1") },
                Apply = p =>
                {
                    var srv = p.List("Servers").Where(s => Regex.IsMatch(s, @"^(25[0-5]|2[0-4]\d|1?\d?\d)(\.(25[0-5]|2[0-4]\d|1?\d?\d)){3}$")).ToArray();
                    if (srv.Length == 0) throw new FmoException("Servers ต้องเป็น IPv4");
                    var ads = Nic.PhysicalUp();
                    if (ads.Count == 0) throw new SkipException("ไม่พบการ์ดแลนที่เชื่อมต่ออยู่");
                    foreach (var a in ads) Nic.SetDnsWithBackup(a, srv);
                    Native.Try("ipconfig.exe", "/flushdns");
                }
            });

            c.Add(new Tweak
            {
                Id = "net.qos", Category = "Network", Risk = "Low", Reboot = true,
                Name = "QoS: ติดป้าย DSCP 46 ให้ packet ของ FiveM",
                Desc = "สร้าง QoS policy (แบบเดียวกับ Local Group Policy > Policy-based QoS) ให้ packet ของ FiveM มีป้าย DSCP 46 (Expedited Forwarding)\nrouter ที่รองรับ QoS/WMM ตาม DSCP จะส่ง packet เกมก่อน ลด ping spike เวลามีคนดู YouTube/โหลดไฟล์ — ถ้า router ไม่รองรับจะไม่มีผล (แต่ไม่เสียหาย)\nตั้ง Tcpip\\QoS\\'Do not use NLA'=1 ให้มีผลบนเครื่องที่ไม่อยู่ใน domain — มีผลหลังรีสตาร์ต",
                Params = new JObj { ["Dscp"] = 46L },
                Registry = p =>
                {
                    long dscp = p.Long("Dscp");
                    if (dscp < 0 || dscp > 63) throw new FmoException("Dscp ต้องเป็น 0-63");
                    var l = new List<RegEntry> { S("HKLM\\SYSTEM\\CurrentControlSet\\Services\\Tcpip\\QoS", "Do not use NLA", "1") };
                    foreach (var n in FiveM.Executables().Select(Path.GetFileName).Distinct(StringComparer.OrdinalIgnoreCase))
                    {
                        string k = "HKLM\\SOFTWARE\\Policies\\Microsoft\\Windows\\QoS\\5M_" + Path.GetFileNameWithoutExtension(n);
                        l.Add(S(k, "Version", "1.0")); l.Add(S(k, "Application Name", n)); l.Add(S(k, "Protocol", "*"));
                        l.Add(S(k, "Local Port", "*")); l.Add(S(k, "Local IP", "*")); l.Add(S(k, "Local IP Prefix Length", "*"));
                        l.Add(S(k, "Remote Port", "*")); l.Add(S(k, "Remote IP", "*")); l.Add(S(k, "Remote IP Prefix Length", "*"));
                        l.Add(S(k, "DSCP Value", dscp.ToString(Fmo.IC))); l.Add(S(k, "Throttle Rate", "-1"));
                    }
                    return l;
                }
            });

            // =================================================================== SYSTEM
            c.Add(new Tweak
            {
                Id = "sys.visual", Category = "System", Risk = "Low",
                Name = "ปิด Animation / Transparency / Visual Effects",
                Desc = "ตั้ง Visual Effects แบบเบา ปิด animation หน้าต่าง, taskbar, ความโปร่งใส ลดภาระ DWM (ยังคงตัวอักษรคมชัด ClearType)",
                Params = new JObj { ["DisableTransparency"] = true, ["MenuShowDelay"] = 0L },
                Registry = p =>
                {
                    var l = new List<RegEntry>
                    {
                        D("HKCU\\Software\\Microsoft\\Windows\\CurrentVersion\\Explorer\\VisualEffects", "VisualFXSetting", 3),
                        S("HKCU\\Control Panel\\Desktop\\WindowMetrics", "MinAnimate", "0"),
                        S("HKCU\\Control Panel\\Desktop", "MenuShowDelay", p.Long("MenuShowDelay").ToString(Fmo.IC)),
                        D("HKCU\\Software\\Microsoft\\Windows\\CurrentVersion\\Explorer\\Advanced", "TaskbarAnimations", 0),
                        D("HKCU\\Software\\Microsoft\\Windows\\CurrentVersion\\Explorer\\Advanced", "ListviewAlphaSelect", 0),
                        D("HKCU\\Software\\Microsoft\\Windows\\DWM", "EnableAeroPeek", 0),
                    };
                    if (p.Bool("DisableTransparency")) l.Add(D("HKCU\\Software\\Microsoft\\Windows\\CurrentVersion\\Themes\\Personalize", "EnableTransparency", 0));
                    return l;
                }
            });

            c.Add(new Tweak
            {
                Id = "sys.background", Category = "System", Risk = "Low",
                Name = "ปิดแอป UWP ทำงานเบื้องหลัง",
                Desc = "กันแอปจาก Microsoft Store (Mail, Weather, Xbox ฯลฯ) รันเบื้องหลังกิน RAM/CPU (ไม่กระทบ Discord, Steam, โปรแกรมทั่วไป)\n⚠ ผลข้างเคียง: แอป Store ที่ต้องรันเบื้องหลัง (Phone Link, นาฬิกาปลุก, Mail, WhatsApp/Spotify เวอร์ชัน Store) จะไม่แจ้งเตือน",
                Registry = p => new[] { D("HKCU\\Software\\Microsoft\\Windows\\CurrentVersion\\BackgroundAccessApplications", "GlobalUserDisabled", 1) }
            });

            c.Add(new Tweak
            {
                Id = "sys.notifications", Category = "System", Risk = "Low",
                Name = "ปิด Toast Notification / Tips",
                Desc = "ปิดการแจ้งเตือนเด้งมุมจอและคำแนะนำของ Windows (ป้องกันเกมสะดุด/หลุด focus)",
                Registry = p => new[]
                {
                    D("HKCU\\Software\\Microsoft\\Windows\\CurrentVersion\\PushNotifications", "ToastEnabled", 0),
                    D("HKCU\\Software\\Microsoft\\Windows\\CurrentVersion\\ContentDeliveryManager", "SubscribedContent-338389Enabled", 0),
                    D("HKCU\\Software\\Microsoft\\Windows\\CurrentVersion\\ContentDeliveryManager", "SoftLandingEnabled", 0),
                }
            });

            c.Add(new Tweak
            {
                Id = "sys.telemetry", Category = "System", Risk = "Low", Reboot = true,
                Name = "ลด Telemetry / โฆษณา / แอปติดตั้งเอง",
                Desc = "ตั้ง policy telemetry ต่ำสุดที่ edition รองรับ (Home/Pro จะเป็นระดับ Required), ปิด Advertising ID, ปิดการติดตั้งแอปแนะนำอัตโนมัติ — ใช้คู่กับ sys.services เพื่อปิด DiagTrack",
                Registry = p => new[]
                {
                    D("HKLM\\SOFTWARE\\Policies\\Microsoft\\Windows\\DataCollection", "AllowTelemetry", 0),
                    D("HKCU\\Software\\Microsoft\\Windows\\CurrentVersion\\AdvertisingInfo", "Enabled", 0),
                    D("HKLM\\SOFTWARE\\Policies\\Microsoft\\Windows\\CloudContent", "DisableWindowsConsumerFeatures", 1),
                    D("HKCU\\Software\\Microsoft\\Windows\\CurrentVersion\\ContentDeliveryManager", "SilentInstalledAppsEnabled", 0),
                    D("HKCU\\Software\\Microsoft\\Windows\\CurrentVersion\\ContentDeliveryManager", "SystemPaneSuggestionsEnabled", 0),
                }
            });

            c.Add(new Tweak
            {
                Id = "sys.win11bloat", Category = "System", Risk = "Low", Reboot = true, OS = "11",
                Name = "ปิด Widgets / Copilot / Recall (Win11)",
                Desc = "ปิด Widgets (News & Interests) ที่โหลด WebView เบื้องหลัง, ปิด Windows Copilot และ Recall snapshot (เครื่อง Copilot+ PC) ผ่าน policy",
                Registry = p => new[]
                {
                    D("HKLM\\SOFTWARE\\Policies\\Microsoft\\Dsh", "AllowNewsAndInterests", 0),
                    D("HKCU\\Software\\Policies\\Microsoft\\Windows\\WindowsCopilot", "TurnOffWindowsCopilot", 1),
                    D("HKLM\\SOFTWARE\\Policies\\Microsoft\\Windows\\WindowsCopilot", "TurnOffWindowsCopilot", 1),
                    D("HKLM\\SOFTWARE\\Policies\\Microsoft\\Windows\\WindowsAI", "DisableAIDataAnalysis", 1),
                }
            });

            c.Add(new Tweak
            {
                Id = "sys.services", Category = "System", Risk = "Medium", Reboot = true,
                Name = "ปิด Services ที่ไม่จำเป็นต่อการเล่นเกม",
                Desc = "Mode: disabled / demand (Manual)\nค่าเริ่มต้น: Telemetry (DiagTrack, dmwappushservice), Maps, Retail Demo, Fax, Error Reporting, Xbox Live auth/save/network, Geolocation, WMP sharing\n*ไม่ปิด XboxGipSvc (จอย Xbox), Spooler (เครื่องพิมพ์), Audio, Network — ใส่ไว้ในรายการก็จะถูกข้าม\nถ้าใช้แอป Xbox/Game Pass ให้ลบ Xbl* ออก",
                Params = new JObj { ["Mode"] = "disabled", ["Services"] = L("DiagTrack", "dmwappushservice", "MapsBroker", "RetailDemo", "Fax", "WerSvc", "XblAuthManager", "XblGameSave", "XboxNetApiSvc", "lfsvc", "WMPNetworkSvc") },
                Apply = p =>
                {
                    string mode = p.Str("Mode");
                    if (mode != "disabled" && mode != "demand") throw new FmoException($"Mode ต้องเป็น disabled หรือ demand (ได้ '{mode}')");
                    foreach (var s in p.List("Services"))
                    {
                        if (ProtectedServices.Contains(s, StringComparer.OrdinalIgnoreCase)) { Fmo.Log($"  ไม่ปิด {s} (จำเป็นต่อระบบ/อุปกรณ์)", LogLevel.WARN); continue; }
                        Ops.SetServiceMode(s, mode);
                    }
                },
                Test = p => p.List("Services").Where(s => !ProtectedServices.Contains(s, StringComparer.OrdinalIgnoreCase)).All(s => { var m = Ops.GetServiceMode(s); return m == null || m == p.Str("Mode"); })
            });

            c.Add(new Tweak
            {
                Id = "sys.memcompress", Category = "System", Risk = "Medium", Reboot = true,
                Name = "ปิด Memory Compression",
                Desc = "Windows บีบอัด RAM ด้วย CPU — เครื่อง RAM เยอะการปิดช่วยลด CPU overhead/stutter ระหว่างโหลด map\nข้ามอัตโนมัติถ้า RAM น้อยกว่า MinRamGB (ค่าเริ่ม 16)\n(ทำก่อนปิด SysMain เพราะ Memory Compression ต้องใช้ SysMain — การย้อนกลับจะเปิด SysMain ก่อน)",
                Params = new JObj { ["MinRamGB"] = 16L },
                Apply = p =>
                {
                    if (Fmo.Win.RamGB > 0 && Fmo.Win.RamGB < p.Long("MinRamGB")) throw new SkipException($"RAM {Fmo.Win.RamGB}GB < {p.Long("MinRamGB")}GB — ไม่แนะนำให้ปิด");
                    bool? on = MemoryCompression.Get();
                    if (on == null) throw new FmoException("อ่านสถานะ Memory Compression ไม่ได้");
                    if (on == false) { Fmo.Log("  Memory compression ปิดอยู่แล้ว"); return; }
                    if (Backup.FirstTouch("MMAGENT|mc")) Backup.Add(Backup.Action("MMAgentCompressionOn"));
                    if (Fmo.DryRun) { Fmo.Log("  [จำลอง] Disable-MMAgent -MemoryCompression", LogLevel.DRY); return; }
                    MemoryCompression.Set(false);
                    Fmo.Log("  Memory compression: off (มีผลหลังรีสตาร์ต)");
                },
                Test = p => MemoryCompression.Get() == false
            });

            c.Add(new Tweak
            {
                Id = "sys.sysmain", Category = "System", Risk = "Medium",
                Name = "ปิด SysMain (Superfetch)",
                Desc = "SysMain preload โปรแกรมเข้า RAM และทำ disk I/O เบื้องหลังซึ่งทำให้เกมกระตุกเป็นช่วง ๆ บางเครื่อง\nแนะนำเฉพาะเครื่อง SSD/NVMe (ถ้ายังใช้ HDD อย่าปิด) — ⚠ Memory Compression จะทำงานไม่ได้เมื่อ SysMain ปิด",
                Apply = p => Ops.SetServiceMode("SysMain", "disabled"),
                Test = p => Ops.GetServiceMode("SysMain") == "disabled"
            });

            c.Add(new Tweak
            {
                Id = "sys.search", Category = "System", Risk = "Medium",
                Name = "ตั้ง Windows Search (indexer) เป็น Manual",
                Desc = "หยุดการ index ไฟล์เบื้องหลัง (disk/CPU spike) — การค้นหาไฟล์ใน Start/Explorer จะช้าลง ค้นหาแอปยังใช้ได้\nMode: demand (Manual) / disabled",
                Params = new JObj { ["Mode"] = "demand" },
                Apply = p => { string m = p.Str("Mode"); if (m != "demand" && m != "disabled") throw new FmoException("Mode ต้องเป็น demand หรือ disabled"); Ops.SetServiceMode("WSearch", m); },
                Test = p => Ops.GetServiceMode("WSearch") == p.Str("Mode")
            });

            c.Add(new Tweak
            {
                Id = "sys.timer", Category = "System", Risk = "Medium", Reboot = true,
                Name = "Timer: ปิด Dynamic Tick / Global Timer Resolution",
                Desc = "- DisableDynamicTick: bcdedit disabledynamictick yes — kernel tick สม่ำเสมอ ลด jitter ของ frame time (ใช้ไฟเพิ่มเล็กน้อย)\n- RemovePlatformClock: ลบ useplatformclock ที่ tweak อื่นเคยตั้งไว้ (บังคับ HPET ทำให้ FPS ตก)\n- GlobalTimerResolution (Win11): GlobalTimerResolutionRequests=1 ให้ timer resolution ที่เกมขอมีผลทั้งระบบเหมือน Win10 เดิม",
                Params = new JObj { ["DisableDynamicTick"] = true, ["RemovePlatformClock"] = true, ["GlobalTimerResolution"] = true },
                Apply = p =>
                {
                    if (p.Bool("DisableDynamicTick")) Ops.BcdSet("disabledynamictick", "yes");
                    if (p.Bool("RemovePlatformClock")) Ops.BcdDelete("useplatformclock");
                    if (p.Bool("GlobalTimerResolution") && Fmo.Win.IsWin11) Ops.SetDword(KernelKey, "GlobalTimerResolutionRequests", 1);
                },
                Test = p =>
                {
                    bool ok = true;
                    if (p.Bool("DisableDynamicTick")) ok &= string.Equals(Ops.BcdGet("disabledynamictick"), "Yes", StringComparison.OrdinalIgnoreCase);
                    if (p.Bool("RemovePlatformClock")) ok &= Ops.BcdGet("useplatformclock") == null;
                    if (p.Bool("GlobalTimerResolution") && Fmo.Win.IsWin11) ok &= Reg.Equal(Reg.GetState(KernelKey, "GlobalTimerResolutionRequests"), RegistryValueKind.DWord, 1);
                    return ok;
                }
            });

            c.Add(new Tweak
            {
                Id = "sys.vbs", Category = "System", Risk = "High", Reboot = true,
                Name = "ปิด VBS / Memory Integrity (HVCI)",
                Desc = "Virtualization-Based Security (เปิดเป็นค่าเริ่มต้นใน Win11 เครื่องใหม่) ทำให้ FPS ตกได้ในเกม CPU-bound อย่าง FiveM\n" +
                       "⚠ ลดความปลอดภัยของระบบ (kernel exploit/driver อันตราย) — anti-cheat บางตัวอาจต้องการให้เปิด\n" +
                       "⚠ เครื่องที่ใช้ Windows Hello แบบ Enhanced Sign-in Security (หน้า/นิ้วแบบ secure) จะสแกนหน้า/นิ้วไม่ได้ ต้องใช้ PIN\n" +
                       "ไม่มีผลถ้า VBS ถูกบังคับด้วย Group Policy / UEFI lock / Credential Guard — สถานะอ่านจาก Win32_DeviceGuard (ค่าจริงหลังรีบูต)",
                Registry = p => new[]
                {
                    D("HKLM\\SYSTEM\\CurrentControlSet\\Control\\DeviceGuard", "EnableVirtualizationBasedSecurity", 0),
                    D("HKLM\\SYSTEM\\CurrentControlSet\\Control\\DeviceGuard\\Scenarios\\HypervisorEnforcedCodeIntegrity", "Enabled", 0),
                },
                Test = p =>
                {
                    var dg = Wmi.First("SELECT VirtualizationBasedSecurityStatus FROM Win32_DeviceGuard", "root\\Microsoft\\Windows\\DeviceGuard");
                    return dg != null && Convert.ToInt32(dg["VirtualizationBasedSecurityStatus"]) != 2;
                }
            });

            c.Add(new Tweak
            {
                Id = "sys.temp", Category = "System", Risk = "Low",
                Name = "ล้างไฟล์ Temp / Shader Cache",
                Desc = "ลบ %TEMP% และ C:\\Windows\\Temp (ไฟล์ที่ใช้อยู่จะถูกข้าม)\nClearShaderCache=true จะลบ DirectX/NVIDIA/AMD shader cache — ใช้หลังอัปเดต driver หรือเมื่อเกมกระตุกผิดปกติ (ครั้งแรกหลังลบจะกระตุกระหว่างสร้าง shader ใหม่)",
                Params = new JObj { ["ClearShaderCache"] = false },
                Apply = p =>
                {
                    double t = 0;
                    t += SafeDelete.ClearFolder(Path.GetTempPath());
                    t += SafeDelete.ClearFolder(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "Temp"));
                    if (p.Bool("ClearShaderCache"))
                    {
                        string la = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
                        foreach (var s in new[] { "D3DSCache", "NVIDIA\\DXCache", "NVIDIA\\GLCache", "AMD\\DxCache", "AMD\\DxcCache", "AMD\\VkCache" }) t += SafeDelete.ClearFolder(Path.Combine(la, s));
                        t += SafeDelete.ClearFolder(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "NVIDIA Corporation", "NV_Cache"));
                    }
                    Fmo.Log($"  คืนพื้นที่ประมาณ {Math.Round(t, 1)} MB", LogLevel.OK);
                }
            });

            c.Add(new Tweak
            {
                Id = "sys.tasks", Category = "System", Risk = "Low",
                Name = "ปิด Scheduled Tasks ที่ทำงานเบื้องหลัง (telemetry/diagnostic)",
                Desc = "ปิด task ที่สแกนเครื่อง/ส่งข้อมูลเป็นระยะ ทำให้ CPU/disk spike กลางเกม (เช่น Compatibility Appraiser กิน CPU หลายนาที)\nแก้รายการได้ใน Tasks (path เต็มใน Task Scheduler ใต้ \\Microsoft\\Windows\\)",
                Params = new JObj
                {
                    ["Tasks"] = L(
                        "\\Microsoft\\Windows\\Application Experience\\Microsoft Compatibility Appraiser",
                        "\\Microsoft\\Windows\\Application Experience\\ProgramDataUpdater",
                        "\\Microsoft\\Windows\\Application Experience\\StartupAppTask",
                        "\\Microsoft\\Windows\\Customer Experience Improvement Program\\Consolidator",
                        "\\Microsoft\\Windows\\Customer Experience Improvement Program\\UsbCeip",
                        "\\Microsoft\\Windows\\DiskDiagnostic\\Microsoft-Windows-DiskDiagnosticDataCollector",
                        "\\Microsoft\\Windows\\Feedback\\Siuf\\DmClient",
                        "\\Microsoft\\Windows\\Feedback\\Siuf\\DmClientOnScenarioDownload",
                        "\\Microsoft\\Windows\\Maps\\MapsUpdateTask")
                },
                Apply = p =>
                {
                    foreach (var t in p.List("Tasks"))
                    {
                        if (!t.StartsWith("\\Microsoft\\Windows\\", StringComparison.OrdinalIgnoreCase)) { Fmo.Log("  ข้าม (ต้องอยู่ใต้ \\Microsoft\\Windows\\): " + t, LogLevel.WARN); continue; }
                        Tasks.DisableWithBackup(t);
                    }
                },
                Test = p => p.List("Tasks").All(t => { int i = t.LastIndexOf('\\'); var e = Tasks.IsEnabled(t.Substring(0, i + 1), t.Substring(i + 1)); return e != true; })
            });

            c.Add(new Tweak
            {
                Id = "sys.edge", Category = "System", Risk = "Low",
                Name = "ปิด Microsoft Edge Startup Boost / Background",
                Desc = "Edge preload ตัวเองตอนเปิดเครื่องและทำงานต่อหลังปิดหน้าต่าง กิน RAM 200-500MB\nหมายเหตุ: Edge จะแสดง 'Managed by your organization' (เป็นผลของ policy ปกติ)",
                Registry = p => new[]
                {
                    D("HKLM\\SOFTWARE\\Policies\\Microsoft\\Edge", "StartupBoostEnabled", 0),
                    D("HKLM\\SOFTWARE\\Policies\\Microsoft\\Edge", "BackgroundModeEnabled", 0),
                }
            });

            c.Add(new Tweak
            {
                Id = "sys.storage", Category = "System", Risk = "Low", Reboot = true,
                Name = "NTFS: ปิด Last Access Time / 8.3 name",
                Desc = "NtfsDisableLastAccessUpdate = 0x80000001 (User managed, ปิด — ไม่ใช้ 0x80000003 แบบ System managed ที่ Windows รีเซ็ตกลับเองได้) ลด disk write ทุกครั้งที่อ่านไฟล์\nNtfsDisable8dot3NameCreation = 1 (ไม่สร้างชื่อไฟล์แบบ 8.3 กับไฟล์ใหม่)",
                Registry = p => new[]
                {
                    D("HKLM\\SYSTEM\\CurrentControlSet\\Control\\FileSystem", "NtfsDisableLastAccessUpdate", 0x80000001L),
                    D("HKLM\\SYSTEM\\CurrentControlSet\\Control\\FileSystem", "NtfsDisable8dot3NameCreation", 1),
                }
            });

            c.Add(new Tweak
            {
                Id = "sys.startup", Category = "System", Risk = "Low",
                Name = "ปิดโปรแกรมเปิดพร้อม Windows (ตามรายการ)",
                Desc = "ปิด startup apps ที่ชื่อตรงกับ DisablePatterns (ใช้ * ได้) ด้วยกลไกเดียวกับ Task Manager > Startup (StartupApproved — เปิดกลับได้ทุกเมื่อ)\nจัดการทีละตัวได้ที่หน้า เครื่องมือ > โปรแกรมเปิดพร้อม Windows\n*ไม่ใส่ Discord/Steam เพราะเซิร์ฟเวอร์ FiveM หลายที่ต้องใช้",
                Params = new JObj { ["DisablePatterns"] = L("OneDrive*", "*Teams*", "Spotify*", "EpicGamesLauncher*", "MicrosoftEdgeAutoLaunch*", "Skype*", "Cortana*", "Copilot*", "CCleaner*", "AdobeGCInvoker*") },
                Apply = p =>
                {
                    int n = 0;
                    foreach (var it in Startup.Items().Where(x => x.Enabled))
                        if (p.List("DisablePatterns").Any(pat => Startup.Like(it.Name, pat)) && Startup.Set(it, false)) n++;
                    Fmo.Log($"  ปิด startup {n} รายการ", LogLevel.OK);
                },
                Test = p => !Startup.Items().Any(it => it.Enabled && !Startup.IsProtected(it) && p.List("DisablePatterns").Any(pat => Startup.Like(it.Name, pat)))
            });

            c.Add(new Tweak
            {
                Id = "sys.updatepause", Category = "System", Risk = "Low",
                Name = "หยุด Windows Update ชั่วคราว + Active hours + ไม่รีสตาร์ตเอง",
                Desc = "- หยุดอัปเดต Days วัน (0-35 เหมือนปุ่ม Pause updates ใน Settings, 0 = ไม่หยุด)\n- Active hours: Windows ไม่รีสตาร์ตช่วงเวลานี้ (ห่างกันไม่เกิน 18 ชม.)\n- PreventAutoReboot: ไม่รีสตาร์ตเองขณะ log on อยู่\nย้อนกลับรายการนี้ = กลับมาอัปเดตตามปกติ (อย่าหยุดนานเพราะเป็น security update)",
                Params = new JObj { ["Days"] = 7L, ["ActiveHoursStart"] = 10L, ["ActiveHoursEnd"] = 2L, ["PreventAutoReboot"] = true },
                Registry = p =>
                {
                    const string k = "HKLM\\SOFTWARE\\Microsoft\\WindowsUpdate\\UX\\Settings";
                    long d = Math.Min(35, Math.Max(0, p.Long("Days")));
                    long s = p.Long("ActiveHoursStart"), e = p.Long("ActiveHoursEnd");
                    if (s < 0 || s > 23 || e < 0 || e > 23) throw new FmoException("Active hours ต้องเป็น 0-23");
                    if (((e - s + 24) % 24) > 18) throw new FmoException("Active hours ห่างกันได้ไม่เกิน 18 ชั่วโมง");
                    var l = new List<RegEntry>();
                    if (d > 0)
                    {
                        // ใช้วันที่แบบ UTC (เวลาเที่ยงคืน) ให้ค่าคงที่ทั้งวัน
                        // ถ้ายังหยุดอยู่จากครั้งก่อน -> ใช้วันเริ่มเดิม (start + Days) ไม่งั้นข้ามวันแล้วสถานะเป็น 'บางส่วน'
                        // และการกดใช้ซ้ำจะเลื่อนวันหยุดออกไปเองโดยผู้ใช้ไม่ได้ตั้งใจ
                        var now = DateTime.UtcNow.Date;
                        if (Reg.Get(k, "PauseUpdatesStartTime") is string prev &&
                            DateTime.TryParseExact(prev, "yyyy-MM-dd'T'HH:mm:ss'Z'", Fmo.IC, System.Globalization.DateTimeStyles.AdjustToUniversal | System.Globalization.DateTimeStyles.AssumeUniversal, out var ps) &&
                            ps.Date <= now && ps.Date.AddDays(d) > DateTime.UtcNow)
                            now = ps.Date;
                        var end = now.AddDays(d);
                        string a = now.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", Fmo.IC), b = end.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", Fmo.IC);
                        l.Add(S(k, "PauseUpdatesStartTime", a)); l.Add(S(k, "PauseUpdatesExpiryTime", b));
                        l.Add(S(k, "PauseFeatureUpdatesStartTime", a)); l.Add(S(k, "PauseFeatureUpdatesEndTime", b));
                        l.Add(S(k, "PauseQualityUpdatesStartTime", a)); l.Add(S(k, "PauseQualityUpdatesEndTime", b));
                    }
                    l.Add(D(k, "ActiveHoursStart", s)); l.Add(D(k, "ActiveHoursEnd", e)); l.Add(D(k, "SmartActiveHoursState", 0));
                    if (p.Bool("PreventAutoReboot")) l.Add(D("HKLM\\SOFTWARE\\Policies\\Microsoft\\Windows\\WindowsUpdate\\AU", "NoAutoRebootWithLoggedOnUsers", 1));
                    return l;
                }
            });

            c.Add(new Tweak
            {
                Id = "sys.pagefile", Category = "System", Risk = "Low", Reboot = true,
                Name = "Pagefile: ให้ Windows จัดการเอง (กัน FiveM crash เมื่อ RAM เต็ม)",
                Desc = "FiveM + เซิร์ฟเวอร์ที่มี MLO/รถ addon เยอะ ใช้ RAM + commit สูงมาก — ถ้า pagefile ถูกปิดหรือเล็กเกินไป เกมจะ crash แบบ ERR_MEM_* / out of memory\n" +
                       "การปิด pagefile ไม่ได้ทำให้เร็วขึ้น (ความเชื่อผิด)\n" +
                       "Mode: auto = System managed ทุกไดรฟ์ (แนะนำ) | fixed = กำหนดเองบนไดรฟ์ Drive ขนาด MinMB-MaxMB (ควรเป็น SSD)",
                Params = new JObj { ["Mode"] = "auto", ["Drive"] = "C:", ["MinMB"] = 16384L, ["MaxMB"] = 32768L },
                Registry = p =>
                {
                    const string k = "HKLM\\SYSTEM\\CurrentControlSet\\Control\\Session Manager\\Memory Management";
                    string mode = p.Str("Mode").ToLowerInvariant();
                    if (mode == "auto") return new[] { new RegEntry(k, "PagingFiles", RegistryValueKind.MultiString, new[] { "?:\\pagefile.sys" }) };
                    if (mode != "fixed") throw new FmoException("Mode ต้องเป็น auto หรือ fixed");
                    string drv = p.Str("Drive").Trim().TrimEnd('\\').ToUpperInvariant();
                    if (!Regex.IsMatch(drv, "^[A-Z]:$")) throw new FmoException("Drive ต้องเป็นรูปแบบ C:");
                    long mn = p.Long("MinMB"), mx = p.Long("MaxMB");
                    if (mn < 4096 || mx < mn || mx > 262144) throw new FmoException("MinMB ต้อง ≥ 4096 และ MaxMB ≥ MinMB");
                    return new[] { new RegEntry(k, "PagingFiles", RegistryValueKind.MultiString, new[] { $"{drv}\\pagefile.sys {mn} {mx}" }) };
                }
            });

            c.Add(new Tweak
            {
                Id = "sys.refresh", Category = "System", Risk = "Low",
                Name = "ตั้งจอเป็น refresh rate สูงสุดที่รองรับ",
                Desc = "จอ 144/165/240Hz มักถูกตั้งไว้ 60Hz หลังเปลี่ยนสาย/ลง driver ใหม่ — เกมจะแสดงได้ไม่เกิน 60 FPS บนจอและรู้สึกหน่วง\n" +
                       "ตั้งทุกจอเป็นค่าสูงสุดที่จอรายงานว่ารองรับ (ความละเอียดเดิม, ไม่ใช้โหมด interlaced) และทดสอบกับ driver ก่อนเปลี่ยน\n" +
                       "ถ้าสาย HDMI รุ่นเก่ารองรับไม่ถึง จอจะไม่แสดงโหมดนั้นให้เลือก — ใช้สาย DisplayPort / HDMI 2.0+ ถ้ายังได้แค่ 60Hz",
                Apply = p => Display.ApplyMax(),
                Test = p => Display.AllAtMax()
            });

            c.Add(new Tweak
            {
                Id = "sys.trim", Category = "System", Risk = "Low",
                Name = "เปิด TRIM ของ SSD",
                Desc = "TRIM ให้ SSD เคลียร์ block ที่ลบแล้ว — ถ้าถูกปิด (โปรแกรม 'tweak' บางตัว / โคลนดิสก์) SSD จะเขียนช้าลงเรื่อย ๆ และโหลด cache FiveM ช้า\nWindows เปิดไว้เป็นค่าเริ่มต้น (DisableDeleteNotification = 0)",
                Registry = p => new[] { D("HKLM\\SYSTEM\\CurrentControlSet\\Control\\FileSystem", "DisableDeleteNotification", 0) }
            });

            c.Add(new Tweak
            {
                Id = "sys.defenderscan", Category = "System", Risk = "Low",
                Name = "Defender: สแกนตามเวลาใช้ CPU น้อยลง + สแกนเฉพาะตอนเครื่องว่าง",
                Desc = "การสแกนตามเวลาของ Windows Defender ใช้ CPU ได้ถึง 50% — ถ้าเริ่มสแกนระหว่างเล่นจะกระตุกเป็นช่วง\n" +
                       "AvgCPULoadFactor: % CPU สูงสุดระหว่างสแกน (5-100, ค่าเริ่ม Windows 50) | ScanOnlyIfIdle: สแกนเฉพาะตอนไม่มีคนใช้เครื่อง\n" +
                       "ไม่ปิดการป้องกันแบบ real-time (ใช้ policy registry — ถ้าเครื่องใช้ antivirus ตัวอื่นแทน Defender จะข้าม)",
                Params = new JObj { ["AvgCPULoadFactor"] = 20L, ["ScanOnlyIfIdle"] = true },
                Registry = p =>
                {
                    if (Ops.GetServiceMode("WinDefend") == null) throw new SkipException("ไม่พบ Windows Defender ในเครื่องนี้");
                    long f = p.Long("AvgCPULoadFactor");
                    if (f < 5 || f > 100) throw new FmoException("AvgCPULoadFactor ต้องเป็น 5-100");
                    const string k = "HKLM\\SOFTWARE\\Policies\\Microsoft\\Windows Defender\\Scan";
                    return new[] { D(k, "AvgCPULoadFactor", f), D(k, "ScanOnlyIfIdle", p.Bool("ScanOnlyIfIdle") ? 1 : 0) };
                }
            });

            c.Add(new Tweak
            {
                Id = "fivem.fth", Category = "FiveM", Risk = "Low",
                Name = "ยกเว้น FiveM จาก Fault Tolerant Heap (โหมดกันพังที่ทำให้ช้า)",
                Desc = "เมื่อโปรแกรม crash บ่อย Windows จะเปิด Fault Tolerant Heap ให้โปรแกรมนั้นอัตโนมัติ — กันพังได้บางกรณีแต่ทำให้การจองหน่วยความจำช้าลงถาวร แม้ต้นเหตุ crash จะหายไปแล้ว\n" +
                       "เพิ่ม FiveM ทุก build ใน ExclusionList และลบสถานะ FTH ที่ค้างของ FiveM (เฉพาะ FiveM — โปรแกรมอื่นยังได้รับการป้องกันตามเดิม)\n" +
                       "แนะนำถ้า FiveM เคย crash บ่อย (ดู 'ตรวจ crash ของ FiveM')",
                Apply = p => Fth.Apply(),
                Test = p => Fth.Test()
            });

            // =================================================================== GPU (deep)
            c.Add(new Tweak
            {
                Id = "gpu.msi", Category = "Gpu", Risk = "Medium", Reboot = true,
                Name = "เปิด MSI Mode (Message Signaled Interrupts) ให้ GPU",
                Desc = "ให้การ์ดจอส่ง interrupt แบบ MSI แทน line-based ลด DPC latency และ micro-stutter (driver NVIDIA/AMD รุ่นใหม่ส่วนใหญ่เปิดอยู่แล้ว — ดูสถานะได้)\nEnum\\<PCI>\\Device Parameters\\Interrupt Management\\MessageSignaledInterruptProperties\\MSISupported=1\nIncludeNetwork=true เปิดให้การ์ดแลน PCIe ด้วย | DevicePriority: 0=ไม่แตะ 1=low 2=normal 3=high\n⚠ ถ้าจอดำหลังรีบูต ให้เข้า Safe Mode แล้ว Restore",
                Params = new JObj { ["IncludeNetwork"] = false, ["DevicePriority"] = 0L },
                Registry = p =>
                {
                    var classes = new List<string> { "Display" }; if (p.Bool("IncludeNetwork")) classes.Add("Net");
                    var l = new List<RegEntry>();
                    foreach (var cls in classes)
                        foreach (var id in PciDevices(cls))
                        {
                            string bas = "HKLM\\SYSTEM\\CurrentControlSet\\Enum\\" + id + "\\Device Parameters\\Interrupt Management";
                            l.Add(D(bas + "\\MessageSignaledInterruptProperties", "MSISupported", 1));
                            long pr = p.Long("DevicePriority");
                            if (pr > 0 && pr <= 3) l.Add(D(bas + "\\Affinity Policy", "DevicePriority", pr));
                        }
                    return l;
                }
            });

            c.Add(new Tweak
            {
                Id = "gpu.irqaffinity", Category = "Gpu", Risk = "High", Reboot = true,
                Name = "Interrupt Affinity: ย้าย interrupt ของ GPU / การ์ดแลนไป core อื่น",
                Desc = "ให้ interrupt (DPC/ISR) ของการ์ดจอ/การ์ดแลนทำงานบน logical CPU ที่กำหนด แทน CPU 0 ที่ Windows ใช้หนัก — ลด DPC latency spike บางเครื่อง\nAffinity Policy: DevicePolicy=4 (IrqPolicySpecifiedProcessors) + AssignmentSetOverride (binary 8 byte)\nGpuCpu / NicCpu = เลข logical processor (เริ่ม 0) ควรเลือก core จริงที่ไม่ใช่ 0 เช่น 2, 4 — Intel hybrid ให้เลือก P-core\n⚠ ระดับ advanced: ตั้งผิดอาจทำให้ latency แย่ลง — วัดด้วย LatencyMon ก่อน/หลัง",
                Params = new JObj { ["GpuCpu"] = 2L, ["IncludeNetwork"] = false, ["NicCpu"] = 4L },
                Registry = p =>
                {
                    int max = Environment.ProcessorCount;
                    var jobs = new List<KeyValuePair<string, long>> { new KeyValuePair<string, long>("Display", p.Long("GpuCpu")) };
                    if (p.Bool("IncludeNetwork")) jobs.Add(new KeyValuePair<string, long>("Net", p.Long("NicCpu")));
                    var l = new List<RegEntry>();
                    foreach (var j in jobs)
                    {
                        if (j.Value < 0 || j.Value >= max || j.Value > 63) throw new FmoException($"CPU {j.Value} ไม่มีในเครื่อง (มี 0-{max - 1})");
                        byte[] bytes = BitConverter.GetBytes(1UL << (int)j.Value);
                        foreach (var id in PciDevices(j.Key))
                        {
                            string k = "HKLM\\SYSTEM\\CurrentControlSet\\Enum\\" + id + "\\Device Parameters\\Interrupt Management\\Affinity Policy";
                            l.Add(D(k, "DevicePolicy", 4));
                            l.Add(B(k, "AssignmentSetOverride", bytes));
                        }
                    }
                    return l;
                }
            });

            c.Add(new Tweak
            {
                Id = "gpu.tdr", Category = "Gpu", Risk = "Low", Reboot = true,
                Name = "เพิ่ม TDR Delay (ลด driver crash / จอดำแวบ)",
                Desc = "Windows รีเซ็ต GPU driver ถ้า GPU ไม่ตอบสนองเกิน 2 วินาที (ค่าเริ่ม) — ตอนโหลด MLO/texture หนัก ๆ อาจทำให้ crash 'DXGI_ERROR_DEVICE_REMOVED'\nTdrDelay 8 / TdrDdiDelay 10 (วินาที)",
                Params = new JObj { ["TdrDelay"] = 8L, ["TdrDdiDelay"] = 10L },
                Registry = p =>
                {
                    if (p.Long("TdrDelay") < 2 || p.Long("TdrDelay") > 60 || p.Long("TdrDdiDelay") < 5 || p.Long("TdrDdiDelay") > 60) throw new FmoException("TdrDelay 2-60 / TdrDdiDelay 5-60");
                    return new[] { D(GfxDrivers, "TdrDelay", p.Long("TdrDelay")), D(GfxDrivers, "TdrDdiDelay", p.Long("TdrDdiDelay")) };
                }
            });

            c.Add(new Tweak
            {
                Id = "gpu.nodriverupdate", Category = "Gpu", Risk = "Medium",
                Name = "ปิดการติดตั้ง driver ผ่าน Windows Update (ทุกอุปกรณ์)",
                Desc = "Windows Update ชอบติดตั้ง driver การ์ดจอเวอร์ชันเก่า/OEM ทับตัวที่ลงจาก NVIDIA/AMD ทำให้ FPS ตก\n⚠ ExcludeWUDriversInQualityUpdate ปิด driver ผ่าน Windows Update ของ **ทุกอุปกรณ์** (chipset, Wi-Fi, Bluetooth, firmware) ไม่ใช่แค่ GPU — อุปกรณ์ใหม่จะไม่หา driver อัตโนมัติ ต้องลงเองจากเว็บผู้ผลิต",
                Registry = p => new[]
                {
                    D("HKLM\\SOFTWARE\\Policies\\Microsoft\\Windows\\WindowsUpdate", "ExcludeWUDriversInQualityUpdate", 1),
                    D("HKLM\\SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\DriverSearching", "SearchOrderConfig", 0),
                }
            });

            c.Add(new Tweak
            {
                Id = "gpu.nvidia", Category = "Gpu", Risk = "Medium",
                Name = "NVIDIA: สร้างโพรไฟล์ FiveM (ผ่าน NVIDIA Profile Inspector)",
                Desc = "สร้างไฟล์ .nip แล้ว import ด้วย NVIDIA Profile Inspector (ต้องดาวน์โหลดก่อนที่หน้า เครื่องมือ > NVIDIA Profile Inspector)\n" +
                       "- PreferMaxPerformance: PREFERRED_PSTATE (0x1057EB71) = 1 Prefer maximum performance\n" +
                       "- LowLatency: PRERENDERLIMIT (0x007BA09E) = 1\n" +
                       "- MaxFps: Max Frame Rate (FRL_FPS 0x10835002) จำกัด FPS ให้เฟรมนิ่ง — '' = ไม่แตะ, 0 = ไม่จำกัด, ตัวเลข = FPS (หน้า เครื่องมือ > จำกัด FPS ให้นิ่ง แนะนำค่าให้)\n" +
                       "- TextureFilterQuality: QUALITY_ENHANCEMENTS (0x00CE2691) 20=High performance 10=Performance 0=Quality -10=High quality ('' = ไม่แตะ)\n" +
                       "ผูกกับ FiveM.exe และ GTAProcess ทุก build — ย้อนกลับ: ลบโพรไฟล์ใน NPI (โปรแกรมย้อนให้ไม่ได้)",
                Params = new JObj { ["PreferMaxPerformance"] = true, ["LowLatency"] = true, ["TextureFilterQuality"] = 10L, ["MaxFps"] = "", ["ProfileName"] = "FiveM (5M Optimizer)" },
                Apply = p =>
                {
                    if (!Fmo.Win.Gpu.ToUpperInvariant().Contains("NVIDIA")) throw new SkipException("ไม่พบการ์ด NVIDIA");
                    string npi = Tools.NpiPath;
                    if (!File.Exists(npi)) throw new SkipException("ยังไม่มี NVIDIA Profile Inspector — ดาวน์โหลดก่อนที่หน้า เครื่องมือ > NVIDIA Profile Inspector");
                    using (Tools.OpenVerifiedNpi()) { }   // ตรวจ hash ก่อน (แม้ตอนจำลอง) — ไม่ตรง = Failed
                    var exes = FiveM.Executables().Select(Path.GetFileName).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
                    if (exes.Count == 0) throw new SkipException("ไม่พบ FiveM");
                    var set = new List<KeyValuePair<uint, long>>();
                    if (p.Bool("PreferMaxPerformance")) set.Add(new KeyValuePair<uint, long>(Nvidia.PREFERRED_PSTATE, 1));
                    if (p.Bool("LowLatency")) set.Add(new KeyValuePair<uint, long>(Nvidia.PRERENDERLIMIT, 1));
                    if (p.Has("TextureFilterQuality")) set.Add(new KeyValuePair<uint, long>(Nvidia.QUALITY_ENHANCEMENTS, p.Long("TextureFilterQuality")));
                    if (p.Has("MaxFps"))
                    {
                        long fps = p.Long("MaxFps");
                        if (fps < 0 || fps > Nvidia.FrlMax) throw new FmoException($"MaxFps ต้องอยู่ระหว่าง 0 (ไม่จำกัด) ถึง {Nvidia.FrlMax}");
                        set.Add(new KeyValuePair<uint, long>(Nvidia.FRL_FPS, fps));
                    }
                    if (set.Count == 0) throw new SkipException("ไม่ได้เลือกค่าใดให้ตั้ง");
                    if (Fmo.DryRun) { Fmo.Log($"  [จำลอง] import โพรไฟล์ NVIDIA ({set.Count} ค่า) ให้ {string.Join(", ", exes)}", LogLevel.DRY); return; }
                    string nip = Path.Combine(Fmo.Root, "tools", "fivem_5m.nip");
                    Directory.CreateDirectory(Path.GetDirectoryName(nip));
                    Nvidia.WriteNip(p.Str("ProfileName"), exes, set, nip);
                    Fmo.Log("  สร้าง " + nip);
                    RunResult r;
                    using (Tools.OpenVerifiedNpi())   // ล็อก + ตรวจ hash อีกครั้ง แล้วถือไว้จนรันเสร็จ
                        r = Native.ExecRaw(npi, "-silentImport " + Native.JoinArgs(nip), 30000);
                    // NPI เป็นโปรแกรม GUI: import ไม่ผ่าน (เช่น exe ถูกผูกกับโพรไฟล์อื่นอยู่แล้ว) มักขึ้นกล่องข้อความแล้วค้าง แทนที่จะคืน exit code
                    if (r.Output == "timeout") throw new FmoException("NVIDIA Profile Inspector ไม่ตอบภายใน 30 วินาที (อาจขึ้นหน้าต่างแจ้ง error) — เปิด NPI แล้ว import ไฟล์ " + nip + " เองเพื่อดูสาเหตุ");
                    if (!r.Ok) throw new FmoException("NVIDIA Profile Inspector import ล้มเหลว (exit " + r.ExitCode + ")");
                    if (Regex.IsMatch(r.Output ?? "", @"error|exception|failed", RegexOptions.IgnoreCase)) throw new FmoException("NVIDIA Profile Inspector แจ้ง error: " + r.Output.Trim());
                    Fmo.Log($"  import เสร็จ (ยืนยันผลไม่ได้ 100% — NPI ไม่รายงานผล) เปิด NPI ตรวจโพรไฟล์ '{p.Str("ProfileName")}' ได้", LogLevel.OK);
                    if (p.Has("MaxFps")) Fmo.Log(p.Long("MaxFps") == 0 ? "  Max Frame Rate: ไม่จำกัด" : $"  Max Frame Rate: {p.Long("MaxFps")} FPS (มีผลเมื่อเปิด FiveM ครั้งถัดไป)", LogLevel.OK);
                }
            });

            c.Add(new Tweak
            {
                Id = "gpu.amd", Category = "Gpu", Risk = "Medium", Reboot = true,
                Name = "AMD Radeon: ปรับ driver ระดับ registry (ULPS / Flip Queue / FRTC)",
                Desc = "ใช้กับการ์ด AMD Radeon ทุกตัวในเครื่อง (ข้ามอัตโนมัติถ้าไม่มี) — แก้ใน driver key ของการ์ดจอ (Class\\{4d36e968...}\\00XX)\n" +
                       "- DisableUlps: EnableUlps=0 ปิด Ultra Low Power State (ข้ามบนโน้ตบุ๊ก)\n" +
                       "- DisableFrtc: KMD_FRTEnabled=0 ปิด Frame Rate Target Control เดิม\n" +
                       "- FlipQueueSize: UMD\\FlipQueueSize เก็บเป็น REG_BINARY UTF-16 ของตัวเลข (\"1\" = 31 00) — '' = ไม่แตะ (ค่าเริ่ม)\n" +
                       "- TextureFilterQuality: UMD\\TFQ ไม่มีเอกสารยืนยันความหมาย — '' = ไม่แตะ (ค่าเริ่ม) ตั้งใน Adrenalin จะชัวร์กว่า\n" +
                       "⚠ ค่าเหล่านี้เป็นค่าจาก community (RadeonMod) ไม่ใช่ค่าที่ AMD รับรอง — ติดตั้ง driver ใหม่ ค่าจะถูกรีเซ็ต",
                Params = new JObj { ["DisableUlps"] = true, ["SkipUlpsOnLaptop"] = true, ["FlipQueueSize"] = "", ["TextureFilterQuality"] = "", ["DisableFrtc"] = true },
                Registry = p =>
                {
                    var l = new List<RegEntry>();
                    int found = 0;
                    foreach (var sub in Reg.SubKeys(DisplayClass))
                    {
                        if (!Regex.IsMatch(sub, @"^\d{4}$")) continue;
                        string k = DisplayClass + "\\" + sub;
                        string desc = Reg.Get(k, "DriverDesc") as string ?? "";
                        if (desc.IndexOf("Radeon", StringComparison.OrdinalIgnoreCase) < 0) continue;
                        found++;
                        Fmo.Log($"  พบ: {desc} [{sub}]");
                        if (p.Bool("DisableUlps") && !(p.Bool("SkipUlpsOnLaptop") && Fmo.Win.IsLaptop)) l.Add(D(k, "EnableUlps", 0));
                        if (p.Bool("DisableFrtc")) l.Add(D(k, "KMD_FRTEnabled", 0));
                        foreach (var kv in new[] { new[] { "FlipQueueSize", "FlipQueueSize" }, new[] { "TextureFilterQuality", "TFQ" } })
                        {
                            string v = p.Str(kv[0]).Trim();
                            if (v == "") continue;
                            if (!Regex.IsMatch(v, @"^\d{1,2}$")) throw new FmoException(kv[0] + " ต้องเป็นตัวเลข");
                            l.Add(B(k + "\\UMD", kv[1], Encoding.Unicode.GetBytes(v)));
                        }
                    }
                    if (found == 0) Fmo.Log("  ไม่พบการ์ด AMD Radeon (ข้าม)");
                    return l;
                }
            });

            // =================================================================== CPU
            c.Add(new Tweak
            {
                Id = "cpu.mitigations", Category = "Cpu", Risk = "High", Reboot = true,
                Name = "ปิด Spectre / Meltdown mitigations",
                Desc = "FeatureSettingsOverride=3 / FeatureSettingsOverrideMask=3 — ปิดการป้องกันช่องโหว่ CPU (Spectre v2 / Meltdown) เห็นผลกับ Intel gen 4-9 และ Ryzen 1000-2000 CPU รุ่นใหม่แทบไม่ต่าง\n⚠ ความเสี่ยงสูง: เว็บ/โปรแกรมอันตรายอาจอ่านหน่วยความจำข้าม process ได้ — ไม่แนะนำสำหรับเครื่องที่ใช้ทำธุรกรรมการเงิน",
                Registry = p => new[]
                {
                    D("HKLM\\SYSTEM\\CurrentControlSet\\Control\\Session Manager\\Memory Management", "FeatureSettingsOverride", 3),
                    D("HKLM\\SYSTEM\\CurrentControlSet\\Control\\Session Manager\\Memory Management", "FeatureSettingsOverrideMask", 3),
                }
            });

            // =================================================================== BOOSTER
            c.Add(new Tweak
            {
                Id = "booster.memory", Category = "Booster", Risk = "Low",
                Name = "ล้าง Standby Memory (แก้ FPS ตก/กระตุกหลังเล่นนาน)",
                Desc = "Windows เก็บไฟล์ที่เคยอ่านไว้ใน Standby list จน RAM 'ว่าง' เหลือน้อย ทำให้ FiveM stutter เวลาต้อง stream asset ใหม่ (ปัญหาเดียวกับที่ ISLC แก้)\nFlushModified=true: เขียน modified page ลงดิสก์ก่อนแล้วค่อย purge\nEmptyWorkingSets=true: บีบ RAM ของทุกโปรแกรม (ไม่แนะนำขณะเกมเปิด)\nกดได้บ่อยตามต้องการ (ไม่มีผลถาวร)",
                Params = new JObj { ["FlushModified"] = true, ["EmptyWorkingSets"] = false },
                Apply = p =>
                {
                    var cmds = new List<int>();
                    if (p.Bool("EmptyWorkingSets")) cmds.Add(2);
                    if (p.Bool("FlushModified")) cmds.Add(3);
                    cmds.Add(4);
                    Booster.PurgeMemory(cmds.ToArray());
                }
            });

            c.Add(new Tweak
            {
                Id = "booster.killbg", Category = "Booster", Risk = "Low",
                Name = "ปิดโปรแกรมเบื้องหลังก่อนเล่น",
                Desc = "ปิด process ตามรายการ Processes (ชื่อไม่ต้องมี .exe) คืน CPU/RAM ให้ FiveM\nค่าเริ่ม: OneDrive, Teams, Phone Link, Widgets, Copilot — เพิ่มได้ เช่น chrome, msedge, EpicGamesLauncher\n*ไม่ปิด process ระบบ / Discord / Steam / FiveM แม้จะใส่ไว้ / งานที่ยังไม่ save ในโปรแกรมที่ปิดจะหาย",
                Params = new JObj { ["Processes"] = L("OneDrive", "Teams", "ms-teams", "PhoneExperienceHost", "YourPhone", "Widgets", "WidgetService", "Copilot", "GameBar", "GameBarFTServer") },
                Apply = p => Booster.KillBackground(p.List("Processes"))
            });

            c.Add(new Tweak
            {
                Id = "booster.live", Category = "Booster", Risk = "Low",
                Name = "ตั้ง Priority / CPU Affinity ให้ FiveM ที่กำลังเล่นอยู่",
                Desc = "ใช้กับเกมที่เปิดอยู่ตอนกด Boost (ไม่ถาวร — ใช้ auto.watch ถ้าต้องการทุกครั้ง)\nPriority: High / AboveNormal / Normal / None\nAffinity:\n- auto = Ryzen X3D แบบ 2 CCD (7900X3D/7950X3D/9900X3D/9950X3D) ผูกเกมกับ CCD0 ที่มี 3D V-Cache (ครึ่งแรกของ logical CPU)\n- pcores = Intel รุ่น 12 ขึ้นไป (P-core + E-core) ให้เกมใช้เฉพาะ P-core — auto เลือกให้เองบน Windows 10 (ไม่มี Thread Director) · ยืนยันผลด้วย A/B test\n- ccd0 / ccd1 = ครึ่งแรก / ครึ่งหลัง\n- nosmt = 1 thread ต่อ core (เฉพาะ CPU ที่ logical = 2×cores)\n- 0xFFFF = mask เอง  |  off = ไม่แตะ",
                Params = new JObj { ["Priority"] = "High", ["Affinity"] = "auto" },
                Apply = p =>
                {
                    var procs = FiveM.GameProcesses();
                    if (procs.Count == 0) throw new SkipException("FiveM ยังไม่ได้เปิด — เปิดเกมแล้วกด Boost อีกครั้ง หรือใช้ auto.watch");
                    foreach (var pr in procs) using (pr) Booster.SetLive(pr, p.Str("Priority"), p.Str("Affinity"));
                }
            });

            // =================================================================== AUTO
            c.Add(new Tweak
            {
                Id = "auto.watch", Category = "Auto", Risk = "Low",
                Name = "Auto mode: boost อัตโนมัติทุกครั้งที่เปิด FiveM",
                Desc = "ติดตั้ง scheduled task (สิทธิ์ admin) ที่รันเบื้องหลังตอน log on (ใช้ CPU แทบเป็น 0) เมื่อ FiveM เปิด:\n" +
                       "- Timer resolution 0.5 ms ระหว่างเล่น (Win11 / Win10 ก่อน 2004 — Win10 2004+ แยก timer ราย process จึงข้าม)\n" +
                       "- ล้าง Standby memory เมื่อ standby ≥ StandbyThresholdMB และ RAM ว่าง < FreeThresholdMB (แบบ ISLC)\n" +
                       "- ตั้ง Priority / Affinity ให้ process เกม (ดู booster.live)\n" +
                       "- KillBackground=true จะปิดโปรแกรมใน KillProcesses ด้วย\n" +
                       "- DriftCheck=true: ตรวจทุก 6 ชั่วโมงว่า Windows Update เปลี่ยน tweak กลับไหม แล้วแจ้งเตือนที่มุมจอ\n" +
                       "- PlayStats=true: เก็บสรุปการเล่นแต่ละครั้ง (VRAM / ความร้อน / NUI ของเซิร์ฟเวอร์ / DPC) แล้วเตือนเมื่อปัญหาเกิดซ้ำ\n" +
                       "⚠ ต้องติดตั้งโปรแกรม (Program Files) ก่อน — task สิทธิ์ admin รันได้เฉพาะจากโฟลเดอร์ที่ผู้ใช้ธรรมดาแก้ไม่ได้\nย้อนกลับรายการนี้ = ลบ task",
                Params = new JObj
                {
                    ["TimerResolutionMs"] = 0.5, ["PurgeStandby"] = true, ["StandbyThresholdMB"] = 1024L, ["FreeThresholdMB"] = 2048L, ["CheckIntervalSec"] = 10L, ["PurgeOnStart"] = true,
                    ["Priority"] = "High", ["Affinity"] = "auto", ["KillBackground"] = false,
                    ["KillProcesses"] = L("OneDrive", "Teams", "ms-teams", "PhoneExperienceHost", "Widgets", "WidgetService", "Copilot"), ["PollSec"] = 3L, ["DriftCheck"] = true, ["PlayStats"] = true
                },
                Apply = p =>
                {
                    if (Fmo.Win.IsWin11 && p.Dbl("TimerResolutionMs") > 0) Ops.SetDword(KernelKey, "GlobalTimerResolutionRequests", 1);
                    AutoMode.InstallWatchTask(p);
                },
                Test = p => Tasks.Exists(Fmo.TaskFolder, TaskAutoBoost)
            });

            c.Add(new Tweak
            {
                Id = "fivem.autoclean", Category = "Auto", Risk = "Low",
                Name = "ล้าง Cache FiveM อัตโนมัติทุกสัปดาห์",
                Desc = "สร้าง scheduled task รัน 'ล้าง Cache FiveM' ตามวัน/เวลาที่กำหนด (ถ้าเครื่องปิดอยู่จะรันเมื่อเปิดครั้งถัดไป, ถ้า FiveM เปิดอยู่จะข้าม)\nDayOfWeek: Monday..Sunday  |  Time: HH:mm — ใช้ค่าเริ่มต้นของ fivem.cache\n⚠ ต้องติดตั้งโปรแกรม (Program Files) ก่อน",
                Params = new JObj { ["DayOfWeek"] = "Sunday", ["Time"] = "04:00" },
                Apply = p => AutoMode.InstallCleanTask(p),
                Test = p => Tasks.Exists(Fmo.TaskFolder, TaskCacheClean)
            });

            return c;
        }

        /// <summary>service ที่ห้ามปิด (จอย Xbox, เครื่องพิมพ์, เสียง, เครือข่าย)</summary>
        /// <summary>
        /// path ที่ยอมให้ยกเว้น Defender ได้: ห้ามราก drive, โฟลเดอร์ Windows/Program Files/ProgramData, โฟลเดอร์ผู้ใช้ทั้งก้อน,
        /// Downloads/Desktop/Documents/Temp/AppData (ที่ malware ชอบวางไฟล์) — แต่โฟลเดอร์ย่อยเฉพาะเกมใน AppData ใช้ได้
        /// </summary>
        public static bool SafeExclusion(string path)
        {
            string full;
            try { full = Path.GetFullPath(path).TrimEnd('\\'); } catch { return false; }
            string Sf(Environment.SpecialFolder f) { try { return Environment.GetFolderPath(f).TrimEnd('\\'); } catch { return ""; } }
            string profile = Sf(Environment.SpecialFolder.UserProfile);
            bool bad = full.Length <= 3 || full.StartsWith("\\\\");   // C:  / C:\ / UNC
            var exact = new[]
            {
                Sf(Environment.SpecialFolder.Windows), Sf(Environment.SpecialFolder.ProgramFiles), Sf(Environment.SpecialFolder.ProgramFilesX86),
                Sf(Environment.SpecialFolder.CommonApplicationData), profile, Path.GetDirectoryName(profile) ?? "",
                Sf(Environment.SpecialFolder.ApplicationData), Sf(Environment.SpecialFolder.LocalApplicationData),
                Path.Combine(Sf(Environment.SpecialFolder.LocalApplicationData), "Programs"),
            };
            var tree = new[]   // ห้ามทั้งโฟลเดอร์และทุกอย่างข้างใน
            {
                Sf(Environment.SpecialFolder.Windows), Path.Combine(profile, "Downloads"), Sf(Environment.SpecialFolder.DesktopDirectory),
                Sf(Environment.SpecialFolder.MyDocuments), Path.GetTempPath().TrimEnd('\\'), Path.Combine(Sf(Environment.SpecialFolder.Windows), "Temp"),
                Sf(Environment.SpecialFolder.Startup), Sf(Environment.SpecialFolder.CommonStartup),
            };
            bad |= exact.Any(e => e != "" && full.Equals(e, StringComparison.OrdinalIgnoreCase));
            bad |= tree.Any(t => t != "" && (full.Equals(t, StringComparison.OrdinalIgnoreCase) || full.StartsWith(t + "\\", StringComparison.OrdinalIgnoreCase)));
            if (bad) Fmo.Log($"  ไม่ยกเว้น Defender ให้ '{full}' (กว้างเกินหรือเป็นที่ที่ไฟล์อันตรายมักอยู่)", LogLevel.WARN);
            return !bad;
        }

        public static readonly string[] ProtectedServices = { "XboxGipSvc", "Spooler", "Audiosrv", "AudioEndpointBuilder", "Dhcp", "Dnscache", "NlaSvc", "netprofm", "nsi", "LanmanWorkstation", "RpcSs", "RpcEptMapper", "DcomLaunch", "EventLog", "Winmgmt", "BFE", "mpssvc", "WinDefend", "SecurityHealthService", "wuauserv", "TrustedInstaller", "PlugPlay", "Power", "ProfSvc", "Schedule", "SamSs", "LSM", "gpsvc", "CryptSvc", "BrokerInfrastructure", "SystemEventsBroker", "CoreMessagingRegistrar", "StateRepository", "UserManager", "Themes", "SysMain", "WSearch",
            // ความปลอดภัย/อัปเดต/รหัสผ่าน — ปิดแล้วเครื่องเสี่ยงหรือ Windows Update พัง
            "wscsvc", "WdNisSvc", "WdBoot", "WdFilter", "Sense", "SgrmBroker", "UsoSvc", "WaaSMedicSvc", "BITS", "VaultSvc", "KeyIso", "Appinfo", "AppIDSvc",
            // อินเทอร์เน็ต Wi-Fi
            "WlanSvc", "Wcmsvc" };
    }
}
