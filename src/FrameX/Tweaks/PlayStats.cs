using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using FrameX.Core;

namespace FrameX.Tweaks
{
    /// <summary>
    /// สรุปการเล่นแต่ละครั้ง — Auto mode เก็บเองระหว่างเล่นจริง (ไม่ต้องกดวัด) แล้วหาปัญหาที่เกิดซ้ำ
    /// เช่น VRAM เต็มทุกครั้งที่เล่นเซิร์ฟเวอร์นี้ / การ์ดจอร้อนจนลดความเร็ว / NUI ของเซิร์ฟเวอร์หนัก
    /// </summary>
    public static class PlayStats
    {
        private static string PlaysFile => Path.Combine(Tools.BenchDir, "plays.json");
        private static string NotifiedFile => Path.Combine(Fmo.Root, "config", "play-notified.json");
        public const int MinMinutes = 3;

        // ชื่อปัญหา -> (ข้อความ, วิธีแก้)
        private static readonly Dictionary<string, (string title, string fix, string level)> Issues = new Dictionary<string, (string, string, string)>
        {
            ["VramFull"] = ("VRAM เต็ม (≥95%)", "texture จะถูกดันไป RAM → texture loss / กระตุกตอนขับรถ — ใช้กราฟิก 'Auto (ตาม VRAM)' หรือลด TextureQuality", "BAD"),
            ["Thermal"] = ("การ์ดจอลดความเร็วเพราะความร้อน", "ทำความสะอาดฝุ่น, เพิ่มรอบพัดลม, ตรวจการไหลของลมในเคส", "BAD"),
            ["CpuThrottle"] = ("CPU วิ่งต่ำกว่าความเร็วพื้นฐาน", "ตรวจความร้อน CPU / power plan (power.plan) / โน้ตบุ๊กใช้แบตเตอรี่", "WARN"),
            ["NuiHeavy"] = ("NUI ของเซิร์ฟเวอร์ (HUD/โทรศัพท์) กินเครื่องมาก", "เป็นที่สคริปต์ของเซิร์ฟเวอร์ — ปิด HUD เสริม, แจ้งแอดมิน (เมนู 'คัดลอกส่งแอดมิน')", "WARN"),
            ["DpcHigh"] = ("driver แย่ง CPU (DPC สูง)", "อัปเดต driver LAN/Wi-Fi/เสียง/chipset, ใช้ LatencyMon หาตัว driver", "WARN"),
            ["RamLow"] = ("RAM ของเครื่องใกล้เต็ม", "ปิดโปรแกรมที่ไม่ใช้ระหว่างเล่น (เร่งเกม), เปิด booster.memory, ให้ Windows จัดการ pagefile (sys.pagefile) หรือเพิ่ม RAM", "BAD"),
        };

        public static List<JObj> History()
        {
            try { return File.Exists(PlaysFile) ? (Json.ReadFile(PlaysFile) as List<object> ?? new List<object>()).OfType<JObj>().ToList() : new List<JObj>(); }
            catch { return new List<JObj>(); }
        }

        private static List<string> Flags(MonSummary m)
        {
            var f = new List<string>();
            if (m.VramTotalMB > 0 && m.VramUsedMaxMB > 0 && m.VramUsedMaxMB / m.VramTotalMB >= 0.95) f.Add("VramFull");
            if (m.ThermalPct > 10 || m.GpuHotspotMax >= 105) f.Add("Thermal");   // NVIDIA: throttle reasons / AMD: hotspot ใกล้ 110°C
            if (m.CpuPerfAvg > 0 && m.CpuPerfAvg < 85 && m.CpuUtilAvg > 30) f.Add("CpuThrottle");
            if (m.NuiCpuAvg >= 0 && (m.NuiCpuAvg >= 8 || (m.GameCpuAvg > 0 && m.NuiCpuAvg >= m.GameCpuAvg * 0.35) || m.NuiGpuAvg >= 8)) f.Add("NuiHeavy");
            if (m.DpcAvg >= 3 || m.DpcMax >= 10) f.Add("DpcHigh");
            if (m.RamLow) f.Add("RamLow");
            return f;
        }

        /// <summary>บันทึกเมื่อเกมปิด (เรียกจาก Auto mode) — fps/stutter มีเมื่อมี PresentMon</summary>
        /// <returns>record ที่บันทึก (null = สั้นเกิน/ข้อมูลไม่พอ ไม่บันทึก)</returns>
        public static JObj Save(MonSummary m, DateTime start, DateTime end, FrameMeter.Result fps = null, Stutter.Report stutter = null)
        {
            double minutes = (end - start).TotalMinutes;
            if (m == null || m.Samples < 30 || minutes < MinMinutes) return null;
            string key = "", label = "";
            try
            {
                var latest = Directory.Exists(FiveMInsight.LogDir) ? new DirectoryInfo(FiveMInsight.LogDir).GetFiles("CitizenFX_log_*.log").OrderByDescending(x => x.LastWriteTime).FirstOrDefault() : null;
                var s = latest == null ? null : FiveMInsight.ParseLog(latest.FullName).LastOrDefault(x => x.Start >= start.AddMinutes(-10));
                if (s != null) { key = s.ServerKey; label = s.ServerLabel; }
            }
            catch { }
            var flags = Flags(m);
            var rec = new JObj
            {
                ["Time"] = start.ToString("s", Fmo.IC), ["Minutes"] = Math.Round(minutes, 1), ["Server"] = key, ["Label"] = label,
                ["Flags"] = flags.Cast<object>().ToList(), ["Monitor"] = m.ToJObj()
            };
            // ประวัติ FPS: เทียบแยกเซิร์ฟเวอร์ / ก่อน-หลังเปลี่ยน driver / ก่อน-หลังเปลี่ยนชุด tweak (FpsHistory)
            if (fps != null && fps.Frames > 100 && fps.AvgFps > 0)
                rec["Fps"] = new JObj
                {
                    ["Avg"] = Math.Round(fps.AvgFps, 1), ["Low1"] = Math.Round(fps.Low1Fps, 1), ["Frames"] = fps.Frames, ["Hitches"] = fps.Hitches,
                    ["CpuBound"] = Math.Round(fps.CpuBoundPct, 0), ["GpuBound"] = Math.Round(fps.GpuBoundPct, 0)
                };
            if (stutter != null && fps != null && fps.Frames > 100) rec["Stutter"] = stutter.ToJObj();
            try { rec["Driver"] = AutoPlay.CurrentDrivers(); } catch { }
            try { rec["Tweaks"] = Drift.Load().Keys.OrderBy(x => x, StringComparer.Ordinal).Cast<object>().ToList(); } catch { }
            var hist = History(); hist.Add(rec);
            try { Directory.CreateDirectory(Tools.BenchDir); Json.WriteFile(PlaysFile, hist.Skip(Math.Max(0, hist.Count - 200)).ToList()); } catch { }
            string fpsText = rec["Fps"] is JObj fj ? $" · FPS {fj["Avg"]} / 1% low {fj["Low1"]}" : "";
            Fmo.Log($"บันทึกการเล่น {minutes:0} นาที{(label != "" ? " (" + label + ")" : "")}{fpsText}: {(flags.Count == 0 ? "ไม่พบปัญหา" : "พบ " + string.Join(", ", flags))}" + (stutter != null && stutter.Count > 0 ? " · " + Stutter.Short(stutter) : ""), flags.Count == 0 ? LogLevel.OK : LogLevel.WARN);
            NotifyRecurring();
            return rec;
        }

        private static List<string> F(JObj r) => (r["Flags"] as List<object> ?? new List<object>()).Select(x => Convert.ToString(x, Fmo.IC)).ToList();
        private static double D(JObj o, string k) { try { return o?[k] == null ? -1 : Convert.ToDouble(o[k], Fmo.IC); } catch { return -1; } }

        /// <summary>ปัญหาที่เกิดซ้ำในการเล่นล่าสุด (อย่างน้อย 3 ครั้ง)</summary>
        public static List<Finding> Recurring(int last = 6)
        {
            var f = new List<Finding>();
            var plays = History().Skip(Math.Max(0, History().Count - last)).ToList();
            if (plays.Count == 0)
            {
                f.Add(new Finding("INFO", "การเล่น", "ยังไม่มีสรุปการเล่น — Auto mode จะเก็บให้เองทุกครั้งที่เล่นเกิน 3 นาที", "เปิด auto.watch (หมวด อัตโนมัติ) ถ้ายังไม่ได้เปิด"));
                return f;
            }
            int n = plays.Count;
            double mins = plays.Sum(p => Math.Max(0, D(p, "Minutes")));
            if (n < 3) { f.Add(new Finding("INFO", "การเล่น", $"มีสรุปการเล่น {n} ครั้ง ({mins:0} นาที) — ต้องมีอย่างน้อย 3 ครั้งถึงจะบอกปัญหาที่เกิดซ้ำได้")); }
            foreach (var kv in Issues)
            {
                var hit = plays.Where(p => F(p).Contains(kv.Key)).ToList();
                if (hit.Count == 0) continue;
                bool recurring = n >= 3 && hit.Count >= Math.Max(2, (int)Math.Ceiling(n * 0.5));
                string where = "";
                var servers = hit.Where(p => !string.IsNullOrEmpty(p.Str("Label"))).GroupBy(p => p.Str("Label")).ToList();
                if (servers.Count == 1 && plays.Count(p => p.Str("Label") != servers[0].Key && !string.IsNullOrEmpty(p.Str("Label"))) > 0) where = $" — เฉพาะตอนเล่น {servers[0].Key}";
                else if (servers.Count >= 1) where = " — " + string.Join(", ", servers.Select(g => g.Key));
                string extra = kv.Key == "VramFull" ? $" (สูงสุด {hit.Max(p => D(p["Monitor"] as JObj, "VramUsedMaxMB")) / 1024:0.0} GB)" : "";
                f.Add(new Finding(recurring ? kv.Value.level : "INFO", "เกิดซ้ำ", $"{kv.Value.title}{extra} ใน {hit.Count}/{n} ครั้งที่เล่นล่าสุด{where}", kv.Value.fix));
            }
            if (n >= 3 && !f.Any(x => x.Area == "เกิดซ้ำ")) f.Add(new Finding("OK", "การเล่น", $"{n} ครั้งที่เล่นล่าสุด ({mins:0} นาที) ไม่พบปัญหา VRAM / ความร้อน / NUI / DPC"));
            return f;
        }

        /// <summary>แจ้งเตือนครั้งเดียวต่อปัญหาที่เพิ่งกลายเป็น "เกิดซ้ำ"</summary>
        private static void NotifyRecurring()
        {
            try
            {
                var rec = Recurring().Where(x => x.Area == "เกิดซ้ำ" && x.Level != "INFO").ToList();
                var done = (File.Exists(NotifiedFile) ? Json.ReadFile(NotifiedFile) as JObj : null) ?? new JObj();
                var fresh = rec.Where(r => !done.Contains(Key(r)) || (DateTime.Now - DateTime.Parse(done.Str(Key(r)), Fmo.IC)).TotalDays > 7).ToList();
                if (fresh.Count == 0) return;
                foreach (var r in fresh) done[Key(r)] = DateTime.Now.ToString("s", Fmo.IC);
                Json.WriteFile(NotifiedFile, done);
                Toast.Show("FrameX: พบปัญหาที่เกิดซ้ำ", string.Join("\n", fresh.Take(2).Select(x => x.Message.Split('—')[0].Trim())) + "\nเปิดโปรแกรม > สุขภาพเครื่อง เพื่อดูวิธีแก้");
            }
            catch { }
        }

        private static string Key(Finding f) => Issues.FirstOrDefault(kv => f.Message.StartsWith(kv.Value.title, StringComparison.Ordinal)).Key ?? f.Message;
    }
}
