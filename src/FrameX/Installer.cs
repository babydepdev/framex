using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows;
using FrameX.Core;
using FrameX.Tweaks;
using FrameX.Ui;
using Microsoft.Win32;

namespace FrameX
{
    /// <summary>ติดตั้ง / อัปเดต / ถอนการติดตั้ง (exe ตัวเดียว)</summary>
    public static class Installer
    {
        public const string UninstallKey = "HKLM\\SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Uninstall\\FrameX";
        public const string LegacyUninstallKey = "HKLM\\SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Uninstall\\5MOptimizer";
        public static string Dir => Fmo.InstallDir;
        public static string Exe => Path.Combine(Dir, Fmo.AppName + ".exe");
        public static string Version =>typeof(Installer).Assembly.GetName().Version.ToString(3);

        private static string DesktopLnk => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory), Fmo.Brand + ".lnk");
        private static string StartLnk => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonPrograms), Fmo.Brand + ".lnk");
        // ทางลัดชื่อเดิม (5M Optimizer / FRAME X) ก่อนเปลี่ยนชื่อเป็น FrameX — ลบตอนติดตั้ง/ถอน
        private static string[] LegacyLnks => new[] { Fmo.LegacyAppName, Fmo.LegacyBrand }
            .SelectMany(n => new[]
            {
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory), n + ".lnk"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonPrograms), n + ".lnk"),
            }).ToArray();

        public static bool IsInstalled => File.Exists(Exe);
        /// <summary>exe ของเวอร์ชันก่อน 2.2 (C:\Program Files\5M Optimizer\5M Optimizer.exe)</summary>
        public static string LegacyExe => Path.Combine(Fmo.LegacyInstallDir, Fmo.LegacyAppName + ".exe");
        public static bool HasLegacyInstall => File.Exists(LegacyExe);

        private static bool Ask(string msg, bool quiet) =>
            quiet || ThaiBox.Show(msg, Fmo.Brand, MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes;

        private static void Info(string msg, bool quiet, bool error = false)
        {
            Fmo.Log(msg, error ? LogLevel.ERR : LogLevel.OK);
            if (!quiet) ThaiBox.Show(msg, Fmo.Brand, MessageBoxButton.OK, error ? MessageBoxImage.Error : MessageBoxImage.Information);
        }

        public static void Shortcut(string lnk, string target, string args = null, string desc = null)
        {
            Type t = Type.GetTypeFromProgID("WScript.Shell");
            object sh = Activator.CreateInstance(t);
            try
            {
                object sc = t.InvokeMember("CreateShortcut", System.Reflection.BindingFlags.InvokeMethod, null, sh, new object[] { lnk });
                Type st = sc.GetType();
                st.InvokeMember("TargetPath", System.Reflection.BindingFlags.SetProperty, null, sc, new object[] { target });
                st.InvokeMember("WorkingDirectory", System.Reflection.BindingFlags.SetProperty, null, sc, new object[] { Path.GetDirectoryName(target) });
                st.InvokeMember("IconLocation", System.Reflection.BindingFlags.SetProperty, null, sc, new object[] { target + ",0" });
                st.InvokeMember("Description", System.Reflection.BindingFlags.SetProperty, null, sc, new object[] { desc ?? "ปรับแต่ง Windows สำหรับ FiveM" });
                if (!string.IsNullOrEmpty(args)) st.InvokeMember("Arguments", System.Reflection.BindingFlags.SetProperty, null, sc, new object[] { args });
                st.InvokeMember("Save", System.Reflection.BindingFlags.InvokeMethod, null, sc, null);
                System.Runtime.InteropServices.Marshal.FinalReleaseComObject(sc);
            }
            finally { System.Runtime.InteropServices.Marshal.FinalReleaseComObject(sh); }
        }

        /// <summary>ติดตั้งหรืออัปเดตทับ (เก็บ backups / logs / config ของผู้ใช้ไว้)</summary>
        public static bool Install(bool silent)
        {
            string src = Path.GetFullPath(Fmo.ExePath);
            if (string.Equals(src, Path.GetFullPath(Exe), StringComparison.OrdinalIgnoreCase)) { Info("โปรแกรมนี้คือตัวที่ติดตั้งอยู่แล้ว", silent); return true; }
            bool update = IsInstalled || HasLegacyInstall;
            // โปรแกรมที่ติดตั้งยังเปิดอยู่ (รวมตัวชื่อเดิม 5M Optimizer) -> เขียนทับไม่ได้
            // process ที่อ่าน path ไม่ได้ (เช่น Auto mode ที่ Task Scheduler รันในบัญชี/session อื่น) นับว่า "อาจเป็นตัวที่ติดตั้ง" ไว้ก่อน
            int self = Process.GetCurrentProcess().Id;
            var running = new List<Process>();
            foreach (var p in Process.GetProcessesByName(Fmo.AppName).Concat(Process.GetProcessesByName(Fmo.LegacyAppName)))
            {
                bool mine;
                try
                {
                    string f = p.MainModule.FileName;
                    mine = p.Id != self && (string.Equals(f, Exe, StringComparison.OrdinalIgnoreCase) || string.Equals(f, LegacyExe, StringComparison.OrdinalIgnoreCase));
                }
                catch { mine = p.Id != self; }
                if (mine) running.Add(p); else p.Dispose();
            }
            try
            {
                if (running.Count > 0)
                {
                    if (!Ask("FrameX ที่ติดตั้งไว้กำลังเปิดอยู่ (รวมถึง Auto mode)\nปิดโปรแกรมนั้นเพื่ออัปเดตไหม?", silent)) return false;
                    foreach (var p in running) { try { p.Kill(); } catch { } try { p.WaitForExit(5000); } catch { } }
                    if (running.Any(p => { try { return !p.HasExited; } catch { return false; } }))
                    { Info("ปิด FrameX ที่กำลังทำงานอยู่ไม่ได้ — ปิดเองจาก Task Manager แล้วลองใหม่", silent, true); return false; }
                }
            }
            finally { foreach (var p in running) p.Dispose(); }
            try
            {
                Directory.CreateDirectory(Dir);
                foreach (var d in new[] { "backups", "logs", "config" }) Directory.CreateDirectory(Path.Combine(Dir, d));
                string tmp = Exe + ".new";
                File.Copy(src, tmp, true);
                if (File.Exists(Exe)) File.Replace(tmp, Exe, null); else File.Move(tmp, Exe);
                // ไฟล์ติดตั้งที่ดาวน์โหลดจากเบราว์เซอร์มีเครื่องหมายอินเทอร์เน็ตติดมา (File.Copy คัดลอกไปด้วย และ File.Replace
                // เก็บของไฟล์เดิมไว้) -> ทุกครั้งที่เปิดโปรแกรม Windows จะถามยืนยันความปลอดภัยก่อน แล้วถาม UAC อีกรอบ = ยืนยัน 2 ครั้ง
                if (!Native.RemoveZoneIdentifier(Exe)) Fmo.Log("ลบเครื่องหมายไฟล์จากอินเทอร์เน็ตไม่ได้ — Windows อาจถามยืนยันก่อนเปิดโปรแกรม", LogLevel.WARN);

                // ติดตั้งเวอร์ชันก่อน 2.2 (ชื่อ 5M Optimizer) ไว้ -> ย้ายข้อมูล / task / registry มาเป็น FrameX
                MigrateLegacy();

                foreach (var old in LegacyLnks) { try { if (File.Exists(old)) File.Delete(old); } catch { } }
                Shortcut(DesktopLnk, Exe);
                Shortcut(StartLnk, Exe);

                long size = new FileInfo(Exe).Length / 1024;
                Reg.Write(UninstallKey, "DisplayName", RegistryValueKind.String, Fmo.Brand);
                Reg.Write(UninstallKey, "DisplayVersion", RegistryValueKind.String, Version);
                Reg.Write(UninstallKey, "Publisher", RegistryValueKind.String, "FrameX");
                Reg.Write(UninstallKey, "InstallLocation", RegistryValueKind.String, Dir);
                Reg.Write(UninstallKey, "DisplayIcon", RegistryValueKind.String, "\"" + Exe + "\",0");
                Reg.Write(UninstallKey, "UninstallString", RegistryValueKind.String, "\"" + Exe + "\" /uninstall");
                Reg.Write(UninstallKey, "QuietUninstallString", RegistryValueKind.String, "\"" + Exe + "\" /uninstall /quiet");
                Reg.Write(UninstallKey, "EstimatedSize", RegistryValueKind.DWord, size);
                Reg.Write(UninstallKey, "NoModify", RegistryValueKind.DWord, 1);
                Reg.Write(UninstallKey, "NoRepair", RegistryValueKind.DWord, 1);
                Reg.Write(UninstallKey, "InstallDate", RegistryValueKind.String, DateTime.Now.ToString("yyyyMMdd", Fmo.IC));

                // Auto mode ที่เคยเปิดไว้ -> เริ่มใหม่ด้วยเวอร์ชันใหม่
                if (Tasks.Exists(Fmo.TaskFolder, Catalog.TaskAutoBoost)) { try { Tasks.Run(Fmo.TaskFolder, Catalog.TaskAutoBoost); } catch { } }
                Fmo.Log((update ? "อัปเดต" : "ติดตั้ง") + " FrameX " + Version + " -> " + Dir, LogLevel.OK);
                return true;
            }
            catch (Exception e)
            {
                Info("ติดตั้งไม่สำเร็จ: " + e.Message, silent, true);
                return false;
            }
        }

        public static bool Uninstall(bool quiet)
        {
            if (!Fmo.IsInstalledCopy && IsInstalled)
            {
                // เรียกจากที่อื่น -> ส่งต่อให้ตัวที่ติดตั้ง (มันลบตัวเองได้)
                Process.Start(new ProcessStartInfo(Exe, "/uninstall" + (quiet ? " /quiet" : "")) { UseShellExecute = false });
                return true;
            }
            if (!quiet && ThaiBox.Show("ถอนการติดตั้ง FrameX ไหม?", Fmo.Brand, MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return false;

            var backups = Backup.List();   // ใหม่ -> เก่า
            if (!quiet && backups.Count > 0 &&
                ThaiBox.Show($"มีไฟล์ backup {backups.Count} ไฟล์\nต้องการคืนค่า Windows กลับเป็นค่าก่อนใช้โปรแกรมก่อนถอนไหม?\n\n(ใช่ = กู้คืนทั้งหมด จากใหม่ไปเก่า / ไม่ = คงการตั้งค่าไว้)", Fmo.Brand, MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes)
            {
                foreach (var b in backups) { try { Backup.RestoreFile(b.FullName); } catch (Exception e) { Fmo.Log("กู้คืน " + b.Name + " ไม่สำเร็จ: " + e.Message, LogLevel.ERR); } }
            }

            // scheduled tasks ของโปรแกรม
            try
            {
                foreach (var folder in new[] { Fmo.TaskFolder, Fmo.LegacyTaskFolder })
                {
                    foreach (var n in Tasks.ListNames(folder)) { Tasks.Stop(folder, n); Tasks.Delete(folder, n); }
                    Tasks.DeleteFolderIfEmpty(folder);
                }
            }
            catch (Exception e) { Fmo.Log("ลบ scheduled task ไม่ได้: " + e.Message, LogLevel.WARN); }
            // ปิด Auto mode ที่ยังรันอยู่
            foreach (var p in Process.GetProcessesByName(Fmo.AppName).Concat(Process.GetProcessesByName(Fmo.LegacyAppName)))
            {
                try { if (p.Id != Process.GetCurrentProcess().Id && (string.Equals(p.MainModule.FileName, Exe, StringComparison.OrdinalIgnoreCase) || string.Equals(p.MainModule.FileName, LegacyExe, StringComparison.OrdinalIgnoreCase))) p.Kill(); } catch { }
            }

            foreach (var l in new[] { DesktopLnk, StartLnk }.Concat(LegacyLnks)) { try { if (File.Exists(l)) File.Delete(l); } catch { } }
            foreach (var key in new[] { UninstallKey, Tools.AppRegKey, LegacyUninstallKey, Tools.LegacyAppRegKey })
                try { Reg.Split(key, out var hk, out var sub); using (hk) hk.DeleteSubKeyTree(sub, false); } catch { }

            // ย้ายข้อมูลผู้ใช้ไป Documents
            string keep = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), Fmo.Brand + " (backup)");
            bool copied = true;
            try
            {
                foreach (var d in new[] { "backups", "logs", "config", "benchmarks", "reports" })
                {
                    string s = Path.Combine(Dir, d);
                    if (!Directory.Exists(s) || !Directory.EnumerateFileSystemEntries(s).Any()) continue;
                    string t = Path.Combine(keep, d);
                    if (Directory.Exists(t)) t += "_" + DateTime.Now.ToString("yyyyMMdd_HHmmss", Fmo.IC);
                    Directory.CreateDirectory(Path.GetDirectoryName(t));
                    CopyDir(s, t);
                }
            }
            catch (Exception e) { copied = false; Fmo.Log("ย้ายข้อมูลไม่ได้: " + e.Message, LogLevel.ERR); }

            if (!quiet)
            {
                if (copied) ThaiBox.Show($"ถอนการติดตั้งเรียบร้อย\nข้อมูล backup / log ถูกเก็บไว้ที่\n{keep}", Fmo.Brand, MessageBoxButton.OK, MessageBoxImage.Information);
                else ThaiBox.Show($"ถอนการติดตั้งแล้ว แต่คัดลอก backup ไป Documents ไม่สำเร็จ\nจึงไม่ลบข้อมูล — backup / log ยังอยู่ที่\n{Dir}", Fmo.Brand, MessageBoxButton.OK, MessageBoxImage.Warning);
            }

            // ลบหลังจาก process นี้ปิด (exe ลบตัวเองขณะรันไม่ได้)
            // คัดลอกข้อมูลสำเร็จ -> ลบทั้งโฟลเดอร์ / ไม่สำเร็จ -> ลบเฉพาะ exe เก็บ backups ไว้ (ไม่งั้นย้อนค่า Windows ไม่ได้อีก)
            if (Path.GetFullPath(Dir).TrimEnd('\\').EndsWith("\\" + Fmo.AppName, StringComparison.OrdinalIgnoreCase))
            {
                string cmd = copied ? $"rmdir /s /q \"{Dir}\"" : $"del /f /q \"{Exe}\"";
                Process.Start(new ProcessStartInfo(Native.Sys32("cmd.exe"), $"/c ping -n 4 127.0.0.1 >nul & {cmd}")
                { UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = Path.GetTempPath() });
            }
            return true;
        }

        // ================================================================ ย้ายจากชื่อเดิม (5M Optimizer, ก่อน 2.2)
        /// <summary>
        /// ย้ายของเวอร์ชันก่อน 2.2 มาอยู่ใต้ชื่อ FrameX: scheduled task (คง trigger เดิม), โฟลเดอร์ข้อมูล (backups / logs / config / benchmarks / tools),
        /// ค่าใน HKLM\SOFTWARE\5M Optimizer (รวมกุญแจลายเซ็น backup) และรายการใน Settings > Apps
        /// ทำซ้ำได้ — ส่วนที่ย้ายไม่ได้จะเขียน log แล้วข้าม ไม่ทำให้การติดตั้งล้ม
        /// </summary>
        private static void MigrateLegacy()
        {
            string oldDir = Fmo.LegacyInstallDir;
            if (string.Equals(Path.GetFullPath(oldDir).TrimEnd('\\'), Path.GetFullPath(Dir).TrimEnd('\\'), StringComparison.OrdinalIgnoreCase)) return;
            string Swap(string text) =>
                System.Text.RegularExpressions.Regex.Replace(
                    System.Text.RegularExpressions.Regex.Replace(text, System.Text.RegularExpressions.Regex.Escape(LegacyExe), Exe.Replace("$", "$$"), System.Text.RegularExpressions.RegexOptions.IgnoreCase),
                    System.Text.RegularExpressions.Regex.Escape(oldDir), Dir.Replace("$", "$$"), System.Text.RegularExpressions.RegexOptions.IgnoreCase);

            // 0) PresentMon ที่ Auto mode / แถบ FPS ของตัวเดิมเปิดไว้ ยังรันต่อหลังปิดตัวแม่ (จบเองเมื่อเกมปิด)
            //    และใช้โฟลเดอร์เดิมเป็น working directory -> ลบโฟลเดอร์เดิมไม่ได้ ปิดเฉพาะตัวที่รันจากโฟลเดอร์เดิม
            foreach (var p in Process.GetProcesses())
            {
                try
                {
                    if (p.ProcessName.StartsWith("PresentMon", StringComparison.OrdinalIgnoreCase)
                        && p.MainModule.FileName.StartsWith(oldDir.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase))
                    { p.Kill(); p.WaitForExit(3000); }
                }
                catch { }
                finally { p.Dispose(); }
            }

            // 1) scheduled tasks: ชื่อ + path exe ใหม่ trigger เดิม
            try
            {
                foreach (var n in Tasks.ListNames(Fmo.LegacyTaskFolder))
                {
                    string xml = Tasks.GetXml(Fmo.LegacyTaskFolder, n);
                    Tasks.Stop(Fmo.LegacyTaskFolder, n);
                    if (xml != null && n.StartsWith(Fmo.LegacyAppName + " ", StringComparison.Ordinal))
                    {
                        string nn = Fmo.AppName + n.Substring(Fmo.LegacyAppName.Length);
                        Tasks.Register(Fmo.TaskFolder, nn, Swap(xml));
                        Fmo.Log($"ย้าย scheduled task {Fmo.LegacyTaskFolder}{n} -> {Fmo.TaskFolder}{nn}", LogLevel.OK);
                    }
                    Tasks.Delete(Fmo.LegacyTaskFolder, n);
                }
                Tasks.DeleteFolderIfEmpty(Fmo.LegacyTaskFolder);
            }
            catch (Exception e) { Fmo.Log("ย้าย scheduled task ชื่อเดิมไม่ได้: " + e.Message, LogLevel.WARN); }

            // 2) โฟลเดอร์ข้อมูล (ไม่ตาม junction/symlink)
            try
            {
                if (Directory.Exists(oldDir) && (File.GetAttributes(oldDir) & FileAttributes.ReparsePoint) == 0)
                {
                    foreach (var d in Directory.GetDirectories(oldDir))
                    {
                        if ((File.GetAttributes(d) & FileAttributes.ReparsePoint) != 0) continue;
                        string t = Path.Combine(Dir, Path.GetFileName(d));
                        if (!Directory.Exists(t)) Directory.Move(d, t); else MergeMove(d, t);
                    }
                    // exe เดิมเพิ่งถูกปิด — Windows อาจยังล็อกไฟล์อยู่ครู่หนึ่ง ลองซ้ำได้ราว 5 วินาที (ที่เหลือ FrameX ลบให้ตอนเปิดครั้งถัดไป)
                    for (int i = 0; i < 20 && !CleanupLegacyDir(); i++) System.Threading.Thread.Sleep(250);
                    if (Directory.Exists(oldDir)) Fmo.Log("โฟลเดอร์ " + oldDir + " ยังลบไม่ได้ — จะลบให้ตอนเปิด FrameX ครั้งถัดไป", LogLevel.WARN);
                    Fmo.Log($"ย้ายข้อมูลจาก {oldDir} -> {Dir}", LogLevel.OK);
                }
            }
            catch (Exception e) { Fmo.Log("ย้ายโฟลเดอร์ข้อมูลเดิมไม่ได้: " + e.Message, LogLevel.WARN); }

            // 3) registry: กุญแจลายเซ็นก่อน แล้วค่าอื่น ๆ (แหล่งอัปเดต / hash ของเครื่องมือ / driver ที่เคยเห็น) แล้วลบของเดิม
            try
            {
                Integrity.EnsureKey();
                CopyValues(Tools.LegacyAppRegKey, Tools.AppRegKey);
                foreach (var key in new[] { Tools.LegacyAppRegKey, LegacyUninstallKey })
                    try { Reg.Split(key, out var hk, out var sub); using (hk) hk.DeleteSubKeyTree(sub, false); } catch { }
            }
            catch (Exception e) { Fmo.Log("ย้าย registry ชื่อเดิมไม่ได้: " + e.Message, LogLevel.WARN); }
        }

        /// <summary>
        /// ลบโฟลเดอร์ติดตั้งเดิม (5M Optimizer) ถ้าเหลือแค่ exe เดิม / ไฟล์ .new / โฟลเดอร์ว่าง — มีไฟล์อื่นอยู่ (ยังย้ายไม่หมด) = ไม่แตะ
        /// true = ไม่มีโฟลเดอร์เดิมแล้ว · เรียกตอนติดตั้งและตอนเปิดตัวที่ติดตั้ง (exe เดิมอาจยังถูกล็อกตอนติดตั้ง)
        /// </summary>
        public static bool CleanupLegacyDir()
        {
            string oldDir = Fmo.LegacyInstallDir;
            try
            {
                if (!Directory.Exists(oldDir)) return true;
                if ((File.GetAttributes(oldDir) & FileAttributes.ReparsePoint) != 0) return false;
                var leftovers = Directory.GetFiles(oldDir, "*", SearchOption.AllDirectories);
                if (leftovers.Any(f => !string.Equals(f, LegacyExe, StringComparison.OrdinalIgnoreCase) && !string.Equals(f, LegacyExe + ".new", StringComparison.OrdinalIgnoreCase))) return false;
                foreach (var f in leftovers) File.Delete(f);
                Directory.Delete(oldDir, true);   // เหลือแต่โฟลเดอร์ว่าง
                return true;
            }
            catch { return false; }
        }

        /// <summary>ย้ายไฟล์ที่ปลายทางยังไม่มี (ไม่เขียนทับ) แล้วลบโฟลเดอร์ต้นทางถ้าว่าง</summary>
        private static void MergeMove(string s, string t)
        {
            Directory.CreateDirectory(t);
            foreach (var f in Directory.GetFiles(s)) { string tf = Path.Combine(t, Path.GetFileName(f)); if (!File.Exists(tf)) File.Move(f, tf); }
            foreach (var d in Directory.GetDirectories(s))
                if ((File.GetAttributes(d) & FileAttributes.ReparsePoint) == 0) MergeMove(d, Path.Combine(t, Path.GetFileName(d)));
            try { Directory.Delete(s, false); } catch { }
        }

        /// <summary>คัดลอกค่า (ชั้นเดียว) ที่ปลายทางยังไม่มี</summary>
        private static void CopyValues(string from, string to)
        {
            Reg.Split(from, out var hf, out var sf);
            Reg.Split(to, out var ht, out var st);
            using (hf) using (ht)
            using (var src = hf.OpenSubKey(sf))
            {
                if (src == null) return;
                using (var dst = ht.CreateSubKey(st))
                    foreach (var n in src.GetValueNames())
                        if (dst.GetValue(n) == null) dst.SetValue(n, src.GetValue(n, null, RegistryValueOptions.DoNotExpandEnvironmentNames), src.GetValueKind(n));
            }
        }

        private static void CopyDir(string s, string t)
        {
            Directory.CreateDirectory(t);
            foreach (var f in Directory.GetFiles(s)) File.Copy(f, Path.Combine(t, Path.GetFileName(f)), true);
            foreach (var d in Directory.GetDirectories(s))
            {
                if ((new DirectoryInfo(d).Attributes & FileAttributes.ReparsePoint) != 0) continue;
                CopyDir(d, Path.Combine(t, Path.GetFileName(d)));
            }
        }
    }
}
