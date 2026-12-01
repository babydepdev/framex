using System;
using System.ComponentModel;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace FiveMOptimizer.Core
{
    /// <summary>
    /// ลบ/ย้ายไฟล์ในโฟลเดอร์ที่ผู้ใช้ธรรมดาเขียนได้ (FiveM, Temp) อย่างปลอดภัยขณะรันเป็น admin
    /// ปัญหา: ถ้าเช็ค path เป็นข้อความแล้วค่อยลบ โปรแกรมอื่นสลับโฟลเดอร์เป็น junction ระหว่างนั้นได้ -> admin ลบ/วางไฟล์ผิดที่
    /// วิธีกัน:
    ///  1) เปิด handle ของโฟลเดอร์แบบไม่ตาม link (OPEN_REPARSE_POINT) และไม่แชร์สิทธิ์ลบ = ห้ามใครเปลี่ยนชื่อ/แทนที่
    ///     (NTFS ไม่ยอมเปลี่ยนชื่อโฟลเดอร์แม่ที่มีของข้างในเปิดค้าง -> ทั้งสายถูกตรึง)
    ///  2) เทียบ path จริงจาก handle (GetFinalPathNameByHandle) ว่าไม่ถูก redirect
    ///  3) ลบผ่าน handle ตัวเดียวกัน (FileDispositionInfo) ไม่ใช้ชื่อซ้ำ
    /// </summary>
    public static class SafeFs
    {
        private const uint DELETE = 0x00010000, SYNCHRONIZE = 0x00100000, FILE_LIST_DIRECTORY = 0x1,
                           FILE_READ_ATTRIBUTES = 0x80, FILE_WRITE_ATTRIBUTES = 0x100;
        private const uint SHARE_READ = 1, SHARE_WRITE = 2, SHARE_DELETE = 4;
        private const uint OPEN_EXISTING = 3, FLAG_BACKUP = 0x02000000, FLAG_OPEN_REPARSE = 0x00200000;
        private const uint ATTR_READONLY = 0x1, ATTR_DIRECTORY = 0x10, ATTR_NORMAL = 0x80, ATTR_REPARSE = 0x400;

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern SafeFileHandle CreateFileW(string name, uint access, uint share, IntPtr sa, uint disp, uint flags, IntPtr tmpl);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern uint GetFinalPathNameByHandleW(SafeFileHandle h, StringBuilder buf, uint len, uint flags);
        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool GetFileInformationByHandle(SafeFileHandle h, out BY_HANDLE_FILE_INFORMATION info);
        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool SetFileInformationByHandle(SafeFileHandle h, int cls, ref FILE_DISPOSITION_INFO info, uint size);
        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool SetFileInformationByHandle(SafeFileHandle h, int cls, ref FILE_BASIC_INFO info, uint size);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
        private static extern uint GetLongPathNameW(string shortPath, StringBuilder longPath, uint size);

        [StructLayout(LayoutKind.Sequential)]
        private struct BY_HANDLE_FILE_INFORMATION
        {
            public uint Attributes; public long Created, Accessed, Written; public uint Volume, SizeHigh, SizeLow, Links, IndexHigh, IndexLow;
        }
        [StructLayout(LayoutKind.Sequential)] private struct FILE_DISPOSITION_INFO { public byte DeleteFile; }
        [StructLayout(LayoutKind.Sequential)] private struct FILE_BASIC_INFO { public long Created, Accessed, Written, Changed; public uint Attributes; public uint Pad; }

        /// <summary>path เต็มแบบชื่อยาว (ADMINI~1 -> Administrator) ไม่มี \ ท้าย</summary>
        public static string Normalize(string p)
        {
            string f = Path.GetFullPath(p);
            if (f.Contains("~"))
            {
                var sb = new StringBuilder(1024);
                uint n = GetLongPathNameW(f, sb, (uint)sb.Capacity);
                if (n > 0 && n < sb.Capacity) f = sb.ToString();
            }
            return f.TrimEnd('\\', '/');
        }

        private static SafeFileHandle Open(string path, uint access, uint share)
        {
            var h = CreateFileW(path, access, share, IntPtr.Zero, OPEN_EXISTING, FLAG_BACKUP | FLAG_OPEN_REPARSE, IntPtr.Zero);
            if (h.IsInvalid) { int e = Marshal.GetLastWin32Error(); h.Dispose(); throw new IOException(new Win32Exception(e).Message + ": " + path, e); }
            return h;
        }

        private static uint Attr(SafeFileHandle h) =>
            GetFileInformationByHandle(h, out var i) ? i.Attributes : throw new Win32Exception(Marshal.GetLastWin32Error());

        public static string FinalPath(SafeFileHandle h)
        {
            var sb = new StringBuilder(1024);
            uint n = GetFinalPathNameByHandleW(h, sb, (uint)sb.Capacity, 0);
            if (n == 0 || n >= sb.Capacity) throw new Win32Exception(Marshal.GetLastWin32Error());
            string s = sb.ToString();
            if (s.StartsWith(@"\\?\UNC\", StringComparison.OrdinalIgnoreCase)) s = @"\\" + s.Substring(8);
            else if (s.StartsWith(@"\\?\")) s = s.Substring(4);
            return s.TrimEnd('\\');
        }

        private static bool Under(string p, string dir) =>
            !string.IsNullOrEmpty(dir) && (p.Equals(dir, StringComparison.OrdinalIgnoreCase) || p.StartsWith(dir + "\\", StringComparison.OrdinalIgnoreCase));

        /// <summary>path จริงตรงกับที่ตั้งใจ หรือ (กรณีผู้ใช้ย้าย FiveM ไปไดรฟ์อื่นด้วย junction เอง) ชี้ไปในโปรไฟล์ของผู้ใช้เอง</summary>
        private static void CheckFinal(SafeFileHandle h, string nominal)
        {
            string real = FinalPath(h);
            if (real.Equals(nominal, StringComparison.OrdinalIgnoreCase)) return;
            string profile = "";
            try { profile = Normalize(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)); } catch { }
            if (Under(nominal, profile) && Under(real, profile) && !real.Equals(profile, StringComparison.OrdinalIgnoreCase)) return;
            throw new IOException($"'{nominal}' ถูก redirect (junction/symlink) ไปที่ '{real}' — ไม่ทำต่อเพื่อความปลอดภัย");
        }

        /// <summary>ตรึงโฟลเดอร์ (และโฟลเดอร์แม่ทั้งสาย) ไว้จน Dispose — ต้องเป็นโฟลเดอร์จริง ไม่ใช่ link และไม่ถูก redirect</summary>
        public static SafeFileHandle Pin(string dir)
        {
            string nominal = Normalize(dir);
            // ต้องขอ FILE_LIST_DIRECTORY ด้วย: handle ที่ขอแค่ attribute ไม่ถูกนับใน share-mode -> คนอื่นยังเปลี่ยนชื่อได้
            var h = Open(nominal, FILE_LIST_DIRECTORY | FILE_READ_ATTRIBUTES | SYNCHRONIZE, SHARE_READ | SHARE_WRITE);
            try
            {
                uint a = Attr(h);
                if ((a & ATTR_REPARSE) != 0) throw new IOException($"'{nominal}' เป็น junction/symlink — ไม่ทำต่อเพื่อความปลอดภัย");
                if ((a & ATTR_DIRECTORY) == 0) throw new IOException($"'{nominal}' ไม่ใช่โฟลเดอร์");
                CheckFinal(h, nominal);
                return h;
            }
            catch { h.Dispose(); throw; }
        }

        private static bool DeleteHandle(SafeFileHandle h, uint attrs)
        {
            var d = new FILE_DISPOSITION_INFO { DeleteFile = 1 };
            if (SetFileInformationByHandle(h, 4, ref d, 1)) return true;
            if ((attrs & ATTR_READONLY) == 0) return false;
            // read-only: เอา attribute ออกผ่าน handle เดิมแล้วลองใหม่
            var b = new FILE_BASIC_INFO { Attributes = (attrs & ~ATTR_READONLY) == 0 ? ATTR_NORMAL : attrs & ~ATTR_READONLY };
            return SetFileInformationByHandle(h, 0, ref b, (uint)Marshal.SizeOf(typeof(FILE_BASIC_INFO))) && SetFileInformationByHandle(h, 4, ref d, 1);
        }

        /// <summary>ลบไฟล์/โฟลเดอร์ย่อยที่อยู่ในโฟลเดอร์แม่ที่ตรึงไว้แล้ว (link = ลบเฉพาะตัว link) คืนจำนวน byte ที่ลบได้</summary>
        private static long DeleteChild(string path)
        {
            using (var h = Open(path, DELETE | FILE_READ_ATTRIBUTES | FILE_WRITE_ATTRIBUTES | FILE_LIST_DIRECTORY | SYNCHRONIZE, SHARE_READ | SHARE_WRITE))
            {
                GetFileInformationByHandle(h, out var info);
                uint a = info.Attributes;
                long bytes = 0;
                if ((a & ATTR_DIRECTORY) != 0 && (a & ATTR_REPARSE) == 0)
                {
                    // ถือ handle ของโฟลเดอร์นี้ไว้ (ห้ามแชร์ลบ) ระหว่างไล่ลบข้างใน -> ไม่มีใครสลับมันเป็น junction ได้
                    string[] kids;
                    try { kids = Directory.GetFileSystemEntries(path); } catch { kids = new string[0]; }
                    foreach (var k in kids) { try { bytes += DeleteChild(k); } catch { } }
                }
                else if ((a & ATTR_REPARSE) == 0) bytes = ((long)info.SizeHigh << 32) | info.SizeLow;
                return DeleteHandle(h, a) ? bytes : 0;
            }
        }

        /// <summary>ล้างของในโฟลเดอร์ (removeRoot = ลบตัวโฟลเดอร์ด้วย) โดยไม่ตาม link ใด ๆ</summary>
        public static long ClearTree(string dir, bool removeRoot)
        {
            string nominal = Normalize(dir);
            using (var pin = Pin(nominal))
            {
                long bytes = 0;
                string[] kids;
                try { kids = Directory.GetFileSystemEntries(nominal); } catch { kids = new string[0]; }
                foreach (var k in kids) { try { bytes += DeleteChild(k); } catch { } }
                if (!removeRoot) return bytes;
                pin.Dispose();   // ปล่อยตัวตรึงก่อน แล้วลบตัวโฟลเดอร์ผ่าน handle ใหม่ (ตรวจซ้ำว่ายังเป็นโฟลเดอร์จริง)
                string parent = Path.GetDirectoryName(nominal);
                using (parent != null ? Pin(parent) : null)
                using (var h = Open(nominal, DELETE | FILE_READ_ATTRIBUTES | SYNCHRONIZE, SHARE_READ | SHARE_WRITE))
                {
                    uint a = Attr(h);
                    if ((a & ATTR_DIRECTORY) != 0) DeleteHandle(h, a);
                }
                return bytes;
            }
        }

        /// <summary>ลบไฟล์เดียวในโฟลเดอร์ที่กำหนด (ตรึงโฟลเดอร์ก่อน, ไม่ลบถ้าเป็น link/โฟลเดอร์)</summary>
        public static bool DeleteFileIn(string dir, string fileName, Func<string, bool> stillOk = null)
        {
            if (fileName.IndexOfAny(new[] { '\\', '/', ':' }) >= 0 || fileName == "." || fileName == "..") return false;
            string d = Normalize(dir);
            using (Pin(d))
            {
                string full = Path.Combine(d, fileName);
                if (stillOk != null && !stillOk(full)) return false;
                using (var h = Open(full, DELETE | FILE_READ_ATTRIBUTES | FILE_WRITE_ATTRIBUTES | SYNCHRONIZE, SHARE_READ | SHARE_WRITE))
                {
                    uint a = Attr(h);
                    if ((a & (ATTR_DIRECTORY | ATTR_REPARSE)) != 0) return false;
                    return DeleteHandle(h, a);
                }
            }
        }

        /// <summary>เป็นไฟล์จริง (ไม่ใช่ link) ในโฟลเดอร์จริงที่ไม่ถูก redirect — ใช้ก่อนอ่าน/เขียนไฟล์ config ของ FiveM ด้วยสิทธิ์ admin</summary>
        public static void RequireRealFile(string file)
        {
            string f = Normalize(file);
            string dir = Path.GetDirectoryName(f);
            if (dir != null && Directory.Exists(dir)) using (Pin(dir)) { }
            if (!File.Exists(f)) return;
            using (var h = Open(f, FILE_READ_ATTRIBUTES | SYNCHRONIZE, SHARE_READ | SHARE_WRITE | SHARE_DELETE))
            {
                if ((Attr(h) & ATTR_REPARSE) != 0) throw new IOException($"'{f}' เป็น symlink — ไม่แตะเพื่อความปลอดภัย");
                CheckFinal(h, f);
            }
        }

        /// <summary>path นี้หรือโฟลเดอร์แม่ (ที่มีอยู่จริง) เป็น reparse point ไหม</summary>
        public static bool AnyReparse(string path, string stopAt = null)
        {
            string p = Normalize(path), stop = stopAt == null ? null : Normalize(stopAt);
            while (!string.IsNullOrEmpty(p))
            {
                try { if (File.Exists(p) || Directory.Exists(p)) if ((File.GetAttributes(p) & FileAttributes.ReparsePoint) != 0) return true; } catch { return true; }
                if (stop != null && p.Equals(stop, StringComparison.OrdinalIgnoreCase)) break;
                string up = Path.GetDirectoryName(p);
                if (up == null || up == p) break;
                p = up.TrimEnd('\\');
            }
            return false;
        }
    }
}
