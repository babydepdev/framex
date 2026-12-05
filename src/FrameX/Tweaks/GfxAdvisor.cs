using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Xml;
using FrameX.Core;

namespace FrameX.Tweaks
{
    /// <summary>
    /// แนะนำการตั้งค่ากราฟิกในเกมทีละตัว ตามสเป็กเครื่องจริง + เทียบกับค่าที่ตั้งอยู่ใน gta5_settings.xml
    /// ชื่อแต่ละรายการใช้ชื่อเดียวกับเมนู Settings > Graphics ในเกม ผู้ใช้จะได้หาเจอ
    /// </summary>
    public static class GfxAdvisor
    {
        public sealed class Item
        {
            public string Key, Menu, Section, Current, Recommended, Why;
            public string Impact;          // "สูง" / "กลาง" / "ต่ำ" — กิน FPS แค่ไหน
            public bool Apply = true;      // false = แนะนำอย่างเดียว ไม่เปลี่ยนให้อัตโนมัติ
            public bool Differs => Current != null && Recommended != null && !Same(Current, Recommended);
        }

        public sealed class Advice
        {
            public string Tier, TierName, Summary, Goal;
            public List<Item> Items = new List<Item>();
            public List<string> Tips = new List<string>();
            public string File;
            public int Differs => Items.Count(i => i.Differs && i.Apply);
            public JObj Settings
            {
                get { var o = new JObj(); foreach (var i in Items.Where(i => i.Apply && i.Recommended != null)) o[i.Key] = i.Recommended; return o; }
            }
        }

        private static bool Same(string a, string b)
        {
            if (double.TryParse(a, NumberStyles.Float, CultureInfo.InvariantCulture, out var x) && double.TryParse(b, NumberStyles.Float, CultureInfo.InvariantCulture, out var y)) return Math.Abs(x - y) < 0.001;
            return string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
        }

        // ---------------------------------------------------------------- อ่านค่าที่ตั้งอยู่
        public static Dictionary<string, string> ReadCurrent(out string file)
        {
            file = FiveM.Paths().Settings[0];
            var d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (!System.IO.File.Exists(file)) return d;
            SafeFs.RequireRealFile(file);
            var x = new XmlDocument { XmlResolver = null };
            using (var r = XmlReader.Create(file, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, MaxCharactersInDocument = 4 * 1024 * 1024 }))
                x.Load(r);
            foreach (XmlElement e in x.SelectNodes("/Settings/graphics/* | /Settings/video/*").OfType<XmlElement>())
                if (e.HasAttribute("value")) d[e.Name] = e.GetAttribute("value");
            return d;
        }

        // ---------------------------------------------------------------- ป้ายค่าแบบในเมนูเกม
        private static readonly string[] Q = { "Normal", "High", "Very High", "Ultra" };
        private static readonly string[] Soft = { "Sharp", "Soft", "Softer", "Softest", "AMD CHS", "NVIDIA PCSS" };

        public static string Label(string key, string v)
        {
            if (v == null) return "—";
            double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out double n);
            switch (key)
            {
                case "TextureQuality": case "ShaderQuality": case "ShadowQuality": case "ReflectionQuality": case "WaterQuality":
                case "ParticleQuality": case "GrassQuality": case "PostFX":
                    return n >= 0 && n < Q.Length ? Q[(int)n] : v;
                case "Shadow_SoftShadows": return n >= 0 && n < Soft.Length ? Soft[(int)n] : v;
                case "SSAO": return n <= 0 ? "Off" : n == 1 ? "Normal" : "High";
                case "Tessellation": return n <= 0 ? "Off" : n == 1 ? "Normal" : n == 2 ? "High" : "Very High";
                case "AnisotropicFiltering": case "MSAA": case "ReflectionMSAA": return n <= 0 ? "Off" : $"{n:0}x";
                case "LodScale": case "MaxLodScale": case "CityDensity": case "MotionBlurStrength": return $"{n * 100:0}%";
                case "Windowed": return n == 0 ? "Fullscreen" : n == 1 ? "Windowed" : "Windowed Borderless";
                case "VSync": return n <= 0 ? "Off" : n == 1 ? "On" : "Half";
                case "RefreshRate": return $"{n:0} Hz";
                case "DX_Version": return n >= 2 ? "DirectX 11" : n == 1 ? "DirectX 10.1" : "DirectX 10";
                default:
                    if (v == "true") return "On";
                    if (v == "false") return "Off";
                    return v;
            }
        }

        // ---------------------------------------------------------------- จัดระดับเครื่อง
        /// <summary>L = เบา, M = กลาง, H = สูง, U = สูงมาก — ดูจาก VRAM (ตัวบอกระดับการ์ดที่แม่นพอ) + ออนบอร์ด + ความละเอียดจอ</summary>
        public static (string tier, string name, string why) TierOf(Hardware hw)
        {
            var g = hw.Gpus.Where(x => !x.Integrated).OrderByDescending(x => x.ResX * x.ResY).FirstOrDefault() ?? hw.Gpus.FirstOrDefault();
            double gb = hw.VramMB > 0 ? hw.VramMB / 1024 : 0;
            long px = g != null && g.ResX > 0 ? (long)g.ResX * g.ResY : 1920L * 1080;
            string res = g != null && g.ResX > 0 ? $"{g.ResX}x{g.ResY}" : "1080p";
            if (!hw.HasDedicated || gb <= 0) return ("L", "เบา", "ไม่มีการ์ดจอแยก (ใช้กราฟิกออนบอร์ด)");
            string t = gb < 3.5 ? "L" : gb < 6 ? "M" : gb < 10 ? "H" : "U";
            // จอใหญ่ (1440p+/4K) การ์ดทำงานหนักขึ้นมาก -> ลดลงหนึ่งขั้นถ้า VRAM ไม่เหลือเฟือ
            if (px > 2560L * 1440 + 1 && t != "L" && gb < 12) t = t == "U" ? "H" : t == "H" ? "M" : "L";
            else if (px > 1920L * 1080 + 1 && t != "L" && gb < 8) t = t == "H" ? "M" : t == "M" ? "L" : t;
            string name = t == "L" ? "เบา" : t == "M" ? "กลาง" : t == "H" ? "สูง" : "สูงมาก";
            return (t, name, $"การ์ดจอ VRAM {gb:0.#} GB · จอ {res}");
        }

        private static string Pick(string tier, string l, string m, string h, string u) => tier == "L" ? l : tier == "M" ? m : tier == "H" ? h : u;

        // ---------------------------------------------------------------- คำแนะนำ
        public static readonly string[] Goals = { "fps", "balanced", "quality" };
        public static string GoalName(string g) => g == "fps" ? "เน้น FPS" : g == "quality" ? "เน้นภาพสวย" : "สมดุล";

        /// <summary>เป้าหมายเริ่มต้น: จอ 144 Hz ขึ้นไป = คนเล่นที่อยากได้ FPS สูง</summary>
        public static string DefaultGoal(Hardware hw) => hw.Gpus.Select(g => g.RefreshMax).DefaultIfEmpty(0).Max() >= 144 ? "fps" : "balanced";

        private static string Shift(string tier, int d)
        {
            const string order = "LMHU";
            int i = Math.Max(0, Math.Min(3, order.IndexOf(tier) + d));
            return order[i].ToString();
        }

        public static Advice Build(Hardware hw, string goal = null)
        {
            goal = Goals.Contains(goal) ? goal : DefaultGoal(hw);
            var cur = ReadCurrent(out string file);
            var (t0, _, twhy) = TierOf(hw);
            // เป้าหมาย: เน้น FPS = ทุกอย่างที่กิน FPS อยู่ระดับต่ำสุด (แบบสายแข่ง) / เน้นภาพ = เพิ่มหนึ่งขั้น
            // ของที่แทบไม่กิน FPS (texture ตาม VRAM, Anisotropic 16x, FXAA) ยังตั้งดีไว้เสมอ
            string t = goal == "fps" ? "L" : Shift(t0, goal == "quality" ? 1 : 0);
            string tname = goal == "fps" ? "สายแข่ง (ลื่นสุด)" : t == "L" ? "เบา" : t == "M" ? "กลาง" : t == "H" ? "สูง" : "สูงมาก";
            var (_, tex, texWhy) = Graphics.AutoPick();
            bool cpuWeak = hw.CpuOld || hw.Cores > 0 && hw.Cores < 6;
            var a = new Advice { Tier = t, TierName = tname, File = file, Goal = goal };
            a.Summary = $"{twhy}{(cpuWeak ? " · CPU เป็นคอขวด (FiveM ใช้ CPU หนัก)" : "")} · เป้าหมาย {GoalName(goal)} → ระดับ \"{tname}\"";

            void Add(string key, string menu, string rec, string impact, string why, bool apply = true, string section = "Graphics")
            {
                cur.TryGetValue(key, out string c);
                a.Items.Add(new Item { Key = key, Menu = menu, Section = section, Current = c, Recommended = rec, Impact = impact, Why = why, Apply = apply });
            }

            // ---- Graphics (หน้าแรกของเมนูกราฟิก)
            Add("TextureQuality", "Texture Quality", tex.ToString(CultureInfo.InvariantCulture), "ต่ำ",
                $"ไม่กิน FPS แต่กิน VRAM — {texWhy} · เซิร์ฟเวอร์ FiveM มีรถ/เสื้อผ้า custom เยอะ ถ้าตั้งเกิน VRAM จะเห็น texture หาย/ดำ");
            Add("ShaderQuality", "Shader Quality", Pick(t, "0", "1", "1", "2"), "กลาง", "แสงและพื้นผิว — High ต่างจาก Very High น้อยมากแต่ประหยัด FPS");
            Add("ShadowQuality", "Shadow Quality", Pick(t, "0", "1", "1", "2"), "สูง", "เงากิน GPU มาก โดยเฉพาะในเมืองที่มีตึก/ต้นไม้เยอะ");
            Add("Shadow_SoftShadows", "Soft Shadows", Pick(t, "0", "1", "1", "2"), "กลาง", "Sharp เร็วสุด · ไม่แนะนำ AMD CHS / NVIDIA PCSS ใน FiveM (หนักมาก)");
            Add("ReflectionQuality", "Reflection Quality", Pick(t, "0", "0", "1", "1"), "สูง", "เงาสะท้อนบนรถ/กระจก/น้ำ — ระดับสูงกินหนักแต่เห็นต่างน้อย");
            Add("ReflectionMSAA", "Reflection MSAA", "0", "สูง", "แทบมองไม่เห็นความต่าง แต่กิน FPS — ปิดเสมอ");
            Add("WaterQuality", "Water Quality", Pick(t, "0", "0", "1", "1"), "กลาง", "มีผลเฉพาะตอนอยู่ใกล้ทะเล/สระ");
            Add("ParticleQuality", "Particles Quality", Pick(t, "0", "1", "1", "2"), "กลาง", "ควัน ระเบิด ไฟ — ตอนยิงกัน/รถชนเยอะ FPS ตกเพราะค่านี้");
            Add("GrassQuality", "Grass Quality", Pick(t, "0", "0", "0", "1"), "สูง",
                "หญ้ากิน FPS มากที่สุดในเกม (ทั้ง GPU และ CPU) โดยเฉพาะนอกเมือง — Normal ก็พอ เว้นแต่การ์ดแรงมาก" + (cpuWeak ? " (CPU ไม่แรง: คง Normal)" : ""));
            if (cpuWeak && t != "L") { var g = a.Items.Last(); g.Recommended = "0"; }
            Add("SSAO", "Ambient Occlusion", Pick(t, "0", "0", "1", "1"), "กลาง", "เงาตามซอก/มุม ทำให้ภาพมีมิติขึ้น");
            Add("Tessellation", "Tessellation", Pick(t, "0", "0", "1", "1"), "กลาง", "รายละเอียดผิวต้นไม้/ถนน — เห็นต่างน้อย");
            Add("AnisotropicFiltering", "Anisotropic Filtering", hw.HasDedicated ? "16" : "4", "ต่ำ", "ทำให้พื้นถนนไกล ๆ คมขึ้น เกือบไม่กิน FPS — ควรเปิด 16x");
            Add("FXAA_Enabled", "FXAA", "true", "ต่ำ", "ลบขอบหยักแบบเบามาก — ใช้แทน MSAA");
            Add("MSAA", "MSAA", "0", "สูง", "ลบขอบหยักแบบหนัก กิน FPS 20-40% และกิน VRAM — ปิด ใช้ FXAA แทน");
            Add("TXAA_Enabled", "NVIDIA TXAA", "false", "สูง", "ต้องเปิด MSAA ด้วย ภาพเบลอ — ปิด");

            // ---- Advanced Graphics (CPU หนัก — FiveM ส่วนใหญ่ติดคอขวดที่ CPU)
            string lod = cpuWeak ? Pick(t, "0.000000", "0.000000", "0.300000", "0.500000") : Pick(t, "0.000000", "0.300000", "0.500000", "0.800000");
            Add("LodScale", "Distance Scaling", lod, "สูง", "ระยะที่ของไกล ๆ ยังแสดงรายละเอียด — กิน CPU มาก เป็นตัวหลักที่ทำให้ FPS ตกในเมือง", section: "Advanced");
            Add("MaxLodScale", "Extended Distance Scaling", "0.000000", "สูง", "หนักมากและเซิร์ฟเวอร์ส่วนใหญ่ไม่ได้ประโยชน์ — ปิด (0%)", section: "Advanced");
            Add("HdStreamingInFlight", "High Detail Streaming While Flying", "false", "กลาง", "โหลด texture ละเอียดตอนบิน ทำให้กระตุกตอนบิน — ปิด", section: "Advanced");
            Add("Shadow_LongShadows", "Long Shadows", "false", "กลาง", "เงายาวตอนเช้า/เย็น — ปิด", section: "Advanced");
            Add("UltraShadows_Enabled", "High Resolution Shadows", "false", "สูง", "เงาความละเอียดสูง หนักมาก — ปิด", section: "Advanced");
            Add("PostFX", "Post FX", Pick(t, "0", "0", "1", "1"), "กลาง", "ฟุ้ง แสงจ้า Motion blur — สูงไปทำให้ภาพมัวตอนขับรถ");
            Add("DoF", "Depth of Field", "false", "กลาง", "เบลอฉากหลัง ทำให้มองไกลไม่ชัด — ปิด", section: "Advanced");
            Add("MotionBlurStrength", "Motion Blur", "0.000000", "ต่ำ", "ภาพเบลอตอนเลี้ยว เสียเปรียบตอนยิง/ขับ — 0");

            // ---- Display
            int maxHz = hw.Gpus.Select(g => g.RefreshMax).DefaultIfEmpty(0).Max();
            if (maxHz >= 50) Add("RefreshRate", "Refresh Rate", maxHz.ToString(CultureInfo.InvariantCulture), "ต่ำ", $"ให้เกมใช้ refresh rate สูงสุดของจอ ({maxHz} Hz) — ถ้าตั้งต่ำกว่าจอ เกมจะลื่นไม่เต็มที่", section: "Display");
            Add("VSync", "VSync", "0", "กลาง", "เปิดแล้ว input lag เพิ่มและ FPS ถูกล็อก — ปิด แล้วจำกัด FPS ใน driver แทน (ดูคำแนะนำด้านล่าง)", section: "Display");
            cur.TryGetValue("Windowed", out string win);
            Add("Windowed", "Screen Type", win ?? "2", "ต่ำ",
                "Fullscreen ได้ input lag ต่ำกว่าเล็กน้อย แต่ FiveM สลับหน้าจอ (Alt+Tab) แล้วจอดำ/ค้างบ่อย — Windowed Borderless เหมาะกับคนที่ Alt+Tab บ่อย (ไม่เปลี่ยนให้)", apply: false, section: "Display");
            Add("DX_Version", "DirectX Version", "2", "ต่ำ", "FiveM ใช้ DirectX 11 — ค่าอื่นทำให้บางอย่างหายหรือเปิดไม่ขึ้น", section: "Display");

            // ---- คำแนะนำนอกเมนูกราฟิก
            int cap = maxHz >= 100 ? maxHz - 3 : 0;
            if (hw.HasNvidia) a.Tips.Add("จำกัด FPS: NVIDIA Control Panel > Manage 3D settings > Max Frame Rate" + (cap > 0 ? $" = {cap}" : "") + " · เปิด Low Latency Mode = On (หรือใช้ tweak gpu.nvidia)");
            else if (hw.HasAmdGpu) a.Tips.Add("จำกัด FPS: AMD Software > Gaming > Graphics > Frame Rate Target Control" + (cap > 0 ? $" = {cap}" : "") + " · เปิด Radeon Anti-Lag");
            if (cap > 0) a.Tips.Add($"ตั้ง cap ไว้ต่ำกว่า refresh rate 3 FPS ({cap}) ทำให้ frame time นิ่งและ input lag ต่ำกว่าปล่อย FPS ไม่จำกัด");
            if (hw.VramMB >= 7900) a.Tips.Add("ใน FiveM: Settings > Game > เปิด 'Extended Texture Budget' — ลด texture หาย/ดำในเซิร์ฟเวอร์ที่มีของ custom เยอะ (มีผลกับ VRAM 8 GB ขึ้นไป)");
            else if (hw.VramMB > 0) a.Tips.Add("ใน FiveM: อย่าเปิด 'Extended Texture Budget' (VRAM ต่ำกว่า 8 GB จะยิ่งกระตุก)");
            a.Tips.Add("Population Density / Variety: เซิร์ฟเวอร์ส่วนใหญ่กำหนดจำนวนคน/รถเอง ค่านี้ในเกมจึงมีผลน้อย — ถ้า FPS ตกตอนรถเยอะ ลดได้");
            a.Tips.Add("ค่าในไฟล์มีผลตอนเปิดเกมครั้งถัดไป — ปรับในเกมได้เลยที่ Esc > Settings > Graphics / Advanced Graphics");
            return a;
        }

        public static List<Finding> AsFindings(Advice a) =>
            a.Items.Select(i => new Finding(i.Differs ? (i.Apply ? "WARN" : "INFO") : "OK", $"{i.Section} › {i.Menu}",
                $"ตอนนี้ {Label(i.Key, i.Current)} → แนะนำ {Label(i.Key, i.Recommended)} (กิน FPS {i.Impact})", i.Why)).ToList();
    }
}
