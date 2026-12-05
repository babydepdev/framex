using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using FrameX.Core;

namespace FrameX.Tweaks
{
    /// <summary>ค่าที่อ่านได้ 1 ครั้ง (-1 = อ่านไม่ได้)</summary>
    public sealed class MonSample
    {
        public DateTime Time = DateTime.Now;
        public double GpuUtil = -1, GameGpuUtil = -1, CpuUtil = -1, CpuPerf = -1, DpcPct = -1, IntPct = -1;
        public double VramGameMB = -1, VramUsedMB = -1, VramTotalMB = -1;
        public double GpuTempC = -1, GpuClockMHz = -1, GpuPowerW = -1, GpuPowerLimitW = -1, ZoneTempC = -1;
        public double GpuHotspotC = -1, GpuMemTempC = -1, GpuFanPct = -1;   // AMD (ADL)
        public double RamAvailMB = -1, RamTotalMB = -1, CommitPct = -1;      // RAM ของเครื่อง (ไม่ใช่ VRAM)
        public Dictionary<int, double> GpuByPid;                             // % GPU (3D) ราย process
        public long ThrottleMask = -1;   // NVIDIA clocks_event_reasons
        public bool GameRunning;
        // NUI = process ChromeBrowser ของ FiveM (HUD / โทรศัพท์ / inventory ของเซิร์ฟเวอร์) — % ของ CPU ทั้งเครื่อง
        public double GameCpu = -1, NuiCpu = -1, NuiGpu = -1, NuiRamMB = -1; public int NuiCount;
        /// <summary>โปรแกรมอื่นที่ใช้ CPU/GPU/ดิสก์ในวินาทีนั้น (เฉพาะเมื่อ Sampler.TrackOthers) — ใช้หาว่าอะไรทำให้กระตุก</summary>
        public List<ProcLoad> Others;
    }

    /// <summary>ภาระของโปรแกรมหนึ่งใน 1 วินาที: CPU = % ของทั้งเครื่อง, GPU = % (3D), ดิสก์ = MB/s</summary>
    public sealed class ProcLoad
    {
        public string Name; public double Cpu = -1, Gpu = -1, IoMBps = -1;
        public override string ToString() => $"{Name} cpu {Cpu:0.0}% gpu {Gpu:0.0}% io {IoMBps:0.0}MB/s";
    }

    /// <summary>สรุปผลระหว่างการวัด</summary>
    public sealed class MonSummary
    {
        public int Samples;
        public double GpuUtilAvg = -1, CpuUtilAvg = -1, CpuPerfAvg = -1, CpuPerfMin = -1, DpcAvg = -1, DpcMax = -1, IntAvg = -1;
        public double VramGameMaxMB = -1, VramUsedMaxMB = -1, VramTotalMB = -1;
        public double GpuTempMax = -1, ZoneTempMax = -1, GpuHotspotMax = -1, GpuMemTempMax = -1, GpuDeltaMax = -1;
        public double ThermalPct = -1, PowerCapPct = -1;
        public bool IsLaptop;
        public double GameCpuAvg = -1, NuiCpuAvg = -1, NuiCpuMax = -1, NuiGpuAvg = -1, NuiRamMaxMB = -1;
        public double RamAvailMinMB = -1, RamTotalMB = -1, CommitMaxPct = -1;
        /// <summary>RAM ของเครื่องใกล้เต็มระหว่างเล่น: เหลือน้อยกว่า 600 MB หรือ commit เกิน 92% (Windows เริ่มย้ายของลงดิสก์ → กระตุกหนัก)</summary>
        public bool RamLow => (RamAvailMinMB >= 0 && RamAvailMinMB < 600) || CommitMaxPct >= 92;

        public JObj ToJObj() => new JObj
        {
            ["Samples"] = (long)Samples, ["GpuUtil"] = R(GpuUtilAvg), ["CpuUtil"] = R(CpuUtilAvg), ["CpuPerf"] = R(CpuPerfAvg), ["DpcAvg"] = R(DpcAvg, 2), ["DpcMax"] = R(DpcMax, 2),
            ["VramGameMaxMB"] = R(VramGameMaxMB, 0), ["VramUsedMaxMB"] = R(VramUsedMaxMB, 0), ["VramTotalMB"] = R(VramTotalMB, 0),
            ["GpuTempMax"] = R(GpuTempMax, 0), ["GpuHotspotMax"] = R(GpuHotspotMax, 0), ["GpuMemTempMax"] = R(GpuMemTempMax, 0), ["ThermalPct"] = R(ThermalPct, 0), ["PowerCapPct"] = R(PowerCapPct, 0),
            ["GameCpu"] = R(GameCpuAvg), ["NuiCpu"] = R(NuiCpuAvg), ["NuiGpu"] = R(NuiGpuAvg), ["NuiRamMB"] = R(NuiRamMaxMB, 0),
            ["RamAvailMinMB"] = R(RamAvailMinMB, 0), ["RamTotalMB"] = R(RamTotalMB, 0), ["CommitMaxPct"] = R(CommitMaxPct, 0)
        };
        private static double R(double v, int d = 1) => Math.Round(v, d);

        public List<Finding> Findings()
        {
            var f = new List<Finding>();
            if (VramTotalMB > 0 && VramUsedMaxMB > 0)
            {
                double pct = VramUsedMaxMB / VramTotalMB * 100;
                string game = VramGameMaxMB > 0 ? $" (FiveM ใช้ {VramGameMaxMB / 1024:0.0} GB)" : "";
                string msg = $"VRAM ใช้สูงสุด {VramUsedMaxMB / 1024:0.0} / {VramTotalMB / 1024:0.0} GB ({pct:0}%){game}";
                if (pct >= 95) f.Add(new Finding("BAD", "VRAM", msg + " — เต็ม: texture จะถูกดันไป RAM → texture loss / กระตุกตอนขับรถ", "ลด TextureQuality (กราฟิก 'Auto (ตาม VRAM)'), ลดความละเอียด, ปิด Chrome/Discord ที่ใช้ GPU, ล้าง cache FiveM"));
                else if (pct >= 85) f.Add(new Finding("WARN", "VRAM", msg + " — ใกล้เต็ม (เซิร์ฟเวอร์ที่มี MLO/รถ addon เยอะจะเต็มได้)", "ลด TextureQuality ลง 1 ระดับ หรือใช้กราฟิก 'Auto (ตาม VRAM)'"));
                else f.Add(new Finding("OK", "VRAM", msg));
            }
            else if (VramGameMaxMB > 0) f.Add(new Finding("INFO", "VRAM", $"FiveM ใช้ VRAM สูงสุด {VramGameMaxMB / 1024:0.0} GB (อ่านขนาด VRAM รวมไม่ได้)"));

            if (GpuUtilAvg >= 0) f.Add(new Finding("INFO", "GPU", $"GPU ใช้งานเฉลี่ย {GpuUtilAvg:0}%" + (CpuUtilAvg >= 0 ? $" | CPU {CpuUtilAvg:0}%" : "")));
            if (ThermalPct > 10) f.Add(new Finding("BAD", "ความร้อน", $"การ์ดจอลดความเร็วเพราะความร้อน {ThermalPct:0}% ของเวลา" + (GpuTempMax > 0 ? $" (สูงสุด {GpuTempMax:0}°C)" : ""), "ทำความสะอาดฝุ่น/เปลี่ยน thermal paste, เพิ่มรอบพัดลม (fan curve), ตรวจการไหลของลมในเคส"));
            else if (GpuHotspotMax >= 105) f.Add(new Finding("BAD", "ความร้อน", $"GPU hotspot สูงสุด {GpuHotspotMax:0}°C (edge {GpuTempMax:0}°C) — ใกล้จุดที่การ์ด AMD ลดความเร็ว (~110°C)", "ทำความสะอาดฝุ่น, เพิ่มรอบพัดลม (AMD Software > Performance > Tuning), ตรวจการไหลของลมในเคส"));
            else if (GpuTempMax >= 87 || GpuHotspotMax >= 95) f.Add(new Finding("WARN", "ความร้อน", $"GPU ร้อนสูงสุด {GpuTempMax:0}°C" + (GpuHotspotMax > 0 ? $" (hotspot {GpuHotspotMax:0}°C)" : ""), "ใกล้จุดที่การ์ดจะลดความเร็ว — ตรวจฝุ่น/พัดลม"));
            else if (GpuTempMax > 0) f.Add(new Finding("OK", "ความร้อน", $"GPU สูงสุด {GpuTempMax:0}°C" + (GpuHotspotMax > 0 ? $" · hotspot {GpuHotspotMax:0}°C" : "") + (GpuMemTempMax > 0 ? $" · VRAM {GpuMemTempMax:0}°C" : "")));
            // hotspot ห่างจาก edge มาก = ซิลิโคน/thermal paste สัมผัสไม่ดี (ปัญหาที่รู้จักของการ์ดบางล็อต)
            if (GpuDeltaMax >= 30 && GpuHotspotMax >= 85) f.Add(new Finding("WARN", "ความร้อน", $"hotspot ร้อนกว่า edge ถึง {GpuDeltaMax:0}°C", "ปกติต่างกัน 10-25°C — ถ้าต่างเกิน 30°C ตอนโหลดหนัก มักเป็น thermal paste แห้ง/ฮีตซิงก์แนบไม่สนิท (ส่งเคลมหรือเปลี่ยน paste)"));
            if (PowerCapPct > 50 && GpuUtilAvg >= 90) f.Add(new Finding("INFO", "พลังงาน", $"การ์ดจอชน power limit {PowerCapPct:0}% ของเวลา (ปกติของการ์ดที่ทำงานเต็ม)", IsLaptop ? "โน้ตบุ๊ก: เสียบสายชาร์จ + ตั้งโหมด Performance/Turbo ในโปรแกรมของเครื่อง" : ""));
            if (CpuPerfAvg > 0 && CpuPerfAvg < 85 && CpuUtilAvg > 30)
                f.Add(new Finding("WARN", "CPU", $"CPU วิ่งเฉลี่ยแค่ {CpuPerfAvg:0}% ของความเร็วพื้นฐาน (ต่ำสุด {CpuPerfMin:0}%) — ถูกลดความเร็ว", "สาเหตุ: ความร้อน (ตรวจซิงก์/พัดลม CPU), power plan ประหยัดไฟ (เปิด power.plan), โน้ตบุ๊กใช้แบตเตอรี่/โหมดเงียบ"));
            if (ZoneTempMax >= 95) f.Add(new Finding("WARN", "ความร้อน", $"เซนเซอร์ระบบ (ACPI) สูงสุด {ZoneTempMax:0}°C", "ค่านี้มาจาก BIOS อาจไม่ใช่อุณหภูมิ CPU จริง — ตรวจด้วย HWiNFO อีกครั้ง"));
            if (NuiCpuAvg >= 0)
            {
                string msg = $"NUI ของเซิร์ฟเวอร์ (HUD/โทรศัพท์/inventory — ChromeBrowser) ใช้ CPU เฉลี่ย {NuiCpuAvg:0.0}% (สูงสุด {NuiCpuMax:0.0}%)" +
                             (NuiGpuAvg >= 0 ? $", GPU {NuiGpuAvg:0.0}%" : "") + (NuiRamMaxMB > 0 ? $", RAM {NuiRamMaxMB:0} MB" : "") +
                             (GameCpuAvg > 0 ? $" — ตัวเกมใช้ CPU {GameCpuAvg:0.0}%" : "");
                bool heavy = NuiCpuAvg >= 8 || (GameCpuAvg > 0 && NuiCpuAvg >= GameCpuAvg * 0.35) || NuiGpuAvg >= 8;
                f.Add(new Finding(heavy ? "WARN" : "OK", "NUI", msg, heavy ? "UI ของเซิร์ฟเวอร์กินเครื่องมาก (เป็นที่สคริปต์ของเซิร์ฟเวอร์) — ปิด HUD/minimap เสริมที่ไม่ใช้ในเมนูของเซิร์ฟเวอร์, ปิดโทรศัพท์เมื่อไม่ใช้, แจ้งแอดมินว่า NUI หนัก" : ""));
            }
            if (RamAvailMinMB >= 0)
            {
                string msg = $"RAM ของเครื่องเหลือน้อยสุด {RamAvailMinMB / 1024:0.0} GB" + (RamTotalMB > 0 ? $" จาก {RamTotalMB / 1024:0} GB" : "") + (CommitMaxPct >= 0 ? $" · commit สูงสุด {CommitMaxPct:0}%" : "");
                if (RamLow) f.Add(new Finding("BAD", "RAM", msg + " — ใกล้เต็ม: Windows ย้ายของลงดิสก์ระหว่างเล่น → กระตุกหนัก/texture หาย",
                    "ปิด Chrome/Discord/โปรแกรมที่ไม่ใช้ระหว่างเล่น (เร่งเกม), เปิด booster.memory, ตั้ง pagefile ให้ Windows จัดการ (sys.pagefile), RAM 16 GB ขึ้นไปสำหรับเซิร์ฟเวอร์ใหญ่"));
                else f.Add(new Finding("OK", "RAM", msg));
            }
            if (DpcMax >= 0)
            {
                if (DpcAvg >= 3 || DpcMax >= 10) f.Add(new Finding("WARN", "DPC", $"เวลาที่ CPU ใช้กับ driver (DPC) เฉลี่ย {DpcAvg:0.0}% สูงสุด {DpcMax:0.0}% (ISR {IntAvg:0.0}%)", "driver บางตัวแย่ง CPU เป็นช่วง ๆ (มักเป็น Wi-Fi/LAN/เสียง/USB/RGB) — อัปเดต driver chipset/LAN/Wi-Fi, ใช้สาย LAN, ตรวจด้วย LatencyMon เพื่อหาตัว driver"));
                else f.Add(new Finding("OK", "DPC", $"DPC เฉลี่ย {DpcAvg:0.0}% สูงสุด {DpcMax:0.0}% (ปกติ)"));
            }
            return f;
        }
    }

    /// <summary>เก็บค่า performance counter / nvidia-smi ทุก 1 วินาทีใน background thread</summary>
    public sealed class Sampler : IDisposable
    {
        private int _pid;
        private Thread _th;
        private volatile bool _stop;
        private readonly List<MonSample> _samples = new List<MonSample>();
        private readonly object _lock = new object();
        public volatile MonSample Latest;
        private readonly double _vramTotal;

        private PerformanceCounter _cpu, _perf, _dpc, _int;
        private readonly Dictionary<string, PerformanceCounter> _eng = new Dictionary<string, PerformanceCounter>();
        private DateTime _engRefresh = DateTime.MinValue, _smiAt = DateTime.MinValue, _zoneAt = DateTime.MinValue;
        private string _smi; private bool _smiEverOk, _amdTried; private DateTime _smiRetryAt = DateTime.MinValue; private string _smiFields;
        private MonSample _lastSmi; private double _lastZone = -1;
        private AmdGpu _amd;
        public bool HasGpuSensors => _smi != null || _amd != null;
        private readonly Dictionary<int, (TimeSpan cpu, DateTime at)> _cpuPrev = new Dictionary<int, (TimeSpan, DateTime)>();
        private readonly Dictionary<int, (ulong bytes, DateTime at)> _ioPrev = new Dictionary<int, (ulong, DateTime)>();
        /// <summary>เก็บภาระของโปรแกรมอื่นทุกวินาทีด้วย (Auto mode ตอนเล่น) — ใช้ CPU เพิ่มเล็กน้อย</summary>
        public bool TrackOthers;
        // process ที่เปิดอ่านไม่ได้ (process ของระบบที่ถูกป้องกัน) — ข้ามไปเลย ไม่ต้องลอง (และ throw) ทุกวินาที
        private readonly HashSet<int> _denied = new HashSet<int>();

        [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
        private struct IO_COUNTERS { public ulong ReadOps, WriteOps, OtherOps, ReadBytes, WriteBytes, OtherBytes; }
        [System.Runtime.InteropServices.DllImport("kernel32.dll", SetLastError = true)] private static extern bool GetProcessIoCounters(IntPtr h, out IO_COUNTERS c);
        [System.Runtime.InteropServices.DllImport("kernel32.dll", SetLastError = true)] private static extern IntPtr OpenProcess(uint access, bool inherit, int pid);
        [System.Runtime.InteropServices.DllImport("kernel32.dll")] private static extern bool CloseHandle(IntPtr h);
        private const uint PROCESS_QUERY_LIMITED_INFORMATION = 0x1000;

        [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
        private struct MEMORYSTATUSEX { public uint dwLength, dwMemoryLoad; public ulong ullTotalPhys, ullAvailPhys, ullTotalPageFile, ullAvailPageFile, ullTotalVirtual, ullAvailVirtual, ullAvailExtendedVirtual; }
        [System.Runtime.InteropServices.DllImport("kernel32.dll", SetLastError = true)] private static extern bool GlobalMemoryStatusEx(ref MEMORYSTATUSEX m);

        /// <summary>RAM ว่าง / ทั้งหมด (MB) และ commit ที่ใช้ไป (% ของ RAM + pagefile)</summary>
        public static (double availMB, double totalMB, double commitPct) RamState()
        {
            var m = new MEMORYSTATUSEX { dwLength = (uint)System.Runtime.InteropServices.Marshal.SizeOf(typeof(MEMORYSTATUSEX)) };
            if (!GlobalMemoryStatusEx(ref m) || m.ullTotalPhys == 0) return (-1, -1, -1);
            double commit = m.ullTotalPageFile == 0 ? -1 : (m.ullTotalPageFile - m.ullAvailPageFile) * 100.0 / m.ullTotalPageFile;
            return (m.ullAvailPhys / 1048576.0, m.ullTotalPhys / 1048576.0, commit);
        }

        /// <summary>อ่าน+เขียนดิสก์ของ process (MB/s) ระหว่าง 2 รอบ</summary>
        private double ProcIo(int pid)
        {
            IntPtr h = OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION, false, pid);
            if (h == IntPtr.Zero) return -1;
            try
            {
                if (!GetProcessIoCounters(h, out var c)) return -1;
                ulong bytes = c.ReadBytes + c.WriteBytes;
                var now = DateTime.UtcNow;
                if (!_ioPrev.TryGetValue(pid, out var prev)) { _ioPrev[pid] = (bytes, now); return -1; }
                _ioPrev[pid] = (bytes, now);
                double el = (now - prev.at).TotalSeconds;
                return el <= 0 || bytes < prev.bytes ? -1 : (bytes - prev.bytes) / 1048576.0 / el;
            }
            finally { CloseHandle(h); }
        }

        /// <summary>% CPU ทั้งเครื่องของ process (จาก TotalProcessorTime ระหว่าง 2 รอบ)</summary>
        private double ProcCpu(System.Diagnostics.Process p, HashSet<int> alive)
        {
            try
            {
                var now = DateTime.UtcNow; var cpu = p.TotalProcessorTime;
                alive.Add(p.Id);
                if (!_cpuPrev.TryGetValue(p.Id, out var prev)) { _cpuPrev[p.Id] = (cpu, now); return -1; }
                _cpuPrev[p.Id] = (cpu, now);
                double el = (now - prev.at).TotalMilliseconds;
                return el <= 0 ? -1 : Math.Max(0, (cpu - prev.cpu).TotalMilliseconds / (el * Environment.ProcessorCount) * 100);
            }
            catch { _denied.Add(p.Id); return -1; }
        }

        public Sampler(int pid) { _pid = pid; _vramTotal = Vram.TotalMB(); }
        public int Pid { get => _pid; set => _pid = value; }

        public void Start()
        {
            _th = new Thread(Loop) { IsBackground = true, Name = "FrameX monitor" };
            _th.Start();
        }

        public List<MonSample> Snapshot() { lock (_lock) return _samples.ToList(); }

        public MonSummary Stop()
        {
            _stop = true;
            _th?.Join(4000);
            List<MonSample> s; lock (_lock) s = _samples.ToList();
            return Summarize(s, _vramTotal);
        }

        public void Dispose()
        {
            _stop = true;
            foreach (var c in new[] { _cpu, _perf, _dpc, _int }.Concat(_eng.Values)) try { c?.Dispose(); } catch { }
            try { if (_th == null || !_th.IsAlive) { _amd?.Dispose(); _amd = null; } } catch { }
        }

        private static PerformanceCounter Pc(string cat, string counter, string inst)
        {
            try { var c = new PerformanceCounter(cat, counter, inst, true); c.NextValue(); return c; } catch { return null; }
        }

        private static double Nv(PerformanceCounter c) { try { return c == null ? -1 : c.NextValue(); } catch { return -1; } }

        private void Loop()
        {
            _cpu = Pc("Processor Information", "% Processor Utility", "_Total") ?? Pc("Processor", "% Processor Time", "_Total");
            _perf = Pc("Processor Information", "% Processor Performance", "_Total");
            _dpc = Pc("Processor", "% DPC Time", "_Total");
            _int = Pc("Processor", "% Interrupt Time", "_Total");
            _smi = NvidiaSmi.Path();
            // การ์ด AMD: อ่านผ่าน ADL ของ driver — เปิดเมื่อไม่มี nvidia-smi หรือเครื่องมี Radeon (เครื่องผสม / nvidia-smi ค้างจากการ์ดที่ถอดแล้ว)
            if (_smi == null || (Fmo.Win?.Gpu ?? "").IndexOf("Radeon", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                _amdTried = true;
                try { _amd = AmdGpu.TryOpen(); } catch { _amd = null; }
            }
            while (!_stop)
            {
                Thread.Sleep(1000);
                if (_stop) break;
                try
                {
                    var s = Sample();
                    Latest = s;
                    lock (_lock) _samples.Add(s);
                }
                catch { }
            }
        }

        private MonSample Sample()
        {
            var s = new MonSample { VramTotalMB = _vramTotal };
            s.CpuUtil = Math.Min(100, Nv(_cpu));
            s.CpuPerf = Nv(_perf);
            s.DpcPct = Nv(_dpc);
            s.IntPct = Nv(_int);

            // ---- CPU ของตัวเกม + NUI (FiveM_*ChromeBrowser) [+ โปรแกรมอื่นเมื่อ TrackOthers]
            var nuiPids = new HashSet<string>();
            var others = TrackOthers ? new Dictionary<int, ProcLoad>() : null;
            var seen = new HashSet<int>();
            try
            {
                var alive = new HashSet<int>();
                double nui = 0, ram = 0; bool anyNui = false;
                foreach (var p in System.Diagnostics.Process.GetProcesses())
                {
                    using (p)
                    {
                        string n; try { n = p.ProcessName; } catch { continue; }
                        if (!n.StartsWith("FiveM", StringComparison.OrdinalIgnoreCase))
                        {
                            seen.Add(p.Id);
                            if (others != null && p.Id > 4 && p.Id != SelfPid && !_denied.Contains(p.Id))
                                others[p.Id] = new ProcLoad { Name = n, Cpu = ProcCpu(p, alive), IoMBps = ProcIo(p.Id) };
                            continue;
                        }
                        if (n.IndexOf("ChromeBrowser", StringComparison.OrdinalIgnoreCase) >= 0)
                        {
                            s.NuiCount++; nuiPids.Add(p.Id.ToString(Fmo.IC));
                            double c = ProcCpu(p, alive); if (c >= 0) { nui += c; anyNui = true; }
                            try { ram += p.WorkingSet64 / 1048576.0; } catch { }
                        }
                        else if (p.Id == _pid) s.GameCpu = ProcCpu(p, alive);
                    }
                }
                if (anyNui) s.NuiCpu = nui;
                if (s.NuiCount > 0) s.NuiRamMB = ram;
                foreach (var gone in _cpuPrev.Keys.Where(k => !alive.Contains(k)).ToList()) _cpuPrev.Remove(gone);
                if (others != null) foreach (var gone in _ioPrev.Keys.Where(k => !others.ContainsKey(k)).ToList()) _ioPrev.Remove(gone);
                _denied.RemoveWhere(x => !seen.Contains(x));
            }
            catch { }

            // ---- GPU Engine (3D) : ทั้งระบบ = ค่าสูงสุดต่อ adapter, เกม = รวมของ pid
            try
            {
                if ((DateTime.Now - _engRefresh).TotalSeconds >= 5)
                {
                    _engRefresh = DateTime.Now;
                    var names = new PerformanceCounterCategory("GPU Engine").GetInstanceNames().Where(n => n.EndsWith("engtype_3D", StringComparison.OrdinalIgnoreCase)).ToList();
                    foreach (var gone in _eng.Keys.Except(names).ToList()) { try { _eng[gone].Dispose(); } catch { } _eng.Remove(gone); }
                    foreach (var n in names) if (!_eng.ContainsKey(n)) { var c = Pc("GPU Engine", "Utilization Percentage", n); if (c != null) _eng[n] = c; }
                }
                double sys = 0, game = 0, nuiGpu = 0;
                var perLuid = new Dictionary<string, double>();
                var byPid = new Dictionary<int, double>();
                foreach (var kv in _eng)
                {
                    double v = Nv(kv.Value); if (v < 0) continue;
                    var m = Regex.Match(kv.Key, @"pid_(\d+)_luid_(0x[0-9A-Fa-f]+_0x[0-9A-Fa-f]+)");
                    if (!m.Success) continue;
                    string luid = m.Groups[2].Value;
                    perLuid[luid] = (perLuid.TryGetValue(luid, out double x) ? x : 0) + v;
                    if (_pid > 0 && m.Groups[1].Value == _pid.ToString(Fmo.IC)) game += v;
                    if (nuiPids.Contains(m.Groups[1].Value)) nuiGpu += v;
                    if (int.TryParse(m.Groups[1].Value, out int gp)) byPid[gp] = (byPid.TryGetValue(gp, out double bp) ? bp : 0) + v;
                }
                s.GpuByPid = byPid;
                if (nuiPids.Count > 0 && _eng.Count > 0) s.NuiGpu = Math.Min(100, nuiGpu);
                if (perLuid.Count > 0) sys = Math.Min(100, perLuid.Values.Max());
                s.GpuUtil = _eng.Count > 0 ? sys : -1;
                s.GameGpuUtil = _pid > 0 && _eng.Count > 0 ? Math.Min(100, game) : -1;
            }
            catch { }

            // ---- VRAM : GPU Process Memory / GPU Adapter Memory (raw bytes)
            try
            {
                if (_pid > 0)
                {
                    var cat = new PerformanceCounterCategory("GPU Process Memory");
                    double sum = 0; bool any = false;
                    foreach (var n in cat.GetInstanceNames().Where(n => n.StartsWith("pid_" + _pid.ToString(Fmo.IC) + "_", StringComparison.OrdinalIgnoreCase)))
                        using (var c = new PerformanceCounter("GPU Process Memory", "Dedicated Usage", n, true)) { sum += c.RawValue; any = true; }
                    if (any) s.VramGameMB = sum / 1048576;
                }
                var ad = new PerformanceCounterCategory("GPU Adapter Memory");
                double mx = -1;
                foreach (var n in ad.GetInstanceNames())
                    using (var c = new PerformanceCounter("GPU Adapter Memory", "Dedicated Usage", n, true)) mx = Math.Max(mx, c.RawValue / 1048576.0);
                s.VramUsedMB = mx;
            }
            catch { }

            // ---- NVIDIA (nvidia-smi ทุก 2 วินาที) — ล้มเหลวไม่เลิกถาวร: ลองใหม่ทุก 30 วินาที
            // dGPU ของโน้ตบุ๊ก (Optimus) มักตอบช้าตอนถูกปลุกครั้งแรก จึงให้ครั้งแรกรอได้นานกว่า
            if (_smi != null && DateTime.Now >= _smiRetryAt && (DateTime.Now - _smiAt).TotalSeconds >= 2)
            {
                _smiAt = DateTime.Now;
                MonSample q = null;
                try { q = QuerySmi(_smiEverOk ? 3000 : 8000); } catch { q = null; }
                if (q != null) { _lastSmi = q; _smiEverOk = true; }
                else
                {
                    _lastSmi = null;                              // ไม่ใช้ค่าเก่าค้าง
                    _smiRetryAt = DateTime.Now.AddSeconds(30);
                    // nvidia-smi ค้างจากการ์ดที่ถอดไปแล้ว / เครื่อง NVIDIA+AMD: ลองอ่าน AMD แทน
                    if (_amd == null && !_amdTried) { _amdTried = true; try { _amd = AmdGpu.TryOpen(); } catch { _amd = null; } }
                }
            }
            if (_lastSmi != null)
            {
                s.GpuTempC = _lastSmi.GpuTempC; s.GpuClockMHz = _lastSmi.GpuClockMHz; s.ThrottleMask = _lastSmi.ThrottleMask;
                s.GpuPowerW = _lastSmi.GpuPowerW; s.GpuPowerLimitW = _lastSmi.GpuPowerLimitW;
                if (_lastSmi.VramUsedMB > 0 && s.VramUsedMB < 0) s.VramUsedMB = _lastSmi.VramUsedMB;
                if (_lastSmi.VramTotalMB > 0) s.VramTotalMB = _lastSmi.VramTotalMB;
            }

            // ---- AMD (ADL — อ่านเร็ว ทุกรอบได้) — ถ้า NVIDIA อ่านได้อยู่ ให้ NVIDIA เป็นหลัก (dGPU ที่เกมใช้)
            if (_amd != null && _lastSmi == null) { try { _amd.Fill(s); } catch { } }

            // ---- ACPI thermal zone (ทุก 5 วินาที)
            if ((DateTime.Now - _zoneAt).TotalSeconds >= 5)
            {
                _zoneAt = DateTime.Now;
                try
                {
                    double k = Wmi.TryQuery("SELECT Temperature FROM Win32_PerfFormattedData_Counters_ThermalZoneInformation").Select(o => Convert.ToDouble(o["Temperature"] ?? 0, Fmo.IC)).DefaultIfEmpty(0).Max();
                    _lastZone = k > 200 ? k - 273.15 : -1;
                }
                catch { _lastZone = -1; }
            }
            s.ZoneTempC = _lastZone;
            try { (s.RamAvailMB, s.RamTotalMB, s.CommitPct) = RamState(); } catch { }
            s.GameRunning = _pid > 0;
            if (others != null)
            {
                if (s.GpuByPid != null) foreach (var kv in s.GpuByPid) if (others.TryGetValue(kv.Key, out var o)) o.Gpu = Math.Min(100, kv.Value);
                // เก็บเฉพาะตัวที่มีภาระจริง (สูงสุด 8 ตัว) — หลายชั่วโมงก็ไม่กิน RAM
                s.Others = others.Values
                    .Where(o => o.Cpu >= 2 || o.Gpu >= 3 || o.IoMBps >= 5)
                    .OrderByDescending(o => Math.Max(o.Cpu, 0) + Math.Max(o.Gpu, 0) + Math.Max(o.IoMBps, 0) / 5)
                    .Take(8).ToList();
            }
            return s;
        }

        private static readonly int SelfPid = System.Diagnostics.Process.GetCurrentProcess().Id;

        /// <summary>NVIDIA clocks_event_reasons ที่เป็นความร้อนจริง: 0x20 SW thermal + 0x40 HW thermal
        /// (ไม่รวม 0x08 HW slowdown เพราะเกิดจาก power brake ได้ด้วย)</summary>
        public const long NvThermalMask = 0x60;

        private MonSample QuerySmi(int timeoutMs)
        {
            foreach (var reasons in _smiFields != null ? new[] { _smiFields } : new[] { "clocks_event_reasons.active", "clocks_throttle_reasons.active" })
            {
                var r = Native.ExecRaw(_smi, "--query-gpu=temperature.gpu,clocks.gr,memory.used,memory.total,power.draw,power.limit," + reasons + " --format=csv,noheader,nounits", timeoutMs);
                if (!r.Ok) continue;
                _smiFields = reasons;
                var line = r.Output.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries).FirstOrDefault();
                if (line == null) return null;
                var p = line.Split(',').Select(x => x.Trim()).ToArray();
                double D(int i) => i < p.Length && double.TryParse(p[i], NumberStyles.Float, CultureInfo.InvariantCulture, out double v) ? v : -1;
                long mask = -1;
                if (p.Length > 6) { string h = p[6].StartsWith("0x", StringComparison.OrdinalIgnoreCase) ? p[6].Substring(2) : p[6]; if (long.TryParse(h, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out long m)) mask = m; }
                return new MonSample { GpuTempC = D(0), GpuClockMHz = D(1), VramUsedMB = D(2), VramTotalMB = D(3), GpuPowerW = D(4), GpuPowerLimitW = D(5), ThrottleMask = mask };
            }
            return null;
        }

        public static MonSummary Summarize(List<MonSample> s, double vramTotal)
        {
            var m = new MonSummary { Samples = s.Count, VramTotalMB = vramTotal, IsLaptop = Fmo.Win?.IsLaptop ?? false };
            double Avg(Func<MonSample, double> f) { var v = s.Select(f).Where(x => x >= 0).ToList(); return v.Count == 0 ? -1 : v.Average(); }
            double Max(Func<MonSample, double> f) { var v = s.Select(f).Where(x => x >= 0).ToList(); return v.Count == 0 ? -1 : v.Max(); }
            double Min(Func<MonSample, double> f) { var v = s.Select(f).Where(x => x >= 0).ToList(); return v.Count == 0 ? -1 : v.Min(); }
            m.GpuUtilAvg = Avg(x => x.GameGpuUtil >= 0 ? Math.Max(x.GameGpuUtil, x.GpuUtil) : x.GpuUtil);
            m.CpuUtilAvg = Avg(x => x.CpuUtil);
            m.CpuPerfAvg = Avg(x => x.CpuPerf); m.CpuPerfMin = Min(x => x.CpuPerf);
            m.DpcAvg = Avg(x => x.DpcPct); m.DpcMax = Max(x => x.DpcPct); m.IntAvg = Avg(x => x.IntPct);
            m.VramGameMaxMB = Max(x => x.VramGameMB); m.VramUsedMaxMB = Max(x => x.VramUsedMB);
            double smiTotal = Max(x => x.VramTotalMB); if (smiTotal > 0) m.VramTotalMB = smiTotal;
            m.GpuTempMax = Max(x => x.GpuTempC); m.ZoneTempMax = Max(x => x.ZoneTempC);
            m.GpuHotspotMax = Max(x => x.GpuHotspotC); m.GpuMemTempMax = Max(x => x.GpuMemTempC);
            m.GpuDeltaMax = Max(x => x.GpuHotspotC >= 0 && x.GpuTempC >= 0 ? x.GpuHotspotC - x.GpuTempC : -1);
            m.GameCpuAvg = Avg(x => x.GameCpu); m.NuiCpuAvg = Avg(x => x.NuiCpu); m.NuiCpuMax = Max(x => x.NuiCpu);
            m.NuiGpuAvg = Avg(x => x.NuiGpu); m.NuiRamMaxMB = Max(x => x.NuiRamMB);
            m.RamAvailMinMB = Min(x => x.RamAvailMB); m.RamTotalMB = Max(x => x.RamTotalMB); m.CommitMaxPct = Max(x => x.CommitPct);
            var masks = s.Where(x => x.ThrottleMask >= 0).ToList();
            if (masks.Count > 0)
            {
                // 0x20 SW thermal, 0x40 HW thermal, 0x08 HW slowdown, 0x80 HW power brake | 0x04 SW power cap
                m.ThermalPct = masks.Count(x => (x.ThrottleMask & NvThermalMask) != 0) * 100.0 / masks.Count;
                m.PowerCapPct = masks.Count(x => (x.ThrottleMask & 0x04) != 0) * 100.0 / masks.Count;
            }
            return m;
        }

        /// <summary>วัดแบบไม่ต้องใช้ PresentMon (CLI -Monitor)</summary>
        public static MonSummary Run(int seconds, Func<bool> cancel, Action<MonSample> onSample = null)
        {
            int pid = 0;
            var g = FiveM.GameProcesses(); if (g.Count > 0) pid = g[0].Id; foreach (var x in g) x.Dispose();
            using (var sm = new Sampler(pid))
            {
                sm.Start();
                MonSample last = null;
                var t0 = DateTime.Now;
                while ((DateTime.Now - t0).TotalSeconds < seconds && !(cancel?.Invoke() ?? false))
                {
                    Thread.Sleep(250);
                    var cur = sm.Latest;
                    if (cur != null && cur != last) { last = cur; onSample?.Invoke(cur); }
                }
                return sm.Stop();
            }
        }

        public static string Line(MonSample s)
        {
            string V(double v, string unit, string fmt = "0") => v < 0 ? "-" : v.ToString(fmt, Fmo.IC) + unit;
            return $"GPU {V(s.GpuUtil, "%")} (FiveM {V(s.GameGpuUtil, "%")}) | VRAM {V(s.VramUsedMB / 1024, "", "0.0")}/{V(s.VramTotalMB / 1024, " GB", "0.0")} (FiveM {V(s.VramGameMB / 1024, " GB", "0.0")}) | GPU {V(s.GpuTempC, "°C")}{(s.GpuHotspotC >= 0 ? $" (hotspot {V(s.GpuHotspotC, "°C")})" : "")} {V(s.GpuClockMHz, " MHz")} {V(s.GpuPowerW, " W")}" +
                   $"{(s.ThrottleMask > 0 && (s.ThrottleMask & NvThermalMask) != 0 ? " [THERMAL]" : "")} | CPU {V(s.CpuUtil, "%")} @ {V(s.CpuPerf, "%")} (FiveM {V(s.GameCpu, "%", "0.0")}) | NUI CPU {V(s.NuiCpu, "%", "0.0")} GPU {V(s.NuiGpu, "%", "0.0")} | DPC {V(s.DpcPct, "%", "0.0")}";
        }
    }

    /// <summary>ขนาด VRAM จริง (Win32_VideoController.AdapterRAM ตันที่ 4GB จึงอ่านจาก registry)</summary>
    public static class Vram
    {
        public static double TotalMB()
        {
            double best = -1;
            try
            {
                using (var cls = Reg.Open("HKLM\\SYSTEM\\CurrentControlSet\\Control\\Class\\{4d36e968-e325-11ce-bfc1-08002be10318}"))
                {
                    if (cls == null) return -1;
                    foreach (var sub in cls.GetSubKeyNames().Where(n => Regex.IsMatch(n, @"^\d{4}$")))
                        using (var k = cls.OpenSubKey(sub))
                        {
                            string desc = Convert.ToString(k?.GetValue("DriverDesc"), Fmo.IC) ?? "";
                            if (desc == "" || Diagnostics.IsIntegrated(desc)) continue;
                            object v = k.GetValue("HardwareInformation.qwMemorySize") ?? k.GetValue("HardwareInformation.MemorySize");
                            double bytes = v is long l ? l : v is int i ? (uint)i : v is byte[] b && b.Length >= 8 ? BitConverter.ToInt64(b, 0) : v is byte[] b4 && b4.Length >= 4 ? BitConverter.ToUInt32(b4, 0) : 0;
                            if (bytes > 0) best = Math.Max(best, bytes / 1048576);
                        }
                }
            }
            catch { }
            return best;
        }
    }

    public static class NvidiaSmi
    {
        public static string Path()
        {
            foreach (var p in new[] { Native.Sys32("nvidia-smi.exe"), System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "NVIDIA Corporation", "NVSMI", "nvidia-smi.exe") })
                if (File.Exists(p)) return p;
            return null;
        }

        /// <summary>BAR1 total (MiB) — ≤256 = Resizable BAR ปิด</summary>
        public static int Bar1TotalMB()
        {
            string smi = Path(); if (smi == null) return -1;
            try
            {
                var r = Native.ExecRaw(smi, "-q -d MEMORY", 5000);
                var m = Regex.Match(r.Output, @"BAR1 Memory Usage\s*[\r\n]+\s*Total\s*:\s*(\d+)\s*MiB", RegexOptions.IgnoreCase);
                return m.Success ? int.Parse(m.Groups[1].Value, Fmo.IC) : -1;
            }
            catch { return -1; }
        }
    }
}
