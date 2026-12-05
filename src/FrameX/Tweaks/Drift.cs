using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using FrameX.Core;

namespace FrameX.Tweaks
{
    /// <summary>
    /// จำว่า tweak ไหนถูก apply (config\applied.json) แล้วตรวจว่าถูกเปลี่ยนกลับหรือไม่
    /// (Windows Update / feature update / driver update มักคืนค่า power plan, Game DVR, service, VBS)
    /// </summary>
    public static class Drift
    {
        private static string AppliedFile => Path.Combine(Fmo.Root, "config", "applied.json");
        private static string NotifiedFile => Path.Combine(Fmo.Root, "config", "drift.json");
        private static readonly object _lock = new object();

        /// <summary>tweak ที่มีสถานะตรวจได้ (ไม่ใช่งานครั้งเดียว)</summary>
        public static bool Trackable(Tweak t) => t != null && t.Category != "Booster" && (t.Registry != null || t.Test != null);

        /// <summary>งานครั้งเดียว (ล้าง/flush) — ไม่มีสถานะ "เปิดอยู่" ให้แสดงเป็นสวิตช์</summary>
        public static readonly HashSet<string> OneShot = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "fivem.cache", "net.flushdns", "sys.temp" };

        public static bool IsOneShot(Tweak t) => t != null && (t.Category == "Booster" || OneShot.Contains(t.Id));

        /// <summary>
        /// จำใน applied.json ว่าใช้แล้ว — ทุก tweak ที่ค้างผลไว้ (ไม่ใช่งานครั้งเดียว)
        /// ตัวที่ตรวจจากเครื่องไม่ได้ (เช่น power.plan / net.dns / gpu.nvidia) ใช้บันทึกนี้แทนสถานะ "ใช้แล้ว"
        /// </summary>
        public static bool Remembered(Tweak t) => t != null && !IsOneShot(t);

        /// <summary>id ของ tweak ที่ FrameX บันทึกว่าใช้แล้ว (และยังไม่ได้ย้อน)</summary>
        public static HashSet<string> AppliedIds() => new HashSet<string>(Load().Keys, StringComparer.OrdinalIgnoreCase);

        private static bool _warned;

        public static JObj Load()
        {
            lock (_lock)
            {
                try
                {
                    if (!File.Exists(AppliedFile)) return new JObj();
                    // ค่าที่จะถูก "ใช้อีกครั้ง" ด้วยสิทธิ์ admin — นอก Program Files ต้องมีลายเซ็นของโปรแกรม
                    if (!Integrity.Trusted(AppliedFile)) { if (_warned) return new JObj(); _warned = true; Fmo.Log("applied.json ไม่มีลายเซ็น/ถูกแก้ไข — ไม่ใช้ข้อมูลนี้ (apply ใหม่อีกครั้งจะบันทึกใหม่)", LogLevel.WARN); return new JObj(); }
                    return Json.ReadFile(AppliedFile) as JObj ?? new JObj();
                }
                catch { return new JObj(); }
            }
        }

        private static void Save(JObj o)
        {
            Json.WriteFile(AppliedFile, o);
            if (!Integrity.InProtectedDir(AppliedFile)) Integrity.Sign(AppliedFile);
        }

        public static void Record(JObj results, Func<string, JObj> paramsOf)
        {
            if (results == null || results.Count == 0) return;
            lock (_lock)
            {
                var o = Load();
                foreach (var kv in results)
                {
                    var t = Engine.Get(kv.Key);
                    string r = kv.Value as string;
                    if (!Remembered(t) || (r != "OK" && r != "Partial")) continue;   // Check() ยังตรวจเฉพาะตัวที่ Trackable
                    o[kv.Key] = new JObj { ["params"] = paramsOf(kv.Key) ?? Engine.MergeParams(t, null), ["time"] = DateTime.Now.ToString("s", Fmo.IC), ["build"] = BuildKey() };
                }
                try { Save(o); } catch (Exception e) { Fmo.Log("บันทึก applied.json ไม่ได้: " + e.Message, LogLevel.WARN); }
            }
        }

        public static void Forget(IEnumerable<string> ids)
        {
            lock (_lock)
            {
                var o = Load(); bool ch = false;
                foreach (var id in ids ?? Enumerable.Empty<string>()) if (o.Contains(id)) { o.Remove(id); ch = true; }
                if (ch) try { Save(o); } catch { }
            }
        }

        public static string BuildKey()
        {
            try
            {
                using (var k = Reg.Open("HKLM\\SOFTWARE\\Microsoft\\Windows NT\\CurrentVersion"))
                    return Convert.ToString(k?.GetValue("CurrentBuildNumber"), Fmo.IC) + "." + Convert.ToString(k?.GetValue("UBR"), Fmo.IC);
            }
            catch { return ""; }
        }

        public sealed class Item { public Tweak T; public JObj P; public string State, AppliedBuild; }

        /// <summary>tweak ที่เคย apply แต่ตอนนี้ไม่ตรงแล้ว</summary>
        public static List<Item> Check()
        {
            var o = Load();
            var list = new List<Item>();
            foreach (var kv in o)
            {
                var t = Engine.Get(kv.Key);
                if (!Trackable(t) || !t.Supported(Fmo.Win)) continue;
                var rec = kv.Value as JObj ?? new JObj();
                var p = Engine.MergeParams(t, rec.Obj("params") ?? new JObj());
                string st = Engine.State(t, p);
                if (st == Engine.StOff || st == Engine.StPartial) list.Add(new Item { T = t, P = p, State = st, AppliedBuild = rec.Str("build") });
            }
            return list;
        }

        public static string Describe(List<Item> items)
        {
            string now = BuildKey();
            bool upd = items.Any(i => !string.IsNullOrEmpty(i.AppliedBuild) && i.AppliedBuild != now);
            return $"พบ {items.Count} tweak ถูกเปลี่ยนกลับ{(upd ? $" (Windows อัปเดตเป็น build {now} หลังจาก apply)" : "")}:\n" +
                   string.Join("\n", items.Select(i => $"• {i.T.Name} [{i.T.Id}] — {i.State}"));
        }

        public static Engine.ApplyResult Reapply(List<Item> items)
        {
            var tw = new JObj();
            foreach (var i in items) tw[i.T.Id] = new JObj { ["enabled"] = true, ["params"] = i.P };
            var cfg = new JObj { ["name"] = "Re-apply (drift)", ["createRestorePoint"] = false, ["fivemPath"] = Fmo.FiveMRoot ?? "", ["tweaks"] = tw };
            return Engine.ApplyConfig(cfg, false, true);
        }

        /// <summary>ใช้โดย watcher: แจ้งเตือนครั้งเดียวต่อชุด tweak ที่เปลี่ยน (ไม่แจ้งซ้ำทุกรอบ)</summary>
        public static void CheckAndNotify()
        {
            List<Item> items;
            try { items = Check(); } catch (Exception e) { Fmo.Log("ตรวจ drift ไม่ได้: " + e.Message, LogLevel.WARN); return; }
            string key = string.Join(",", items.Select(i => i.T.Id).OrderBy(x => x)) + "@" + BuildKey();
            string last = "";
            try { if (File.Exists(NotifiedFile)) last = (Json.ReadFile(NotifiedFile) as JObj)?.Str("key") ?? ""; } catch { }
            if (items.Count == 0) { if (last != "") try { File.Delete(NotifiedFile); } catch { } return; }
            if (key == last) return;
            try { Json.WriteFile(NotifiedFile, new JObj { ["key"] = key, ["time"] = DateTime.Now.ToString("s", Fmo.IC), ["ids"] = items.Select(i => (object)i.T.Id).ToList() }); } catch { }
            Fmo.Log(Describe(items).Replace("\n", " "), LogLevel.WARN);
            Toast.Show("FrameX: ค่าถูกเปลี่ยนกลับ", $"{items.Count} tweak ถูก Windows เปลี่ยนกลับ — เปิด FrameX เพื่อใช้อีกครั้ง");
        }
    }

    /// <summary>balloon แจ้งเตือนที่ tray (ไม่บล็อก) — คลิกเพื่อเปิดโปรแกรม</summary>
    public static class Toast
    {
        public static void Show(string title, string text, bool warn = true)
        {
            var th = new Thread(() =>
            {
                try
                {
                    using (var ni = new System.Windows.Forms.NotifyIcon())
                    {
                        try { ni.Icon = System.Drawing.Icon.ExtractAssociatedIcon(Fmo.ExePath); } catch { ni.Icon = System.Drawing.SystemIcons.Warning; }
                        ni.Text = "FrameX";
                        ni.Visible = true;
                        bool done = false;
                        ni.BalloonTipClicked += (s, e) => { try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(Fmo.ExePath) { UseShellExecute = true }); } catch { } done = true; };
                        ni.BalloonTipClosed += (s, e) => done = true;
                        ni.ShowBalloonTip(15000, title, text, warn ? System.Windows.Forms.ToolTipIcon.Warning : System.Windows.Forms.ToolTipIcon.Info);
                        var t0 = DateTime.Now;
                        while (!done && (DateTime.Now - t0).TotalSeconds < 30) { System.Windows.Forms.Application.DoEvents(); Thread.Sleep(100); }
                        ni.Visible = false;
                    }
                }
                catch { }
            }) { IsBackground = true };
            th.SetApartmentState(ApartmentState.STA);
            th.Start();
        }
    }
}
