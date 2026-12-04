using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using FrameX.Core;

namespace FrameX.Tweaks
{
    /// <summary>
    /// วัด FPS สดระหว่างเล่นด้วย PresentMon (ETW — อ่านอย่างเดียว ไม่ inject เข้าเกม) ใช้ได้เฉพาะเมื่อมี PresentMon ที่ลงนามโดย Intel แล้ว
    /// เก็บเป็น histogram (0.1 ms ต่อช่อง) -> หน่วยความจำคงที่แม้เล่นหลายชั่วโมง
    /// </summary>
    public sealed class FrameMeter : IDisposable
    {
        public sealed class Result { public long Frames, Hitches; public double AvgFps, Low1Fps, Seconds; }

        private const int Buckets = 2000;   // 0-200 ms
        private readonly long[] _hist = new long[Buckets + 1];
        private double _sumMs; private long _count;
        private readonly Queue<(long at, double ms)> _recent = new Queue<(long, double)>();
        private double _recentSum;
        // เฟรมกระตุก (hitch): ช้ากว่า 25 ms และช้ากว่าค่าเฉลี่ย 1 วินาทีล่าสุด 2.5 เท่า — เก็บเวลาไว้จับคู่กับสิ่งที่เกิดในเครื่องตอนนั้น
        public const double HitchMinMs = 25, HitchFactor = 2.5;
        private const int MaxHitches = 20000;
        private readonly List<DateTime> _hitches = new List<DateTime>();
        private long _hitchCount;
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
                long now = Now();
                Trim(now);
                // ต้องมีเฟรมก่อนหน้าพอให้รู้ค่าปกติ (ช่วงโหลด/alt-tab ไม่นับ)
                if (_recent.Count >= 10 && ms >= HitchMinMs && ms >= HitchFactor * (_recentSum / _recent.Count))
                {
                    _hitchCount++;
                    if (_hitches.Count < MaxHitches) _hitches.Add(_wallAt.AddMilliseconds(now));
                }
                _recent.Enqueue((now, ms)); _recentSum += ms;
            }
        }

        private void Trim(long now)
        {
            while (_recent.Count > 0 && now - _recent.Peek().at > 1000) _recentSum -= _recent.Dequeue().ms;
            if (_recent.Count == 0) _recentSum = 0;
        }

        // เวลาจริงของเฟรม: ป้อนจาก selftest ได้ (ไม่งั้นใช้นาฬิกาเครื่อง)
        private readonly DateTime _wallAt = DateTime.Now;
        internal long? FakeNow;
        private long Now() => FakeNow ?? _clock.ElapsedMilliseconds;

        /// <summary>เวลาที่เกิดเฟรมกระตุก (เก็บสูงสุด 20000 ครั้ง)</summary>
        public List<DateTime> Hitches() { lock (_lock) return _hitches.ToList(); }
        public long HitchCount { get { lock (_lock) return _hitchCount; } }

        /// <summary>FPS ช่วง 1 วินาทีล่าสุด (-1 = ยังไม่มีข้อมูล)</summary>
        public double CurrentFps
        {
            get
            {
                lock (_lock)
                {
                    Trim(Now());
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
                return new Result { Frames = _count, Hitches = _hitchCount, Seconds = _sumMs / 1000, AvgFps = 1000.0 * _count / _sumMs, Low1Fps = got == 0 ? 0 : 1000.0 / (slowSum / got) };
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
