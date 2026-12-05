using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using FrameX.Core;

namespace FrameX.Tweaks
{
    /// <summary>การเข้าเซิร์ฟเวอร์ 1 ครั้ง (อ่านจาก CitizenFX_log_*.log)</summary>
    public sealed class JoinSession
    {
        public string LogFile, ServerKey = "", ServerLabel = "", Host = "";
        public DateTime Start;
        public int Resources;
        public double ConnectMs = -1, DownloadMs = -1, ScriptsMs = -1, TotalMs = -1;
        public bool ReadyFromLoadingScreen;
        public double DownloadedMiB;
        public int DownloadFailures, InGameAssetLoads, Stalls, ScriptErrors;
        public double StallMs, PlayMinutes;
        public Dictionary<string, int> ErrorsByResource = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        public List<string> StallLines = new List<string>();
        public List<string> FailedFiles = new List<string>();
        public string FailReason = "";

        public JObj ToJObj() => new JObj
        {
            ["Log"] = Path.GetFileName(LogFile), ["Start"] = Start.ToString("s", Fmo.IC), ["Server"] = ServerKey, ["Label"] = ServerLabel, ["Host"] = Host, ["Resources"] = (long)Resources,
            ["ConnectSec"] = Sec(ConnectMs), ["DownloadSec"] = Sec(DownloadMs), ["ScriptsSec"] = Sec(ScriptsMs), ["TotalSec"] = Sec(TotalMs),
            ["DownloadedMiB"] = Math.Round(DownloadedMiB, 1), ["DownloadFailures"] = (long)DownloadFailures, ["InGameAssetLoads"] = (long)InGameAssetLoads,
            ["Stalls"] = (long)Stalls, ["StallSec"] = Math.Round(StallMs / 1000, 1), ["ScriptErrors"] = (long)ScriptErrors, ["PlayMinutes"] = Math.Round(PlayMinutes, 1),
            ["TopErrors"] = ErrorsByResource.OrderByDescending(x => x.Value).Take(5).Select(x => (object)$"{x.Key}×{x.Value}").ToList(),
            ["FailedFiles"] = FailedFiles.Cast<object>().ToList(), ["FailReason"] = FailReason
        };
        private static double Sec(double ms) => ms < 0 ? -1 : Math.Round(ms / 1000, 1);
    }

    /// <summary>เครื่องมือเฉพาะ FiveM: วิเคราะห์เซิร์ฟเวอร์จาก log, เวลาเข้าเซิร์ฟเวอร์, ล้างไฟล์ build เก่า, NUI storage, plugins (ReShade), update channel</summary>
    public static class FiveMInsight
    {
        // ================================================================ อ่าน log
        private static readonly Regex LineRx = new Regex(@"^\[\s*(\d+)\]\s*\[([^\]]*)\]\s*[^/]*/\s?(.*)$", RegexOptions.Compiled);
        private static readonly Regex MountRx = new Regex(@"OnConnectionProgress: Mounted (\S+) \((\d+) of (\d+)\)", RegexOptions.Compiled);
        private static readonly Regex DlRx = new Regex(@"OnConnectionProgress: Downloading (\S+) \(\d+ of \d+ - [\d.]+/([\d.]+) MiB\)", RegexOptions.Compiled);
        private static readonly Regex ErrRx = new Regex(@"SCRIPT ERROR:\s*@?([^/\s:]+)?", RegexOptions.Compiled);
        private static readonly Regex StallRx = new Regex(@"Warning: (\w+) took (\d+) ?msec", RegexOptions.Compiled);
        private static readonly Regex HostRx = new Regex(@"to (cfx-[\w.\-]+|[\w\-]+\.[\w.\-]+) port \d+", RegexOptions.Compiled);
        private static readonly Regex LoadOffRx = new Regex(@"loading ?screen.*(clos|off|shutdown)|ShutdownLoadingScreen", RegexOptions.Compiled | RegexOptions.IgnoreCase);

        public static string LogDir => Path.Combine(FiveM.Paths().App, "logs");

        private static DateTime LogStart(FileInfo f)
        {
            var m = Regex.Match(f.Name, @"(\d{4}-\d{2}-\d{2})T(\d{6})");
            if (m.Success && DateTime.TryParseExact(m.Groups[1].Value + m.Groups[2].Value, "yyyy-MM-ddHHmmss", CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var utc))
                return utc.ToLocalTime();
            return f.CreationTime;
        }

        /// <summary>ลบข้อมูลระบุตัวตนออกจากข้อความที่ผู้ใช้อาจคัดลอกส่งคนอื่น: IP (v4/v6), query ใน URL (token), path โพรไฟล์ (ชื่อผู้ใช้), ชื่อเครื่อง</summary>
        public static string Redact(string s) => Redact(s, 160);

        public static string Redact(string s, int max)
        {
            if (string.IsNullOrEmpty(s)) return "";
            s = Regex.Replace(s, @"\?[^\s""'<>]*", "?…");                                             // ?token=...
            s = Regex.Replace(s, @"\b\d{1,3}(\.\d{1,3}){3}\b", "x.x.x.x");
            // IPv6 (ต้องมี :: หรือครบ 8 กลุ่ม และมีตัวเลข — ไม่โดนเวลา 12:34:56 หรือชื่อ C++ อย่าง Cache::Add)
            s = Regex.Replace(s, @"\[?(?<![\w:.])(?=[0-9a-fA-F:]*::|(?:[0-9a-fA-F]{1,4}:){7})(?=[0-9a-fA-F:]*\d)[0-9a-fA-F]{0,4}(?::[0-9a-fA-F]{0,4}){2,7}(?![\w:])\]?", "x:x::x");
            s = Regex.Replace(s, @"[A-Za-z]:\\Users\\[^\\/\s""']+", "%USERPROFILE%", RegexOptions.IgnoreCase);
            try { string m = Environment.MachineName; if (m.Length > 2) s = Regex.Replace(s, Regex.Escape(m), "<PC>", RegexOptions.IgnoreCase); } catch { }
            try { string u = Environment.UserName; if (u.Length > 2) s = Regex.Replace(s, @"\b" + Regex.Escape(u) + @"\b", "<user>", RegexOptions.IgnoreCase); } catch { }
            if (max == int.MaxValue) return s;
            s = s.Trim();
            return s.Length > max ? s.Substring(0, max) + "…" : s;
        }

        /// <summary>อ่านทีละบรรทัด (ไม่โหลดทั้งไฟล์เข้า RAM) เฉพาะ 64 MB ท้ายไฟล์ บรรทัดยาวผิดปกติถูกตัด</summary>
        private static IEnumerable<string> ReadLines(string path, long maxBytes = 64L * 1024 * 1024)
        {
            using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            {
                if (fs.Length > maxBytes) fs.Seek(-maxBytes, SeekOrigin.End);
                using (var r = new StreamReader(fs, Encoding.UTF8))
                {
                    string line;
                    while ((line = r.ReadLine()) != null)
                    {
                        if (line.Length == 0) continue;
                        yield return line.Length > 8192 ? line.Substring(0, 8192) : line;
                    }
                }
            }
        }

        /// <summary>แยกการเข้าเซิร์ฟเวอร์แต่ละครั้งใน log ไฟล์หนึ่ง</summary>
        public static List<JoinSession> ParseLog(string path)
        {
            var fi = new FileInfo(path);
            DateTime t0 = LogStart(fi);
            var list = new List<JoinSession>();
            JoinSession cur = null;
            // ลำดับจริงใน log: Requesting server variables -> Required resources -> Mounted 1..N -> Connecting to server -> connectOK -> Creating script environments -> ปิด loading screen
            double tStart = -1, tConnect = -1, tOk = -1, tLastMount = -1, tLastScript = -1, tReady = -1, tLast = -1;
            var dl = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
            List<string> required = null;

            void Close()
            {
                if (cur == null) return;
                if (tLastMount >= 0) cur.DownloadMs = Math.Max(0, tLastMount - tStart);
                if (tOk >= 0 && tConnect >= 0) cur.ConnectMs = tOk - tConnect;
                double ready = tReady >= 0 ? tReady : tLastScript;
                if (ready >= 0 && tOk >= 0) cur.ScriptsMs = Math.Max(0, ready - tOk);
                if (ready >= 0) { cur.TotalMs = ready - tStart; cur.PlayMinutes = Math.Max(0, (tLast - ready) / 60000); }
                cur.DownloadedMiB = dl.Values.Sum();
                if (required != null && required.Count > 0)
                {
                    cur.ServerKey = Key(required);
                    cur.ServerLabel = Label(required);
                    if (cur.Resources == 0) cur.Resources = required.Count;
                }
                if (cur.ServerKey != "" || cur.TotalMs >= 0) list.Add(cur);
                cur = null;
            }

            foreach (var raw in ReadLines(path))
            {
                var m = LineRx.Match(raw);
                if (!m.Success) continue;
                if (m.Groups[2].Value.IndexOf("GTAProce", StringComparison.OrdinalIgnoreCase) < 0) continue;
                double t = double.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture);
                string msg = m.Groups[3].Value;

                bool reqVars = msg.StartsWith("OnConnectionProgress: Requesting server variables", StringComparison.Ordinal);
                bool connecting = msg.StartsWith("OnConnectionProgress: Connecting to server", StringComparison.Ordinal);
                // เริ่มการเข้าเซิร์ฟเวอร์ใหม่: Requesting server variables (หรือ Connecting โดยไม่มีขั้นแรก เช่น reconnect)
                if (reqVars || (connecting && (cur == null || tOk >= 0)))
                {
                    Close();
                    cur = new JoinSession { LogFile = path, Start = t0.AddMilliseconds(t) };
                    tStart = t; tConnect = tOk = tLastMount = tLastScript = tReady = -1; dl.Clear(); required = null;
                    tLast = t;
                    if (connecting) tConnect = t;
                    continue;
                }
                if (cur == null) continue;
                tLast = t;
                if (connecting) { if (tConnect < 0) tConnect = t; continue; }
                bool inGame = (tReady >= 0 ? tReady : tLastScript) >= 0 && t > (tReady >= 0 ? tReady : tLastScript) + 5000;

                if (msg.Contains("Received connectOK")) { if (tOk < 0) tOk = t; continue; }
                if (msg.StartsWith("Required resources: ", StringComparison.Ordinal)) { required = msg.Substring(20).Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries).ToList(); continue; }
                var mm = MountRx.Match(msg);
                if (mm.Success) { tLastMount = t; cur.Resources = int.Parse(mm.Groups[3].Value, CultureInfo.InvariantCulture); continue; }
                var dm = DlRx.Match(msg);
                if (dm.Success) { if (double.TryParse(dm.Groups[2].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out double mib)) dl[dm.Groups[1].Value] = mib; continue; }
                if (msg.StartsWith("Creating script environments", StringComparison.Ordinal)) { if (tOk >= 0 && tReady < 0 && (tLastScript < 0 || t - tLastScript < 60000)) tLastScript = t; continue; }
                if (tReady < 0 && tOk >= 0 && LoadOffRx.IsMatch(msg)) { tReady = t; cur.ReadyFromLoadingScreen = true; continue; }
                if (msg.Contains("ResourceCacheDevice reporting failure"))
                {
                    cur.DownloadFailures++;
                    if (cur.Host == "") { var hm = HostRx.Match(msg); if (hm.Success) cur.Host = hm.Groups[1].Value; }
                    var fm = Regex.Match(msg, @"downloading (\S+?): (.+?)(\^|$)");
                    if (fm.Success)
                    {
                        if (cur.FailedFiles.Count < 6 && !cur.FailedFiles.Contains(fm.Groups[1].Value)) cur.FailedFiles.Add(fm.Groups[1].Value);
                        if (cur.FailReason == "") cur.FailReason = Redact(fm.Groups[2].Value);
                    }
                    continue;
                }
                if (inGame && msg.StartsWith("ResourceCache::AddEntry", StringComparison.Ordinal)) { cur.InGameAssetLoads++; continue; }
                var em = ErrRx.Match(msg);
                if (em.Success && msg.Contains("SCRIPT ERROR"))
                {
                    cur.ScriptErrors++;
                    string res = em.Groups[1].Success && em.Groups[1].Value != "" ? em.Groups[1].Value : "(ไม่ระบุ)";
                    cur.ErrorsByResource[res] = cur.ErrorsByResource.TryGetValue(res, out int c) ? c + 1 : 1;
                    continue;
                }
                var sm = StallRx.Match(msg);
                if (sm.Success && inGame)
                {
                    double ms = double.Parse(sm.Groups[2].Value, CultureInfo.InvariantCulture);
                    if (ms >= 250) { cur.Stalls++; cur.StallMs += ms; if (cur.StallLines.Count < 5) cur.StallLines.Add($"{sm.Groups[1].Value} {ms:0} ms"); }
                }
            }
            Close();
            return list;
        }

        private static string Key(List<string> res)
        {
            // resource ต้นรายการมักคงที่ (framework/lib) แม้เซิร์ฟเวอร์เพิ่ม resource ใหม่ท้าย ๆ
            string basis = string.Join(",", res.Take(15).Select(r => r.ToLowerInvariant()));
            using (var sha = SHA1.Create())
                return BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(basis))).Replace("-", "").Substring(0, 8).ToLowerInvariant();
        }

        private static readonly HashSet<string> CommonPrefix = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "es", "esx", "qb", "ox", "pma", "mapmanager", "spawnmanager", "sessionmanager", "monitor", "oxmysql", "mysql", "screenshot", "chat", "hardcap", "baseevents", "yarn", "webpack" };

        /// <summary>ชื่อเรียกเซิร์ฟเวอร์จาก prefix ของ resource ที่เจอบ่อยที่สุด (เช่น "Ex_ / azael_")</summary>
        private static string Label(List<string> res)
        {
            var pre = res.Select(r => Regex.Match(r, @"^([A-Za-z0-9]+)[_\-.]").Groups[1].Value)
                         .Where(p => p.Length >= 2 && !CommonPrefix.Contains(p))
                         .GroupBy(p => p, StringComparer.OrdinalIgnoreCase).Where(g => g.Count() >= 3)
                         .OrderByDescending(g => g.Count()).Take(2).Select(g => g.Key + "_").ToList();
            return (pre.Count > 0 ? string.Join(" / ", pre) : res.FirstOrDefault() ?? "?") + $" ({res.Count} resource)";
        }

        private static string JoinsFile => Path.Combine(Tools.BenchDir, "joins.json");

        /// <summary>อ่าน log ทั้งหมด (ภายใน days วัน) + รวมกับประวัติที่เคยบันทึก (log เก่าอาจถูกลบไปแล้ว)</summary>
        public static List<JObj> Sessions(int days = 30, bool save = true)
        {
            var hist = new List<JObj>();
            try { if (File.Exists(JoinsFile)) hist = (Json.ReadFile(JoinsFile) as List<object> ?? new List<object>()).OfType<JObj>().ToList(); } catch { }
            var byId = new Dictionary<string, JObj>();
            foreach (var h in hist) byId[h.Str("Log") + "|" + h.Str("Start")] = h;   // ไฟล์มี key ซ้ำ (ถูกแก้/เสีย) ไม่ล่ม
            var since = DateTime.Now.AddDays(-days);
            if (Directory.Exists(LogDir))
            {
                foreach (var f in new DirectoryInfo(LogDir).GetFiles("CitizenFX_log_*.log").Where(x => x.LastWriteTime >= since))
                {
                    try { foreach (var s in ParseLog(f.FullName)) { var j = s.ToJObj(); byId[j.Str("Log") + "|" + j.Str("Start")] = j; } }
                    catch (Exception e) { Fmo.Log($"อ่าน {f.Name} ไม่ได้: {e.Message}", LogLevel.WARN); }
                }
            }
            var all = byId.Values.OrderBy(x => x.Str("Start"), StringComparer.Ordinal).ToList();
            if (save)
            {
                try { Directory.CreateDirectory(Tools.BenchDir); Json.WriteFile(JoinsFile, all.Skip(Math.Max(0, all.Count - 500)).ToList()); } catch { }
            }
            return all.Where(x => DateTime.TryParse(x.Str("Start"), CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) && d >= since).ToList();
        }

        private static double D(JObj o, string k) { try { return o[k] == null ? -1 : Convert.ToDouble(o[k], Fmo.IC); } catch { return -1; } }

        /// <summary>วิเคราะห์ราย server: เวลาเข้า, error ของสคริปต์, ค้าง, โหลด asset ระหว่างเล่น, ดาวน์โหลดล้มเหลว — แยกว่าเป็นที่เซิร์ฟเวอร์หรือเครื่อง</summary>
        public static List<Finding> ServerFindings(int days = 30)
        {
            var f = new List<Finding>();
            var ss = Sessions(days);
            if (ss.Count == 0)
            {
                f.Add(new Finding("INFO", "เซิร์ฟเวอร์", $"ไม่พบประวัติการเข้าเซิร์ฟเวอร์ใน log {days} วันล่าสุด", "เข้าเซิร์ฟเวอร์สักครั้งแล้วกลับมาดู (FiveM เก็บ log ไว้ใน FiveM.app\\logs)"));
                return f;
            }
            var groups = ss.GroupBy(s => s.Str("Server") ?? "").OrderByDescending(g => g.Sum(x => Math.Max(0, D(x, "PlayMinutes")))).ToList();
            var rates = new List<(string label, double errH, double stallH, double assetH, double hours)>();
            foreach (var g in groups)
            {
                var label = string.IsNullOrEmpty(g.Last().Str("Label")) ? "(เซิร์ฟเวอร์ที่ระบุไม่ได้)" : g.Last().Str("Label");
                string host = g.Select(x => x.Str("Host")).FirstOrDefault(h => !string.IsNullOrEmpty(h));
                double hours = g.Sum(x => Math.Max(0, D(x, "PlayMinutes"))) / 60;
                double err = g.Sum(x => Math.Max(0, D(x, "ScriptErrors"))), stall = g.Sum(x => Math.Max(0, D(x, "Stalls"))), stallSec = g.Sum(x => Math.Max(0, D(x, "StallSec")));
                double asset = g.Sum(x => Math.Max(0, D(x, "InGameAssetLoads"))), fail = g.Sum(x => Math.Max(0, D(x, "DownloadFailures")));
                var joins = g.Where(x => D(x, "TotalSec") > 0).ToList();
                string head = $"{label}{(host != null ? " · " + host : "")} — เข้า {g.Count()} ครั้ง, เล่นรวม {hours:0.0} ชม.";
                f.Add(new Finding("INFO", "เซิร์ฟเวอร์", head));

                if (joins.Count > 0)
                {
                    var tot = joins.Select(x => D(x, "TotalSec")).ToList();
                    var last = joins.Last();
                    string phases = $"โหลด resource {D(last, "DownloadSec"):0.#}s ({D(last, "DownloadedMiB"):0.#} MiB ใหม่) · เชื่อมต่อ {D(last, "ConnectSec"):0.#}s · โหลดแมป/สคริปต์ {D(last, "ScriptsSec"):0.#}s";
                    double dlSec = D(last, "DownloadSec"), mib = D(last, "DownloadedMiB");
                    string fix = dlSec > 60 && mib < 50 ? "โหลด resource นานทั้งที่ดาวน์โหลดน้อย = อ่านไฟล์/cache ช้า: ใช้ SSD, เปิด fivem.defender, อย่าล้าง cache บ่อย" :
                                 mib >= 200 ? "ครั้งนี้ดาวน์โหลดใหม่เยอะ (cache ถูกล้างหรือเซิร์ฟเวอร์อัปเดต) ครั้งถัดไปควรเร็วขึ้น" : "";
                    f.Add(new Finding(Stat.Median(tot) > 180 ? "WARN" : "OK", "เวลาเข้า", $"ล่าสุด {D(last, "TotalSec"):0} วินาที (median {Stat.Median(tot):0}s จาก {joins.Count} ครั้ง) — {phases}", fix));
                }
                if (hours >= 0.1)
                {
                    double errH = err / hours, stallH = stall / hours, assetH = asset / hours;
                    rates.Add((label, errH, stallH, assetH, hours));
                    var top = g.SelectMany(x => (x["TopErrors"] as List<object> ?? new List<object>()).Select(o => Convert.ToString(o, Fmo.IC))).Take(4).ToList();
                    if (err > 0) f.Add(new Finding(errH >= 30 ? "WARN" : "INFO", "สคริปต์", $"SCRIPT ERROR {err:0} ครั้ง ({errH:0.#}/ชม.) จาก resource: {string.Join(", ", top)}", "เป็น bug ของสคริปต์ฝั่งเซิร์ฟเวอร์ — แก้ที่เครื่องไม่ได้ แจ้งแอดมินพร้อมชื่อ resource (error ถี่ ๆ ทำให้ frame time แกว่งได้)"));
                    if (stall > 0) f.Add(new Finding(stallH >= 4 ? "BAD" : "WARN", "ค้าง", $"เกมค้างเพราะสคริปต์บังคับโหลด (LoadObjectsNow ฯลฯ) {stall:0} ครั้ง รวม {stallSec:0.#} วินาที ({stallH:0.#}/ชม.)", "สคริปต์ของเซิร์ฟเวอร์สั่งโหลด object/interior ทันที (เช่นตอนวาร์ป/เข้าบ้าน) — เกิดจากเซิร์ฟเวอร์ ถ้าดิสก์เป็น HDD จะค้างนานขึ้น"));
                    if (assetH >= 200) f.Add(new Finding("WARN", "สตรีม", $"ระหว่างเล่นโหลด asset ใหม่จากเซิร์ฟเวอร์ {asset:0} ไฟล์ ({assetH:0}/ชม.)", "รถ/เสื้อผ้า/MLO ที่ยังไม่อยู่ใน cache ถูกดาวน์โหลดตอนเจอครั้งแรก → texture ช้า/กระตุก ครั้งต่อไปจะดีขึ้น — อย่าล้าง cache FiveM บ่อย (ปิด fivem.autoclean ถ้าเล่นเซิร์ฟเวอร์นี้ประจำ)"));
                    else if (asset > 0) f.Add(new Finding("OK", "สตรีม", $"โหลด asset ระหว่างเล่น {assetH:0}/ชม. (ปกติ)"));
                }
                if (fail > 0) f.Add(new Finding(fail >= 20 ? "BAD" : "WARN", "ดาวน์โหลด", $"ดาวน์โหลดไฟล์จากเซิร์ฟเวอร์ไม่สำเร็จ {fail:0} ครั้ง{(host != null ? " (" + host + ")" : "")}", "ไฟล์ที่โหลดไม่ได้ = รถ/เสื้อผ้า/texture หายหรือล่องหน — ปัญหาที่ CDN ของเซิร์ฟเวอร์หรือเส้นทางอินเทอร์เน็ต: ลองเปลี่ยน DNS (net.dns), ปิด VPN/โปรแกรมกันไวรัสที่สแกนเว็บ, ถ้าเป็นทุกคนในเซิร์ฟเวอร์ให้แจ้งแอดมิน"));
            }

            // ---- เครื่องหรือเซิร์ฟเวอร์: เทียบระหว่างเซิร์ฟเวอร์
            var solid = rates.Where(r => r.hours >= 0.5).ToList();
            if (solid.Count >= 2)
            {
                var worst = solid.OrderByDescending(r => r.stallH * 10 + r.errH).First();
                var best = solid.OrderBy(r => r.stallH * 10 + r.errH).First();
                if (worst.label != best.label && (worst.stallH * 10 + worst.errH) > 3 * (best.stallH * 10 + best.errH) + 5)
                    f.Insert(0, new Finding("WARN", "สรุป", $"ปัญหาน่าจะอยู่ที่เซิร์ฟเวอร์: {worst.label} ค้าง {worst.stallH:0.#}/ชม. error {worst.errH:0}/ชม. ขณะที่ {best.label} บนเครื่องเดียวกัน ค้าง {best.stallH:0.#}/ชม. error {best.errH:0}/ชม.", "ถ้ากระตุกเฉพาะเซิร์ฟเวอร์นี้ การปรับ Windows ช่วยได้จำกัด — แจ้งแอดมินพร้อมผลนี้"));
                else f.Insert(0, new Finding("INFO", "สรุป", "ทุกเซิร์ฟเวอร์ที่เล่นมีอาการใกล้เคียงกัน — ถ้ากระตุก น่าจะมาจากฝั่งเครื่อง (ดู 'วัด FPS' / 'Live monitor')"));
            }
            else if (solid.Count == 1)
                f.Insert(0, new Finding("INFO", "สรุป", "มีข้อมูลเซิร์ฟเวอร์เดียว — เทียบเครื่องกับเซิร์ฟเวอร์ได้แม่นขึ้นถ้าเล่นเซิร์ฟเวอร์อื่นด้วยสักพัก", "ดูค่าราย ชม. ด้านล่าง: error/ค้าง/ดาวน์โหลดล้มเหลว เป็นฝั่งเซิร์ฟเวอร์ ส่วน FPS/VRAM/DPC ดูจากเมนูวัด FPS"));
            return f;
        }

        // ================================================================ game-storage: ไฟล์ของ build เก่า
        public sealed class StorageFile { public string Path, Name, Group; public long Bytes; public bool InUse, SeenRecently; public DateTime LastSeen; }

        public static string GameStorage => System.IO.Path.Combine(FiveM.Paths().Data, "game-storage");
        private static string SeenFile => System.IO.Path.Combine(Fmo.Root, "config", "game-storage-seen.json");

        private static bool Locked(string path)
        {
            try { using (new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.None)) return false; }
            catch (IOException) { return true; }
            catch { return false; }
        }

        /// <summary>เรียกจาก Auto mode ระหว่างเล่น: จำว่าไฟล์ไหนถูกเกมใช้อยู่ (Windows ปิด last-access ไว้ จึงต้องจำเอง)</summary>
        public static void RecordInUse()
        {
            try
            {
                if (!Directory.Exists(GameStorage)) return;
                var seen = (File.Exists(SeenFile) ? Json.ReadFile(SeenFile) as JObj : null) ?? new JObj();
                int n = 0;
                foreach (var f in new DirectoryInfo(GameStorage).GetFiles().Where(x => x.Length > 10L * 1024 * 1024))
                    if (Locked(f.FullName)) { seen[f.Name] = DateTime.Now.ToString("s", Fmo.IC); n++; }
                if (n > 0) Json.WriteFile(SeenFile, seen);
            }
            catch { }
        }

        public static List<StorageFile> StorageFiles()
        {
            var list = new List<StorageFile>();
            if (!Directory.Exists(GameStorage)) return list;
            JObj seen = null;
            try { seen = File.Exists(SeenFile) ? Json.ReadFile(SeenFile) as JObj : null; } catch { }
            foreach (var f in new DirectoryInfo(GameStorage).GetFiles().Where(x => x.Length > 10L * 1024 * 1024))
            {
                int us = f.Name.LastIndexOf('_');
                var sf = new StorageFile { Path = f.FullName, Name = f.Name, Bytes = f.Length, Group = us > 0 ? f.Name.Substring(0, us) : f.Name, InUse = Locked(f.FullName) };
                if (seen?.Str(f.Name) is string s && DateTime.TryParse(s, CultureInfo.InvariantCulture, DateTimeStyles.None, out var d)) { sf.LastSeen = d; sf.SeenRecently = (DateTime.Now - d).TotalDays <= 30; }
                list.Add(sf);
            }
            return list;
        }

        /// <summary>
        /// ไฟล์ที่ลบได้: กลุ่มเดียวกันมีหลายเวอร์ชัน และไฟล์นี้ไม่ได้ถูกใช้ — ตัดสินจาก (1) เกมเปิดอยู่ = ดูว่าไฟล์ถูกล็อกไหม
        /// หรือ (2) Auto mode เคยบันทึกว่าไฟล์อื่นในกลุ่มถูกใช้ภายใน 30 วัน แต่ไฟล์นี้ไม่เคย/นานแล้ว
        /// </summary>
        public static (List<StorageFile> remove, string reason) StaleStorage()
        {
            var all = StorageFiles();
            bool running = FiveM.GameProcesses().Select(p => { p.Dispose(); return 1; }).Any();
            var remove = new List<StorageFile>();
            foreach (var g in all.GroupBy(x => x.Group).Where(g => g.Count() > 1))
            {
                if (running && g.Any(x => x.InUse)) remove.AddRange(g.Where(x => !x.InUse));
                else if (!running && g.Any(x => x.SeenRecently)) remove.AddRange(g.Where(x => !x.SeenRecently));
            }
            string reason = running ? "เกมเปิดอยู่ — เลือกเฉพาะไฟล์ที่เกมไม่ได้ใช้ตอนนี้" :
                            all.Any(x => x.SeenRecently) ? "จากประวัติการใช้งานที่ Auto mode บันทึกไว้ (30 วัน)" :
                            "ยังไม่รู้ว่าไฟล์ไหนถูกใช้ — เปิด FiveM เข้าเซิร์ฟเวอร์ค้างไว้แล้วสั่งล้างอีกครั้ง (หรือเปิด Auto mode ให้บันทึกเอง)";
            return (remove, reason);
        }

        public static double CleanStorage(List<StorageFile> files, bool dryRun)
        {
            double mb = 0;
            string root = System.IO.Path.GetFullPath(GameStorage).TrimEnd('\\') + "\\";
            foreach (var f in files)
            {
                string full = System.IO.Path.GetFullPath(f.Path);
                if (!full.StartsWith(root, StringComparison.OrdinalIgnoreCase) || full.Substring(root.Length).Contains("\\")) continue;   // เฉพาะไฟล์ใน game-storage ชั้นบนสุด
                if (dryRun) { Fmo.Log($"  [จำลอง] ลบ {f.Name} ({f.Bytes / 1048576} MB)", LogLevel.DRY); mb += f.Bytes / 1048576.0; continue; }
                try
                {
                    // ตรึงโฟลเดอร์ game-storage + ตรวจ path จริง แล้วลบผ่าน handle (กันสลับเป็น junction หลังผู้ใช้กดยืนยัน)
                    bool locked = false;
                    bool ok = SafeFs.DeleteFileIn(root, System.IO.Path.GetFileName(full), p => !(locked = Locked(p)));
                    if (locked) { Fmo.Log("  ข้าม (เกมกำลังใช้): " + f.Name, LogLevel.WARN); continue; }
                    if (!ok) continue;
                    mb += f.Bytes / 1048576.0;
                    Fmo.Log($"  ลบ {f.Name} ({f.Bytes / 1048576} MB)");
                }
                catch (Exception e) { Fmo.Log($"  ลบ {f.Name} ไม่ได้: {e.Message}", LogLevel.WARN); }
            }
            Fmo.Log($"คืนพื้นที่ {mb / 1024:0.0} GB (ถ้าเข้าเซิร์ฟเวอร์ที่ใช้ build อื่น FiveM จะสร้างไฟล์ใหม่เอง)", LogLevel.OK);
            return mb;
        }

        // ================================================================ NUI storage ของเซิร์ฟเวอร์ที่ไม่ได้เล่นแล้ว
        public sealed class NuiCtx { public string Path, Name; public double MB; public DateTime LastUsed; }

        public static List<NuiCtx> NuiContexts()
        {
            string dir = System.IO.Path.Combine(FiveM.Paths().Data, "nui-storage");
            if (!Directory.Exists(dir)) return new List<NuiCtx>();
            return new DirectoryInfo(dir).GetDirectories("context-server_*")
                .Select(d =>
                {
                    DateTime last = d.LastWriteTime;
                    try { foreach (var x in d.EnumerateFileSystemInfos("*", SearchOption.AllDirectories)) if (x.LastWriteTime > last) last = x.LastWriteTime; } catch { }
                    return new NuiCtx { Path = d.FullName, Name = d.Name, MB = SafeDelete.SizeMB(d.FullName), LastUsed = last };
                })
                .OrderByDescending(x => x.LastUsed).ToList();
        }

        public static double CleanNui(int olderThanDays, bool dryRun)
        {
            if (FiveM.Running() && !dryRun) throw new FmoException("ปิด FiveM ก่อน (NUI storage ถูกใช้อยู่)");
            double mb = 0;
            foreach (var c in NuiContexts().Where(x => (DateTime.Now - x.LastUsed).TotalDays > olderThanDays))
            {
                Fmo.Log($"  {(dryRun ? "[จำลอง] " : "")}ลบ NUI storage {c.Name} ({c.MB:0} MB, ใช้ล่าสุด {c.LastUsed:yyyy-MM-dd})", dryRun ? LogLevel.DRY : LogLevel.INFO);
                mb += dryRun ? c.MB : SafeDelete.ClearFolder(c.Path, removeFolder: true);
            }
            Fmo.Log($"NUI storage: คืนพื้นที่ {mb:0} MB", LogLevel.OK);
            return mb;
        }

        // ================================================================ plugins (ReShade / ENB) — ย้ายออก/คืน ไม่ลบ
        public static string PluginsDir => System.IO.Path.Combine(FiveM.Paths().App, "plugins");
        public static string PluginsOff => System.IO.Path.Combine(FiveM.Paths().App, "plugins.disabled-by-5m");

        public static (int active, int disabled) PluginsState()
        {
            int a = Directory.Exists(PluginsDir) ? Directory.GetFileSystemEntries(PluginsDir).Length : 0;
            int d = Directory.Exists(PluginsOff) ? Directory.GetFileSystemEntries(PluginsOff).Length : 0;
            return (a, d);
        }

        public static int SetPlugins(bool enable) => MoveAside(PluginsDir, PluginsOff, enable, "plugins");

        // ================================================================ mods ฝั่ง client (FiveM.app\mods: .rpf กราฟิก/texture/เสียง) — ย้ายออก/คืน ไม่ลบ
        // ใช้ได้เฉพาะเซิร์ฟเวอร์ที่ไม่บังคับ pure mode — texture/graphics mod เพิ่ม VRAM และเวลาโหลด
        public static string ModsDir => System.IO.Path.Combine(FiveM.Paths().App, "mods");
        public static string ModsOff => System.IO.Path.Combine(FiveM.Paths().App, "mods.disabled-by-5m");

        public sealed class ModsInfo { public int Active, Disabled; public long ActiveBytes, DisabledBytes; public List<(string name, long bytes)> Files = new List<(string, long)>(); }

        public static ModsInfo ModsState()
        {
            var m = new ModsInfo();
            foreach (var (dir, on) in new[] { (ModsDir, true), (ModsOff, false) })
            {
                if (!Directory.Exists(dir)) continue;
                foreach (var e in Directory.GetFileSystemEntries(dir))
                {
                    long b = 0;
                    try { b = File.Exists(e) ? new FileInfo(e).Length : SizeOf(new DirectoryInfo(e), 0); } catch { }
                    if (on) { m.Active++; m.ActiveBytes += b; m.Files.Add((System.IO.Path.GetFileName(e), b)); }
                    else { m.Disabled++; m.DisabledBytes += b; }
                }
            }
            m.Files = m.Files.OrderByDescending(x => x.bytes).ToList();
            return m;
        }

        /// <summary>ขนาดโฟลเดอร์ (ไม่ตาม junction/symlink, ลึกสุด 8 ชั้น)</summary>
        private static long SizeOf(DirectoryInfo d, int depth)
        {
            if (depth > 8 || (d.Attributes & FileAttributes.ReparsePoint) != 0) return 0;
            long t = 0;
            try { foreach (var f in d.GetFiles()) t += f.Length; foreach (var c in d.GetDirectories()) t += SizeOf(c, depth + 1); } catch { }
            return t;
        }

        public static int SetMods(bool enable) => MoveAside(ModsDir, ModsOff, enable, "mods");

        /// <summary>ย้ายทั้งโฟลเดอร์ไปพักไว้ / ย้ายกลับ (ใช้กับ plugins และ mods)</summary>
        private static int MoveAside(string onDir, string offDir, bool enable, string what)
        {
            if (FiveM.Running()) throw new FmoException($"ปิด FiveM ก่อน (เกมโหลด {what} ตอนเริ่ม)");
            string from = enable ? offDir : onDir, to = enable ? onDir : offDir;
            if (!Directory.Exists(from)) { Fmo.Log(enable ? $"ไม่มี {what} ที่ถูกปิดไว้" : $"โฟลเดอร์ {what} ว่าง", LogLevel.WARN); return 0; }
            // ความปลอดภัย: ตรึง FiveM.app (และทั้งสายข้างบน) ไว้ + ตรวจว่าไม่ถูก redirect ด้วย junction
            // ไม่งั้นโปรแกรมอื่นทำให้ admin ย้าย DLL ไปวางในโฟลเดอร์ระบบได้
            int n = 0;
            using (SafeFs.Pin(FiveM.Paths().App))
            {
                bool toExists = Directory.Exists(to) || File.Exists(to);
                if (toExists && (SafeFs.AnyReparse(to, to) || Directory.GetFileSystemEntries(to).Length == 0))
                {
                    // ปลายทางว่าง/เป็น link -> ลบเฉพาะตัวมัน (non-recursive) แล้วใช้การเปลี่ยนชื่อโฟลเดอร์ทั้งก้อนแทน
                    try { Directory.Delete(to, false); toExists = false; } catch { throw new FmoException("ลบโฟลเดอร์ปลายทางว่างไม่ได้: " + to); }
                }
                if (!toExists)
                {
                    n = Directory.GetFileSystemEntries(from).Length;
                    // เปลี่ยนชื่อภายใน FiveM.app ที่ตรึงไว้ — ถ้า from เป็น link ก็แค่เปลี่ยนชื่อตัว link (ไม่ย้ายของปลายทาง)
                    Directory.Move(from, to);
                }
                else
                {
                    // ปลายทางมีของ = โฟลเดอร์จริง (เปลี่ยนเป็น junction ไม่ได้) ตรึงทั้งต้นทางและปลายทางระหว่างย้ายทีละรายการ
                    using (SafeFs.Pin(from))
                    using (SafeFs.Pin(to))
                        foreach (var e in Directory.GetFileSystemEntries(from))
                        {
                            string dest = System.IO.Path.Combine(to, System.IO.Path.GetFileName(e));
                            if (File.Exists(dest) || Directory.Exists(dest)) { Fmo.Log("  ข้าม (มีชื่อซ้ำปลายทาง): " + dest, LogLevel.WARN); continue; }
                            if (Directory.Exists(e)) Directory.Move(e, dest); else File.Move(e, dest);
                            n++;
                        }
                }
            }
            Fmo.Log($"{(enable ? "เปิด" : "ปิด")} {what} {n} รายการ ({(enable ? "ย้ายกลับไป " + what : "ย้ายไป " + to)})", LogLevel.OK);
            return n;
        }

        // ================================================================ update channel
        public static string Channel()
        {
            try
            {
                string ini = System.IO.Path.Combine(FiveM.Paths().App, "CitizenFX.ini");
                if (!File.Exists(ini)) return "";
                var m = Regex.Match(File.ReadAllText(ini), @"^\s*UpdateChannel\s*=\s*(\w+)", RegexOptions.Multiline | RegexOptions.IgnoreCase);
                return m.Success ? m.Groups[1].Value.ToLowerInvariant() : "production";
            }
            catch { return ""; }
        }

        /// <summary>
        /// ข้อความสั้นสำหรับวางใน Discord ของเซิร์ฟเวอร์ — ข้อมูลที่แอดมินมักขอ (ไฟล์ที่โหลดไม่ได้, resource ที่ error, NUI หนัก)
        /// ไม่มีข้อมูลส่วนตัว (ไม่มี IP / ชื่อบัญชี / ชื่อเครื่อง)
        /// </summary>
        public static string AdminText(int days = 30)
        {
            var ss = Sessions(days).Where(s => s.Str("Server") != "").ToList();
            if (ss.Count == 0) return null;
            var g = ss.GroupBy(s => s.Str("Server")).OrderByDescending(x => x.Sum(y => Math.Max(0, D(y, "PlayMinutes")))).First();
            var last = g.Last();
            double hours = g.Sum(x => Math.Max(0, D(x, "PlayMinutes"))) / 60;
            double err = g.Sum(x => Math.Max(0, D(x, "ScriptErrors"))), stall = g.Sum(x => Math.Max(0, D(x, "Stalls"))), stallSec = g.Sum(x => Math.Max(0, D(x, "StallSec")));
            double asset = g.Sum(x => Math.Max(0, D(x, "InGameAssetLoads"))), fail = g.Sum(x => Math.Max(0, D(x, "DownloadFailures")));
            string host = g.Select(x => x.Str("Host")).FirstOrDefault(h => !string.IsNullOrEmpty(h));
            var files = g.SelectMany(x => (x["FailedFiles"] as List<object> ?? new List<object>()).Select(o => Convert.ToString(o, Fmo.IC))).Distinct().Take(6).ToList();
            string reason = g.Select(x => x.Str("FailReason")).FirstOrDefault(r => !string.IsNullOrEmpty(r));
            var errs = g.SelectMany(x => (x["TopErrors"] as List<object> ?? new List<object>()).Select(o => Convert.ToString(o, Fmo.IC)))
                        .Select(s => { int i = s.LastIndexOf('×'); return (name: i > 0 ? s.Substring(0, i) : s, n: i > 0 && int.TryParse(s.Substring(i + 1), out int k) ? k : 1); })
                        .GroupBy(x => x.name).Select(x => (x.Key, n: x.Sum(y => y.n))).OrderByDescending(x => x.n).Take(5).ToList();

            var sb = new StringBuilder();
            sb.AppendLine($"**รายงานปัญหาฝั่งผู้เล่น** (จาก log ของ FiveM {days} วัน · FrameX)");
            sb.AppendLine($"เซิร์ฟเวอร์: {last.Str("Label")}{(host != null ? " · CDN " + host : "")} — เข้า {g.Count()} ครั้ง, เล่น {hours:0.0} ชม.");
            if (fail > 0)
            {
                sb.AppendLine($"• ดาวน์โหลดไฟล์จากเซิร์ฟเวอร์ไม่สำเร็จ {fail:0} ครั้ง{(reason != null ? " — " + reason : "")}");
                if (files.Count > 0) sb.AppendLine($"  ตัวอย่างไฟล์: {string.Join(", ", files)}");
            }
            if (err > 0) sb.AppendLine($"• SCRIPT ERROR {err:0} ครั้ง ({(hours > 0 ? err / hours : err):0.#}/ชม.): {string.Join(", ", errs.Select(e => $"{e.Key} ×{e.n}"))}");
            if (stall > 0) sb.AppendLine($"• เกมค้างจากสคริปต์ (LoadObjectsNow ฯลฯ) {stall:0} ครั้ง รวม {stallSec:0.#} วินาที");
            if (hours >= 0.1 && asset > 0) sb.AppendLine($"• โหลด asset ระหว่างเล่น {asset / hours:0}/ชม. (รถ/เสื้อผ้า/MLO ที่ยังไม่อยู่ใน cache)");
            if (D(last, "TotalSec") > 0) sb.AppendLine($"• เวลาเข้าเซิร์ฟเวอร์ {D(last, "TotalSec"):0} วินาที (โหลด resource {D(last, "DownloadSec"):0.#}s / เชื่อมต่อ {D(last, "ConnectSec"):0.#}s / โหลดแมป+สคริปต์ {D(last, "ScriptsSec"):0.#}s)");

            // NUI จากการเล่นจริง (Auto mode) บนเซิร์ฟเวอร์นี้
            var plays = PlayStats.History().Where(p => p.Str("Server") == g.Key).Select(p => p["Monitor"] as JObj).Where(m => m != null && D(m, "NuiCpu") >= 0).ToList();
            if (plays.Count > 0)
                sb.AppendLine($"• NUI (HUD/โทรศัพท์/inventory) ใช้ CPU เฉลี่ย {plays.Average(m => D(m, "NuiCpu")):0.0}% / RAM {plays.Max(m => D(m, "NuiRamMB")):0} MB (ตัวเกม {plays.Where(m => D(m, "GameCpu") >= 0).Select(m => D(m, "GameCpu")).DefaultIfEmpty(-1).Average():0.0}%) จาก {plays.Count} รอบเล่น");

            var w = Fmo.Win;
            sb.AppendLine($"เครื่อง: {w?.Cpu} · {w?.Gpu} · RAM {w?.RamGB} GB · {w?.OSName} build {w?.Build} · FiveM channel {Channel()}");
            if (fail == 0 && err == 0 && stall == 0) sb.AppendLine("(ไม่พบปัญหาฝั่งเซิร์ฟเวอร์ใน log — ถ้ากระตุก น่าจะมาจากเครื่องผู้เล่นเอง)");
            return sb.ToString().TrimEnd();
        }

        public static List<Finding> ExtraFindings()
        {
            var f = new List<Finding>();
            string ch = Channel();
            if (ch == "canary") f.Add(new Finding("WARN", "FiveM", "Update channel = canary (เวอร์ชันทดสอบล่าสุด)", "canary อัปเดตทุกวันและมี bug/crash บ่อยกว่า — เปลี่ยนเป็น production ด้วย fivem.channel"));
            else if (ch == "beta") f.Add(new Finding("INFO", "FiveM", "Update channel = beta", "ถ้าเจอ crash แปลก ๆ ลองกลับไป production (fivem.channel)"));
            else if (ch != "") f.Add(new Finding("OK", "FiveM", "Update channel = " + ch));
            try
            {
                var (rm, _) = StaleStorage();
                double gb = rm.Sum(x => x.Bytes) / 1073741824.0;
                if (gb >= 1) f.Add(new Finding("INFO", "ดิสก์", $"ไฟล์เกมของ build/client เก่าใน game-storage ประมาณ {gb:0.0} GB ที่ไม่ได้ใช้", "หน้า เครื่องมือ > ล้างไฟล์ build เก่าของ FiveM"));
                double nui = NuiContexts().Where(x => (DateTime.Now - x.LastUsed).TotalDays > 30).Sum(x => x.MB);
                if (nui >= 200) f.Add(new Finding("INFO", "ดิสก์", $"NUI storage ของเซิร์ฟเวอร์ที่ไม่ได้เข้าเกิน 30 วัน {nui:0} MB", "หน้า เครื่องมือ > ล้าง NUI storage เก่า"));
            }
            catch { }
            try
            {
                var mods = ModsState();
                if (mods.Active > 0)
                {
                    // VRAM เต็มซ้ำ ๆ + มี mods = ผู้ต้องสงสัยอันดับต้น
                    var recent = PlayStats.History(); recent = recent.Skip(Math.Max(0, recent.Count - 6)).ToList();
                    int vramFull = recent.Count(p => (p["Flags"] as List<object> ?? new List<object>()).Any(x => Convert.ToString(x, Fmo.IC) == "VramFull"));
                    string big = string.Join(", ", mods.Files.Take(3).Select(x => $"{x.name} {x.bytes / 1048576.0:0} MB"));
                    f.Add(new Finding(vramFull >= 2 ? "WARN" : "INFO", "mods", $"มี mods ฝั่ง client {mods.Active} รายการ ({mods.ActiveBytes / 1073741824.0:0.0} GB) ใน FiveM.app\\mods — {big}" + (vramFull >= 2 ? $" · VRAM เต็ม {vramFull}/{recent.Count} ครั้งที่เล่นล่าสุด" : ""),
                        "ใช้ได้เฉพาะเซิร์ฟเวอร์ที่อนุญาต — texture/graphics mod เพิ่ม VRAM และเวลาโหลด ถ้า FPS ต่ำ/texture หาย ลองปิด (หน้า เครื่องมือ > Mods ฝั่ง client — ย้ายออก ไม่ลบ)") { ActionId = "mods-off", ActionLabel = "ปิด mods" });
                }
            }
            catch { }
            return f;
        }
    }
}
