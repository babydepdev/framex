using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using FrameX.Core;
using FrameX.Tweaks;

namespace FrameX.Ui
{
    /// <summary>
    /// แถบเล็กมุมจอ: FPS / 1% low / GPU °C / VRAM / CPU ระหว่างเล่น
    /// เป็นหน้าต่างของ Windows ธรรมดา (topmost + คลิกทะลุ + ไม่รับโฟกัส) — ไม่ inject เข้าเกม จึงไม่ชนระบบกันโกง
    /// เห็นได้เฉพาะเกมโหมด Windowed / Borderless (Fullscreen แบบ exclusive จะทับหน้าต่างทุกอัน)
    /// </summary>
    public sealed class OverlayWindow : Window
    {
        [DllImport("user32.dll")] private static extern int GetWindowLong(IntPtr h, int i);
        [DllImport("user32.dll")] private static extern int SetWindowLong(IntPtr h, int i, int v);
        private const int GWL_EXSTYLE = -20, WS_EX_TRANSPARENT = 0x20, WS_EX_TOOLWINDOW = 0x80, WS_EX_NOACTIVATE = 0x08000000, WS_EX_LAYERED = 0x80000;

        private readonly TextBlock _fps = new TextBlock { FontSize = 15, FontWeight = FontWeights.Bold, Foreground = Brushes.White };
        private readonly TextBlock _info = new TextBlock { FontSize = 11.5, Foreground = new SolidColorBrush(Color.FromArgb(0xDD, 0xFF, 0xFF, 0xFF)), Margin = new Thickness(0, 1, 0, 0) };
        // สาเหตุสด ๆ (ติด CPU / VRAM ใกล้เต็ม / RAM ใกล้เต็ม / ร้อน / โปรแกรมอื่นแย่งเครื่อง) — ซ่อนเมื่อไม่มี
        private readonly TextBlock _hint = new TextBlock { FontSize = 11.5, FontWeight = FontWeights.SemiBold, Foreground = new SolidColorBrush(Color.FromRgb(0xFF, 0xD4, 0x5C)), Margin = new Thickness(0, 2, 0, 0), Visibility = Visibility.Collapsed };
        private readonly DispatcherTimer _tick = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        private Sampler _sampler; private FrameMeter _meter; private int _pid;

        public OverlayWindow()
        {
            WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = Brushes.Transparent;
            Topmost = true; ShowInTaskbar = false; ShowActivated = false; Focusable = false; IsHitTestVisible = false;
            SizeToContent = SizeToContent.WidthAndHeight; ResizeMode = ResizeMode.NoResize;
            FontFamily = Theme.Font;
            var sp = new StackPanel();
            sp.Children.Add(_fps); sp.Children.Add(_info); sp.Children.Add(_hint);
            Content = new Border
            {
                Child = sp, CornerRadius = new CornerRadius(10), Padding = new Thickness(10, 6, 12, 7),
                Background = new SolidColorBrush(Color.FromArgb(0x99, 0x10, 0x12, 0x18)),
                BorderBrush = new SolidColorBrush(Color.FromArgb(0x30, 0xFF, 0xFF, 0xFF)), BorderThickness = new Thickness(1)
            };
            Left = SystemParameters.WorkArea.Left + 12; Top = SystemParameters.WorkArea.Top + 12;
            SourceInitialized += (s, e) =>
            {
                var h = new WindowInteropHelper(this).Handle;
                SetWindowLong(h, GWL_EXSTYLE, GetWindowLong(h, GWL_EXSTYLE) | WS_EX_TRANSPARENT | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE | WS_EX_LAYERED);
            };
            _tick.Tick += (s, e) => Update();
            Closed += (s, e) => { _tick.Stop(); Stop(); };
            Opacity = 0;   // ซ่อนจนกว่าจะเจอเกม
        }

        public void Begin() { Show(); _tick.Start(); Update(); }

        /// <summary>สาเหตุที่น่าจะทำให้ FPS ต่ำ/กระตุกตอนนี้ เรียงจากสำคัญสุด (สั้น ๆ ให้อ่านทันระหว่างเล่น)</summary>
        internal static List<string> Hints(MonSample s, string bound)
        {
            var h = new List<string>();
            if (s != null)
            {
                if (s.VramTotalMB > 0 && s.VramUsedMB / s.VramTotalMB >= 0.95) h.Add("⚠ VRAM ใกล้เต็ม");
                if ((s.RamAvailMB >= 0 && s.RamAvailMB < 700) || s.CommitPct >= 92) h.Add("⚠ RAM เครื่องใกล้เต็ม");
                if ((s.ThrottleMask > 0 && (s.ThrottleMask & Sampler.NvThermalMask) != 0) || s.GpuHotspotC >= 105) h.Add("⚠ การ์ดจอร้อนจนลดความเร็ว");
                if (s.DpcPct >= 5) h.Add("⚠ driver แย่ง CPU");
                if (s.Others != null)
                {
                    int cores = Math.Max(1, Environment.ProcessorCount);
                    var top = s.Others.Where(o => o.Cpu * cores / 100 >= 1 || o.Gpu >= 15 || o.IoMBps >= 30)
                                      .OrderByDescending(o => Math.Max(o.Cpu * cores / 100 * 20, Math.Max(o.Gpu, o.IoMBps))).FirstOrDefault();
                    if (top != null)
                    {
                        string name = Stutter.Describe(top.Name).label;
                        int cut = name.IndexOf(" (", StringComparison.Ordinal);
                        if (cut > 0 && name.EndsWith("(" + top.Name + ")", StringComparison.Ordinal)) name = name.Substring(0, cut);
                        string what = top.Gpu >= 15 ? "ใช้การ์ดจอ" : top.IoMBps >= 30 ? "ใช้ดิสก์" : "ใช้ CPU";
                        h.Add($"{name} {what}");
                    }
                }
            }
            if (bound == "CPU") h.Add("ติด CPU");
            else if (bound == "GPU") h.Add("ติดการ์ดจอ");
            return h;
        }

        private void Stop()
        {
            try { _meter?.Dispose(); } catch { } _meter = null;
            try { _sampler?.Dispose(); } catch { } _sampler = null;
            _pid = 0;
        }

        private void Update()
        {
            try
            {
                var procs = FiveM.GameProcesses();
                int pid = procs.Count > 0 ? procs[0].Id : 0;
                foreach (var p in procs) p.Dispose();
                if (pid == 0)
                {
                    if (_pid != 0) Stop();
                    Opacity = 0;   // ไม่ได้เล่น: ซ่อน (ตรวจแค่รายชื่อ process — เบามาก)
                    return;
                }
                if (pid != _pid)
                {
                    Stop(); _pid = pid;
                    try { _sampler = new Sampler(pid) { TrackOthers = true }; _sampler.Start(); } catch { _sampler = null; }
                    try { _meter = new FrameMeter("FrameXOverlay"); if (!_meter.Start(pid)) { _meter.Dispose(); _meter = null; } } catch { _meter = null; }
                }
                Opacity = 1;
                double fps = _meter?.CurrentFps ?? -1;
                if (_meter == null) _fps.Text = "FiveM";
                else if (fps < 0) _fps.Text = "FPS …";
                else { var sum = _meter.Summary(); _fps.Text = $"{fps:0} FPS" + (sum.Frames > 300 ? $"   1% {sum.Low1Fps:0}" : ""); }
                _fps.Foreground = fps < 0 ? Brushes.White : fps >= 100 ? new SolidColorBrush(Color.FromRgb(0x7C, 0xE3, 0x8B)) : fps >= 50 ? new SolidColorBrush(Color.FromRgb(0xFF, 0xD4, 0x5C)) : new SolidColorBrush(Color.FromRgb(0xFF, 0x6B, 0x6B));
                var s = _sampler?.Snapshot().LastOrDefault();
                var parts = new System.Collections.Generic.List<string>();
                if (s != null)
                {
                    if (s.GpuTempC > 0) parts.Add($"GPU {s.GpuTempC:0}°C");
                    if (s.GpuUtil >= 0) parts.Add($"{s.GpuUtil:0}%");
                    if (s.VramUsedMB > 0 && s.VramTotalMB > 0) parts.Add($"VRAM {s.VramUsedMB / 1024:0.0}/{s.VramTotalMB / 1024:0}G");
                    if (s.CpuUtil >= 0) parts.Add($"CPU {s.CpuUtil:0}%");
                }
                if (_meter == null) parts.Add("(FPS: ต้องมี PresentMon)");
                _info.Text = parts.Count > 0 ? string.Join("  ·  ", parts) : "กำลังอ่านเซนเซอร์…";
                var hints = Hints(s, _meter?.CurrentBound ?? "");
                _hint.Text = string.Join("  ·  ", hints.Take(2));
                _hint.Visibility = hints.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
            }
            catch { }
        }
    }
}
