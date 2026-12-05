using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using FrameX.Core;

namespace FrameX.Tweaks
{
    /// <summary>
    /// โค้ดแชร์ชุดตั้งค่า (ส่งให้เพื่อนทาง Discord/LINE): FX1-&lt;base64url(deflate(json))&gt; (เดิม 5MO1-)
    /// เก็บเฉพาะ tweak ที่เปิด + param ที่ต่างจากค่าเริ่ม และตัด param ที่เป็น path ของเครื่อง (ส่วนตัว + เสี่ยง) ทิ้งทั้งขาออกและขาเข้า
    /// </summary>
    public static class Share
    {
        private const string Prefix = "FX1-", LegacyPrefix = "5MO1-";   // โค้ดเดิม (ก่อน 2.2) ยังนำเข้าได้
        public static bool LooksLikeCode(string s) => s != null && (s.Contains(Prefix) || s.Contains(LegacyPrefix));
        private const int MaxCode = 32 * 1024, MaxJson = 256 * 1024;

        /// <summary>param ที่ไม่แชร์: path ในเครื่อง / รายชื่อ exe / ค่าที่ผูกกับเครื่องคนส่ง</summary>
        private static bool Personal(string key) =>
            key.IndexOf("Path", StringComparison.OrdinalIgnoreCase) >= 0 || key.Equals("ProcessNames", StringComparison.OrdinalIgnoreCase) ||
            key.Equals("Adapter", StringComparison.OrdinalIgnoreCase) || key.Equals("Device", StringComparison.OrdinalIgnoreCase) ||
            key.Equals("Drive", StringComparison.OrdinalIgnoreCase);

        private static JObj Minimal(JObj cfg)
        {
            var tw = new JObj();
            foreach (var t in Catalog.All)
            {
                if (!Engine.Enabled(cfg, t.Id)) continue;
                var p = Engine.ParamsOf(cfg, t.Id) ?? new JObj();
                var diff = new JObj();
                foreach (var kv in p)
                {
                    if (Personal(kv.Key)) continue;
                    if (Json.Serialize(kv.Value, false) != Json.Serialize(t.Params[kv.Key], false)) diff[kv.Key] = Json.DeepCopy(kv.Value);
                }
                var e = new JObj { ["enabled"] = true };
                if (diff.Count > 0) e["params"] = diff;
                tw[t.Id] = e;
            }
            return new JObj { ["name"] = cfg.Str("name") ?? "แชร์", ["tweaks"] = tw };
        }

        public static string Encode(JObj cfg)
        {
            byte[] raw = Encoding.UTF8.GetBytes(Json.Serialize(Minimal(cfg), false));
            using (var ms = new MemoryStream())
            {
                using (var z = new DeflateStream(ms, CompressionLevel.Optimal, true)) z.Write(raw, 0, raw.Length);
                return Prefix + Convert.ToBase64String(ms.ToArray()).TrimEnd('=').Replace('+', '-').Replace('/', '_');
            }
        }

        /// <summary>ถอดโค้ด -> config (ยังไม่ใช้ — ให้ผู้ใช้ดูรายการก่อน) + สรุปเป็นข้อความ</summary>
        public static (JObj config, List<string> summary) Decode(string code)
        {
            code = new string((code ?? "").Where(c => !char.IsWhiteSpace(c)).ToArray());
            int at = code.IndexOf(Prefix, StringComparison.Ordinal), len = Prefix.Length;
            if (at < 0) { at = code.IndexOf(LegacyPrefix, StringComparison.Ordinal); len = LegacyPrefix.Length; }
            if (at < 0) throw new FmoException("ไม่ใช่โค้ดของ FrameX (ต้องขึ้นต้นด้วย FX1-)");
            code = code.Substring(at + len);
            if (code.Length > MaxCode) throw new FmoException("โค้ดยาวผิดปกติ");
            string b64 = code.Replace('-', '+').Replace('_', '/');
            b64 += new string('=', (4 - b64.Length % 4) % 4);
            byte[] packed;
            try { packed = Convert.FromBase64String(b64); } catch { throw new FmoException("โค้ดไม่สมบูรณ์ (คัดลอกมาไม่ครบ?)"); }

            string json;
            try
            {
                using (var z = new DeflateStream(new MemoryStream(packed), CompressionMode.Decompress))
                using (var outp = new MemoryStream())
                {
                    // จำกัดขนาดหลังแตก (กัน zip bomb)
                    var buf = new byte[8192]; int n;
                    while ((n = z.Read(buf, 0, buf.Length)) > 0) { outp.Write(buf, 0, n); if (outp.Length > MaxJson) throw new FmoException("โค้ดใหญ่ผิดปกติ"); }
                    json = Encoding.UTF8.GetString(outp.ToArray());
                }
            }
            catch (FmoException) { throw; }
            catch { throw new FmoException("โค้ดเสียหาย (คัดลอกมาไม่ครบ?)"); }

            JObj src;
            try { src = Json.Parse(json) as JObj; } catch (FormatException e) { throw new FmoException("โค้ดเสียหาย: " + e.Message); }
            if (src == null || !(src["tweaks"] is JObj stw)) throw new FmoException("โค้ดไม่มีรายการ tweak");

            // สร้าง config ใหม่จากรายการที่รู้จักเท่านั้น และตัด param ส่วนตัว/path ทิ้ง
            var tw = new JObj();
            var summary = new List<string>();
            foreach (var kv in stw)
            {
                var t = Engine.Get(kv.Key);
                if (t == null || !(kv.Value is JObj e) || !P.ToBool(e["enabled"])) continue;
                var pa = new JObj();
                if (e["params"] is JObj ep) foreach (var x in ep) if (!Personal(x.Key) && t.Params.Contains(x.Key)) pa[x.Key] = Json.DeepCopy(x.Value);
                tw[t.Id] = new JObj { ["enabled"] = true, ["params"] = pa };
                summary.Add($"{(t.Risk == "High" ? "⚠ " : "")}{t.Name}{(pa.Count > 0 ? $" (ปรับ {pa.Count} ค่า)" : "")}");
            }
            if (tw.Count == 0) throw new FmoException("โค้ดนี้ไม่มี tweak ที่โปรแกรมรู้จัก");
            string name = src.Str("name") ?? "แชร์";
            name = new string(name.Where(c => !char.IsControl(c)).Take(40).ToArray());
            return (Engine.Normalize(new JObj { ["name"] = name, ["tweaks"] = tw }), summary);
        }
    }
}
