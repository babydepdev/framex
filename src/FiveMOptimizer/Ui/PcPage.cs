using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using FiveMOptimizer.Core;
using FiveMOptimizer.Tweaks;

namespace FiveMOptimizer.Ui
{
    /// <summary>หน้า "ข้อมูลเครื่อง" — ดูอย่างเดียว: ค่าสด + กราฟ 60 วิ, อะไรกินเครื่องตอนนี้, คอขวดสำหรับ FiveM, สเปก/สุขภาพทั้งหมด</summary>
    public sealed class PcPage : DockPanel
    {
        private readonly StackPanel _colA = new StackPanel(), _colB = new StackPanel(), _wide = new StackPanel(), _procBody = new StackPanel();
        private readonly TextBlock _sub;
        private readonly Dictionary<string, (TextBlock big, TextBlock small, Polyline line, Queue<double> hist, double max)> _live = new Dictionary<string, (TextBlock, TextBlock, Polyline, Queue<double>, double)>();
        private readonly DispatcherTimer _timer;
        private Sampler _sampler;
        private List<SysInfo.Section> _data;
        private bool _loading, _procBusy;
        private int _tick;
        private Dictionary<int, (string name, TimeSpan cpu)> _procPrev = new Dictionary<int, (string, TimeSpan)>();
        private DateTime _procAt;
        private const int HistLen = 60;

        [StructLayout(LayoutKind.Sequential)]
        private struct MEMORYSTATUSEX { public uint dwLength, dwMemoryLoad; public ulong ullTotalPhys, ullAvailPhys, ullTotalPageFile, ullAvailPageFile, ullTotalVirtual, ullAvailVirtual, ullAvailExtendedVirtual; }
        [DllImport("kernel32.dll")] private static extern bool GlobalMemoryStatusEx(ref MEMORYSTATUSEX m);

        public PcPage()
        {
            Margin = new Thickness(18, 14, 10, 12);
            // ---- หัวเรื่อง
            var head = new DockPanel { Margin = new Thickness(6, 8, 4, 14), Background = Brushes.Transparent, Tag = "drag" };
            var refresh = new Button { Content = "รีเฟรช", Margin = new Thickness(8, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            var copy = new Button { Content = "คัดลอกสเปก", Margin = new Thickness(8, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, ToolTip = "คัดลอกเป็นข้อความ — ไม่มีชื่อเครื่อง / ผู้ใช้ / IP" };
            refresh.Click += (s, e) => Load();
            copy.Click += (s, e) =>
            {
                if (_data == null) return;
                try { Clipboard.SetText(SysInfo.Text(_data)); Fmo.Log("คัดลอกสเปกเครื่องแล้ว — วางในกลุ่ม/ฟอรั่มได้เลย (Ctrl+V)", LogLevel.OK); copy.Content = "คัดลอกแล้ว ✓"; }
                catch (Exception ex) { Fmo.Log("คัดลอกไม่ได้: " + ex.Message, LogLevel.ERR); }
            };
            DockPanel.SetDock(refresh, Dock.Right); DockPanel.SetDock(copy, Dock.Right);
            head.Children.Add(refresh); head.Children.Add(copy);
            var titles = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Tag = "drag" };
            titles.Children.Add(new TextBlock { Text = "ข้อมูลเครื่อง", FontFamily = Theme.Font, FontSize = 28, FontWeight = FontWeights.SemiBold, Tag = "drag" });
            _sub = new TextBlock { Text = "ดูอย่างเดียว · ไม่แสดงชื่อเครื่อง / ผู้ใช้ / IP — แคปหน้าจอส่งในกลุ่มได้", Foreground = Theme.Muted, FontSize = 12.5, Margin = new Thickness(0, 2, 0, 0), Tag = "drag", TextTrimming = TextTrimming.CharacterEllipsis };
            titles.Children.Add(_sub);
            head.Children.Add(titles);
            DockPanel.SetDock(head, Dock.Top); Children.Add(head);

            // ---- ค่าสด + กราฟ 60 วินาที
            var tiles = new UniformGrid { Columns = 5, Rows = 1, Margin = new Thickness(0, 0, 0, 14) };
            foreach (var (key, label, icon, tint, max) in new[]
            {
                ("cpu", "CPU", "", Color.FromRgb(0x64, 0xD2, 0xFF), 100.0), ("ram", "RAM", "", Color.FromRgb(0xBF, 0x5A, 0xF2), 100.0),
                ("gpu", "GPU", "", Color.FromRgb(0x30, 0xD1, 0x58), 100.0), ("temp", "อุณหภูมิ GPU", "", Color.FromRgb(0xFF, 0x9F, 0x0A), 110.0), ("vram", "VRAM", "", Color.FromRgb(0xFF, 0x45, 0x3A), 100.0),
            })
                tiles.Children.Add(Tile(key, label, icon, tint, max));
            DockPanel.SetDock(tiles, Dock.Top); Children.Add(tiles);

            // ---- เนื้อหา: คอขวด (เต็มกว้าง) · อะไรกินเครื่องตอนนี้ · การ์ดสเปก 2 คอลัมน์
            var cols = new Grid();
            cols.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            cols.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            _colA.Margin = new Thickness(0, 0, 7, 0); _colB.Margin = new Thickness(7, 0, 0, 0);
            Grid.SetColumn(_colB, 1);
            cols.Children.Add(_colA); cols.Children.Add(_colB);
            var body = new StackPanel();
            body.Children.Add(_wide);
            body.Children.Add(ProcCard());
            body.Children.Add(cols);
            Children.Add(new ScrollViewer { Content = body, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Padding = new Thickness(0, 0, 6, 0) });

            _timer = new DispatcherTimer(TimeSpan.FromSeconds(1), DispatcherPriority.Background, (s, e) => Tick(), Dispatcher);
            _timer.Stop();
        }

        // ================================================================ ชิ้นส่วน UI
        private UIElement Tile(string key, string label, string icon, Color tint, double max)
        {
            var sp = new StackPanel();
            var top = new StackPanel { Orientation = Orientation.Horizontal };
            top.Children.Add(new Border { Width = 24, Height = 24, CornerRadius = new CornerRadius(8), Background = new SolidColorBrush(Color.FromArgb(0x40, tint.R, tint.G, tint.B)), Child = Glass.Icon(icon, 12, new SolidColorBrush(tint)) });
            top.Children.Add(new TextBlock { Text = label, Foreground = Theme.Muted, FontSize = 12, FontWeight = FontWeights.SemiBold, Margin = new Thickness(8, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis });
            sp.Children.Add(top);
            var big = new TextBlock { Text = "-", FontFamily = Theme.Font, FontSize = 24, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 8, 0, 0), TextTrimming = TextTrimming.CharacterEllipsis };
            var small = new TextBlock { Text = "", Foreground = Theme.Muted, FontSize = 11.5, TextTrimming = TextTrimming.CharacterEllipsis };
            sp.Children.Add(big); sp.Children.Add(small);
            // กราฟเส้น 60 วินาที (ใช้ Canvas ขนาดคงที่ + Stretch ให้กว้างเต็มการ์ด)
            var line = new Polyline { Stroke = new SolidColorBrush(tint), StrokeThickness = 1.6, Stretch = Stretch.None, StrokeLineJoin = PenLineJoin.Round };
            var vb = new Viewbox { Stretch = Stretch.Fill, Height = 26, Margin = new Thickness(0, 8, 0, 0), Child = new Canvas { Width = HistLen - 1, Height = 100, Children = { line } } };
            sp.Children.Add(vb);
            _live[key] = (big, small, line, new Queue<double>(), max);
            return Glass.Surface(sp, new Thickness(key == "cpu" ? 0 : 5, 0, key == "vram" ? 0 : 5, 0), new Thickness(14, 12, 14, 10), 18, shadow: true, fill: 0x0C);
        }

        private UIElement ProcCard()
        {
            var sp = new StackPanel();
            var top = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 8) };
            top.Children.Add(Glass.Icon("", 14, Theme.Accent));
            top.Children.Add(new TextBlock { Text = "ตอนนี้อะไรกินเครื่อง", FontSize = 15, FontWeight = FontWeights.SemiBold, Margin = new Thickness(10, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center });
            top.Children.Add(new TextBlock { Text = "  ·  อัปเดตทุก 2 วินาที (รวมทุก process ชื่อเดียวกัน)", Foreground = Theme.Muted, FontSize = 11.5, VerticalAlignment = VerticalAlignment.Center });
            sp.Children.Add(top);
            sp.Children.Add(ProcRow("โปรแกรม", "CPU", "RAM", "GPU", true));
            sp.Children.Add(_procBody);
            _procBody.Children.Add(new TextBlock { Text = "กำลังวัด...", Foreground = Theme.Muted, FontSize = 12.5 });
            return Glass.Surface(sp, new Thickness(0, 0, 0, 14), new Thickness(18, 14, 18, 10), 20, shadow: true, fill: 0x0C);
        }

        private static UIElement ProcRow(string name, string cpu, string ram, string gpu, bool header, Brush cpuColor = null)
        {
            var g = new Grid { Margin = new Thickness(0, 0, 0, 4) };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            foreach (var w in new[] { 80, 100, 80 }) g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(w) });
            var vals = new[] { name, cpu, ram, gpu };
            for (int i = 0; i < 4; i++)
            {
                var t = new TextBlock
                {
                    Text = vals[i], FontSize = header ? 11.5 : 12.5, Foreground = header ? Theme.Muted : i == 1 && cpuColor != null ? cpuColor : Theme.Text,
                    FontWeight = header ? FontWeights.SemiBold : i == 0 ? FontWeights.SemiBold : FontWeights.Normal,
                    TextTrimming = TextTrimming.CharacterEllipsis, HorizontalAlignment = i == 0 ? HorizontalAlignment.Left : HorizontalAlignment.Right
                };
                Grid.SetColumn(t, i); g.Children.Add(t);
            }
            return g;
        }

        private static Brush LevelBrush(string lv) => lv == "BAD" ? Theme.High : lv == "WARN" ? Theme.Medium : lv == "OK" ? Theme.Low : Theme.Text;

        private UIElement Card(SysInfo.Section s, bool wide = false)
        {
            var sp = new StackPanel();
            var top = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 10) };
            top.Children.Add(Glass.Icon(s.Icon, 14, Theme.Accent));
            top.Children.Add(new TextBlock { Text = s.Title, FontSize = 15, FontWeight = FontWeights.SemiBold, Margin = new Thickness(10, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center });
            sp.Children.Add(top);
            foreach (var i in s.Items)
            {
                var g = new Grid { Margin = new Thickness(0, 0, 0, i.Score >= 0 ? 9 : 6) };
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(wide ? 120 : 140) });
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                var l = new TextBlock { Text = i.Label, Foreground = Theme.Muted, FontSize = 12.5, TextTrimming = TextTrimming.CharacterEllipsis, ToolTip = i.Label, VerticalAlignment = VerticalAlignment.Top };
                UIElement valueEl;
                if (i.Score >= 0)
                {
                    // แถบคะแนน 0-100 + คำอธิบาย
                    var vs = new StackPanel();
                    var bar = new Grid { Height = 8, Margin = new Thickness(0, 4, 0, 4) };
                    bar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Math.Max(0.01, i.Score), GridUnitType.Star) });
                    bar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Math.Max(0.01, 100 - i.Score), GridUnitType.Star) });
                    var track = new Border { CornerRadius = new CornerRadius(4), Background = new SolidColorBrush(Color.FromArgb(0x22, 255, 255, 255)) };
                    Grid.SetColumnSpan(track, 2);
                    var fill = new Border { CornerRadius = new CornerRadius(4), Background = LevelBrush(i.Level) };
                    bar.Children.Add(track); bar.Children.Add(fill);
                    vs.Children.Add(bar);
                    vs.Children.Add(new TextBlock { Text = i.Value, FontSize = 12, TextWrapping = TextWrapping.Wrap, Foreground = Theme.Text });
                    valueEl = vs;
                }
                else valueEl = new TextBlock { Text = i.Value, FontSize = 12.5, TextWrapping = TextWrapping.Wrap, FontWeight = FontWeights.SemiBold, Foreground = LevelBrush(i.Level) };
                Grid.SetColumn(valueEl, 1);
                g.Children.Add(l); g.Children.Add(valueEl);
                sp.Children.Add(g);
            }
            return Glass.Surface(sp, new Thickness(0, 0, 0, 14), new Thickness(18, 16, 18, 12), 20, shadow: true, fill: 0x0C);
        }

        // ================================================================ เปิด / ปิดหน้า
        /// <summary>เรียกเมื่อเปิดหน้า: เริ่มค่าสด + โหลดสเปก (ครั้งแรก)</summary>
        public void ShowPage()
        {
            if (_sampler == null) { try { _sampler = new Sampler(0); _sampler.Start(); } catch { _sampler = null; } }
            _timer.Start();
            if (_data == null) Load();
        }

        /// <summary>เรียกเมื่อออกจากหน้า: หยุดเก็บค่าสด (ไม่กิน CPU ตอนไม่ได้ดู)</summary>
        public void HidePage()
        {
            _timer.Stop();
            if (_sampler != null) { var s = _sampler; _sampler = null; Task.Run(() => { try { s.Stop(); s.Dispose(); } catch { } }); }
        }

        private void Load()
        {
            if (_loading) return;
            _loading = true;
            _sub.Text = "กำลังอ่านข้อมูลเครื่อง (สุขภาพดิสก์ / PCIe / driver ใช้เวลาสักครู่)...";
            Task.Run(() => SysInfo.Collect()).ContinueWith(t => Dispatcher.BeginInvoke(new Action(() => OnCollected(t))));
        }

        private void OnCollected(Task<List<SysInfo.Section>> t)
        {
            _loading = false;
            if (t.IsFaulted) { _sub.Text = "อ่านข้อมูลไม่ได้: " + Engine.Unwrap(t.Exception).Message; return; }
            _data = t.Result;
            _wide.Children.Clear(); _colA.Children.Clear(); _colB.Children.Clear();
            int a = 0, b = 0;
            foreach (var s in _data)
            {
                if (s.Items.Any(x => x.Score >= 0)) { _wide.Children.Add(Card(s, wide: true)); continue; }   // คอขวด: เต็มความกว้าง
                int h = s.Items.Count + 2;   // ความสูงโดยประมาณ (หัวการ์ด + แถว)
                if (a <= b) { _colA.Children.Add(Card(s)); a += h; } else { _colB.Children.Add(Card(s)); b += h; }
            }
            _sub.Text = $"ดูอย่างเดียว · อ่านเมื่อ {DateTime.Now:HH:mm} · ไม่แสดงชื่อเครื่อง / ผู้ใช้ / IP — แคปหน้าจอส่งในกลุ่มได้";
        }

        // ================================================================ ค่าสด
        private static string V(double v, string unit, string fmt = "0") => v < 0 ? "-" : v.ToString(fmt, Fmo.IC) + unit;

        private void Tick()
        {
            var x = _sampler?.Latest;
            if (x != null)
            {
                Set("cpu", x.CpuUtil, V(x.CpuUtil, "%"), x.CpuPerf > 0 ? $"ความเร็ว {x.CpuPerf:0}% ของ base" : "", x.CpuUtil >= 95 ? Theme.Medium : null);
                Set("gpu", x.GpuUtil, V(x.GpuUtil, "%"), x.GpuClockMHz > 0 ? $"{x.GpuClockMHz:0} MHz" + (x.GpuPowerW > 0 ? $" · {x.GpuPowerW:0} W" : "") : "", null);
                Set("temp", x.GpuHotspotC >= 0 ? x.GpuHotspotC : x.GpuTempC, V(x.GpuTempC, "°C"),
                    x.GpuHotspotC >= 0 ? $"hotspot {x.GpuHotspotC:0}°C" + (x.GpuFanPct >= 0 ? $" · พัดลม {x.GpuFanPct:0}%" : "") : x.GpuTempC < 0 ? "อ่านไม่ได้" : "",
                    x.GpuHotspotC >= 105 || x.GpuTempC >= 90 ? Theme.High : x.GpuHotspotC >= 95 || x.GpuTempC >= 85 ? Theme.Medium : null);
                double pct = x.VramTotalMB > 0 && x.VramUsedMB > 0 ? x.VramUsedMB / x.VramTotalMB * 100 : -1;
                Set("vram", pct, x.VramUsedMB < 0 ? "-" : $"{x.VramUsedMB / 1024:0.0} GB", x.VramTotalMB > 0 ? $"จาก {x.VramTotalMB / 1024:0.#} GB ({pct:0}%)" : "", pct >= 95 ? Theme.High : pct >= 85 ? Theme.Medium : null);
            }
            try
            {
                var m = new MEMORYSTATUSEX { dwLength = (uint)Marshal.SizeOf(typeof(MEMORYSTATUSEX)) };
                if (GlobalMemoryStatusEx(ref m))
                {
                    double used = (m.ullTotalPhys - m.ullAvailPhys) / 1073741824.0, total = m.ullTotalPhys / 1073741824.0;
                    Set("ram", m.dwMemoryLoad, $"{used:0.0} GB", $"จาก {total:0} GB ({m.dwMemoryLoad}%)", m.dwMemoryLoad >= 90 ? Theme.High : m.dwMemoryLoad >= 80 ? Theme.Medium : null);
                }
            }
            catch { }
            if (++_tick % 2 == 0 && !_procBusy) UpdateProcs(x?.GpuByPid);
        }

        private void Set(string key, double value, string big, string small, Brush color)
        {
            if (!_live.TryGetValue(key, out var t)) return;
            t.big.Text = big; t.small.Text = small;
            t.big.Foreground = color ?? Theme.Text;
            if (value < 0) return;
            t.hist.Enqueue(Math.Min(t.max, value));
            while (t.hist.Count > HistLen) t.hist.Dequeue();
            var pts = new PointCollection();
            int i = HistLen - t.hist.Count;
            foreach (var v in t.hist) pts.Add(new Point(i++, 100 - v / t.max * 100));
            t.line.Points = pts;
        }

        /// <summary>top 5 ตาม CPU (รวม process ชื่อเดียวกัน เช่น chrome หลายตัว) — คำนวณใน background</summary>
        private void UpdateProcs(Dictionary<int, double> gpuByPid)
        {
            _procBusy = true;
            var prev = _procPrev; var prevAt = _procAt;
            Task.Run(() =>
            {
                var now = DateTime.UtcNow;
                var cur = new Dictionary<int, (string name, TimeSpan cpu)>();
                var agg = new Dictionary<string, (double cpu, double ram, double gpu, int n)>(StringComparer.OrdinalIgnoreCase);
                double el = prevAt == default ? 0 : (now - prevAt).TotalMilliseconds;
                foreach (var p in Process.GetProcesses())
                {
                    using (p)
                    {
                        try
                        {
                            if (p.Id == 0 || p.Id == 4) continue;   // Idle / System
                            string n = p.ProcessName; var t = p.TotalProcessorTime; long ws = p.WorkingSet64;
                            cur[p.Id] = (n, t);
                            double c = el > 0 && prev.TryGetValue(p.Id, out var pv) && pv.name == n ? Math.Max(0, (t - pv.cpu).TotalMilliseconds / (el * Environment.ProcessorCount) * 100) : 0;
                            double g = gpuByPid != null && gpuByPid.TryGetValue(p.Id, out double gg) ? gg : 0;
                            agg.TryGetValue(n, out var a);
                            agg[n] = (a.cpu + c, a.ram + ws / 1048576.0, a.gpu + g, a.n + 1);
                        }
                        catch { }
                    }
                }
                var top = agg.OrderByDescending(kv => kv.Value.cpu + kv.Value.gpu * 0.5).ThenByDescending(kv => kv.Value.ram).Take(6).ToList();
                return (cur, now, top, first: el <= 0);
            }).ContinueWith(t => Dispatcher.BeginInvoke(new Action(() =>
            {
                _procBusy = false;
                if (t.IsFaulted) return;
                var r = t.Result;
                _procPrev = r.cur; _procAt = r.now;
                if (r.first) return;   // รอบแรกยังไม่มีค่า CPU (ต้องมี 2 จุดเวลา)
                _procBody.Children.Clear();
                foreach (var kv in r.top)
                {
                    var v = kv.Value;
                    string name = kv.Key + (v.n > 1 ? $" ×{v.n}" : "");
                    _procBody.Children.Add(ProcRow(name, $"{v.cpu:0.0}%", v.ram >= 1024 ? $"{v.ram / 1024:0.0} GB" : $"{v.ram:0} MB", v.gpu >= 0.5 ? $"{Math.Min(100, v.gpu):0}%" : "-", false,
                        v.cpu >= 25 ? Theme.High : v.cpu >= 10 ? Theme.Medium : null));
                }
            })));
        }
    }
}
