using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using FrameX.Core;

namespace FrameX.Tweaks
{
    /// <summary>
    /// วัดความเร็ว DNS หลายเจ้า (ส่ง query UDP ตรง ๆ ไม่ใช้ cache ของ Windows) แล้วแนะนำตัวที่เร็ว+เสถียรสุด
    /// ใช้ชื่อโดเมนที่ FiveM ใช้จริง + ชื่อสุ่ม (วัดตอนไม่มีใน cache ของ DNS เจ้านั้น)
    /// </summary>
    public static class DnsBench
    {
        public sealed class Result
        {
            public string Name; public string[] Servers;
            public double MedianMs = -1, ColdMs = -1; public int Sent, Failed;
            public bool Current;
            public double Score => MedianMs < 0 ? double.MaxValue : MedianMs * 0.6 + (ColdMs < 0 ? 1000 : ColdMs) * 0.4 + 400.0 * Failed / Math.Max(1, Sent);
        }

        public static readonly (string name, string[] servers)[] Providers =
        {
            ("Cloudflare", new[] { "1.1.1.1", "1.0.0.1" }),
            ("Google", new[] { "8.8.8.8", "8.8.4.4" }),
            ("Quad9", new[] { "9.9.9.9", "149.112.112.112" }),
            ("OpenDNS", new[] { "208.67.222.222", "208.67.220.220" }),
        };

        private static readonly string[] Domains = { "cfx.re", "servers-frontend.fivem.net", "runtime.fivem.net", "discord.com", "google.com" };

        /// <summary>DNS ที่เครื่องใช้อยู่ตอนนี้ (IPv4 ของการ์ดที่เชื่อมต่อ)</summary>
        public static string[] CurrentServers()
        {
            try
            {
                return Wmi.TryQuery("SELECT DNSServerSearchOrder FROM Win32_NetworkAdapterConfiguration WHERE IPEnabled = TRUE")
                    .SelectMany(o => o["DNSServerSearchOrder"] as string[] ?? new string[0])
                    .Where(s => IPAddress.TryParse(s, out var ip) && ip.AddressFamily == AddressFamily.InterNetwork)
                    .Distinct().Take(2).ToArray();
            }
            catch { return new string[0]; }
        }

        private static byte[] Query(ushort id, string name)
        {
            var b = new List<byte> { (byte)(id >> 8), (byte)id, 0x01, 0x00, 0, 1, 0, 0, 0, 0, 0, 0 };   // RD=1, QDCOUNT=1
            foreach (var label in name.Split('.')) { b.Add((byte)label.Length); b.AddRange(System.Text.Encoding.ASCII.GetBytes(label)); }
            b.AddRange(new byte[] { 0, 0, 1, 0, 1 });   // root, QTYPE=A, QCLASS=IN
            return b.ToArray();
        }

        /// <summary>เวลาตอบ (ms) หรือ -1 ถ้า timeout/ผิดรูปแบบ — NXDOMAIN นับว่าตอบ</summary>
        private static double Ask(string server, string name, int timeoutMs = 1500)
        {
            var rnd = new Random();
            ushort id = (ushort)rnd.Next(1, 65535);
            try
            {
                using (var u = new UdpClient(AddressFamily.InterNetwork))
                {
                    u.Client.ReceiveTimeout = timeoutMs;
                    var ep = new IPEndPoint(IPAddress.Parse(server), 53);
                    var q = Query(id, name);
                    var sw = Stopwatch.StartNew();
                    u.Send(q, q.Length, ep);
                    while (sw.ElapsedMilliseconds < timeoutMs)
                    {
                        var from = new IPEndPoint(IPAddress.Any, 0);
                        byte[] r = u.Receive(ref from);
                        if (!from.Address.Equals(ep.Address) || r.Length < 12) continue;
                        if (((r[0] << 8) | r[1]) != id || (r[2] & 0x80) == 0) continue;   // ต้องเป็นคำตอบของ query นี้
                        int rcode = r[3] & 0x0F;
                        return rcode == 0 || rcode == 3 ? sw.Elapsed.TotalMilliseconds : -1;
                    }
                }
            }
            catch { }
            return -1;
        }

        private static double Median(List<double> v)
        {
            if (v.Count == 0) return -1;
            var s = v.OrderBy(x => x).ToList();
            return s.Count % 2 == 1 ? s[s.Count / 2] : (s[s.Count / 2 - 1] + s[s.Count / 2]) / 2;
        }

        public static List<Result> Run(Action<string> step = null, Func<bool> cancel = null, int rounds = 3)
        {
            var cur = CurrentServers();
            var list = Providers.Select(p => new Result { Name = p.name, Servers = p.servers }).ToList();
            if (cur.Length > 0)
            {
                var same = list.FirstOrDefault(r => r.Servers.Intersect(cur).Any());
                if (same != null) same.Current = true;
                else list.Insert(0, new Result { Name = "ที่ใช้อยู่ตอนนี้", Servers = cur, Current = true });
            }
            foreach (var r in list)
            {
                if (cancel?.Invoke() == true) break;
                step?.Invoke($"วัด {r.Name} ({r.Servers[0]})");
                var warm = new List<double>(); var cold = new List<double>();
                Ask(r.Servers[0], "cfx.re");   // อุ่นเครื่อง (ARP/route) ไม่นับ
                for (int i = 0; i < rounds; i++)
                    foreach (var d in Domains)
                    {
                        double ms = Ask(r.Servers[0], d); r.Sent++;
                        if (ms < 0) r.Failed++; else warm.Add(ms);
                    }
                for (int i = 0; i < 3; i++)
                {
                    // ชื่อสุ่ม = ไม่มีใน cache ของ DNS เจ้านั้น -> วัดความเร็วตอนต้องไปถามต่อจริง
                    double ms = Ask(r.Servers[0], "fmo" + Guid.NewGuid().ToString("N").Substring(0, 10) + ".cfx.re"); r.Sent++;
                    if (ms < 0) r.Failed++; else cold.Add(ms);
                }
                r.MedianMs = Median(warm); r.ColdMs = Median(cold);
            }
            return list.OrderBy(r => r.Score).ToList();
        }

        public static Result Best(List<Result> rs) => rs.FirstOrDefault(r => r.MedianMs >= 0 && r.Failed * 5 < Math.Max(1, r.Sent));

        public static List<Finding> Findings(List<Result> rs)
        {
            var f = new List<Finding>();
            var best = Best(rs);
            var cur = rs.FirstOrDefault(r => r.Current);
            foreach (var r in rs)
            {
                string lv = r == best ? "OK" : r.MedianMs < 0 ? "BAD" : r.Failed > 0 ? "WARN" : "INFO";
                string msg = r.MedianMs < 0 ? "ไม่ตอบ (อาจถูกบล็อกโดยเครือข่ายที่ใช้)" :
                    $"ปกติ {r.MedianMs:0} ms · ไม่มีใน cache {(r.ColdMs < 0 ? "-" : r.ColdMs.ToString("0"))} ms · หลุด {r.Failed}/{r.Sent}";
                f.Add(new Finding(lv, (r.Current ? "● " : "") + r.Name, msg, r == best ? "เร็วที่สุด" : ""));
            }
            if (best == null) f.Insert(0, new Finding("BAD", "DNS", "ไม่มี DNS ไหนตอบเลย — ตรวจการเชื่อมต่ออินเทอร์เน็ต", ""));
            else if (cur != null && (cur == best || cur.Score - best.Score < 8))
                f.Insert(0, new Finding("OK", "สรุป", $"DNS ที่ใช้อยู่ ({cur.Name}) เร็วพอแล้ว — ไม่ต้องเปลี่ยน", ""));
            else
                f.Insert(0, new Finding("INFO", "สรุป", $"แนะนำ {best.Name} ({string.Join(", ", best.Servers)}) เร็วกว่าที่ใช้อยู่" +
                    (cur != null && cur.MedianMs >= 0 ? $" ~{cur.MedianMs - best.MedianMs:0} ms ต่อครั้ง" : ""), "มีผลกับเวลาเข้าเซิร์ฟเวอร์/โหลด resource ไม่ได้ลด ping ในเกม"));
            return f;
        }

        /// <summary>ควรเสนอให้เปลี่ยนไหม (ดีกว่าที่ใช้อยู่ชัดเจน)</summary>
        public static bool ShouldSwitch(List<Result> rs)
        {
            var best = Best(rs); var cur = rs.FirstOrDefault(r => r.Current);
            return best != null && best != cur && (cur == null || cur.Score - best.Score >= 8);
        }
    }
}
