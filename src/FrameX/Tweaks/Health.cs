using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using FrameX.Core;

namespace FrameX.Tweaks
{
    /// <summary>
    /// หน้าสุขภาพเครื่อง: รวมผลจากทุกตัวตรวจ (เครื่อง / ค่าที่ถูกเปลี่ยนกลับ / การเล่นจริง / เซิร์ฟเวอร์ / crash / พื้นที่) ไว้หน้าเดียว
    /// เรียงจากเรื่องที่ควรแก้ก่อน และใส่ปุ่มแก้ให้รายการที่แก้ได้
    /// </summary>
    public static class Health
    {
        public sealed class Report
        {
            public List<Finding> Items = new List<Finding>();
            public int Bad, Warn, Info, Ok;
            public List<string> Errors = new List<string>();
        }

        private static readonly Regex TweakRx = new Regex(@"\b(power|game|fivem|sys|gpu|net|input|cpu|booster|auto)\.[a-z0-9]+\b");

        private static int Rank(string lv) => lv == "BAD" ? 0 : lv == "WARN" ? 1 : lv == "INFO" ? 2 : 3;

        public static Report Build(Action<string> progress = null)
        {
            var r = new Report();
            var all = new List<(Finding f, int source)>();
            void Add(string step, int src, Func<IEnumerable<Finding>> get)
            {
                progress?.Invoke(step);
                try { foreach (var f in get() ?? Enumerable.Empty<Finding>()) all.Add((f, src)); }
                catch (Exception e) { r.Errors.Add(step + ": " + Engine.Unwrap(e).Message); }
            }

            // ---- 1) tweak ที่ถูก Windows เปลี่ยนกลับ
            Add("ตรวจค่าที่ถูกเปลี่ยนกลับ", 0, () =>
            {
                var items = Drift.Check();
                if (items.Count == 0) return new[] { new Finding("OK", "Tweak", "ไม่มี tweak ที่ถูก Windows เปลี่ยนกลับ") };
                return new[] { new Finding("WARN", "Tweak", $"{items.Count} tweak ถูกเปลี่ยนกลับ (มักเกิดหลัง Windows Update): {string.Join(", ", items.Select(i => i.T.Id))}", "กดใช้อีกครั้ง — ค่าเดิมยังอยู่ใน backup") { ActionId = "drift", ActionLabel = "ใช้อีกครั้ง" } };
            });
            // ---- 2) ปัญหาที่เกิดซ้ำตอนเล่นจริง
            Add("สรุปการเล่นล่าสุด", 1, () => PlayStats.Recurring());
            // ---- 2b) FPS ตกหลังเปลี่ยน driver/tweak, เซิร์ฟเวอร์ที่ FPS ต่ำผิดปกติ, สิ่งที่ทำให้กระตุกซ้ำ ๆ (เฉพาะเรื่องที่ควรดู)
            Add("ประวัติ FPS", 1, () => FpsHistory.Findings(FpsHistory.Points()).Where(x => x.Level == "WARN" || x.Level == "BAD"));
            Add("สาเหตุกระตุก", 1, () => Stutter.Findings().Where(x => x.Level == "WARN" || x.Level == "BAD"));
            // ---- 3) เครื่อง (รวม overlay / RGB / พื้นที่ / update channel)
            Add("ตรวจเครื่อง", 2, () => Diagnostics.Run(Diagnostics.Detect()));
            // ---- 4) เซิร์ฟเวอร์จาก log
            Add("อ่าน log ของเซิร์ฟเวอร์", 3, () => FiveMInsight.ServerFindings(30));
            // ---- 5) crash
            Add("ตรวจ crash", 4, () => Doctor.Crashes(30));
            // ---- 6) โปรแกรมที่ชนกับ FiveM / Wi-Fi
            Add("ตรวจโปรแกรมที่ชน", 5, () => Conflicts.Scan().Where(x => x.Level != "OK"));
            // ---- 7) เสียงเกมเบาลงตอนคุยวอยซ์
            Add("ตรวจเสียง", 6, () =>
            {
                var t = Engine.Get("game.ducking");
                if (t == null || Engine.State(t, Engine.MergeParams(t, null)) == Engine.StOn) return Enumerable.Empty<Finding>();
                return new[] { new Finding("WARN", "เสียง", "Windows ลดเสียงเกมลง 80% ทุกครั้งที่มีคนพูดใน voice (FiveM/Discord) — เสียงรถ/ปืนหายตอนคุย", "ใช้ game.ducking") };
            });

            // ---- ปุ่มแก้
            foreach (var (f, src) in all)
            {
                if (f.ActionId != null || f.Level == "OK") continue;
                string text = f.Message + " " + f.Fix;
                if (text.Contains("ล้างไฟล์ build เก่า")) { f.ActionId = "cleanbuilds"; f.ActionLabel = "ล้างไฟล์"; continue; }
                if (text.Contains("ล้าง NUI storage")) { f.ActionId = "cleannui"; f.ActionLabel = "ล้าง"; continue; }
                if (text.Contains("'Auto (ตาม VRAM)'") || text.Contains("กราฟิก Auto")) { f.ActionId = "graphics:Auto"; f.ActionLabel = "กราฟิก Auto"; continue; }
                if (text.Contains("ล้าง Cache FiveM")) { f.ActionId = "cleancache"; f.ActionLabel = "ล้าง cache"; continue; }
                if (src == 3 && (f.Area == "ดาวน์โหลด" || f.Area == "สคริปต์" || f.Area == "ค้าง" || f.Area == "สรุป")) { f.ActionId = "admin"; f.ActionLabel = "คัดลอกส่งแอดมิน"; continue; }
                if (f.Area == "NUI" || (src == 1 && f.Message.Contains("NUI"))) { f.ActionId = "admin"; f.ActionLabel = "คัดลอกส่งแอดมิน"; continue; }
                if (src == 4 && f.Level != "INFO") { f.ActionId = "crashes"; f.ActionLabel = "ดูรายละเอียด"; continue; }
                // tweak ที่ระบุใน "วิธีแก้" และยังไม่ได้ใช้
                foreach (Match m in TweakRx.Matches(f.Fix ?? ""))
                {
                    var t = Engine.Get(m.Value);
                    if (t == null || !t.Supported(Fmo.Win) || t.Category == "Booster") continue;
                    string st;
                    try { st = Engine.State(t, Engine.MergeParams(t, Drift.Load().Obj(t.Id)?.Obj("params"))); } catch { continue; }
                    if (st == Engine.StOn) continue;
                    f.ActionId = "apply:" + t.Id; f.ActionLabel = "ใช้ " + t.Id;
                    break;
                }
                if (f.ActionId == null && (f.Area == "VRAM" || f.Area == "ความร้อน" || f.Area == "DPC" || (src == 1 && f.Area == "เกิดซ้ำ"))) { f.ActionId = "monitor"; f.ActionLabel = "Live monitor"; }
            }

            // ---- เรียง: ระดับ แล้วตามลำดับความสำคัญของแหล่ง (drift > การเล่นจริง > เครื่อง > เซิร์ฟเวอร์ > crash)
            r.Items = all.OrderBy(x => Rank(x.f.Level)).ThenBy(x => x.source).Select(x => x.f)
                         .GroupBy(f => f.Level + "|" + f.Message).Select(g => g.First()).ToList();
            r.Bad = r.Items.Count(x => x.Level == "BAD"); r.Warn = r.Items.Count(x => x.Level == "WARN");
            r.Info = r.Items.Count(x => x.Level == "INFO"); r.Ok = r.Items.Count(x => x.Level == "OK");
            return r;
        }

        public static string Headline(Report r) =>
            r.Bad > 0 ? $"ต้องแก้ด่วน {r.Bad} · ควรดู {r.Warn} · ข้อมูล {r.Info} · ปกติ {r.Ok}" :
            r.Warn > 0 ? $"ไม่มีเรื่องด่วน · ควรดู {r.Warn} · ข้อมูล {r.Info} · ปกติ {r.Ok}" :
            $"เครื่องพร้อมเล่น · ข้อมูล {r.Info} · ปกติ {r.Ok}";
    }
}
