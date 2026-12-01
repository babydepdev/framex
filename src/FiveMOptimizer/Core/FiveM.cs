using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;

namespace FiveMOptimizer.Core
{
    public sealed class FiveMPaths
    {
        public string Root, App, Data;
        public bool Exists;
        public string[] Settings;   // [0] = CitizenFX\gta5_settings.xml, [1] = GTA V settings.xml
    }

    public static class FiveM
    {
        public static FiveMPaths Paths()
        {
            string root = !string.IsNullOrWhiteSpace(Fmo.FiveMRoot) ? Fmo.FiveMRoot
                : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "FiveM");
            string app = Path.Combine(root, "FiveM.app");
            return new FiveMPaths
            {
                Root = root,
                App = app,
                Data = Path.Combine(app, "data"),
                Exists = Directory.Exists(app),
                Settings = new[]
                {
                    Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "CitizenFX", "gta5_settings.xml"),
                    Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Rockstar Games", "GTA V", "settings.xml")
                }
            };
        }

        /// <summary>FiveM.exe + data\cache\subprocess\FiveM_b&lt;build&gt;_GTAProcess.exe ทุก build ที่มีในเครื่อง</summary>
        public static List<string> Executables(IEnumerable<string> extra = null, bool warn = true)
        {
            var fm = Paths();
            var list = new List<string>();
            string main = Path.Combine(fm.Root, "FiveM.exe");
            if (File.Exists(main)) list.Add(main);
            foreach (var sub in new[] { Path.Combine(fm.Data, "cache", "subprocess"), Path.Combine(fm.App, "cache", "subprocess") })
            {
                if (!Directory.Exists(sub)) continue;
                foreach (var f in Directory.GetFiles(sub, "*.exe"))
                {
                    string n = Path.GetFileName(f);
                    if (n.StartsWith("FiveM_", StringComparison.OrdinalIgnoreCase) && n.EndsWith("GTAProcess.exe", StringComparison.OrdinalIgnoreCase)) list.Add(f);
                }
            }
            if (extra != null) foreach (var p in extra) if (!string.IsNullOrWhiteSpace(p) && File.Exists(p)) list.Add(Path.GetFullPath(p));
            var res = list.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            if (res.Count == 0 && warn) Fmo.Log("  ไม่พบไฟล์ FiveM (.exe) — ติดตั้ง/เปิด FiveM เข้าเซิร์ฟเวอร์ 1 ครั้งก่อน หรือกำหนดโฟลเดอร์ FiveM เอง", LogLevel.WARN);
            return res;
        }

        public static bool Running() => Process.GetProcesses().Any(p => { try { return p.ProcessName.StartsWith("FiveM", StringComparison.OrdinalIgnoreCase); } catch { return false; } });

        /// <summary>process ของตัวเกม (FiveM_bXXXX_GTAProcess)</summary>
        public static List<Process> GameProcesses()
        {
            var l = new List<Process>();
            foreach (var p in Process.GetProcesses())
            {
                string n;
                try { n = p.ProcessName; } catch { p.Dispose(); continue; }
                if (n.StartsWith("FiveM_", StringComparison.OrdinalIgnoreCase) && n.EndsWith("GTAProcess", StringComparison.OrdinalIgnoreCase)) l.Add(p);
                else p.Dispose();
            }
            return l;
        }
    }

    /// <summary>ลบไฟล์อย่างปลอดภัย: ไม่ลบ root ไดรฟ์ / โฟลเดอร์ระบบ / โปรไฟล์ผู้ใช้ และไม่ตาม junction/symlink</summary>
    public static class SafeDelete
    {
        [System.Runtime.InteropServices.DllImport("kernel32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
        private static extern uint GetLongPathName(string shortPath, System.Text.StringBuilder longPath, uint size);

        /// <summary>full path แบบยาว (แปลง 8.3 เช่น ADMINI~1 ให้เป็นชื่อจริง — กันเลี่ยง deny list)</summary>
        private static string Full(string p)
        {
            string f = Path.GetFullPath(p);
            if (f.Contains("~"))
            {
                var sb = new System.Text.StringBuilder(1024);
                uint n = GetLongPathName(f, sb, (uint)sb.Capacity);
                if (n > 0 && n < sb.Capacity) f = sb.ToString();
            }
            return f.TrimEnd('\\', '/');
        }

        public static bool IsSafeToClear(string path)
        {
            string full;
            try { full = Full(path); } catch { return false; }
            if (string.IsNullOrEmpty(full)) return false;
            string root = Path.GetPathRoot(full)?.TrimEnd('\\', '/');
            if (string.IsNullOrEmpty(root) || string.Equals(root, full, StringComparison.OrdinalIgnoreCase)) return false;
            var deny = new[]
            {
                Environment.GetFolderPath(Environment.SpecialFolder.Windows),
                Environment.GetFolderPath(Environment.SpecialFolder.System),
                Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
                Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
                Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
                Environment.GetFolderPath(Environment.SpecialFolder.Desktop),
                Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads"),
                Path.GetDirectoryName(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)),   // C:\Users
            }.Where(x => !string.IsNullOrEmpty(x)).Select(Full);
            if (deny.Contains(full, StringComparer.OrdinalIgnoreCase)) return false;
            // ห้ามลบโฟลเดอร์ที่โปรแกรมนี้ (และ backups) อยู่ข้างใน
            foreach (var mine in new[] { Fmo.Root, Fmo.ExePath == null ? null : Path.GetDirectoryName(Fmo.ExePath) })
            {
                if (mine == null) continue;
                string m = Full(mine) + "\\";
                if (m.StartsWith(full + "\\", StringComparison.OrdinalIgnoreCase)) return false;
            }
            return true;
        }

        private static bool IsReparse(FileSystemInfo i) => (i.Attributes & FileAttributes.ReparsePoint) != 0;

        /// <summary>ขนาดโฟลเดอร์ (MB) โดยไม่ตาม reparse point</summary>
        public static double SizeMB(string path)
        {
            if (!Directory.Exists(path)) return 0;
            double total = 0;
            var stack = new Stack<DirectoryInfo>();
            stack.Push(new DirectoryInfo(path));
            while (stack.Count > 0)
            {
                var d = stack.Pop();
                FileSystemInfo[] items;
                try { items = d.GetFileSystemInfos(); } catch { continue; }
                foreach (var c in items)
                {
                    if (IsReparse(c)) continue;
                    if (c is DirectoryInfo di) stack.Push(di);
                    else if (c is FileInfo fi) total += fi.Length;
                }
            }
            return Math.Round(total / (1024 * 1024), 1);
        }

        /// <summary>ลบเนื้อหาในโฟลเดอร์ (removeFolder = ลบตัวโฟลเดอร์ด้วย) คืนขนาด MB โดยประมาณ</summary>
        public static double ClearFolder(string path, bool removeFolder = false)
        {
            if (!Directory.Exists(path)) return 0;
            if (!IsSafeToClear(path)) { Fmo.Log($"  ไม่ล้าง {path} (เป็น root ไดรฟ์ / โฟลเดอร์ระบบ / มีโปรแกรมนี้อยู่ข้างใน)", LogLevel.WARN); return 0; }
            double mb = SizeMB(path);
            if (Fmo.DryRun) { Fmo.Log($"  [จำลอง] ล้าง {path} (~{mb} MB)", LogLevel.DRY); return mb; }
            var dir = new DirectoryInfo(path);
            if (IsReparse(dir))
            {
                if (!removeFolder) { Fmo.Log($"  {path} เป็น junction/symlink — ไม่ตามเข้าไปลบ (ข้าม)", LogLevel.WARN); return 0; }
                try { Directory.Delete(path, false); } catch { }   // ลบเฉพาะตัว link (non-recursive: ถ้าถูกสลับเป็นโฟลเดอร์มีของจะล้มเอง)
                return 0;
            }
            // ลบผ่าน handle ที่ตรึงโฟลเดอร์ไว้ — กันสลับโฟลเดอร์ย่อยเป็น junction ระหว่างลบ (เช่นใน Windows\Temp ที่ผู้ใช้สร้างโฟลเดอร์ได้)
            try { mb = Math.Round(SafeFs.ClearTree(path, removeFolder) / 1048576.0, 1); }
            catch (Exception e) { Fmo.Log($"  ไม่ล้าง {path}: {e.Message}", LogLevel.WARN); return 0; }
            Fmo.Log($"  ล้าง {path} (~{mb} MB)");
            return mb;
        }
    }
}
