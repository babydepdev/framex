using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using FrameX.Core;
using FrameX.Tweaks;

namespace FrameX.Ui
{
    /// <summary>ค่าตั้งของแถบปุ่มกด (config\inputoverlay.json) — ค่าเสีย/หาย ใช้ค่าเริ่มต้น</summary>
    public sealed class InputOverlaySettings
    {
        public bool Enabled;
        public string Layout = "full";          // full = ฝั่งซ้ายเต็ม · compact = ย่อสำหรับ FiveM
        public string Corner = "BR";            // TL / TR / BL / BR / Custom
        public double X = double.NaN, Y = double.NaN;   // ตำแหน่งที่ลากเอง (DIP) ใช้เมื่อ Corner = Custom
        public double Scale = 1.0;
        public double Opacity = 0.85;
        public string PressColor = DefaultColor;
        public bool Chroma;                     // พื้นเขียวทึบสำหรับ chroma key ใน OBS
        public bool HideChat = true;            // กด T แล้วไม่แสดงปุ่มจนกว่าจะ Enter/Esc
        public bool Always;                     // แสดงตลอดเวลา ไม่ต้องเปิด FiveM / ไม่ต้องให้เกมอยู่หน้าสุด

        public const string DefaultColor = "#FF3B3B";
        public static readonly string[] Corners = { "TL", "TR", "BL", "BR", "Custom" };
        public static string FilePath => Path.Combine(Fmo.Root, "config", "inputoverlay.json");

        public static InputOverlaySettings FromJson(object raw)
        {
            var s = new InputOverlaySettings();
            if (!(raw is JObj o)) return s;
            s.Enabled = P.ToBool(o["Enabled"]);
            s.Layout = o.Str("Layout") == "compact" ? "compact" : "full";
            string c = o.Str("Corner");
            s.Corner = Corners.Contains(c) ? c : "BR";
            s.X = Json.Num(o["X"], double.NaN); s.Y = Json.Num(o["Y"], double.NaN);
            if (s.Corner == "Custom" && (double.IsNaN(s.X) || double.IsNaN(s.Y))) s.Corner = "BR";
            s.Scale = Math.Max(0.6, Math.Min(2.0, Json.Num(o["Scale"], 1.0)));
            s.Opacity = Math.Max(0.2, Math.Min(1.0, Json.Num(o["Opacity"], 0.85)));
            string col = o.Str("PressColor") ?? "";
            s.PressColor = Regex.IsMatch(col, "^#[0-9A-Fa-f]{6}$") ? col.ToUpperInvariant() : DefaultColor;
            s.Chroma = P.ToBool(o["Chroma"]);
            s.HideChat = !o.Contains("HideChat") || o["HideChat"] == null || P.ToBool(o["HideChat"]);
            s.Always = P.ToBool(o["Always"]);
            return s;
        }

        public JObj ToJson()
        {
            var o = new JObj
            {
                ["Enabled"] = Enabled, ["Layout"] = Layout, ["Corner"] = Corner, ["Scale"] = Scale, ["Opacity"] = Opacity,
                ["PressColor"] = PressColor, ["Chroma"] = Chroma, ["HideChat"] = HideChat, ["Always"] = Always
            };
            if (!double.IsNaN(X) && !double.IsNaN(Y)) { o["X"] = Math.Round(X); o["Y"] = Math.Round(Y); }
            return o;
        }

        public static InputOverlaySettings Load()
        {
            try { return File.Exists(FilePath) ? FromJson(Json.ReadFile(FilePath)) : new InputOverlaySettings(); }
            catch { return new InputOverlaySettings(); }
        }

        public void Save() { try { Json.WriteFile(FilePath, ToJson()); } catch (Exception ex) { Fmo.Log("บันทึกค่าแถบปุ่มกดไม่ได้: " + ex.Message, LogLevel.WARN); } }
    }

    /// <summary>
    /// แถบแสดงปุ่มที่กด (คีย์บอร์ดฝั่งซ้าย + เมาส์) ไว้มุมจอระหว่างเล่น เพื่อให้คลิปที่อัดเห็นปุ่มที่กด
    /// หน้าต่าง Windows ธรรมดาแบบเดียวกับ OverlayWindow: topmost + คลิกทะลุ + ไม่รับโฟกัส — ไม่ inject เข้าเกม
    /// ความเป็นส่วนตัว: ไม่เก็บ/ไม่ส่งปุ่มที่กด แค่วาด · แสดงเฉพาะตอนหน้าต่าง FiveM อยู่หน้าสุด · ซ่อนตอนพิมพ์แชท
    /// วาดใหม่เฉพาะตอนสถานะปุ่มเปลี่ยน (ไม่มี loop วาดซ้ำ)
    /// </summary>
    public sealed class InputOverlayWindow : Window
    {
        [DllImport("user32.dll")] private static extern int GetWindowLong(IntPtr h, int i);
        [DllImport("user32.dll")] private static extern int SetWindowLong(IntPtr h, int i, int v);
        [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
        private delegate void WinEventFn(IntPtr hook, uint ev, IntPtr hwnd, int obj, int child, uint thread, uint time);
        [DllImport("user32.dll")] private static extern IntPtr SetWinEventHook(uint min, uint max, IntPtr mod, WinEventFn fn, uint pid, uint tid, uint flags);
        [DllImport("user32.dll")] private static extern bool UnhookWinEvent(IntPtr hook);
        private const int GWL_EXSTYLE = -20, WS_EX_TRANSPARENT = 0x20, WS_EX_TOOLWINDOW = 0x80, WS_EX_NOACTIVATE = 0x08000000, WS_EX_LAYERED = 0x80000;
        private const uint EVENT_SYSTEM_FOREGROUND = 3, WINEVENT_OUTOFCONTEXT = 0;

        // ---------------------------------------------------------------- ผังปุ่ม (หน่วย = ความกว้างปุ่ม 1 ช่อง)
        private sealed class K { public string Id, Label; public double X, Y, W, H = 1; public K(string id, string label, double x, double y, double w = 1) { Id = id; Label = label; X = x; Y = y; W = w; } }

        private static readonly K[] Keyboard =
        {
            new K("Esc", "Esc", 0, 0), new K("1", "1", 1, 0), new K("2", "2", 2, 0), new K("3", "3", 3, 0), new K("4", "4", 4, 0), new K("5", "5", 5, 0),
            new K("Tab", "Tab", 0, 1, 1.5), new K("Q", "Q", 1.5, 1), new K("W", "W", 2.5, 1), new K("E", "E", 3.5, 1), new K("R", "R", 4.5, 1), new K("T", "T", 5.5, 1),
            new K("Caps", "Caps", 0, 2, 1.75), new K("A", "A", 1.75, 2), new K("S", "S", 2.75, 2), new K("D", "D", 3.75, 2), new K("F", "F", 4.75, 2), new K("G", "G", 5.75, 2),
            new K("Shift", "Shift", 0, 3, 2.25), new K("Z", "Z", 2.25, 3), new K("X", "X", 3.25, 3), new K("C", "C", 4.25, 3), new K("V", "V", 5.25, 3), new K("B", "B", 6.25, 3),
            new K("Ctrl", "Ctrl", 0, 4, 1.25), new K("Win", "Win", 1.25, 4, 1.25), new K("Alt", "Alt", 2.5, 4, 1.25), new K("Space", "Space", 3.75, 4, 3.5),
        };

        /// <summary>ชุดย่อสำหรับ FiveM: เดิน/วิ่ง/หมอบ/กระโดด + ปุ่มใช้บ่อย + 1–5</summary>
        public static readonly HashSet<string> CompactKeys = new HashSet<string> { "W", "A", "S", "D", "Shift", "Ctrl", "Space", "E", "F", "G", "X", "R", "1", "2", "3", "4", "5" };

        private const double KbWidth = 7.25, KbRows = 5;

        private InputOverlaySettings _s;
        private readonly RawInput.ChatGate _gate = new RawInput.ChatGate();
        private readonly Dictionary<string, Border> _keys = new Dictionary<string, Border>(StringComparer.Ordinal);
        private readonly HashSet<string> _lit = new HashSet<string>(StringComparer.Ordinal);
        private readonly Dictionary<string, DispatcherTimer> _flash = new Dictionary<string, DispatcherTimer>();
        private readonly DispatcherTimer _tick = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        private readonly HashSet<uint> _gamePids = new HashSet<uint>();
        private RawInput _raw;
        private WinEventFn _fgProc; private IntPtr _fgHook;
        private Canvas _kb; private Border _panel; private Grid _root;
        private Brush _idle, _idleText, _press, _pressText;
        private bool _shown, _fgGame, _arranging;
        private Action _arrangeDone;
        private IntPtr _hwnd;

        public InputOverlayWindow(InputOverlaySettings s)
        {
            _s = s ?? new InputOverlaySettings();
            WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = Brushes.Transparent;
            Topmost = true; ShowInTaskbar = false; ShowActivated = false; Focusable = false;
            SizeToContent = SizeToContent.WidthAndHeight; ResizeMode = ResizeMode.NoResize;
            FontFamily = Theme.Font; Title = "FrameX Input Overlay";   // ชื่อหน้าต่างให้เลือกใน OBS Window Capture ได้
            SourceInitialized += (o, e) =>
            {
                _hwnd = new WindowInteropHelper(this).Handle;
                SetClickThrough(true);
            };
            SizeChanged += (o, e) => { if (!_arranging) Place(); };
            _tick.Tick += (o, e) => CheckGame();
            Closed += (o, e) => Stop();
            Opacity = 0;   // ซ่อนจนกว่าจะเจอเกม
            Build();
        }

        public void Begin()
        {
            Show();
            _raw = new RawInput();
            _raw.Changed += (key, down) => Dispatcher.BeginInvoke(DispatcherPriority.Send, new Action(() => OnInput(key, down)));
            if (!_raw.Start()) Fmo.Log("แถบปุ่มกด: อ่านปุ่มจาก Windows ไม่ได้ — ปุ่มจะไม่ติดไฟ", LogLevel.WARN);
            _fgProc = (h, ev, hwnd, obj, child, th, t) => UpdateForeground(hwnd);
            _fgHook = SetWinEventHook(EVENT_SYSTEM_FOREGROUND, EVENT_SYSTEM_FOREGROUND, IntPtr.Zero, _fgProc, 0, 0, WINEVENT_OUTOFCONTEXT);
            _tick.Start();
            CheckGame();
        }

        private void Stop()
        {
            _tick.Stop();
            foreach (var t in _flash.Values) t.Stop();
            try { _raw?.Dispose(); } catch { } _raw = null;
            if (_fgHook != IntPtr.Zero) { UnhookWinEvent(_fgHook); _fgHook = IntPtr.Zero; }
        }

        /// <summary>ใช้ค่าตั้งใหม่ทันที (จากหน้าต่างตั้งค่า)</summary>
        public void Apply(InputOverlaySettings s)
        {
            _s = s ?? _s;
            Build();
            Place();
            Refresh();
        }

        // ---------------------------------------------------------------- วาด
        private static SolidColorBrush Solid(byte a, byte r, byte g, byte b) { var x = new SolidColorBrush(Color.FromArgb(a, r, g, b)); x.Freeze(); return x; }

        private void Build()
        {
            _keys.Clear(); _lit.Clear();
            double u = 34 * _s.Scale, gap = Math.Max(2, 3 * _s.Scale);
            Color pc; try { pc = (Color)ColorConverter.ConvertFromString(_s.PressColor); } catch { pc = (Color)ColorConverter.ConvertFromString(InputOverlaySettings.DefaultColor); }
            _press = new SolidColorBrush(pc); _press.Freeze();
            double lum = 0.299 * pc.R + 0.587 * pc.G + 0.114 * pc.B;
            _pressText = lum > 160 ? Solid(0xFF, 0x10, 0x10, 0x14) : Brushes.White;
            // พื้นเขียว chroma: ปุ่มต้องทึบ ไม่งั้นสีเขียวทะลุปุ่มแล้ว key ออกไม่สะอาด
            _idle = _s.Chroma ? Solid(0xFF, 0x22, 0x24, 0x2C) : Solid(0x66, 0x20, 0x22, 0x2A);
            _idleText = Solid(0xE6, 0xFF, 0xFF, 0xFF);
            var rim = _s.Chroma ? Solid(0xFF, 0x44, 0x46, 0x50) : Solid(0x40, 0xFF, 0xFF, 0xFF);

            var keys = _s.Layout == "compact" ? Keyboard.Where(k => CompactKeys.Contains(k.Id)).ToArray() : Keyboard;
            double minX = keys.Min(k => k.X);
            _kb = new Canvas { Width = (KbWidth - minX) * u, Height = KbRows * u };
            foreach (var k in keys)
                _kb.Children.Add(Key(k.Id, k.Label, (k.X - minX) * u, k.Y * u, k.W * u - gap, k.H * u - gap, 6 * _s.Scale, 12.5 * _s.Scale, rim));

            // เมาส์: ปุ่มซ้าย/ขวา, ลูกกลิ้ง (ขึ้น/กด/ลง), ตัวเมาส์, ปุ่มข้าง X2 (บน) / X1 (ล่าง)
            var ms = new Canvas { Width = 3.0 * u, Height = KbRows * u };
            double mx = 0.55 * u, my = (KbRows - 3.7) * u, r = 0.9 * u;
            ms.Children.Add(Key("MLeft", "L", mx, my, 0.95 * u, 1.55 * u, 0, 11 * _s.Scale, rim, new CornerRadius(r, 3, 3, 3)));
            ms.Children.Add(Key("MRight", "R", mx + 1.45 * u, my, 0.95 * u, 1.55 * u, 0, 11 * _s.Scale, rim, new CornerRadius(3, r, 3, 3)));
            ms.Children.Add(Key("WheelUp", "▴", mx + 1.0 * u, my + 0.05 * u, 0.4 * u, 0.45 * u, 4 * _s.Scale, 10 * _s.Scale, rim));
            ms.Children.Add(Key("MMid", "", mx + 1.0 * u, my + 0.55 * u, 0.4 * u, 0.45 * u, 4 * _s.Scale, 10 * _s.Scale, rim));
            ms.Children.Add(Key("WheelDown", "▾", mx + 1.0 * u, my + 1.05 * u, 0.4 * u, 0.45 * u, 4 * _s.Scale, 10 * _s.Scale, rim));
            var body = new Border { Width = 2.4 * u, Height = 2.05 * u, Background = _idle, BorderBrush = rim, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(3, 3, r * 1.1, r * 1.1) };
            Canvas.SetLeft(body, mx); Canvas.SetTop(body, my + 1.65 * u); ms.Children.Add(body);
            ms.Children.Add(Key("X2", "5", mx - 0.5 * u, my + 1.8 * u, 0.38 * u, 0.7 * u, 4 * _s.Scale, 9.5 * _s.Scale, rim));
            ms.Children.Add(Key("X1", "4", mx - 0.5 * u, my + 2.6 * u, 0.38 * u, 0.7 * u, 4 * _s.Scale, 9.5 * _s.Scale, rim));

            var row = new StackPanel { Orientation = Orientation.Horizontal };
            row.Children.Add(_kb); row.Children.Add(ms);
            _panel = new Border
            {
                Child = row, CornerRadius = new CornerRadius(_s.Chroma ? 0 : 12 * _s.Scale), Padding = new Thickness(9 * _s.Scale, 9 * _s.Scale, 9 * _s.Scale, 6 * _s.Scale),
                Background = _s.Chroma ? Solid(0xFF, 0x00, 0xFF, 0x00) : Solid(0x80, 0x10, 0x12, 0x18),
                BorderBrush = _s.Chroma ? null : Solid(0x30, 0xFF, 0xFF, 0xFF), BorderThickness = new Thickness(_s.Chroma ? 0 : 1)
            };
            _root = new Grid();
            _root.Children.Add(_panel);
            if (_arranging) AddArrangeChrome();
            Content = _root;
            ShowGate();
        }

        private Border Key(string id, string label, double x, double y, double w, double h, double radius, double font, Brush rim, CornerRadius? cr = null)
        {
            var b = new Border
            {
                Width = Math.Max(4, w), Height = Math.Max(4, h), CornerRadius = cr ?? new CornerRadius(radius),
                Background = _idle, BorderBrush = rim, BorderThickness = new Thickness(1),
                Child = new TextBlock { Text = label, FontSize = font, FontWeight = FontWeights.SemiBold, Foreground = _idleText, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center }
            };
            Canvas.SetLeft(b, x); Canvas.SetTop(b, y);
            _keys[id] = b;
            return b;
        }

        private void Light(string id, bool on)
        {
            if (!_keys.TryGetValue(id, out var b)) return;
            if (on ? !_lit.Add(id) : !_lit.Remove(id)) return;   // ไม่เปลี่ยน = ไม่วาดใหม่
            b.Background = on ? _press : _idle;
            if (b.Child is TextBlock t) t.Foreground = on ? _pressText : _idleText;
        }

        private void ClearAll() { foreach (var id in _lit.ToList()) Light(id, false); }

        /// <summary>ซ่อนตอนพิมพ์แชท: คีย์บอร์ดจางลง (เมาส์ยังแสดง)</summary>
        private void ShowGate() { if (_kb != null) _kb.Opacity = _gate.Hidden ? 0.3 : 1; }

        // ---------------------------------------------------------------- input
        private void OnInput(string key, bool down)
        {
            if (!_shown || _arranging) return;
            // เช็กหน้าต่างหน้าสุดทุกครั้ง: ปุ่มที่กดในแอปอื่น (browser / Discord) ไม่แสดงและไม่ถูกนับ
            // (ยกเว้นผู้ใช้เลือก "แสดงตลอดเวลา" — ซ่อนตอนพิมพ์แชทยังนับเฉพาะตอนอยู่ในเกม)
            bool inGame = IsGameForeground(GetForegroundWindow());
            if (!inGame && !_s.Always) { _fgGame = false; Refresh(); return; }
            bool mouse = key == "MLeft" || key == "MRight" || key == "MMid" || key == "X1" || key == "X2" || key == "WheelUp" || key == "WheelDown";
            if (!mouse && inGame)
            {
                _gate.Enabled = _s.HideChat;
                bool was = _gate.Hidden;
                bool ok = _gate.Allow(key, down);
                if (_gate.Hidden != was) { if (_gate.Hidden) ClearAll(); ShowGate(); }
                if (!ok) return;
            }
            if (key == "WheelUp" || key == "WheelDown") { Flash(key); return; }
            Light(key, down);
        }

        private void Flash(string id)
        {
            Light(id, true);
            if (!_flash.TryGetValue(id, out var t))
            {
                t = new DispatcherTimer(DispatcherPriority.Send) { Interval = TimeSpan.FromMilliseconds(160) };
                t.Tick += (o, e) => { t.Stop(); Light(id, false); };
                _flash[id] = t;
            }
            t.Stop(); t.Start();
        }

        // ---------------------------------------------------------------- แสดง/ซ่อน
        private bool IsGameForeground(IntPtr fg)
        {
            if (fg == IntPtr.Zero || _gamePids.Count == 0) return false;
            GetWindowThreadProcessId(fg, out uint pid);
            return _gamePids.Contains(pid);
        }

        private void UpdateForeground(IntPtr fg)
        {
            bool g = IsGameForeground(fg);
            if (g == _fgGame) return;
            _fgGame = g;
            Refresh();
        }

        private void CheckGame()
        {
            try
            {
                var procs = FiveM.GameProcesses();
                _gamePids.Clear();
                foreach (var p in procs) { try { _gamePids.Add((uint)p.Id); } catch { } p.Dispose(); }
                if (_gamePids.Count == 0) _gate.Reset();
                _fgGame = IsGameForeground(GetForegroundWindow());
                Refresh();
            }
            catch { }
        }

        private void Refresh()
        {
            bool show = _arranging || _s.Always || (_gamePids.Count > 0 && _fgGame);
            if (!show && _shown) { ClearAll(); }
            _shown = show;
            Opacity = !show ? 0 : _s.Chroma || _arranging ? 1 : _s.Opacity;
            ShowGate();
        }

        // ---------------------------------------------------------------- ตำแหน่ง
        private void Place()
        {
            if (ActualWidth <= 0) return;
            double sw = SystemParameters.PrimaryScreenWidth, sh = SystemParameters.PrimaryScreenHeight, m = 24;
            double w = ActualWidth, h = ActualHeight, x, y;
            switch (_s.Corner)
            {
                case "TL": x = m; y = m; break;
                case "TR": x = sw - w - m; y = m; break;
                case "BL": x = m; y = sh - h - m; break;
                case "Custom": x = _s.X; y = _s.Y; break;
                default: x = sw - w - m; y = sh - h - m; break;
            }
            // ไม่ให้หลุดจอ (เปลี่ยนความละเอียด / ขนาด)
            Left = Math.Max(0, Math.Min(sw - Math.Min(w, sw), x));
            Top = Math.Max(0, Math.Min(sh - Math.Min(h, sh), y));
        }

        private void SetClickThrough(bool on)
        {
            if (_hwnd == IntPtr.Zero) return;
            int ex = GetWindowLong(_hwnd, GWL_EXSTYLE) | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE | WS_EX_LAYERED;
            ex = on ? ex | WS_EX_TRANSPARENT : ex & ~WS_EX_TRANSPARENT;
            SetWindowLong(_hwnd, GWL_EXSTYLE, ex);
            IsHitTestVisible = !on;
        }

        /// <summary>โหมด "จัดตำแหน่ง": หน้าต่างกดได้ชั่วคราว ลากไปวางตรงไหนก็ได้ แล้วกด เสร็จ (หรือคลิกขวา)</summary>
        public void BeginArrange(Action done)
        {
            if (_arranging) return;
            _arranging = true; _arrangeDone = done;
            ClearAll();
            AddArrangeChrome();
            SetClickThrough(false);
            Refresh();
        }

        public bool Arranging => _arranging;

        private void AddArrangeChrome()
        {
            var outline = new Border { BorderBrush = Theme.Accent, BorderThickness = new Thickness(2), CornerRadius = _panel.CornerRadius, Background = Brushes.Transparent, Cursor = Cursors.SizeAll, Tag = "arrange" };
            var bar = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 4, 0, 0), Tag = "arrange" };
            bar.Children.Add(new Border
            {
                Background = Solid(0xE6, 0x10, 0x12, 0x18), CornerRadius = new CornerRadius(8), Padding = new Thickness(8, 3, 8, 4), VerticalAlignment = VerticalAlignment.Center,
                Child = new TextBlock { Text = "ลากเพื่อย้าย · คลิกขวา = เสร็จ", Foreground = Brushes.White, FontSize = 12 }
            });
            var ok = new Button { Content = "✓ เสร็จ", Margin = new Thickness(6, 0, 0, 0), Padding = new Thickness(10, 3, 10, 3), FontSize = 12, Style = (Style)Theme.Dict["AccentButton"] };
            ok.Click += (o, e) => EndArrange();
            bar.Children.Add(ok);
            outline.MouseLeftButtonDown += (o, e) => { try { DragMove(); } catch { } };
            outline.MouseRightButtonUp += (o, e) => EndArrange();
            _root.Children.Add(outline); _root.Children.Add(bar);
        }

        public void EndArrange()
        {
            if (!_arranging) return;
            _arranging = false;
            _s.Corner = "Custom"; _s.X = Left; _s.Y = Top;
            foreach (var el in _root.Children.OfType<FrameworkElement>().Where(x => (x.Tag as string) == "arrange").ToList()) _root.Children.Remove(el);
            SetClickThrough(true);
            Refresh();
            var d = _arrangeDone; _arrangeDone = null;
            d?.Invoke();
        }
    }

    /// <summary>ตั้งค่าแถบปุ่มกด — มีผลทันที (บันทึกทุกครั้งที่เปลี่ยน)</summary>
    public sealed class InputOverlayDialog : Window
    {
        private readonly InputOverlaySettings _s;
        private readonly Action _changed;
        private readonly Action _arrange;

        /// <param name="changed">บันทึก + ส่งค่าให้ overlay ที่เปิดอยู่</param>
        /// <param name="arrange">เข้าโหมดลากจัดตำแหน่ง</param>
        public InputOverlayDialog(Window owner, InputOverlaySettings s, Action changed, Action arrange)
        {
            _s = s; _changed = changed; _arrange = arrange;
            Dlg.Setup(this, owner, "แถบปุ่มกด", 640, 760);
            var dp = new DockPanel { Margin = new Thickness(22, 4, 22, 20) };
            var head = Dlg.Header("แถบปุ่มกด (Input overlay)", "แสดงคีย์บอร์ดฝั่งซ้าย + เมาส์มุมจอระหว่างเล่น ให้คลิปที่อัดเห็นปุ่มที่กด · ไม่เก็บ/ไม่ส่งปุ่มที่กดไปไหน แค่วาดบนจอ");
            DockPanel.SetDock(head, Dock.Top); dp.Children.Add(head);
            var close = new Button { Content = "ปิด", MinWidth = 90, IsCancel = true, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 14, 0, 0) };
            close.Click += (o, e) => Close();
            DockPanel.SetDock(close, Dock.Bottom); dp.Children.Add(close);

            var sp = new StackPanel { Margin = new Thickness(4, 0, 6, 0) };
            sp.Children.Add(Seg("ชุดปุ่ม", s.Layout, v => s.Layout = v, ("full", "ฝั่งซ้ายเต็ม"), ("compact", "ย่อสำหรับ FiveM")));
            sp.Children.Add(Hint("ย่อ = W A S D · Shift · Ctrl · Space · E F G X R · 1–5"));
            var pos = Seg("ตำแหน่ง", s.Corner, v => s.Corner = v, ("TL", "ซ้ายบน"), ("TR", "ขวาบน"), ("BL", "ซ้ายล่าง"), ("BR", "ขวาล่าง"));
            var drag = new Button { Content = "ลากจัดตำแหน่งเอง…", Padding = new Thickness(12, 5, 12, 5), Margin = new Thickness(0, 6, 0, 0), HorizontalAlignment = HorizontalAlignment.Left, FontSize = 12.5 };
            drag.Click += (o, e) => _arrange?.Invoke();
            sp.Children.Add(pos); sp.Children.Add(drag);
            sp.Children.Add(Hint("กดแล้วแถบจะขึ้นบนจอ ลากไปวาง แล้วกด ✓ เสร็จ บนแถบ (หรือคลิกขวา)"));
            sp.Children.Add(Seg("ขนาด", Fmt(s.Scale), v => s.Scale = double.Parse(v, CultureInfo.InvariantCulture), ("0.8", "เล็ก"), ("1", "กลาง"), ("1.25", "ใหญ่"), ("1.5", "ใหญ่มาก")));
            sp.Children.Add(Seg("ความทึบ", Fmt(s.Opacity), v => s.Opacity = double.Parse(v, CultureInfo.InvariantCulture), ("0.4", "40%"), ("0.6", "60%"), ("0.85", "85%"), ("1", "100%")));
            sp.Children.Add(Seg("สีตอนกด", s.PressColor, v => s.PressColor = v, ("#FF3B3B", "แดง"), ("#3BA7FF", "ฟ้า"), ("#3BE37C", "เขียว"), ("#FFD45C", "เหลือง"), ("#FFFFFF", "ขาว")));
            sp.Children.Add(Check("แสดงตลอดเวลา", "ขึ้นบนจอตลอดแม้ไม่ได้เปิด FiveM หรือสลับไปแอปอื่น — ปุ่มที่พิมพ์ในแอปอื่น (เช่น รหัสผ่าน / แชท Discord) จะเห็นบนจอด้วย ระวังตอนสตรีมหรืออัดทั้งจอ", s.Always, v => s.Always = v));
            sp.Children.Add(Check("ซ่อนตอนพิมพ์แชท", "กด T (เปิดแชท) แล้วหยุดแสดงปุ่มคีย์บอร์ด จนกว่าจะกด Enter หรือ Esc — เมาส์ยังแสดง", s.HideChat, v => s.HideChat = v));
            sp.Children.Add(Check("พื้นเขียวสำหรับ OBS (chroma key)", "พื้นหลังเขียวทึบ ใช้กับ Window Capture + Chroma Key ใน OBS — ระหว่างเล่นจะเห็นกล่องเขียวบนจอด้วย", s.Chroma, v => s.Chroma = v));

            sp.Children.Add(new TextBlock { Text = "อัดคลิปยังไงให้ติด", FontSize = 15, FontWeight = FontWeights.SemiBold, Foreground = Theme.Accent, Margin = new Thickness(0, 18, 0, 6) });
            foreach (var line in new[]
            {
                "• ตั้ง FiveM เป็น Windowed Borderless (ตั้งค่า > กราฟิก > Screen Type) — โหมด Fullscreen จะทับแถบนี้ ไม่เห็นทั้งบนจอและในคลิป",
                "• แถบขึ้นเฉพาะตอนเปิด FiveM และหน้าต่างเกมอยู่หน้าสุด (สลับไปพิมพ์ใน browser / Discord จะไม่แสดง) · FrameX ต้องเปิดค้างไว้",
                "• OBS: Game Capture ไม่เห็นแถบนี้ — ใช้ Display Capture (จับทั้งจอ) หรือเพิ่ม Window Capture เลือกหน้าต่าง \"FrameX Input Overlay\" ไว้บนสุด แล้วเปิด พื้นเขียว + ใส่ filter Chroma Key",
                "• NVIDIA Instant Replay / ShadowPlay และ Medal อัดทั้งจอในโหมด Borderless จึงติดแถบนี้ไปด้วย",
            })
                sp.Children.Add(new TextBlock { Text = line, TextWrapping = TextWrapping.Wrap, FontSize = 12.5, Foreground = Theme.Muted, Margin = new Thickness(0, 0, 0, 6) });
            dp.Children.Add(new ScrollViewer { Content = sp, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
            Glass.Chrome(this, dp, Title, resizable: true);
        }

        private static string Fmt(double d) => d.ToString("0.##", CultureInfo.InvariantCulture);

        private static TextBlock Hint(string t) => new TextBlock { Text = t, Foreground = Theme.Muted, FontSize = 12, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 0) };

        private UIElement Seg(string title, string cur, Action<string> set, params (string value, string label)[] opts)
        {
            var sp = new StackPanel { Margin = new Thickness(0, 12, 0, 0) };
            sp.Children.Add(new TextBlock { Text = title, FontSize = 13.5, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 6) });
            var row = new WrapPanel();
            string group = "io_" + title;
            foreach (var (value, label) in opts)
            {
                var rb = new RadioButton { Content = label, GroupName = group, IsChecked = string.Equals(value, cur, StringComparison.OrdinalIgnoreCase), Margin = new Thickness(0, 0, 6, 4), MinWidth = 64 };
                if (Theme.Dict.Contains("Tab")) rb.Style = (Style)Theme.Dict["Tab"];
                rb.Checked += (o, e) => { try { set(value); _changed?.Invoke(); } catch { } };
                row.Children.Add(rb);
            }
            sp.Children.Add(row);
            return sp;
        }

        private UIElement Check(string title, string desc, bool on, Action<bool> set)
        {
            var g = new DockPanel { Margin = new Thickness(0, 14, 0, 0) };
            var cb = new CheckBox { IsChecked = on, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 0, 0) };
            System.Windows.Automation.AutomationProperties.SetName(cb, title);
            cb.Click += (o, e) => { set(cb.IsChecked == true); _changed?.Invoke(); };
            DockPanel.SetDock(cb, Dock.Right); g.Children.Add(cb);
            var t = new StackPanel();
            t.Children.Add(new TextBlock { Text = title, FontSize = 13.5, FontWeight = FontWeights.SemiBold });
            t.Children.Add(new TextBlock { Text = desc, Foreground = Theme.Muted, FontSize = 12, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 0) });
            g.Children.Add(t);
            return g;
        }
    }
}
