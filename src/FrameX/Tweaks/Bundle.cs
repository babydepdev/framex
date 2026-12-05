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
    /// รวมไฟล์สำหรับส่งให้แอดมินเซิร์ฟเวอร์/ทีม FiveM ช่วยดู crash เป็น zip เดียวบน Desktop
    /// log ทุกไฟล์ถูกลบชื่อผู้ใช้ / ชื่อเครื่อง / IP / token ก่อนใส่ — crash dump (.dmp) มีข้อมูลในหน่วยความจำของเกม จึงใส่เฉพาะเมื่อผู้ใช้เลือก
    /// </summary>
    public static class Bundle
    {
        private const long TailBytes = 2L * 1024 * 1024, MaxDump = 64L * 1024 * 1024;

        private static string Tail(string path)
        {
            SafeFs.RequireRealFile(path);   // ไม่อ่านผ่าน link (กันใช้สิทธิ์ admin อ่านไฟล์ลับมาใส่ zip)
            using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            {
                if (fs.Length > TailBytes) fs.Seek(-TailBytes, SeekOrigin.End);
                using (var r = new StreamReader(fs, Encoding.UTF8)) return FiveMInsight.Redact(r.ReadToEnd(), int.MaxValue);
            }
        }

        private static void AddText(ZipArchive z, string name, string text)
        {
            var e = z.CreateEntry(name, CompressionLevel.Optimal);
            using (var w = new StreamWriter(e.Open(), new UTF8Encoding(true))) w.Write(text);
        }

        private static string Lines(IEnumerable<Finding> fs) =>
            string.Join("\r\n", fs.Select(f => $"[{f.Level}] {f.Area}: {FiveMInsight.Redact(f.Message, int.MaxValue)}" + (string.IsNullOrEmpty(f.Fix) ? "" : "\r\n    -> " + f.Fix)));

        /// <summary>สร้าง zip คืน path ไฟล์ — step = ข้อความความคืบหน้า</summary>
        public static string Create(bool includeDumps, Action<string> step = null)
        {
            var fm = FiveM.Paths();
            string desk = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
            if (string.IsNullOrEmpty(desk) || !Directory.Exists(desk)) desk = Path.Combine(Fmo.Root, "logs");
            string outp = Path.Combine(desk, $"FrameX-crash-report_{DateTime.Now:yyyyMMdd_HHmm}.zip");
            string tmp = outp + ".tmp";
            var notes = new StringBuilder();
            notes.AppendLine("รายงานจาก FrameX " + Installer.Version + " — " + DateTime.Now.ToString("yyyy-MM-dd HH:mm"));
            notes.AppendLine("ลบชื่อผู้ใช้ ชื่อเครื่อง IP และ token ออกจาก log แล้ว" + (includeDumps ? " (crash dump .dmp เป็นไฟล์ดิบ — ส่งให้คนที่ไว้ใจเท่านั้น)" : ""));
            notes.AppendLine();

            using (var fs = new FileStream(tmp, FileMode.Create, FileAccess.Write))
            using (var z = new ZipArchive(fs, ZipArchiveMode.Create))
            {
                step?.Invoke("ข้อมูลเครื่อง");
                try { AddText(z, "01_เครื่อง.txt", FiveMInsight.Redact(SysInfo.Text(SysInfo.Collect()), int.MaxValue)); }
                catch (Exception e) { notes.AppendLine("ข้อมูลเครื่อง: " + e.Message); }

                step?.Invoke("วิเคราะห์ crash");
                try { AddText(z, "02_วิเคราะห์crash.txt", Lines(Doctor.Crashes(30))); }
                catch (Exception e) { notes.AppendLine("วิเคราะห์ crash: " + e.Message); }

                step?.Invoke("วิเคราะห์เซิร์ฟเวอร์");
                try { AddText(z, "03_เซิร์ฟเวอร์.txt", Lines(FiveMInsight.ServerFindings(30))); }
                catch (Exception e) { notes.AppendLine("วิเคราะห์เซิร์ฟเวอร์: " + e.Message); }

                step?.Invoke("tweak ที่ใช้อยู่");
                try
                {
                    var applied = Drift.Load();
                    AddText(z, "04_tweak.txt", applied.Count == 0 ? "(ไม่มีข้อมูล)" : string.Join("\r\n", applied.Keys.Select(k => $"{k}  ({Engine.Get(k)?.Name})")));
                }
                catch (Exception e) { notes.AppendLine("tweak: " + e.Message); }

                step?.Invoke("log ของ FiveM");
                string logDir = FiveMInsight.LogDir;
                if (Directory.Exists(logDir))
                    foreach (var f in new DirectoryInfo(logDir).GetFiles("CitizenFX_log_*.log").OrderByDescending(x => x.LastWriteTime).Take(5))
                    {
                        try { AddText(z, "logs/" + f.Name, Tail(f.FullName)); }
                        catch (Exception e) { notes.AppendLine(f.Name + ": " + e.Message); }
                    }
                else notes.AppendLine("ไม่พบโฟลเดอร์ log ของ FiveM");

                try
                {
                    var mine = new DirectoryInfo(Path.Combine(Fmo.Root, "logs")).GetFiles("*.log").Where(x => x.Name.StartsWith("framex_", StringComparison.OrdinalIgnoreCase) || x.Name.StartsWith("fmo_", StringComparison.OrdinalIgnoreCase)).OrderByDescending(x => x.LastWriteTime).FirstOrDefault();
                    if (mine != null) AddText(z, "logs/" + mine.Name, Tail(mine.FullName));
                }
                catch { }

                if (includeDumps)
                {
                    step?.Invoke("crash dump");
                    string cd = Path.Combine(fm.App, "crashes");
                    if (Directory.Exists(cd))
                        foreach (var d in new DirectoryInfo(cd).GetFiles("*.dmp").OrderByDescending(x => x.LastWriteTime).Take(2))
                        {
                            if (d.Length > MaxDump) { notes.AppendLine($"{d.Name}: ใหญ่เกิน {MaxDump / 1048576} MB — ไม่ใส่"); continue; }
                            try
                            {
                                SafeFs.RequireRealFile(d.FullName);
                                var e = z.CreateEntry("crashes/" + d.Name, CompressionLevel.Optimal);
                                using (var src = new FileStream(d.FullName, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                                using (var dst = e.Open()) src.CopyTo(dst);
                            }
                            catch (Exception ex) { notes.AppendLine(d.Name + ": " + ex.Message); }
                        }
                }
                AddText(z, "00_อ่านก่อน.txt", notes.ToString());
            }
            if (File.Exists(outp)) File.Delete(outp);
            File.Move(tmp, outp);
            Fmo.Log("สร้างไฟล์รายงาน crash: " + outp, LogLevel.OK);
            return outp;
        }
    }
}
