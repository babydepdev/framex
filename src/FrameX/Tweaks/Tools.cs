using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using FrameX.Core;

namespace FrameX.Tweaks
{
    /// <summary>เครื่องมือภายนอก (PresentMon / NVIDIA Profile Inspector) — ดาวน์โหลดจาก GitHub release ทางการเมื่อผู้ใช้ยืนยันเท่านั้น</summary>
    public static class Tools
    {
        public static string Dir => Path.Combine(Fmo.Root, "tools");
        public static string PresentMonPath => Path.Combine(Dir, "PresentMon.exe");
        public static string NpiPath => Path.Combine(Dir, "npi", "nvidiaProfileInspector.exe");

        public sealed class Asset { public string Name, Url, Version; public double SizeMB; }

        internal static HttpClient Http()
        {
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            var h = new HttpClient { Timeout = TimeSpan.FromMinutes(5) };
            h.DefaultRequestHeaders.UserAgent.ParseAdd("FrameX/2.0");
            return h;
        }

        public static Asset LatestAsset(string repo, string pattern)
        {
            using (var h = Http())
            {
                string json = h.GetStringAsync($"https://api.github.com/repos/{repo}/releases/latest").GetAwaiter().GetResult();
                var rel = Json.Parse(json) as JObj ?? throw new FmoException("อ่านข้อมูล release ไม่ได้");
                foreach (var a in (rel["assets"] as List<object> ?? new List<object>()).OfType<JObj>())
                {
                    string name = a.Str("name");
                    if (!Regex.IsMatch(name ?? "", pattern, RegexOptions.IgnoreCase)) continue;
                    string url = a.Str("browser_download_url");
                    if (!url.StartsWith("https://github.com/" + repo + "/releases/download/", StringComparison.OrdinalIgnoreCase)) throw new FmoException("URL ดาวน์โหลดไม่ใช่ของ " + repo);
                    return new Asset { Name = name, Url = url, Version = rel.Str("tag_name"), SizeMB = Math.Round(Convert.ToDouble(a["size"] ?? 0L) / 1048576, 1) };
                }
                throw new FmoException($"ไม่พบไฟล์ที่ตรงกับ '{pattern}' ใน release ล่าสุดของ {repo}");
            }
        }

        /// <summary>
        /// โหลดทั้งไฟล์เข้าหน่วยความจำก่อน (GetByteArrayAsync) — HttpClient.Timeout จึงครอบคลุมทั้ง body
        /// (GetStreamAsync + CopyTo ค้างได้ไม่มีกำหนดถ้าอินเทอร์เน็ตหยุดกลางทาง) และไม่เหลือไฟล์ครึ่ง ๆ เมื่อล้มเหลว
        /// </summary>
        internal static void Download(string url, string dest)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(dest));
            byte[] data;
            using (var h = Http())
            {
                try { data = h.GetByteArrayAsync(url).GetAwaiter().GetResult(); }
                catch (TaskCanceledException) { throw new FmoException("ดาวน์โหลดไม่เสร็จภายในเวลาที่กำหนด (อินเทอร์เน็ตช้าหรือหลุด) — ลองใหม่"); }
            }
            File.WriteAllBytes(dest, data);
        }

        /// <summary>เปิดไฟล์แบบห้ามเขียน/ลบ/เปลี่ยนชื่อ ระหว่างที่ถือ handle ไว้ (กันสลับไฟล์ระหว่างตรวจ -> รัน)</summary>
        public static FileStream LockForExec(string path) => new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);

        // NVIDIA Profile Inspector ไม่มีลายเซ็นดิจิทัล -> จำ SHA256 ตอนดาวน์โหลดไว้ใน HKLM (เขียนได้เฉพาะ admin)
        // แล้วตรวจทุกครั้งก่อนรัน — โฟลเดอร์ tools ของโหมด portable ผู้ใช้ทั่วไปเขียนได้ จึงเชื่อไฟล์ในนั้นเฉย ๆ ไม่ได้
        public const string AppRegKey = "HKLM\\SOFTWARE\\FrameX";
        public const string LegacyAppRegKey = "HKLM\\SOFTWARE\\5M Optimizer";
        private const string NpiHashValue = "NpiSha256";

        private static string HashOf(Stream s)
        {
            s.Position = 0;
            using (var sha = SHA256.Create()) return BitConverter.ToString(sha.ComputeHash(s)).Replace("-", "");
        }

        /// <summary>
        /// คืน handle ที่ล็อกไฟล์ NPI ไว้หลังตรวจ hash ตรงกับที่บันทึกตอนดาวน์โหลด (ถือไว้จนรันเสร็จ)
        /// null = ยังไม่มีไฟล์ / throw = ไฟล์ถูกแก้ไขหรือไม่ได้ดาวน์โหลดผ่านโปรแกรม
        /// </summary>
        public static FileStream OpenVerifiedNpi()
        {
            if (!File.Exists(NpiPath)) return null;
            string want = Reg.Get(AppRegKey, NpiHashValue) as string;
            var fs = LockForExec(NpiPath);
            if (string.IsNullOrEmpty(want) || !string.Equals(HashOf(fs), want, StringComparison.OrdinalIgnoreCase))
            {
                fs.Dispose();
                throw new FmoException("nvidiaProfileInspector.exe ไม่ตรงกับไฟล์ที่โปรแกรมดาวน์โหลดไว้ (อาจถูกแก้ไข) — ไม่รัน ดาวน์โหลดใหม่ที่หน้า เครื่องมือ > NVIDIA Profile Inspector");
            }
            return fs;
        }

        public static string Sha256(string path)
        {
            using (var sha = SHA256.Create()) using (var f = File.OpenRead(path))
                return BitConverter.ToString(sha.ComputeHash(f)).Replace("-", "");
        }

        // ---------------------------------------------------------------- Authenticode (WinVerifyTrust)
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct WINTRUST_FILE_INFO { public uint cbStruct; public string pcwszFilePath; public IntPtr hFile; public IntPtr pgKnownSubject; }

        [StructLayout(LayoutKind.Sequential)]
        private struct WINTRUST_DATA
        {
            public uint cbStruct; public IntPtr pPolicyCallbackData; public IntPtr pSIPClientData; public uint dwUIChoice; public uint fdwRevocationChecks;
            public uint dwUnionChoice; public IntPtr pFile; public uint dwStateAction; public IntPtr hWVTStateData; public IntPtr pwszURLReference;
            public uint dwProvFlags; public uint dwUIContext; public IntPtr pSignatureSettings;
        }

        [DllImport("wintrust.dll", CharSet = CharSet.Unicode)]
        private static extern int WinVerifyTrust(IntPtr hwnd, [MarshalAs(UnmanagedType.LPStruct)] Guid action, ref WINTRUST_DATA data);

        public static bool SignatureValid(string path)
        {
            var fi = new WINTRUST_FILE_INFO { cbStruct = (uint)Marshal.SizeOf(typeof(WINTRUST_FILE_INFO)), pcwszFilePath = path };
            IntPtr pFi = Marshal.AllocHGlobal(Marshal.SizeOf(fi));
            try
            {
                Marshal.StructureToPtr(fi, pFi, false);
                var wd = new WINTRUST_DATA
                {
                    cbStruct = (uint)Marshal.SizeOf(typeof(WINTRUST_DATA)), dwUIChoice = 2 /*WTD_UI_NONE*/, fdwRevocationChecks = 0,
                    dwUnionChoice = 1 /*WTD_CHOICE_FILE*/, pFile = pFi, dwStateAction = 0, dwProvFlags = 0x80 /*WTD_REVOCATION_CHECK_NONE*/
                };
                var action = new Guid("00AAC56B-CD44-11d0-8CC2-00C04FC295EE");   // WINTRUST_ACTION_GENERIC_VERIFY_V2
                return WinVerifyTrust(IntPtr.Zero, action, ref wd) == 0;
            }
            finally { Marshal.FreeHGlobal(pFi); }
        }

        /// <summary>ลายเซ็นถูกต้องและ signer เป็น O=Intel Corporation</summary>
        public static bool IsIntelSigned(string path)
        {
            try
            {
                if (!File.Exists(path) || !SignatureValid(path)) return false;
                var cert = X509Certificate.CreateFromSignedFile(path);
                return Regex.IsMatch(cert.Subject, @"(^|,\s*)O=Intel Corporation(,|$)");
            }
            catch { return false; }
        }

        /// <summary>คืน path ของ PresentMon.exe — ตรวจลายเซ็น Intel ทุกครั้งก่อนรัน</summary>
        public static string EnsurePresentMon(Func<string, bool> confirm)
        {
            string dest = PresentMonPath;
            if (File.Exists(dest))
            {
                if (IsIntelSigned(dest)) return dest;
                Fmo.Log("PresentMon.exe ในเครื่องลายเซ็นไม่ถูกต้อง — ลบและดาวน์โหลดใหม่", LogLevel.WARN);
                File.Delete(dest);
            }
            var a = LatestAsset("GameTechDev/PresentMon", @"^PresentMon-[\d.]+-x64\.exe$");
            string msg = $"ต้องดาวน์โหลด PresentMon (เครื่องมือวัด FPS ฟรีของ Intel)\n\nไฟล์: {a.Name} ({a.SizeMB} MB) เวอร์ชัน {a.Version}\nจาก: github.com/GameTechDev/PresentMon\n\nดาวน์โหลดไหม?";
            if (confirm == null || !confirm(msg)) throw new FmoException("ยกเลิกการดาวน์โหลด");
            Fmo.Log("ดาวน์โหลด " + a.Url);
            string tmp = dest + ".download";
            Download(a.Url, tmp);
            if (!IsIntelSigned(tmp)) { try { File.Delete(tmp); } catch { } throw new FmoException("ลายเซ็นดิจิทัลของไฟล์ไม่ใช่ของ Intel Corporation — ลบไฟล์ทิ้งแล้ว"); }
            if (File.Exists(dest)) File.Delete(dest);
            File.Move(tmp, dest);
            Fmo.Log($"ติดตั้ง PresentMon แล้ว (ลงนามโดย Intel, SHA256 {Sha256(dest)}) -> {dest}", LogLevel.OK);
            return dest;
        }

        public static string EnsureNpi(Func<string, bool> confirm)
        {
            if (File.Exists(NpiPath))
            {
                try { using (OpenVerifiedNpi()) return NpiPath; }
                catch (FmoException e) { Fmo.Log(e.Message + " — จะดาวน์โหลดใหม่", LogLevel.WARN); }
            }
            var a = LatestAsset("Orbmu2k/nvidiaProfileInspector", @"^nvidiaProfileInspector.*\.zip$");
            string msg = $"ต้องดาวน์โหลด NVIDIA Profile Inspector (โปรแกรม open-source ยอดนิยม ไม่ใช่ของ NVIDIA)\n\nไฟล์: {a.Name} ({a.SizeMB} MB) เวอร์ชัน {a.Version}\nจาก: github.com/Orbmu2k/nvidiaProfileInspector\n\nดาวน์โหลดไหม?";
            if (confirm == null || !confirm(msg)) throw new FmoException("ยกเลิกการดาวน์โหลด");
            string zip = Path.Combine(Dir, "npi.zip");
            Fmo.Log("ดาวน์โหลด " + a.Url);
            Download(a.Url, zip);
            Fmo.Log($"  SHA256 {a.Name}: {Sha256(zip)} (เทียบกับหน้า release บน GitHub ได้)", LogLevel.WARN);
            string dir = Path.GetDirectoryName(NpiPath);
            if (Directory.Exists(dir)) Directory.Delete(dir, true);
            Directory.CreateDirectory(dir);
            string full = Path.GetFullPath(dir) + "\\";
            using (var z = ZipFile.OpenRead(zip))
                foreach (var e in z.Entries)
                {
                    if (string.IsNullOrEmpty(e.Name)) continue;
                    string outp = Path.GetFullPath(Path.Combine(dir, Path.GetFileName(e.FullName)));   // แบนโครงสร้าง + กัน zip-slip
                    if (!outp.StartsWith(full, StringComparison.OrdinalIgnoreCase)) continue;
                    e.ExtractToFile(outp, true);
                }
            File.Delete(zip);
            if (!File.Exists(NpiPath)) throw new FmoException("ไม่พบ nvidiaProfileInspector.exe ใน zip");
            string hash;
            using (var fs = LockForExec(NpiPath)) hash = HashOf(fs);
            Reg.Write(AppRegKey, NpiHashValue, Microsoft.Win32.RegistryValueKind.String, hash);
            Fmo.Log("ติดตั้ง NVIDIA Profile Inspector -> " + NpiPath + $" (SHA256 exe {hash})", LogLevel.OK);
            return NpiPath;
        }

        // ================================================================ Benchmark
        public sealed class Stats { public int Frames; public double AvgFps, Low1Fps, Low01Fps, AvgMs, MaxMs; }

        public static Stats FrameStats(string csv)
        {
            var lines = File.ReadAllLines(csv);
            if (lines.Length < 2) throw new FmoException("ไม่มีข้อมูลเฟรม (เกมอาจไม่ได้อยู่หน้าจอระหว่างวัด)");
            var head = lines[0].Split(',').Select(x => x.Trim()).ToList();
            int col = -1;
            foreach (var name in new[] { "MsBetweenPresents", "msBetweenPresents", "FrameTime", "MsBetweenDisplayChange" })
            { col = head.FindIndex(h => h.Equals(name, StringComparison.OrdinalIgnoreCase)); if (col >= 0) break; }
            if (col < 0) throw new FmoException("ไม่รู้จักรูปแบบ CSV (columns: " + string.Join(", ", head) + ")");
            var ft = new List<double>();
            foreach (var l in lines.Skip(1))
            {
                var parts = l.Split(',');
                if (parts.Length > col && double.TryParse(parts[col], NumberStyles.Float, CultureInfo.InvariantCulture, out double v) && v > 0 && v < 1000) ft.Add(v);
            }
            if (ft.Count < 30) throw new FmoException($"เฟรมน้อยเกินไป ({ft.Count})");
            var sorted = ft.OrderBy(x => x).ToArray();
            double Worst(double frac)
            {
                int start = (int)Math.Floor((1 - frac) * sorted.Length);
                start = Math.Min(start, sorted.Length - 1);
                return sorted.Skip(start).Average();   // เฉลี่ยของเฟรมที่ช้าที่สุด frac
            }
            double avg = ft.Average();
            return new Stats
            {
                Frames = ft.Count,
                AvgFps = Math.Round(1000 / avg, 1),
                Low1Fps = Math.Round(1000 / Worst(0.01), 1),
                Low01Fps = Math.Round(1000 / Worst(0.001), 1),
                AvgMs = Math.Round(avg, 2),
                MaxMs = Math.Round(sorted[sorted.Length - 1], 1)
            };
        }

        public static string BenchDir => Path.Combine(Fmo.Root, "benchmarks");
        private static string HistoryFile => Path.Combine(BenchDir, "history.json");

        public static List<JObj> History()
        {
            try { return File.Exists(HistoryFile) ? (Json.ReadFile(HistoryFile) as List<object> ?? new List<object>()).OfType<JObj>().ToList() : new List<JObj>(); }
            catch { return new List<JObj>(); }
        }

        public static JObj Benchmark(int seconds, string label, Func<string, bool> confirm, Func<bool> cancel = null)
        {
            string pm = EnsurePresentMon(confirm);
            var game = FiveM.GameProcesses();
            if (game.Count == 0) throw new FmoException("FiveM ยังไม่ได้เปิด — เข้าเซิร์ฟเวอร์ ยืนจุดเดิม แล้วกดวัด");
            string pname = game[0].ProcessName + ".exe";
            foreach (var g in game) g.Dispose();
            Directory.CreateDirectory(BenchDir);
            string ts = DateTime.Now.ToString("yyyyMMdd_HHmmss", Fmo.IC);
            string safe = Regex.Replace(label ?? "test", @"[^\w\-]", "_");
            string csv = Path.Combine(BenchDir, $"{ts}_{safe}.csv");
            string args = Native.JoinArgs("--process_name", pname, "--output_file", csv, "--timed", seconds.ToString(Fmo.IC), "--terminate_after_timed", "--stop_existing_session", "--session_name", "FrameX", "--no_console_stats");
            Fmo.Log($"วัด FPS {seconds} วินาที ({pname}) — สลับไปที่เกมแล้วเล่นตามปกติ", LogLevel.HEAD);
            var psi = new ProcessStartInfo(pm, args) { UseShellExecute = false, CreateNoWindow = true };
            Process p;
            // ล็อกไฟล์ก่อนตรวจลายเซ็น แล้วถือไว้จน process เริ่ม — กันสลับไฟล์ระหว่างตรวจกับรัน
            using (LockForExec(pm))
            {
                if (!IsIntelSigned(pm)) throw new FmoException("PresentMon.exe ลายเซ็นไม่ถูกต้อง — ไม่รัน");
                p = Process.Start(psi);
            }
            bool stoppedEarly = false;
            using (p)
            {
                var t0 = DateTime.Now;
                while (!p.WaitForExit(250))
                {
                    if ((DateTime.Now - t0).TotalSeconds > seconds + 30 || (cancel != null && cancel())) { stoppedEarly = true; try { p.Kill(); } catch { } break; }
                }
                if (!File.Exists(csv)) throw new FmoException($"PresentMon ไม่ได้สร้างไฟล์ผลลัพธ์ (exit {(p.HasExited ? p.ExitCode : -1)})");
            }
            // ถูกยกเลิก/หมดเวลา: ข้อมูลไม่ครบ ห้ามบันทึกลง history (จะทำให้เทียบก่อน/หลังผิด)
            if (stoppedEarly) throw new FmoException("หยุดวัดก่อนครบเวลา — ไม่บันทึกผล (ไฟล์ดิบอยู่ที่ " + csv + ")");
            var st = FrameStats(csv);
            var rec = new JObj
            {
                ["Time"] = DateTime.Now.ToString("s", Fmo.IC), ["Label"] = label, ["Seconds"] = (long)seconds, ["Process"] = pname,
                ["AvgFps"] = st.AvgFps, ["Low1Fps"] = st.Low1Fps, ["Low01Fps"] = st.Low01Fps, ["AvgMs"] = st.AvgMs, ["MaxMs"] = st.MaxMs, ["Frames"] = (long)st.Frames, ["Csv"] = csv
            };
            var hist = History();
            Fmo.Log($"ผล [{label}] : เฉลี่ย {st.AvgFps} FPS | 1% low {st.Low1Fps} | 0.1% low {st.Low01Fps} | frame time {st.AvgMs} ms (max {st.MaxMs})", LogLevel.OK);
            if (hist.Count > 0)
            {
                var prev = hist[hist.Count - 1];
                string Pct(double a, object b) { double bb = Convert.ToDouble(b ?? 0, Fmo.IC); if (bb == 0) return "n/a"; double x = (a - bb) / bb * 100; return (x >= 0 ? "+" : "") + x.ToString("0.0", Fmo.IC) + "%"; }
                Fmo.Log($"เทียบกับ [{prev.Str("Label")}] : เฉลี่ย {Pct(st.AvgFps, prev["AvgFps"])} | 1% low {Pct(st.Low1Fps, prev["Low1Fps"])} | 0.1% low {Pct(st.Low01Fps, prev["Low01Fps"])}", LogLevel.OK);
            }
            hist.Add(rec);
            Json.WriteFile(HistoryFile, hist);
            return rec;
        }

        // ================================================================ HTML report
        public static string Report()
        {
            string E(object s) => WebUtility.HtmlEncode(Convert.ToString(s, Fmo.IC) ?? "");
            var hw = Diagnostics.Detect();
            var diag = Diagnostics.Run(hw);
            var w = Fmo.Win;
            var sb = new StringBuilder();
            sb.Append("<!DOCTYPE html><html lang=\"th\"><head><meta charset=\"utf-8\"><title>FrameX Report</title><style>" +
                      "body{font-family:'Leelawadee UI','Segoe UI',sans-serif;background:#16161c;color:#e6e6eb;margin:32px;line-height:1.5}" +
                      "h1{color:#ff8c00;margin:0}h2{color:#ffa640;border-bottom:1px solid #333;padding-bottom:4px;margin-top:32px}" +
                      "table{border-collapse:collapse;width:100%;font-size:14px}td,th{padding:6px 10px;border-bottom:1px solid #2a2a33;text-align:left;vertical-align:top}" +
                      "th{color:#aaa;font-weight:600}.OK{color:#5ad278}.INFO{color:#8ab4ff}.WARN{color:#ffd24a}.BAD{color:#ff5a5a;font-weight:600}.muted{color:#888}" +
                      "</style></head><body>");
            sb.Append($"<h1>FrameX Report</h1><p class='muted'>{E(DateTime.Now.ToString("yyyy-MM-dd HH:mm", Fmo.IC))} &middot; {E(Environment.MachineName)} &middot; {E($"{w.OSName} {w.Display} build {w.Build}")}</p>");
            sb.Append("<h2>ฮาร์ดแวร์</h2><table>");
            void Row(string k, string v) => sb.Append($"<tr><th>{E(k)}</th><td>{v}</td></tr>");
            Row("CPU", E($"{hw.CpuName} ({hw.Cores}C/{hw.Logical}T)"));
            Row("RAM", E($"{hw.RamGB} GB {hw.RamType} @ {hw.RamSpeed} MT/s ({hw.RamModules} แถว)"));
            Row("GPU", string.Join("<br>", hw.Gpus.Select(g => E($"{g.Name} [driver {g.DriverVersion}] {g.ResX}x{g.ResY}@{g.RefreshNow}Hz"))));
            Row("ดิสก์ FiveM", E($"{hw.FiveMDrive} {hw.DiskType} {hw.DiskBus} (ว่าง {hw.FreeGB} GB)"));
            Row("VBS", E(hw.VbsRunning ? "ทำงาน" : "ไม่ทำงาน"));
            Row("โน้ตบุ๊ก", E(hw.IsLaptop ? "ใช่" : "ไม่ใช่"));
            sb.Append("</table><h2>ผลตรวจเครื่อง</h2><table><tr><th>ระดับ</th><th>หมวด</th><th>รายละเอียด</th><th>วิธีแก้</th></tr>");
            foreach (var d in diag) sb.Append($"<tr><td class='{d.Level}'>{d.Level}</td><td>{E(d.Area)}</td><td>{E(d.Message)}</td><td class='muted'>{E(d.Fix)}</td></tr>");
            sb.Append("</table><h2>สถานะ Tweak</h2><table><tr><th>ID</th><th>ชื่อ</th><th>เสี่ยง</th><th>สถานะ</th></tr>");
            foreach (var t in Catalog.All)
            {
                string st = Engine.State(t, Engine.MergeParams(t, null));
                string cls = st == Engine.StOn ? "OK" : st == Engine.StPartial ? "WARN" : "muted";
                sb.Append($"<tr><td>{E(t.Id)}</td><td>{E(t.Name)}</td><td>{E(t.Risk)}</td><td class='{cls}'>{E(st)}</td></tr>");
            }
            sb.Append("</table>");
            var bm = History();
            if (bm.Count > 0)
            {
                sb.Append("<h2>ผลวัด FPS</h2><table><tr><th>เวลา</th><th>Label</th><th>รอบ</th><th>เฉลี่ย</th><th>1% low</th><th>0.1% low</th><th>frame time</th><th>hitch/นาที</th><th>คอขวด</th><th>VRAM สูงสุด</th><th>tweak ที่ใช้อยู่</th></tr>");
                foreach (var b in bm)
                {
                    var mon = b["Monitor"] as JObj;
                    string vram = mon != null && Convert.ToDouble(mon["VramUsedMaxMB"] ?? -1L, Fmo.IC) > 0 ? $"{Convert.ToDouble(mon["VramUsedMaxMB"], Fmo.IC) / 1024:0.0}/{Convert.ToDouble(mon["VramTotalMB"] ?? 0L, Fmo.IC) / 1024:0.0} GB" : "";
                    string ci = b["Ci95"] != null && Convert.ToDouble(b["Ci95"], Fmo.IC) > 0 ? " ±" + E(b["Ci95"]) : "";
                    var tws = (b["Tweaks"] as List<object>)?.Count;
                    sb.Append($"<tr><td>{E(b["Time"])}</td><td>{E(b["Label"])}</td><td>{E(b["Runs"] ?? 1L)}</td><td>{E(b["AvgFps"])}{ci}</td><td>{E(b["Low1Fps"])}</td><td>{E(b["Low01Fps"])}</td><td>{E(b["AvgMs"])} ms</td><td>{E(b["SpikesPerMin"])} {E(b["Pattern"])}</td><td>{E(b["Bound"])}</td><td>{E(vram)}</td><td class='muted' title='{E(string.Join(", ", (b["Tweaks"] as List<object>) ?? new List<object>()))}'>{(tws.HasValue ? tws + " รายการ" : "")}</td></tr>");
                }
                sb.Append("</table>");
                // กราฟ frame time ของการวัด 2 ครั้งล่าสุด
                foreach (var b in bm.Skip(Math.Max(0, bm.Count - 2)))
                {
                    string csvf = b.Str("Csv");
                    if (string.IsNullOrEmpty(csvf) || !File.Exists(csvf)) continue;
                    try
                    {
                        var a = Perf.Analyze(csvf);
                        sb.Append($"<h3 style='color:#ccc;margin:18px 0 6px'>frame time [{E(b["Label"])}] {E(b["Time"])} — {E(Perf.PatternText(a))}</h3>");
                        sb.Append(Perf.FrameTimeSvg(a.FrameTimes));
                    }
                    catch { }
                }
            }
            var ab = Perf.AbHistory();
            if (ab.Count > 0)
            {
                sb.Append("<h2>A/B test ทีละ tweak</h2><table><tr><th>เวลา</th><th>Tweak</th><th>รอบ</th><th>FPS</th><th>1% low</th><th>ผล</th></tr>");
                foreach (var x in ab)
                {
                    string v = x.Str("Verdict") ?? "";
                    string cls = v.StartsWith("ช่วย") ? "OK" : v.StartsWith("ทำให้แย่") ? "WARN" : "muted";
                    sb.Append($"<tr><td>{E(x["Time"])}</td><td>{E(x["Tweak"])}</td><td>{E(x["Rounds"])}×{E(x["Seconds"])}s</td><td>{E(Stat.Signed(Convert.ToDouble(x["FpsPct"] ?? 0.0, Fmo.IC)))}%</td><td>{E(Stat.Signed(Convert.ToDouble(x["Low1Pct"] ?? 0.0, Fmo.IC)))}%</td><td class='{cls}'>{E(v)}</td></tr>");
                }
                sb.Append("</table>");
            }
            var net = Doctor.NetHistory();
            if (net.Count > 0)
            {
                sb.Append("<h2>ทดสอบเครือข่าย</h2><table><tr><th>เวลา</th><th>Label</th><th>เซิร์ฟเวอร์</th><th>ping</th><th>jitter</th><th>loss</th><th>เราเตอร์</th><th>net tweak</th></tr>");
                foreach (var x in net.Skip(Math.Max(0, net.Count - 20)))
                    sb.Append($"<tr><td>{E(x["Time"])}</td><td>{E(x["Label"])}</td><td>{E(x["Host"])}:{E(x["Port"])} ({E(x["Method"])})</td><td>{E(x["Avg"])} ms</td><td>{E(x["Jitter"])} ms</td><td>{E(x["Loss"])}%</td><td>{E(x["GatewayAvg"])} ms</td><td class='muted'>{E(string.Join(", ", (x["NetTweaks"] as List<object>) ?? new List<object>()))}</td></tr>");
                sb.Append("</table>");
            }
            try
            {
                var cr = Doctor.Crashes(30);
                sb.Append("<h2>Crash (30 วัน)</h2><table><tr><th>ระดับ</th><th>หมวด</th><th>รายละเอียด</th><th>วิธีแก้</th></tr>");
                foreach (var d in cr) sb.Append($"<tr><td class='{d.Level}'>{d.Level}</td><td>{E(d.Area)}</td><td>{E(d.Message)}</td><td class='muted'>{E(d.Fix)}</td></tr>");
                sb.Append("</table>");
            }
            catch { }
            try
            {
                var sv = FiveMInsight.ServerFindings(30);
                sb.Append("<h2>เซิร์ฟเวอร์ FiveM (จาก log 30 วัน)</h2><table><tr><th>ระดับ</th><th>หมวด</th><th>รายละเอียด</th><th>วิธีแก้</th></tr>");
                foreach (var d in sv) sb.Append($"<tr><td class='{d.Level}'>{d.Level}</td><td>{E(d.Area)}</td><td>{E(d.Message)}</td><td class='muted'>{E(d.Fix)}</td></tr>");
                sb.Append("</table>");
            }
            catch { }
            var bk = Backup.List();
            sb.Append($"<h2>Backup ({bk.Count})</h2><table>");
            foreach (var b in bk)
            {
                string tw = ""; try { tw = string.Join(", ", ((Json.ReadFile(b.FullName) as JObj)?["Tweaks"] as List<object> ?? new List<object>())); } catch { }
                sb.Append($"<tr><td>{E(b.Name)}</td><td class='muted'>{E(tw)}</td></tr>");
            }
            sb.Append("</table></body></html>");
            string dir = Path.Combine(Fmo.Root, "reports");
            Directory.CreateDirectory(dir);
            string file = Path.Combine(dir, "report_" + DateTime.Now.ToString("yyyyMMdd_HHmmss", Fmo.IC) + ".html");
            File.WriteAllText(file, sb.ToString(), new UTF8Encoding(false));
            Fmo.Log("สร้างรายงาน: " + file, LogLevel.OK);
            return file;
        }
    }
}
