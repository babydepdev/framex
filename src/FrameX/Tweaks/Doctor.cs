using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using FrameX.Core;

namespace FrameX.Tweaks
{
    /// <summary>วิเคราะห์ crash / ทดสอบเครือข่าย / ตรวจโปรแกรมที่ชนกับ FiveM</summary>
    public static class Doctor
    {
        // ================================================================ Crash analyzer
        private sealed class Sig { public Regex Re; public string Title, Fix; public Sig(string re, string t, string f) { Re = new Regex(re, RegexOptions.IgnoreCase); Title = t; Fix = f; } }

        private const string FixDriver = "อัปเดต/clean install driver การ์ดจอ (ใช้ DDU ถ้ายังเป็น), เอา overclock/undervolt GPU ออก, เปิด gpu.tdr, ปิด overlay";
        private const string FixVram = "ลด TextureQuality (กราฟิก 'Auto (ตาม VRAM)'), ลดความละเอียด, ปิดโปรแกรมที่ใช้ GPU (Chrome/Discord hardware acceleration)";
        private const string FixRam = "ตรวจ pagefile (ห้ามปิด — ตั้ง System managed), ปิดโปรแกรมกิน RAM, ถ้าเปิด XMP/EXPO แล้วยัง crash ลองปิดเพื่อทดสอบความเสถียร RAM";
        private const string FixFiles = "ล้าง cache FiveM แล้ว Verify ไฟล์ GTA V (Steam/Epic/Rockstar Launcher)";

        /// <summary>รหัส error ใน log ของ FiveM</summary>
        private static readonly Sig[] LogSigs =
        {
            new Sig(@"ERR_GFX_D3D_(INIT|NOFEATURELEVEL)", "DirectX เริ่มต้นไม่ได้ (ERR_GFX_D3D_INIT)", FixDriver + " — และปิด ReShade/ENB ในโฟลเดอร์ plugins"),
            new Sig(@"ERR_GFX_D3D_(DEFERRED_MEM|SWAPCHAIN_ALLOC\w*)", "การ์ดจอจองหน่วยความจำไม่ได้ (VRAM ไม่พอ)", FixVram),
            new Sig(@"ERR_GFX_STATE|DXGI_ERROR_DEVICE_(REMOVED|HUNG|RESET)", "driver การ์ดจอหยุดทำงานระหว่างเล่น (device removed/TDR)", FixDriver),
            new Sig(@"ERR_MEM_(EMBEDDEDALLOC_ALLOC|MULTIALLOC_FREE|VIRTUAL\w*)|out of memory|bad_alloc", "หน่วยความจำไม่พอ (RAM/pagefile)", FixRam),
            new Sig(@"ERR_STR_FAILURE|ERR_FIL_PACK_\d|ERR_FIL_\w+", "ไฟล์เกม/cache เสียหาย", FixFiles),
            new Sig(@"ERR_SYS_PURE_CALL|ERR_SYS_\w+", "เกมล่มจาก error ระบบภายใน", "อัปเดต FiveM, ล้าง cache, ถ้าเป็นเฉพาะเซิร์ฟเวอร์เดียวมักเป็น resource ของเซิร์ฟเวอร์"),
        };

        /// <summary>module ที่ทำให้ process เกมล่ม (Windows Event Log: Application Error 1000)</summary>
        private static readonly Sig[] ModSigs =
        {
            new Sig(@"^nv(wgf2um|wgf2umx|ldumd|oglv|warp|d3dum)", "driver NVIDIA", FixDriver),
            new Sig(@"^(amdxx|atidxx|amdxc|atiumd|aticfx|amdihk)", "driver AMD", FixDriver),
            new Sig(@"^igd(10|12|umd|ml)", "driver การ์ดจอ Intel", FixDriver),
            new Sig(@"^(d3d11|d3d12|dxgi|d3d10warp)\.dll", "DirectX (มักเกิดจาก driver หรือ overlay ที่ hook DirectX)", "ปิด overlay ทั้งหมด (Discord/Steam/NVIDIA/RTSS), ลบ ReShade, " + FixDriver),
            new Sig(@"^GameOverlayRenderer", "Steam overlay", "ปิด Steam overlay สำหรับ GTA V/FiveM"),
            new Sig(@"^DiscordHook", "Discord overlay", "Discord > Settings > Game Overlay > ปิด"),
            new Sig(@"^RTSSHooks|^RTSS", "RivaTuner (MSI Afterburner)", "ปิด RTSS หรือเพิ่ม FiveM เป็น Application detection level = None"),
            new Sig(@"^nvspcap|^NvCamera", "NVIDIA overlay / ShadowPlay", "NVIDIA App > ปิด In-game overlay"),
            new Sig(@"^(ReShade|dxgi_reshade)", "ReShade", "ลบไฟล์ ReShade ออกจาก FiveM.app\\plugins"),
            new Sig(@"^(graphics-hook|obs-)", "OBS game capture", "ใช้ Display capture แทน Game capture"),
            new Sig(@"^(citizen-|gta-|rage-|adhesive|CoreRT|conhost-v2|net\.dll|nui-|v8-|scripting-)", "ตัว FiveM เอง (resource/สคริปต์หรือไฟล์ FiveM)", "ล้าง cache, อัปเดต FiveM; ถ้าเกิดเฉพาะเซิร์ฟเวอร์เดียวแจ้งแอดมินเซิร์ฟเวอร์"),
            new Sig(@"^(ntdll|KERNELBASE|ucrtbase|msvcp|vcruntime)", "ไลบรารีระบบ (สาเหตุกว้าง: RAM ไม่เสถียร/overclock/โปรแกรม inject)", FixRam + ", ติดตั้ง Visual C++ Redistributable ล่าสุด"),
        };

        public static List<Finding> Crashes(int days = 30)
        {
            var f = new List<Finding>();
            var since = DateTime.Now.AddDays(-days);

            // ---- 1) Windows Event Log: Application Error (1000) ของ process FiveM
            var mods = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            int appCrashes = 0; DateTime? lastCrash = null;
            var codes = new Dictionary<string, int>();
            try
            {
                using (var log = new EventLog("Application"))
                {
                    var en = log.Entries;
                    for (int i = en.Count - 1, scanned = 0; i >= 0 && scanned < 20000; i--, scanned++)
                    {
                        EventLogEntry e;
                        try { e = en[i]; } catch { continue; }
                        if (e.TimeGenerated < since) break;
                        if ((e.InstanceId & 0xFFFF) != 1000 || !string.Equals(e.Source, "Application Error", StringComparison.OrdinalIgnoreCase)) continue;
                        var rs = e.ReplacementStrings ?? new string[0];
                        if (rs.Length < 4 || !(rs[0] ?? "").StartsWith("FiveM", StringComparison.OrdinalIgnoreCase)) continue;
                        appCrashes++;
                        if (lastCrash == null) lastCrash = e.TimeGenerated;
                        string mod = rs[3] ?? "?";
                        mods[mod] = mods.TryGetValue(mod, out int c) ? c + 1 : 1;
                        if (rs.Length > 6) { string code = (rs[6] ?? "").ToLowerInvariant(); codes[code] = codes.TryGetValue(code, out int cc) ? cc + 1 : 1; }
                    }
                }
            }
            catch (Exception e) { f.Add(new Finding("INFO", "Event Log", "อ่าน Application log ไม่ได้: " + e.Message)); }

            if (appCrashes == 0) f.Add(new Finding("OK", "Crash", $"ไม่พบ FiveM crash ใน Windows Event Log {days} วันล่าสุด"));
            else
            {
                f.Add(new Finding(appCrashes >= 5 ? "BAD" : "WARN", "Crash", $"FiveM crash {appCrashes} ครั้งใน {days} วัน (ล่าสุด {lastCrash:yyyy-MM-dd HH:mm})" +
                    (codes.Count > 0 ? " | exception: " + string.Join(", ", codes.OrderByDescending(x => x.Value).Take(3).Select(x => $"{CodeName(x.Key)}×{x.Value}")) : "")));
                foreach (var m in mods.OrderByDescending(x => x.Value).Take(5))
                {
                    var sig = ModSigs.FirstOrDefault(s => s.Re.IsMatch(m.Key));
                    f.Add(new Finding(m.Value >= 3 ? "BAD" : "WARN", "Crash", $"{m.Key} ×{m.Value} — {sig?.Title ?? "module อื่น (ไม่รู้จัก)"}", sig?.Fix ?? "ค้นชื่อ module นี้ — มักเป็นโปรแกรมที่ inject เข้าเกม (overlay/macro/RGB) ลองปิดแล้วเล่นใหม่"));
                }
            }

            // ---- 2) System log: TDR (Display 4101) + WHEA (ฮาร์ดแวร์ error)
            int tdr = 0, whea = 0;
            try
            {
                using (var log = new EventLog("System"))
                {
                    var en = log.Entries;
                    for (int i = en.Count - 1, scanned = 0; i >= 0 && scanned < 30000; i--, scanned++)
                    {
                        EventLogEntry e;
                        try { e = en[i]; } catch { continue; }
                        if (e.TimeGenerated < since) break;
                        int id = (int)(e.InstanceId & 0xFFFF);
                        if (id == 4101 && string.Equals(e.Source, "Display", StringComparison.OrdinalIgnoreCase)) tdr++;
                        else if (e.Source.IndexOf("WHEA", StringComparison.OrdinalIgnoreCase) >= 0) whea++;
                    }
                }
            }
            catch { }
            if (tdr > 0) f.Add(new Finding(tdr >= 3 ? "BAD" : "WARN", "GPU", $"driver การ์ดจอหยุดตอบสนองแล้วรีเซ็ต (TDR) {tdr} ครั้งใน {days} วัน", FixDriver + " ตรวจความร้อน GPU และ PSU"));
            if (whea > 0) f.Add(new Finding("BAD", "ฮาร์ดแวร์", $"WHEA hardware error {whea} ครั้งใน {days} วัน (CPU/RAM/PCIe รายงานข้อผิดพลาด)", "เอา overclock/undervolt/XMP ออกเพื่อทดสอบ, อัปเดต BIOS, ตรวจความร้อน — มักเป็นสาเหตุของ crash แบบสุ่ม"));

            // ---- 3) log ของ FiveM
            var fm = FiveM.Paths();
            var logDir = Path.Combine(fm.App, "logs");
            var hits = new Dictionary<Sig, int>(); var unknown = new Dictionary<string, int>();
            int logsRead = 0;
            if (Directory.Exists(logDir))
            {
                foreach (var file in new DirectoryInfo(logDir).GetFiles("CitizenFX_log_*.log").Where(x => x.LastWriteTime >= since).OrderByDescending(x => x.LastWriteTime).Take(20))
                {
                    string text = Tail(file.FullName, 2 * 1024 * 1024);
                    logsRead++;
                    foreach (var s in LogSigs) { int n = s.Re.Matches(text).Count; if (n > 0) hits[s] = (hits.TryGetValue(s, out int c) ? c : 0) + 1; }
                    foreach (Match m in Regex.Matches(text, @"\bERR_[A-Z0-9_]{4,}\b"))
                        if (!LogSigs.Any(s => s.Re.IsMatch(m.Value))) unknown[m.Value] = (unknown.TryGetValue(m.Value, out int c) ? c : 0) + 1;
                }
            }
            foreach (var h in hits.OrderByDescending(x => x.Value))
                f.Add(new Finding(h.Value >= 2 ? "BAD" : "WARN", "FiveM log", $"{h.Key.Title} — พบใน {h.Value}/{logsRead} log", h.Key.Fix));
            if (unknown.Count > 0) f.Add(new Finding("INFO", "FiveM log", "รหัส error อื่น: " + string.Join(", ", unknown.OrderByDescending(x => x.Value).Take(6).Select(x => x.Key)), "ค้นรหัสนี้ใน forum.cfx.re"));

            string crashDir = Path.Combine(fm.App, "crashes");
            if (Directory.Exists(crashDir))
            {
                int dumps = new DirectoryInfo(crashDir).GetFiles("*.dmp").Count(x => x.LastWriteTime >= since);
                if (dumps > 0) f.Add(new Finding("INFO", "FiveM", $"crash dump ของ FiveM {dumps} ไฟล์ใน {days} วัน ({FiveMInsight.Redact(crashDir)})", "ส่งไฟล์ .dmp ล่าสุดให้ทีม FiveM/แอดมินเซิร์ฟเวอร์ได้ถ้าต้องการให้ช่วยดู"));
            }
            if (!fm.Exists) f.Add(new Finding("INFO", "FiveM", "ไม่พบโฟลเดอร์ FiveM — ตรวจได้เฉพาะ Windows Event Log", "ตั้งโฟลเดอร์ FiveM ในเมนูเครื่องมือ"));
            else if (logsRead == 0) f.Add(new Finding("INFO", "FiveM log", $"ไม่มี log ของ FiveM ใน {days} วันล่าสุด"));
            return f;
        }

        private static string CodeName(string code)
        {
            switch (code.Replace("0x", ""))
            {
                case "c0000005": return "access violation";
                case "c0000409": return "stack buffer overrun";
                case "e06d7363": return "C++ exception";
                case "c000001d": return "illegal instruction";
                case "80000003": return "breakpoint";
                case "c0000374": return "heap corruption";
                default: return code;
            }
        }

        private static string Tail(string path, int bytes)
        {
            try
            {
                using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                {
                    if (fs.Length > bytes) fs.Seek(-bytes, SeekOrigin.End);
                    using (var r = new StreamReader(fs, Encoding.UTF8)) return r.ReadToEnd();
                }
            }
            catch { return ""; }
        }

        // ================================================================ Network test
        public sealed class NetResult
        {
            public string Target, Host, Method; public int Port, Sent, Lost;
            public double Avg = -1, Min = -1, Max = -1, Jitter = -1, LossPct;
            public NetResult Gateway;
        }

        private static string NetFile => Path.Combine(Tools.BenchDir, "network.json");

        /// <summary>target = ip / host / host:port / cfx.re/join/xxxx</summary>
        public static (string host, int port) Resolve(string target)
        {
            target = (target ?? "").Trim();
            if (target == "") throw new FmoException("ใส่ IP/โดเมนของเซิร์ฟเวอร์ (เช่น 1.2.3.4:30120) หรือ cfx.re/join/xxxxxx");
            var cfx = Regex.Match(target, @"(?:cfx\.re/join/)([a-z0-9]{4,10})\b", RegexOptions.IgnoreCase);
            if (cfx.Success)
            {
                ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
                using (var h = new System.Net.Http.HttpClient { Timeout = TimeSpan.FromSeconds(15) })
                {
                    h.DefaultRequestHeaders.UserAgent.ParseAdd("FrameX/2.0");
                    string json;
                    try { json = h.GetStringAsync("https://servers-frontend.fivem.net/api/servers/single/" + cfx.Groups[1].Value).GetAwaiter().GetResult(); }
                    catch (Exception e) { throw new FmoException("หา IP จาก cfx.re ไม่ได้ (" + Engine.Unwrap(e).Message + ") — ใส่ IP:port ของเซิร์ฟเวอร์แทน (ดูได้จาก F8 > console ตอนเข้าเซิร์ฟเวอร์)"); }
                    var ep = ((Json.Parse(json) as JObj)?.Obj("Data")?["connectEndPoints"] as List<object>)?.OfType<string>().FirstOrDefault();
                    if (string.IsNullOrEmpty(ep) || ep.StartsWith("http", StringComparison.OrdinalIgnoreCase))
                        throw new FmoException("เซิร์ฟเวอร์นี้ซ่อน IP จริง (ใช้ proxy ของ cfx.re) — ทดสอบได้เฉพาะเมื่อรู้ IP:port");
                    target = ep;
                }
            }
            var m = Regex.Match(target, @"^\[?([^\]\s/]+?)\]?(?::(\d{1,5}))?$");
            if (!m.Success) throw new FmoException("รูปแบบไม่ถูกต้อง: " + target);
            int port = m.Groups[2].Success ? int.Parse(m.Groups[2].Value, Fmo.IC) : 30120;
            return (m.Groups[1].Value, port);
        }

        private static NetResult Measure(string host, int port, int count, Func<bool> cancel, bool allowTcp = true)
        {
            var r = new NetResult { Host = host, Port = port, Method = "ICMP" };
            var rtt = new List<double>();
            using (var ping = new Ping())
            {
                for (int i = 0; i < count; i++)
                {
                    if (cancel?.Invoke() == true) break;
                    r.Sent++;
                    try { var rep = ping.Send(host, 1000); if (rep.Status == IPStatus.Success) rtt.Add(rep.RoundtripTime); else r.Lost++; }
                    catch { r.Lost++; }
                    Thread.Sleep(100);
                }
            }
            if (rtt.Count == 0 && allowTcp && port > 0)
            {
                // ICMP ถูกบล็อก -> จับเวลา TCP connect ไปที่พอร์ตของเซิร์ฟเวอร์ (FiveM เปิด TCP+UDP พอร์ตเดียวกัน)
                r = new NetResult { Host = host, Port = port, Method = "TCP" };
                for (int i = 0; i < Math.Min(count, 30); i++)
                {
                    if (cancel?.Invoke() == true) break;
                    r.Sent++;
                    var sw = Stopwatch.StartNew();
                    try
                    {
                        using (var c = new TcpClient())
                        {
                            var t = c.ConnectAsync(host, port);
                            if (t.Wait(1500) && c.Connected) rtt.Add(sw.Elapsed.TotalMilliseconds); else r.Lost++;
                        }
                    }
                    catch { r.Lost++; }
                    Thread.Sleep(200);
                }
            }
            if (rtt.Count > 0)
            {
                r.Avg = Math.Round(rtt.Average(), 1); r.Min = Math.Round(rtt.Min(), 1); r.Max = Math.Round(rtt.Max(), 1);
                r.Jitter = rtt.Count > 1 ? Math.Round(rtt.Zip(rtt.Skip(1), (a, b) => Math.Abs(b - a)).Average(), 1) : 0;
            }
            r.LossPct = r.Sent == 0 ? 0 : Math.Round(r.Lost * 100.0 / r.Sent, 1);
            return r;
        }

        private static string Gateway(out bool wifi, out string adapter)
        {
            wifi = false; adapter = "";
            foreach (var ni in NetworkInterface.GetAllNetworkInterfaces().Where(n => n.OperationalStatus == OperationalStatus.Up && n.NetworkInterfaceType != NetworkInterfaceType.Loopback))
            {
                var gw = ni.GetIPProperties().GatewayAddresses.Select(g => g.Address).FirstOrDefault(a => a.AddressFamily == AddressFamily.InterNetwork && !a.Equals(IPAddress.Any));
                if (gw == null) continue;
                wifi = ni.NetworkInterfaceType == NetworkInterfaceType.Wireless80211;
                adapter = ni.Description;
                return gw.ToString();
            }
            return null;
        }

        public static (NetResult res, List<Finding> findings) NetTest(string target, string label, int count = 60, Func<bool> cancel = null)
        {
            var (host, port) = Resolve(target);
            Fmo.Log($"ทดสอบเครือข่ายไป {host}:{port} ({count} ครั้ง) ...", LogLevel.HEAD);
            var r = Measure(host, port, count, cancel);
            r.Target = target;
            string gw = Gateway(out bool wifi, out string adapter);
            if (gw != null) r.Gateway = Measure(gw, 0, 30, cancel, allowTcp: false);

            var f = new List<Finding>();
            if (r.Avg < 0) f.Add(new Finding("BAD", "เครือข่าย", $"ติดต่อ {host}:{port} ไม่ได้เลย (ทั้ง ping และ TCP)", "ตรวจ IP/port ของเซิร์ฟเวอร์, firewall, หรือเซิร์ฟเวอร์อาจปิดอยู่"));
            else
            {
                string lvl = r.LossPct >= 2 || r.Jitter >= 15 || r.Avg >= 150 ? "BAD" : r.LossPct > 0 || r.Jitter >= 6 || r.Avg >= 80 ? "WARN" : "OK";
                f.Add(new Finding(lvl, "เซิร์ฟเวอร์", $"{host}:{port} ({r.Method}) ping เฉลี่ย {r.Avg} ms (ต่ำสุด {r.Min} / สูงสุด {r.Max}) | jitter {r.Jitter} ms | loss {r.LossPct}%",
                    r.Method == "TCP" ? "เซิร์ฟเวอร์บล็อก ping — วัดจากเวลาเชื่อมต่อ TCP แทน (สูงกว่า ping จริงเล็กน้อย)" : ""));
                if (r.LossPct > 0) f.Add(new Finding("WARN", "เซิร์ฟเวอร์", $"packet loss {r.LossPct}% — จะเห็นรถ/คนวาร์ป, ยิงไม่เข้า", "ถ้า gateway ไม่มี loss = ปัญหาอยู่ที่ ISP/เส้นทางไปเซิร์ฟเวอร์ (ลองเปลี่ยน DNS ไม่ช่วยเรื่องนี้)"));
            }
            if (r.Gateway != null && r.Gateway.Avg >= 0)
            {
                var g = r.Gateway;
                bool localBad = g.LossPct > 0 || g.Jitter >= 5 || g.Avg >= 10;
                f.Add(new Finding(localBad ? "WARN" : "OK", "เราเตอร์", $"ping ไปเราเตอร์ ({gw}) {g.Avg} ms | jitter {g.Jitter} ms | loss {g.LossPct}%",
                    localBad ? "ปัญหาอยู่ในบ้าน (Wi-Fi/เราเตอร์/สาย) — ใช้สาย LAN, รีสตาร์ตเราเตอร์, ปิดการดาวน์โหลดในเครื่องอื่น" : "เครือข่ายในบ้านปกติ — ถ้า ping ไปเซิร์ฟเวอร์สูง เป็นที่ระยะทาง/ISP"));
            }
            if (wifi) f.Add(new Finding("WARN", "เครือข่าย", $"เชื่อมต่อผ่าน Wi-Fi ({adapter})", "Wi-Fi มี jitter และ loss สูงกว่าสาย LAN — ใช้สาย LAN ถ้าทำได้"));

            // ---- ประวัติ + เทียบกับครั้งก่อน (เป้าหมายเดียวกัน)
            var hist = NetHistory();
            var prev = hist.LastOrDefault(x => string.Equals(x.Str("Host"), host, StringComparison.OrdinalIgnoreCase) && x["Avg"] != null && Json.Num(x["Avg"], -1) >= 0);
            var netTweaks = Catalog.All.Where(t => t.Category == "Network").Where(t => { try { return Engine.State(t, Engine.MergeParams(t, Drift.Load().Obj(t.Id)?.Obj("params"))) == Engine.StOn; } catch { return false; } }).Select(t => (object)t.Id).ToList();
            if (prev != null && r.Avg >= 0)
            {
                double pa = Json.Num(prev["Avg"]), pj = Json.Num(prev["Jitter"]), pl = Json.Num(prev["Loss"]);
                double d = r.Avg - pa;
                bool same = Math.Abs(d) < Math.Max(3, pa * 0.05) && Math.Abs(r.Jitter - pj) < 2 && Math.Abs(r.LossPct - pl) < 1;
                f.Add(new Finding(same ? "INFO" : d < 0 ? "OK" : "WARN", "เทียบ", $"เทียบกับ [{prev.Str("Label")}] {prev.Str("Time")}: ping {Stat.Signed(d)} ms, jitter {Stat.Signed(r.Jitter - pj)} ms, loss {Stat.Signed(r.LossPct - pl)}% — {(same ? "ไม่มีผลชัดเจน" : d < 0 ? "ดีขึ้น" : "แย่ลง")}",
                    "ping ขึ้นกับเวลา/ภาระของ ISP — วัดช่วงเวลาใกล้กันเพื่อเทียบ tweak net.*"));
            }
            hist.Add(new JObj
            {
                ["Time"] = DateTime.Now.ToString("s", Fmo.IC), ["Label"] = label ?? "test", ["Target"] = target, ["Host"] = host, ["Port"] = (long)port, ["Method"] = r.Method,
                ["Avg"] = r.Avg, ["Min"] = r.Min, ["Max"] = r.Max, ["Jitter"] = r.Jitter, ["Loss"] = r.LossPct,
                ["GatewayAvg"] = r.Gateway?.Avg ?? -1.0, ["GatewayJitter"] = r.Gateway?.Jitter ?? -1.0, ["Wifi"] = wifi, ["NetTweaks"] = netTweaks
            });
            Directory.CreateDirectory(Tools.BenchDir);
            Json.WriteFile(NetFile, hist);
            foreach (var x in f) Fmo.Log($"  [{x.Level}] {x.Area}: {x.Message}", x.Level == "BAD" ? LogLevel.ERR : x.Level == "WARN" ? LogLevel.WARN : LogLevel.OK);
            return (r, f);
        }

        public static List<JObj> NetHistory()
        {
            try { return File.Exists(NetFile) ? (Json.ReadFile(NetFile) as List<object> ?? new List<object>()).OfType<JObj>().ToList() : new List<JObj>(); }
            catch { return new List<JObj>(); }
        }

        // ================================================================ โปรแกรมที่ชน / overlay / inject
        private static readonly (string proc, string name, string fix, string level)[] Conflicts =
        {
            ("RTSS", "RivaTuner Statistics Server (overlay ของ MSI Afterburner)", "hook DirectX ของเกม — ปิดตอนเล่น หรือตั้ง FiveM_*GTAProcess เป็น detection level None", "WARN"),
            ("MSIAfterburner", "MSI Afterburner", "ถ้าตั้ง overclock/undervolt GPU ไว้และเกม crash ให้ลอง reset เป็นค่าเริ่มต้น", "INFO"),
            ("GameOverlayUI", "Steam overlay", "ปิด Steam overlay ของ GTA V", "INFO"),
            ("NVIDIA Overlay", "NVIDIA overlay (ShadowPlay/Instant Replay)", "NVIDIA App > ปิด In-game overlay และ Instant Replay (บันทึกเบื้องหลังกิน GPU encoder)", "WARN"),
            ("NVIDIA Share", "NVIDIA overlay (GeForce Experience)", "ปิด In-game overlay ใน GeForce Experience", "WARN"),
            ("iCUE", "Corsair iCUE", "โปรแกรม RGB มักทำให้กระตุกเป็นจังหวะ (polling sensor/USB) — ปิดตอนเล่นหรือใช้ hardware lighting", "WARN"),
            ("ArmouryCrate", "ASUS Armoury Crate", "ทำให้ DPC/กระตุกเป็นจังหวะในหลายเครื่อง — ปิด Aura sync / ถอนการติดตั้งถ้าไม่จำเป็น", "WARN"),
            ("ArmouryCrate.Service", "ASUS Armoury Crate service", "ทำให้ DPC/กระตุกเป็นจังหวะในหลายเครื่อง", "WARN"),
            ("LightingService", "ASUS Aura Lighting service", "polling RGB เป็นรอบ — ปิดตอนเล่น", "WARN"),
            ("lghub", "Logitech G HUB", "ปิด LIGHTSYNC/Game integration ถ้าไม่ใช้", "INFO"),
            ("Razer Synapse", "Razer Synapse", "ปิด Chroma Connect/มอดูลที่ไม่ใช้", "INFO"),
            ("RazerCentralService", "Razer Central", "ปิดมอดูลที่ไม่ใช้", "INFO"),
            ("NZXT CAM", "NZXT CAM", "overlay + polling sensor — ปิด overlay ตอนเล่น", "WARN"),
            ("SignalRgb", "SignalRGB", "ใช้ CPU/USB ต่อเนื่อง — ปิดตอนเล่น", "WARN"),
            ("wallpaper32", "Wallpaper Engine", "ตั้งให้ pause เมื่อมีโปรแกรม fullscreen", "WARN"),
            ("wallpaper64", "Wallpaper Engine", "ตั้งให้ pause เมื่อมีโปรแกรม fullscreen", "WARN"),
            ("obs64", "OBS Studio", "ถ้าไม่ได้สตรีม ให้ปิด (Game capture hook เข้าเกม)", "INFO"),
            ("Medal", "Medal.tv", "บันทึกคลิปเบื้องหลังใช้ GPU encoder + hook เกม — ปิดถ้าไม่ใช้", "WARN"),
            ("Overwolf", "Overwolf", "overlay inject เข้าเกม — ปิดตอนเล่น FiveM", "WARN"),
            ("XboxPcAppFT", "Xbox app", "", "INFO"),
            ("HWiNFO64", "HWiNFO (sensor polling)", "ตั้ง polling period ≥ 2000 ms ระหว่างเล่น", "INFO"),
            ("AIDA64", "AIDA64 (sensor polling)", "ปิดตอนเล่น — อ่าน sensor ถี่ทำให้กระตุก", "INFO"),
            ("CCleaner64", "CCleaner (monitor เบื้องหลัง)", "ปิด Smart Cleaning", "INFO"),
        };

        public static List<Finding> ConflictFindings()
        {
            var f = new List<Finding>();
            var running = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var p in Process.GetProcesses()) { try { running.Add(p.ProcessName); } catch { } finally { p.Dispose(); } }
            foreach (var g in Conflicts.Where(c => running.Contains(c.proc)).GroupBy(c => c.name))
            {
                var c = g.First();
                f.Add(new Finding(c.level, "โปรแกรม", $"{c.name} กำลังทำงาน", c.fix));
            }
            if (running.Contains("Discord"))
            {
                bool? overlay = null;
                try
                {
                    string st = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "discord", "settings.json");
                    if (File.Exists(st)) { var o = Json.ReadFile(st) as JObj; if (o?["enableHardwareAcceleration"] is bool hw && hw) f.Add(new Finding("INFO", "โปรแกรม", "Discord เปิด Hardware acceleration (ใช้ VRAM/GPU)", "Discord > Settings > Advanced > ปิด Hardware Acceleration ถ้า VRAM ใกล้เต็ม")); if (o?["OVERLAY"] is bool ov) overlay = ov; }
                }
                catch { }
                f.Add(new Finding(overlay == false ? "OK" : "INFO", "โปรแกรม", "Discord กำลังทำงาน" + (overlay == false ? " (overlay ปิด)" : overlay == true ? " (overlay เปิด)" : ""), overlay == false ? "" : "Discord > Settings > Game Overlay > ปิด (overlay hook DirectX ของเกม)"));
            }

            // ---- antivirus ตัวอื่น (SecurityCenter2)
            try
            {
                var av = Wmi.TryQuery("SELECT displayName, productState FROM AntiVirusProduct", "root\\SecurityCenter2")
                    .Select(o => new { Name = Convert.ToString(o["displayName"], Fmo.IC) ?? "", State = Convert.ToInt64(o["productState"] ?? 0L, Fmo.IC) })
                    .Where(x => x.Name.IndexOf("Defender", StringComparison.OrdinalIgnoreCase) < 0 && ((x.State >> 12) & 0xF) == 1).ToList();
                foreach (var a in av) f.Add(new Finding("WARN", "Antivirus", $"{a.Name} ทำงานอยู่ (ไม่ใช่ Defender)", "เพิ่มโฟลเดอร์ FiveM (%LOCALAPPDATA%\\FiveM) เป็น exclusion ในโปรแกรมนี้เอง — fivem.defender ใช้ได้เฉพาะ Windows Defender"));
            }
            catch { }

            // ---- ReShade / ENB / mod ใน FiveM.app
            var fm = FiveM.Paths();
            if (fm.Exists)
            {
                string plugins = Path.Combine(fm.App, "plugins");
                if (Directory.Exists(plugins))
                {
                    var files = Directory.GetFiles(plugins).Select(Path.GetFileName).ToList();
                    var hooks = files.Where(n => Regex.IsMatch(n, @"^(dxgi|d3d11|d3d12|dinput8)\.dll$|reshade|enb", RegexOptions.IgnoreCase)).ToList();
                    if (hooks.Count > 0) f.Add(new Finding("WARN", "FiveM", $"มี ReShade/ENB/graphics hook ในโฟลเดอร์ plugins: {string.Join(", ", hooks.Take(5))}", "ReShade กิน FPS 10-40% และเป็นสาเหตุ crash ERR_GFX_D3D_INIT — ย้ายออกเพื่อทดสอบ"));
                    else if (files.Count > 0) f.Add(new Finding("INFO", "FiveM", $"มีไฟล์ใน plugins {files.Count} ไฟล์"));
                }
                string mods = Path.Combine(fm.App, "mods");
                double mb = SafeDelete.SizeMB(mods);
                if (mb > 500) f.Add(new Finding("INFO", "FiveM", $"โฟลเดอร์ mods ขนาด {mb / 1024:0.0} GB", "mod กราฟิก/texture ความละเอียดสูงเพิ่มการใช้ VRAM — ถ้า VRAM เต็มให้ลองถอดออก"));
            }
            if (f.Count == 0) f.Add(new Finding("OK", "โปรแกรม", "ไม่พบ overlay/โปรแกรม RGB/antivirus อื่นที่มักชนกับ FiveM"));
            return f;
        }
    }
}
