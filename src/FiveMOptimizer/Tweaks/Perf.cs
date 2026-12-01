using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using FiveMOptimizer.Core;

namespace FiveMOptimizer.Tweaks
{
    /// <summary>ผลวิเคราะห์ frame time ของการวัด 1 รอบ</summary>
    public sealed class FrameAnalysis
    {
        public string Csv;
        public int Frames;
        public double Seconds, AvgFps, Low1Fps, Low01Fps, AvgMs, MedianMs, MaxMs, StdMs;
        public int Spikes;                 // จำนวน hitch (รวม spike ที่ห่างกัน < 0.25 วิ เป็นครั้งเดียว)
        public double SpikesPerMin;
        public string Pattern = "none";    // none / few / periodic / clustered / random
        public double PeriodSec;
        public double GpuBusyRatio = -1;   // median GPUBusy / median frame time (PresentMon 2)
        public string Bound = "";          // GPU / CPU / Mixed / ""
        public List<double> ChunkFps = new List<double>();   // FPS เฉลี่ยทุก 10 วินาที
        public double[] FrameTimes = new double[0];
    }

    /// <summary>สถิติ: ค่าเฉลี่ย / ช่วงความเชื่อมั่น 95% / Welch t-test</summary>
    public static class Stat
    {
        public static double Mean(IList<double> x) => x.Count == 0 ? 0 : x.Average();
        public static double Var(IList<double> x) { if (x.Count < 2) return 0; double m = Mean(x); return x.Sum(v => (v - m) * (v - m)) / (x.Count - 1); }
        public static double Median(IList<double> x) { if (x.Count == 0) return 0; var s = x.OrderBy(v => v).ToArray(); int n = s.Length; return n % 2 == 1 ? s[n / 2] : (s[n / 2 - 1] + s[n / 2]) / 2; }

        private static readonly double[] T95 = { 0, 12.706, 4.303, 3.182, 2.776, 2.571, 2.447, 2.365, 2.306, 2.262, 2.228, 2.201, 2.179, 2.160, 2.145, 2.131, 2.120, 2.110, 2.101, 2.093, 2.086, 2.080, 2.074, 2.069, 2.064, 2.060, 2.056, 2.052, 2.048, 2.045, 2.042 };
        public static double TCrit(double df) { int d = (int)Math.Floor(df); if (d < 1) d = 1; return d < T95.Length ? T95[d] : 1.96; }

        /// <summary>ครึ่งความกว้างของช่วงความเชื่อมั่น 95% ของค่าเฉลี่ย</summary>
        public static double Ci95(IList<double> x) => x.Count < 2 ? 0 : TCrit(x.Count - 1) * Math.Sqrt(Var(x) / x.Count);

        public sealed class Diff { public double A, B, Delta, Pct, Ci; public bool Significant, Enough; }

        /// <summary>B - A พร้อมช่วงความเชื่อมั่น 95% (Welch) — Significant = ช่วงไม่คร่อม 0</summary>
        public static Diff Compare(IList<double> a, IList<double> b)
        {
            var d = new Diff { A = Mean(a), B = Mean(b) };
            d.Delta = d.B - d.A;
            d.Pct = d.A == 0 ? 0 : d.Delta / d.A * 100;
            d.Enough = a.Count >= 2 && b.Count >= 2;
            if (!d.Enough) return d;
            double va = Var(a) / a.Count, vb = Var(b) / b.Count, se = Math.Sqrt(va + vb);
            if (se == 0) { d.Significant = d.Delta != 0; return d; }
            double df = (va + vb) * (va + vb) / (va * va / (a.Count - 1) + vb * vb / (b.Count - 1));
            d.Ci = TCrit(df) * se;
            d.Significant = Math.Abs(d.Delta) > d.Ci;
            return d;
        }

        public static string Signed(double v, string fmt = "0.0") => (v >= 0 ? "+" : "") + v.ToString(fmt, Fmo.IC);
    }

    /// <summary>วัด FPS หลายรอบ + วิเคราะห์ stutter + A/B test ทีละ tweak</summary>
    public static class Perf
    {
        public static string BenchDir => Tools.BenchDir;
        private static string HistoryFile => Path.Combine(BenchDir, "history.json");
        private static string AbFile => Path.Combine(BenchDir, "abtests.json");

        // ================================================================ วิเคราะห์ CSV
        private static int Col(List<string> head, params string[] names)
        {
            foreach (var n in names) { int i = head.FindIndex(h => h.Equals(n, StringComparison.OrdinalIgnoreCase)); if (i >= 0) return i; }
            return -1;
        }

        public static FrameAnalysis Analyze(string csv)
        {
            string[] lines;
            using (var fs = new FileStream(csv, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            using (var r = new StreamReader(fs)) lines = r.ReadToEnd().Split(new[] { "\r\n", "\n" }, StringSplitOptions.RemoveEmptyEntries);
            if (lines.Length < 2) throw new FmoException("ไม่มีข้อมูลเฟรม (เกมอาจไม่ได้อยู่หน้าจอระหว่างวัด)");
            var head = lines[0].Split(',').Select(x => x.Trim().Trim('"')).ToList();
            int col = Col(head, "MsBetweenPresents", "FrameTime", "MsBetweenDisplayChange");
            if (col < 0) throw new FmoException("ไม่รู้จักรูปแบบ CSV (columns: " + string.Join(", ", head) + ")");
            int gcol = Col(head, "GPUBusy", "MsGPUBusy", "msGPUActive", "MsGPUActive");
            var ft = new List<double>(); var gb = new List<double>();
            foreach (var l in lines.Skip(1))
            {
                var parts = l.Split(',');
                if (parts.Length <= col || !double.TryParse(parts[col], NumberStyles.Float, CultureInfo.InvariantCulture, out double v) || v <= 0 || v >= 1000) continue;
                ft.Add(v);
                if (gcol >= 0 && parts.Length > gcol && double.TryParse(parts[gcol], NumberStyles.Float, CultureInfo.InvariantCulture, out double g) && g >= 0 && g < 1000) gb.Add(g);
            }
            if (ft.Count < 30) throw new FmoException($"เฟรมน้อยเกินไป ({ft.Count}) — เกมต้องอยู่หน้าจอระหว่างวัด");

            var a = new FrameAnalysis { Csv = csv, Frames = ft.Count, FrameTimes = ft.ToArray() };
            var sorted = ft.OrderBy(x => x).ToArray();
            double Worst(double frac) { int start = Math.Min((int)Math.Floor((1 - frac) * sorted.Length), sorted.Length - 1); return sorted.Skip(start).Average(); }
            double avg = ft.Average();
            a.Seconds = ft.Sum() / 1000;
            a.AvgFps = Math.Round(1000 / avg, 1);
            a.Low1Fps = Math.Round(1000 / Worst(0.01), 1);
            a.Low01Fps = Math.Round(1000 / Worst(0.001), 1);
            a.AvgMs = Math.Round(avg, 2);
            a.MedianMs = Math.Round(Stat.Median(ft), 2);
            a.MaxMs = Math.Round(sorted[sorted.Length - 1], 1);
            a.StdMs = Math.Round(Math.Sqrt(Stat.Var(ft)), 2);

            // ---- FPS ราย 10 วินาที (ใช้เป็น sample เมื่อวัดรอบเดียว)
            double acc = 0; int nf = 0;
            foreach (var v in ft)
            {
                acc += v; nf++;
                if (acc >= 10000) { a.ChunkFps.Add(nf * 1000.0 / acc); acc = 0; nf = 0; }
            }

            // ---- hitch: เฟรมที่นานกว่า median 2.5 เท่า และนานกว่า median อย่างน้อย 8 ms
            double med = a.MedianMs, t = 0, lastEvent = -10;
            var events = new List<double>();
            foreach (var v in ft)
            {
                t += v / 1000;
                if (v > med * 2.5 && v > med + 8)
                {
                    if (t - lastEvent >= 0.25) events.Add(t);
                    lastEvent = t;
                }
            }
            a.Spikes = events.Count;
            a.SpikesPerMin = a.Seconds > 0 ? Math.Round(events.Count / (a.Seconds / 60), 1) : 0;
            if (events.Count == 0) a.Pattern = "none";
            else if (events.Count < 4) a.Pattern = "few";
            else
            {
                var iv = events.Zip(events.Skip(1), (x, y) => y - x).ToList();
                double m = Stat.Mean(iv), cv = m > 0 ? Math.Sqrt(Stat.Var(iv)) / m : 9;
                // กระจุก: 10% ของช่วงเวลา (ช่อง 1 วิ) มี hitch >= 60%
                var bins = events.GroupBy(e => (int)e).Select(g => g.Count()).OrderByDescending(c => c).ToList();
                int topN = Math.Max(1, (int)Math.Ceiling(a.Seconds * 0.1));
                double topShare = bins.Take(topN).Sum() / (double)events.Count;
                if (cv < 0.3 && m >= 0.5) { a.Pattern = "periodic"; a.PeriodSec = Math.Round(m, 2); }
                else if (topShare >= 0.6) a.Pattern = "clustered";
                else a.Pattern = "random";
            }

            // ---- CPU-bound / GPU-bound จาก GPUBusy
            if (gb.Count >= ft.Count / 2 && gb.Count > 30)
            {
                a.GpuBusyRatio = Math.Round(Stat.Median(gb) / Math.Max(0.01, med), 2);
                a.Bound = a.GpuBusyRatio >= 0.9 ? "GPU" : a.GpuBusyRatio <= 0.7 ? "CPU" : "Mixed";
            }
            return a;
        }

        public static string PatternText(FrameAnalysis a)
        {
            switch (a.Pattern)
            {
                case "none": return "ไม่พบอาการกระตุก";
                case "few": return $"กระตุก {a.Spikes} ครั้ง (น้อย)";
                case "periodic": return $"กระตุกเป็นจังหวะทุก ~{a.PeriodSec.ToString("0.0", Fmo.IC)} วินาที";
                case "clustered": return "กระตุกเป็นช่วง ๆ (กระจุกตัว)";
                default: return "กระตุกกระจายตลอดการวัด";
            }
        }

        // ================================================================ วัด 1 รอบ (PresentMon)
        private static string CaptureOnce(string pm, string pname, int seconds, string label, Func<bool> cancel)
        {
            Directory.CreateDirectory(BenchDir);
            string ts = DateTime.Now.ToString("yyyyMMdd_HHmmss", Fmo.IC);
            string safe = Regex.Replace(label ?? "test", @"[^\w\-]", "_");
            string csv = Path.Combine(BenchDir, $"{ts}_{safe}.csv");
            string args = Native.JoinArgs("--process_name", pname, "--output_file", csv, "--timed", seconds.ToString(Fmo.IC), "--terminate_after_timed", "--stop_existing_session", "--session_name", "5MOptimizer", "--no_console_stats");
            var psi = new ProcessStartInfo(pm, args) { UseShellExecute = false, CreateNoWindow = true };
            Process p;
            // ล็อกไฟล์ก่อนตรวจลายเซ็นจน process เริ่ม (กันสลับไฟล์ระหว่างตรวจกับรัน — เหมือน Tools.Benchmark)
            using (Tools.LockForExec(pm))
            {
                if (!Tools.IsIntelSigned(pm)) throw new FmoException("PresentMon.exe ลายเซ็นไม่ถูกต้อง — ไม่รัน");
                p = Process.Start(psi);
            }
            using (p)
            {
                var t0 = DateTime.Now;
                while (!p.WaitForExit(250))
                {
                    if ((DateTime.Now - t0).TotalSeconds > seconds + 30) { try { p.Kill(); } catch { } throw new FmoException("PresentMon ค้างเกินเวลา — ไม่ใช้ผลรอบนี้"); }
                    if (cancel != null && cancel()) { try { p.Kill(); } catch { } throw new FmoException("ยกเลิกการวัด — ไม่บันทึกผล"); }
                }
                if (!File.Exists(csv)) throw new FmoException($"PresentMon ไม่ได้สร้างไฟล์ผลลัพธ์ (exit {(p.HasExited ? p.ExitCode : -1)})");
            }
            return csv;
        }

        private static (string pname, int pid) Game()
        {
            var game = FiveM.GameProcesses();
            if (game.Count == 0) throw new FmoException("FiveM ยังไม่ได้เปิด — เข้าเซิร์ฟ ยืนจุดเดิม แล้วกดวัด");
            var r = (game[0].ProcessName + ".exe", game[0].Id);
            foreach (var g in game) g.Dispose();
            return r;
        }

        private static bool Sleep(int seconds, Func<bool> cancel)
        {
            for (int i = 0; i < seconds * 4; i++) { if (cancel != null && cancel()) return false; Thread.Sleep(250); }
            return true;
        }

        /// <summary>tweak ที่ใช้อยู่ตอนนี้ (ใช้ params ที่ apply ล่าสุดถ้ามี)</summary>
        public static List<string> ActiveTweaks()
        {
            var applied = Drift.Load();
            var list = new List<string>();
            foreach (var t in Catalog.All)
            {
                if (t.Category == "Booster") continue;
                JObj p = applied.Obj(t.Id)?.Obj("params");
                string st = Engine.State(t, Engine.MergeParams(t, p));
                if (st == Engine.StOn) list.Add(t.Id);
            }
            return list;
        }

        // ================================================================ ชุดการวัด (หลายรอบ)
        public sealed class Series
        {
            public string Label;
            public List<FrameAnalysis> Runs = new List<FrameAnalysis>();
            public List<double> Samples = new List<double>();   // FPS ต่อรอบ (หรือราย 10 วิถ้าวัดรอบเดียว)
            public bool ChunkSamples;
            public double Mean, Ci;
            public MonSummary Mon;
            public List<string> Tweaks = new List<string>();
            public JObj Record;
            public Stat.Diff VsPrev; public string PrevLabel;
        }

        public static Series Benchmark(int runs, int seconds, string label, Func<string, bool> confirm, Func<bool> cancel = null, bool tagTweaks = true, bool monitor = true, bool save = true)
        {
            runs = Math.Max(1, Math.Min(10, runs));
            string pm = Tools.EnsurePresentMon(confirm);
            var (pname, pid) = Game();
            var s = new Series { Label = label };
            if (tagTweaks)
            {
                try { s.Tweaks = ActiveTweaks(); } catch (Exception e) { Fmo.Log("อ่านสถานะ tweak ไม่ได้: " + e.Message, LogLevel.WARN); }
            }
            Fmo.Log($"วัด FPS {runs} รอบ × {seconds} วินาที ({pname}) — สลับไปที่เกม ยืน/ขับเส้นทางเดิมทุกรอบ", LogLevel.HEAD);
            using (var mon = monitor ? new Sampler(pid) : null)
            {
                mon?.Start();
                for (int i = 0; i < runs; i++)
                {
                    if (i > 0 && !Sleep(3, cancel)) throw new FmoException("ยกเลิกการวัด");
                    Fmo.Log($"  รอบ {i + 1}/{runs} ...");
                    string csv = CaptureOnce(pm, pname, seconds, label, cancel);
                    var a = Analyze(csv);
                    s.Runs.Add(a);
                    Fmo.Log($"  รอบ {i + 1}: {a.AvgFps} FPS | 1% low {a.Low1Fps} | 0.1% low {a.Low01Fps} | hitch {a.Spikes} ครั้ง");
                }
                if (mon != null) s.Mon = mon.Stop();
            }
            if (s.Runs.Count >= 2) s.Samples = s.Runs.Select(r => r.AvgFps).ToList();
            else { s.Samples = s.Runs[0].ChunkFps.Count >= 2 ? s.Runs[0].ChunkFps : new List<double> { s.Runs[0].AvgFps }; s.ChunkSamples = true; }
            s.Mean = Math.Round(s.Runs.Average(r => r.AvgFps), 1);
            s.Ci = Math.Round(Stat.Ci95(s.Samples), 1);

            var hist = History();
            JObj prev = hist.LastOrDefault();
            if (prev != null)
            {
                var ps = (prev["FpsSamples"] as List<object> ?? new List<object>()).Select(x => Json.Num(x, double.NaN)).Where(x => !double.IsNaN(x)).ToList();
                if (ps.Count == 0) ps.Add(Json.Num(prev["AvgFps"]));
                s.VsPrev = Stat.Compare(ps, s.Samples);
                s.PrevLabel = prev.Str("Label");
            }
            s.Record = ToRecord(s, seconds, pname);
            if (save) { hist.Add(s.Record); Json.WriteFile(HistoryFile, hist); }
            foreach (var f in Findings(s)) Fmo.Log($"  [{f.Level}] {f.Area}: {f.Message}{(f.Fix != "" ? "  → " + f.Fix : "")}", f.Level == "BAD" ? LogLevel.ERR : f.Level == "WARN" ? LogLevel.WARN : LogLevel.OK);
            return s;
        }

        private static JObj ToRecord(Series s, int seconds, string pname)
        {
            double Avg(Func<FrameAnalysis, double> f) => Math.Round(s.Runs.Average(f), 1);
            var worst = s.Runs.OrderByDescending(r => r.SpikesPerMin).First();
            var rec = new JObj
            {
                ["Time"] = DateTime.Now.ToString("s", Fmo.IC), ["Label"] = s.Label, ["Seconds"] = (long)seconds, ["Runs"] = (long)s.Runs.Count, ["Process"] = pname,
                ["AvgFps"] = s.Mean, ["Ci95"] = s.Ci, ["Low1Fps"] = Avg(r => r.Low1Fps), ["Low01Fps"] = Avg(r => r.Low01Fps), ["AvgMs"] = Math.Round(s.Runs.Average(r => r.AvgMs), 2),
                ["MaxMs"] = s.Runs.Max(r => r.MaxMs), ["Frames"] = (long)s.Runs.Sum(r => r.Frames),
                ["SpikesPerMin"] = Avg(r => r.SpikesPerMin), ["Pattern"] = worst.Pattern, ["PeriodSec"] = worst.PeriodSec,
                ["Bound"] = s.Runs[0].Bound, ["GpuBusyRatio"] = s.Runs[0].GpuBusyRatio,
                ["FpsSamples"] = s.Samples.Select(x => (object)Math.Round(x, 2)).ToList(),
                ["Tweaks"] = s.Tweaks.Cast<object>().ToList(),
                ["Csv"] = s.Runs[0].Csv, ["CsvAll"] = s.Runs.Select(r => (object)r.Csv).ToList()
            };
            if (s.Mon != null) rec["Monitor"] = s.Mon.ToJObj();
            return rec;
        }

        public static List<JObj> History() => Tools.History();

        /// <summary>แปลผลการวัดเป็นภาษาคน</summary>
        public static List<Finding> Findings(Series s)
        {
            var f = new List<Finding>();
            var r0 = s.Runs[0];
            string ci = s.Ci > 0 ? $" ±{s.Ci.ToString("0.0", Fmo.IC)}" : "";
            f.Add(new Finding("OK", "FPS", $"[{s.Label}] เฉลี่ย {s.Mean}{ci} FPS ({s.Runs.Count} รอบ) | 1% low {Math.Round(s.Runs.Average(r => r.Low1Fps), 1)} | 0.1% low {Math.Round(s.Runs.Average(r => r.Low01Fps), 1)} | frame time {Math.Round(s.Runs.Average(r => r.AvgMs), 2)} ms (สูงสุด {s.Runs.Max(r => r.MaxMs)} ms)",
                s.ChunkSamples ? "วัดรอบเดียว: ช่วงความคลาดเคลื่อนคิดจาก FPS ราย 10 วินาที — วัด 3 รอบขึ้นไปจะแม่นกว่า" : ""));
            if (s.Runs.Count >= 2 && s.Mean > 0 && s.Ci / s.Mean > 0.05)
                f.Add(new Finding("WARN", "FPS", $"ผลแต่ละรอบต่างกันมาก (±{(s.Ci / s.Mean * 100).ToString("0", Fmo.IC)}%)", "ยืน/ขับเส้นทางเดิมทุกรอบ ปิดโปรแกรมอื่น และอย่าวัดตอนเพิ่งเข้าเซิร์ฟ (texture ยังโหลดไม่เสร็จ)"));

            if (s.VsPrev != null)
            {
                var d = s.VsPrev;
                if (!d.Enough) f.Add(new Finding("INFO", "เทียบ", $"เทียบกับ [{s.PrevLabel}]: {Stat.Signed(d.Pct)}% (ข้อมูลน้อยเกินไปที่จะบอกว่าต่างจริงไหม)"));
                else if (!d.Significant) f.Add(new Finding("INFO", "เทียบ", $"เทียบกับ [{s.PrevLabel}]: {Stat.Signed(d.Delta)} FPS ({Stat.Signed(d.Pct)}%) — ไม่มีผลชัดเจน (อยู่ในช่วงที่เกมแกว่งเอง ±{d.Ci.ToString("0.0", Fmo.IC)})"));
                else f.Add(new Finding(d.Delta > 0 ? "OK" : "WARN", "เทียบ", $"เทียบกับ [{s.PrevLabel}]: {Stat.Signed(d.Delta)} FPS ({Stat.Signed(d.Pct)}%) — {(d.Delta > 0 ? "ดีขึ้นจริง" : "แย่ลงจริง")} (เกินช่วงแกว่ง ±{d.Ci.ToString("0.0", Fmo.IC)})"));
            }

            var worst = s.Runs.OrderByDescending(r => r.SpikesPerMin).First();
            double spm = s.Runs.Average(r => r.SpikesPerMin);
            string lvl = spm >= 10 ? "BAD" : spm >= 3 ? "WARN" : "OK";
            string fix = "";
            if (worst.Pattern == "periodic") fix = "กระตุกเป็นจังหวะมักมาจากโปรแกรม/driver ที่ทำงานเป็นรอบ: ปิด RGB/monitoring software, ดู 'ตรวจเครื่อง' ส่วน DPC, ลองถอด USB ที่ไม่ใช้ และปิด Wi-Fi scan (ใช้สาย LAN)";
            else if (worst.Pattern == "clustered") fix = "กระตุกเป็นช่วงมักเกิดตอนโหลด texture/พื้นที่ใหม่: ดู VRAM ด้านล่าง, ใช้กราฟิก Auto (ตาม VRAM), ย้ายเกมไป SSD, เปิด fivem.defender";
            else if (worst.Pattern == "random" && spm >= 3) fix = "กระตุกกระจาย: ลองปิด overlay (Discord/Steam/NVIDIA), เปิด booster.memory และดู CPU/GPU-bound ด้านล่าง";
            f.Add(new Finding(lvl, "Stutter", $"{PatternText(worst)} — เฉลี่ย {spm.ToString("0.0", Fmo.IC)} ครั้ง/นาที (frame time แกว่ง SD {Math.Round(s.Runs.Average(r => r.StdMs), 1)} ms)", fix));

            string bound = r0.Bound;
            double gpuUtil = s.Mon?.GpuUtilAvg ?? -1;
            if (bound == "" && gpuUtil >= 0) bound = gpuUtil >= 95 ? "GPU" : gpuUtil <= 75 ? "CPU" : "Mixed";
            string src = r0.GpuBusyRatio >= 0 ? $"GPUBusy/frame = {r0.GpuBusyRatio.ToString("0.00", Fmo.IC)}" : gpuUtil >= 0 ? $"GPU ใช้งาน {gpuUtil:0}%" : "";
            if (bound == "GPU") f.Add(new Finding("INFO", "คอขวด", $"GPU-bound ({src}) — การ์ดจอทำงานเต็ม", "ลดกราฟิกที่กิน GPU: ความละเอียด/MSAA/Shadow/Reflection/Grass (ใช้ profile Competitive หรือ Auto) — tweak ฝั่ง Windows จะช่วยได้น้อย"));
            else if (bound == "CPU") f.Add(new Finding("INFO", "คอขวด", $"CPU-bound ({src}) — การ์ดจอรอ CPU", "ลด LodScale/PedLodBias/VehicleLodBias/Population, ปิดโปรแกรมเบื้องหลัง, เปิด power.plan + booster.live, ตรวจ RAM dual channel/XMP"));
            else if (bound == "Mixed") f.Add(new Finding("INFO", "คอขวด", $"ผสม CPU/GPU ({src})"));
            if (s.Mon != null) f.AddRange(s.Mon.Findings());
            return f;
        }

        // ================================================================ A/B test ทีละ tweak
        /// <summary>tweak ที่มีผลทันทีกับเกมที่กำลังเปิดอยู่ (ไม่ต้องรีสตาร์ท/เปิดเกมใหม่) และย้อนกลับได้</summary>
        public static readonly string[] AbTweaks = { "power.plan", "game.prioritysep", "game.gamemode", "fivem.defender", "sys.visual", "sys.notifications", "booster.live" };

        public sealed class AbResult
        {
            public string Id, Name;
            public List<double> OffFps = new List<double>(), OnFps = new List<double>(), OffLow = new List<double>(), OnLow = new List<double>(), OffSpm = new List<double>(), OnSpm = new List<double>();
            public Stat.Diff Fps, Low;
            public string Verdict;
        }

        public static AbResult AbTest(string id, int rounds, int seconds, Func<string, bool> confirm, Func<bool> cancel = null)
        {
            var t = Engine.Get(id) ?? throw new FmoException("ไม่รู้จัก tweak: " + id);
            if (!AbTweaks.Contains(id)) throw new FmoException($"'{id}' ทดสอบ A/B ขณะเล่นไม่ได้ (ต้องรีสตาร์ท/เปิดเกมใหม่ถึงมีผล) — รองรับ: {string.Join(", ", AbTweaks)}");
            if (!t.Supported(Fmo.Win)) throw new FmoException("tweak นี้ไม่รองรับ Windows เครื่องนี้");
            rounds = Math.Max(2, Math.Min(6, rounds));
            string pm = Tools.EnsurePresentMon(confirm);
            var (pname, pid) = Game();
            var parms = Engine.MergeParams(t, Drift.Load().Obj(id)?.Obj("params"));

            // ---- สถานะเริ่มต้น + วิธีสลับ
            bool startOn; Action<bool> set; Action restore;
            if (id == "booster.live")
            {
                using (var gp = Process.GetProcessById(pid))
                {
                    var prio = gp.PriorityClass; var aff = gp.ProcessorAffinity;
                    startOn = false;
                    set = on =>
                    {
                        using (var p = Process.GetProcessById(pid))
                        {
                            if (on) Booster.SetLive(p, new P(parms).Str("Priority"), new P(parms).Str("Affinity"));
                            else { p.PriorityClass = prio; p.ProcessorAffinity = aff; }
                        }
                    };
                    restore = () => set(false);
                }
            }
            else
            {
                startOn = Engine.State(t, parms) == Engine.StOn;
                if (startOn && !Backup.List().Any(f => { try { return Backup.ReadItems(f.FullName).Any(i => i.Str("Tweak") == id); } catch { return false; } }))
                    throw new FmoException($"'{id}' เปิดอยู่แต่ไม่มี backup ของโปรแกรม (ตั้งค่าจากที่อื่น) — ย้อนกลับเพื่อทดสอบไม่ได้");
                set = on => { if (on) Engine.RunSingle(id, parms, false); else Backup.RevertTweak(id); };
                bool orig = startOn;
                restore = () => set(orig);
            }

            var res = new AbResult { Id = id, Name = t.Name };
            bool cur = startOn;
            Fmo.Log($"===== A/B test: {t.Name} [{id}] — {rounds} รอบ × 2 × {seconds} วินาที (สถานะเริ่ม: {(startOn ? "เปิด" : "ปิด")}) =====", LogLevel.HEAD);
            Fmo.Log("  อยู่ในเกม ยืน/ขับเส้นทางเดิม ห้ามสลับหน้าต่างจนจบ — โปรแกรมจะสลับค่าเองระหว่างรอบ", LogLevel.WARN);
            try
            {
                for (int r = 0; r < rounds; r++)
                {
                    // ลำดับ ABBA: ลดผลของเวลาที่ผ่านไป (เกมร้อนขึ้น / cache เต็มขึ้น)
                    var order = r % 2 == 0 ? new[] { false, true } : new[] { true, false };
                    foreach (bool want in order)
                    {
                        if (cur != want)
                        {
                            Fmo.Silent = true;
                            try { set(want); } finally { Fmo.Silent = false; }
                            cur = want;
                            Fmo.Log($"  → {(want ? "เปิด" : "ปิด")} {id} (รอ 5 วินาทีให้ค่ามีผล)");
                            if (!Sleep(5, cancel)) throw new FmoException("ยกเลิก A/B test");
                        }
                        string csv = CaptureOnce(pm, pname, seconds, $"ab_{id}_{(want ? "on" : "off")}", cancel);
                        var a = Analyze(csv);
                        (want ? res.OnFps : res.OffFps).Add(a.AvgFps);
                        (want ? res.OnLow : res.OffLow).Add(a.Low1Fps);
                        (want ? res.OnSpm : res.OffSpm).Add(a.SpikesPerMin);
                        Fmo.Log($"  รอบ {r + 1} [{(want ? "เปิด" : "ปิด")}] {a.AvgFps} FPS | 1% low {a.Low1Fps} | hitch {a.SpikesPerMin}/นาที");
                    }
                }
            }
            finally
            {
                if (cur != startOn || id == "booster.live")
                {
                    try { Fmo.Silent = true; restore(); } catch (Exception e) { Fmo.Silent = false; Fmo.Log("คืนสถานะเดิมไม่สำเร็จ: " + e.Message, LogLevel.ERR); }
                    finally { Fmo.Silent = false; }
                    Fmo.Log($"  คืนสถานะเดิมของ {id} ({(startOn ? "เปิด" : "ปิด")}) แล้ว");
                }
            }

            res.Fps = Stat.Compare(res.OffFps, res.OnFps);
            res.Low = Stat.Compare(res.OffLow, res.OnLow);
            if (res.Fps.Significant || res.Low.Significant)
            {
                bool better = (res.Fps.Significant ? res.Fps.Delta : 0) + (res.Low.Significant ? res.Low.Delta : 0) > 0;
                res.Verdict = better ? "ช่วยจริงบนเครื่องนี้ — แนะนำให้เปิด" : "ทำให้แย่ลงบนเครื่องนี้ — แนะนำให้ปิด";
            }
            else res.Verdict = "ไม่มีผลชัดเจน (ต่างกันน้อยกว่าที่เกมแกว่งเอง)";
            Fmo.Log($"ผล A/B [{id}] : FPS {Stat.Signed(res.Fps.Pct)}% (±{res.Fps.Ci.ToString("0.0", Fmo.IC)} FPS) | 1% low {Stat.Signed(res.Low.Pct)}% (±{res.Low.Ci.ToString("0.0", Fmo.IC)}) → {res.Verdict}", LogLevel.OK);

            var all = new List<JObj>();
            try { if (File.Exists(AbFile)) all = (Json.ReadFile(AbFile) as List<object> ?? new List<object>()).OfType<JObj>().ToList(); } catch { }
            all.Add(new JObj
            {
                ["Time"] = DateTime.Now.ToString("s", Fmo.IC), ["Tweak"] = id, ["Rounds"] = (long)rounds, ["Seconds"] = (long)seconds,
                ["OffFps"] = res.OffFps.Cast<object>().ToList(), ["OnFps"] = res.OnFps.Cast<object>().ToList(),
                ["OffLow1"] = res.OffLow.Cast<object>().ToList(), ["OnLow1"] = res.OnLow.Cast<object>().ToList(),
                ["FpsPct"] = Math.Round(res.Fps.Pct, 2), ["Low1Pct"] = Math.Round(res.Low.Pct, 2), ["Verdict"] = res.Verdict
            });
            Directory.CreateDirectory(BenchDir);
            Json.WriteFile(AbFile, all);
            return res;
        }

        public static List<JObj> AbHistory()
        {
            try { return File.Exists(AbFile) ? (Json.ReadFile(AbFile) as List<object> ?? new List<object>()).OfType<JObj>().ToList() : new List<JObj>(); }
            catch { return new List<JObj>(); }
        }

        public static List<Finding> AbFindings(AbResult r)
        {
            string F(IList<double> x) => string.Join(" / ", x.Select(v => v.ToString("0.0", Fmo.IC)));
            bool good = r.Verdict.StartsWith("ช่วย"), bad = r.Verdict.StartsWith("ทำให้แย่");
            return new List<Finding>
            {
                new Finding(good ? "OK" : bad ? "WARN" : "INFO", "ผล", $"{r.Name} [{r.Id}] : {r.Verdict}"),
                new Finding("INFO", "FPS", $"ปิด {F(r.OffFps)}  →  เปิด {F(r.OnFps)}  =  {Stat.Signed(r.Fps.Delta)} FPS ({Stat.Signed(r.Fps.Pct)}%, ช่วงแกว่ง ±{r.Fps.Ci.ToString("0.0", Fmo.IC)})"),
                new Finding("INFO", "1% low", $"ปิด {F(r.OffLow)}  →  เปิด {F(r.OnLow)}  =  {Stat.Signed(r.Low.Delta)} ({Stat.Signed(r.Low.Pct)}%, ช่วงแกว่ง ±{r.Low.Ci.ToString("0.0", Fmo.IC)})"),
                new Finding("INFO", "Stutter", $"hitch/นาที  ปิด {F(r.OffSpm)}  →  เปิด {F(r.OnSpm)}"),
            };
        }

        // ================================================================ กราฟ frame time (SVG สำหรับรายงาน)
        public static string FrameTimeSvg(double[] ft, int width = 1100, int height = 220)
        {
            if (ft == null || ft.Length < 2) return "";
            int n = ft.Length, step = Math.Max(1, n / width);
            var pts = new List<(double x, double y)>();
            double total = ft.Sum(), t = 0;
            // ลดจุด: เอาค่าสูงสุดของแต่ละช่วง (ไม่ให้ spike หาย)
            for (int i = 0; i < n; i += step)
            {
                double mx = 0; for (int j = i; j < Math.Min(n, i + step); j++) mx = Math.Max(mx, ft[j]);
                pts.Add((t / total, mx));
                for (int j = i; j < Math.Min(n, i + step); j++) t += ft[j];
            }
            double med = Stat.Median(ft), top = Math.Max(med * 4, Math.Min(ft.Max(), med * 10));
            var sb = new StringBuilder();
            sb.Append($"<svg viewBox='0 0 {width} {height}' width='100%' style='background:#1c1c24;border-radius:8px'>");
            foreach (double ms in new[] { med, med * 2.5 })
            {
                double y = height - ms / top * (height - 10);
                sb.Append($"<line x1='0' x2='{width}' y1='{y.ToString("0.0", Fmo.IC)}' y2='{y.ToString("0.0", Fmo.IC)}' stroke='{(ms == med ? "#3a3a48" : "#5a3030")}' stroke-dasharray='4 4'/>");
                sb.Append($"<text x='4' y='{(y - 3).ToString("0.0", Fmo.IC)}' fill='#888' font-size='11'>{ms.ToString("0.0", Fmo.IC)} ms</text>");
            }
            sb.Append("<polyline fill='none' stroke='#ff8c00' stroke-width='1' points='");
            foreach (var p in pts) sb.Append((p.x * width).ToString("0.0", Fmo.IC)).Append(',').Append((height - Math.Min(p.y, top) / top * (height - 10)).ToString("0.0", Fmo.IC)).Append(' ');
            sb.Append("'/></svg>");
            return sb.ToString();
        }
    }
}
