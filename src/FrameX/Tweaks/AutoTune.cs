using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using FrameX.Core;

namespace FrameX.Tweaks
{
    /// <summary>
    /// FPS เป้าหมาย: หลังเล่นเซิร์ฟเวอร์ที่บันทึกไว้ (เซิร์ฟเวอร์ของฉัน) แล้ว FPS เฉลี่ยต่ำกว่าเป้า → ลดกราฟิกของเซิร์ฟเวอร์นั้นลง 1 ขั้น (Balanced → Competitive → FPS)
    /// ครั้งถัดไปที่เล่นเซิร์ฟเวอร์นั้นผ่านปุ่ม "เล่น" ของ FrameX: FPS ดีขึ้น ≥ 5% = เก็บไว้ / ไม่ดีขึ้น = คืนค่าเดิมแล้วหยุด (มักติดที่สคริปต์เซิร์ฟเวอร์หรือ CPU)
    /// ทำงานใน Auto mode ตอนเกมปิด — กราฟิกมีผลเฉพาะเมื่อเข้าเซิร์ฟเวอร์ผ่าน FrameX (ต้องตั้งก่อนเปิดเกม)
    /// </summary>
    public static class AutoTune
    {
        public sealed class Settings { public bool Enabled; public int TargetFps = 60; }

        internal sealed class State
        {
            public string Key = "", PendFrom, PendTo, Note = "";
            public double PendFps;
            public DateTime PendAt;
            public bool Done;
        }

        private static string File => Path.Combine(Fmo.Root, "config", "autotune.json");
        private static string LaunchFile => Path.Combine(Fmo.Root, "config", "lastlaunch.json");
        private static readonly string[] Ladder = { "Balanced", "Competitive", "FPS" };
        public const double KeepGain = 0.05, Margin = 0.97;

        // ---------------------------------------------------------------- ไฟล์ตั้งค่า + สถานะต่อเซิร์ฟเวอร์
        private static JObj Raw()
        {
            try { return System.IO.File.Exists(File) ? Json.ReadFile(File) as JObj ?? new JObj() : new JObj(); }
            catch { return new JObj(); }
        }

        public static Settings Load()
        {
            var o = Raw();
            var s = new Settings { Enabled = P.ToBool(o["Enabled"]) };
            int t = (int)Json.Num(o["TargetFps"], 60);
            s.TargetFps = Math.Max(30, Math.Min(500, t));
            return s;
        }

        public static void Save(Settings s)
        {
            var o = Raw();
            o["Enabled"] = s.Enabled; o["TargetFps"] = (long)Math.Max(30, Math.Min(500, s.TargetFps));
            Json.WriteFile(File, o);
        }

        private static State Get(JObj servers, string name)
        {
            var o = servers?[name] as JObj;
            if (o == null) return new State();
            DateTime.TryParse(o.Str("PendAt"), Fmo.IC, System.Globalization.DateTimeStyles.None, out var at);
            return new State
            {
                Key = o.Str("Key") ?? "", PendFrom = o.Str("PendFrom"), PendTo = o.Str("PendTo"), PendFps = Json.Num(o["PendFps"]), PendAt = at,
                Done = P.ToBool(o["Done"]), Note = o.Str("Note") ?? ""
            };
        }

        private static JObj ToJ(State s) => new JObj
        {
            ["Key"] = s.Key ?? "", ["PendFrom"] = s.PendFrom, ["PendTo"] = s.PendTo, ["PendFps"] = Math.Round(s.PendFps, 1),
            ["PendAt"] = s.PendTo == null ? null : s.PendAt.ToString("s", Fmo.IC), ["Done"] = s.Done, ["Note"] = s.Note ?? ""
        };

        /// <summary>สถานะสั้น ๆ ของเซิร์ฟเวอร์ (แสดงในหน้า เซิร์ฟเวอร์ของฉัน) — null = ยังไม่มี</summary>
        public static string Status(string server)
        {
            var o = Raw();
            if (!P.ToBool(o["Enabled"])) return null;
            var st = Get(o["Servers"] as JObj, server);
            if (st.PendTo != null) return $"ลดเป็น {st.PendTo} แล้ว (เดิม {st.PendFrom}, FPS {st.PendFps:0}) — รอเล่นครั้งถัดไปเพื่อดูผล";
            return string.IsNullOrEmpty(st.Note) ? null : st.Note;
        }

        /// <summary>เริ่มปรับใหม่สำหรับเซิร์ฟเวอร์นี้ (ล้างสถานะ "หยุดแล้ว")</summary>
        public static void Reset(string server)
        {
            var o = Raw();
            if (o["Servers"] is JObj sv && sv.Contains(server)) { sv.Remove(server); Json.WriteFile(File, o); }
        }

        /// <summary>จำว่าเพิ่งกด "เล่น" เซิร์ฟเวอร์ไหน (ใช้จับคู่กับการเล่นที่ Auto mode บันทึก)</summary>
        public static void MarkLaunch(ServerProfile p)
        {
            try { Json.WriteFile(LaunchFile, new JObj { ["Name"] = p.Name, ["Graphics"] = p.Graphics ?? "", ["At"] = DateTime.Now.ToString("s", Fmo.IC) }); } catch { }
        }

        // ---------------------------------------------------------------- การตัดสินใจ (pure — ทดสอบได้ใน selftest)
        internal static string Lower(string g)
        {
            int i = Array.IndexOf(Ladder, g);
            return i >= 0 && i + 1 < Ladder.Length ? Ladder[i + 1] : null;
        }

        /// <param name="current">กราฟิกที่ตั้งไว้ในเซิร์ฟเวอร์ (Auto / Balanced / Competitive / FPS)</param>
        /// <param name="effective">profile ที่ใช้จริง (Auto → ที่ AutoPick เลือก)</param>
        /// <param name="viaFrameX">การเล่นครั้งนี้เข้าผ่านปุ่ม เล่น ของ FrameX หลังจากตั้งค่าครั้งล่าสุด (กราฟิกที่ตั้งไว้ถูกใช้จริง)</param>
        /// <returns>ข้อความแจ้งผู้ใช้ (null = ไม่มีอะไรเปลี่ยน) + กราฟิกใหม่ของเซิร์ฟเวอร์ (null = ไม่เปลี่ยน)</returns>
        internal static (string msg, string newGfx) Decide(State st, string server, string current, string effective, double fps, double cpuBound, int target, bool viaFrameX)
        {
            var (msg, gfx) = DecideCore(st, server, ref current, ref effective, fps, cpuBound, target, viaFrameX, out string kept);
            if (kept != null) msg = msg == null ? $"{server}: {kept}" : $"{server}: {kept} · " + msg.Substring(server.Length + 2);
            return (msg, gfx);
        }

        private static (string msg, string newGfx) DecideCore(State st, string server, ref string current, ref string effective, double fps, double cpuBound, int target, bool viaFrameX, out string kept)
        {
            kept = null;
            if (st.PendTo != null)
            {
                if (!viaFrameX) return (null, null);   // กราฟิกใหม่ยังไม่ถูกใช้ (ไม่ได้เข้าผ่าน FrameX) — รอครั้งหน้า
                double gain = st.PendFps <= 0 ? 0 : (fps - st.PendFps) / st.PendFps;
                string from = st.PendFrom, to = st.PendTo;
                st.PendFrom = st.PendTo = null;
                if (gain < KeepGain)
                {
                    st.Done = true;
                    st.Note = $"ลด {from} → {to} แล้ว FPS ไม่ดีขึ้น ({fps:0} เทียบ {fps / (1 + gain):0}) — คืนเป็น {from} แล้วหยุดปรับ (น่าจะติดที่สคริปต์ของเซิร์ฟเวอร์หรือ CPU)";
                    return ($"{server}: {st.Note}", from);
                }
                st.Note = $"{from} → {to} ช่วยได้ +{gain * 100:0}% (FPS {fps:0})";
                current = effective = to;
                if (fps >= target * Margin) { st.Note += $" — ถึงเป้า {target} แล้ว"; return ($"{server}: {st.Note}", null); }
                kept = st.Note;   // ยังไม่ถึงเป้า -> ลดต่ออีกขั้นด้านล่าง
            }
            if (st.Done) return (null, null);
            if (fps >= target * Margin) { st.Note = $"FPS เฉลี่ย {fps:0} ถึงเป้า {target} แล้ว"; return (null, null); }
            // ติด CPU หนักและกราฟิกต่ำแล้ว: ลดต่อก็ไม่ช่วย (Balanced ยังลดได้ เพราะ Competitive ลด Distance Scaling ซึ่งกิน CPU)
            if (cpuBound >= 70 && effective != "Balanced")
            {
                st.Done = true;
                st.Note = $"FPS {fps:0} ต่ำกว่าเป้า {target} แต่ติดที่ CPU {cpuBound:0}% ของเฟรม — ลดกราฟิกต่อช่วยได้น้อย (ดู 'สคริปต์ไหนกิน FPS')";
                return ($"{server}: {st.Note}", null);
            }
            string next = Lower(effective);
            if (next == null)
            {
                st.Done = true;
                st.Note = $"FPS {fps:0} ต่ำกว่าเป้า {target} แต่กราฟิกต่ำสุดแล้ว ({effective})";
                return ($"{server}: {st.Note}", null);
            }
            st.PendFrom = current; st.PendTo = next; st.PendFps = fps; st.PendAt = DateTime.Now;
            st.Note = "";
            return ($"{server}: FPS เฉลี่ย {fps:0} ต่ำกว่าเป้า {target} — ครั้งหน้าที่กด เล่น ผ่าน FrameX จะใช้กราฟิก {next} (เดิม {current}) แล้ววัดผลให้", next);
        }

        // ---------------------------------------------------------------- เรียกจาก Auto mode หลังบันทึกการเล่น
        /// <returns>ข้อความแจ้งผู้ใช้ (null = ไม่มีอะไรเปลี่ยน)</returns>
        public static string AfterPlay(JObj rec)
        {
            var o = Raw();
            if (rec == null || !P.ToBool(o["Enabled"])) return null;
            int target = Math.Max(30, Math.Min(500, (int)Json.Num(o["TargetFps"], 60)));
            if (!(rec["Fps"] is JObj f) || Json.Num(f["Avg"]) <= 0) return null;
            double fps = Json.Num(f["Avg"]), cpuBound = f["CpuBound"] == null ? -1 : Json.Num(f["CpuBound"]);
            DateTime.TryParse(rec.Str("Time"), Fmo.IC, System.Globalization.DateTimeStyles.None, out var start);
            string key = rec.Str("Server") ?? "";

            // เซิร์ฟเวอร์ไหน: กด เล่น ใน FrameX ไม่เกิน 15 นาทีก่อนเกมเริ่ม / หรือเคยจับคู่ key ของเซิร์ฟเวอร์นี้ไว้แล้ว
            string launched = null; DateTime launchAt = DateTime.MinValue;
            try
            {
                if (System.IO.File.Exists(LaunchFile) && Json.ReadFile(LaunchFile) is JObj l && DateTime.TryParse(l.Str("At"), Fmo.IC, System.Globalization.DateTimeStyles.None, out launchAt)
                    && start >= launchAt.AddMinutes(-1) && start - launchAt <= TimeSpan.FromMinutes(15)) launched = l.Str("Name");
            }
            catch { }
            var servers = o["Servers"] as JObj ?? new JObj();
            string name = launched;
            if (name == null && key != "") name = servers.FirstOrDefault(kv => kv.Value is JObj s && s.Str("Key") == key).Key;
            var prof = name == null ? null : ServerProfiles.Find(name);
            if (prof == null || string.IsNullOrEmpty(prof.Graphics)) return null;   // "ไม่เปลี่ยนกราฟิก" = ไม่แตะ

            var st = Get(servers, prof.Name);
            if (key != "") st.Key = key;
            bool viaFrameX = launched != null && (st.PendTo == null || launchAt >= st.PendAt);
            string effective = prof.Graphics == "Auto" ? Graphics.AutoPick().profile : prof.Graphics;
            var (msg, newGfx) = Decide(st, prof.Name, prof.Graphics, effective, fps, cpuBound, target, viaFrameX);
            if (newGfx != null && newGfx != prof.Graphics)
            {
                var list = ServerProfiles.Load();
                var p = list.FirstOrDefault(x => x.Name.Equals(prof.Name, StringComparison.OrdinalIgnoreCase));
                if (p != null) { p.Graphics = newGfx; ServerProfiles.Save(list); }
            }
            servers[prof.Name] = ToJ(st);
            o["Servers"] = servers;
            try { Json.WriteFile(File, o); } catch (Exception e) { Fmo.Log("บันทึก autotune.json ไม่ได้: " + e.Message, LogLevel.WARN); }
            if (msg != null) Fmo.Log("FPS เป้าหมาย: " + msg, LogLevel.OK);
            return msg;
        }
    }
}
