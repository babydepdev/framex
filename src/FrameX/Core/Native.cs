using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;

namespace FrameX.Core
{
    public sealed class RunResult
    {
        public int ExitCode;
        public string Output = "";
        public bool Ok => ExitCode == 0;
    }

    /// <summary>เรียกโปรแกรม native (powercfg / bcdedit / sc / ipconfig ...) แบบไม่ผ่าน shell</summary>
    public static class Native
    {
        public static string Sys32(string exe) => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), exe);

        private static string Quote(string a)
        {
            if (a.Length > 0 && a.IndexOfAny(new[] { ' ', '\t', '"' }) < 0) return a;
            var sb = new StringBuilder("\"");
            int bs = 0;
            foreach (char c in a)
            {
                if (c == '\\') { bs++; continue; }
                if (c == '"') { sb.Append('\\', bs * 2 + 1); bs = 0; sb.Append('"'); continue; }
                sb.Append('\\', bs); bs = 0; sb.Append(c);
            }
            sb.Append('\\', bs * 2).Append('"');
            return sb.ToString();
        }

        public static string JoinArgs(params string[] args) => string.Join(" ", args.Select(Quote));

        /// <summary>รันจริงเสมอ (ใช้สำหรับคำสั่งอ่านค่า)</summary>
        public static RunResult Exec(string exe, params string[] args) => ExecRaw(exe, JoinArgs(args));

        public static RunResult ExecRaw(string exe, string argLine, int timeoutMs = 120000)
        {
            var psi = new ProcessStartInfo(exe.Contains("\\") ? exe : Sys32(exe), argLine)
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardOutputEncoding = OemEncoding(),
                StandardErrorEncoding = OemEncoding()
            };
            using (var p = new Process { StartInfo = psi })
            {
                var sb = new StringBuilder();
                p.OutputDataReceived += (s, e) => { if (e.Data != null) lock (sb) sb.AppendLine(e.Data); };
                p.ErrorDataReceived += (s, e) => { if (e.Data != null) lock (sb) sb.AppendLine(e.Data); };
                p.Start();
                p.BeginOutputReadLine(); p.BeginErrorReadLine();
                if (!p.WaitForExit(timeoutMs)) { try { p.Kill(); } catch { } return new RunResult { ExitCode = -1, Output = "timeout" }; }
                p.WaitForExit();
                return new RunResult { ExitCode = p.ExitCode, Output = sb.ToString() };
            }
        }

        /// <summary>คำสั่งที่แก้ระบบ — เคารพ DryRun, exit code ≠ 0 = throw (ทำให้ tweak เป็น Failed)</summary>
        public static RunResult Do(string exe, params string[] args) => Do(false, exe, args);

        public static RunResult Do(bool quiet, string exe, params string[] args)
        {
            string cmd = Path.GetFileName(exe) + " " + JoinArgs(args);
            if (Fmo.DryRun) { Fmo.Log("  [จำลอง] " + cmd, LogLevel.DRY); return new RunResult(); }
            var r = Exec(exe, args);
            if (!r.Ok) throw new FmoException($"'{cmd}' ล้มเหลว (exit {r.ExitCode}) {r.Output.Trim()}");
            if (!quiet) Fmo.Log("  " + cmd);
            return r;
        }

        /// <summary>เหมือน Do แต่ exit ≠ 0 แค่เตือน</summary>
        public static RunResult Try(string exe, params string[] args)
        {
            string cmd = Path.GetFileName(exe) + " " + JoinArgs(args);
            if (Fmo.DryRun) { Fmo.Log("  [จำลอง] " + cmd, LogLevel.DRY); return new RunResult(); }
            var r = Exec(exe, args);
            if (!r.Ok) Fmo.Log($"  '{cmd}' exit={r.ExitCode} {r.Output.Trim()}", LogLevel.WARN);
            return r;
        }

        public static Encoding OemEncoding()
        {
            try { return Encoding.GetEncoding((int)GetOEMCP()); } catch { return Encoding.Default; }
        }

        [DllImport("kernel32.dll")] private static extern uint GetOEMCP();

        /// <summary>
        /// ลบเครื่องหมาย "ดาวน์โหลดจากอินเทอร์เน็ต" (stream Zone.Identifier) ออกจากไฟล์
        /// ไม่งั้น Windows ถามยืนยัน "Open File - Security Warning" ทุกครั้งที่เปิด ก่อนถึงหน้าต่าง UAC
        /// คืน true ถ้าไม่มีเครื่องหมายเหลือ
        /// </summary>
        public static bool RemoveZoneIdentifier(string file)
        {
            // .NET Framework ไม่รับ ':' ใน path -> เรียก DeleteFileW ตรง
            if (DeleteFileW(file + ":Zone.Identifier")) return true;
            int err = Marshal.GetLastWin32Error();
            return err == 2 /*ERROR_FILE_NOT_FOUND*/ || err == 3 /*ERROR_PATH_NOT_FOUND*/;
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] private static extern bool DeleteFileW(string path);
    }
}
