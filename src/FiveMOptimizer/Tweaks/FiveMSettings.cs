using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using FiveMOptimizer.Core;

namespace FiveMOptimizer.Tweaks
{
    /// <summary>
    /// สำรอง/คืนปุ่มลัด (keybind) และค่าต่าง ๆ ของ FiveM เป็น zip เดียว — ใช้ตอนลง Windows ใหม่/ย้ายเครื่อง
    /// นำเข้าได้เฉพาะไฟล์ชื่อที่กำหนด ไปยังตำแหน่งที่กำหนดเท่านั้น และ backup ไฟล์เดิมก่อนเขียนทับ (ย้อนได้)
    /// </summary>
    public static class FiveMSettings
    {
        private const long MaxEntry = 4L * 1024 * 1024;

        public static string CitizenCfg => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "CitizenFX", "fivem.cfg");

        /// <summary>ชื่อใน zip -> ไฟล์จริง + คำอธิบาย</summary>
        public static List<(string entry, string path, string what)> Files()
        {
            var fm = FiveM.Paths();
            return new List<(string, string, string)>
            {
                ("CitizenFX/fivem.cfg", CitizenCfg, "ปุ่มลัดที่ตั้งเอง (keybind ของเซิร์ฟ) + ค่า convar ของ FiveM"),
                ("CitizenFX/gta5_settings.xml", fm.Settings[0], "กราฟิก/เสียง/การแสดงผลในเกม"),
                ("FiveM.app/CitizenFX.ini", Path.Combine(fm.App, "CitizenFX.ini"), "ค่า client ของ FiveM (update channel ฯลฯ)"),
                ("GTA V/settings.xml", fm.Settings[1], "ค่า GTA V (ถ้ามี)"),
            };
        }

        public static string Export(string zipPath = null)
        {
            if (zipPath == null)
            {
                string desk = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
                zipPath = Path.Combine(Directory.Exists(desk) ? desk : Fmo.Root, $"FiveM-settings_{DateTime.Now:yyyyMMdd_HHmm}.zip");
            }
            string tmp = zipPath + ".tmp";
            int n = 0;
            using (var fs = new FileStream(tmp, FileMode.Create, FileAccess.Write))
            using (var z = new ZipArchive(fs, ZipArchiveMode.Create))
            {
                foreach (var (entry, path, what) in Files())
                {
                    if (!File.Exists(path)) continue;
                    try
                    {
                        SafeFs.RequireRealFile(path);
                        if (new FileInfo(path).Length > MaxEntry) { Fmo.Log("  ข้าม (ใหญ่ผิดปกติ): " + entry, LogLevel.WARN); continue; }
                        var e = z.CreateEntry(entry, CompressionLevel.Optimal);
                        using (var src = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                        using (var dst = e.Open()) src.CopyTo(dst);
                        Fmo.Log($"  + {entry} ({what})"); n++;
                    }
                    catch (Exception ex) { Fmo.Log($"  ข้าม {entry}: {ex.Message}", LogLevel.WARN); }
                }
            }
            if (n == 0) { File.Delete(tmp); throw new FmoException("ไม่พบไฟล์ค่าของ FiveM ในเครื่อง — เปิด FiveM เข้าเซิร์ฟ 1 ครั้งก่อน"); }
            if (File.Exists(zipPath)) File.Delete(zipPath);
            File.Move(tmp, zipPath);
            Fmo.Log($"สำรองค่า FiveM {n} ไฟล์ -> {zipPath}", LogLevel.OK);
            return zipPath;
        }

        /// <summary>รายการในไฟล์ zip ที่รู้จัก (ไว้ให้ผู้ใช้ดูก่อนยืนยัน)</summary>
        public static List<string> Peek(string zipPath)
        {
            var known = Files().ToDictionary(x => x.entry, x => x.what, StringComparer.Ordinal);
            using (var z = ZipFile.OpenRead(zipPath))
                return z.Entries.Where(e => known.ContainsKey(e.FullName)).Select(e => $"{e.FullName} — {known[e.FullName]}").ToList();
        }

        public static int Import(string zipPath)
        {
            if (FiveM.Running()) throw new FmoException("ปิด FiveM ก่อน (เกมจะเขียนทับค่าตอนปิด)");
            var fi = new FileInfo(Path.GetFullPath(zipPath));
            if (!fi.Exists || fi.Length > 32L * 1024 * 1024) throw new FmoException("ไม่พบไฟล์ หรือไฟล์ใหญ่ผิดปกติ");
            var map = Files().ToDictionary(x => x.entry, x => x.path, StringComparer.Ordinal);
            int n = 0;
            Backup.Start(); Fmo.CurrentTweak = "fivem.settings";
            try
            {
                using (var z = ZipFile.OpenRead(fi.FullName))
                {
                    foreach (var e in z.Entries)
                    {
                        // เฉพาะชื่อที่รู้จักตรงตัว (กัน zip-slip / ไฟล์แปลกปลอม)
                        if (!map.TryGetValue(e.FullName, out string target)) { if (e.Length > 0) Fmo.Log("  ข้ามไฟล์ที่ไม่รู้จัก: " + e.FullName, LogLevel.WARN); continue; }
                        if (e.Length > MaxEntry) { Fmo.Log("  ข้าม (ใหญ่ผิดปกติ): " + e.FullName, LogLevel.WARN); continue; }
                        string dir = Path.GetDirectoryName(target);
                        if (!Directory.Exists(dir)) { Fmo.Log($"  ข้าม {e.FullName}: ไม่มีโฟลเดอร์ปลายทาง (ยังไม่เคยเปิด FiveM/GTA V ในเครื่องนี้)", LogLevel.WARN); continue; }
                        byte[] data;
                        using (var s = e.Open()) using (var ms = new MemoryStream()) { s.CopyTo(ms); data = ms.ToArray(); }
                        if (data.LongLength > MaxEntry) continue;
                        if (File.Exists(target)) Ops.BackupFile(target);   // ตรวจ link + เก็บไฟล์เดิมไว้ย้อน
                        else SafeFs.RequireRealFile(target);
                        var t = new FileInfo(target);
                        if (t.Exists && t.IsReadOnly) t.IsReadOnly = false;
                        File.WriteAllBytes(target, data);
                        Fmo.Log("  คืน " + e.FullName + " -> " + FiveMInsight.Redact(target, int.MaxValue)); n++;
                    }
                }
            }
            finally
            {
                var b = Backup.Save(new[] { "fivem.settings" }, keep: false); if (b != null) Fmo.Log("backup ไฟล์เดิม: " + b, LogLevel.OK);
                Fmo.CurrentTweak = null;
            }
            Fmo.Log($"คืนค่า FiveM {n} ไฟล์แล้ว — เปิดเกมได้เลย", LogLevel.OK);
            return n;
        }
    }
}
