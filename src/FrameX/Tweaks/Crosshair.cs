using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using FrameX.Core;

namespace FrameX.Tweaks
{
    /// <summary>
    /// crosshair หนึ่งแบบ (โพรไฟล์) — ค่าเดียวกับหน้าตั้งค่า crosshair หลัก (Primary) ของ Valorant
    /// ความยาว/ความหนา/ระยะ = พิกเซลจริงของจอ (คูณด้วย Scale) · ความทึบ 0–1
    /// ค่าเริ่มต้นทุกตัว = ค่าเริ่มต้นของ Valorant (โค้ด Valorant ไม่ใส่ค่าที่เป็นค่าเริ่มต้น)
    /// </summary>
    public sealed class CrosshairStyle
    {
        public string Name = "โพรไฟล์";
        public int Color;                       // 0–7 = สีสำเร็จรูปแบบ Valorant · 8 = กำหนดเอง
        public string Custom = "#FFFFFF";       // ใช้เมื่อ Color = 8
        public bool Outline = true; public double OutlineOpacity = 0.5; public int OutlineThickness = 1;
        public bool Dot; public double DotOpacity = 1; public int DotThickness = 2;
        public bool InnerShow = true; public double InnerOpacity = 0.8; public int InnerLength = 6, InnerLengthV = 6, InnerThickness = 2, InnerOffset = 3; public bool InnerSplit;
        public bool OuterShow = true; public double OuterOpacity = 0.35; public int OuterLength = 2, OuterLengthV = 2, OuterThickness = 2, OuterOffset = 10; public bool OuterSplit;
        public double Scale = 1;                // ขยายทั้งหมด (จอ 1440p / 4K) — ไม่มีใน Valorant

        public const int CustomColor = 8;
        public const string DefaultCustom = "#FFFFFF";

        /// <summary>สีสำเร็จรูป 8 สี เรียงตามเลขสีในโค้ด Valorant (c;0 – c;7)</summary>
        public static readonly (string Hex, string Name)[] Presets =
        {
            ("#FFFFFF", "ขาว"), ("#00FF00", "เขียว"), ("#7FFF00", "เขียวอมเหลือง"), ("#DFFF00", "เหลืองอมเขียว"),
            ("#FFFF00", "เหลือง"), ("#00FFFF", "ฟ้า"), ("#FF00FF", "ชมพู"), ("#FF0000", "แดง"),
        };

        /// <summary>สีที่ใช้วาดจริง (#RRGGBB)</summary>
        public string Hex => Color >= 0 && Color < Presets.Length ? Presets[Color].Hex : Custom;

        // ---------------------------------------------------------------- ตารางค่า (ใช้ทั้งไฟล์ config / โค้ดแชร์ / ช่วงค่าของหน้าตั้งค่า)
        internal sealed class F
        {
            public string Key, Short; public double Def, Min, Max; public char Kind;   // b = bool · i = int · d = ทศนิยม
            public Func<CrosshairStyle, double> Get; public Action<CrosshairStyle, double> Set;
        }

        private static F B(string key, string sh, bool def, Func<CrosshairStyle, bool> get, Action<CrosshairStyle, bool> set) =>
            new F { Key = key, Short = sh, Def = def ? 1 : 0, Min = 0, Max = 1, Kind = 'b', Get = s => get(s) ? 1 : 0, Set = (s, v) => set(s, v != 0) };
        private static F I(string key, string sh, int def, int min, int max, Func<CrosshairStyle, int> get, Action<CrosshairStyle, int> set) =>
            new F { Key = key, Short = sh, Def = def, Min = min, Max = max, Kind = 'i', Get = s => get(s), Set = (s, v) => set(s, (int)Math.Round(v, MidpointRounding.AwayFromZero)) };
        private static F D(string key, string sh, double def, double min, double max, Func<CrosshairStyle, double> get, Action<CrosshairStyle, double> set) =>
            new F { Key = key, Short = sh, Def = def, Min = min, Max = max, Kind = 'd', Get = get, Set = (s, v) => set(s, Math.Round(v, 3)) };

        internal static readonly F[] Fields =
        {
            I("Color", "c", 0, 0, CustomColor, s => s.Color, (s, v) => s.Color = v),
            B("Outline", "h", true, s => s.Outline, (s, v) => s.Outline = v),
            D("OutlineOpacity", "o", 0.5, 0, 1, s => s.OutlineOpacity, (s, v) => s.OutlineOpacity = v),
            I("OutlineThickness", "t", 1, 1, 6, s => s.OutlineThickness, (s, v) => s.OutlineThickness = v),
            B("Dot", "d", false, s => s.Dot, (s, v) => s.Dot = v),
            D("DotOpacity", "a", 1, 0, 1, s => s.DotOpacity, (s, v) => s.DotOpacity = v),
            I("DotThickness", "z", 2, 1, 6, s => s.DotThickness, (s, v) => s.DotThickness = v),
            B("InnerShow", "0b", true, s => s.InnerShow, (s, v) => s.InnerShow = v),
            D("InnerOpacity", "0a", 0.8, 0, 1, s => s.InnerOpacity, (s, v) => s.InnerOpacity = v),
            I("InnerLength", "0l", 6, 0, 20, s => s.InnerLength, (s, v) => s.InnerLength = v),
            B("InnerSplit", "0g", false, s => s.InnerSplit, (s, v) => s.InnerSplit = v),
            I("InnerLengthV", "0v", 6, 0, 20, s => s.InnerLengthV, (s, v) => s.InnerLengthV = v),
            I("InnerThickness", "0t", 2, 0, 10, s => s.InnerThickness, (s, v) => s.InnerThickness = v),
            I("InnerOffset", "0o", 3, 0, 20, s => s.InnerOffset, (s, v) => s.InnerOffset = v),
            B("OuterShow", "1b", true, s => s.OuterShow, (s, v) => s.OuterShow = v),
            D("OuterOpacity", "1a", 0.35, 0, 1, s => s.OuterOpacity, (s, v) => s.OuterOpacity = v),
            I("OuterLength", "1l", 2, 0, 10, s => s.OuterLength, (s, v) => s.OuterLength = v),
            B("OuterSplit", "1g", false, s => s.OuterSplit, (s, v) => s.OuterSplit = v),
            I("OuterLengthV", "1v", 2, 0, 10, s => s.OuterLengthV, (s, v) => s.OuterLengthV = v),
            I("OuterThickness", "1t", 2, 0, 10, s => s.OuterThickness, (s, v) => s.OuterThickness = v),
            I("OuterOffset", "1o", 10, 0, 40, s => s.OuterOffset, (s, v) => s.OuterOffset = v),
            D("Scale", "x", 1, 1, 4, s => s.Scale, (s, v) => s.Scale = v),
        };

        internal static F Field(string key) => Fields.First(f => f.Key == key);

        /// <summary>ตั้งค่าแบบบีบให้อยู่ในช่วง (ค่าเสีย = ค่าเริ่มต้น)</summary>
        internal static void SetClamped(CrosshairStyle s, F f, double v)
        {
            if (double.IsNaN(v) || double.IsInfinity(v)) v = f.Def;
            f.Set(s, Math.Max(f.Min, Math.Min(f.Max, v)));
        }

        public static string NormalizeHex(string hex)
        {
            hex = (hex ?? "").Trim();
            if (hex.StartsWith("#", StringComparison.Ordinal)) hex = hex.Substring(1);
            if (hex.Length == 8) hex = hex.Substring(0, 6);          // RRGGBBAA (โค้ด Valorant) — ความทึบใช้ค่าของแต่ละส่วนแทน
            if (hex.Length == 3) hex = string.Concat(hex.Select(c => new string(c, 2)));
            return Regex.IsMatch(hex, "^[0-9A-Fa-f]{6}$") ? "#" + hex.ToUpperInvariant() : null;
        }

        public static string CleanName(string name, string fallback = "โพรไฟล์")
        {
            name = Regex.Replace(name ?? "", @"[\x00-\x1F]", " ").Trim();
            if (name.Length > 40) name = name.Substring(0, 40).Trim();
            return name.Length == 0 ? fallback : name;
        }

        /// <summary>อ่านจาก JSON (ไม่มี key = ค่าเริ่มต้น · ค่าเสีย = ค่าเริ่มต้น · เกินช่วง = บีบ) — shortKeys = รูปแบบในโค้ดแชร์</summary>
        public static CrosshairStyle FromJson(object raw, bool shortKeys = false)
        {
            var s = new CrosshairStyle();
            if (!(raw is JObj o)) return s;
            foreach (var f in Fields)
            {
                object v = o[shortKeys ? f.Short : f.Key];
                if (v == null) continue;
                if (f.Kind == 'b') { f.Set(s, P.ToBool(v) ? 1 : 0); continue; }
                double n = Json.Num(v, f.Def);
                if (f.Key == "Color" && (n < 0 || n > CustomColor || n != Math.Floor(n))) n = f.Def;   // เลขสีเสีย = ขาว (ไม่บีบเป็น "กำหนดเอง")
                SetClamped(s, f, n);
            }
            s.Custom = NormalizeHex(o.Str(shortKeys ? "u" : "Custom")) ?? DefaultCustom;
            s.Name = CleanName(o.Str(shortKeys ? "n" : "Name"));
            return s;
        }

        /// <summary>compact = ไม่ใส่ค่าที่เป็นค่าเริ่มต้น + key สั้น (ใช้ทำโค้ดแชร์)</summary>
        public JObj ToJson(bool compact = false)
        {
            var o = new JObj();
            if (!compact || Name != "โพรไฟล์") o[compact ? "n" : "Name"] = Name;
            foreach (var f in Fields)
            {
                double v = f.Get(this);
                if (compact && v == f.Def) continue;
                o[compact ? f.Short : f.Key] = f.Kind == 'b' ? (object)(v != 0) : f.Kind == 'i' ? (object)(long)v : v;
            }
            if (!compact || Color == CustomColor) o[compact ? "u" : "Custom"] = Custom;
            return o;
        }

        public CrosshairStyle Clone() => FromJson(ToJson());
    }

    /// <summary>ค่าตั้ง crosshair ทั้งหมด (config\crosshair.json): เปิด/ปิด + โพรไฟล์หลายแบบ + แบบที่ใช้อยู่</summary>
    public sealed class CrosshairConfig
    {
        public bool Enabled;
        public int Active;
        public List<CrosshairStyle> Profiles = new List<CrosshairStyle>();

        public const int MaxProfiles = 50;
        public static string FilePath => Path.Combine(Fmo.Root ?? ".", "config", "crosshair.json");

        public CrosshairStyle Current
        {
            get
            {
                if (Profiles.Count == 0) Profiles.AddRange(Starters());
                Active = Math.Max(0, Math.Min(Profiles.Count - 1, Active));
                return Profiles[Active];
            }
        }

        /// <summary>โพรไฟล์ตั้งต้น (ไฟล์ยังไม่มี / ไม่มีโพรไฟล์ที่อ่านได้)</summary>
        public static List<CrosshairStyle> Starters()
        {
            var def = new CrosshairStyle { Name = "ค่าเริ่มต้น Valorant" };
            var small = new CrosshairStyle { Name = "กากบาทเล็ก สีฟ้า", Color = 5, Outline = false, InnerLength = 4, InnerLengthV = 4, InnerOffset = 2, InnerOpacity = 1, OuterShow = false };
            var dot = new CrosshairStyle { Name = "จุดกลาง", Color = 1, Dot = true, DotThickness = 4, InnerShow = false, OuterShow = false };
            return new List<CrosshairStyle> { def, small, dot };
        }

        public static CrosshairConfig FromJson(object raw)
        {
            var c = new CrosshairConfig();
            if (raw is JObj o)
            {
                c.Enabled = P.ToBool(o["Enabled"]);
                c.Active = (int)Json.Num(o["Active"], 0);
                if (o["Profiles"] is List<object> list)
                    foreach (var p in list.Take(MaxProfiles))
                        if (p is JObj) c.Profiles.Add(CrosshairStyle.FromJson(p));
            }
            if (c.Profiles.Count == 0) { c.Profiles.AddRange(Starters()); c.Active = 0; }
            c.Active = Math.Max(0, Math.Min(c.Profiles.Count - 1, c.Active));
            return c;
        }

        public JObj ToJson() => new JObj
        {
            ["Enabled"] = Enabled, ["Active"] = (long)Active,
            ["Profiles"] = Profiles.Select(p => (object)p.ToJson()).ToList()
        };

        public static CrosshairConfig Load()
        {
            try { return File.Exists(FilePath) ? FromJson(Json.ReadFile(FilePath)) : FromJson(null); }
            catch (Exception e) { Fmo.Log("อ่าน config\\crosshair.json ไม่ได้ ใช้ค่าเริ่มต้น: " + e.Message, LogLevel.WARN); return FromJson(null); }
        }

        public void Save()
        {
            try { Json.WriteFile(FilePath, ToJson()); }
            catch (Exception e) { Fmo.Log("บันทึกค่า crosshair ไม่ได้: " + e.Message, LogLevel.WARN); }
        }

        /// <summary>ชื่อที่ยังไม่ซ้ำ (เติม 2, 3, … ต่อท้าย)</summary>
        public string UniqueName(string name)
        {
            name = CrosshairStyle.CleanName(name);
            if (!Profiles.Any(p => p.Name == name)) return name;
            for (int i = 2; ; i++) { string n = CrosshairStyle.CleanName(name.Length > 36 ? name.Substring(0, 36) : name) + " " + i; if (!Profiles.Any(p => p.Name == n)) return n; }
        }
    }

    /// <summary>
    /// โค้ดแชร์ crosshair: โค้ดของ FrameX (FXC1-...) และนำเข้าโค้ด crosshair ของ Valorant (0;P;...)
    /// </summary>
    public static class CrosshairCode
    {
        public const string Prefix = "FXC1-";

        public static string Export(CrosshairStyle s)
        {
            string json = Json.Serialize(s.ToJson(compact: true), false);
            return Prefix + Convert.ToBase64String(Encoding.UTF8.GetBytes(json)).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        }

        public static bool LooksLikeCode(string text)
        {
            text = (text ?? "").Trim();
            return text.StartsWith(Prefix, StringComparison.OrdinalIgnoreCase) || Regex.IsMatch(text, @"^0(;|$)");
        }

        /// <summary>นำเข้าโค้ด FrameX หรือ Valorant — โค้ดเสียโยน FmoException พร้อมข้อความไทย</summary>
        public static CrosshairStyle Import(string code, List<string> ignored = null)
        {
            code = Regex.Replace(code ?? "", @"\s+", "");
            if (code.Length == 0) throw new FmoException("ยังไม่ได้วางโค้ด");
            if (code.StartsWith(Prefix, StringComparison.OrdinalIgnoreCase)) return FromFrameX(code.Substring(Prefix.Length));
            if (code[0] == '0' && (code.Length == 1 || code[1] == ';')) return FromValorant(code, ignored);
            throw new FmoException("ไม่ใช่โค้ด crosshair — ต้องเป็นโค้ดของ FrameX (ขึ้นต้นด้วย FXC1-) หรือโค้ด crosshair ของ Valorant (ขึ้นต้นด้วย 0;P;)");
        }

        private static CrosshairStyle FromFrameX(string body)
        {
            const string bad = "โค้ด FrameX เสียหรือไม่ครบ — คัดลอกมาให้ครบทั้งข้อความ (ขึ้นต้นด้วย FXC1-)";
            if (body.Length == 0 || body.Length > 4000 || !Regex.IsMatch(body, "^[A-Za-z0-9_-]+$")) throw new FmoException(bad);
            object raw;
            try
            {
                string b64 = body.Replace('-', '+').Replace('_', '/');
                b64 += new string('=', (4 - b64.Length % 4) % 4);
                raw = Json.Parse(Encoding.UTF8.GetString(Convert.FromBase64String(b64)));
            }
            catch { throw new FmoException(bad); }
            if (!(raw is JObj)) throw new FmoException(bad);
            return CrosshairStyle.FromJson(raw, shortKeys: true);
        }

        // ---------------------------------------------------------------- Valorant
        // รูปแบบ: "0" แล้วตามด้วยคู่ key;value คั่นด้วย ; — ตัวอักษรเดี่ยว P / A / S เปิดส่วน crosshair หลัก / ตอนเล็ง (ADS) / สไนเปอร์
        // ใช้เฉพาะส่วน P · key ที่ไม่ได้ใส่ = ค่าเริ่มต้นของ Valorant · key ที่ไม่รู้จักข้ามไป
        private static readonly HashSet<string> Sections = new HashSet<string>(StringComparer.Ordinal) { "P", "A", "S" };

        /// <summary>key ของส่วน P ที่ไม่มีผลใน FrameX (เกี่ยวกับการยิง/การเดิน หรือการแสดงผลในเกม)</summary>
        private static readonly Dictionary<string, string> Unmapped = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["f"] = "จางตาม firing error", ["s"] = "แสดง crosshair ของคนที่ดูอยู่", ["m"] = "ใช้ offset แทน firing error",
            ["0m"] = "เส้นใน: movement error", ["0f"] = "เส้นใน: firing error", ["0s"] = "เส้นใน: movement error multiplier", ["0e"] = "เส้นใน: firing error multiplier",
            ["1m"] = "เส้นนอก: movement error", ["1f"] = "เส้นนอก: firing error", ["1s"] = "เส้นนอก: movement error multiplier", ["1e"] = "เส้นนอก: firing error multiplier",
        };

        public static CrosshairStyle FromValorant(string code, List<string> ignored = null)
        {
            const string bad = "โค้ด Valorant ไม่ถูกต้อง";
            code = Regex.Replace(code ?? "", @"\s+", "");
            if (code.Length > 1000) throw new FmoException(bad + " — ยาวผิดปกติ");
            var tok = code.Split(';');
            if (tok[tok.Length - 1] == "") Array.Resize(ref tok, tok.Length - 1);   // ; ปิดท้าย
            if (tok.Length == 0 || tok[0] != "0") throw new FmoException(bad + " — ต้องขึ้นต้นด้วย 0;P;");
            var s = new CrosshairStyle { Name = "จาก Valorant" };
            string sect = "";
            string custom = null; bool useCustom = false;
            var seen = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 1; i < tok.Length; i++)
            {
                string k = tok[i];
                if (k.Length == 0) throw new FmoException(bad + " — มี ;; ติดกัน (โค้ดอาจคัดลอกมาไม่ครบ)");
                if (Sections.Contains(k)) { sect = k; continue; }
                if (!Regex.IsMatch(k, "^[0-9]?[a-z]$")) throw new FmoException(bad + $" — ไม่รู้จัก '{k}' (คัดลอกมาให้ครบทั้งข้อความ)");
                if (i + 1 >= tok.Length) throw new FmoException(bad + $" — '{k}' ไม่มีค่า (โค้ดอาจถูกตัดท้าย)");
                string v = tok[++i];
                if (sect != "P") { if (sect.Length > 0) seen.Add(sect == "A" ? "ส่วน ADS (ตอนเล็ง)" : "ส่วนสไนเปอร์"); continue; }
                if (k == "u")
                {
                    custom = CrosshairStyle.NormalizeHex(v);
                    if (custom == null) throw new FmoException(bad + $" — สีกำหนดเอง '{v}' ต้องเป็นเลขฐาน 16 แบบ RRGGBBAA");
                    continue;
                }
                if (!double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out double d) || double.IsNaN(d) || double.IsInfinity(d))
                    throw new FmoException(bad + $" — ค่าของ '{k}' ต้องเป็นตัวเลข (ได้ '{v}')");
                if (k == "b") { useCustom = d != 0; continue; }        // b = ใช้สีกำหนดเอง (คู่กับ c;8 + u)
                var f = CrosshairStyle.Fields.FirstOrDefault(x => x.Short == k && x.Key != "Scale");
                if (f == null) { seen.Add(Unmapped.TryGetValue(k, out var what) ? what : k); continue; }
                if (f.Key == "Color" && (d < 0 || d > CrosshairStyle.CustomColor || d != Math.Floor(d))) throw new FmoException(bad + $" — เลขสี c;{v} ต้องเป็น 0–8");
                if (f.Kind == 'b') f.Set(s, d != 0 ? 1 : 0);
                else CrosshairStyle.SetClamped(s, f, d);
            }
            if (custom != null) s.Custom = custom;
            if (useCustom) s.Color = CrosshairStyle.CustomColor;   // เกมเก็บธง "ใช้สีกำหนดเอง" แยกจากเลขสี — มีธงนี้ = ใช้สี u
            if (!s.InnerSplit) s.InnerLengthV = s.InnerLength;
            if (!s.OuterSplit) s.OuterLengthV = s.OuterLength;
            ignored?.AddRange(seen);
            return s;
        }
    }

    /// <summary>
    /// รูปทรง crosshair เป็นสี่เหลี่ยมพิกเซลเต็ม (วาดคมไม่เบลอ) — พิกัดเทียบจุดกลาง:
    /// ส่วนที่หนาเลขคู่ อยู่กลางเส้นแบ่งพิกเซล 0 · ส่วนที่หนาเลขคี่ อยู่กลางพิกเซล [0,1)
    /// เรียงลำดับวาด: ขอบดำทั้งหมดก่อน แล้วเส้นนอก → เส้นใน → จุดกลาง
    /// </summary>
    public static class CrosshairGeometry
    {
        public struct Piece
        {
            public int X, Y, W, H; public bool Outline; public byte Alpha;
            public override string ToString() => $"{(Outline ? "o" : "f")}{X},{Y},{W}x{H}@{Alpha}";
        }

        private static int Sc(int v, double scale) => v <= 0 ? 0 : Math.Max(1, (int)Math.Round(v * scale, MidpointRounding.AwayFromZero));
        private static byte A(double op) => (byte)Math.Max(0, Math.Min(255, Math.Round(op * 255)));

        public static List<Piece> Build(CrosshairStyle s)
        {
            double k = Math.Max(1, Math.Min(4, s.Scale));
            var fills = new List<Piece>();
            void Arms(bool show, double op, int len, int lenV, int th, int off)
            {
                len = Sc(len, k); lenV = Sc(lenV, k); th = Sc(th, k); off = Sc(off, k);
                byte a = A(op);
                if (!show || th <= 0 || a == 0) return;
                int odd = th % 2, c0 = -(th / 2);
                // offset 0 + หนาเลขคี่: แขนขวากินพิกเซลกลางด้วย (ถ้าไม่มีแขนแนวนอน ให้แขนล่างกินแทน) ไม่ให้เหลือรูกลางกากบาท
                int startH = off == 0 ? 0 : odd + off, startV = off == 0 && len <= 0 ? 0 : odd + off;
                if (len > 0)
                {
                    fills.Add(new Piece { X = startH, Y = c0, W = odd + off + len - startH, H = th, Alpha = a });                                // ขวา
                    fills.Add(new Piece { X = -off - len, Y = c0, W = len, H = th, Alpha = a });                                                  // ซ้าย
                }
                if (lenV > 0)
                {
                    fills.Add(new Piece { X = c0, Y = startV, W = th, H = odd + off + lenV - startV, Alpha = a });                               // ล่าง
                    fills.Add(new Piece { X = c0, Y = -off - lenV, W = th, H = lenV, Alpha = a });                                                // บน
                }
            }
            Arms(s.OuterShow, s.OuterOpacity, s.OuterLength, s.OuterSplit ? s.OuterLengthV : s.OuterLength, s.OuterThickness, s.OuterOffset);
            Arms(s.InnerShow, s.InnerOpacity, s.InnerLength, s.InnerSplit ? s.InnerLengthV : s.InnerLength, s.InnerThickness, s.InnerOffset);
            if (s.Dot)
            {
                int d = Sc(s.DotThickness, k); byte a = A(s.DotOpacity);
                if (d > 0 && a > 0) fills.Add(new Piece { X = -(d / 2), Y = -(d / 2), W = d, H = d, Alpha = a });
            }
            var all = new List<Piece>();
            int ot = Sc(s.OutlineThickness, k); byte oa = A(s.OutlineOpacity);
            if (s.Outline && ot > 0 && oa > 0)
            {
                var seen = new HashSet<(int, int, int, int)>();   // ขอบที่ซ้อนกันพอดี (เส้นในชนเส้นนอก) วาดครั้งเดียว ไม่ให้เข้มกว่าที่อื่น
                void O(int x, int y, int w, int h) { if (seen.Add((x, y, w, h))) all.Add(new Piece { X = x, Y = y, W = w, H = h, Outline = true, Alpha = oa }); }
                foreach (var p in fills)
                {
                    O(p.X - ot, p.Y - ot, p.W + 2 * ot, ot);   // บน
                    O(p.X - ot, p.Y + p.H, p.W + 2 * ot, ot);  // ล่าง
                    O(p.X - ot, p.Y, ot, p.H);                 // ซ้าย
                    O(p.X + p.W, p.Y, ot, p.H);                // ขวา
                }
            }
            all.AddRange(fills);
            return all;
        }

        /// <summary>ระยะไกลสุดจากจุดกลาง (พิกเซล) — ใช้กำหนดขนาดหน้าต่าง</summary>
        public static int Extent(List<Piece> pieces)
        {
            int e = 1;
            foreach (var p in pieces) e = Math.Max(e, Math.Max(Math.Max(-p.X, p.X + p.W), Math.Max(-p.Y, p.Y + p.H)));
            return e;
        }
    }
    /// <summary>ทดสอบตอน build (-selftest): อ่านค่าเสีย / โค้ดแชร์ไป-กลับ / นำเข้าโค้ด Valorant / โค้ดเสียต้องถูกปฏิเสธ</summary>
    internal static class CrosshairSelfTest
    {
        public static void Run(List<string> fails)
        {
            string J(CrosshairStyle s) { var o = s.ToJson(); o.Remove("Name"); return Json.Serialize(o, false); }
            try
            {
                // ---- ค่าตั้ง: ไม่มีไฟล์ / ค่าเสีย
                var empty = CrosshairConfig.FromJson(null);
                if (empty.Enabled || empty.Profiles.Count != 3 || empty.Active != 0 || J(empty.Current) != J(new CrosshairStyle())) fails.Add("Crosshair: ค่าเริ่มต้นของ config ผิด");
                var bad = CrosshairConfig.FromJson(Json.Parse("{\"Enabled\":\"yes\",\"Active\":99,\"Profiles\":[{\"Name\":\"  \",\"Color\":42,\"Custom\":\"red\",\"OutlineThickness\":\"abc\",\"InnerLength\":-5,\"OuterOffset\":1000,\"InnerOpacity\":7,\"Dot\":\"1\",\"Scale\":null},\"junk\",{\"Name\":\"B\",\"Custom\":\"#0f8\",\"Color\":8}]}"));
                var b0 = bad.Profiles.FirstOrDefault();
                if (!bad.Enabled || bad.Profiles.Count != 2 || bad.Active != 1) fails.Add($"Crosshair config ค่าเสีย: enabled={bad.Enabled} profiles={bad.Profiles.Count} active={bad.Active}");
                else if (b0.Name != "โพรไฟล์" || b0.Color != 0 || b0.Custom != "#FFFFFF" || b0.OutlineThickness != 1 || b0.InnerLength != 0 || b0.OuterOffset != 40 || b0.InnerOpacity != 1 || !b0.Dot || b0.Scale != 1)
                    fails.Add($"Crosshair style ค่าเสีย: {Json.Serialize(b0.ToJson(), false)}");
                else if (bad.Current.Name != "B" || bad.Current.Hex != "#00FF88") fails.Add($"Crosshair: สีย่อ #0f8 ได้ {bad.Current.Hex}");
                if (CrosshairConfig.FromJson(Json.Parse("{\"Profiles\":[]}")).Profiles.Count != 3) fails.Add("Crosshair: ไม่มีโพรไฟล์ต้องได้ชุดตั้งต้น");
                var rt = CrosshairConfig.FromJson(Json.Parse(Json.Serialize(bad.ToJson())));
                if (Json.Serialize(rt.ToJson(), false) != Json.Serialize(bad.ToJson(), false)) fails.Add("Crosshair: config บันทึกแล้วอ่านกลับไม่ตรง");

                // ---- โค้ดแชร์ FrameX ไป-กลับ
                if (CrosshairCode.Export(new CrosshairStyle()) != "FXC1-e30") fails.Add("Crosshair: โค้ดของค่าเริ่มต้นต้องสั้น (FXC1-e30) ได้ " + CrosshairCode.Export(new CrosshairStyle()));
                var full = new CrosshairStyle
                {
                    Name = "เป้า;ทดสอบ \"1\"", Color = 8, Custom = "#12AB9F", Outline = false, OutlineOpacity = 0.25, OutlineThickness = 3, Dot = true, DotOpacity = 0.7, DotThickness = 5,
                    InnerShow = true, InnerOpacity = 0.619, InnerLength = 9, InnerSplit = true, InnerLengthV = 13, InnerThickness = 3, InnerOffset = 0,
                    OuterShow = false, OuterOpacity = 1, OuterLength = 7, OuterLengthV = 7, OuterThickness = 4, OuterOffset = 33, Scale = 1.5
                };
                var back = CrosshairCode.Import(CrosshairCode.Export(full));
                if (back.Name != full.Name || J(back) != J(full)) fails.Add($"Crosshair: โค้ดแชร์ไป-กลับไม่ตรง {Json.Serialize(back.ToJson(), false)}");
                if (J(CrosshairCode.Import("  FXC1-e30 \r\n")) != J(new CrosshairStyle())) fails.Add("Crosshair: FXC1-e30 ต้องได้ค่าเริ่มต้น");

                // ---- นำเข้าโค้ด Valorant (ค่าจากโค้ดจริงของนักแข่ง)
                if (J(CrosshairCode.Import("0")) != J(new CrosshairStyle())) fails.Add("Valorant '0' ต้องเป็น crosshair ค่าเริ่มต้น");
                var ign = new List<string>();
                var tenz = CrosshairCode.Import("0;s;1;P;c;5;h;0;m;1;0l;4;0o;2;0a;1;0f;0;1b;0;S;c;4;o;1", ign);
                if (tenz.Color != 5 || tenz.Outline || tenz.InnerLength != 4 || tenz.InnerLengthV != 4 || tenz.InnerOffset != 2 || tenz.InnerOpacity != 1 || tenz.InnerThickness != 2 || tenz.OuterShow || tenz.Dot)
                    fails.Add($"Valorant TenZ: {Json.Serialize(tenz.ToJson(), false)}");
                if (!ign.Contains("ส่วนสไนเปอร์") || !ign.Any(x => x.Contains("firing error"))) fails.Add("Valorant TenZ: ไม่ได้บอกส่วนที่ข้าม: " + string.Join(", ", ign));
                var less = CrosshairCode.Import("0;s;1;P;c;8;u;000000FF;h;0;b;1;f;0;0l;4;0o;0;0a;1;0f;0;1b;0");
                if (less.Color != 8 || less.Hex != "#000000" || less.InnerOffset != 0 || less.Outline) fails.Add($"Valorant Less (สีกำหนดเองดำ): {less.Hex} c={less.Color}");
                var some = CrosshairCode.Import("0;P;o;0.619;d;1;f;0;s;0;0t;1;0l;0;0o;2;0a;1;0f;0;1b;0");
                if (!some.Outline || some.OutlineOpacity != 0.619 || !some.Dot || some.DotThickness != 2 || some.InnerThickness != 1 || some.InnerLength != 0 || some.OuterShow || some.Hex != "#FFFFFF")
                    fails.Add($"Valorant Something: {Json.Serialize(some.ToJson(), false)}");
                var tex = CrosshairCode.Import("0;s;1;P;h;0;d;1;z;1;m;1;0t;1;0l;3;0v;2;0g;1;0o;2;0a;1;0e;0.319;1t;0;1l;0;1o;0;1a;0;1m;0;1e;3;S;s;0.677;o;1");
                if (!tex.InnerSplit || tex.InnerLength != 3 || tex.InnerLengthV != 2 || tex.DotThickness != 1 || tex.OuterThickness != 0 || tex.OuterOpacity != 0 || tex.Outline)
                    fails.Add($"Valorant tex (แยกความยาวแนวตั้ง): {Json.Serialize(tex.ToJson(), false)}");
                var zm = CrosshairCode.Import("0;s;1;P;c;7;u;000000FF;h;0;0l;3;0v;3;0g;1;0o;2;0a;1;0f;0;1b;0");
                if (zm.Color != 7 || zm.Hex != "#FF0000") fails.Add($"Valorant: u ที่ไม่มี c;8/b;1 ต้องไม่เปลี่ยนสี (ได้ {zm.Hex})");
                if (CrosshairCode.Import(" 0;P;c;1;0l;99; ").InnerLength != 20 || CrosshairCode.Import("0;P;c;1").Color != 1) fails.Add("Valorant: ; ปิดท้าย / ค่าเกินช่วง");

                // ---- โค้ดเสียต้องถูกปฏิเสธด้วยข้อความไทย
                string b64(string t) => Convert.ToBase64String(Encoding.UTF8.GetBytes(t)).TrimEnd('=');
                foreach (var c in new[] { "", "hello", "1;P;c;1", "0;P;c", "0;P;c;abc", "0;P;c;9", "0;P;c;1.5", "0;P;;c;1", "0;P;u;XYZ", "0;P;b;yes", "0;P;Hello;1", "FXC1-", "FXC1-!!!", "FXC1-" + b64("[1,2]"), "FXC1-" + b64("{\"c\":") })
                {
                    try { CrosshairCode.Import(c); fails.Add($"Crosshair: โค้ดเสีย '{c}' ต้องถูกปฏิเสธ"); }
                    catch (FmoException e) { if (!Regex.IsMatch(e.Message, "[\u0E00-\u0E7F]")) fails.Add($"Crosshair: ข้อความ error ของ '{c}' ไม่ใช่ภาษาไทย"); }
                }

                // ---- รูปทรง: พิกเซลเต็ม สมมาตรรอบจุดกลาง
                var def = CrosshairGeometry.Build(new CrosshairStyle());
                if (CrosshairGeometry.Extent(def) != 13) fails.Add($"Crosshair geometry: ขอบเขตค่าเริ่มต้น {CrosshairGeometry.Extent(def)} (ต้อง 13)");
                if (CrosshairGeometry.Extent(CrosshairGeometry.Build(new CrosshairStyle { Scale = 2 })) != 26) fails.Add("Crosshair geometry: Scale 2 ต้องได้ขอบเขต 26");
                string F(CrosshairStyle st) => string.Join(" ", CrosshairGeometry.Build(st).Where(x => !x.Outline));
                string plus = F(new CrosshairStyle { Outline = false, OuterShow = false, InnerThickness = 1, InnerOffset = 0, InnerLength = 4, InnerOpacity = 1 });
                if (plus != "f0,0,5x1@255 f-4,0,4x1@255 f0,1,1x4@255 f0,-4,1x4@255") fails.Add("Crosshair geometry: กากบาท 1px offset 0 = " + plus);
                string even = F(new CrosshairStyle { Outline = false, OuterShow = false, InnerOpacity = 1, Dot = true, DotThickness = 3 });
                if (even != "f3,-1,6x2@255 f-9,-1,6x2@255 f-1,3,2x6@255 f-1,-9,2x6@255 f-1,-1,3x3@255") fails.Add("Crosshair geometry: เส้นหนา 2 + จุด 3 = " + even);
                if (CrosshairGeometry.Build(new CrosshairStyle { InnerShow = false, OuterShow = false }).Count != 0) fails.Add("Crosshair geometry: ปิดทุกส่วนต้องไม่วาดอะไร");
            }
            catch (Exception e) { fails.Add("Crosshair: " + e.GetType().Name + ": " + e.Message); }
        }
    }
}
