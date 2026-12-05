using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using FrameX.Core;

namespace FrameX.Tweaks
{
    /// <summary>
    /// หาว่าอะไรทำให้เกม "สะดุด" ระหว่างเล่นจริง: จับคู่เวลาที่ FrameMeter เห็นเฟรมกระตุก กับสิ่งที่เกิดในเครื่องวินาทีเดียวกัน
    /// (โปรแกรมอื่นแย่ง CPU / การ์ดจอ / ดิสก์, driver แย่ง CPU, VRAM เต็ม, ความร้อน, NUI ของเซิร์ฟเวอร์)
    /// ผู้ต้องสงสัย = สิ่งที่เกิด "ตอนกระตุก" บ่อยกว่าตอนปกติอย่างชัดเจน
    /// </summary>
    public static class Stutter
    {
        public sealed class Suspect
        {
            public string Key, Label, Fix;
            public int Hits;
            public double HitPct, BasePct;
        }

        public sealed class Report
        {
            public long Count;
            public double PerMin;
            public int HitchSeconds, Seconds;
            public List<Suspect> Suspects = new List<Suspect>();

            public JObj ToJObj() => new JObj
            {
                ["Count"] = Count, ["PerMin"] = Math.Round(PerMin, 2), ["HitchSeconds"] = (long)HitchSeconds, ["Seconds"] = (long)Seconds,
                ["Suspects"] = Suspects.Select(s => (object)new JObj { ["Key"] = s.Key, ["Label"] = s.Label, ["Fix"] = s.Fix, ["Hits"] = (long)s.Hits, ["HitPct"] = Math.Round(s.HitPct, 3), ["BasePct"] = Math.Round(s.BasePct, 3) }).ToList()
            };

            public static Report From(JObj o)
            {
                if (o == null) return null;
                var r = new Report { Count = (long)D(o, "Count"), PerMin = D(o, "PerMin"), HitchSeconds = (int)D(o, "HitchSeconds"), Seconds = (int)D(o, "Seconds") };
                foreach (var s in (o["Suspects"] as List<object> ?? new List<object>()).OfType<JObj>())
                    r.Suspects.Add(new Suspect { Key = s.Str("Key"), Label = s.Str("Label"), Fix = s.Str("Fix"), Hits = (int)D(s, "Hits"), HitPct = D(s, "HitPct"), BasePct = D(s, "BasePct") });
                return r;
            }
        }

        internal static double D(JObj o, string k) { try { return o?[k] == null ? 0 : Convert.ToDouble(o[k], Fmo.IC); } catch { return 0; } }

        // ชื่อ process -> (ชื่อที่คนอ่านเข้าใจ, วิธีแก้)
        private static readonly (Regex rx, string name, string fix)[] Known =
        {
            (new Regex(@"^(MsMpEng|MpDefenderCoreService|NisSrv)$", RegexOptions.IgnoreCase), "Windows Defender (สแกนไวรัส)", "เพิ่มโฟลเดอร์ FiveM เป็นข้อยกเว้น (fivem.defender) และย้ายเวลาสแกนไปตอนไม่เล่น (sys.defenderscan)"),
            (new Regex(@"^(TiWorker|TrustedInstaller|wuauclt|MoUsoCoreWorker|usocoreworker|UsoClient|WaaSMedicAgent|SIHClient)$", RegexOptions.IgnoreCase), "Windows Update", "เปิด 'พัก Windows Update ระหว่างเล่น' (หน้า เครื่องมือ > ระหว่างเล่น)"),
            (new Regex(@"^(SearchIndexer|SearchProtocolHost|SearchFilterHost)$", RegexOptions.IgnoreCase), "Windows Search (ทำดัชนีไฟล์)", "ตั้ง Windows Search เป็น Manual (sys.search)"),
            (new Regex(@"^(CompatTelRunner|DeviceCensus|DiagTrack)$", RegexOptions.IgnoreCase), "Telemetry ของ Windows", "ปิด telemetry (sys.telemetry)"),
            (new Regex(@"^(chrome|msedge|firefox|opera|brave|vivaldi)$", RegexOptions.IgnoreCase), "เบราว์เซอร์", "ปิดแท็บวิดีโอ/สตรีมระหว่างเล่น หรือปิด Hardware acceleration ในเบราว์เซอร์"),
            (new Regex(@"^(Discord|DiscordPTB|DiscordCanary)$", RegexOptions.IgnoreCase), "Discord", "Discord > Settings > Advanced > ปิด Hardware Acceleration (โดยเฉพาะตอนดู/แชร์จอ)"),
            (new Regex(@"^(OneDrive|Dropbox|GoogleDriveFS|googledrivesync|MEGAsync)$", RegexOptions.IgnoreCase), "โปรแกรมซิงก์ไฟล์", "พักการซิงก์ระหว่างเล่น (หรือใส่ชื่อใน booster.killbg)"),
            (new Regex(@"^(obs64|obs32|obs)$", RegexOptions.IgnoreCase), "OBS", "ใช้ encoder ของการ์ดจอ (NVENC/AMF) แทน x264 และลด preset"),
            (new Regex(@"^(steamwebhelper|steam|EpicGamesLauncher|EpicWebHelper|RockstarService|Launcher|SocialClubHelper)$", RegexOptions.IgnoreCase), "launcher ของเกม", "ปิด launcher ที่ไม่ใช้ หรือปิดการดาวน์โหลด/อัปเดตอัตโนมัติระหว่างเล่น"),
            (new Regex(@"^(wallpaper32|wallpaper64|lively)$", RegexOptions.IgnoreCase), "วอลเปเปอร์เคลื่อนไหว", "ตั้งให้หยุดเมื่อมีโปรแกรมเต็มจอ"),
            (new Regex(@"^(Medal|Overwolf|Outplayed|Insights Capture|NVIDIA Share|nvcontainer|RadeonSoftware|AMDRSServ)$", RegexOptions.IgnoreCase), "overlay / บันทึกวิดีโอเบื้องหลัง", "ปิด instant replay / overlay ที่ไม่ใช้ระหว่างเล่น"),
            (new Regex(@"^(MemCompression)$", RegexOptions.IgnoreCase), "Memory Compression (RAM ไม่พอ)", "RAM ใกล้เต็ม — ปิดโปรแกรมอื่น, เพิ่ม RAM หรือดู sys.memcompress"),
            (new Regex(@"^(System|Registry|Interrupts)$", RegexOptions.IgnoreCase), "ระบบ/driver ของ Windows", "มักเป็น driver หรือการเขียนดิสก์ของ Windows — อัปเดต driver chipset/ดิสก์ และดูว่าดิสก์ใกล้เต็มไหม"),
        };

        /// <summary>ชื่อที่คนอ่านเข้าใจ เช่น "Windows Defender (สแกนไวรัส) (MsMpEng)" + วิธีแก้</summary>
        public static (string label, string fix) Describe(string proc)
        {
            foreach (var k in Known) if (k.rx.IsMatch(proc)) return ($"{k.name} ({proc})", k.fix);
            return (proc, "ปิดโปรแกรมนี้ระหว่างเล่น หรือใส่ชื่อในรายการปิดอัตโนมัติ (booster.killbg / auto.watch)");
        }

        /// <summary>สิ่งที่ "ทำงานหนัก" ในวินาทีนั้น: key -> (ข้อความ, วิธีแก้)</summary>
        private static IEnumerable<(string key, string label, string fix)> Active(MonSample s)
        {
            int cores = Math.Max(1, Environment.ProcessorCount);
            if (s.Others != null)
                foreach (var o in s.Others)
                {
                    var (name, fix) = Describe(o.Name);
                    // CPU ต้องกินอย่างน้อยครึ่งคอร์ (ไม่งั้นเครื่องหลายคอร์จะไม่เห็นอะไรเลย)
                    if (o.Cpu >= 3 && o.Cpu * cores / 100 >= 0.5) yield return ("cpu:" + o.Name.ToLowerInvariant(), name + " ใช้ CPU", fix);
                    if (o.Gpu >= 10) yield return ("gpu:" + o.Name.ToLowerInvariant(), name + " ใช้การ์ดจอ", fix);
                    if (o.IoMBps >= 20) yield return ("io:" + o.Name.ToLowerInvariant(), name + " อ่าน/เขียนดิสก์หนัก", fix);
                }
            if (s.DpcPct >= 5) yield return ("sys:dpc", "driver แย่ง CPU (DPC สูง)", "อัปเดต driver LAN/Wi-Fi/เสียง/chipset, ใช้สาย LAN, หาตัว driver ด้วย LatencyMon");
            if (s.CpuUtil >= 95) yield return ("sys:cpufull", "CPU เต็ม 100%", "ปิดโปรแกรมเบื้องหลัง (เร่งเกม), ลด Population/Distance Scaling ในกราฟิก");
            if (s.VramTotalMB > 0 && s.VramUsedMB / s.VramTotalMB >= 0.97) yield return ("sys:vram", "VRAM เต็ม", "ลด TextureQuality หรือใช้กราฟิก 'อัตโนมัติ (ตาม VRAM)'");
            if ((s.ThrottleMask > 0 && (s.ThrottleMask & Sampler.NvThermalMask) != 0) || s.GpuHotspotC >= 105) yield return ("sys:thermal", "การ์ดจอร้อนจนลดความเร็ว", "ทำความสะอาดฝุ่น, เพิ่มรอบพัดลม");
            if (s.CpuPerf > 0 && s.CpuPerf < 70) yield return ("sys:cpuslow", "CPU ถูกลดความเร็ว", "ตรวจความร้อน CPU / power plan / โน้ตบุ๊กเสียบสายชาร์จ");
            if ((s.RamAvailMB >= 0 && s.RamAvailMB < 500) || s.CommitPct >= 95) yield return ("sys:ram", "RAM ของเครื่องใกล้เต็ม", "ปิดโปรแกรมที่ไม่ใช้ระหว่างเล่น, เปิด booster.memory, ให้ Windows จัดการ pagefile (sys.pagefile) หรือเพิ่ม RAM");
            if (s.NuiCpu >= 10) yield return ("sys:nui", "NUI ของเซิร์ฟเวอร์ (HUD/โทรศัพท์) กิน CPU", "ปิด HUD/โทรศัพท์ที่ไม่ใช้ — เป็นที่สคริปต์ของเซิร์ฟเวอร์");
        }

        /// <param name="samples">ค่าทุก 1 วินาทีจาก Sampler (TrackOthers = true)</param>
        /// <param name="hitches">เวลาที่ FrameMeter เห็นเฟรมกระตุก</param>
        public static Report Analyze(List<MonSample> samples, List<DateTime> hitches, long hitchCount, double minutes)
        {
            var r = new Report { Count = Math.Max(hitchCount, hitches?.Count ?? 0) };
            r.PerMin = minutes > 0 ? r.Count / minutes : 0;
            if (samples == null || samples.Count < 10) return r;
            var s = samples.OrderBy(x => x.Time).ToList();
            var h = (hitches ?? new List<DateTime>()).OrderBy(x => x).ToList();
            r.Seconds = s.Count;
            // วินาทีที่ i ครอบช่วง (T(i) - 1s, T(i) + 0.25s] — เผื่อ output ของ PresentMon มาช้านิดหน่อย
            var isHitch = new bool[s.Count];
            int j = 0;
            for (int i = 0; i < s.Count; i++)
            {
                DateTime from = s[i].Time.AddSeconds(-1), to = s[i].Time.AddMilliseconds(250);
                while (j < h.Count && h[j] <= from) j++;
                isHitch[i] = j < h.Count && h[j] <= to;
            }
            int H = isHitch.Count(x => x), N = s.Count - H;
            r.HitchSeconds = H;
            if (H < 3) return r;
            var stat = new Dictionary<string, (string label, string fix, int hit, int bas)>();
            for (int i = 0; i < s.Count; i++)
                foreach (var a in Active(s[i]).GroupBy(x => x.key).Select(g => g.First()))
                {
                    stat.TryGetValue(a.key, out var v);
                    stat[a.key] = (a.label, a.fix, v.hit + (isHitch[i] ? 1 : 0), v.bas + (isHitch[i] ? 0 : 1));
                }
            foreach (var kv in stat)
            {
                double hp = (double)kv.Value.hit / H, bp = N == 0 ? 0 : (double)kv.Value.bas / N;
                // ต้องเกิดตอนกระตุกหลายครั้ง และบ่อยกว่าตอนปกติชัดเจน (ไม่ใช่โปรแกรมที่ทำงานตลอดอยู่แล้ว)
                if (kv.Value.hit >= 3 && hp >= 0.2 && hp >= bp * 2 + 0.05)
                    r.Suspects.Add(new Suspect { Key = kv.Key, Label = kv.Value.label, Fix = kv.Value.fix, Hits = kv.Value.hit, HitPct = hp, BasePct = bp });
            }
            r.Suspects = r.Suspects.OrderByDescending(x => x.HitPct - x.BasePct).Take(5).ToList();
            return r;
        }

        /// <summary>ข้อความสั้นสำหรับ toast/log: "กระตุก 42 ครั้ง (1.4/นาที) — ส่วนใหญ่ตอน Windows Defender ใช้ CPU"</summary>
        public static string Short(Report r)
        {
            if (r == null) return "";
            string s = $"กระตุก {r.Count} ครั้ง ({r.PerMin:0.0}/นาที)";
            if (r.Suspects.Count > 0) s += $" — {r.Suspects[0].HitPct * 100:0}% เกิดตอน {r.Suspects[0].Label}";
            return s;
        }

        /// <summary>สาเหตุกระตุกจากการเล่นจริงล่าสุด (รวมหลายครั้ง: ตัวที่เจอซ้ำสำคัญกว่า)</summary>
        public static List<Finding> Findings(int last = 8)
        {
            var f = new List<Finding>();
            var plays = PlayStats.History().Where(p => p["Stutter"] is JObj).ToList();
            plays = plays.Skip(Math.Max(0, plays.Count - last)).ToList();
            if (plays.Count == 0)
            {
                f.Add(new Finding("INFO", "กระตุก", "ยังไม่มีข้อมูลการกระตุกจากการเล่นจริง", FpsHistory.Requirements()));
                return f;
            }
            var reps = plays.Select(p => (p, rep: Report.From(p["Stutter"] as JObj))).Where(x => x.rep != null).ToList();
            double perMin = reps.Average(x => x.rep.PerMin);
            string lvl = perMin >= 3 ? "WARN" : perMin >= 1 ? "INFO" : "OK";
            f.Add(new Finding(lvl, "กระตุก", $"{reps.Count} ครั้งที่เล่นล่าสุด: กระตุกเฉลี่ย {perMin:0.0} ครั้ง/นาที (เฟรมที่ช้ากว่า {FrameMeter.HitchMinMs:0} ms และช้ากว่าปกติ {FrameMeter.HitchFactor:0.#} เท่า)",
                perMin >= 1 ? "ดูรายการด้านล่างว่าอะไรเกิดพร้อมกับตอนกระตุก" : ""));
            var groups = reps.SelectMany(x => x.rep.Suspects.Select(s => (x.p, s))).GroupBy(x => x.s.Key).ToList();
            foreach (var g in groups.OrderByDescending(g => g.Count()).ThenByDescending(g => g.Average(x => x.s.HitPct)))
            {
                var s = g.Last().s;
                int n = g.Count();
                bool recurring = n >= 2 && n >= reps.Count * 0.4;
                string servers = string.Join(", ", g.Select(x => x.p.Str("Label")).Where(x => !string.IsNullOrEmpty(x)).Distinct().Take(3));
                f.Add(new Finding(recurring ? "WARN" : "INFO", "สาเหตุกระตุก",
                    $"{s.Label} — {g.Average(x => x.s.HitPct) * 100:0}% ของช่วงที่กระตุก (ตอนปกติ {g.Average(x => x.s.BasePct) * 100:0}%) · เจอใน {n}/{reps.Count} ครั้งที่เล่น" + (servers != "" ? " · " + servers : ""),
                    s.Fix));
            }
            if (groups.Count == 0 && perMin >= 1)
                f.Add(new Finding("INFO", "สาเหตุกระตุก", "ไม่พบโปรแกรม/ปัจจัยในเครื่องที่เกิดพร้อมกับการกระตุก — มักเป็นการโหลด asset ของเซิร์ฟเวอร์ (MLO/รถ addon) หรือสคริปต์ของเซิร์ฟเวอร์",
                    "ดู 'วิเคราะห์เซิร์ฟเวอร์' (asset ระหว่างเล่น) หรือ 'วิเคราะห์ว่าสคริปต์ไหนกิน FPS (profiler)'"));
            return f;
        }
    }

    /// <summary>
    /// ประวัติ FPS จากการเล่นจริง (Auto mode + PresentMon เก็บให้ทุกครั้งที่เล่นเกิน 3 นาที)
    /// เทียบแยกเซิร์ฟเวอร์ / ก่อน-หลังเปลี่ยน driver / ก่อน-หลังเปลี่ยนชุด tweak — ไม่ต้องกดวัดเอง
    /// </summary>
    public static class FpsHistory
    {
        public sealed class Point
        {
            public DateTime Time; public double Avg, Low1, Minutes, HitchPerMin = -1, CpuBound = -1, GpuBound = -1;
            public string Server, Label, Driver, TweakSig; public List<string> Tweaks = new List<string>();
        }

        public static List<Point> Points(int last = 60)
        {
            var list = new List<Point>();
            foreach (var p in PlayStats.History())
            {
                if (!(p["Fps"] is JObj f) || Stutter.D(f, "Avg") <= 0) continue;
                DateTime.TryParse(p.Str("Time"), Fmo.IC, System.Globalization.DateTimeStyles.None, out var t);
                var tw = (p["Tweaks"] as List<object> ?? new List<object>()).Select(x => Convert.ToString(x, Fmo.IC)).OrderBy(x => x, StringComparer.Ordinal).ToList();
                var st = p["Stutter"] as JObj;
                list.Add(new Point
                {
                    Time = t, Avg = Stutter.D(f, "Avg"), Low1 = Stutter.D(f, "Low1"), Minutes = Stutter.D(p, "Minutes"),
                    HitchPerMin = st != null ? Stutter.D(st, "PerMin") : -1,
                    CpuBound = f["CpuBound"] == null ? -1 : Stutter.D(f, "CpuBound"), GpuBound = f["GpuBound"] == null ? -1 : Stutter.D(f, "GpuBound"),
                    Server = p.Str("Server") ?? "", Label = p.Str("Label") ?? "", Driver = p.Str("Driver") ?? "",
                    Tweaks = tw, TweakSig = p["Tweaks"] is List<object> ? string.Join(",", tw) : null
                });
            }
            return list.OrderBy(x => x.Time).Skip(Math.Max(0, list.Count - last)).ToList();
        }

        /// <summary>เงื่อนไขที่ต้องมีถึงจะเก็บ FPS ได้ (ข้อความบอกว่ายังขาดอะไร)</summary>
        public static string Requirements()
        {
            var need = new List<string>();
            bool watch = false; try { watch = Tasks.Exists(Fmo.TaskFolder, Catalog.TaskAutoBoost); } catch { }
            if (!Fmo.IsInstalledCopy) need.Add("ติดตั้งโปรแกรม");
            if (!watch) need.Add("เปิด Auto mode (auto.watch หมวด อัตโนมัติ)");
            if (!FrameMeter.Available) need.Add("ดาวน์โหลด PresentMon (หน้า เครื่องมือ > ระหว่างเล่น)");
            return need.Count == 0 ? "เล่น FiveM เกิน 3 นาที แล้วปิดเกม — สรุปจะถูกเก็บให้เอง" : "ต้อง: " + string.Join(" + ", need) + " แล้วเล่นเกิน 3 นาที";
        }

        private static double Pct(double before, double after) => before <= 0 ? 0 : (after - before) / before * 100;
        private static string Srv(Point p) => string.IsNullOrEmpty(p.Label) ? "ไม่ทราบเซิร์ฟเวอร์" : p.Label;

        /// <summary>เทียบก่อน/หลัง: ใช้เซิร์ฟเวอร์เดียวกันถ้ามี (คนละเซิร์ฟเวอร์ FPS ต่างกันเองอยู่แล้ว)</summary>
        private static (double before, double after, int nb, int na, bool sameServer) Compare(List<Point> before, List<Point> after)
        {
            var servers = new HashSet<string>(after.Select(x => x.Server).Where(x => x != ""));
            var b2 = before.Where(x => servers.Contains(x.Server)).ToList();
            bool same = b2.Count > 0;
            if (same) after = after.Where(x => b2.Any(b => b.Server == x.Server)).ToList(); else b2 = before;
            return (b2.Count == 0 ? 0 : b2.Average(x => x.Avg), after.Count == 0 ? 0 : after.Average(x => x.Avg), b2.Count, after.Count, same);
        }

        /// <summary>ติด CPU: ลดกราฟิกการ์ดจอไม่ช่วย / ติดการ์ดจอ: ลด MSAA เงา ฯลฯ — จากสัดส่วนเฟรม (GPUBusy ของ PresentMon 2)</summary>
        public static List<Finding> BoundFindings(List<Point> pts)
        {
            var f = new List<Finding>();
            var withB = pts.Where(x => x.CpuBound >= 0 && x.GpuBound >= 0).ToList();
            if (withB.Count == 0) return f;
            var recent = withB.Skip(Math.Max(0, withB.Count - 5)).ToList();
            double cpu = recent.Average(x => x.CpuBound), gpu = recent.Average(x => x.GpuBound);
            const string CpuFix = "ลด Distance Scaling / Extended Distance Scaling / Population Density ในเกม (หรือใช้กราฟิก Competitive), ปิดโปรแกรมเบื้องหลัง (เร่งเกม), ดูว่าสคริปต์ไหนของเซิร์ฟเวอร์กิน FPS (profiler) — ลด MSAA/เงา/ความละเอียดแทบไม่ช่วย";
            const string GpuFix = "ลด MSAA, Grass, Shadow, Reflection, Post FX หรือความละเอียด (หรือใช้กราฟิก Competitive/FPS) — ค่าที่กิน CPU อย่าง Distance Scaling ลดไปก็ไม่ช่วยมาก";
            if (cpu >= 60) f.Add(new Finding("WARN", "คอขวด", $"{recent.Count} ครั้งที่เล่นล่าสุด: ติดที่ CPU {cpu:0}% ของเฟรม (ติดการ์ดจอ {gpu:0}%) — การ์ดจอรอ CPU อยู่", CpuFix));
            else if (gpu >= 60) f.Add(new Finding("INFO", "คอขวด", $"{recent.Count} ครั้งที่เล่นล่าสุด: ติดที่การ์ดจอ {gpu:0}% ของเฟรม (ติด CPU {cpu:0}%) — การ์ดจอทำงานเต็มที่", GpuFix));
            else f.Add(new Finding("INFO", "คอขวด", $"{recent.Count} ครั้งที่เล่นล่าสุด: ติด CPU {cpu:0}% · ติดการ์ดจอ {gpu:0}% ของเฟรม — สลับกันไปตามจุดในแมป", "ลดทั้งค่าที่กิน CPU (Distance Scaling) และการ์ดจอ (MSAA/เงา) อย่างละนิด"));
            var bySrv = withB.GroupBy(Srv).Where(g => g.Count() >= 1).Select(g => (name: g.Key, n: g.Count(), cpu: g.Average(x => x.CpuBound), gpu: g.Average(x => x.GpuBound))).ToList();
            if (bySrv.Count >= 2 && bySrv.Any(x => x.cpu >= 60) && bySrv.Any(x => x.gpu >= 60))
                foreach (var s in bySrv.Where(x => x.cpu >= 60 || x.gpu >= 60))
                    f.Add(new Finding("INFO", "คอขวด", $"{s.name}: ติด{(s.cpu >= 60 ? $" CPU {s.cpu:0}%" : $"การ์ดจอ {s.gpu:0}%")} ของเฟรม ({s.n} ครั้ง) — ตั้งกราฟิกแยกให้เซิร์ฟเวอร์นี้ได้ (เซิร์ฟเวอร์ของฉัน)", s.cpu >= 60 ? CpuFix : GpuFix));
            return f;
        }

        private static string ShortDriver(string d) => string.Join(" + ", (d ?? "").Split('|').Select(x => { int i = x.IndexOf('='); return i < 0 ? x : x.Substring(i + 1); }).Where(x => x != ""));

        public static List<Finding> Findings(List<Point> pts)
        {
            var f = new List<Finding>();
            if (pts.Count == 0)
            {
                f.Add(new Finding("INFO", "ประวัติ FPS", "ยังไม่มีประวัติ FPS จากการเล่นจริง", Requirements()));
                return f;
            }
            // ---- ภาพรวมล่าสุด
            var recent = pts.Skip(Math.Max(0, pts.Count - 5)).ToList();
            string hitch = recent.Any(x => x.HitchPerMin >= 0) ? $" · กระตุก {recent.Where(x => x.HitchPerMin >= 0).Average(x => x.HitchPerMin):0.0} ครั้ง/นาที" : "";
            f.Add(new Finding("INFO", "ภาพรวม", $"{recent.Count} ครั้งที่เล่นล่าสุด: FPS เฉลี่ย {recent.Average(x => x.Avg):0} · 1% low {recent.Average(x => x.Low1):0}{hitch} (เก็บไว้ทั้งหมด {pts.Count} ครั้ง)"));
            if (pts.Count >= 4)
            {
                var after = pts.Skip(Math.Max(0, pts.Count - 3)).ToList();
                var before = pts.Take(pts.Count - after.Count).Reverse().Take(5).ToList();
                var c = Compare(before, after);
                double d = Pct(c.before, c.after);
                if (c.nb > 0 && Math.Abs(d) >= 8)
                    f.Add(new Finding(d < 0 ? "WARN" : "OK", "แนวโน้ม", $"FPS 3 ครั้งล่าสุด {(d < 0 ? "ลดลง" : "เพิ่มขึ้น")} {Math.Abs(d):0}% ({c.before:0} → {c.after:0}){(c.sameServer ? " — เทียบเซิร์ฟเวอร์เดียวกัน" : " — คนละเซิร์ฟเวอร์กัน ตัวเลขอาจไม่ตรงนัก")}",
                        d < 0 ? "ดูรายการ driver / tweak ที่เปลี่ยนด้านล่าง, ล้าง cache FiveM, ตรวจความร้อน (สุขภาพเครื่อง)" : ""));
            }
            // ---- คอขวด: ติด CPU หรือการ์ดจอ (บอกว่าควรลดค่ากราฟิกตัวไหน)
            f.AddRange(BoundFindings(pts));
            // ---- แยกเซิร์ฟเวอร์
            var bySrv = pts.GroupBy(Srv).Select(g => (name: g.Key, n: g.Count(), avg: g.Average(x => x.Avg), low: g.Average(x => x.Low1))).OrderByDescending(x => x.n).Take(6).ToList();
            if (bySrv.Count >= 2)
            {
                foreach (var s in bySrv) f.Add(new Finding("INFO", "แยกเซิร์ฟเวอร์", $"{s.name}: FPS เฉลี่ย {s.avg:0} · 1% low {s.low:0} ({s.n} ครั้ง)"));
                var withN = bySrv.Where(x => x.n >= 2).ToList();
                if (withN.Count >= 2 && withN.Max(x => x.avg) >= withN.Min(x => x.avg) * 1.4)
                {
                    var lo = withN.OrderBy(x => x.avg).First();
                    f.Add(new Finding("WARN", "แยกเซิร์ฟเวอร์", $"{lo.name} FPS ต่ำกว่าเซิร์ฟเวอร์อื่นชัดเจน ({lo.avg:0} vs สูงสุด {withN.Max(x => x.avg):0}) — เครื่องเดียวกัน ต่างกันที่เซิร์ฟเวอร์",
                        "เซิร์ฟเวอร์นี้มี MLO/รถ addon/สคริปต์หนัก: ตั้งกราฟิกแยกให้เซิร์ฟเวอร์นี้ (เซิร์ฟเวอร์ของฉัน) หรือดูว่าสคริปต์ไหนกิน FPS (profiler)"));
                }
            }
            // ---- ก่อน/หลังเปลี่ยน driver การ์ดจอ
            int shown = 0;
            for (int i = pts.Count - 1; i > 0 && shown < 2; i--)
            {
                if (pts[i].Driver == "" || pts[i - 1].Driver == "" || pts[i].Driver == pts[i - 1].Driver) continue;
                string nd = pts[i].Driver, od = pts[i - 1].Driver;
                var after = pts.Skip(i).TakeWhile(x => x.Driver == nd || x.Driver == "").Take(3).ToList();
                var before = pts.Take(i).Reverse().TakeWhile(x => x.Driver == od || x.Driver == "").Take(3).ToList();
                var c = Compare(before, after);
                double d = Pct(c.before, c.after);
                shown++;
                string lvl = d <= -7 ? "WARN" : d >= 7 ? "OK" : "INFO";
                f.Add(new Finding(lvl, "driver", $"เปลี่ยน driver การ์ดจอ {pts[i].Time:d MMM} ({ShortDriver(od)} → {ShortDriver(nd)}): FPS {c.before:0} → {c.after:0} ({d:+0;-0;0}%)" + (c.sameServer ? "" : " — คนละเซิร์ฟเวอร์ เทียบได้คร่าว ๆ"),
                    d <= -7 ? "driver ใหม่อาจช้ากว่า — ลองล้าง shader cache (sys.temp) + cache FiveM ก่อน ถ้ายังช้าให้ถอยกลับ driver เดิมด้วย DDU" : ""));
            }
            // ---- ก่อน/หลังเปลี่ยนชุด tweak
            shown = 0;
            for (int i = pts.Count - 1; i > 0 && shown < 2; i--)
            {
                if (pts[i].TweakSig == null || pts[i - 1].TweakSig == null || pts[i].TweakSig == pts[i - 1].TweakSig) continue;
                string ns = pts[i].TweakSig, os = pts[i - 1].TweakSig;
                var after = pts.Skip(i).TakeWhile(x => x.TweakSig == ns).Take(3).ToList();
                var before = pts.Take(i).Reverse().TakeWhile(x => x.TweakSig == os).Take(3).ToList();
                var c = Compare(before, after);
                double d = Pct(c.before, c.after);
                var added = pts[i].Tweaks.Except(pts[i - 1].Tweaks).ToList();
                var removed = pts[i - 1].Tweaks.Except(pts[i].Tweaks).ToList();
                string Names(List<string> ids) => string.Join(", ", ids.Take(4).Select(id => Engine.Get(id)?.Name ?? id)) + (ids.Count > 4 ? $" และอีก {ids.Count - 4}" : "");
                string what = (added.Count > 0 ? "เพิ่ม " + Names(added) : "") + (added.Count > 0 && removed.Count > 0 ? " · " : "") + (removed.Count > 0 ? "เอาออก " + Names(removed) : "");
                shown++;
                string lvl = d <= -7 ? "WARN" : d >= 7 ? "OK" : "INFO";
                f.Add(new Finding(lvl, "tweak", $"ชุด tweak เปลี่ยน {pts[i].Time:d MMM} ({what}): FPS {c.before:0} → {c.after:0} ({d:+0;-0;0}%)" + (c.sameServer ? "" : " — คนละเซิร์ฟเวอร์ เทียบได้คร่าว ๆ"),
                    d <= -7 ? "ลองย้อน tweak ที่เพิ่งเพิ่มทีละตัว (ปิดสวิตช์) หรือใช้ A/B test เพื่อยืนยัน" : d >= 7 ? "" : "ต่างกันน้อย — อยู่ในช่วงที่ FPS แกว่งเองได้"));
            }
            return f;
        }
    }

    /// <summary>แนะนำค่าจำกัด FPS: ตาม refresh rate ของจอ + FPS ที่เครื่องทำได้จริงจากประวัติการเล่น</summary>
    public static class FpsCap
    {
        public static (int cap, string why) Suggest()
        {
            int hz = 0;
            try { hz = Display.Screens().Select(s => s.Hz).DefaultIfEmpty(0).Max(); } catch { }
            var pts = FpsHistory.Points().ToList();
            var recent = pts.Skip(Math.Max(0, pts.Count - 5)).Select(x => x.Avg).OrderBy(x => x).ToList();
            double typical = recent.Count == 0 ? 0 : recent[recent.Count / 2];   // median
            int Below(double fps) => Math.Max(30, (int)(Math.Floor(fps * 0.9 / 5) * 5));
            if (hz >= 100)
            {
                int target = hz - 3;
                if (typical > 0 && typical < target)
                    return (Below(typical), $"เครื่องนี้เล่นได้เฉลี่ย ~{typical:0} FPS (ต่ำกว่าจอ {hz} Hz) — จำกัดไว้ต่ำกว่าค่าเฉลี่ยเล็กน้อย ทำให้ FPS ไม่แกว่งขึ้นลง เฟรมนิ่งขึ้น");
                return (target, $"จอ {hz} Hz — ตั้งต่ำกว่า refresh rate 3 FPS ({target}) ทำให้ frame time นิ่งและ input lag ต่ำ (ดีที่สุดเมื่อเปิด G-Sync/FreeSync)" + (typical > 0 ? $" · เครื่องนี้ทำได้เฉลี่ย ~{typical:0}" : ""));
            }
            if (hz > 0)
            {
                if (typical > 0 && typical < hz * 0.95)
                    return (Below(typical), $"เครื่องนี้เล่นได้เฉลี่ย ~{typical:0} FPS (ต่ำกว่าจอ {hz} Hz) — จำกัดไว้ต่ำกว่าค่าเฉลี่ยเล็กน้อยให้เฟรมนิ่ง");
                return (hz, $"จอ {hz} Hz แสดงได้สูงสุด {hz} FPS — เกินกว่านี้มองไม่เห็นแต่การ์ดจอร้อนขึ้น จำกัดไว้ที่ {hz}");
            }
            if (typical > 0) return (Below(typical), $"เครื่องนี้เล่นได้เฉลี่ย ~{typical:0} FPS — จำกัดไว้ต่ำกว่าค่าเฉลี่ยเล็กน้อยให้เฟรมนิ่ง");
            return (0, "อ่าน refresh rate ของจอไม่ได้ และยังไม่มีประวัติ FPS — ใส่ค่าเอง (เช่น refresh rate ของจอ - 3)");
        }

        /// <summary>วิธีจำกัด FPS เองสำหรับการ์ดที่โปรแกรมตั้งให้ไม่ได้</summary>
        public static string ManualSteps(int cap)
        {
            string v = cap > 0 ? cap.ToString(Fmo.IC) : "ค่าที่ต้องการ";
            string gpu = (Fmo.Win?.Gpu ?? "").ToUpperInvariant();
            if (gpu.Contains("RADEON") || gpu.Contains("AMD"))
                return $"AMD: เปิด AMD Software > Gaming > Games > เลือก FiveM (หรือ Global Graphics) > เปิด Radeon Chill แล้วตั้ง Min = Max = {v} (หรือ Frame Rate Target Control = {v}) · เปิด Radeon Anti-Lag";
            if (gpu.Contains("INTEL") || gpu.Contains("ARC"))
                return $"Intel: เปิด Intel Graphics Software / Arc Control > Graphics > Frame Rate Limiter = {v}";
            return $"ใช้ RivaTuner Statistics Server (มากับ MSI Afterburner): เพิ่ม FiveM_*GTAProcess.exe แล้วตั้ง Framerate limit = {v}";
        }
    }
}
