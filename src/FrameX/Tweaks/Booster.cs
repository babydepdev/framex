using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using FrameX.Core;

namespace FrameX.Tweaks
{
    /// <summary>Game Booster: ล้าง standby list, ปิดโปรแกรมเบื้องหลัง, priority/affinity, timer resolution</summary>
    public static class Booster
    {
        // ---------------------------------------------------------------- P/Invoke
        [StructLayout(LayoutKind.Sequential, Pack = 4)]
        private struct TokPriv { public int Count; public long Luid; public int Attr; }

        [DllImport("ntdll.dll")] private static extern uint NtSetSystemInformation(int infoClass, ref int info, int length);
        [DllImport("advapi32.dll", SetLastError = true)] private static extern bool OpenProcessToken(IntPtr h, uint acc, out IntPtr tok);
        [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)] private static extern bool LookupPrivilegeValue(string sys, string name, out long luid);
        [DllImport("advapi32.dll", SetLastError = true)] private static extern bool AdjustTokenPrivileges(IntPtr tok, bool disableAll, ref TokPriv st, int len, IntPtr prev, IntPtr retLen);
        [DllImport("kernel32.dll")] private static extern IntPtr GetCurrentProcess();
        [DllImport("kernel32.dll")] private static extern bool CloseHandle(IntPtr h);
        [DllImport("ntdll.dll")] private static extern int NtSetTimerResolution(uint desired, [MarshalAs(UnmanagedType.U1)] bool set, out uint current);
        [DllImport("ntdll.dll")] private static extern int NtQueryTimerResolution(out uint min, out uint max, out uint current);

        private static void EnablePrivilege(string name)
        {
            if (!OpenProcessToken(GetCurrentProcess(), 0x0028, out IntPtr tok)) return;   // ADJUST_PRIVILEGES | QUERY
            try
            {
                var tp = new TokPriv { Count = 1, Attr = 2 };   // SE_PRIVILEGE_ENABLED
                if (LookupPrivilegeValue(null, name, out tp.Luid)) AdjustTokenPrivileges(tok, false, ref tp, 0, IntPtr.Zero, IntPtr.Zero);
            }
            finally { CloseHandle(tok); }
        }

        /// <summary>SystemMemoryListInformation (80): 2 = empty working sets, 3 = flush modified, 4 = purge standby</summary>
        public static void PurgeMemory(params int[] commands)
        {
            var names = new Dictionary<int, string> { [2] = "Empty working sets", [3] = "Flush modified list", [4] = "Purge standby list", [5] = "Purge low-priority standby" };
            long before = FreeMB();
            foreach (int c in commands)
            {
                if (!names.ContainsKey(c)) continue;
                if (Fmo.DryRun) { Fmo.Log("  [จำลอง] " + names[c], LogLevel.DRY); continue; }
                EnablePrivilege("SeProfileSingleProcessPrivilege");
                EnablePrivilege("SeIncreaseQuotaPrivilege");
                int cmd = c;
                uint st = NtSetSystemInformation(80, ref cmd, 4);
                if (st == 0) Fmo.Log($"  {names[c]} : OK");
                else Fmo.Log($"  {names[c]} : NTSTATUS 0x{st:X8}", LogLevel.WARN);
            }
            if (!Fmo.DryRun) Fmo.Log($"  RAM ว่าง: {before} MB -> {FreeMB()} MB", LogLevel.OK);
        }

        public static long FreeMB()
        {
            try { return Convert.ToInt64(Wmi.First("SELECT FreePhysicalMemory FROM Win32_OperatingSystem")["FreePhysicalMemory"]) / 1024; } catch { return 0; }
        }

        /// <summary>standby / free จาก Win32_PerfFormattedData_PerfOS_Memory</summary>
        public static bool MemoryState(out long standbyMB, out long freeMB)
        {
            standbyMB = freeMB = 0;
            try
            {
                var m = Wmi.First("SELECT StandbyCacheNormalPriorityBytes, StandbyCacheReserveBytes, StandbyCacheCoreBytes, FreeAndZeroPageListBytes FROM Win32_PerfFormattedData_PerfOS_Memory");
                if (m == null) return false;
                double sb = Convert.ToDouble(m["StandbyCacheNormalPriorityBytes"]) + Convert.ToDouble(m["StandbyCacheReserveBytes"]) + Convert.ToDouble(m["StandbyCacheCoreBytes"]);
                standbyMB = (long)(sb / 1048576); freeMB = (long)(Convert.ToDouble(m["FreeAndZeroPageListBytes"]) / 1048576);
                return true;
            }
            catch { return false; }
        }

        // ---------------------------------------------------------------- kill background
        private static readonly string[] Protected = { "csrss", "wininit", "winlogon", "lsass", "services", "smss", "svchost", "explorer", "dwm", "System", "Idle", "Registry", "fontdrvhost", "sihost", "ctfmon", "audiodg", "Discord", "steam", "steamwebhelper", "MsMpEng", "SecurityHealthService", "FrameX", "5M Optimizer" };

        public static void KillBackground(IEnumerable<string> names)
        {
            int n = 0;
            foreach (var raw in names)
            {
                string name = Regex.Replace(raw ?? "", @"\.exe$", "", RegexOptions.IgnoreCase).Trim();
                if (name == "" || Protected.Contains(name, StringComparer.OrdinalIgnoreCase) || name.StartsWith("FiveM", StringComparison.OrdinalIgnoreCase)) { if (name != "") Fmo.Log("  ไม่ปิด " + name + " (ป้องกันไว้)"); continue; }
                foreach (var pr in Process.GetProcessesByName(name))
                {
                    using (pr)
                    {
                        if (pr.SessionId == 0) continue;   // ไม่แตะ process ของ service
                        if (Fmo.DryRun) { Fmo.Log($"  [จำลอง] ปิด {pr.ProcessName} (PID {pr.Id})", LogLevel.DRY); continue; }
                        try { pr.Kill(); n++; Fmo.Log($"  ปิด {pr.ProcessName} (PID {pr.Id})"); }
                        catch (Exception e) { Fmo.Log($"  ปิด {name} ไม่ได้: {e.Message}", LogLevel.WARN); }
                    }
                }
            }
            Fmo.Log($"  ปิดไป {n} process", LogLevel.OK);
        }

        // ---------------------------------------------------------------- affinity / priority
        public static bool IsDualCcdX3D(string cpu) => Regex.IsMatch(cpu ?? "", @"\b(79[05]0X3D|99[05]0X3D)\b", RegexOptions.IgnoreCase);

        [DllImport("kernel32.dll", SetLastError = true)] private static extern bool GetSystemCpuSetInformation(IntPtr info, uint len, out uint returned, IntPtr process, uint flags);

        /// <summary>(logical CPU, EfficiencyClass) ของ group 0 — CPU ทั่วไปได้ class เดียวกันหมด, Intel hybrid: P-core มี class สูงกว่า E-core</summary>
        public static List<(int lp, int cls)> CpuSets()
        {
            var l = new List<(int, int)>();
            try
            {
                GetSystemCpuSetInformation(IntPtr.Zero, 0, out uint need, IntPtr.Zero, 0);
                if (need == 0 || need > 1 << 20) return l;
                IntPtr buf = Marshal.AllocHGlobal((int)need);
                try
                {
                    if (!GetSystemCpuSetInformation(buf, need, out uint got, IntPtr.Zero, 0)) return l;
                    // SYSTEM_CPU_SET_INFORMATION: Size(4) Type(4) | Id(4) Group(2) LogicalProcessorIndex(1) CoreIndex(1) LLC(1) Numa(1) EfficiencyClass(1) ...
                    for (int off = 0; off + 20 <= got;)
                    {
                        int size = Marshal.ReadInt32(buf, off);
                        if (size < 20) break;
                        if (Marshal.ReadInt32(buf, off + 4) == 0 && Marshal.ReadInt16(buf, off + 12) == 0)
                            l.Add((Marshal.ReadByte(buf, off + 14), Marshal.ReadByte(buf, off + 18)));
                        off += size;
                    }
                }
                finally { Marshal.FreeHGlobal(buf); }
            }
            catch { }
            return l;
        }

        /// <summary>mask ของ P-core (class สูงสุด) — null = ไม่ใช่ CPU hybrid</summary>
        internal static long? PCoreMask(IEnumerable<(int lp, int cls)> sets)
        {
            var s = sets.Where(x => x.lp < 64).ToList();
            if (s.Select(x => x.cls).Distinct().Count() < 2) return null;
            int top = s.Max(x => x.cls);
            long m = 0;
            foreach (var x in s.Where(x => x.cls == top)) m |= 1L << x.lp;
            return m == 0 ? (long?)null : m;
        }

        /// <summary>Intel รุ่น 12 ขึ้นไป (P-core + E-core)</summary>
        public static bool IsHybrid() => PCoreMask(CpuSets()) != null;

        /// <summary>'off' | 'auto' | 'pcores' | 'ccd0' | 'ccd1' | 'nosmt' | 0xHEX — mask แบบ int64 (รองรับ 64 CPU)</summary>
        public static long? AffinityMask(string mode)
        {
            int n = Math.Min(64, Environment.ProcessorCount);
            long all = n >= 64 ? -1L : (1L << n) - 1;
            int half = n / 2;
            long ccd0 = (1L << half) - 1;
            mode = (mode ?? "").Trim().ToLowerInvariant();
            switch (mode)
            {
                case "": case "off": return null;
                case "auto":
                    if (IsDualCcdX3D(Fmo.Win.Cpu)) return ccd0;   // V-Cache อยู่ที่ CCD0 = logical ครึ่งแรก
                    // Intel hybrid บน Windows 10: ไม่มี Thread Director -> thread ของเกมอาจไปตกที่ E-core (Windows 11 จัดการเองได้ดีกว่า ไม่แตะ)
                    if (!(Fmo.Win?.IsWin11 ?? true)) { var pm = PCoreMask(CpuSets()); if (pm.HasValue) return pm; }
                    return null;
                case "pcores":
                    {
                        var pm = PCoreMask(CpuSets());
                        if (!pm.HasValue) Fmo.Log("  pcores: CPU นี้ไม่ใช่แบบ P-core + E-core (หรือ Windows ไม่รายงาน) — ข้าม", LogLevel.WARN);
                        return pm;
                    }
                case "ccd0": return ccd0;
                case "ccd1": return all ^ ccd0;
                case "nosmt":
                    {
                        var cpu = Wmi.First("SELECT NumberOfCores, NumberOfLogicalProcessors FROM Win32_Processor");
                        int cores = Convert.ToInt32(cpu?["NumberOfCores"] ?? 0), logical = Convert.ToInt32(cpu?["NumberOfLogicalProcessors"] ?? 0);
                        if (cores == 0 || logical != 2 * cores) { Fmo.Log("  nosmt: CPU นี้ไม่ได้มี 2 thread ทุก core (SMT ปิด หรือ Intel P/E core) — ข้าม", LogLevel.WARN); return null; }
                        long m = 0; for (int i = 0; i < n; i += 2) m |= 1L << i;
                        return m;
                    }
                default:
                    if (Regex.IsMatch(mode, "^0x[0-9a-f]{1,16}$")) { long v = Convert.ToInt64(mode.Substring(2), 16) & all; return v == 0 ? (long?)null : v; }
                    Fmo.Log($"  Affinity '{mode}' ไม่รู้จัก", LogLevel.WARN);
                    return null;
            }
        }

        public static void SetLive(Process p, string priority, string affinity)
        {
            try
            {
                if (!string.IsNullOrEmpty(priority) && !priority.Equals("None", StringComparison.OrdinalIgnoreCase))
                {
                    if (!Enum.TryParse(priority, true, out ProcessPriorityClass pc) || pc == ProcessPriorityClass.RealTime) throw new FmoException("Priority ต้องเป็น High / AboveNormal / Normal / None");
                    if (Fmo.DryRun) Fmo.Log($"  [จำลอง] {p.ProcessName} priority -> {pc}", LogLevel.DRY);
                    else { p.PriorityClass = pc; Fmo.Log($"  {p.ProcessName} (PID {p.Id}) priority -> {pc}"); }
                }
                long? mask = AffinityMask(affinity);
                if (mask.HasValue && mask.Value != 0)
                {
                    if (Fmo.DryRun) Fmo.Log($"  [จำลอง] affinity -> 0x{mask.Value:X}", LogLevel.DRY);
                    else { p.ProcessorAffinity = new IntPtr(mask.Value); Fmo.Log($"  {p.ProcessName} affinity -> 0x{mask.Value:X}"); }
                }
            }
            catch (FmoException) { throw; }
            catch (Exception e) { Fmo.Log("  ตั้งค่า process ไม่ได้: " + e.Message, LogLevel.WARN); }
        }

        // ---------------------------------------------------------------- timer resolution (หน่วย 100ns: 5000 = 0.5 ms)
        public static void SetTimer(double ms, bool release)
        {
            uint units = (uint)Math.Max(5000, Math.Round(ms * 10000));
            NtSetTimerResolution(units, !release, out uint cur);
            Fmo.Log(release ? "  timer resolution: คืนค่าเดิม" : $"  timer resolution: {(cur / 10000.0).ToString("0.000", Fmo.IC)} ms");
        }

        public static double QueryTimerMs()
        {
            NtQueryTimerResolution(out _, out _, out uint cur);
            return cur / 10000.0;
        }
    }
}
