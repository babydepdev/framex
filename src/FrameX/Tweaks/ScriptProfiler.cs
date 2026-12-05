using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using FrameX.Core;

namespace FrameX.Tweaks
{
    /// <summary>
    /// อ่านไฟล์จากคำสั่ง <c>profiler saveJSON</c> ในคอนโซล F8 ของ FiveM แล้วจัดอันดับ resource (สคริปต์ของเซิร์ฟเวอร์) ตามเวลาที่กินต่อเฟรม
    /// ตอบว่า FPS ต่ำเพราะเครื่อง หรือเพราะสคริปต์ของเซิร์ฟเวอร์
    /// เอกสารของ FiveM ไม่ได้ระบุรูปแบบไฟล์ไว้ จึงอ่านแบบยืดหยุ่น: Chrome trace (traceEvents / array ของ event: X, B/E) และ .cpuprofile (nodes/samples)
    /// ชื่อ resource หาได้จาก url แบบ "@resource/file.lua", args.resource หรือชื่อ event แบบ "tick (resource)"
    /// </summary>
    public static class ScriptProfiler
    {
        public const string RecordCmd = "profiler record 500";
        public const string SaveCmd = "profiler saveJSON framex.json";

        public sealed class Item { public string Name; public double TotalMs, MaxMs, MsPerFrame; public long Calls; }

        public sealed class Report
        {
            public string File, Format;
            public long Events;
            public int Frames; public bool FramesFromFile;
            public double SpanMs, AvgFrameMs, ScriptMsPerFrame;
            public List<Item> Resources = new List<Item>(), TopEvents = new List<Item>();
        }

        private static readonly Regex UrlRes = new Regex(@"@([A-Za-z0-9_\-\.\[\]]{1,64})/", RegexOptions.Compiled);
        // ต้องมีข้อความนำหน้าวงเล็บ ("tick (res)") — ชื่อพิเศษของ Chrome อย่าง "(root)" / "(program)" / "(idle)" ไม่ใช่ resource
        private static readonly Regex Paren = new Regex(@"^\s*[^\s(][^(]*\(\s*@?([A-Za-z0-9_\-\.\[\]]{1,64})\s*\)\s*$", RegexOptions.Compiled);
        private static readonly Regex Prefixed = new Regex(@"^(?:resource|tick|thread|event|ref ?call|callback|script)s?\b[^:]{0,40}:\s*@?([A-Za-z0-9_\-\.\[\]]{1,64})\s*$", RegexOptions.IgnoreCase | RegexOptions.Compiled);
        private static readonly Regex FrameName = new Regex(@"^(?:frame|game ?frame|frame ?\d+|frame:.*)$", RegexOptions.IgnoreCase | RegexOptions.Compiled);
        private static readonly HashSet<string> ResKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "resource", "resourceName", "resource_name" };
        private static readonly HashSet<string> UrlKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "url", "file", "fileName", "source", "src", "script", "scriptName" };

        private static double N(object v) => Json.Num(v, 0);

        /// <summary>ชื่อ resource ของ event (null = หาไม่เจอ)</summary>
        internal static string ResourceOf(string name, JObj args)
        {
            string r = FromArgs(args, 0);
            if (r != null) return r;
            if (string.IsNullOrEmpty(name)) return null;
            var m = UrlRes.Match(name); if (m.Success) return m.Groups[1].Value;
            m = Paren.Match(name); if (m.Success) return m.Groups[1].Value;
            m = Prefixed.Match(name); if (m.Success) return m.Groups[1].Value;
            return null;
        }

        private static string FromArgs(JObj o, int depth)
        {
            if (o == null || depth > 3) return null;
            foreach (var kv in o)
            {
                if (kv.Value is string s && s != "")
                {
                    if (ResKeys.Contains(kv.Key) && Regex.IsMatch(s, @"^@?[A-Za-z0-9_\-\.\[\]]{1,64}$")) return s.TrimStart('@');
                    if (UrlKeys.Contains(kv.Key)) { var m = UrlRes.Match(s); if (m.Success) return m.Groups[1].Value; }
                }
                else if (kv.Value is JObj child) { var r = FromArgs(child, depth + 1); if (r != null) return r; }
                else if (kv.Value is List<object> l && l.Count > 0 && l[0] is JObj first) { var r = FromArgs(first, depth + 1); if (r != null) return r; }   // stackTrace[0]
            }
            return null;
        }

        /// <summary>รวมช่วงเวลาที่ซ้อนกัน (event ซ้อนใน event ของ resource เดียวกันไม่นับซ้ำ)</summary>
        private static double Union(List<(double s, double e)> iv)
        {
            if (iv.Count == 0) return 0;
            iv.Sort((a, b) => a.s.CompareTo(b.s));
            double total = 0, cs = iv[0].s, ce = iv[0].e;
            foreach (var x in iv.Skip(1))
            {
                if (x.s <= ce) { if (x.e > ce) ce = x.e; continue; }
                total += ce - cs; cs = x.s; ce = x.e;
            }
            return total + (ce - cs);
        }

        public static Report Analyze(string path, int framesHint = 500)
        {
            var fi = new FileInfo(path);
            if (!fi.Exists) throw new FmoException("ไม่พบไฟล์ " + path);
            if (fi.Length > 400L * 1024 * 1024) throw new FmoException("ไฟล์ใหญ่เกิน 400 MB — บันทึกให้สั้นลง (เช่น profiler record 300)");
            object root;
            try { root = Json.Parse(File.ReadAllText(path, Encoding.UTF8)); }
            catch (Exception e) { throw new FmoException("ไฟล์นี้ไม่ใช่ JSON ที่อ่านได้: " + e.Message); }
            var r = AnalyzeJson(root, framesHint);
            r.File = path;
            return r;
        }

        internal static Report AnalyzeJson(object root, int framesHint)
        {
            if (root is JObj o && o["nodes"] is List<object> && o["samples"] is List<object>) return FromCpuProfile(o, framesHint);
            List<object> events = root as List<object> ?? (root as JObj)?["traceEvents"] as List<object>;
            if (events == null && root is JObj o2)
            {
                // บางเวอร์ชันห่อไว้อีกชั้น: { "profile": { "traceEvents": [...] } }
                foreach (var kv in o2) if (kv.Value is JObj inner && inner["traceEvents"] is List<object> te) { events = te; break; }
            }
            if (events == null) throw new FmoException("อ่านรูปแบบไฟล์ไม่ออก (ไม่พบ traceEvents / nodes) — ไฟล์นี้อาจไม่ใช่ผลจาก profiler saveJSON");
            var r = new Report { Format = "trace events" };
            var perRes = new Dictionary<string, List<(double s, double e)>>(StringComparer.OrdinalIgnoreCase);
            var perName = new Dictionary<string, List<(double s, double e)>>(StringComparer.Ordinal);
            var stacks = new Dictionary<string, Stack<(string name, JObj args, double ts)>>();
            var frameDur = new List<double>();
            int frameMarks = 0;
            double minTs = double.MaxValue, maxTs = double.MinValue;

            void Add(string name, JObj args, double ts, double dur)
            {
                if (dur < 0 || double.IsNaN(dur)) return;
                double s = ts / 1000.0, e = (ts + dur) / 1000.0;   // µs -> ms
                if (FrameName.IsMatch(name ?? "")) { frameMarks++; if (dur > 0) frameDur.Add(dur / 1000.0); return; }
                string res = ResourceOf(name, args);
                if (res != null) { if (!perRes.TryGetValue(res, out var l)) perRes[res] = l = new List<(double, double)>(); l.Add((s, e)); }
                string key = string.IsNullOrEmpty(name) ? "(ไม่มีชื่อ)" : name.Length > 80 ? name.Substring(0, 80) : name;
                if (!perName.TryGetValue(key, out var ln)) perName[key] = ln = new List<(double, double)>();
                ln.Add((s, e));
            }

            foreach (var ev in events.OfType<JObj>())
            {
                r.Events++;
                string ph = ev.Str("ph") ?? "", name = ev.Str("name") ?? "";
                double ts = N(ev["ts"]);
                var args = ev["args"] as JObj;
                if (ev["ts"] != null) { minTs = Math.Min(minTs, ts); maxTs = Math.Max(maxTs, ts + Math.Max(0, N(ev["dur"]))); }
                string tk = ev.Str("pid") + "/" + ev.Str("tid");
                switch (ph)
                {
                    case "X": Add(name, args, ts, N(ev["dur"])); break;
                    case "B":
                        if (!stacks.TryGetValue(tk, out var st)) stacks[tk] = st = new Stack<(string, JObj, double)>();
                        st.Push((name, args, ts));
                        break;
                    case "E":
                        if (stacks.TryGetValue(tk, out var st2) && st2.Count > 0) { var b = st2.Pop(); Add(b.name, b.args ?? args, b.ts, ts - b.ts); }
                        break;
                    case "i": case "I": case "R": case "n":
                        if (FrameName.IsMatch(name)) frameMarks++;
                        break;
                }
            }
            if (r.Events == 0) throw new FmoException("ไฟล์ว่าง (ไม่มี event) — บันทึกใหม่: " + RecordCmd + " รอจนเสร็จ แล้ว " + SaveCmd);
            r.SpanMs = maxTs > minTs ? (maxTs - minTs) / 1000.0 : 0;
            Finish(r, perRes, perName, frameMarks, frameDur, framesHint);
            return r;
        }

        /// <summary>รูปแบบ .cpuprofile ของ Chrome DevTools: nodes (callFrame.url) + samples + timeDeltas</summary>
        private static Report FromCpuProfile(JObj o, int framesHint)
        {
            var r = new Report { Format = "cpuprofile" };
            var nodes = (o["nodes"] as List<object>).OfType<JObj>().ToList();
            var parent = new Dictionary<long, long>();
            var byId = new Dictionary<long, JObj>();
            foreach (var n in nodes)
            {
                long id = (long)N(n["id"]); byId[id] = n;
                foreach (var c in n["children"] as List<object> ?? new List<object>()) parent[(long)N(c)] = id;
            }
            var resOf = new Dictionary<long, string>();
            string Res(long id)
            {
                if (resOf.TryGetValue(id, out var cached)) return cached;
                string res = null; long cur = id; int guard = 0;
                while (res == null && byId.TryGetValue(cur, out var n) && guard++ < 200)
                {
                    var cf = n["callFrame"] as JObj;
                    res = ResourceOf(cf?.Str("functionName"), cf);
                    if (!parent.TryGetValue(cur, out cur)) break;
                }
                return resOf[id] = res;
            }
            var samples = (o["samples"] as List<object>).Select(x => (long)N(x)).ToList();
            var deltas = (o["timeDeltas"] as List<object> ?? new List<object>()).Select(N).ToList();
            var perRes = new Dictionary<string, List<(double s, double e)>>(StringComparer.OrdinalIgnoreCase);
            var perName = new Dictionary<string, List<(double s, double e)>>(StringComparer.Ordinal);
            // timeDeltas[i] = เวลาตั้งแต่ sample ก่อนหน้าถึง sample i -> sample i กินเวลาถึง sample ถัดไป (timeDeltas[i+1])
            double t = 0, avgDelta = deltas.Count > 0 ? deltas.Average() : 0;
            for (int i = 0; i < samples.Count; i++)
            {
                t += i < deltas.Count ? deltas[i] : avgDelta;
                double d = i + 1 < deltas.Count ? deltas[i + 1] : avgDelta;
                double s = t / 1000.0, e = (t + d) / 1000.0;
                r.Events++;
                string res = Res(samples[i]);
                if (res != null) { if (!perRes.TryGetValue(res, out var l)) perRes[res] = l = new List<(double, double)>(); l.Add((s, e)); }
                string fn = (byId.TryGetValue(samples[i], out var nn) ? (nn["callFrame"] as JObj)?.Str("functionName") : null) ?? "";
                if (fn == "") fn = "(anonymous)";
                if (!perName.TryGetValue(fn, out var ln)) perName[fn] = ln = new List<(double, double)>();
                ln.Add((s, e));
            }
            r.SpanMs = t / 1000.0;
            Finish(r, perRes, perName, 0, new List<double>(), framesHint);
            return r;
        }

        private static void Finish(Report r, Dictionary<string, List<(double s, double e)>> perRes, Dictionary<string, List<(double s, double e)>> perName, int frameMarks, List<double> frameDur, int framesHint)
        {
            r.FramesFromFile = frameMarks >= 10;
            r.Frames = r.FramesFromFile ? frameMarks : Math.Max(1, framesHint);
            r.AvgFrameMs = frameDur.Count >= 10 ? frameDur.Average() : r.SpanMs > 0 ? r.SpanMs / r.Frames : 0;
            if (r.AvgFrameMs < 1 || r.AvgFrameMs > 1000) r.AvgFrameMs = 0;   // ไม่สมเหตุสมผล = ไม่รู้
            Item Make(string name, List<(double s, double e)> iv)
            {
                double total = Union(iv);
                return new Item { Name = name, TotalMs = total, MaxMs = iv.Max(x => x.e - x.s), Calls = iv.Count, MsPerFrame = total / r.Frames };
            }
            r.Resources = perRes.Select(kv => Make(kv.Key, kv.Value)).OrderByDescending(x => x.TotalMs).ToList();
            r.TopEvents = perName.Select(kv => Make(kv.Key, kv.Value)).OrderByDescending(x => x.TotalMs).Take(10).ToList();
            r.ScriptMsPerFrame = Union(perRes.Values.SelectMany(x => x).ToList()) / r.Frames;
        }

        // ---------------------------------------------------------------- ผลลัพธ์
        public static List<Finding> Findings(Report r)
        {
            var f = new List<Finding>();
            string fps = r.AvgFrameMs > 0 ? $" · เฟรมเฉลี่ย {r.AvgFrameMs:0.0} ms (~{1000 / r.AvgFrameMs:0} FPS ตอนบันทึก)" : "";
            f.Add(new Finding("INFO", "ไฟล์", $"{Path.GetFileName(r.File ?? "")}: {r.Events:N0} รายการ ({r.Format}) · {r.Frames} เฟรม{(r.FramesFromFile ? "" : " (ตามจำนวนที่สั่ง record)")}{fps}"));
            if (r.Resources.Count == 0)
            {
                f.Add(new Finding("WARN", "สคริปต์", "ไม่พบชื่อ resource ในไฟล์ — แสดงรายการที่ใช้เวลามากที่สุดแทน",
                    "ถ้าไฟล์มาจาก profiler ของ FiveM จริง แปลว่ารูปแบบไฟล์ต่างจากที่โปรแกรมรู้จัก — เปิดดูเองได้ด้วย 'profiler view' ในเกม"));
                foreach (var e in r.TopEvents.Take(8))
                    f.Add(new Finding("INFO", "เหตุการณ์", $"{e.Name}: {e.MsPerFrame:0.00} ms/เฟรม · สูงสุดครั้งเดียว {e.MaxMs:0.0} ms · {e.Calls:N0} ครั้ง"));
                return f;
            }
            double share = r.AvgFrameMs > 0 ? r.ScriptMsPerFrame / r.AvgFrameMs : -1;
            string shareTxt = share >= 0 ? $" ({share * 100:0}% ของเวลาแต่ละเฟรม)" : "";
            bool bad = share >= 0 ? share >= 0.3 : r.ScriptMsPerFrame >= 5;
            bool warn = share >= 0 ? share >= 0.15 : r.ScriptMsPerFrame >= 2;
            if (bad) f.Add(new Finding("BAD", "สรุป", $"สคริปต์ของเซิร์ฟเวอร์กินเวลา {r.ScriptMsPerFrame:0.0} ms ต่อเฟรม{shareTxt} — FPS ต่ำเพราะสคริปต์ของเซิร์ฟเวอร์เป็นหลัก ปรับเครื่องช่วยได้น้อย",
                "ส่งรายชื่อ resource ด้านล่างให้แอดมิน (ปุ่มคัดลอก) · ถ้าเป็น HUD/โทรศัพท์/minimap ที่ปิดได้ในเกม ลองปิดดู"));
            else if (warn) f.Add(new Finding("WARN", "สรุป", $"สคริปต์ของเซิร์ฟเวอร์กินเวลา {r.ScriptMsPerFrame:0.0} ms ต่อเฟรม{shareTxt} — มีส่วนทำให้ FPS ลดลง", "ดู resource ที่หนักที่สุดด้านล่าง"));
            else f.Add(new Finding("OK", "สรุป", $"สคริปต์ของเซิร์ฟเวอร์ใช้ {r.ScriptMsPerFrame:0.00} ms ต่อเฟรม{shareTxt} — ไม่ใช่สาเหตุหลักของ FPS ต่ำ", "ถ้า FPS ยังต่ำ ให้ดูที่เครื่อง/กราฟิก (สุขภาพเครื่อง, แนะนำกราฟิก)"));
            foreach (var x in r.Resources.Take(12))
            {
                string lvl = x.MsPerFrame >= 2 ? "BAD" : x.MsPerFrame >= 0.5 ? "WARN" : "INFO";
                bool spike = x.MaxMs >= 16;
                f.Add(new Finding(lvl, "resource", $"{x.Name}: {x.MsPerFrame:0.00} ms/เฟรม · สูงสุดครั้งเดียว {x.MaxMs:0.0} ms{(spike ? " (ทำให้เกมสะดุด)" : "")} · {x.Calls:N0} ครั้ง",
                    lvl == "INFO" && !spike ? "" : "เป็น resource ของเซิร์ฟเวอร์ — แจ้งแอดมิน; ถ้าเป็นของที่ปิดได้ในเกม (HUD/โทรศัพท์/เอฟเฟกต์) ลองปิด"));
            }
            return f;
        }

        /// <summary>ข้อความส่งแอดมิน (วางใน Discord ได้)</summary>
        public static string AdminText(Report r)
        {
            var sb = new StringBuilder();
            sb.AppendLine($"**FiveM client profiler** ({r.Frames} เฟรม{(r.AvgFrameMs > 0 ? $", เฟรมเฉลี่ย {r.AvgFrameMs:0.0} ms ≈ {1000 / r.AvgFrameMs:0} FPS" : "")})");
            sb.AppendLine($"สคริปต์ฝั่ง client รวม {r.ScriptMsPerFrame:0.00} ms/เฟรม — resource ที่หนักที่สุด:");
            int i = 0;
            foreach (var x in r.Resources.Take(10)) sb.AppendLine($"{++i}. `{x.Name}` {x.MsPerFrame:0.00} ms/เฟรม (สูงสุดครั้งเดียว {x.MaxMs:0.0} ms, {x.Calls:N0} ครั้ง)");
            var w = Fmo.Win;
            sb.AppendLine($"เครื่อง: {w?.Cpu} · {w?.Gpu} · RAM {w?.RamGB} GB");
            sb.Append("(วิเคราะห์ด้วย FrameX)");
            return sb.ToString();
        }

        /// <summary>ไฟล์ .json ล่าสุดที่น่าจะมาจาก profiler (เอกสาร FiveM ไม่ได้ระบุที่บันทึกของ client จึงหาในหลายที่)</summary>
        public static List<FileInfo> Candidates()
        {
            var fm = FiveM.Paths();
            var dirs = new[]
            {
                fm.App, fm.Root, fm.Data, Path.Combine(fm.App, "citizen"), Path.Combine(fm.App, "logs"),
                Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads")
            };
            var res = new List<FileInfo>();
            foreach (var d in dirs.Where(x => !string.IsNullOrEmpty(x)).Distinct(StringComparer.OrdinalIgnoreCase))
            {
                try
                {
                    if (!Directory.Exists(d)) continue;
                    foreach (var f in new DirectoryInfo(d).GetFiles("*.json"))
                    {
                        if ((DateTime.Now - f.LastWriteTime).TotalHours > 24 || f.Length < 64 || f.Length > 400L * 1024 * 1024) continue;
                        if (LooksLikeProfile(f.FullName)) res.Add(f);
                    }
                }
                catch { }
            }
            return res.OrderByDescending(x => x.LastWriteTime).ToList();
        }

        private static bool LooksLikeProfile(string path)
        {
            try
            {
                using (var s = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                {
                    var buf = new byte[4096]; int n = s.Read(buf, 0, buf.Length);
                    string head = Encoding.UTF8.GetString(buf, 0, n);
                    return head.Contains("\"traceEvents\"") || head.Contains("\"ph\"") || (head.Contains("\"nodes\"") && head.Contains("\"callFrame\""));
                }
            }
            catch { return false; }
        }
    }
}
