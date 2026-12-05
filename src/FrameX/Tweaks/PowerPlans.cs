using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using FrameX.Core;

namespace FrameX.Tweaks
{
    /// <summary>
    /// เลือก/สร้าง/นำเข้า power plan — สร้างในเครื่องด้วย powercfg (ฟรี ไม่ต้องดาวน์โหลด)
    /// ทุกการเปลี่ยน plan ที่ใช้งานถูก backup ภายใต้ tweak power.plan (ย้อนได้) และ plan ที่โปรแกรมสร้างถูกลบตอนย้อน
    /// </summary>
    public static class PowerPlans
    {
        public sealed class Plan { public string Guid, Name; public bool Active, BuiltIn, Own; }

        public sealed class Preset
        {
            public string Id, Guid, Name, Base, Desc, Good, Bad;
            public string[][] Ac, Dc;   // { subgroup, setting, value }
        }

        // GUID ของ Windows (ห้ามลบ)
        public const string Balanced = "381b4222-f694-41f0-9685-ff5bb260df2e", HighPerf = "8c5e7fda-e8bf-4a96-9a85-a6e23a8c635c",
                            PowerSaver = "a1841308-3541-4fab-bc81-f71556f20b4a", Ultimate = "e9a42b02-d5df-448d-aa00-03f14749eb61";
        private static readonly string[] BuiltIns = { Balanced, HighPerf, PowerSaver, Ultimate, "ded574b5-45a0-4f42-8737-46345c09c238" /*Best perf (overlay)*/ };

        // GUID ของ plan ที่โปรแกรมนี้สร้าง (คงที่ — ย้อนกลับลบได้เฉพาะชุดนี้)
        public const string LowLatGuid = "f1e5a7c0-5f00-4d00-9e00-0000000005a2", LaptopGuid = "f1e5a7c0-5f00-4d00-9e00-0000000005a3";

        // ---------------------------------------------------------------- ชุด .pow จาก Atom (ฝังใน exe)
        public sealed class PackPlan { public string Id, Name, Resource, Guid; }
        private const string PackPrefix = "powerplans/";
        public static readonly PackPlan[] Pack = LoadPack();

        private static PackPlan[] LoadPack()
        {
            return typeof(PowerPlans).Assembly.GetManifestResourceNames()
                .Where(n => n.StartsWith(PackPrefix, StringComparison.OrdinalIgnoreCase) && n.EndsWith(".pow", StringComparison.OrdinalIgnoreCase))
                .Select(n =>
                {
                    string name = Path.GetFileNameWithoutExtension(n.Substring(PackPrefix.Length));
                    string id = name.ToLowerInvariant();
                    return new PackPlan { Id = id, Name = name, Resource = n, Guid = PackGuid(id) };
                })
                .OrderBy(p => p.Id, StringComparer.Ordinal).ToArray();
        }

        /// <summary>GUID คงที่ต่อชื่อ plan — กดใช้ซ้ำไม่สร้าง plan ซ้ำ และย้อนกลับลบได้เฉพาะของโปรแกรม</summary>
        private static string PackGuid(string id)
        {
            using (var md5 = System.Security.Cryptography.MD5.Create())
            {
                var h = md5.ComputeHash(System.Text.Encoding.UTF8.GetBytes(id));
                return "f1e5a7c0-5f00-4d00-9e01-" + BitConverter.ToString(h, 0, 6).Replace("-", "").ToLowerInvariant();
            }
        }

        public static bool IsPack(string guid) => Pack.Any(p => p.Guid == guid);

        public static readonly string[] OwnGuids = new[] { Fmo.PlanGuid, LowLatGuid, LaptopGuid }.Concat(Pack.Select(p => p.Guid)).ToArray();

        private static readonly Regex Line = new Regex(@"([0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12})\s+\((.*)\)\s*(\*)?");
        public static readonly Regex GuidRx = new Regex(@"^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$");

        public static List<Plan> List()
        {
            var l = new List<Plan>();
            foreach (var raw in Native.Exec("powercfg.exe", "/list").Output.Split('\n'))
            {
                var m = Line.Match(raw);
                if (!m.Success) continue;
                string g = m.Groups[1].Value.ToLowerInvariant();
                l.Add(new Plan { Guid = g, Name = m.Groups[2].Value.Trim(), Active = m.Groups[3].Success, BuiltIn = BuiltIns.Contains(g), Own = OwnGuids.Contains(g) });
            }
            return l;
        }

        // ---------------------------------------------------------------- ชุดที่สร้างได้ (ฟรี)
        private static readonly string[][] SafeBattery =
        {
            new[] { "SUB_PROCESSOR", "PROCTHROTTLEMIN", "5" }, new[] { "SUB_PROCESSOR", "PROCTHROTTLEMAX", "100" }, new[] { "SUB_PROCESSOR", "PERFBOOSTMODE", "1" },
            new[] { "SUB_PROCESSOR", "PERFEPP", "50" }, new[] { "SUB_PROCESSOR", "IDLEDISABLE", "0" }, new[] { "SUB_PROCESSOR", "CPMINCORES", "10" },
            new[] { "SUB_DISK", "DISKIDLE", "600" }, new[] { "SUB_PCIEXPRESS", "ASPM", "2" },
        };
        private const string UsbSub = "2a737441-1930-4402-8d77-b2bebba308a3", UsbSuspend = "48e6b7a6-50f5-4782-a5d4-53bb8f07e226";
        // Wireless Adapter Settings > Power Saving Mode: 0 = Maximum Performance (Wi-Fi ไม่หลับเป็นช่วง ๆ -> ping ไม่กระโดด)
        public const string WifiSub = "19cbb8fa-5279-450e-9fac-8a3d5fedd0c1", WifiPower = "12bbebe6-58d6-4636-95bb-3217ef867c1a";

        public static readonly Preset[] Presets =
        {
            new Preset
            {
                Id = "fivem", Guid = Fmo.PlanGuid, Name = "FiveM Ultimate (FrameX)", Base = Ultimate,
                Desc = "CPU ทำงานเต็มความเร็วตลอด ทุก core พร้อมใช้ (ไม่มี core parking) USB/PCIe ไม่หลับ — แนวเดียวกับ Ultimate Performance + ปรับเพิ่มสำหรับเกม",
                Good = "FPS นิ่ง ไม่ดรอปกะทันหันตอนเข้าเมือง/ยิงกัน", Bad = "กินไฟ/ร้อนกว่า Balanced เล็กน้อย (ตอนใช้แบตเตอรี่ยังประหยัดอยู่)"
            },
            new Preset
            {
                Id = "lowlat", Guid = LowLatGuid, Name = "FiveM Low Latency (FrameX)", Base = Ultimate,
                Desc = "แบบ 'Highest/Low latency' ที่สายแข่งใช้: เหมือน FiveM Ultimate + ปิด CPU idle (C-state) — CPU ไม่เคยพัก ตอบสนองเร็วสุด",
                Good = "input lag / frame time ต่ำสุด", Bad = "CPU ร้อนและกินไฟตลอดแม้ไม่ได้เล่น — เฉพาะเดสก์ท็อประบายความร้อนดี เปลี่ยนกลับตอนเลิกเล่นได้",
                Ac = new[] { new[] { "SUB_PROCESSOR", "IDLEDISABLE", "1" } }
            },
            new Preset
            {
                Id = "laptop", Guid = LaptopGuid, Name = "FiveM Laptop (FrameX)", Base = Balanced,
                Desc = "สำหรับโน้ตบุ๊ก: เสียบสายชาร์จ = boost แรงและ CPU ตอบสนองไว / ใช้แบตเตอรี่ = ประหยัดแบบ Balanced ปกติ — ไม่บังคับ CPU 100% ตลอด เครื่องจึงไม่ร้อนจนลดความเร็วเอง",
                Good = "เย็นกว่า เสียงพัดลมเบากว่า FPS นิ่งกว่าบนโน้ตบุ๊กที่ร้อนง่าย", Bad = "FPS สูงสุดอาจน้อยกว่า Ultimate เล็กน้อยบนเครื่องที่ระบายความร้อนดี",
                Ac = new[]
                {
                    new[] { "SUB_PROCESSOR", "PROCTHROTTLEMIN", "5" }, new[] { "SUB_PROCESSOR", "PROCTHROTTLEMAX", "100" }, new[] { "SUB_PROCESSOR", "PERFBOOSTMODE", "2" },
                    new[] { "SUB_PROCESSOR", "PERFEPP", "20" }, new[] { "SUB_PROCESSOR", "CPMINCORES", "50" }, new[] { UsbSub, UsbSuspend, "0" }, new[] { "SUB_PCIEXPRESS", "ASPM", "1" },
                    new[] { WifiSub, WifiPower, "0" },
                },
                Dc = new string[0][]
            },
        };

        /// <summary>แนะนำตามเครื่อง</summary>
        public static (string id, string why) Recommend(Hardware hw)
        {
            if (hw.IsDualCcdX3D) return ("balanced", "Ryzen X3D 2 CCD: driver ของ AMD ใช้ core parking ของ Balanced เพื่อพาเกมไปอยู่ CCD ที่มี 3D V-Cache — ใช้ plan อื่นจะทำให้ FPS ตก");
            if (hw.IsLaptop) return ("laptop", "โน้ตบุ๊ก: ร้อนง่าย การบังคับ CPU 100% ตลอดมักทำให้เครื่องลดความเร็วเอง (thermal throttle)");
            return ("fivem", "เดสก์ท็อป: ให้ CPU พร้อมทำงานเต็มที่ตลอด");
        }

        private static void Configure(string g, IEnumerable<string[]> ac, IEnumerable<string[]> dc)
        {
            foreach (var s in ac)
            {
                if (s[0] == WifiSub) { if (!Fmo.DryRun) Native.Try("powercfg.exe", "-setacvalueindex", g, s[0], s[1], s[2]); continue; }   // ไม่มี Wi-Fi = ไม่มีค่านี้ได้
                Native.Do("powercfg.exe", "-setacvalueindex", g, s[0], s[1], s[2]);
            }
            foreach (var s in dc) Native.Do(true, "powercfg.exe", "-setdcvalueindex", g, s[0], s[1], s[2]);
        }

        private static void BackupActive()
        {
            string cur = Ops.ActiveScheme();
            if (cur != null && Backup.FirstTouch("POWER|active")) Backup.Add(Backup.Action("PowerActive", "Guid", cur));
        }

        /// <summary>สร้าง (ถ้ายังไม่มี) + ตั้งค่า + ใช้งาน — เรียกภายใน Backup session ของ power.plan</summary>
        private static void CreateAndActivate(Preset p)
        {
            BackupActive();
            if (!Ops.SchemeExists(p.Guid))
            {
                if (Backup.FirstTouch("POWER|plan:" + p.Guid)) Backup.Add(Backup.Action("PowerDeletePlan", "Guid", p.Guid));
                Native.Try("powercfg.exe", "-duplicatescheme", p.Base, p.Guid);
                if (!Fmo.DryRun && !Ops.SchemeExists(p.Guid) && p.Base == Ultimate)
                {
                    Fmo.Log("  Ultimate Performance ไม่รองรับบนเครื่องนี้ -> ใช้ High Performance แทน", LogLevel.WARN);
                    Native.Try("powercfg.exe", "-duplicatescheme", HighPerf, p.Guid);
                }
                if (!Fmo.DryRun && !Ops.SchemeExists(p.Guid)) throw new FmoException("สร้าง power plan ไม่ได้ (เครื่อง Modern Standby บางรุ่นซ่อน plan ประสิทธิภาพสูง) — ใช้โหมด \"Best performance\" ใน Settings > Power แทน");
            }
            Native.Do(true, "powercfg.exe", "-changename", p.Guid, p.Name);
            var ac = new List<string[]>();
            if (p.Base == Ultimate)
            {
                // ฐานเดียวกับ FiveM Ultimate
                ac.AddRange(new[]
                {
                    new[] { "SUB_PROCESSOR", "PROCTHROTTLEMIN", "100" }, new[] { "SUB_PROCESSOR", "PROCTHROTTLEMAX", "100" }, new[] { "SUB_PROCESSOR", "CPMINCORES", "100" },
                    new[] { UsbSub, UsbSuspend, "0" }, new[] { "SUB_PCIEXPRESS", "ASPM", "0" }, new[] { "SUB_DISK", "DISKIDLE", "0" },
                    new[] { "SUB_PROCESSOR", "PERFBOOSTMODE", "2" }, new[] { "SUB_PROCESSOR", "PERFEPP", "0" }, new[] { "SUB_PROCESSOR", "IDLEDISABLE", "0" },
                    new[] { WifiSub, WifiPower, "0" },
                });
            }
            if (p.Ac != null) foreach (var s in p.Ac) { ac.RemoveAll(x => x[0] == s[0] && x[1] == s[1]); ac.Add(s); }
            Configure(p.Guid, ac, p.Dc ?? SafeBattery);
            Native.Do("powercfg.exe", "-setactive", p.Guid);
        }

        private static void InSession(Action work)
        {
            if (!Fmo.DryRun) Backup.Start();
            Fmo.CurrentTweak = "power.plan";
            try { work(); }
            finally
            {
                if (!Fmo.DryRun) { var b = Backup.Save(new[] { "power.plan" }, keep: false); if (b != null) Fmo.Log("backup: " + b, LogLevel.OK); }
                Fmo.CurrentTweak = null;
            }
        }

        /// <summary>เพิ่ม/ใช้ชุดที่สร้างได้ — "fivem" ใช้ tweak power.plan เดิม (ปรับค่าได้ในหน้าหลัก)</summary>
        public static void UsePreset(string id)
        {
            if (id == "fivem") { Engine.RunSingle("power.plan", null, false); return; }
            var p = Presets.FirstOrDefault(x => x.Id == id) ?? throw new FmoException("ไม่รู้จัก preset: " + id);
            Fmo.Log("Power plan: " + p.Name, LogLevel.HEAD);
            InSession(() => CreateAndActivate(p));
            Fmo.Log("ใช้ " + p.Name + " แล้ว", LogLevel.OK);
        }

        /// <summary>สลับไปใช้ plan ที่มีอยู่แล้วในเครื่อง (รวม plan ของ Windows) — ย้อนได้</summary>
        public static void Activate(string guid)
        {
            guid = (guid ?? "").ToLowerInvariant();
            var plan = List().FirstOrDefault(x => x.Guid == guid) ?? throw new FmoException("ไม่พบ power plan " + guid);
            if (plan.Active) { Fmo.Log($"ใช้ '{plan.Name}' อยู่แล้ว", LogLevel.OK); return; }
            Fmo.Log("Power plan: " + plan.Name, LogLevel.HEAD);
            InSession(() => { BackupActive(); Native.Do("powercfg.exe", "-setactive", guid); });
            Fmo.Log($"ใช้ '{plan.Name}' แล้ว", LogLevel.OK);
        }

        /// <summary>เปิด Ultimate Performance ของ Windows ที่ถูกซ่อนไว้ (สร้างสำเนาใหม่แล้วใช้งาน)</summary>
        public static void AddWindowsUltimate()
        {
            var have = List().FirstOrDefault(x => x.Name.IndexOf("Ultimate", StringComparison.OrdinalIgnoreCase) >= 0 && !x.Own);
            if (have != null) { Activate(have.Guid); return; }
            Fmo.Log("Power plan: Ultimate Performance (Windows)", LogLevel.HEAD);
            InSession(() =>
            {
                BackupActive();
                var before = List().Select(x => x.Guid).ToList();
                var r = Native.Exec("powercfg.exe", "-duplicatescheme", Ultimate);
                var neu = List().FirstOrDefault(x => !before.Contains(x.Guid));
                if (neu == null) throw new FmoException("เครื่องนี้ไม่รองรับ Ultimate Performance (มักเป็นโน้ตบุ๊ก Modern Standby) " + r.Output.Trim());
                Native.Do("powercfg.exe", "-setactive", neu.Guid);
            });
        }

        /// <summary>นำเข้าไฟล์ .pow ที่ผู้ใช้ดาวน์โหลดเอง (เป็นแค่ค่าตั้ง power ไม่ใช่โปรแกรม) แล้วใช้งาน</summary>
        public static string Import(string file)
        {
            string full = Path.GetFullPath(file);
            if (!full.EndsWith(".pow", StringComparison.OrdinalIgnoreCase)) throw new FmoException("ต้องเป็นไฟล์ .pow");
            var fi = new FileInfo(full);
            if (!fi.Exists) throw new FmoException("ไม่พบไฟล์ " + full);
            if (fi.Length > 2 * 1024 * 1024) throw new FmoException("ไฟล์ .pow ใหญ่ผิดปกติ — ไม่นำเข้า");
            SafeFs.RequireRealFile(full);
            // คัดลอกไปที่ของโปรแกรมก่อน (ไฟล์ต้นทางอยู่ในที่ที่โปรแกรมอื่นแก้ได้) แล้วนำเข้าจากสำเนา
            string dir = Path.Combine(Fmo.Root, "config", "powerplans");
            Directory.CreateDirectory(dir);
            string copy = Path.Combine(dir, Regex.Replace(Path.GetFileName(full), @"[^\w.\- ]", "_"));
            File.Copy(full, copy, true);
            string g = Guid.NewGuid().ToString();
            Fmo.Log("นำเข้า power plan: " + Path.GetFileName(full), LogLevel.HEAD);
            string name = null;
            InSession(() =>
            {
                BackupActive();
                var r = Native.Exec("powercfg.exe", "-import", copy, g);
                var plan = List().FirstOrDefault(x => x.Guid == g);
                if (plan == null) throw new FmoException("นำเข้าไม่สำเร็จ (ไฟล์ไม่ใช่ power plan ที่ถูกต้อง): " + r.Output.Trim());
                name = plan.Name;
                Native.Do("powercfg.exe", "-setactive", g);
            });
            Fmo.Log($"นำเข้าและใช้ '{name}' แล้ว (ลบได้ในหน้าเลือก power plan)", LogLevel.OK);
            return g;
        }

        /// <summary>ใช้ plan จากชุด Atom: นำเข้าครั้งแรกด้วย GUID คงที่ (ย้อนกลับ = ลบ plan + กลับ plan เดิม) ครั้งต่อไปแค่สลับไปใช้</summary>
        public static void UsePack(string id)
        {
            id = (id ?? "").Trim().ToLowerInvariant();
            var p = Pack.FirstOrDefault(x => x.Id == id) ?? throw new FmoException("ไม่มี plan ชื่อ '" + id + "' ในชุด Atom — มี: " + string.Join(", ", Pack.Select(x => x.Id)));
            if (Ops.SchemeExists(p.Guid)) { Activate(p.Guid); return; }

            // แตกไฟล์ไปไว้ในโฟลเดอร์ของโปรแกรม (ผู้ใช้ธรรมดาแก้ไม่ได้) แล้วนำเข้าจากตรงนั้น
            string dir = Path.Combine(Fmo.Root, "config", "powerplans");
            Directory.CreateDirectory(dir);
            string file = Path.Combine(dir, "atom-" + p.Id + ".pow");
            using (var s = typeof(PowerPlans).Assembly.GetManifestResourceStream(p.Resource) ?? throw new FmoException("ไม่พบไฟล์ plan ในโปรแกรม: " + p.Name))
            using (var f = File.Create(file)) s.CopyTo(f);

            Fmo.Log("Power plan (Atom): " + p.Name, LogLevel.HEAD);
            InSession(() =>
            {
                BackupActive();
                if (Backup.FirstTouch("POWER|plan:" + p.Guid)) Backup.Add(Backup.Action("PowerDeletePlan", "Guid", p.Guid));
                var r = Native.Exec("powercfg.exe", "-import", file, p.Guid);
                if (!Fmo.DryRun && !Ops.SchemeExists(p.Guid))
                {
                    // powercfg -import ปฏิเสธทั้งไฟล์ถ้ามีค่าข้อเดียวที่ Windows เครื่องนี้ไม่รู้จัก/ไม่อยู่ในช่วง
                    // -> สร้างจาก High performance แล้วตั้งค่าในไฟล์ทีละข้อ ข้ามข้อที่ใช้ไม่ได้
                    Fmo.Log("  นำเข้าทั้งไฟล์ไม่ได้ (" + r.Output.Trim() + ") -> ตั้งค่าทีละข้อแทน", LogLevel.WARN);
                    ApplyPowFile(file, p.Guid);
                }
                Native.Do("powercfg.exe", "-setactive", p.Guid);
            });
            var plan = List().FirstOrDefault(x => x.Guid == p.Guid);
            Fmo.Log($"ใช้ '{plan?.Name ?? p.Name}' (Atom: {p.Name}) แล้ว", LogLevel.OK);
        }

        private const string NoSubgroup = "fea3413e-7e05-4911-9a71-700331f1c294";

        [System.Runtime.InteropServices.DllImport("advapi32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
        private static extern int RegLoadAppKey(string file, out Microsoft.Win32.SafeHandles.SafeRegistryHandle key, int sam, int options, int reserved);

        /// <summary>
        /// อ่านไฟล์ .pow (เป็น registry hive: [กลุ่ม\]ค่าตั้ง\ACSettingIndex/DCSettingIndex) แล้วสร้าง plan ด้วย powercfg ทีละค่า
        /// </summary>
        private static void ApplyPowFile(string file, string guid)
        {
            // โหลด hive จากสำเนา (RegLoadAppKey อาจเขียนไฟล์ log ข้าง ๆ และล็อกไฟล์ไว้ระหว่างเปิด)
            string copy = file + ".read";
            File.Copy(file, copy, true);
            var settings = new List<(string sub, string set, string kind, long val)>();
            string name = null, desc = null;
            try
            {
                int rc = RegLoadAppKey(copy, out var h, 0x20019 /*KEY_READ*/, 0, 0);
                if (rc != 0) throw new FmoException("อ่านไฟล์ power plan ไม่ได้ (error " + rc + ")");
                using (h)
                using (var root = Microsoft.Win32.RegistryKey.FromHandle(h))
                {
                    name = root.GetValue("FriendlyName") as string;
                    desc = root.GetValue("Description") as string;
                    void Read(Microsoft.Win32.RegistryKey k, string sub, string set)
                    {
                        foreach (var kind in new[] { "AC", "DC" })
                        {
                            object v = k.GetValue(kind + "SettingIndex");
                            if (v is int || v is long) settings.Add((sub, set, kind, Convert.ToInt64(v) & 0xFFFFFFFFL));
                        }
                    }
                    foreach (var a in root.GetSubKeyNames().Where(x => GuidRx.IsMatch(x.ToLowerInvariant())))
                        using (var ka = root.OpenSubKey(a))
                        {
                            if (ka.GetValue("ACSettingIndex") != null || ka.GetValue("DCSettingIndex") != null) { Read(ka, NoSubgroup, a); continue; }
                            foreach (var b in ka.GetSubKeyNames().Where(x => GuidRx.IsMatch(x.ToLowerInvariant())))
                                using (var kb = ka.OpenSubKey(b)) Read(kb, a, b);
                        }
                }
            }
            finally
            {
                foreach (var f in new[] { copy, copy + ".LOG1", copy + ".LOG2" }) { try { File.Delete(f); } catch { } }
                try { foreach (var f in Directory.GetFiles(Path.GetDirectoryName(copy), Path.GetFileName(copy) + "*")) File.Delete(f); } catch { }
            }
            if (settings.Count == 0) throw new FmoException("ไฟล์ power plan ไม่มีค่าตั้งที่อ่านได้");

            Native.Try("powercfg.exe", "-duplicatescheme", HighPerf, guid);
            if (!Ops.SchemeExists(guid)) Native.Try("powercfg.exe", "-duplicatescheme", Balanced, guid);
            if (!Ops.SchemeExists(guid)) throw new FmoException("สร้าง power plan ไม่ได้");
            if (!string.IsNullOrWhiteSpace(name))
            {
                if (string.IsNullOrWhiteSpace(desc)) Native.Try("powercfg.exe", "-changename", guid, name);
                else Native.Try("powercfg.exe", "-changename", guid, name, desc);
            }
            int ok = 0, skip = 0;
            foreach (var s in settings)
            {
                var r = Native.Exec("powercfg.exe", s.kind == "AC" ? "-setacvalueindex" : "-setdcvalueindex", guid, s.sub, s.set, s.val.ToString(Fmo.IC));
                if (r.Ok) ok++; else skip++;
            }
            Fmo.Log($"  ตั้งค่าได้ {ok} ข้อ, ข้าม {skip} ข้อที่ Windows เครื่องนี้ไม่รองรับ", skip > 0 ? LogLevel.WARN : LogLevel.INFO);
            if (ok == 0) { Native.Try("powercfg.exe", "-delete", guid); throw new FmoException("ตั้งค่าจากไฟล์นี้ไม่ได้เลยสักข้อ"); }
        }

        /// <summary>ลบ plan ที่ไม่ใช่ของ Windows และไม่ได้ใช้งานอยู่</summary>
        public static void Delete(string guid)
        {
            guid = (guid ?? "").ToLowerInvariant();
            var plan = List().FirstOrDefault(x => x.Guid == guid) ?? throw new FmoException("ไม่พบ power plan");
            if (plan.BuiltIn) throw new FmoException("ไม่ลบ plan ของ Windows");
            if (plan.Active) throw new FmoException("กำลังใช้ plan นี้อยู่ — สลับไป plan อื่นก่อน");
            Native.Do("powercfg.exe", "-delete", guid);
            Fmo.Log($"ลบ power plan '{plan.Name}'", LogLevel.OK);
        }

        public static string Describe(Plan p)
        {
            switch (p.Guid)
            {
                case Balanced: return "ค่าเริ่มต้นของ Windows — CPU ลดความเร็วตอนว่าง ประหยัดไฟ (จำเป็นสำหรับ Ryzen X3D 2 CCD)";
                case HighPerf: return "CPU ไม่ค่อยลดความเร็ว แต่ยังมี core parking";
                case PowerSaver: return "ประหยัดไฟสูงสุด — FPS ตกมาก ไม่ควรใช้เล่นเกม";
                case Ultimate: return "แรงสุดของ Windows (ซ่อนไว้ในเครื่องทั่วไป)";
            }
            var pre = Presets.FirstOrDefault(x => x.Guid == p.Guid);
            if (pre != null) return pre.Desc;
            var pk = Pack.FirstOrDefault(x => x.Guid == p.Guid);
            if (pk != null) return "จากชุด Atom (" + pk.Name + ".pow)";
            if (p.Name.IndexOf("Ultimate", StringComparison.OrdinalIgnoreCase) >= 0) return "สำเนา Ultimate Performance";
            return "power plan ที่เพิ่มเข้ามาเอง/จากโปรแกรมอื่น";
        }
    }
}
