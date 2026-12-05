using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Threading;
using FrameX.Core;
using FrameX.Tweaks;

namespace FrameX.Ui
{
    /// <summary>
    /// วาด crosshair เป็นพิกเซลจริงของจอ (หักสเกล DPI ออก + ปิด anti-alias) ให้เส้น 1px คมเสมอ
    /// จุดกลาง = กึ่งกลางของตัวมันเอง · วาดใหม่เฉพาะตอนค่าเปลี่ยน (OnRender ไม่ถูกเรียกซ้ำเอง)
    /// </summary>
    public sealed class CrosshairView : FrameworkElement
    {
        private CrosshairStyle _s;
        private List<CrosshairGeometry.Piece> _pieces = new List<CrosshairGeometry.Piece>();
        private int _zoom = 1;

        public CrosshairView()
        {
            RenderOptions.SetEdgeMode(this, EdgeMode.Aliased);
            SnapsToDevicePixels = true; IsHitTestVisible = false; Focusable = false;
        }

        public void Set(CrosshairStyle s)
        {
            _s = s;
            _pieces = s == null ? new List<CrosshairGeometry.Piece>() : CrosshairGeometry.Build(s);
            InvalidateVisual();
        }

        /// <summary>ขยายแบบพิกเซลเต็ม (ใช้ในหน้าตั้งค่า)</summary>
        public int Zoom { get => _zoom; set { _zoom = Math.Max(1, value); InvalidateVisual(); } }

        /// <summary>ระยะไกลสุดจากจุดกลาง (พิกเซลจอ)</summary>
        public int Extent => CrosshairGeometry.Extent(_pieces);

        protected override void OnDpiChanged(DpiScale oldDpi, DpiScale newDpi) { base.OnDpiChanged(oldDpi, newDpi); InvalidateVisual(); }

        protected override void OnRender(DrawingContext dc)
        {
            if (_s == null || _pieces.Count == 0) return;
            var dpi = VisualTreeHelper.GetDpi(this);
            double sx = dpi.DpiScaleX > 0 ? dpi.DpiScaleX : 1, sy = dpi.DpiScaleY > 0 ? dpi.DpiScaleY : 1;
            int cx = (int)Math.Round(ActualWidth * sx) / 2, cy = (int)Math.Round(ActualHeight * sy) / 2;
            Color col;
            try { col = (Color)ColorConverter.ConvertFromString(_s.Hex); } catch { col = Colors.White; }
            var brushes = new Dictionary<int, Brush>();
            dc.PushTransform(new ScaleTransform(1 / sx, 1 / sy));   // 1 หน่วย = 1 พิกเซลจอ
            foreach (var p in _pieces)
            {
                int key = (p.Outline ? 256 : 0) + p.Alpha;
                if (!brushes.TryGetValue(key, out var br))
                {
                    br = new SolidColorBrush(p.Outline ? Color.FromArgb(p.Alpha, 0, 0, 0) : Color.FromArgb(p.Alpha, col.R, col.G, col.B));
                    br.Freeze(); brushes[key] = br;
                }
                dc.DrawRectangle(br, null, new Rect(cx + p.X * _zoom, cy + p.Y * _zoom, p.W * _zoom, p.H * _zoom));
            }
            dc.Pop();
        }
    }

    /// <summary>
    /// crosshair กลางจอระหว่างเล่น — หน้าต่าง Windows ธรรมดาแบบเดียวกับ OverlayWindow / InputOverlayWindow:
    /// topmost + คลิกทะลุ + ไม่รับโฟกัส · ไม่ inject เข้าเกม · เห็นเฉพาะ Windowed / Borderless
    /// ขึ้นเฉพาะตอนมี process เกม FiveM และหน้าต่างเกมอยู่หน้าสุด · วางกลางพื้นที่ภาพของหน้าต่างเกม (Borderless = กลางจอที่เกมอยู่)
    /// ตำแหน่ง/ขนาดตั้งเป็นพิกเซลจริงด้วย SetWindowPos (ไม่ผ่านหน่วย DIP ของ WPF ที่ปัดเศษไม่ตรงพิกเซล)
    /// </summary>
    public sealed class CrosshairWindow : Window
    {
        [DllImport("user32.dll")] private static extern int GetWindowLong(IntPtr h, int i);
        [DllImport("user32.dll")] private static extern int SetWindowLong(IntPtr h, int i, int v);
        [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
        [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint flags);
        [DllImport("user32.dll")] private static extern bool GetClientRect(IntPtr h, out RECT r);
        [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr h, out RECT r);
        [DllImport("user32.dll")] private static extern bool ClientToScreen(IntPtr h, ref POINT p);
        [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr h);
        [DllImport("user32.dll")] private static extern IntPtr MonitorFromWindow(IntPtr h, uint flags);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern bool GetMonitorInfo(IntPtr mon, ref MONITORINFO mi);
        private delegate void WinEventFn(IntPtr hook, uint ev, IntPtr hwnd, int obj, int child, uint thread, uint time);
        [DllImport("user32.dll")] private static extern IntPtr SetWinEventHook(uint min, uint max, IntPtr mod, WinEventFn fn, uint pid, uint tid, uint flags);
        [DllImport("user32.dll")] private static extern bool UnhookWinEvent(IntPtr hook);
        [StructLayout(LayoutKind.Sequential)] private struct RECT { public int Left, Top, Right, Bottom; }
        [StructLayout(LayoutKind.Sequential)] private struct POINT { public int X, Y; }
        [StructLayout(LayoutKind.Sequential)] private struct MONITORINFO { public int cbSize; public RECT rcMonitor, rcWork; public uint dwFlags; }
        private const int GWL_EXSTYLE = -20, WS_EX_TRANSPARENT = 0x20, WS_EX_TOOLWINDOW = 0x80, WS_EX_NOACTIVATE = 0x08000000, WS_EX_LAYERED = 0x80000;
        private const uint EVENT_SYSTEM_FOREGROUND = 3, WINEVENT_OUTOFCONTEXT = 0, MONITOR_DEFAULTTOPRIMARY = 1, MONITOR_DEFAULTTONEAREST = 2;
        private const uint SWP_NOSIZE = 0x1, SWP_NOMOVE = 0x2, SWP_NOACTIVATE = 0x10, SWP_NOOWNERZORDER = 0x200;
        private static readonly IntPtr HWND_TOPMOST = new IntPtr(-1);

        private readonly CrosshairView _view = new CrosshairView();
        private readonly DispatcherTimer _tick = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        private readonly HashSet<uint> _gamePids = new HashSet<uint>();
        private WinEventFn _fgProc; private IntPtr _fgHook, _hwnd, _game;
        private bool _shown;

        public CrosshairWindow(CrosshairStyle s)
        {
            WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = Brushes.Transparent;
            Topmost = true; ShowInTaskbar = false; ShowActivated = false; Focusable = false; IsHitTestVisible = false;
            ResizeMode = ResizeMode.NoResize; SizeToContent = SizeToContent.Manual; Width = 32; Height = 32; Left = 0; Top = 0;
            Title = "FrameX Crosshair";
            Content = _view;
            _view.Set(s);
            SourceInitialized += (o, e) =>
            {
                _hwnd = new WindowInteropHelper(this).Handle;
                SetWindowLong(_hwnd, GWL_EXSTYLE, GetWindowLong(_hwnd, GWL_EXSTYLE) | WS_EX_TRANSPARENT | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE | WS_EX_LAYERED);
            };
            // ย้ายไปจอที่สเกลต่างกัน: WPF ปรับขนาดหน้าต่างตามสเกลให้เอง → วางใหม่ตามพิกเซลจริงหลัง WPF ทำเสร็จ
            DpiChanged += (o, e) => Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(Place));
            _tick.Tick += (o, e) => CheckGame();
            Closed += (o, e) => Stop();
            Opacity = 0;   // ซ่อนจนกว่าจะเจอเกม
        }

        public void Begin()
        {
            Show();
            _fgProc = (h, ev, hwnd, obj, child, th, t) => { try { UpdateForeground(hwnd); } catch { } };
            _fgHook = SetWinEventHook(EVENT_SYSTEM_FOREGROUND, EVENT_SYSTEM_FOREGROUND, IntPtr.Zero, _fgProc, 0, 0, WINEVENT_OUTOFCONTEXT);
            _tick.Start();
            CheckGame();
        }

        private void Stop()
        {
            _tick.Stop();
            if (_fgHook != IntPtr.Zero) { UnhookWinEvent(_fgHook); _fgHook = IntPtr.Zero; }
        }

        /// <summary>ใช้ค่าตั้งใหม่ทันที (จากหน้าตั้งค่า)</summary>
        public void Apply(CrosshairStyle s)
        {
            _view.Set(s);
            if (_shown) Place();
        }

        private bool IsGame(IntPtr hwnd)
        {
            if (hwnd == IntPtr.Zero || _gamePids.Count == 0) return false;
            GetWindowThreadProcessId(hwnd, out uint pid);
            return _gamePids.Contains(pid);
        }

        private void UpdateForeground(IntPtr fg)
        {
            bool g = IsGame(fg);
            if (g) _game = fg;
            Refresh(g);
        }

        private void CheckGame()
        {
            try
            {
                var procs = FiveM.GameProcesses();
                _gamePids.Clear();
                foreach (var p in procs) { try { _gamePids.Add((uint)p.Id); } catch { } p.Dispose(); }
                if (_gamePids.Count == 0) _game = IntPtr.Zero;
                UpdateForeground(GetForegroundWindow());
            }
            catch { }
        }

        private void Refresh(bool gameForeground)
        {
            bool show = _gamePids.Count > 0 && gameForeground;
            if (show) Place();   // เกมสลับ Windowed ↔ Borderless / ย้ายจอ: ตามไปกลางจอใหม่ (เช็กทุกวินาที)
            if (show == _shown) return;
            _shown = show;
            Opacity = show ? 1 : 0;
            if (show && _hwnd != IntPtr.Zero) SetWindowPos(_hwnd, HWND_TOPMOST, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE | SWP_NOOWNERZORDER);
        }

        /// <summary>จุดกลางของภาพเกม (พิกเซลจอ): กลางพื้นที่ client ของหน้าต่างเกม · ใช้ไม่ได้ = กลางจอที่หน้าต่างเกมอยู่</summary>
        private static bool Center(IntPtr game, out int cx, out int cy)
        {
            if (game != IntPtr.Zero && !IsIconic(game) && GetClientRect(game, out RECT r) && r.Right >= 320 && r.Bottom >= 240)
            {
                var p = new POINT();
                if (ClientToScreen(game, ref p)) { cx = p.X + r.Right / 2; cy = p.Y + r.Bottom / 2; return true; }
            }
            var mon = MonitorFromWindow(game, game == IntPtr.Zero ? MONITOR_DEFAULTTOPRIMARY : MONITOR_DEFAULTTONEAREST);
            var mi = new MONITORINFO { cbSize = Marshal.SizeOf(typeof(MONITORINFO)) };
            if (mon != IntPtr.Zero && GetMonitorInfo(mon, ref mi))
            {
                cx = mi.rcMonitor.Left + (mi.rcMonitor.Right - mi.rcMonitor.Left) / 2;
                cy = mi.rcMonitor.Top + (mi.rcMonitor.Bottom - mi.rcMonitor.Top) / 2;
                return true;
            }
            cx = cy = 0; return false;
        }

        private void Place()
        {
            if (_hwnd == IntPtr.Zero || !Center(_game, out int cx, out int cy)) return;
            int half = _view.Extent + 2, n = half * 2;   // เลขคู่: จุดกลางหน้าต่างตรงเส้นแบ่งพิกเซลพอดี
            int x = cx - half, y = cy - half;
            // เทียบกับตำแหน่งจริงทุกครั้ง (ถูกเลื่อน/ปรับขนาดจากภายนอก เช่นเปลี่ยนจอ = แก้กลับเอง) — ตรงอยู่แล้วไม่ต้องย้าย
            if (GetWindowRect(_hwnd, out RECT w) && w.Left == x && w.Top == y && w.Right - w.Left == n && w.Bottom - w.Top == n) return;
            SetWindowPos(_hwnd, HWND_TOPMOST, x, y, n, n, SWP_NOACTIVATE | SWP_NOOWNERZORDER);
        }
    }

    /// <summary>หน้าต่างตั้งค่า crosshair แบบหน้า crosshair ของ Valorant — มีผลทันที (บันทึกเองหลังหยุดปรับครู่หนึ่ง)</summary>
    public sealed class CrosshairDialog : Window
    {
        private readonly CrosshairConfig _cfg;
        private readonly Action _enabledChanged;
        private readonly CrosshairView _preview = new CrosshairView { HorizontalAlignment = HorizontalAlignment.Stretch, VerticalAlignment = VerticalAlignment.Stretch };
        private readonly ComboBox _profiles = new ComboBox { MinWidth = 180 };
        private readonly StackPanel _settings = new StackPanel { Margin = new Thickness(4, 0, 12, 8) };
        private readonly TextBlock _status = new TextBlock { Foreground = Theme.Muted, FontSize = 12.5, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center };
        private readonly CheckBox _enable = new CheckBox { VerticalAlignment = VerticalAlignment.Center };
        private readonly Border _stage = new Border { Height = 220, CornerRadius = new CornerRadius(14), ClipToBounds = true, UseLayoutRounding = true, BorderThickness = new Thickness(1) };
        private bool _loading;

        private static readonly (string label, Brush bg)[] Stages =
        {
            ("มืด", Frozen(new SolidColorBrush(Color.FromRgb(0x16, 0x18, 0x1F)))),
            ("เทา", Frozen(new SolidColorBrush(Color.FromRgb(0x77, 0x7C, 0x86)))),
            ("สว่าง", Frozen(new LinearGradientBrush(Color.FromRgb(0xBF, 0xDA, 0xF2), Color.FromRgb(0xE6, 0xD9, 0xBE), 90))),
        };

        private static Brush Frozen(Brush b) { b.Freeze(); return b; }

        private CrosshairStyle Cur => _cfg.Current;

        public CrosshairDialog(Window owner, CrosshairConfig cfg, Action enabledChanged)
        {
            _cfg = cfg; _enabledChanged = enabledChanged;
            Dlg.Setup(this, owner, "Crosshair", Math.Min(1000, SystemParameters.WorkArea.Width), Math.Min(800, SystemParameters.WorkArea.Height));
            Resources.MergedDictionaries.Add(SliderStyle());
            UseLayoutRounding = true;   // ตัวอย่าง crosshair ต้องเริ่มตรงพิกเซลพอดี ไม่งั้นเส้น 1px เบลอ
            var dp = new DockPanel { Margin = new Thickness(22, 4, 22, 20) };

            // ---- หัว: ชื่อ + สวิตช์เปิด/ปิด
            var top = new DockPanel();
            _enable.Content = new TextBlock { Text = "แสดงระหว่างเล่น", FontSize = 13.5, FontWeight = FontWeights.SemiBold };
            _enable.IsChecked = cfg.Enabled;
            AutomationProperties.SetName(_enable, "แสดง crosshair ระหว่างเล่น");
            _enable.Click += (o, e) =>
            {
                string msg = CrosshairHost.SetEnabled(_enable.IsChecked == true);
                Say(msg, true);
                _enabledChanged?.Invoke();
            };
            _enable.Margin = new Thickness(16, 6, 0, 0); _enable.VerticalAlignment = VerticalAlignment.Top;
            DockPanel.SetDock(_enable, Dock.Right); top.Children.Add(_enable);
            top.Children.Add(Dlg.Header("Crosshair กลางจอ", "เป้ากลางจอระหว่างเล่น FiveM ตั้งค่าแบบหน้า crosshair ของ Valorant · เป็นหน้าต่างบนจอ ไม่แตะไฟล์เกม · ปรับแล้วมีผลทันที"));
            DockPanel.SetDock(top, Dock.Top); dp.Children.Add(top);

            // ---- ล่าง: ข้อความสถานะ + ปิด
            var bottom = new DockPanel { Margin = new Thickness(0, 12, 0, 0) };
            var close = new Button { Content = "ปิด", MinWidth = 90, IsCancel = true };
            close.Click += (o, e) => Close();
            DockPanel.SetDock(close, Dock.Right); bottom.Children.Add(close);
            _status.Margin = new Thickness(2, 0, 12, 0);
            bottom.Children.Add(_status);
            DockPanel.SetDock(bottom, Dock.Bottom); dp.Children.Add(bottom);

            // ---- เนื้อหา: ซ้าย = ตัวอย่าง / โพรไฟล์ / โค้ด · ขวา = ค่าตั้ง
            var body = new Grid();
            body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(360) });
            body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            var left = new StackPanel { Margin = new Thickness(0, 0, 18, 0) };
            left.Children.Add(PreviewCard());
            left.Children.Add(ProfileCard());
            left.Children.Add(ShareCard());
            left.Children.Add(NotesCard());
            var leftScroll = new ScrollViewer { Content = left, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
            Grid.SetColumn(leftScroll, 0); body.Children.Add(leftScroll);
            var right = new ScrollViewer { Content = _settings, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
            Grid.SetColumn(right, 1); body.Children.Add(right);
            dp.Children.Add(body);

            Glass.Chrome(this, dp, Title, resizable: true);
            RefreshProfiles();
            Rebuild();
        }

        /// <summary>สวิตช์ในการ์ดหน้าเครื่องมือเปลี่ยน ขณะหน้าต่างนี้เปิดอยู่</summary>
        public void SyncEnabled() { _enable.IsChecked = _cfg.Enabled; }

        private void Say(string text, bool ok = true)
        {
            _status.Text = text ?? "";
            _status.Foreground = ok ? Theme.Muted : Theme.High;
        }

        private void Changed()
        {
            if (_loading) return;
            _preview.Set(Cur);
            CrosshairHost.Changed();
        }

        // ================================================================ การ์ดฝั่งซ้าย
        private static Border Card(UIElement child, double top = 0)
        {
            var c = Glass.Card(child, new Thickness(0, top, 0, 12), 16, 0x0C);
            c.Padding = new Thickness(14, 12, 14, 12);
            return c;
        }

        private static TextBlock CardTitle(string t) => new TextBlock { Text = t, FontSize = 14, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 8) };

        private static TextBlock Muted(string t, double top = 4) => new TextBlock { Text = t, Foreground = Theme.Muted, FontSize = 12, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, top, 0, 0) };

        private static Button SmallButton(string text, Action click, bool accent = false)
        {
            var b = new Button { Content = text, Padding = new Thickness(12, 5, 12, 5), Margin = new Thickness(0, 0, 6, 6), FontSize = 12.5 };
            if (accent) b.Style = (Style)Theme.Dict["AccentButton"];
            b.Click += (o, e) => click();
            return b;
        }

        private UIElement PreviewCard()
        {
            var sp = new StackPanel();
            sp.Children.Add(CardTitle("ตัวอย่าง"));
            _stage.Background = Stages[0].bg; _stage.BorderBrush = Glass.Rim(0x60, 0x20);
            _stage.Child = _preview;
            sp.Children.Add(_stage);
            var row = new WrapPanel { Margin = new Thickness(0, 8, 0, 0) };
            foreach (var (label, bg) in Stages)
            {
                var rb = Pill(label, "xh_stage", bg == Stages[0].bg);
                rb.Checked += (o, e) => _stage.Background = bg;
                row.Children.Add(rb);
            }
            row.Children.Add(new Border { Width = 10 });
            foreach (int z in new[] { 1, 2, 4 })
            {
                var rb = Pill(z + "x", "xh_zoom", z == 1);
                rb.Checked += (o, e) => _preview.Zoom = z;
                AutomationProperties.SetName(rb, "ซูมตัวอย่าง " + z + " เท่า");
                row.Children.Add(rb);
            }
            sp.Children.Add(row);
            sp.Children.Add(Muted("1x = ขนาดจริงบนจอนี้ · 2x / 4x ขยายให้ดูพิกเซลชัด ๆ"));
            return Card(sp);
        }

        private static RadioButton Pill(string label, string group, bool on)
        {
            var rb = new RadioButton { Content = label, GroupName = group, IsChecked = on, Margin = new Thickness(0, 0, 2, 2), FontSize = 12.5 };
            if (Theme.Dict.Contains("Tab")) rb.Style = (Style)Theme.Dict["Tab"];
            return rb;
        }

        private UIElement ProfileCard()
        {
            var sp = new StackPanel();
            sp.Children.Add(CardTitle("โพรไฟล์ (เลือก = ใช้แบบนี้)"));
            AutomationProperties.SetName(_profiles, "โพรไฟล์ crosshair");
            _profiles.SelectionChanged += (o, e) =>
            {
                if (_loading || _profiles.SelectedIndex < 0) return;
                _cfg.Active = _profiles.SelectedIndex;
                Rebuild();
                CrosshairHost.Changed();
                Say($"ใช้โพรไฟล์ '{Cur.Name}'");
            };
            sp.Children.Add(_profiles);
            var row = new WrapPanel { Margin = new Thickness(0, 8, 0, 0) };
            row.Children.Add(SmallButton("ใหม่", NewProfile));
            row.Children.Add(SmallButton("ทำสำเนา", DuplicateProfile));
            row.Children.Add(SmallButton("เปลี่ยนชื่อ…", RenameProfile));
            row.Children.Add(SmallButton("ลบ", DeleteProfile));
            sp.Children.Add(row);
            return Card(sp);
        }

        private UIElement ShareCard()
        {
            var sp = new StackPanel();
            sp.Children.Add(CardTitle("โค้ดแชร์"));
            var row = new WrapPanel();
            row.Children.Add(SmallButton("คัดลอกโค้ด", CopyCode));
            row.Children.Add(SmallButton("นำเข้าโค้ด…", ImportCode, accent: true));
            sp.Children.Add(row);
            sp.Children.Add(Muted("นำเข้าได้ทั้งโค้ดของ FrameX (FXC1-…) และโค้ด crosshair ของ Valorant (0;P;… จาก Settings > Crosshair > Export) — ได้เป็นโพรไฟล์ใหม่ ไม่ทับของเดิม", 2));
            return Card(sp);
        }

        private UIElement NotesCard()
        {
            var sp = new StackPanel();
            sp.Children.Add(new TextBlock { Text = "ก่อนใช้", FontSize = 14, FontWeight = FontWeights.SemiBold, Foreground = Theme.Medium, Margin = new Thickness(0, 0, 0, 6) });
            foreach (var line in new[]
            {
                "• เห็นเฉพาะตอน FiveM เป็น Windowed Borderless (ตั้งค่า > กราฟิก > Screen Type) — โหมด Fullscreen จะทับ crosshair นี้",
                "• บางเซิร์ฟเวอร์ห้ามใช้ crosshair overlay — อ่านกฎของเซิร์ฟเวอร์ก่อนเปิด",
                "• ขึ้นเฉพาะตอนหน้าต่าง FiveM อยู่หน้าสุด · FrameX ต้องเปิดค้างไว้",
                "• ไม่มี movement / firing error แบบใน Valorant (FrameX ไม่อ่านข้อมูลจากเกม) — เป็นเป้านิ่งกลางจอ",
            })
                sp.Children.Add(new TextBlock { Text = line, TextWrapping = TextWrapping.Wrap, FontSize = 12.5, Foreground = Theme.Muted, Margin = new Thickness(0, 0, 0, 5) });
            return Card(sp);
        }

        // ================================================================ โพรไฟล์
        private void RefreshProfiles()
        {
            _loading = true;
            _profiles.Items.Clear();
            foreach (var p in _cfg.Profiles) _profiles.Items.Add(p.Name);
            _profiles.SelectedIndex = _cfg.Profiles.IndexOf(Cur);
            _loading = false;
        }

        private void Select(CrosshairStyle s, string msg)
        {
            _cfg.Active = _cfg.Profiles.IndexOf(s);
            RefreshProfiles();
            Rebuild();
            CrosshairHost.Changed();
            Say(msg);
        }

        private bool RoomForMore()
        {
            if (_cfg.Profiles.Count < CrosshairConfig.MaxProfiles) return true;
            Say($"มีโพรไฟล์ได้สูงสุด {CrosshairConfig.MaxProfiles} แบบ — ลบแบบที่ไม่ใช้ก่อน", false);
            return false;
        }

        private void NewProfile()
        {
            if (!RoomForMore()) return;
            var s = new CrosshairStyle { Name = _cfg.UniqueName("โพรไฟล์ใหม่") };
            _cfg.Profiles.Add(s);
            Select(s, $"สร้าง '{s.Name}' (ค่าเริ่มต้นแบบ Valorant) แล้ว");
        }

        private void DuplicateProfile()
        {
            if (!RoomForMore()) return;
            var s = Cur.Clone();
            s.Name = _cfg.UniqueName(Cur.Name + " (สำเนา)");
            _cfg.Profiles.Insert(_cfg.Active + 1, s);
            Select(s, $"ทำสำเนาเป็น '{s.Name}' แล้ว");
        }

        private void RenameProfile()
        {
            var cur = Cur;
            string name = InputWindow.Ask(this, "เปลี่ยนชื่อโพรไฟล์", "ชื่อใหม่ (ไม่เกิน 40 ตัวอักษร)", cur.Name, v => v.Length == 0 ? "ใส่ชื่อก่อน" : null, "เปลี่ยนชื่อ");
            if (string.IsNullOrWhiteSpace(name)) return;
            name = CrosshairStyle.CleanName(name);
            if (name == cur.Name) return;
            cur.Name = _cfg.UniqueName(name);
            Select(cur, $"เปลี่ยนชื่อเป็น '{cur.Name}' แล้ว");
        }

        private void DeleteProfile()
        {
            if (_cfg.Profiles.Count <= 1) { Say("ต้องมีอย่างน้อย 1 โพรไฟล์", false); return; }
            var cur = Cur;
            if (ThaiBox.Show(this, $"ลบโพรไฟล์ '{cur.Name}'?\n\nถ้าอยากเก็บไว้ กด คัดลอกโค้ด ก่อน แล้วค่อยนำเข้ากลับมาได้", "ลบโพรไฟล์", MessageBoxButton.YesNo, MessageBoxImage.Warning, "ลบ", "ยกเลิก", dangerous: true) != MessageBoxResult.Yes) return;
            int i = _cfg.Profiles.IndexOf(cur);
            _cfg.Profiles.RemoveAt(i);
            Select(_cfg.Profiles[Math.Min(i, _cfg.Profiles.Count - 1)], $"ลบ '{cur.Name}' แล้ว");
        }

        private void ResetProfile()
        {
            var cur = Cur;
            if (ThaiBox.Show(this, $"คืนค่าโพรไฟล์ '{cur.Name}' เป็นค่าเริ่มต้นของ Valorant?", "คืนค่าเริ่มต้น", MessageBoxButton.YesNo, MessageBoxImage.Question, "คืนค่า", "ยกเลิก") != MessageBoxResult.Yes) return;
            var d = new CrosshairStyle { Name = cur.Name };
            _cfg.Profiles[_cfg.Profiles.IndexOf(cur)] = d;
            Select(d, $"คืนค่า '{d.Name}' เป็นค่าเริ่มต้นแล้ว");
        }

        // ================================================================ โค้ดแชร์
        private void CopyCode()
        {
            string code = CrosshairCode.Export(Cur);
            try { Clipboard.SetText(code); } catch (Exception e) { Say("คัดลอกไม่ได้: " + e.Message, false); return; }
            Say($"คัดลอกโค้ดของ '{Cur.Name}' แล้ว — ส่งให้เพื่อนกด นำเข้าโค้ด ในหน้านี้");
        }

        private void ImportCode()
        {
            if (!RoomForMore()) return;
            string pre = "";
            try { string c = Clipboard.GetText(); if (CrosshairCode.LooksLikeCode(c) && c.Length < 2000) pre = c.Trim(); } catch { }
            string code = InputWindow.Ask(this, "นำเข้าโค้ด crosshair", "วางโค้ดของ FrameX (FXC1-…) หรือโค้ด crosshair ของ Valorant (0;P;…)", pre,
                v => { try { CrosshairCode.Import(v); return null; } catch (FmoException e) { return e.Message; } catch (Exception e) { return "อ่านโค้ดไม่ได้: " + e.Message; } }, "นำเข้า");
            if (string.IsNullOrWhiteSpace(code)) return;
            var ignored = new List<string>();
            CrosshairStyle s;
            try { s = CrosshairCode.Import(code, ignored); }
            catch (Exception e) { Say(e.Message, false); return; }
            s.Name = _cfg.UniqueName(s.Name);
            _cfg.Profiles.Add(s);
            string skip = ignored.Count == 0 ? "" : " · ข้ามค่าที่ FrameX ไม่มี: " + string.Join(", ", ignored.Take(6)) + (ignored.Count > 6 ? $" และอีก {ignored.Count - 6}" : "");
            Select(s, $"นำเข้าเป็น '{s.Name}' แล้ว{skip}");
        }

        // ================================================================ ค่าตั้ง (ฝั่งขวา) — สร้างใหม่เมื่อเปลี่ยนโพรไฟล์
        private void Rebuild()
        {
            _loading = true;
            try
            {
                var s = Cur;
                _settings.Children.Clear();

                var head = new DockPanel { Margin = new Thickness(0, 0, 0, 4) };
                var reset = SmallButton("คืนค่าเริ่มต้น", ResetProfile); reset.Margin = new Thickness(8, 0, 0, 0); reset.VerticalAlignment = VerticalAlignment.Center;
                DockPanel.SetDock(reset, Dock.Right); head.Children.Add(reset);
                head.Children.Add(new TextBlock { Text = s.Name, FontSize = 17, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis });
                _settings.Children.Add(head);

                ColorSection(s);

                var outline = Section("ขอบ (Outlines)", () => s.Outline, v => s.Outline = v);
                outline.Add(Row("ความทึบ", "OutlineOpacity", 0.05));
                outline.Add(Row("ความหนา", "OutlineThickness", 1));

                var dot = Section("จุดกลาง (Center dot)", () => s.Dot, v => s.Dot = v);
                dot.Add(Row("ความทึบ", "DotOpacity", 0.05));
                dot.Add(Row("ความหนา", "DotThickness", 1));

                LineSection("เส้นใน (Inner lines)", "Inner", () => s.InnerShow, v => s.InnerShow = v, () => s.InnerSplit, v => s.InnerSplit = v);
                LineSection("เส้นนอก (Outer lines)", "Outer", () => s.OuterShow, v => s.OuterShow = v, () => s.OuterSplit, v => s.OuterSplit = v);

                var size = Section("ขนาดรวม", null, null);
                size.Add(Row("ขยายทั้งหมด", "Scale", 0.25, "0.##'x'"));
                size.Add(Muted("ขยายทุกส่วนตามสัดส่วน สำหรับจอความละเอียดสูง (1440p / 4K) ที่ crosshair ดูเล็กไป · 1x = ค่าตามพิกเซลจริงแบบ Valorant", 2));

                _preview.Set(s);
            }
            finally { _loading = false; }
        }

        /// <summary>หัวข้อ + สวิตช์ (ถ้ามี) — แถวค่าตั้งข้างใต้จางลงเมื่อปิดส่วนนั้น</summary>
        private sealed class Sec
        {
            public StackPanel Rows;
            public void Add(UIElement e) => Rows.Children.Add(e);
        }

        private Sec Section(string title, Func<bool> get, Action<bool> set)
        {
            var sp = new StackPanel();
            var head = new DockPanel { Margin = new Thickness(0, 0, 0, 6) };
            var rows = new StackPanel();
            if (get != null)
            {
                var cb = new CheckBox { IsChecked = get(), VerticalAlignment = VerticalAlignment.Center };
                AutomationProperties.SetName(cb, title);
                cb.Click += (o, e) => { set(cb.IsChecked == true); rows.Opacity = cb.IsChecked == true ? 1 : 0.45; Changed(); };
                rows.Opacity = get() ? 1 : 0.45;
                DockPanel.SetDock(cb, Dock.Right); head.Children.Add(cb);
            }
            head.Children.Add(new TextBlock { Text = title, FontSize = 14.5, FontWeight = FontWeights.SemiBold, Foreground = Theme.Accent, VerticalAlignment = VerticalAlignment.Center });
            sp.Children.Add(head); sp.Children.Add(rows);
            _settings.Children.Add(Card(sp, 8));
            return new Sec { Rows = rows };
        }

        private void LineSection(string title, string prefix, Func<bool> show, Action<bool> setShow, Func<bool> split, Action<bool> setSplit)
        {
            var sec = Section(title, show, setShow);
            sec.Add(Row("ความทึบ", prefix + "Opacity", 0.05));
            sec.Add(Row(split() ? "ความยาวแนวนอน" : "ความยาว", prefix + "Length", 1));
            var vert = Row("ความยาวแนวตั้ง", prefix + "LengthV", 1);
            vert.Visibility = split() ? Visibility.Visible : Visibility.Collapsed;
            var cb = new CheckBox { Style = (Style)Theme.Dict["Tick"], IsChecked = split(), Margin = new Thickness(0, 2, 0, 6), Content = new TextBlock { Text = "แยกความยาวแนวตั้ง", FontSize = 12.5 } };
            cb.Click += (o, e) =>
            {
                bool on = cb.IsChecked == true;
                var s = Cur;
                if (on) { var f = CrosshairStyle.Field(prefix + "LengthV"); var l = CrosshairStyle.Field(prefix + "Length"); CrosshairStyle.SetClamped(s, f, l.Get(s)); }
                setSplit(on);
                Rebuild();   // ช่องแนวตั้งต้องเริ่มจากค่าแนวนอนปัจจุบัน
                Changed();
            };
            sec.Add(cb);
            sec.Add(vert);
            sec.Add(Row("ความหนา", prefix + "Thickness", 1));
            sec.Add(Row("ระยะจากกลาง (offset)", prefix + "Offset", 1));
        }

        private void ColorSection(CrosshairStyle s)
        {
            var sec = Section("สี", null, null);
            var wrap = new WrapPanel();
            var hex = new TextBox { Width = 110, Text = s.Custom, Margin = new Thickness(0, 6, 0, 0), IsEnabled = s.Color == CrosshairStyle.CustomColor, HorizontalAlignment = HorizontalAlignment.Left };
            AutomationProperties.SetName(hex, "สีกำหนดเอง (#RRGGBB)");
            for (int i = 0; i <= CrosshairStyle.CustomColor; i++)
            {
                int idx = i;
                string name = i < CrosshairStyle.Presets.Length ? CrosshairStyle.Presets[i].Name : "กำหนดเอง";
                Brush sw = i < CrosshairStyle.Presets.Length ? Theme.B(CrosshairStyle.Presets[i].Hex) : SafeBrush(s.Custom);
                var chip = new Border { Width = 14, Height = 14, CornerRadius = new CornerRadius(4), Background = sw, BorderBrush = Glass.Rim(0x90, 0x40), BorderThickness = new Thickness(1), Margin = new Thickness(0, 0, 7, 0), VerticalAlignment = VerticalAlignment.Center };
                var content = new StackPanel { Orientation = Orientation.Horizontal };
                content.Children.Add(chip); content.Children.Add(new TextBlock { Text = name, VerticalAlignment = VerticalAlignment.Center });
                var rb = new RadioButton { Content = content, GroupName = "xh_color", IsChecked = s.Color == i, Margin = new Thickness(0, 0, 2, 4), FontSize = 12.5 };
                if (Theme.Dict.Contains("Tab")) rb.Style = (Style)Theme.Dict["Tab"];
                AutomationProperties.SetName(rb, "สี" + name);
                rb.Checked += (o, e) => { if (_loading) return; Cur.Color = idx; hex.IsEnabled = idx == CrosshairStyle.CustomColor; Changed(); if (hex.IsEnabled) hex.Focus(); };
                if (i == CrosshairStyle.CustomColor) hex.Tag = chip;
                wrap.Children.Add(rb);
            }
            sec.Add(wrap);
            void CommitHex()
            {
                string h = CrosshairStyle.NormalizeHex(hex.Text);
                if (h == null) { Say("สีกำหนดเองต้องเป็นรหัสสี เช่น #FF8800", false); hex.Text = Cur.Custom; return; }
                hex.Text = h;
                if (h == Cur.Custom) return;
                Cur.Custom = h;
                if (hex.Tag is Border c) c.Background = SafeBrush(h);
                Changed();
            }
            hex.LostKeyboardFocus += (o, e) => CommitHex();
            hex.KeyDown += (o, e) => { if (e.Key == Key.Enter) { CommitHex(); e.Handled = true; } };
            var hexRow = new StackPanel { Orientation = Orientation.Horizontal };
            hexRow.Children.Add(hex);
            hexRow.Children.Add(new TextBlock { Text = "สีกำหนดเอง: พิมพ์รหัสสี เช่น #FF8800 แล้วกด Enter", Foreground = Theme.Muted, FontSize = 12, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 6, 0, 0) });
            sec.Add(hexRow);
        }

        private static Brush SafeBrush(string hex) { try { return Theme.B(hex); } catch { return Brushes.White; } }

        /// <summary>แถว: ชื่อ · แถบเลื่อน · ช่องตัวเลข (พิมพ์ค่าละเอียดกว่าขั้นของแถบได้ เช่น ความทึบ 0.619)</summary>
        private FrameworkElement Row(string title, string key, double step, string fmt = null)
        {
            var f = CrosshairStyle.Field(key);
            fmt ??= f.Kind == 'd' ? "0.###" : "0";
            var g = new Grid { Margin = new Thickness(0, 2, 0, 2) };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(150) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(74) });
            var label = new TextBlock { Text = title, FontSize = 13, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
            Grid.SetColumn(label, 0); g.Children.Add(label);
            double cur = f.Get(Cur);
            var sl = new Slider { Minimum = f.Min, Maximum = f.Max, Value = cur, SmallChange = step, LargeChange = step * (f.Kind == 'd' ? 2 : 1), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0) };
            AutomationProperties.SetName(sl, title);
            Grid.SetColumn(sl, 1); g.Children.Add(sl);
            var tb = new TextBox { Text = cur.ToString(fmt, CultureInfo.InvariantCulture), Padding = new Thickness(8, 4, 8, 4), FontSize = 12.5, VerticalAlignment = VerticalAlignment.Center, HorizontalContentAlignment = HorizontalAlignment.Right };
            AutomationProperties.SetName(tb, title + " (ตัวเลข)");
            Grid.SetColumn(tb, 2); g.Children.Add(tb);
            bool fromText = false;
            sl.ValueChanged += (o, e) =>
            {
                if (_loading) return;
                double v = e.NewValue;
                if (!fromText) v = Math.Round(Math.Round(v / step) * step, 3);   // ลากแถบ = ตามขั้น
                CrosshairStyle.SetClamped(Cur, f, v);
                double now = f.Get(Cur);
                tb.Text = now.ToString(fmt, CultureInfo.InvariantCulture);
                Changed();
            };
            void Commit()
            {
                string t = (tb.Text ?? "").Trim().Replace(',', '.').TrimEnd('x', 'X');
                if (!double.TryParse(t, NumberStyles.Float, CultureInfo.InvariantCulture, out double v)) { tb.Text = f.Get(Cur).ToString(fmt, CultureInfo.InvariantCulture); return; }
                v = Math.Max(f.Min, Math.Min(f.Max, v));
                fromText = true;
                try { if (sl.Value != v) sl.Value = v; else { CrosshairStyle.SetClamped(Cur, f, v); Changed(); } }
                finally { fromText = false; }
                tb.Text = f.Get(Cur).ToString(fmt, CultureInfo.InvariantCulture);
            }
            tb.LostKeyboardFocus += (o, e) => Commit();
            tb.KeyDown += (o, e) => { if (e.Key == Key.Enter) { Commit(); e.Handled = true; } };
            return g;
        }

        /// <summary>แถบเลื่อนโทนเดียวกับธีม (ธีมหลักไม่มี Slider)</summary>
        private static ResourceDictionary SliderStyle() => (ResourceDictionary)XamlReader.Parse(@"
<ResourceDictionary xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'>
  <Style x:Key='XhFill' TargetType='{x:Type RepeatButton}'>
    <Setter Property='Focusable' Value='False'/><Setter Property='IsTabStop' Value='False'/>
    <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='{x:Type RepeatButton}'>
      <Border Background='Transparent'><Border Height='4' CornerRadius='2' Background='#FFFF3B3B' VerticalAlignment='Center'/></Border>
    </ControlTemplate></Setter.Value></Setter>
  </Style>
  <Style x:Key='XhRest' TargetType='{x:Type RepeatButton}'>
    <Setter Property='Focusable' Value='False'/><Setter Property='IsTabStop' Value='False'/>
    <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='{x:Type RepeatButton}'>
      <Border Background='Transparent'><Border Height='4' CornerRadius='2' Background='#33FFFFFF' VerticalAlignment='Center'/></Border>
    </ControlTemplate></Setter.Value></Setter>
  </Style>
  <Style x:Key='XhThumb' TargetType='{x:Type Thumb}'>
    <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='{x:Type Thumb}'>
      <Ellipse x:Name='k' Width='16' Height='16' Fill='#FFFFFFFF' Stroke='#50000000' StrokeThickness='1'/>
      <ControlTemplate.Triggers><Trigger Property='IsDragging' Value='True'><Setter TargetName='k' Property='Fill' Value='#FFFFD0D0'/></Trigger></ControlTemplate.Triggers>
    </ControlTemplate></Setter.Value></Setter>
  </Style>
  <Style TargetType='{x:Type Slider}'>
    <Setter Property='FocusVisualStyle' Value='{x:Null}'/>
    <Setter Property='Cursor' Value='Hand'/>
    <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='{x:Type Slider}'>
      <Border x:Name='bd' Background='Transparent' Height='26' CornerRadius='9' BorderThickness='1' BorderBrush='Transparent'>
        <Track x:Name='PART_Track' Margin='6,0'>
          <Track.DecreaseRepeatButton><RepeatButton Style='{StaticResource XhFill}' Command='Slider.DecreaseLarge'/></Track.DecreaseRepeatButton>
          <Track.IncreaseRepeatButton><RepeatButton Style='{StaticResource XhRest}' Command='Slider.IncreaseLarge'/></Track.IncreaseRepeatButton>
          <Track.Thumb><Thumb Style='{StaticResource XhThumb}'/></Track.Thumb>
        </Track>
      </Border>
      <ControlTemplate.Triggers>
        <Trigger Property='IsKeyboardFocused' Value='True'><Setter TargetName='bd' Property='BorderBrush' Value='#90FFFFFF'/></Trigger>
        <Trigger Property='IsEnabled' Value='False'><Setter Property='Opacity' Value='0.4'/></Trigger>
      </ControlTemplate.Triggers>
    </ControlTemplate></Setter.Value></Setter>
  </Style>
</ResourceDictionary>");
    }

    /// <summary>
    /// จัดการ crosshair ให้ MainWindow (แยกไว้ที่นี่ ให้ MainWindow แก้แค่ไม่กี่บรรทัด):
    /// เปิด overlay ตอนเปิดโปรแกรมถ้าเปิดไว้ · สวิตช์ในการ์ด · หน้าต่างตั้งค่า · บันทึก config\crosshair.json
    /// </summary>
    internal static class CrosshairHost
    {
        private static CrosshairConfig _cfg;
        private static CrosshairWindow _win;
        private static CrosshairDialog _dlg;
        private static DispatcherTimer _save;

        public static CrosshairConfig Config => _cfg ?? (_cfg = CrosshairConfig.Load());
        public static bool Enabled => Config.Enabled;

        /// <summary>เรียกครั้งเดียวใน constructor ของ MainWindow</summary>
        public static void Attach(Window main)
        {
            main.Loaded += (s, e) => { if (Config.Enabled) StartOverlay(); };
            main.Closed += (s, e) =>
            {
                SaveNow();
                try { _dlg?.Close(); } catch { }
                try { _win?.Close(); } catch { }
                _win = null; _dlg = null;
            };
        }

        private static void StartOverlay()
        {
            if (_win != null) return;
            try { _win = new CrosshairWindow(Config.Current); _win.Begin(); }
            catch (Exception e) { _win = null; Fmo.Log("เปิด crosshair ไม่ได้: " + e.Message, LogLevel.WARN); }
        }

        /// <summary>เปิด/ปิด แล้วคืนข้อความแจ้งผู้ใช้</summary>
        public static string SetEnabled(bool on)
        {
            Config.Enabled = on;
            SaveNow();
            if (on) StartOverlay();
            else if (_win != null) { try { _win.Close(); } catch { } _win = null; }
            _dlg?.SyncEnabled();
            return on ? "เปิด crosshair แล้ว — ขึ้นเองเมื่อหน้าต่าง FiveM อยู่หน้าสุด (โหมด Windowed Borderless) · FrameX ต้องเปิดค้างไว้ · เช็กกฎเซิร์ฟเวอร์ก่อนใช้"
                      : "ปิด crosshair แล้ว";
        }

        public static void ShowEditor(Window owner, Action enabledChanged)
        {
            if (_dlg != null) { _dlg.Activate(); return; }
            _dlg = new CrosshairDialog(owner, Config, enabledChanged);
            _dlg.Closed += (o, e) => { _dlg = null; SaveNow(); };
            _dlg.Show();
        }

        /// <summary>ค่าเปลี่ยน: วาด overlay ใหม่ทันที · บันทึกไฟล์หลังหยุดปรับ 0.6 วินาที (ไม่เขียนไฟล์ทุกครั้งที่ลากแถบ)</summary>
        internal static void Changed()
        {
            _win?.Apply(Config.Current);
            if (_save == null) { _save = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(600) }; _save.Tick += (s, e) => SaveNow(); }
            _save.Stop(); _save.Start();
        }

        private static void SaveNow() { _save?.Stop(); _cfg?.Save(); }
    }
}
