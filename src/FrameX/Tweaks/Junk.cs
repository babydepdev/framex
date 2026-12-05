using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.ServiceProcess;
using FrameX.Core;

namespace FrameX.Tweaks
{
    /// <summary>
    /// เคลียร์ขยะ: สแกนขนาดก่อน ให้ผู้ใช้เลือก แล้วลบผ่าน SafeFs (ไม่ตาม junction/symlink, ข้ามไฟล์ที่ถูกใช้อยู่)
    /// ลบถาวร — แต่ทุกหมวดเป็นไฟล์ชั่วคราว/cache ที่ Windows หรือโปรแกรมสร้างใหม่เองได้
    /// </summary>
    public static class Junk
    {
        public sealed class Category
        {
            public string Id, Name, Desc, Group;
            public bool Default;          // ติ๊กไว้ให้ตั้งแต่แรก (ปลอดภัย ไม่กระทบอะไร)
            public bool GameClosed;       // ต้องปิด FiveM ก่อน
            public string Warn;           // ข้อควรรู้ (เช่น ต้องล็อกอินเว็บใหม่)
            internal Func<long> Size;     // byte
            internal Func<long> Clean;    // คืน byte ที่ลบได้
            public long Bytes = -1;       // ผลสแกน
        }

        private static string Env(Environment.SpecialFolder f) { try { return Environment.GetFolderPath(f); } catch { return ""; } }
        private static string Local => Env(Environment.SpecialFolder.LocalApplicationData);
        private static string Roam => Env(Environment.SpecialFolder.ApplicationData);
        private static string Win => Env(Environment.SpecialFolder.Windows);
        private static string ProgData => Env(Environment.SpecialFolder.CommonApplicationData);

        // ---------------------------------------------------------------- ตัวช่วย: ขนาด / ลบ แบบไม่ตาม link
        private static long DirBytes(string path, int olderThanDays = 0, string pattern = null)
        {
            if (string.IsNullOrEmpty(path) || !Directory.Exists(path)) return 0;
            DateTime cut = DateTime.Now.AddDays(-olderThanDays);
            long total = 0;
            var stack = new Stack<DirectoryInfo>(); stack.Push(new DirectoryInfo(path));
            while (stack.Count > 0)
            {
                var d = stack.Pop();
                FileSystemInfo[] items;
                try { items = d.GetFileSystemInfos(); } catch { continue; }
                foreach (var it in items)
                {
                    if ((it.Attributes & FileAttributes.ReparsePoint) != 0) continue;
                    if (it is DirectoryInfo di) { if (pattern == null) stack.Push(di); continue; }
                    var fi = (FileInfo)it;
                    if (pattern != null && !Startup.Like(fi.Name, pattern)) continue;
                    if (olderThanDays > 0 && fi.LastWriteTime > cut) continue;
                    total += fi.Length;
                }
            }
            return total;
        }

        /// <summary>ล้างทั้งโฟลเดอร์ (เก็บตัวโฟลเดอร์ไว้)</summary>
        private static long ClearDir(string path)
        {
            if (string.IsNullOrEmpty(path) || !Directory.Exists(path)) return 0;
            if (!SafeDelete.IsSafeToClear(path)) { Fmo.Log("  ไม่ล้าง (โฟลเดอร์สำคัญ): " + path, LogLevel.WARN); return 0; }
            try { return SafeFs.ClearTree(path, false); }
            catch (Exception e) { Fmo.Log("  ข้าม " + FiveMInsight.Redact(path, int.MaxValue) + ": " + e.Message, LogLevel.WARN); return 0; }
        }

        /// <summary>ลบเฉพาะไฟล์ชั้นบนสุดที่ตรง pattern / เก่ากว่า N วัน</summary>
        private static long DeleteFiles(string dir, string pattern, int olderThanDays)
        {
            if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) return 0;
            DateTime cut = DateTime.Now.AddDays(-olderThanDays);
            long total = 0;
            FileInfo[] files;
            try { files = new DirectoryInfo(dir).GetFiles(); } catch { return 0; }
            foreach (var f in files)
            {
                if ((f.Attributes & FileAttributes.ReparsePoint) != 0) continue;
                if (pattern != null && !Startup.Like(f.Name, pattern)) continue;
                if (olderThanDays > 0 && f.LastWriteTime > cut) continue;
                long len = f.Length;
                try { if (SafeFs.DeleteFileIn(dir, f.Name)) total += len; } catch { }
            }
            return total;
        }

        private static void StopService(string name)
        {
            try
            {
                using (var sc = new ServiceController(name))
                    if (sc.Status == ServiceControllerStatus.Running && sc.CanStop) { sc.Stop(); sc.WaitForStatus(ServiceControllerStatus.Stopped, TimeSpan.FromSeconds(20)); }
            }
            catch { }
        }

        // ---------------------------------------------------------------- ถังขยะ
        // โปรแกรมรันแบบ 64-bit (Prefer32Bit=false) -> alignment ปกติ (cbSize = 24)
        [StructLayout(LayoutKind.Sequential)] private struct SHQUERYRBINFO { public int cbSize; public long i64Size; public long i64NumItems; }
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)] private static extern int SHQueryRecycleBin(string root, ref SHQUERYRBINFO info);
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)] private static extern int SHEmptyRecycleBin(IntPtr hwnd, string root, uint flags);

        private static long RecycleBytes()
        {
            var q = new SHQUERYRBINFO { cbSize = Marshal.SizeOf(typeof(SHQUERYRBINFO)) };
            return SHQueryRecycleBin(null, ref q) == 0 ? q.i64Size : 0;
        }

        // ---------------------------------------------------------------- browser cache (เฉพาะ cache ไม่แตะ cookie/รหัสผ่าน/ประวัติ)
        private static IEnumerable<string> ChromiumCaches(string userData)
        {
            if (!Directory.Exists(userData)) yield break;
            IEnumerable<string> profiles;
            try { profiles = Directory.GetDirectories(userData).Where(d => { string n = Path.GetFileName(d); return n == "Default" || n.StartsWith("Profile ", StringComparison.Ordinal); }).ToList(); }
            catch { yield break; }
            foreach (var p in profiles)
                foreach (var c in new[] { "Cache", "Code Cache", "GPUCache", "Service Worker\\CacheStorage" })
                    yield return Path.Combine(p, c);
        }

        private static List<string> BrowserCacheDirs() =>
            ChromiumCaches(Path.Combine(Local, "Google", "Chrome", "User Data"))
                .Concat(ChromiumCaches(Path.Combine(Local, "Microsoft", "Edge", "User Data")))
                .Concat(ChromiumCaches(Path.Combine(Local, "BraveSoftware", "Brave-Browser", "User Data")))
                .ToList();

        private static List<string> DiscordCacheDirs()
        {
            var l = new List<string>();
            foreach (var app in new[] { "discord", "discordptb", "discordcanary" })
                foreach (var c in new[] { "Cache", "Code Cache", "GPUCache" }) l.Add(Path.Combine(Roam, app, c));
            return l;
        }

        // ---------------------------------------------------------------- หมวดทั้งหมด
        public static List<Category> Categories()
        {
            var fm = FiveM.Paths();
            string fmLogs = Path.Combine(fm.App, "logs"), fmCrash = Path.Combine(fm.App, "crashes");
            var list = new List<Category>
            {
                new Category
                {
                    Id = "temp", Group = "Windows", Default = true, Name = "ไฟล์ชั่วคราว (Temp)",
                    Desc = "%TEMP% และ Windows\\Temp — ไฟล์ที่โปรแกรมกำลังใช้จะถูกข้ามเอง",
                    Size = () => DirBytes(Path.GetTempPath()) + DirBytes(Path.Combine(Win, "Temp")),
                    Clean = () => ClearDir(Path.GetTempPath()) + ClearDir(Path.Combine(Win, "Temp"))
                },
                new Category
                {
                    Id = "shader", Group = "Windows", Default = false, Name = "Shader cache (DirectX / NVIDIA / AMD)",
                    Desc = "ใช้หลังอัปเดต driver หรือเกมกระตุกผิดปกติ — ครั้งแรกหลังล้างเกมจะกระตุกช่วงสั้น ๆ ระหว่างสร้าง shader ใหม่",
                    Size = () => ShaderDirs().Sum(d => DirBytes(d)),
                    Clean = () => ShaderDirs().Sum(d => ClearDir(d))
                },
                new Category
                {
                    Id = "wu", Group = "Windows", Default = true, Name = "ไฟล์ดาวน์โหลดของ Windows Update",
                    Desc = "อัปเดตที่ติดตั้งไปแล้ว (SoftwareDistribution\\Download) — Windows โหลดใหม่เองถ้ายังต้องใช้",
                    Size = () => DirBytes(Path.Combine(Win, "SoftwareDistribution", "Download")),
                    Clean = () => { StopService("wuauserv"); StopService("BITS"); return ClearDir(Path.Combine(Win, "SoftwareDistribution", "Download")); }
                },
                new Category
                {
                    Id = "do", Group = "Windows", Default = true, Name = "Delivery Optimization cache",
                    Desc = "ไฟล์อัปเดตที่ Windows เก็บไว้แชร์ให้เครื่องอื่น",
                    Size = () => DirBytes(DoCache),
                    Clean = () => { StopService("DoSvc"); return ClearDir(DoCache); }
                },
                new Category
                {
                    Id = "wer", Group = "Windows", Default = true, Name = "รายงาน error / crash dump ของ Windows",
                    Desc = "Windows Error Reporting, Minidump, MEMORY.DMP, CrashDumps ของโปรแกรม (ถ้ายังไม่ได้ส่งให้ใครวิเคราะห์)",
                    Size = () => WerDirs().Sum(d => DirBytes(d)) + FileLen(Path.Combine(Win, "MEMORY.DMP")),
                    Clean = () => WerDirs().Sum(d => ClearDir(d)) + DeleteFiles(Win, "MEMORY.DMP", 0)
                },
                new Category
                {
                    Id = "recycle", Group = "Windows", Default = false, Name = "ถังขยะ (Recycle Bin)",
                    Desc = "ลบไฟล์ในถังขยะทุกไดรฟ์ถาวร", Warn = "กู้คืนไม่ได้อีก — ตรวจถังขยะก่อนว่าไม่มีไฟล์ที่ต้องการ",
                    Size = RecycleBytes,
                    Clean = () => { long b = RecycleBytes(); return SHEmptyRecycleBin(IntPtr.Zero, null, 0x1 | 0x2 | 0x4) == 0 ? b : 0; }
                },

                // ---- FiveM
                new Category
                {
                    Id = "fivemcache", Group = "FiveM", Default = true, GameClosed = true, Name = "Cache ของ FiveM (คงไฟล์เกมไว้)",
                    Desc = "data\\cache / server-cache — ช่วยแก้ texture หาย/โหลดช้า เข้าเซิร์ฟเวอร์ครั้งถัดไปจะโหลดนานขึ้นเล็กน้อย",
                    Size = () => new[] { "server-cache", "server-cache-priv" }.Sum(f => DirBytes(Path.Combine(fm.Data, f))) + FiveMCacheBytes(fm),
                    Clean = () =>
                    {
                        long before = new[] { "server-cache", "server-cache-priv" }.Sum(f => DirBytes(Path.Combine(fm.Data, f))) + FiveMCacheBytes(fm);
                        Engine.RunSingle("fivem.cache", new JObj { ["IncludeLogs"] = false, ["IncludeCrashes"] = false }, false);
                        long after = new[] { "server-cache", "server-cache-priv" }.Sum(f => DirBytes(Path.Combine(fm.Data, f))) + FiveMCacheBytes(fm);
                        return Math.Max(0, before - after);
                    }
                },
                new Category
                {
                    Id = "fivemlogs", Group = "FiveM", Default = true, GameClosed = true, Name = "log และ crash dump เก่าของ FiveM (เกิน 14 วัน)",
                    Desc = "เก็บของ 14 วันล่าสุดไว้ (ใช้วิเคราะห์เซิร์ฟเวอร์/crash ในโปรแกรมนี้)",
                    Size = () => DirBytes(fmLogs, 14) + DirBytes(fmCrash, 14),
                    Clean = () => DeleteFiles(fmLogs, "*.log", 14) + DeleteFiles(fmCrash, null, 14)
                },
                new Category
                {
                    Id = "builds", Group = "FiveM", Default = true, GameClosed = false, Name = "ไฟล์เกมของ build เก่า (game-storage)",
                    Desc = "ไฟล์ของ GTA build ที่ไม่ได้ใช้แล้ว (ตัดสินจากการใช้งานจริงที่ Auto mode บันทึก) — ไฟล์ที่ใช้อยู่ไม่ถูกลบ",
                    Size = () => { try { return FiveMInsight.StaleStorage().remove.Sum(x => x.Bytes); } catch { return 0; } },
                    Clean = () => { var (rm, _) = FiveMInsight.StaleStorage(); return rm.Count == 0 ? 0 : (long)(FiveMInsight.CleanStorage(rm, false) * 1048576); }
                },
                new Category
                {
                    Id = "nui", Group = "FiveM", Default = false, GameClosed = true, Name = "NUI storage ของเซิร์ฟเวอร์ที่ไม่ได้เข้าเกิน 30 วัน",
                    Desc = "ข้อมูลที่ UI ของเซิร์ฟเวอร์เก็บไว้ (ตำแหน่ง HUD/ค่าโทรศัพท์) — กลับไปเล่นเซิร์ฟเวอร์นั้นค่าพวกนี้จะเริ่มใหม่",
                    Size = () => { try { return (long)(FiveMInsight.NuiContexts().Where(x => (DateTime.Now - x.LastUsed).TotalDays > 30).Sum(x => x.MB) * 1048576); } catch { return 0; } },
                    Clean = () => (long)(FiveMInsight.CleanNui(30, false) * 1048576)
                },

                // ---- โปรแกรมอื่น
                new Category
                {
                    Id = "discord", Group = "โปรแกรมอื่น", Default = false, Name = "Cache ของ Discord",
                    Desc = "รูป/วิดีโอที่เคยโหลด — ปิด Discord ก่อนจะลบได้มากที่สุด", Warn = null,
                    Size = () => DiscordCacheDirs().Sum(d => DirBytes(d)),
                    Clean = () => DiscordCacheDirs().Sum(d => ClearDir(d))
                },
                new Category
                {
                    Id = "browser", Group = "โปรแกรมอื่น", Default = false, Name = "Cache ของเบราว์เซอร์ (Chrome / Edge / Brave)",
                    Desc = "เฉพาะ cache — ไม่แตะรหัสผ่าน คุกกี้ ประวัติ หรือบุ๊กมาร์ก · ปิดเบราว์เซอร์ก่อนจะลบได้มากที่สุด",
                    Warn = "เว็บที่เคยเปิดจะโหลดช้าลงครั้งแรก",
                    Size = () => BrowserCacheDirs().Sum(d => DirBytes(d)),
                    Clean = () => BrowserCacheDirs().Sum(d => ClearDir(d))
                },
                new Category
                {
                    Id = "self", Group = "โปรแกรมอื่น", Default = true, Name = "ไฟล์เก่าของ FrameX",
                    Desc = "log เกิน 30 วัน, ไฟล์ CSV วัด FPS เกิน 30 วัน (เก็บผลสรุปไว้), ไฟล์อัปเดตที่ติดตั้งแล้ว",
                    Size = () => DirBytes(Path.Combine(Fmo.Root, "logs"), 30) + DirBytes(Tools.BenchDir, 30, "*.csv") + DirBytes(Path.Combine(Fmo.Root, "updates")),
                    Clean = () => DeleteFiles(Path.Combine(Fmo.Root, "logs"), "*.log", 30) + DeleteFiles(Path.Combine(Fmo.Root, "logs"), "*.txt", 30)
                                  + DeleteFiles(Tools.BenchDir, "*.csv", 30) + DeleteFiles(Path.Combine(Fmo.Root, "updates"), "*", 0)
                },
            };
            return list;
        }

        private static string DoCache => Path.Combine(Win, "ServiceProfiles", "NetworkService", "AppData", "Local", "Microsoft", "Windows", "DeliveryOptimization", "Cache");

        private static long FileLen(string f) { try { var fi = new FileInfo(f); return fi.Exists && (fi.Attributes & FileAttributes.ReparsePoint) == 0 ? fi.Length : 0; } catch { return 0; } }

        private static List<string> ShaderDirs()
        {
            var l = new[] { "D3DSCache", "NVIDIA\\DXCache", "NVIDIA\\GLCache", "AMD\\DxCache", "AMD\\DxcCache", "AMD\\VkCache" }.Select(s => Path.Combine(Local, s)).ToList();
            l.Add(Path.Combine(ProgData, "NVIDIA Corporation", "NV_Cache"));
            return l;
        }

        private static List<string> WerDirs() => new List<string>
        {
            Path.Combine(ProgData, "Microsoft", "Windows", "WER", "ReportArchive"),
            Path.Combine(ProgData, "Microsoft", "Windows", "WER", "ReportQueue"),
            Path.Combine(Local, "Microsoft", "Windows", "WER", "ReportArchive"),
            Path.Combine(Local, "Microsoft", "Windows", "WER", "ReportQueue"),
            Path.Combine(Win, "Minidump"),
            Path.Combine(Local, "CrashDumps"),
        };

        private static long FiveMCacheBytes(FiveMPaths fm)
        {
            string c = Path.Combine(fm.Data, "cache");
            if (!Directory.Exists(c)) return 0;
            long t = 0;
            try
            {
                foreach (var it in new DirectoryInfo(c).GetFileSystemInfos())
                {
                    if (it.Name.Equals("subprocess", StringComparison.OrdinalIgnoreCase) || it.Name.Equals("game-storage", StringComparison.OrdinalIgnoreCase)) continue;
                    if ((it.Attributes & FileAttributes.ReparsePoint) != 0) continue;
                    t += it is DirectoryInfo ? DirBytes(it.FullName) : ((FileInfo)it).Length;
                }
            }
            catch { }
            return t;
        }

        // ---------------------------------------------------------------- สแกน / ล้าง
        public static void Scan(List<Category> cats, Action<Category> done = null)
        {
            foreach (var c in cats)
            {
                try { c.Bytes = c.Size(); } catch { c.Bytes = 0; }
                done?.Invoke(c);
            }
        }

        public static string Human(long b) => b < 0 ? "…" : b >= 1L << 30 ? $"{b / 1073741824.0:0.0} GB" : b >= 1L << 20 ? $"{b / 1048576.0:0} MB" : b > 0 ? $"{Math.Max(1, b / 1024)} KB" : "0";

        /// <summary>ล้างหมวดที่เลือก คืน byte รวมที่ลบได้</summary>
        public static long Clean(IEnumerable<Category> cats, Action<Category, long> done = null)
        {
            bool running = FiveM.Running();
            long total = 0;
            Fmo.Log("===== ล้างขยะ =====", LogLevel.HEAD);
            foreach (var c in cats)
            {
                if (c.GameClosed && running) { Fmo.Log($"  ข้าม {c.Name}: ปิด FiveM ก่อน", LogLevel.WARN); done?.Invoke(c, 0); continue; }
                long got = 0;
                try { got = c.Clean(); }
                catch (Exception e) { Fmo.Log($"  {c.Name}: {Engine.Unwrap(e).Message}", LogLevel.WARN); }
                total += got;
                Fmo.Log($"  {c.Name}: ลบ {Human(got)}", got > 0 ? LogLevel.OK : LogLevel.INFO);
                done?.Invoke(c, got);
            }
            Fmo.Log($"ล้างขยะเสร็จ — ได้พื้นที่คืน {Human(total)}", LogLevel.OK);
            return total;
        }
    }
}
