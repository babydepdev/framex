using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using FrameX.Core;
using Microsoft.Win32;

namespace FrameX.Tweaks
{
    /// <summary>เซิร์ฟเวอร์ที่บันทึกไว้ + กราฟิกที่ใช้กับเซิร์ฟเวอร์นั้น (กด "เล่น" = ตั้งกราฟิกแล้วเข้าเซิร์ฟเวอร์เลย)</summary>
    public sealed class ServerProfile
    {
        public string Name, Code, Graphics;   // Graphics "" = ไม่เปลี่ยน
    }

    public static class ServerProfiles
    {
        public static string File => Path.Combine(Fmo.Root, "config", "servers.json");
        public static readonly string[] GraphicsChoices = { "", "Auto", "FPS", "Competitive", "Balanced" };

        private static readonly Regex CfxRx = new Regex(@"^(?:https?://)?(?:cfx\.re/join/)?([a-z0-9]{4,10})/?$", RegexOptions.IgnoreCase);
        private static readonly Regex IpRx = new Regex(@"^((25[0-5]|2[0-4]\d|1?\d?\d)(\.(25[0-5]|2[0-4]\d|1?\d?\d)){3}):(\d{2,5})$");

        /// <summary>แปลงที่ผู้ใช้พิมพ์ (cfx.re/join/abc123 / abc123 / 1.2.3.4:30120) เป็นปลายทางที่ใช้กับ fivem://connect/ — null = ไม่ถูกต้อง</summary>
        public static string NormalizeCode(string input)
        {
            string s = (input ?? "").Trim();
            var ip = IpRx.Match(s);
            if (ip.Success) { int port = int.Parse(ip.Groups[5].Value, Fmo.IC); return port >= 1 && port <= 65535 ? s : null; }
            var m = CfxRx.Match(s);
            return m.Success ? "cfx.re/join/" + m.Groups[1].Value.ToLowerInvariant() : null;
        }

        public static string CleanName(string n)
        {
            n = new string((n ?? "").Where(c => !char.IsControl(c) && Path.GetInvalidFileNameChars().All(x => x != c)).ToArray()).Trim();
            return n.Length > 40 ? n.Substring(0, 40).Trim() : n;
        }

        public static List<ServerProfile> Load()
        {
            var list = new List<ServerProfile>();
            try
            {
                if (!System.IO.File.Exists(File) || !(Json.ReadFile(File) is List<object> arr)) return list;
                foreach (var o in arr.OfType<JObj>())
                {
                    // ตรวจทุกค่าตอนอ่าน (ไฟล์อาจถูกแก้) — ใช้ได้แค่รูปแบบที่ปลอดภัยเท่านั้น
                    string name = CleanName(o.Str("Name")), code = NormalizeCode(o.Str("Code")), g = o.Str("Graphics") ?? "";
                    if (name == "" || code == null || !GraphicsChoices.Contains(g)) continue;
                    if (list.Any(x => x.Name.Equals(name, StringComparison.OrdinalIgnoreCase))) continue;
                    list.Add(new ServerProfile { Name = name, Code = code, Graphics = g });
                }
            }
            catch (Exception e) { Fmo.Log("อ่าน servers.json ไม่ได้: " + e.Message, LogLevel.WARN); }
            return list;
        }

        public static void Save(List<ServerProfile> list) =>
            Json.WriteFile(File, list.Take(50).Select(p => (object)new JObj { ["Name"] = p.Name, ["Code"] = p.Code, ["Graphics"] = p.Graphics ?? "" }).ToList());

        public static ServerProfile Find(string name) => Load().FirstOrDefault(p => p.Name.Equals(CleanName(name), StringComparison.OrdinalIgnoreCase));

        public static string FiveMExe => Path.Combine(FiveM.Paths().Root, "FiveM.exe");

        /// <summary>ตั้งกราฟิก (ถ้าเกมปิดอยู่) แล้วสั่ง FiveM เข้าเซิร์ฟเวอร์</summary>
        public static void Play(ServerProfile p)
        {
            string code = NormalizeCode(p.Code) ?? throw new FmoException("รหัสเซิร์ฟเวอร์ไม่ถูกต้อง: " + p.Code);
            Fmo.Log($"เข้าเซิร์ฟเวอร์ '{p.Name}' ({code})", LogLevel.HEAD);
            AutoTune.MarkLaunch(p);   // ให้ Auto mode รู้ว่าการเล่นครั้งนี้คือเซิร์ฟเวอร์ไหน (FPS เป้าหมาย)
            if (!string.IsNullOrEmpty(p.Graphics))
            {
                if (FiveM.Running()) Fmo.Log("  FiveM เปิดอยู่ — ไม่เปลี่ยนกราฟิก (เกมจะเขียนทับ) ปิดเกมแล้วกดเล่นใหม่ถ้าต้องการกราฟิกของเซิร์ฟเวอร์นี้", LogLevel.WARN);
                else Engine.RunSingle("fivem.graphics", new JObj { ["Profile"] = p.Graphics }, false);
            }
            Launch(code);
        }

        /// <summary>
        /// เปิด FiveM.exe fivem://connect/... ด้วยสิทธิ์ผู้ใช้ปกติ (token ของ Explorer) ไม่ใช่สิทธิ์ admin ของโปรแกรมนี้
        /// (เกมที่รันเป็น admin = mod/สคริปต์ของเซิร์ฟเวอร์ก็ได้สิทธิ์ admin ไปด้วย) — ถ้าเกมเปิดอยู่แล้ว FiveM ส่งคำสั่งต่อให้ตัวที่เปิดอยู่เอง
        /// </summary>
        public static void Launch(string code)
        {
            string exe = FiveMExe;
            if (!System.IO.File.Exists(exe)) throw new FmoException("ไม่พบ FiveM.exe ที่ " + exe + " (ตั้งโฟลเดอร์ FiveM ในเมนูเครื่องมือ)");
            string url = "fivem://connect/" + code;
            if (!Regex.IsMatch(url, @"^fivem://connect/[a-z0-9./:]+$", RegexOptions.IgnoreCase)) throw new FmoException("ปลายทางไม่ถูกต้อง");
            ShellNative.StartUnelevated(exe, "\"" + url + "\"", Path.GetDirectoryName(exe));
            Fmo.Log("  สั่ง FiveM เข้า " + code, LogLevel.OK);
        }

        /// <summary>ทางลัดบน Desktop ของผู้ใช้: ดับเบิลคลิก = ตั้งกราฟิก + เข้าเซิร์ฟเวอร์</summary>
        public static string CreateShortcut(ServerProfile p)
        {
            string desk = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
            string lnk = Path.Combine(desk, "FiveM - " + CleanName(p.Name) + ".lnk");
            string fiveIcon = System.IO.File.Exists(FiveMExe) ? FiveMExe : null;   // ใช้ไอคอน FiveM ให้หาง่ายบน Desktop
            ShellNative.CreateShortcut(lnk, Fmo.ExePath, "-Play \"" + CleanName(p.Name) + "\"", "เข้าเซิร์ฟเวอร์ " + p.Name + " ด้วย FrameX", fiveIcon);
            Fmo.Log("สร้างทางลัด " + lnk, LogLevel.OK);
            return lnk;
        }
    }
}
