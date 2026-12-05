using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;
using FrameX.Core;
using Microsoft.Win32;

namespace FrameX.Tweaks
{
    // ==================================================================== Graphics profiles (gta5_settings.xml)
    public static class Graphics
    {
        // ค่า quality: 0=Normal 1=High 2=Very High
        private static readonly string[] Keys =
        {
            "TextureQuality", "ShaderQuality", "ShadowQuality", "ReflectionQuality", "ReflectionMSAA", "WaterQuality", "ParticleQuality", "GrassQuality",
            "SSAO", "Tessellation", "MSAA", "AnisotropicFiltering", "FXAA_Enabled", "TXAA_Enabled", "Shadow_SoftShadows", "UltraShadows_Enabled",
            "Shadow_ParticleShadows", "Shadow_LongShadows", "Reflection_MipBlur", "Lighting_FogVolumes", "Shader_SSA", "PostFX", "DoF",
            "MotionBlurStrength", "LodScale", "PedLodBias", "VehicleLodBias", "MaxLodScale", "HdStreamingInFlight", "VSync"
        };
        private static readonly Dictionary<string, string[]> Values = new Dictionary<string, string[]>
        {
            ["FPS"] = new[] { "1", "0", "0", "0", "0", "0", "0", "0", "0", "0", "0", "4", "false", "false", "0", "false", "false", "false", "false", "false", "false", "0", "false", "0.000000", "0.000000", "0.000000", "0.000000", "0.000000", "false", "0" },
            ["Competitive"] = new[] { "1", "0", "0", "0", "0", "0", "0", "0", "0", "0", "0", "16", "true", "false", "0", "false", "false", "false", "false", "false", "false", "0", "false", "0.000000", "0.500000", "0.200000", "0.000000", "0.000000", "false", "0" },
            ["Balanced"] = new[] { "2", "1", "1", "1", "0", "1", "1", "1", "1", "1", "0", "16", "true", "false", "1", "false", "true", "false", "true", "true", "true", "1", "false", "0.000000", "0.750000", "0.200000", "0.100000", "0.000000", "false", "0" },
        };
        public static readonly string[] ProfileNames = { "Auto", "FPS", "Competitive", "Balanced", "Custom" };

        /// <summary>เลือก profile + TextureQuality ตาม VRAM จริงและความละเอียดจอ (เซิร์ฟเวอร์ FiveM มี texture custom มากกว่า GTA ปกติ จึงเผื่อไว้)</summary>
        public static (string profile, int texture, string why) AutoPick()
        {
            double vram = Vram.TotalMB();
            bool dedicated = vram > 0;
            long px = 1920L * 1080;
            try
            {
                foreach (var g in Wmi.TryQuery("SELECT CurrentHorizontalResolution, CurrentVerticalResolution FROM Win32_VideoController"))
                    px = Math.Max(px, Convert.ToInt64(g["CurrentHorizontalResolution"] ?? 0L) * Convert.ToInt64(g["CurrentVerticalResolution"] ?? 0L));
            }
            catch { }
            bool hiRes = px > 1920L * 1080 + 1;
            string res = hiRes ? "จอใหญ่กว่า 1080p" : "จอ 1080p";
            if (!dedicated) return ("FPS", 0, "ไม่พบการ์ดจอแยก/อ่าน VRAM ไม่ได้ — ใช้ค่าต่ำสุด");
            double gb = vram / 1024;
            if (gb < 3) return ("FPS", 0, $"VRAM {gb:0.#} GB — ต่ำสุด, texture Normal");
            if (gb < 5) return ("Competitive", hiRes ? 0 : 1, $"VRAM {gb:0.#} GB + {res} — texture {(hiRes ? "Normal" : "High")}");
            if (gb < 7) return ("Competitive", 1, $"VRAM {gb:0.#} GB — texture High");
            if (gb < 11) return ("Balanced", hiRes ? 1 : 2, $"VRAM {gb:0.#} GB + {res} — texture {(hiRes ? "High" : "Very High")}");
            return ("Balanced", 2, $"VRAM {gb:0.#} GB — texture Very High");
        }

        public static List<KeyValuePair<string, string>> Map(P p)
        {
            var map = new List<KeyValuePair<string, string>>();
            string prof = p.Str("Profile");
            int autoTex = -1;
            if (string.Equals(prof, "Auto", StringComparison.OrdinalIgnoreCase))
            {
                var (ap, tex, why) = AutoPick();
                Fmo.Log($"  Auto: {why} → profile {ap}");
                prof = ap; autoTex = tex;
            }
            if (prof != "Custom")
            {
                if (!Values.ContainsKey(prof)) { Fmo.Log($"  ไม่รู้จัก graphics profile '{prof}' (ใช้ FPS)", LogLevel.WARN); prof = "FPS"; }
                for (int i = 0; i < Keys.Length; i++) map.Add(new KeyValuePair<string, string>(Keys[i], Values[prof][i]));
                if (autoTex >= 0) map[0] = new KeyValuePair<string, string>("TextureQuality", autoTex.ToString(Fmo.IC));
            }
            foreach (var kv in p.Obj("Settings"))
            {
                string v = kv.Value is bool b ? (b ? "true" : "false") : Convert.ToString(kv.Value, Fmo.IC);
                int ix = map.FindIndex(x => x.Key == kv.Key);
                if (ix >= 0) map[ix] = new KeyValuePair<string, string>(kv.Key, v); else map.Add(new KeyValuePair<string, string>(kv.Key, v));
            }
            return map;
        }

        public static void Apply(P p)
        {
            var fm = FiveM.Paths();
            var cand = new List<string> { fm.Settings[0] };
            if (p.Bool("IncludeGtaV")) cand.Add(fm.Settings[1]);   // GTA V story/Online แก้เฉพาะเมื่อผู้ใช้เลือก
            var files = cand.Where(File.Exists).ToList();
            if (files.Count == 0) throw new SkipException("ไม่พบ gta5_settings.xml — เปิด FiveM เข้าเซิร์ฟเวอร์ 1 ครั้งแล้วออก จากนั้นลองใหม่");
            if (FiveM.Running()) throw new SkipException("FiveM เปิดอยู่ — ปิดเกมก่อน มิฉะนั้นเกมจะเขียนทับค่า");
            var map = Map(p);
            Fmo.Log($"  profile: {p.Str("Profile")}  ({map.Count} ค่า)");
            foreach (var f in files)
            {
                Ops.BackupFile(f);
                var x = new XmlDocument { PreserveWhitespace = true };
                x.Load(f);
                int changed = 0; var missing = new List<string>();
                foreach (var kv in map)
                {
                    if (!Regex.IsMatch(kv.Key, "^[A-Za-z_][A-Za-z0-9_]*$")) { Fmo.Log("  ชื่อ setting ไม่ถูกต้อง: " + kv.Key, LogLevel.WARN); continue; }
                    var nodes = x.SelectNodes("//" + kv.Key);
                    if (nodes == null || nodes.Count == 0) { missing.Add(kv.Key); continue; }
                    foreach (XmlElement n in nodes.OfType<XmlElement>())
                    {
                        string old = n.GetAttribute("value");
                        if (old == kv.Value) continue;
                        if (Fmo.DryRun) Fmo.Log($"  [จำลอง] {kv.Key} : {old} -> {kv.Value}", LogLevel.DRY);
                        else { n.SetAttribute("value", kv.Value); Fmo.Log($"  {kv.Key} : {old} -> {kv.Value}"); }
                        changed++;
                    }
                }
                if (!Fmo.DryRun && changed > 0)
                {
                    var fi = new FileInfo(f);
                    if (fi.IsReadOnly) fi.IsReadOnly = false;
                    // บันทึก UTF-8 ไม่มี BOM (เหมือนไฟล์ที่เกมเขียนเอง)
                    var ws = new XmlWriterSettings { Encoding = new UTF8Encoding(false) };
                    using (var w = XmlWriter.Create(f, ws)) x.Save(w);
                }
                // ตั้ง Read-only แม้ค่าตรงอยู่แล้ว (เดิมทำเฉพาะตอนมีค่าเปลี่ยน -> ไฟล์ยังเขียนได้ เกมเขียนทับได้)
                if (p.Bool("MakeReadOnly") && !new FileInfo(f).IsReadOnly)
                {
                    if (Fmo.DryRun) Fmo.Log("  [จำลอง] ตั้งไฟล์เป็น Read-only", LogLevel.DRY);
                    else { new FileInfo(f).IsReadOnly = true; Fmo.Log("  ตั้งไฟล์เป็น Read-only (เกมจะเขียนทับไม่ได้)"); }
                }
                if (missing.Count > 0) Fmo.Log($"  ไม่มีในไฟล์ (ข้าม {missing.Count}): {string.Join(", ", missing)}", LogLevel.WARN);
                Fmo.Log($"  {f} : แก้ไข {changed} ค่า", LogLevel.OK);
            }
        }
    }

    // ==================================================================== Startup apps (กลไกเดียวกับ Task Manager > Startup)
    public sealed class StartupItem
    {
        public string Name, Command, Source, Approved;
        public bool Enabled;
    }

    public static class Startup
    {
        private const string Ap = "Software\\Microsoft\\Windows\\CurrentVersion\\Explorer\\StartupApproved";

        public static List<StartupItem> Items()
        {
            var sources = new[]
            {
                new { Src = "HKCU Run", Reg = true, Path = "HKCU\\Software\\Microsoft\\Windows\\CurrentVersion\\Run", Approved = "HKCU\\" + Ap + "\\Run" },
                new { Src = "HKLM Run", Reg = true, Path = "HKLM\\SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Run", Approved = "HKLM\\" + Ap + "\\Run" },
                new { Src = "HKLM Run32", Reg = true, Path = "HKLM\\SOFTWARE\\WOW6432Node\\Microsoft\\Windows\\CurrentVersion\\Run", Approved = "HKLM\\" + Ap + "\\Run32" },
                new { Src = "Startup (user)", Reg = false, Path = Environment.GetFolderPath(Environment.SpecialFolder.Startup), Approved = "HKCU\\" + Ap + "\\StartupFolder" },
                new { Src = "Startup (all users)", Reg = false, Path = Environment.GetFolderPath(Environment.SpecialFolder.CommonStartup), Approved = "HKLM\\" + Ap + "\\StartupFolder" },
            };
            var list = new List<StartupItem>();
            foreach (var s in sources)
            {
                var entries = new List<KeyValuePair<string, string>>();
                if (s.Reg)
                {
                    using (var k = Reg.Open(s.Path))
                        if (k != null) foreach (var n in k.GetValueNames()) if (n != "") entries.Add(new KeyValuePair<string, string>(n, Convert.ToString(k.GetValue(n), Fmo.IC)));
                }
                else if (!string.IsNullOrEmpty(s.Path) && Directory.Exists(s.Path))
                {
                    foreach (var f in Directory.GetFiles(s.Path)) if (!string.Equals(Path.GetFileName(f), "desktop.ini", StringComparison.OrdinalIgnoreCase)) entries.Add(new KeyValuePair<string, string>(Path.GetFileName(f), f));
                }
                foreach (var e in entries)
                {
                    var st = Reg.GetState(s.Approved, e.Key);
                    bool enabled = true;
                    // byte แรก: 02/06 = เปิด, 03/07 = ปิด (บิต 0)
                    if (st.Existed && st.Kind == RegistryValueKind.Binary && st.Value is byte[] b && b.Length > 0) enabled = (b[0] & 1) == 0;
                    list.Add(new StartupItem { Name = e.Key, Command = e.Value, Source = s.Src, Approved = s.Approved, Enabled = enabled });
                }
            }
            return list;
        }

        /// <summary>startup ของระบบความปลอดภัย (ไอคอน Windows Security / Defender) — ไม่ยอมปิด</summary>
        public static bool IsProtected(StartupItem it) =>
            Regex.IsMatch(it.Name ?? "", @"^(SecurityHealth|Windows ?Defender)$", RegexOptions.IgnoreCase) ||
            Regex.IsMatch(it.Command ?? "", @"\\(SecurityHealthSystray|MSASCuiL)\.exe", RegexOptions.IgnoreCase);

        public static bool Set(StartupItem it, bool enable)
        {
            if (!enable && IsProtected(it)) { Fmo.Log($"  ไม่ปิด startup '{it.Name}' (Windows Security)", LogLevel.WARN); return false; }
            byte[] bytes;
            if (enable) bytes = new byte[12] { 2, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0 };
            else
            {
                // 03 00 00 00 + FILETIME 8 byte (เวลาที่ปิด)
                bytes = new byte[12]; bytes[0] = 3;
                Array.Copy(BitConverter.GetBytes(DateTime.Now.ToFileTime()), 0, bytes, 4, 8);
            }
            Ops.SetReg(it.Approved, it.Name, RegistryValueKind.Binary, bytes);
            Fmo.Log($"  startup '{it.Name}' ({it.Source}) -> {(enable ? "เปิด" : "ปิด")}");
            return true;
        }

        public static bool Like(string text, string pattern) =>
            Regex.IsMatch(text ?? "", "^" + Regex.Escape(pattern).Replace("\\*", ".*").Replace("\\?", ".") + "$", RegexOptions.IgnoreCase);
    }

    // ==================================================================== NVIDIA Profile Inspector (.nip)
    public static class Nvidia
    {
        // SettingID (ทศนิยม)
        public const uint PREFERRED_PSTATE = 0x1057EB71;     // 274197361 : 1 = Prefer maximum performance
        public const uint PRERENDERLIMIT = 0x007BA09E;       // 8102046   : 1 = Low latency (max pre-rendered frames 1)
        public const uint QUALITY_ENHANCEMENTS = 0x00CE2691; // 13510289  : 0 quality / 10 performance / 20 high performance / 0xFFFFFFF6 high quality
        public const uint FRL_FPS = 0x10835002;              // 277041154 : Max Frame Rate (Frame Rate Limiter V3) 0 = ปิด, 1-1023 = FPS
        public const int FrlMax = 1023;

        public static void WriteNip(string profileName, IEnumerable<string> exes, IList<KeyValuePair<uint, long>> settings, string path)
        {
            var sb = new StringBuilder();
            sb.AppendLine("<?xml version=\"1.0\" encoding=\"utf-16\"?>");
            sb.AppendLine("<ArrayOfProfile>");
            sb.AppendLine("  <Profile>");
            sb.AppendLine("    <ProfileName>" + SecurityElement.Escape(profileName) + "</ProfileName>");
            sb.AppendLine("    <Executeables>");
            foreach (var e in exes) sb.AppendLine("      <string>" + SecurityElement.Escape(e.ToLowerInvariant()) + "</string>");
            sb.AppendLine("    </Executeables>");
            sb.AppendLine("    <Settings>");
            foreach (var kv in settings)
            {
                uint v = unchecked((uint)kv.Value);   // ค่าติดลบ (-10) -> uint32 (0xFFFFFFF6)
                sb.AppendLine("      <ProfileSetting>");
                sb.AppendLine("        <SettingNameInfo> </SettingNameInfo>");
                sb.AppendLine("        <SettingID>" + kv.Key.ToString(Fmo.IC) + "</SettingID>");
                sb.AppendLine("        <SettingValue>" + v.ToString(Fmo.IC) + "</SettingValue>");
                sb.AppendLine("        <ValueType>Dword</ValueType>");
                sb.AppendLine("      </ProfileSetting>");
            }
            sb.AppendLine("    </Settings>");
            sb.AppendLine("  </Profile>");
            sb.AppendLine("</ArrayOfProfile>");
            File.WriteAllText(path, sb.ToString(), Encoding.Unicode);
        }
    }
}
