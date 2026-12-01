using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using FiveMOptimizer.Core;

namespace FiveMOptimizer.Tweaks
{
    /// <summary>
    /// วัด FPS สดระหว่างเล่นด้วย PresentMon (ETW — อ่านอย่างเดียว ไม่ inject เข้าเกม) ใช้ได้เฉพาะเมื่อมี PresentMon ที่ลงนามโดย Intel แล้ว
    /// เก็บเป็น histogram (0.1 ms ต่อช่อง) -> หน่วยความจำคงที่แม้เล่นหลายชั่วโมง
    /// </summary>
    public sealed class FrameMeter : IDisposable
    {
        public sealed class Result { public long Frames; public double AvgFps, Low1Fps; }

        private const int Buckets = 2000;   // 0-200 ms
        private readonly long[] _hist = new long[Buckets + 1];
        private double _sumMs; private long _count;
        private readonly Queue<(long at, double ms)> _recent = new Queue<(long, double)>();
        private readonly Stopwatch _clock = Stopwatch.StartNew();
        private readonly object _lock = new object();
        private Process _pm;
        private int _col = -1;
        private readonly string _session;

        public FrameMeter(string session) { _session = session; }

        /// <summary>มี PresentMon ที่ใช้ได้ไหม (ไม่ดาวน์โหลดเอง)</summary>
        public static bool Available => System.IO.File.Exists(Tools.PresentMonPath) && Tools.IsIntelSigned(Tools.PresentMonPath);

        public bool Start(int pid)
        {
            if (!Available) return false;
            string args = Native.JoinArgs("--process_id", pid.ToString(CultureInfo.InvariantCulture), "--output_stdout", "--stop_existing_session",
                                          "--session_name", _session, "--no_console_stats", "--terminate_on_proc_exit");
            var psi = new ProcessStartInfo(Tools.PresentMonPath, args) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
            using (Tools.LockForExec(Tools.PresentMonPath))   // ห้ามสลับไฟล์ระหว่างตรวจลายเซ็น -> รัน
            {
                if (!Tools.IsIntelSigned(Tools.PresentMonPath)) return false;
                _pm = new Process { StartInfo = psi, EnableRaisingEvents = true };
                _pm.OutputDataReceived += (s, e) => { if (e.Data != null) OnLine(e.Data); };
                _pm.ErrorDataReceived += (s, e) => { };
                _pm.Start();
            }
            _pm.BeginOutputReadLine(); _pm.BeginErrorReadLine();
            return true;
        }

        private void OnLine(string line)
        {
            var parts = line.Split(',');
            if (_col < 0)
            {
                for (int i = 0; i < parts.Length; i++)
                {
                    string h = parts[i].Trim();
                    if (h.Equals("MsBetweenPresents", StringComparison.OrdinalIgnoreCase) || h.Equals("FrameTime", StringComparison.OrdinalIgnoreCase)) { _col = i; break; }
                }
                return;
            }
            if (parts.Length <= _col || !double.TryParse(parts[_col], NumberStyles.Float, CultureInfo.InvariantCulture, out double ms) || ms <= 0 || ms >= 1000) return;
            lock (_lock)
            {
                _hist[Math.Min(Buckets, (int)(ms * 10))]++;
                _sumMs += ms; _count++;
                long now = _clock.ElapsedMilliseconds;
                _recent.Enqueue((now, ms));
                while (_recent.Count > 0 && now - _recent.Peek().at > 1000) _recent.Dequeue();
            }
        }

        /// <summary>FPS ช่วง 1 วินาทีล่าสุด (-1 = ยังไม่มีข้อมูล)</summary>
        public double CurrentFps
        {
            get
            {
                lock (_lock)
                {
                    long now = _clock.ElapsedMilliseconds;
                    while (_recent.Count > 0 && now - _recent.Peek().at > 1000) _recent.Dequeue();
                    if (_recent.Count < 2) return -1;
                    double sum = _recent.Sum(x => x.ms);
                    return sum <= 0 ? -1 : _recent.Count * 1000.0 / sum;
                }
            }
        }

        public Result Summary()
        {
            lock (_lock)
            {
                if (_count == 0) return new Result();
                // 1% low = เฉลี่ยของ 1% เฟรมที่ช้าที่สุด (นับจากช่องท้าย histogram)
                long need = Math.Max(1, _count / 100), got = 0; double slowSum = 0;
                for (int b = Buckets; b >= 0 && got < need; b--)
                {
                    long take = Math.Min(_hist[b], need - got);
                    slowSum += take * (b + 0.5) / 10.0; got += take;
                }
                return new Result { Frames = _count, AvgFps = 1000.0 * _count / _sumMs, Low1Fps = got == 0 ? 0 : 1000.0 / (slowSum / got) };
            }
        }

        /// <summary>ป้อนข้อมูลทดสอบ (selftest)</summary>
        internal void Feed(string line) => OnLine(line);

        public void Dispose()
        {
            try { if (_pm != null && !_pm.HasExited) _pm.Kill(); } catch { }
            try { _pm?.Dispose(); } catch { }
            _pm = null;
        }
    }
}
