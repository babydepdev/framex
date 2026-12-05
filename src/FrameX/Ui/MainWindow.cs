using System;
using System.Collections;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using FrameX.Core;
using FrameX.Tweaks;

namespace FrameX.Ui
{
    public sealed class MainWindow : Window
    {
        /// <summary>
        /// 1 แถว = 1 tweak
        ///   ติ๊ก (Tick) = รวมในชุดที่จะใช้ตอนกด ใช้ชุด (ยังไม่แก้เครื่อง) — preset / ติ๊กทั้งหมด เปลี่ยนแค่ตัวนี้
        ///   สวิตช์ (Cb) = สถานะจริงของเครื่องเสมอ — กด = ใช้ / ย้อน ทันที
        ///   งานครั้งเดียว (ล้าง cache ฯลฯ) ไม่มีสวิตช์ มีปุ่ม ทำเลย แทน · Game Booster ไม่มีทั้งคู่ (ติ๊ก = ทำตอนกด เร่งเกม)
        /// </summary>
        private sealed class Row
        {
            public Tweak T; public JObj P; public bool En;
            public string St = "…";
            public Border Root, Pending; public CheckBox Tick, Cb; public Button Once; public TextBlock State; public System.Windows.Shapes.Ellipse Dot;
            public bool Booster => T.Category == "Booster";
            public bool OneShot => Drift.IsOneShot(T);
            public bool HasSwitch => !OneShot;
            public bool On => St == Engine.StOn || St == Engine.StPartial;
        }

        private readonly List<Row> _rows = new List<Row>();
        private readonly Dictionary<string, TextBlock> _badges = new Dictionary<string, TextBlock>();
        private readonly Dictionary<string, RadioButton> _presetTabs = new Dictionary<string, RadioButton>();
        private string _cat = "All";
        private Row _sel;
        private string _preset = "Balanced";
        private bool _busy, _suppress, _justChecked, _busyReadOnly, _cancellable;
        private volatile bool _cancel;
        private string _busyMsg, _page = "list";
        private int _errCount;
        private volatile string _lastErr;

        private StackPanel _list, _detail, _actLeft, _sideInfo;
        private ScrollViewer _detailScroll;
        private ColumnDefinition _inspCol, _sideCol;
        private Button _allBtn, _noneBtn, _junk;
        private readonly List<TextBlock> _compactLabels = new List<TextBlock>();
        private readonly List<TextBlock> _statBig = new List<TextBlock>();
        private readonly List<Tuple<StackPanel, TextBlock>> _riskCols = new List<Tuple<StackPanel, TextBlock>>();
        private UIElement _logView;
        private RadioButton _tabDetail, _tabLog, _navTools, _navAll;
        private Border _logDot;
        private TextBlock _status, _presetDesc, _title;
        private TextBlock _stApplied, _stAppliedSub, _stSel, _stSelSub, _stPreset, _stPresetSub;
        private Border _stBar;
        private LogView _logBox;
        private Button _apply, _tools, _check, _restore, _boost;
        private CheckBox _dry, _rp;
        private BusyView _busyBar, _busyFloat;
        private Border _busyFloatHost;
        private Notice _notice;
        private ToolsPage _toolsPage;
        private readonly ConcurrentQueue<Tuple<string, LogLevel>> _logQ = new ConcurrentQueue<Tuple<string, LogLevel>>();
        private DispatcherTimer _logTimer;

        /// <summary>หน้าต่างย่อย (สุขภาพเครื่อง / Power plan / กู้คืน ฯลฯ) ใช้ปิดปุ่มของตัวเองระหว่างหน้าหลักทำงาน — (กำลังทำ, ข้อความ)</summary>
        public event Action<bool, string> BusyChanged;

        private static string SettingsFile => Path.Combine(Fmo.Root, "config", "settings.json");

        private static readonly Dictionary<string, string> CatIcon = new Dictionary<string, string>
        {
            ["All"] = "", ["Power"] = "", ["Game"] = "", ["FiveM"] = "", ["Input"] = "", ["Gpu"] = "",
            ["Network"] = "", ["System"] = "", ["Cpu"] = "", ["Booster"] = "", ["Auto"] = "",
        };

        public MainWindow()
        {
            Theme.Apply(this);
            Title = "FrameX";
            Width = 1380; Height = 880;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            FontSize = 13;
            try { Icon = System.Windows.Interop.Imaging.CreateBitmapSourceFromHIcon(System.Drawing.Icon.ExtractAssociatedIcon(Fmo.ExePath).Handle, Int32Rect.Empty, System.Windows.Media.Imaging.BitmapSizeOptions.FromEmptyOptions()); } catch { }

            Dispatcher.UnhandledException += (s, e) => { Fmo.Log("UI error: " + e.Exception.Message, LogLevel.ERR); e.Handled = true; };
            LoadSettings();
            foreach (var t in Catalog.All) _rows.Add(new Row { T = t, P = Engine.MergeParams(t, null) });
            Glass.Chrome(this, Build(), null, resizable: true, overlayTitle: true);
            FitToScreen();
            Fmo.LogSink = (line, lv) =>
            {
                if (lv == LogLevel.ERR) { Interlocked.Increment(ref _errCount); _lastErr = line; }
                _logQ.Enqueue(Tuple.Create(line, lv));
            };
            // ปั๊ม log ลง UI ไม่เกินทุก 60ms (ไม่ BeginInvoke ทีละบรรทัด)
            _logTimer = new DispatcherTimer(TimeSpan.FromMilliseconds(60), DispatcherPriority.Background, (s, e) => FlushLog(), Dispatcher);
            _logTimer.Start();
            Closing += OnClosing;
            SizeChanged += (s, e) => { Responsive(); UpdateCounts(); };
            StateChanged += (s, e) => Responsive();
            Closed += (s, e) => { Fmo.LogSink = null; _logTimer.Stop(); _pcPage?.HidePage(); try { _overlay?.Close(); } catch { } _overlay = null; try { _inputOverlay?.Close(); } catch { } _inputOverlay = null; try { _ioDialog?.Close(); } catch { } };
            CrosshairHost.Attach(this);   // crosshair กลางจอ: เปิดเองตอนโหลด (ถ้าเปิดไว้) / ปิดพร้อมหน้าต่างนี้
            // Ctrl+F = ไปหน้าเครื่องมือแล้วค้นหา
            PreviewKeyDown += (s, e) =>
            {
                if (e.Key == Key.F && (Keyboard.Modifiers & ModifierKeys.Control) != 0) { _navTools.IsChecked = true; _toolsPage.FocusSearch(); e.Handled = true; }
            };
            Loaded += (s, e) =>
            {
                // โหลดชุดค่า/ตัวเลือกที่ใช้ล่าสุด (ไม่งั้นทุกครั้งที่เปิดจะกลับเป็น สมดุล)
                if (!LoadLast()) LoadPreset("Balanced");
                Responsive();
                StaggerRows();
                Select(_rows[0]);
                Fmo.Log($"พร้อมใช้งาน | {Fmo.Win.OSName} {Fmo.Win.Display} build {Fmo.Win.Build} | log: {Fmo.LogFile}", LogLevel.OK);
                if (!Fmo.IsInstalledCopy) Fmo.Log("โหมดไม่ติดตั้ง (portable) — Auto mode / ล้าง cache ตามเวลา ต้องติดตั้งโปรแกรมก่อน", LogLevel.WARN);
                if (Fmo.UserMismatch()) Fmo.Log($"โปรแกรมรันด้วยบัญชี {Fmo.CurrentUser()} ไม่ใช่บัญชีที่ log on อยู่ — ค่า HKCU/FiveM จะไปลงบัญชีนั้น", LogLevel.WARN);
                CheckStatus(() => CheckDrift(quietIfNone: true));
                if (OverlayEnabled) try { _overlay = new OverlayWindow(); _overlay.Begin(); } catch { _overlay = null; }
                if (InputSettings.Enabled) try { _inputOverlay = new InputOverlayWindow(InputSettings); _inputOverlay.Begin(); } catch { _inputOverlay = null; }
                // ตรวจอัปเดตเงียบ ๆ วันละครั้ง (เฉพาะเมื่อผู้ใช้ตั้งแหล่งอัปเดตไว้) — ไม่เด้งหน้าต่าง แค่ขึ้นในหน้าเครื่องมือ
                if (Fmo.IsInstalledCopy && Updater.DueForCheck())
                    Task.Run(() =>
                    {
                        try
                        {
                            var info = Updater.Check();
                            if (info.Newer) Dispatcher.BeginInvoke(new Action(() => { _update = info; Notify($"มีเวอร์ชันใหม่ {info.Version} — อัปเดตได้ที่หน้า เครื่องมือ (ตอนไม่ได้เปิดเกม)", LogLevel.INFO, "ไปที่เครื่องมือ", () => _navTools.IsChecked = true, 10); }));
                        }
                        catch { }
                    });
            };
        }

        /// <summary>
        /// หน้าต่างต้องไม่ใหญ่กว่าจอ: โน้ตบุ๊ก 1080p ที่สเกล 125% / 150% มีพื้นที่แค่ ~1536×816 / ~1280×672
        /// (Width/Height ตอนนี้รวมขอบเงาของ Glass.Chrome แล้ว)
        /// </summary>
        private void FitToScreen()
        {
            var wa = SystemParameters.WorkArea;
            MinWidth = Math.Min(1168, wa.Width);
            MinHeight = Math.Min(668, wa.Height);
            if (Width > wa.Width) Width = wa.Width;
            if (Height > wa.Height) Height = wa.Height;
        }

        private Updater.Info _update;
        private static readonly SolidColorBrush BadgeOn = Theme.B("#8EF0A8");

        // ---------------------------------------------------------------- overlay มุมจอ
        private OverlayWindow _overlay;
        private static string OverlayFile => Path.Combine(Fmo.Root, "config", "overlay.json");

        private static bool OverlayEnabled
        {
            get { try { return File.Exists(OverlayFile) && Json.ReadFile(OverlayFile) is JObj o && P.ToBool(o["Enabled"]); } catch { return false; } }
        }

        private void SetOverlay(bool on)
        {
            try { Json.WriteFile(OverlayFile, new JObj { ["Enabled"] = on }); } catch { }
            if (on && _overlay == null) { _overlay = new OverlayWindow(); _overlay.Begin(); }
            if (!on && _overlay != null) { _overlay.Close(); _overlay = null; }
            if (on) Notify("เปิดแถบ FPS มุมจอแล้ว — ขึ้นเองเมื่อเปิด FiveM (เห็นเฉพาะโหมด Windowed Borderless) · FrameX ต้องเปิดค้างไว้" + (FrameMeter.Available ? "" : " · ตัวเลข FPS ต้องดาวน์โหลด PresentMon ก่อน (การ์ดถัดไป)"), LogLevel.OK);
            else Notify("ปิดแถบ FPS มุมจอแล้ว", LogLevel.OK);
        }

        // ---------------------------------------------------------------- แถบปุ่มกด (คีย์บอร์ดฝั่งซ้าย + เมาส์) สำหรับอัดคลิป
        private InputOverlayWindow _inputOverlay;
        private InputOverlayDialog _ioDialog;
        private InputOverlaySettings _ioSettings;
        private InputOverlaySettings InputSettings => _ioSettings ?? (_ioSettings = InputOverlaySettings.Load());

        private void SetInputOverlay(bool on)
        {
            var s = InputSettings;
            s.Enabled = on; s.Save();
            if (on && _inputOverlay == null) { _inputOverlay = new InputOverlayWindow(s); _inputOverlay.Begin(); }
            if (!on && _inputOverlay != null) { _inputOverlay.Close(); _inputOverlay = null; }
            if (on) Notify("เปิดแถบปุ่มกดแล้ว — ขึ้นเองเมื่อหน้าต่าง FiveM อยู่หน้าสุด (โหมด Windowed Borderless) · FrameX ต้องเปิดค้างไว้", LogLevel.OK);
            else Notify("ปิดแถบปุ่มกดแล้ว", LogLevel.OK);
        }

        private void ShowInputOverlaySettings()
        {
            if (_ioDialog != null) { _ioDialog.Activate(); return; }
            var s = InputSettings;
            // ไม่ใช้ ShowDialog: หน้าต่าง modal จะปิดการกดหน้าต่างอื่นทั้งหมด รวมถึงแถบที่ต้องลากจัดตำแหน่ง
            _ioDialog = new InputOverlayDialog(this, s, () => { s.Save(); _inputOverlay?.Apply(s); }, () =>
            {
                if (_inputOverlay != null) { _inputOverlay.BeginArrange(() => s.Save()); return; }
                // ปิดแถบอยู่: เปิดชั่วคราวเพื่อจัดตำแหน่ง แล้วปิดเมื่อเสร็จ
                var tmp = new InputOverlayWindow(s);
                tmp.Show();
                tmp.BeginArrange(() => { s.Save(); tmp.Close(); });
            });
            _ioDialog.Closed += (o, e) => { _ioDialog = null; if (_inputOverlay?.Arranging == true) _inputOverlay.EndArrange(); };
            _ioDialog.Show();
        }

        // ================================================================ layout
        private static TextBlock T(string text, double size, Brush fg, FontWeight? w = null, Thickness? m = null) =>
            new TextBlock { Text = text, FontSize = size, Foreground = fg, FontWeight = w ?? FontWeights.Normal, Margin = m ?? new Thickness(0), TextTrimming = TextTrimming.CharacterEllipsis };

        private static readonly FontFamily Display = Theme.Font;

        private UIElement Build()
        {
            var root = new Grid();
            _sideCol = new ColumnDefinition { Width = new GridLength(258) };
            root.ColumnDefinitions.Add(_sideCol);
            root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            _inspCol = new ColumnDefinition { Width = new GridLength(392) };
            root.ColumnDefinitions.Add(_inspCol);

            // ---------------- sidebar (ลอย, ปุ่ม traffic lights อยู่มุมบน)
            var side = new DockPanel();
            // โลโก้ FrameX (มีคำว่า FIVEM OPTIMIZE อยู่ในรูปแล้ว)
            var brand = new Image { Source = Theme.Logo, Stretch = Stretch.Uniform, Margin = new Thickness(12, 40, 12, 14), HorizontalAlignment = HorizontalAlignment.Left, MaxHeight = 74 };
            RenderOptions.SetBitmapScalingMode(brand, BitmapScalingMode.HighQuality);
            AutomationProperties.SetName(brand, Fmo.Brand);
            DockPanel.SetDock(brand, Dock.Top); side.Children.Add(brand);

            _sideInfo = new StackPanel { Margin = new Thickness(18, 10, 18, 18) };
            _sideInfo.Children.Add(T($"{Fmo.Win.OSName} {Fmo.Win.Display}", 12, Theme.Text, FontWeights.SemiBold));
            _sideInfo.Children.Add(T($"build {Fmo.Win.Build} · RAM {Fmo.Win.RamGB} GB{(Fmo.Win.IsLaptop ? " · โน้ตบุ๊ก" : "")}", 12, Theme.Muted));
            _sideInfo.Children.Add(T(string.IsNullOrEmpty(Fmo.Win.Cpu) ? "" : Fmo.Win.Cpu.Replace("(R)", "").Replace("(TM)", ""), 12, Theme.Muted));
            DockPanel.SetDock(_sideInfo, Dock.Bottom); side.Children.Add(_sideInfo);

            var nav = new StackPanel();
            nav.Children.Add(T("ภาพรวม", 12, Theme.Muted, FontWeights.SemiBold, new Thickness(22, 0, 0, 6)));
            nav.Children.Add(PageSideItem("PC", "", "ข้อมูลเครื่อง", "สเป็กและสถานะของเครื่อง (ดูอย่างเดียว)"));
            nav.Children.Add(_navTools = PageSideItem("Tools", "", "เครื่องมือ", "ตรวจ วัดผล ล้างไฟล์ จัดการ FiveM และ backup (Ctrl+F ค้นหา)"));
            nav.Children.Add(WindowSideItem("", "ประวัติ FPS", "FPS จากการเล่นจริง แยกเซิร์ฟเวอร์ / ก่อน-หลังเปลี่ยน driver หรือ tweak", ShowFpsHistory, null));
            nav.Children.Add(PowerSideItem());
            nav.Children.Add(T("หมวด", 12, Theme.Muted, FontWeights.SemiBold, new Thickness(22, 14, 0, 6)));
            nav.Children.Add(_navAll = SideItem("All", "ทั้งหมด"));
            foreach (var c in Engine.Categories) nav.Children.Add(SideItem(c.Key, (string)c.Value));
            side.Children.Add(new ScrollViewer { Content = nav, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
            var sideSurface = Glass.Surface(side, new Thickness(10, 10, 4, 10), new Thickness(0), 20, shadow: true, fill: 0x0C);
            Grid.SetColumn(sideSurface, 0); root.Children.Add(sideSurface);

            // ---------------- main column
            var main = new DockPanel { Margin = new Thickness(18, 14, 10, 12) };
            var head = new DockPanel { Margin = new Thickness(6, 8, 4, 14), Background = Brushes.Transparent, Tag = "drag" };
            _tools = new Button { Margin = new Thickness(10, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, Padding = new Thickness(14, 8, 16, 8), ToolTip = "ไปหน้าเครื่องมือ (Ctrl+F)" };
            var toolsContent = new StackPanel { Orientation = Orientation.Horizontal };
            toolsContent.Children.Add(Glass.Icon("", 13, Theme.Text)); var toolsLbl = T("เครื่องมือ", 13, Theme.Text, null, new Thickness(8, 0, 0, 0)); toolsContent.Children.Add(toolsLbl);   // ป้าย "เครื่องมือ" แสดงเสมอ (ไอคอน ⋯ อย่างเดียวเดายาก)
            _tools.Content = toolsContent;
            AutomationProperties.SetName(_tools, "เครื่องมือ");
            _tools.Click += (s, e) => _navTools.IsChecked = true;
            DockPanel.SetDock(_tools, Dock.Right); head.Children.Add(_tools);

            var tabs = new StackPanel { Orientation = Orientation.Horizontal };
            foreach (var (key, label) in new[] { ("Safe", "ปลอดภัย"), ("Balanced", "สมดุล"), ("Extreme", "สุดขีด") })
            {
                var rb = new RadioButton { Content = label, Style = (Style)Theme.Dict["Tab"], GroupName = "preset", Tag = key, MinWidth = 78, ToolTip = $"ติ๊กรายการของชุด {label} ให้ — ยังไม่แก้เครื่อง จนกว่าจะกด ใช้ชุด" };
                AutomationProperties.SetName(rb, "ชุด " + label);
                // Click = คลิกซ้ำโหลดใหม่ได้ / Checked = เลือกด้วยคีย์บอร์ดหรือ UI Automation (ไม่มี Click)
                rb.Checked += (s, e) =>
                {
                    if (_suppress) return;
                    _justChecked = true;
                    Dispatcher.BeginInvoke(new Action(() => _justChecked = false), DispatcherPriority.Input);
                    Guard(() => LoadPreset((string)((RadioButton)s).Tag));
                };
                rb.Click += (s, e) => { if (_justChecked) { _justChecked = false; return; } Guard(() => LoadPreset((string)((RadioButton)s).Tag)); };
                _presetTabs[key] = rb; tabs.Children.Add(rb);
            }
            var seg = Glass.Card(tabs, new Thickness(0), 19, 0x10); seg.Padding = new Thickness(4); seg.VerticalAlignment = VerticalAlignment.Center;
            DockPanel.SetDock(seg, Dock.Right); head.Children.Add(seg);

            var titles = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Tag = "drag" };
            _title = new TextBlock { Text = "ทั้งหมด", FontFamily = Display, FontSize = 28, FontWeight = FontWeights.SemiBold, Tag = "drag", TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 0, 12, 0) };
            _presetDesc = new TextBlock { Foreground = Theme.Muted, FontSize = 12.5, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 2, 0, 0), Tag = "drag" };
            titles.Children.Add(_title); titles.Children.Add(_presetDesc);
            head.Children.Add(titles);
            DockPanel.SetDock(head, Dock.Top); main.Children.Add(head);

            // การ์ดสถิติแบบ dashboard
            var stats = new Grid { Margin = new Thickness(0, 0, 0, 14) };
            for (int i = 0; i < 3; i++) stats.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            UIElement Stat(int col, string label, string icon, Color tint, out TextBlock big, out TextBlock sub, Border bar = null)
            {
                var sp = new StackPanel();
                var top = new StackPanel { Orientation = Orientation.Horizontal };
                var ib = new Border { Width = 28, Height = 28, CornerRadius = new CornerRadius(9), Background = new SolidColorBrush(Color.FromArgb(0x40, tint.R, tint.G, tint.B)), Child = Glass.Icon(icon, 13, new SolidColorBrush(tint)) };
                top.Children.Add(ib); top.Children.Add(T(label, 12.5, Theme.Muted, FontWeights.SemiBold, new Thickness(10, 0, 0, 0)));
                ((TextBlock)top.Children[1]).VerticalAlignment = VerticalAlignment.Center;
                sp.Children.Add(top);
                big = new TextBlock { FontFamily = Display, FontSize = 30, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 10, 0, 0), TextTrimming = TextTrimming.CharacterEllipsis };
                _statBig.Add(big);
                sp.Children.Add(big);
                sub = T("", 12.5, Theme.Muted, null, new Thickness(0, 2, 0, 0));
                sp.Children.Add(sub);
                if (bar != null)
                {
                    var track = new Border { Height = 6, CornerRadius = new CornerRadius(3), Background = new SolidColorBrush(Color.FromArgb(0x22, 255, 255, 255)), Margin = new Thickness(0, 10, 0, 0) };
                    var g = new Grid(); g.Children.Add(track); g.Children.Add(bar);
                    sp.Children.Add(g);
                }
                var card = Glass.Surface(sp, new Thickness(col == 0 ? 0 : 7, 0, col == 2 ? 0 : 7, 0), new Thickness(18, 16, 18, 16), 20, shadow: true, fill: 0x0C);
                Grid.SetColumn(card, col);
                return card;
            }
            _stBar = new Border { Height = 6, CornerRadius = new CornerRadius(3), HorizontalAlignment = HorizontalAlignment.Left, Width = 0, Margin = new Thickness(0, 10, 0, 0), Background = new LinearGradientBrush(Color.FromRgb(0x30, 0xD1, 0x58), Color.FromRgb(0x64, 0xD2, 0xFF), 0) };
            stats.Children.Add(Stat(0, "ใช้กับเครื่องแล้ว", "", Color.FromRgb(0x30, 0xD1, 0x58), out _stApplied, out _stAppliedSub, _stBar));
            stats.Children.Add(Stat(1, "ติ๊กไว้ รอใช้", "", Color.FromRgb(0xFF, 0x3B, 0x3B), out _stSel, out _stSelSub));
            stats.Children.Add(Stat(2, "ชุดที่ติ๊กไว้", "", Color.FromRgb(0x64, 0xD2, 0xFF), out _stPreset, out _stPresetSub));
            DockPanel.SetDock(stats, Dock.Top); main.Children.Add(stats);

            // แถบปุ่มลอยด้านล่าง (ระหว่างทำงาน ซ้ายมือเปลี่ยนเป็นแถบความคืบหน้า + ปุ่ม หยุด)
            var actions = new DockPanel { LastChildFill = true };
            _dry = new CheckBox { Content = "จำลอง", Margin = new Thickness(0, 0, 12, 0), ToolTip = "จำลอง — ทุกปุ่มและสวิตช์แค่บอกว่าจะเปลี่ยนอะไร (ดูในแท็บ บันทึก) โดยไม่แก้เครื่อง" };
            _dry.Click += (s, e) => UpdateCounts();
            _rp = new CheckBox { Content = "Restore Point", IsChecked = true, ToolTip = "สร้าง System Restore Point ก่อนกด ใช้ชุด\n(สวิตช์รายตัวไม่สร้าง — แต่ทุกการเปลี่ยนมี backup ย้อนได้ที่ปุ่ม กู้คืน)" };
            _rp.Click += (s, e) => SaveLast();
            _actLeft = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            _actLeft.Children.Add(_dry); _actLeft.Children.Add(_rp);
            Button IconBtn(string glyph, string text, string tip)
            {
                var c = new StackPanel { Orientation = Orientation.Horizontal };
                c.Children.Add(Glass.Icon(glyph, 13, Theme.Text)); var lbl = T(text, 13, Theme.Text, null, new Thickness(7, 0, 0, 0)); c.Children.Add(lbl); _compactLabels.Add(lbl);
                var b = new Button { Content = c, Margin = new Thickness(6, 0, 0, 0), Padding = new Thickness(12, 8, 14, 8), Tag = tip };
                AutomationProperties.SetName(b, text);
                AutomationProperties.SetHelpText(b, tip);
                return b;
            }
            _apply = new Button { Content = "ใช้ชุด", Style = (Style)Theme.Dict["AccentButton"], FontSize = 15, Padding = new Thickness(28, 11, 28, 11), Margin = new Thickness(12, 0, 0, 0), MinWidth = 150, ToolTip = "ใช้รายการที่ติ๊กไว้และยังไม่ได้ใช้กับเครื่อง" };
            _apply.Click += (s, e) => Guard(DoApply);
            _boost = IconBtn("", "เร่งเกม", "Game Booster: ทำรายการที่ติ๊กไว้ในหมวด Game Booster (ล้าง RAM / ปิดโปรแกรมเบื้องหลัง / priority) — กดก่อนเล่น");
            _restore = IconBtn("", "กู้คืน", "กู้คืน / ย้อนการปรับแต่ง — เลือกครั้งที่ต้องการย้อน หรือย้อนทั้งหมดกลับเป็นค่าก่อนใช้ FrameX");
            _check = IconBtn("", "ตรวจสถานะ", "อ่านสถานะจริงของทุกรายการจากเครื่องใหม่");
            _check.Click += (s, e) => Guard(CheckStatus);
            _restore.Click += (s, e) => Guard(ShowRestore);
            _boost.Click += (s, e) => Guard(DoBoost);
            _junk = IconBtn("", "ล้างขยะ", "สแกนขยะ (cache FiveM, build เก่า, Temp, Windows Update ฯลฯ) แล้วเลือกเองว่าจะลบอะไร");
            _junk.Click += (s, e) => Guard(() => new JunkWindow(this).ShowDialog());
            foreach (var b in new[] { _apply, _boost, _junk, _restore }) { DockPanel.SetDock(b, Dock.Right); actions.Children.Add(b); }
            _busyBar = new BusyView { Visibility = Visibility.Collapsed, Margin = new Thickness(0, 0, 8, 0) };
            _busyBar.StopClicked += RequestStop;
            var left = new Grid();
            left.Children.Add(_actLeft); left.Children.Add(_busyBar);
            actions.Children.Add(left);
            _check.Padding = new Thickness(12, 5, 14, 5); _check.Margin = new Thickness(6, 0, 0, 0);
            var actionBar = Glass.Surface(actions, new Thickness(0, 12, 0, 0), new Thickness(18, 10, 10, 10), 30, shadow: true, fill: 0x10);
            DockPanel.SetDock(actionBar, Dock.Bottom); main.Children.Add(actionBar);

            // รายการ
            var listHead = new DockPanel { Margin = new Thickness(4, 0, 4, 8) };
            var allBtn = _allBtn = new Button { Content = "ติ๊กทั้งหมด", Padding = new Thickness(12, 5, 12, 5), Margin = new Thickness(6, 0, 0, 0), FontSize = 12.5, ToolTip = "ติ๊กทุกรายการในหมวดนี้ (ยกเว้นความเสี่ยงสูง) — ยังไม่แก้เครื่อง" };
            var noneBtn = _noneBtn = new Button { Content = "เอาติ๊กออก", Padding = new Thickness(12, 5, 12, 5), Margin = new Thickness(6, 0, 0, 0), FontSize = 12.5, ToolTip = "เอาติ๊กออกทุกรายการในหมวดนี้ — ไม่ย้อนสิ่งที่ใช้กับเครื่องไปแล้ว" };
            allBtn.Click += (s, e) => Guard(() => SelectVisible(true));
            noneBtn.Click += (s, e) => Guard(() => SelectVisible(false));
            DockPanel.SetDock(noneBtn, Dock.Right); DockPanel.SetDock(allBtn, Dock.Right); DockPanel.SetDock(_check, Dock.Right);
            listHead.Children.Add(noneBtn); listHead.Children.Add(allBtn); listHead.Children.Add(_check);
            var stl = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            _status = new TextBlock { Foreground = Theme.Text, FontSize = 12.5, TextTrimming = TextTrimming.CharacterEllipsis };
            var legend = new TextBlock { Foreground = Theme.Muted, FontSize = 12, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 2, 0, 0) };
            legend.Inlines.Add(new Run("☑ ติ๊ก") { FontWeight = FontWeights.SemiBold });
            legend.Inlines.Add(new Run(" = รวมในชุด (ยังไม่แก้เครื่อง)   ·   "));
            legend.Inlines.Add(new Run("สวิตช์") { FontWeight = FontWeights.SemiBold });
            legend.Inlines.Add(new Run(" = เปิด/ปิดในเครื่องทันที"));
            stl.Children.Add(_status); stl.Children.Add(legend);
            listHead.Children.Add(stl);
            DockPanel.SetDock(listHead, Dock.Top); main.Children.Add(listHead);
            _list = new StackPanel { Margin = new Thickness(0, 0, 6, 4) };
            foreach (var r in _rows) _list.Children.Add(BuildRow(r));
            main.Children.Add(new ScrollViewer { Content = _list, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
            // คอลัมน์กลาง: รายการ tweak (main) / หน้า "ข้อมูลเครื่อง" / หน้า "เครื่องมือ" สลับกันแสดง
            _mainCol = main;
            _pcPage = new PcPage { Visibility = Visibility.Collapsed };
            _toolsPage = new ToolsPage(ToolGroups) { Visibility = Visibility.Collapsed };
            var center = new Grid();
            center.Children.Add(main); center.Children.Add(_pcPage); center.Children.Add(_toolsPage);
            // ความคืบหน้าแบบลอย (หน้าข้อมูลเครื่อง/เครื่องมือไม่มีแถบปุ่มล่าง)
            _busyFloat = new BusyView();
            _busyFloat.StopClicked += RequestStop;
            _busyFloatHost = Glass.Card(_busyFloat, new Thickness(18, 0, 18, 20), 18, 0x30);
            _busyFloatHost.Padding = new Thickness(16, 10, 12, 10); _busyFloatHost.VerticalAlignment = VerticalAlignment.Bottom; _busyFloatHost.HorizontalAlignment = HorizontalAlignment.Center;
            _busyFloatHost.MinWidth = 420; _busyFloatHost.MaxWidth = 640; _busyFloatHost.Visibility = Visibility.Collapsed;
            _busyFloatHost.Background = new SolidColorBrush(Color.FromArgb(0xF4, 0x1E, 0x20, 0x2B));   // ทึบ — ไม่ให้การ์ดด้านหลังโผล่ทะลุ
            _busyFloatHost.Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 22, ShadowDepth = 6, Direction = 270, Opacity = 0.55 };
            center.Children.Add(_busyFloatHost);
            _notice = new Notice { Margin = new Thickness(18, 0, 18, 96) };
            center.Children.Add(_notice);
            Grid.SetColumn(center, 1); root.Children.Add(center);

            // ---------------- inspector (รายละเอียด / บันทึก)
            var insp = new DockPanel();
            var itabs = new StackPanel { Orientation = Orientation.Horizontal };
            _tabDetail = new RadioButton { Content = "รายละเอียด", Style = (Style)Theme.Dict["Tab"], GroupName = "insp", IsChecked = true, MinWidth = 110 };
            var logHead = new StackPanel { Orientation = Orientation.Horizontal };
            var logTxt = new TextBlock { Text = "บันทึก" };
            logTxt.SetBinding(TextBlock.ForegroundProperty, new Binding("Foreground") { RelativeSource = new RelativeSource(RelativeSourceMode.FindAncestor, typeof(RadioButton), 1) });
            _logDot = new Border { Width = 8, Height = 8, CornerRadius = new CornerRadius(4), Background = Theme.Medium, Margin = new Thickness(7, 1, 0, 0), VerticalAlignment = VerticalAlignment.Center, Visibility = Visibility.Collapsed };
            logHead.Children.Add(logTxt); logHead.Children.Add(_logDot);
            _tabLog = new RadioButton { Content = logHead, Style = (Style)Theme.Dict["Tab"], GroupName = "insp", MinWidth = 110 };
            AutomationProperties.SetName(_tabLog, "บันทึก");
            _tabDetail.Checked += (s, e) => ShowInspector(false);
            _tabLog.Checked += (s, e) => ShowInspector(true);
            itabs.Children.Add(_tabDetail); itabs.Children.Add(_tabLog);
            var iseg = Glass.Card(itabs, new Thickness(16, 16, 16, 6), 19, 0x10); iseg.Padding = new Thickness(4); iseg.HorizontalAlignment = HorizontalAlignment.Center;
            DockPanel.SetDock(iseg, Dock.Top); insp.Children.Add(iseg);
            var host = new Grid();
            _detail = new StackPanel { Margin = new Thickness(22, 12, 22, 22) };
            _detailScroll = new ScrollViewer { Content = _detail, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
            host.Children.Add(_detailScroll);
            // log แบบ timeline (Ui/LogView.cs)
            _logBox = new LogView { Visibility = Visibility.Collapsed };
            _logView = _logBox;
            host.Children.Add(_logBox);
            insp.Children.Add(host);
            var inspSurface = Glass.Surface(insp, new Thickness(4, 10, 10, 10), new Thickness(0), 20, shadow: true, fill: 0x0C);
            Grid.SetColumn(inspSurface, 2); root.Children.Add(inspSurface);
            return root;
        }

        /// <summary>แถวรายการไหลขึ้นทีละแถว (แบบ list ของ iOS) — เฉพาะ 16 แถวแรกที่มองเห็น</summary>
        private void StaggerRows()
        {
            int i = 0;
            foreach (var r in _rows)
            {
                if (r.Root.Visibility != Visibility.Visible) continue;
                if (i < 16) Anim.Enter(r.Root, 60 + i * 26, 22);
                else
                {
                    // Anim.Enter ตั้ง base Opacity = 0 แล้วให้ animation ค้างไว้ที่ 1 — ถ้าแถวนี้เคยอยู่ใน 16 แถวแรกของหมวดอื่น
                    // การลบ animation เฉย ๆ จะคืนเป็น 0 = แถวล่องหนแต่ยังกินที่ (ดูเหมือน scroll เลยรายการ) ต้องคืน base เป็น 1 ด้วย
                    r.Root.BeginAnimation(UIElement.OpacityProperty, null);
                    r.Root.Opacity = 1;
                    if (r.Root.RenderTransform is TranslateTransform tt) { tt.BeginAnimation(TranslateTransform.YProperty, null); tt.BeginAnimation(TranslateTransform.XProperty, null); tt.Y = 0; tt.X = 0; }
                }
                i++;
            }
        }

        /// <summary>
        /// จอแคบ/เตี้ย: วัดจากพื้นที่เนื้อหาจริง (ไม่รวมขอบเงา 68px ของหน้าต่าง)
        ///   &lt; 1352: แผงขวาแคบลง · &lt; 1312: ปุ่มเหลือไอคอน (ยกเว้นปุ่มหลัก) · &lt; 1250: sidebar แคบลง · เตี้ย: ตัวเลขการ์ดเล็กลง
        /// </summary>
        private void Responsive()
        {
            if (_inspCol == null) return;
            double pad = WindowState == WindowState.Maximized ? 14 : 68;
            double w = ActualWidth - pad, h = ActualHeight - pad;
            if (w <= 0) return;
            _inspCol.Width = new GridLength(w < 1250 ? 300 : w < 1352 ? 330 : 392);
            _sideCol.Width = new GridLength(w < 1250 ? 222 : 258);
            bool compact = w < 1312;
            foreach (var l in _compactLabels)
            {
                l.Visibility = compact ? Visibility.Collapsed : Visibility.Visible;
                if (l.Parent is FrameworkElement p && p.Parent is Button b) b.ToolTip = compact ? l.Text + (b.Tag is string tip ? " — " + tip : "") : b.Tag as string ?? b.ToolTip;
            }
            _apply.MinWidth = compact ? 120 : 150;
            foreach (var rc in _riskCols) { rc.Item1.Width = compact ? 26 : 76; rc.Item2.Visibility = compact ? Visibility.Collapsed : Visibility.Visible; }
            _apply.Padding = compact ? new Thickness(18, 11, 18, 11) : new Thickness(28, 11, 28, 11);
            bool shortH = h < 760;
            foreach (var t in _statBig) { t.FontSize = shortH ? 22 : 30; t.Margin = new Thickness(0, shortH ? 4 : 10, 0, 0); }
            if (_sideInfo != null) _sideInfo.Visibility = h < 700 ? Visibility.Collapsed : Visibility.Visible;
        }

        private void ShowInspector(bool log)
        {
            if (_detailScroll == null || _logView == null) return;
            _detailScroll.Visibility = log ? Visibility.Collapsed : Visibility.Visible;
            _logView.Visibility = log ? Visibility.Visible : Visibility.Collapsed;
            if (log) { _logBox.ScrollToEnd(); _logDot.Visibility = Visibility.Collapsed; }
            Anim.Enter(log ? _logView : _detailScroll, 0, 10, 0, 380);
        }

        private void ShowLog() { if (_tabLog != null) _tabLog.IsChecked = true; }

        private PcPage _pcPage;
        private UIElement _mainCol;

        /// <summary>สลับคอลัมน์กลาง: list = รายการ tweak · pc = ข้อมูลเครื่อง · tools = เครื่องมือ</summary>
        private void ShowPage(string page)
        {
            if (_pcPage == null || _toolsPage == null) return;
            if (_page == "pc" && page != "pc") _pcPage.HidePage();
            _page = page;
            _mainCol.Visibility = page == "list" ? Visibility.Visible : Visibility.Collapsed;
            _pcPage.Visibility = page == "pc" ? Visibility.Visible : Visibility.Collapsed;
            _toolsPage.Visibility = page == "tools" ? Visibility.Visible : Visibility.Collapsed;
            if (page == "pc") _pcPage.ShowPage();
            if (page == "tools") _toolsPage.ShowPage();
            _notice.Margin = new Thickness(18, 0, 18, page == "list" ? 96 : 24);
            _busyFloatHost.Visibility = _busy && page != "list" ? Visibility.Visible : Visibility.Collapsed;
            _notice.Hide();
        }

        /// <summary>รายการใน sidebar ที่เปิดหน้าในคอลัมน์กลาง (กลุ่มเดียวกับหมวด — เลือกหมวดแล้วกลับไปหน้ารายการเอง)</summary>
        private RadioButton PageSideItem(string page, string glyph, string label, string tip)
        {
            var dp = new DockPanel();
            var ic = Glass.Icon(glyph, 14, Theme.Text);
            ic.Width = 20; ic.Margin = new Thickness(0, 0, 10, 0);
            DockPanel.SetDock(ic, Dock.Left);
            dp.Children.Add(ic);
            dp.Children.Add(new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis });
            var rb = new RadioButton { Content = dp, Style = (Style)Theme.Dict["SideItem"], GroupName = "cat", Tag = page, HorizontalContentAlignment = HorizontalAlignment.Stretch, ToolTip = tip };
            ToolTipService.SetInitialShowDelay(rb, 600);
            AutomationProperties.SetName(rb, label);
            AutomationProperties.SetHelpText(rb, tip);
            rb.Checked += (s, e) => ShowPage(page == "PC" ? "pc" : "tools");
            return rb;
        }

        /// <summary>รายการใน sidebar ที่เปิดหน้าต่างแยก (ไม่ค้างสถานะถูกเลือก)</summary>
        private RadioButton WindowSideItem(string glyph, string label, string tip, Action open, TextBlock sub)
        {
            var dp = new DockPanel();
            var ic = Glass.Icon(glyph, 14, Theme.Text);
            ic.Width = 20; ic.Margin = new Thickness(0, 0, 10, 0);
            DockPanel.SetDock(ic, Dock.Left);
            dp.Children.Add(ic);
            var sp = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            sp.Children.Add(new TextBlock { Text = label, TextTrimming = TextTrimming.CharacterEllipsis });
            if (sub != null) sp.Children.Add(sub);
            dp.Children.Add(sp);
            var rb = new RadioButton { Content = dp, Style = (Style)Theme.Dict["SideItem"], GroupName = "win_" + label, HorizontalContentAlignment = HorizontalAlignment.Stretch, ToolTip = tip };
            ToolTipService.SetInitialShowDelay(rb, 600);
            AutomationProperties.SetName(rb, label);
            AutomationProperties.SetHelpText(rb, tip);
            rb.Click += (s, e) => { rb.IsChecked = false; Guard(open); };
            return rb;
        }

        private TextBlock _planLabel;

        /// <summary>เมนู Power plan ใน sidebar: เปิดหน้าเลือก plan (รวมชุด Atom) + แสดง plan ที่ใช้อยู่</summary>
        private UIElement PowerSideItem()
        {
            _planLabel = new TextBlock { Foreground = Theme.Muted, FontSize = 12, TextTrimming = TextTrimming.CharacterEllipsis };
            var rb = WindowSideItem("", "Power plan", "เลือก / เพิ่ม power plan (รวมชุด Atom 20 แบบ)", ShowPower, _planLabel);
            // อัปเดตชื่อ plan ที่ใช้อยู่ทุกครั้งที่กลับมาที่หน้าต่างหลัก (เช่น หลังปิดหน้าต่าง Power plan)
            Activated += (s, e) => RefreshPlanLabel();
            RefreshPlanLabel();
            return rb;
        }

        private string _curPlan;

        private void RefreshPlanLabel()
        {
            Task.Run(() =>
            {
                string name;
                try { name = PowerPlans.List().FirstOrDefault(x => x.Active)?.Name; } catch { name = null; }
                Dispatcher.BeginInvoke(new Action(() => { _curPlan = name; if (_planLabel != null) _planLabel.Text = name == null ? "" : "ใช้อยู่: " + name; }));
            });
        }

        private RadioButton SideItem(string key, string label)
        {
            var dp = new DockPanel();
            var badge = new TextBlock { Foreground = Theme.Muted, FontSize = 12, VerticalAlignment = VerticalAlignment.Center };
            var bb = new Border { Background = new SolidColorBrush(Color.FromArgb(0x1C, 255, 255, 255)), CornerRadius = new CornerRadius(9), Padding = new Thickness(7, 1, 7, 2), Child = badge, ToolTip = "ใช้กับเครื่องแล้ว / ทั้งหมดในหมวด" };
            DockPanel.SetDock(bb, Dock.Right);
            dp.Children.Add(bb);
            var ic = Glass.Icon(CatIcon.TryGetValue(key, out var g) ? g : "", 14, Theme.Text);
            ic.Width = 20; ic.Margin = new Thickness(0, 0, 10, 0);
            DockPanel.SetDock(ic, Dock.Left);
            dp.Children.Add(ic);
            dp.Children.Add(new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis });
            _badges[key] = badge;
            var rb = new RadioButton { Content = dp, Style = (Style)Theme.Dict["SideItem"], GroupName = "cat", Tag = key, IsChecked = key == "All", HorizontalContentAlignment = HorizontalAlignment.Stretch, ToolTip = label };
            ToolTipService.SetInitialShowDelay(rb, 600);
            AutomationProperties.SetName(rb, label);
            rb.Checked += (s, e) => { _cat = (string)((RadioButton)s).Tag; ShowPage("list"); ApplyFilter(); };
            return rb;
        }

        private static string Summary(string desc)
        {
            string first = (desc ?? "").Split('\n')[0].Trim().TrimStart('-', '•', ' ');
            return first.Length > 110 ? first.Substring(0, 108) + "…" : first;
        }

        private static readonly Brush RowFill = Glass.Dark(0x7A), RowFillHover = new LinearGradientBrush(Color.FromArgb(0x90, 0x34, 0x36, 0x46), Color.FromArgb(0x80, 0x1E, 0x20, 0x2A), 45), RowRim = Glass.Rim(0x60, 0x30);
        // แถวที่เลือก: พื้นเทาสว่าง (ไม่ใช่แดง) ให้ตัวหนังสือสีแดง/เหลืองของความเสี่ยงยังอ่านชัด — ขอบแดงบอกว่าเลือกอยู่
        private static readonly Brush RowSelFill = new LinearGradientBrush(Color.FromArgb(0xA8, 0x3A, 0x3C, 0x4C), Color.FromArgb(0x96, 0x26, 0x28, 0x34), 45);

        private UIElement BuildRow(Row r)
        {
            var g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            bool supported = r.T.Supported(Fmo.Win);

            // ติ๊ก = รวมในชุด (ไม่แก้เครื่อง)
            r.Tick = new CheckBox { Style = (Style)Theme.Dict["Tick"], Tag = r, Margin = new Thickness(2, 0, 4, 0), IsEnabled = supported,
                ToolTip = r.Booster ? "ติ๊ก = ทำตอนกด เร่งเกม" : r.OneShot ? "ติ๊ก = ทำตอนกด ใช้ชุด (งานครั้งเดียว)" : "ติ๊ก = รวมในชุด (ใช้ตอนกด ใช้ชุด) — ยังไม่แก้เครื่อง" };
            AutomationProperties.SetName(r.Tick, (r.Booster ? "ทำตอนเร่งเกม: " : "รวมในชุด: ") + r.T.Name);
            r.Tick.Click += (s, e) =>
            {
                var row = (Row)((CheckBox)s).Tag;
                if (_busy) { row.Tick.IsChecked = row.En; return; }
                row.En = row.Tick.IsChecked == true;
                MarkCustom(); UpdateCounts();
            };
            Grid.SetColumn(r.Tick, 0); g.Children.Add(r.Tick);

            var rc = Theme.Risk(r.T.Risk);
            var bubble = new Border
            {
                Width = 40, Height = 40, CornerRadius = new CornerRadius(12), Margin = new Thickness(0, 0, 14, 0), VerticalAlignment = VerticalAlignment.Center,
                Background = Glass.Fill(0x1C), BorderBrush = Glass.Rim(0xA0, 0x50), BorderThickness = new Thickness(1),
                Child = Glass.Icon(CatIcon.TryGetValue(r.T.Category, out var gl) ? gl : "", 16, Theme.Text)
            };
            Grid.SetColumn(bubble, 1); g.Children.Add(bubble);

            var txt = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            // ชื่อ (ตัดเป็น "…" เมื่อยาว) + ป้ายต่อท้ายที่ไม่ถูกตัด — ป้ายอยู่นอก TextBlock จึงไม่ล้นทับคอลัมน์สถานะ
            var nameLine = new TextBlock { Text = r.T.Name, FontSize = 14, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };
            Border Chip(string text, Brush fg, Color? bg = null) => new Border
            {
                CornerRadius = new CornerRadius(8), Padding = new Thickness(7, 0, 7, 1), Margin = new Thickness(8, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center,
                Background = new SolidColorBrush(bg ?? Color.FromArgb(0x1C, 255, 255, 255)), Child = new TextBlock { Text = text, FontSize = 12, FontWeight = FontWeights.Normal, Foreground = fg }
            };
            var chips = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            if (r.T.Reboot) chips.Children.Add(Chip("รีสตาร์ต", Theme.Muted));
            if (r.T.OS != "All") chips.Children.Add(Chip("Win" + r.T.OS, Theme.Info));
            var nameRow = new StackPanel { Orientation = Orientation.Horizontal };
            nameRow.Children.Add(nameLine); nameRow.Children.Add(chips);
            txt.Children.Add(nameRow);
            txt.SizeChanged += (s, e) =>
            {
                chips.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                nameLine.MaxWidth = Math.Max(40, e.NewSize.Width - 12 - chips.DesiredSize.Width);
            };
            txt.Children.Add(new TextBlock { Text = Summary(r.T.Desc), Foreground = Theme.Muted, FontSize = 12.5, Margin = new Thickness(0, 3, 12, 0), TextTrimming = TextTrimming.CharacterEllipsis });
            Grid.SetColumn(txt, 2); g.Children.Add(txt);

            var right = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            // สถานะในเครื่อง: จุดสี + ข้อความ (+ ป้าย "จะใช้" ใต้สถานะ เมื่อติ๊กไว้แต่ยังไม่ได้ใช้)
            var stCol = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            var stp = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            r.Dot = new System.Windows.Shapes.Ellipse { Width = 7, Height = 7, Fill = Theme.Muted, Margin = new Thickness(0, 1, 6, 0), VerticalAlignment = VerticalAlignment.Center };
            r.State = new TextBlock { Text = "…", Foreground = Theme.Muted, FontSize = 12.5, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
            stp.Children.Add(r.Dot); stp.Children.Add(r.State);
            stCol.Children.Add(stp);
            r.Pending = Chip(r.OneShot ? "จะทำ" : "จะใช้", Theme.B("#FFB0A8"), Color.FromArgb(0x40, 0xFF, 0x3B, 0x3B));
            r.Pending.Margin = new Thickness(0, 3, 0, 0); r.Pending.HorizontalAlignment = HorizontalAlignment.Left;
            r.Pending.Visibility = Visibility.Collapsed;
            r.Pending.ToolTip = "ติ๊กไว้ — จะทำตอนกด ใช้ชุด";
            stCol.Children.Add(r.Pending);
            right.Children.Add(new Border { Width = 96, Child = stCol });
            // ความเสี่ยง (จอแคบ: เหลือไอคอน + tooltip)
            var risk = new StackPanel { Orientation = Orientation.Horizontal, Width = 76, VerticalAlignment = VerticalAlignment.Center, ToolTip = "ความเสี่ยง" + RiskTh(r.T.Risk), Background = Brushes.Transparent };
            risk.Children.Add(Glass.Icon(r.T.Risk == "Low" ? "" : "", 11, rc));
            var riskLbl = new TextBlock { Text = "เสี่ยง" + RiskTh(r.T.Risk), Foreground = rc, FontSize = 12.5, Margin = new Thickness(5, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            risk.Children.Add(riskLbl);
            _riskCols.Add(Tuple.Create(risk, riskLbl));
            right.Children.Add(risk);
            // สวิตช์ (สถานะจริง ทำทันที) / ปุ่ม ทำเลย (งานครั้งเดียว) / ไม่มี (Game Booster)
            var act = new Border { Width = 72, Margin = new Thickness(4, 0, 0, 0) };
            if (r.HasSwitch)
            {
                r.Cb = new CheckBox { Tag = r, HorizontalAlignment = HorizontalAlignment.Right, IsEnabled = supported, ToolTip = supported ? "เปิด/ปิดในเครื่องทันที (มี backup — ย้อนได้)" : "ไม่รองรับเครื่องนี้" };
                AutomationProperties.SetName(r.Cb, r.T.Name);
                // สวิตช์ = ใช้ / ย้อนรายการนี้ทันที แล้วตั้งตามสถานะจริงหลังทำเสร็จ
                r.Cb.Click += (s, e) =>
                {
                    var cb = (CheckBox)s;
                    var row = (Row)cb.Tag;
                    if (_busy) { cb.IsChecked = row.On; Notify("กำลังทำงานอยู่ — รอให้เสร็จก่อน", LogLevel.WARN, log: false); return; }
                    bool on = cb.IsChecked == true;
                    Guard(() => ToggleRow(row, on));
                };
                act.Child = r.Cb;
            }
            else if (!r.Booster)
            {
                r.Once = new Button { Content = "ทำเลย", Tag = r, Padding = new Thickness(12, 4, 12, 5), FontSize = 12.5, HorizontalAlignment = HorizontalAlignment.Right, IsEnabled = supported, ToolTip = "ทำรายการนี้ครั้งเดียวตอนนี้" };
                AutomationProperties.SetName(r.Once, "ทำเลย: " + r.T.Name);
                r.Once.Click += (s, e) => Guard(() => RunOnce((Row)((Button)s).Tag));
                act.Child = r.Once;
            }
            right.Children.Add(act);
            Grid.SetColumn(right, 3); g.Children.Add(right);

            r.Root = new Border
            {
                Child = g, Tag = r, Background = RowFill, BorderBrush = RowRim, BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(18), Padding = new Thickness(12, 11, 16, 11), Margin = new Thickness(0, 0, 0, 8), Cursor = Cursors.Hand,
                ToolTip = new ToolTip { Content = new TextBlock { Text = r.T.Desc, TextWrapping = TextWrapping.Wrap, MaxWidth = 520 } },
                Focusable = true, FocusVisualStyle = (Style)Theme.Dict["FocusRow"]
            };
            AutomationProperties.SetName(r.Root, r.T.Name);
            ToolTipService.SetInitialShowDelay(r.Root, 900);
            if (!supported) g.Opacity = 0.45;   // ไม่รองรับเครื่องนี้ (จะถูกข้าม)
            r.Root.MouseEnter += (s, e) => { var row = (Row)((Border)s).Tag; if (row != _sel) row.Root.Background = RowFillHover; };
            r.Root.MouseLeave += (s, e) => { var row = (Row)((Border)s).Tag; if (row != _sel) row.Root.Background = RowFill; };
            r.Root.MouseLeftButtonUp += (s, e) => { if (!(e.OriginalSource is DependencyObject d && IsInControl(d))) { var row = (Row)((Border)s).Tag; Select(row); row.Root.Focus(); } };
            // คีย์บอร์ด: Tab มาที่แถว = ดูรายละเอียด · Enter = เลื่อนไปแผงรายละเอียด
            r.Root.IsKeyboardFocusWithinChanged += (s, e) => { var row = (Row)((Border)s).Tag; if ((bool)e.NewValue && _sel != row) Select(row); };
            r.Root.KeyDown += (s, e) =>
            {
                if (e.OriginalSource != s) return;
                if (e.Key == Key.Enter) { _tabDetail.IsChecked = true; _detail.MoveFocus(new TraversalRequest(FocusNavigationDirection.First)); e.Handled = true; }
                if (e.Key == Key.Apps || (e.Key == Key.F10 && (Keyboard.Modifiers & ModifierKeys.Shift) != 0)) { RowMenu((Row)((Border)s).Tag, (Border)s, keyboard: true); e.Handled = true; }
            };
            r.Root.MouseRightButtonUp += (s, e) => { var row = (Row)((Border)s).Tag; Select(row); RowMenu(row, (Border)s); };
            return r.Root;
        }

        private void RowMenu(Row row, Border at, bool keyboard = false)
        {
            if (_busy) return;
            var m = NewMenu();
            if (!row.Booster) m.Items.Add(MI("จำลองรายการนี้ (ไม่แก้เครื่อง)", () => RunRow(row, true, true, showLog: true)));
            if (row.HasSwitch && row.On && row.P.Count > 0) m.Items.Add(MI("ใช้ค่าที่ปรับใหม่กับเครื่อง", () => RunRow(row, true, _dry.IsChecked == true, showLog: false)));
            m.Items.Add(MI(row.En ? "เอาติ๊กออก (ไม่รวมในชุด)" : "ติ๊ก (รวมในชุด)", () => { row.En = !row.En; row.Tick.IsChecked = row.En; MarkCustom(); UpdateCounts(); }));
            if (row.P.Count > 0) m.Items.Add(MI("รีเซ็ตค่าที่ปรับเป็นค่าเริ่มต้น", () => { row.P = Engine.MergeParams(row.T, null); MarkCustom(); ShowDetail(row); }));
            Theme.ShowMenu(m, at, alignRightBelow: keyboard);   // เปิดด้วยคีย์บอร์ด = วางใต้แถว (ไม่ใช่ตำแหน่งเมาส์)
        }

        /// <summary>สถานะจากการตรวจ -> ข้อความ/สี/สวิตช์ของแถว</summary>
        private void SetState(Row r, string st)
        {
            r.St = st;
            string shown = r.Booster ? "ตอนเร่งเกม" : r.OneShot ? "ครั้งเดียว" : st == Engine.StNone ? "ไม่ทราบ" : st;
            r.State.Text = shown;
            Brush c = r.OneShot ? Theme.Muted : st == Engine.StOn ? Theme.Low : st == Engine.StPartial ? Theme.Medium : st == Engine.StNA ? new SolidColorBrush(Color.FromArgb(0x50, 255, 255, 255)) : Theme.Muted;
            r.State.Foreground = r.OneShot ? Theme.Muted : st == Engine.StOn ? Theme.Low : st == Engine.StPartial ? Theme.Medium : Theme.Muted;
            r.Dot.Fill = c;
            r.State.ToolTip = r.OneShot ? (r.Booster ? "ทำตอนกด เร่งเกม (ถ้าติ๊กไว้)" : "งานครั้งเดียว — กด ทำเลย หรือติ๊กไว้ให้ทำตอนกด ใช้ชุด")
                : !Drift.Trackable(r.T) && (st == Engine.StOn || st == Engine.StOff) ? "ตามที่ FrameX บันทึกไว้ (รายการนี้ตรวจจากเครื่องโดยตรงไม่ได้)" : null;
            if (r.Cb != null)
            {
                r.Cb.IsChecked = r.On;
                AutomationProperties.SetHelpText(r.Cb, $"ในเครื่อง: {shown} · ความเสี่ยง{RiskTh(r.T.Risk)} · {Summary(r.T.Desc)}");
            }
            UpdatePending(r);
        }

        /// <summary>ติ๊กไว้แต่ยังไม่ได้ใช้กับเครื่อง = จะทำตอนกด ใช้ชุด</summary>
        private static bool IsPending(Row r) => r.En && !r.Booster && r.T.Supported(Fmo.Win) && (r.OneShot || r.St != Engine.StOn);

        private static void UpdatePending(Row r) { if (r.Pending != null) r.Pending.Visibility = IsPending(r) ? Visibility.Visible : Visibility.Collapsed; }

        /// <summary>สถานะของ tweak สำหรับแสดง (รันใน background) — ตัวที่ตรวจจากเครื่องไม่ได้ ใช้บันทึกว่า FrameX ใช้แล้ว</summary>
        private static string ComputeState(Tweak t, JObj p, HashSet<string> applied)
        {
            if (Drift.IsOneShot(t)) return Engine.StNone;
            string st = Engine.State(t, p);
            if (st == Engine.StNone && t.Supported(Fmo.Win) && Drift.Remembered(t)) st = applied != null && applied.Contains(t.Id) ? Engine.StOn : Engine.StOff;
            return st;
        }

        private static HashSet<string> AppliedIds() { try { return Drift.AppliedIds(); } catch { return new HashSet<string>(); } }

        /// <summary>ตัวเลือกของ param ที่เป็นค่าตายตัว (ค่า -> ป้ายภาษาไทย)</summary>
        private static List<KeyValuePair<string, string>> Choices(string id, string key)
        {
            KeyValuePair<string, string> K(string k, string label) => new KeyValuePair<string, string>(k, label);
            switch (key)
            {
                case "Profile": return Graphics.ProfileNames.Select(n => K(n, n == "Auto" ? "อัตโนมัติ" : n == "Custom" ? "กำหนดเอง" : n)).ToList();
                case "Mode": return id == "sys.search" ? new List<KeyValuePair<string, string>> { K("demand", "Manual"), K("disabled", "ปิด") } : new List<KeyValuePair<string, string>> { K("disabled", "ปิด"), K("demand", "Manual") };
                case "Priority": return new List<KeyValuePair<string, string>> { K("High", "สูง"), K("AboveNormal", "สูงกว่าปกติ"), K("Normal", "ปกติ"), K("None", "ไม่แตะ") };
                case "Affinity": return new List<KeyValuePair<string, string>> { K("auto", "อัตโนมัติ"), K("pcores", "P-core"), K("ccd0", "CCD0"), K("ccd1", "CCD1"), K("nosmt", "ไม่ใช้ SMT"), K("off", "ไม่แตะ") };
                case "DayOfWeek": return new List<KeyValuePair<string, string>> { K("Monday", "จ."), K("Tuesday", "อ."), K("Wednesday", "พ."), K("Thursday", "พฤ."), K("Friday", "ศ."), K("Saturday", "ส."), K("Sunday", "อา.") };
                case "SchedulingCategory": case "SFIOPriority": return new List<KeyValuePair<string, string>> { K("High", "High"), K("Medium", "Medium"), K("Low", "Low") };
                default: return null;
            }
        }

        private static string RiskTh(string r) => r == "High" ? "สูง" : r == "Medium" ? "กลาง" : "ต่ำ";

        private static readonly Dictionary<string, string> PresetTh = new Dictionary<string, string> { ["Safe"] = "ปลอดภัย", ["Balanced"] = "สมดุล", ["Extreme"] = "สุดขีด", ["Recommended"] = "แนะนำ" };
        private static string PresetName(string k) => k == null ? "กำหนดเอง" : PresetTh.TryGetValue(k, out var t) ? t : k;

        /// <summary>คลิกโดน control ในแถว (ติ๊ก / สวิตช์ / ปุ่ม) -> ไม่นับเป็นการเลือกแถว</summary>
        private static bool IsInControl(DependencyObject d)
        {
            while (d != null) { if (d is CheckBox || d is System.Windows.Controls.Primitives.ButtonBase) return true; d = d is Visual || d is System.Windows.Media.Media3D.Visual3D ? VisualTreeHelper.GetParent(d) : LogicalTreeHelper.GetParent(d); }
            return false;
        }

        private MenuItem MI(string header, Action a)
        {
            var mi = new MenuItem { Header = header };
            mi.Click += (s, e) => Guard(a);
            return mi;
        }

        // ================================================================ state helpers
        /// <summary>busy guard + try/catch ให้ทุก handler</summary>
        private void Guard(Action a)
        {
            if (_busy) { Notify("กำลังทำงานอยู่ — รอให้เสร็จก่อน" + (_cancellable ? " หรือกด หยุด" : ""), LogLevel.WARN, log: false); return; }
            try { a(); }
            catch (Exception e) { Fmo.Log("ผิดพลาด: " + Engine.Unwrap(e).Message, LogLevel.ERR); Notify("ผิดพลาด: " + Engine.Unwrap(e).Message, LogLevel.ERR, "ดูบันทึก", ShowLog, log: false); }
        }

        /// <summary>แจ้งเตือนสั้นในหน้าต่าง (และเขียน log ด้วย ถ้า log = true)</summary>
        private int _noticeSeq;
        private LogLevel _lastNoticeLevel;

        private void Notify(string text, LogLevel lv = LogLevel.OK, string actionText = null, Action action = null, double seconds = 6, bool log = true)
        {
            if (log) Fmo.Log(text, lv);
            _noticeSeq++; _lastNoticeLevel = lv;
            if (!Dispatcher.CheckAccess()) { Dispatcher.BeginInvoke(new Action(() => _notice?.Show(text, lv, actionText, action, seconds))); return; }
            _notice?.Show(text, lv, actionText, action, seconds);
        }

        private void SetBusy(bool b, string msg = null)
        {
            _busy = b;
            foreach (var c in new Control[] { _apply, _check, _restore, _boost, _junk, _dry, _rp, _allBtn, _noneBtn }) if (c != null) c.IsEnabled = !b;
            foreach (var t in _presetTabs.Values) t.IsEnabled = !b;
            foreach (var r in _rows) RowControls(r);
            if (_detail != null) _detail.IsEnabled = !b;
            Cursor = b ? Cursors.AppStarting : null;
            if (b)
            {
                _busyBar.Set(msg, null, null, _cancellable); _busyFloat.Set(msg, null, null, _cancellable);
                _actLeft.Visibility = Visibility.Collapsed; _busyBar.Visibility = Visibility.Visible;
                _busyFloatHost.Visibility = _page != "list" ? Visibility.Visible : Visibility.Collapsed;
            }
            else
            {
                _busyBar.Reset(); _busyFloat.Reset();
                _busyBar.Visibility = Visibility.Collapsed; _actLeft.Visibility = Visibility.Visible;
                _busyFloatHost.Visibility = Visibility.Collapsed;
            }
            if (_tabDetail != null) _tabDetail.IsEnabled = _tabLog.IsEnabled = true;
            try { BusyChanged?.Invoke(b, msg); } catch { }
        }

        private void RowControls(Row r)
        {
            bool ok = !_busy && r.T.Supported(Fmo.Win);
            r.Tick.IsEnabled = ok;
            if (r.Cb != null) r.Cb.IsEnabled = ok;
            if (r.Once != null) r.Once.IsEnabled = ok;
        }

        /// <summary>อัปเดตแถบความคืบหน้า (เรียกจาก thread ไหนก็ได้)</summary>
        private void Progress(string detail, double? frac)
        {
            Dispatcher.BeginInvoke(new Action(() =>
            {
                if (!_busy) return;
                _busyBar.Set(_busyMsg, detail, frac, _cancellable);
                _busyFloat.Set(_busyMsg, detail, frac, _cancellable);
            }));
        }

        private void RequestStop()
        {
            if (!_busy || !_cancellable) return;
            _cancel = true;
            Fmo.Log("ขอหยุดแล้ว — จะหยุดหลังขั้นที่กำลังทำอยู่", LogLevel.WARN);
        }

        private static readonly Regex LogPrefix = new Regex(@"^\[[^\]]*\]\s*\[[^\]]*\]\s*", RegexOptions.Compiled);
        private static string CleanLine(string line) => LogPrefix.Replace(line ?? "", "").Trim().TrimStart('•', '-', ' ');

        /// <summary>
        /// งานหนักรันใน background thread — UI ไม่ค้าง, clear busy ใน finally เสมอ
        /// มี error ระหว่างทำ -> เปิดแท็บ บันทึก + แจ้งเตือน (ไม่ปล่อยให้ "กดแล้วไม่มีอะไรเกิดขึ้น")
        /// </summary>
        /// <param name="readOnly">งานอ่านอย่างเดียว (ปิดหน้าต่างกลางทางได้) — ไม่ระบุ = เท่ากับ !showLog</param>
        /// <param name="cancellable">แสดงปุ่ม หยุด (งานต้องเช็ก _cancel เอง)</param>
        /// <returns>false = มีงานอื่นทำอยู่ (ไม่ได้เริ่ม)</returns>
        private bool RunBusy(string msg, Action work, Action after = null, bool showLog = true, bool? readOnly = null, bool cancellable = false)
        {
            if (_busy) { Notify("กำลังทำงานอื่นอยู่ — รอให้เสร็จก่อน", LogLevel.WARN, log: false); return false; }
            if (showLog) ShowLog();   // งานที่ผู้ใช้สั่ง -> เปิดแท็บบันทึกให้เห็นความคืบหน้า
            _busyReadOnly = readOnly ?? !showLog;   // ตรวจสถานะ / ตรวจเครื่อง = อ่านอย่างเดียว ปิดหน้าต่างกลางทางได้
            _cancellable = cancellable;
            _busyMsg = msg;
            int errBefore = _errCount, noticeBefore = _noticeSeq;
            _lastErr = null;
            _cancel = false;
            SetBusy(true, msg);
            Task.Run(() =>
            {
                try { work(); }
                catch (Exception e) { Fmo.Log("ผิดพลาด: " + Engine.Unwrap(e).Message, LogLevel.ERR); }
            }).ContinueWith(_ =>
            {
                try { FlushLog(); after?.Invoke(); }
                catch (Exception e) { Fmo.Log("ผิดพลาด: " + e.Message, LogLevel.ERR); }
                finally
                {
                    bool stopped = _cancel;
                    try { SetBusy(false); } finally { _busy = false; _cancellable = false; }
                    UpdateCounts();
                    // งานแจ้งปัญหาเองแล้ว (เช่น "ใช้แล้ว 10 · ไม่สำเร็จ 2") -> ไม่ทับด้วยข้อความทั่วไป แค่เปิดแท็บบันทึก
                    bool warnedByJob = _noticeSeq != noticeBefore && (_lastNoticeLevel == LogLevel.WARN || _lastNoticeLevel == LogLevel.ERR);
                    if (_errCount > errBefore)
                    {
                        ShowLog();
                        if (!warnedByJob) Notify("มีข้อผิดพลาด: " + CleanLine(_lastErr), LogLevel.ERR, "ดูบันทึก", ShowLog, 10, log: false);
                    }
                    else if (stopped && !warnedByJob) Notify("หยุดแล้ว — ส่วนที่ทำไปแล้วยังอยู่ (ย้อนได้ที่ กู้คืน)", LogLevel.WARN, log: false);
                    if (_page == "tools") _toolsPage.Refresh();   // การ์ดที่ขึ้นกับสถานะ (mods / plugins / channel) เป็นค่าใหม่
                }
            }, TaskScheduler.FromCurrentSynchronizationContext());
            return true;
        }

        private static string LastFile => Path.Combine(Fmo.Root, "config", "last.json");

        /// <summary>จำชุดค่า (preset ที่เลือก) + ตัวเลือก/ค่าที่ปรับทั้งหมด ไว้เปิดครั้งหน้า</summary>
        private void SaveLast()
        {
            try { Json.WriteFile(LastFile, new JObj { ["preset"] = _preset ?? "", ["config"] = CurrentConfig() }); }
            catch (Exception e) { Fmo.Log("บันทึกการเลือกล่าสุดไม่ได้: " + e.Message, LogLevel.WARN); }
        }

        private bool LoadLast()
        {
            try
            {
                if (!File.Exists(LastFile) || !(Json.ReadFile(LastFile) is JObj o) || !(o["config"] is JObj cfg) || !(cfg["tweaks"] is JObj)) return false;
                string key = o.Str("preset");
                LoadConfig(cfg, string.IsNullOrEmpty(key) ? null : key);
                if (string.IsNullOrEmpty(key)) MarkCustomQuiet();
                Fmo.Log("โหลดการเลือกล่าสุด: " + PresetName(string.IsNullOrEmpty(key) ? null : key), LogLevel.OK);
                return true;
            }
            catch (Exception e) { Fmo.Log("อ่านการเลือกล่าสุดไม่ได้ (" + e.Message + ") — ใช้ชุด สมดุล", LogLevel.WARN); return false; }
        }

        private void MarkCustomQuiet()
        {
            _preset = null;
            _presetDesc.Text = "กำหนดเอง — ติ๊กเองจากชุดสำเร็จรูป";
            UpdateCounts();
        }

        private void OnClosing(object sender, System.ComponentModel.CancelEventArgs e)
        {
            if (!_busy || _busyReadOnly) { SaveLast(); return; }   // งานอ่านอย่างเดียว (ตรวจสถานะตอนเปิด) ปิดได้ทันที
            e.Cancel = true;
            if (_cancellable)
            {
                _cancel = true;
                ThaiBox.Show(this, "กำลังทำงานอยู่ — ขอให้หยุดหลังขั้นที่กำลังทำแล้ว\nปิดหน้าต่างได้เมื่อหยุดเสร็จ", Fmo.Brand, MessageBoxButton.OK, MessageBoxImage.Warning);
            }
            else ThaiBox.Show(this, "กำลังทำงานอยู่ — ปิดหน้าต่างได้เมื่องานนี้เสร็จ (ไม่นาน)", Fmo.Brand, MessageBoxButton.OK, MessageBoxImage.Warning);
        }

        /// <summary>ถามยืนยัน — ใช้ได้จากทุก thread (ตัวที่ส่งให้ Tools/Perf ใช้ปุ่ม ใช่/ไม่ ตามคำถาม)</summary>
        private bool Confirm(string msg) => Confirm(msg, null, null);

        /// <param name="yes">คำกริยาบนปุ่มยืนยัน เช่น "ลบ 3.2 GB" / "เริ่มวัด"</param>
        /// <param name="dangerous">ลบถาวร/ย้อนไม่ได้ -> Enter = ยกเลิก</param>
        private bool Confirm(string msg, string yes, string no = "ยกเลิก", bool dangerous = false, MessageBoxImage icon = MessageBoxImage.Question)
        {
            Func<bool> ask = () => ThaiBox.Show(this, msg, Fmo.Brand, MessageBoxButton.YesNo, icon, yes, yes == null ? null : no, dangerous) == MessageBoxResult.Yes;
            return Dispatcher.CheckAccess() ? ask() : Dispatcher.Invoke(ask);
        }

        private void FlushLog()
        {
            if (_logQ.IsEmpty) return;
            int n = 0; bool warn = false;
            while (n < 400 && _logQ.TryDequeue(out var it))
            {
                _logBox.Add(it.Item1, it.Item2);
                if (it.Item2 == LogLevel.ERR || it.Item2 == LogLevel.WARN) warn = true;
                n++;
            }
            _logBox.Flushed();
            // มีคำเตือน/ข้อผิดพลาดใหม่ตอนไม่ได้ดูแท็บบันทึก -> จุดบนแท็บ
            if (warn && _tabLog.IsChecked != true) _logDot.Visibility = Visibility.Visible;
        }

        private void ApplyFilter()
        {
            foreach (var r in _rows) r.Root.Visibility = _cat == "All" || r.T.Category == _cat ? Visibility.Visible : Visibility.Collapsed;
            if (_title != null) { _title.Text = _cat == "All" ? "ทั้งหมด" : (string)Engine.Categories[_cat]; Anim.Enter(_title, 0, 0, -14, 420); }
            StaggerRows();
            UpdateCounts();
        }

        private void UpdateCounts()
        {
            if (_stApplied == null) return;
            foreach (var kv in _badges)
            {
                var rs = _rows.Where(r => kv.Key == "All" || r.T.Category == kv.Key).ToList();
                int on = rs.Count(r => r.HasSwitch && r.On);
                kv.Value.Text = $"{on}/{rs.Count}";
                kv.Value.Foreground = on > 0 ? BadgeOn : Theme.Muted;
            }
            var pend = _rows.Where(IsPending).ToList();
            int high = pend.Count(r => r.T.Risk == "High"), reboot = pend.Count(r => r.T.Reboot);
            var vis = _rows.Where(r => _cat == "All" || r.T.Category == _cat).ToList();
            _status.Text = $"{vis.Count} รายการ · ใช้กับเครื่องแล้ว {vis.Count(r => r.HasSwitch && r.On)} · ติ๊กไว้ {vis.Count(r => r.En)}";
            // การ์ดสถิติ
            int applied = _rows.Count(r => r.HasSwitch && r.St == Engine.StOn), partial = _rows.Count(r => r.HasSwitch && r.St == Engine.StPartial);
            int supported = _rows.Count(r => r.HasSwitch && r.T.Supported(Fmo.Win));
            Anim.Count(_stApplied, applied, v => $"{v} / {supported}");
            _stAppliedSub.Text = partial > 0 ? $"บางส่วน {partial} รายการ" : "รายการที่รองรับเครื่องนี้";
            double w = (_stBar.Parent as FrameworkElement)?.ActualWidth ?? 0;
            Anim.Width(_stBar, supported == 0 || w <= 0 ? 0 : w * applied / supported);
            Anim.Count(_stSel, pend.Count, v => v.ToString(CultureInfo.InvariantCulture), 400);
            _stSelSub.Text = pend.Count == 0 ? (_rows.Any(r => r.En && !r.Booster) ? "ทุกรายการที่ติ๊กใช้กับเครื่องแล้ว" : "ยังไม่ได้ติ๊กรายการ") : $"ความเสี่ยงสูง {high} · ต้องรีสตาร์ต {reboot}";
            _stSelSub.Foreground = high > 0 ? Theme.High : Theme.Muted;
            _stPreset.Text = PresetName(_preset);
            bool dry = _dry != null && _dry.IsChecked == true;
            _stPresetSub.Text = dry ? "โหมดจำลอง — ทุกปุ่มไม่แก้เครื่องจริง" : "กด ใช้ชุด เพื่อใช้รายการที่ติ๊ก";
            _stPresetSub.Foreground = dry ? Theme.Dry : Theme.Muted;
            if (!_busy)
            {
                _apply.Content = pend.Count == 0 ? (dry ? "จำลอง" : "ใช้ครบแล้ว ✓") : dry ? $"จำลอง {pend.Count} รายการ" : $"ใช้ชุด ({pend.Count})";
                _apply.IsEnabled = pend.Count > 0;
                AutomationProperties.SetName(_apply, (string)_apply.Content);
            }
            foreach (var r in _rows) UpdatePending(r);
        }

        private void MarkCustom()
        {
            if (_suppress || _preset == null) return;
            _preset = null;
            _suppress = true;
            try { foreach (var t in _presetTabs.Values) t.IsChecked = false; }   // ยกเลิกไฮไลต์เมื่อกลายเป็น Custom
            finally { _suppress = false; }
            _presetDesc.Text = "กำหนดเอง — ติ๊กเองจากชุดสำเร็จรูป";
            UpdateCounts();
        }

        /// <summary>ติ๊ก/เอาติ๊กออกทั้งหมดในหมวดที่แสดงอยู่ (ไม่แก้เครื่อง)</summary>
        private void SelectVisible(bool on)
        {
            int skipHigh = 0, skipNa = 0;
            foreach (var r in _rows.Where(r => _cat == "All" || r.T.Category == _cat))
            {
                if (on && !r.T.Supported(Fmo.Win)) { skipNa++; continue; }
                if (on && r.T.Risk == "High") { if (!r.En) skipHigh++; continue; }   // ไม่ติ๊ก High อัตโนมัติ
                r.En = on; r.Tick.IsChecked = on;
            }
            MarkCustom(); UpdateCounts();
            if (on && skipHigh > 0) Notify($"ติ๊กแล้ว — ข้ามรายการความเสี่ยงสูง {skipHigh} รายการ (ติ๊กเองถ้าต้องการ)" + (skipNa > 0 ? $" · ไม่รองรับเครื่องนี้ {skipNa}" : ""), LogLevel.INFO, log: false);
            else if (!on) Notify("เอาติ๊กออกแล้ว — สิ่งที่ใช้กับเครื่องไปแล้วยังอยู่ (ปิดสวิตช์ หรือ กู้คืน เพื่อย้อน)", LogLevel.INFO, log: false);
        }

        private void LoadConfig(JObj cfg, string presetKey)
        {
            _suppress = true;
            try
            {
                foreach (var r in _rows)
                {
                    r.En = Engine.Enabled(cfg, r.T.Id);
                    r.P = Engine.ParamsOf(cfg, r.T.Id);
                    r.Tick.IsChecked = r.En;
                }
                if (!string.IsNullOrWhiteSpace(cfg.Str("fivemPath"))) Fmo.FiveMRoot = cfg.Str("fivemPath");
                if (cfg["createRestorePoint"] is bool rp) _rp.IsChecked = rp;
                foreach (var kv in _presetTabs) kv.Value.IsChecked = kv.Key == presetKey;
            }
            finally { _suppress = false; }
            _preset = presetKey;
            _presetDesc.Text = (presetKey != null ? PresetName(presetKey) : cfg.Str("name") ?? "กำหนดเอง") + " — " + (cfg.Str("description") ?? "");
            if (_sel != null) ShowDetail(_sel);
            UpdateCounts();
        }

        private void LoadPreset(string key)
        {
            LoadConfig(Engine.LoadPreset(key), key);
            int pend = _rows.Count(IsPending);
            Notify($"ติ๊กชุด {PresetName(key)} แล้ว — ยังไม่แก้เครื่อง" + (pend > 0 ? $" · กด ใช้ชุด ({pend}) เพื่อใช้" : " · ทุกรายการใช้กับเครื่องแล้ว"), LogLevel.INFO);
        }

        private JObj CurrentConfig(string name = null)
        {
            var en = _rows.ToDictionary(r => r.T.Id, r => r.En);
            var pa = _rows.ToDictionary(r => r.T.Id, r => r.P);
            return Engine.FullConfig(en, pa, name ?? _preset ?? "Custom", _rp.IsChecked == true, Fmo.FiveMRoot ?? "");
        }

        // ================================================================ detail panel / params editor
        private void Select(Row r)
        {
            if (_sel != null) { _sel.Root.BorderBrush = RowRim; _sel.Root.Background = RowFill; }
            _sel = r;
            r.Root.BorderBrush = Theme.Accent;
            r.Root.Background = RowSelFill;
            if (_tabDetail != null && _tabDetail.IsChecked != true) _tabDetail.IsChecked = true;
            ShowDetail(r);
        }

        private void ShowDetail(Row r)
        {
            _detail.Children.Clear();
            _detailScroll?.ScrollToHome();
            Anim.Enter(_detail, 0, 0, 22, 460);
            _detail.Children.Add(new TextBlock { Text = r.T.Name, FontFamily = Display, FontSize = 21, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap });
            var meta = new TextBlock { Margin = new Thickness(0, 4, 0, 12), FontSize = 12.5, TextWrapping = TextWrapping.Wrap };
            meta.Inlines.Add(new Run(r.T.Id + "  ·  ") { Foreground = Theme.Muted });
            meta.Inlines.Add(new Run("ความเสี่ยง" + RiskTh(r.T.Risk)) { Foreground = Theme.Risk(r.T.Risk) });
            meta.Inlines.Add(new Run((r.T.Reboot ? "  ·  ต้องรีสตาร์ต" : "") + (r.T.OS != "All" ? "  ·  เฉพาะ Windows " + r.T.OS : "") + (r.T.Supported(Fmo.Win) ? "" : "  ·  ไม่รองรับเครื่องนี้")) { Foreground = Theme.Muted });
            _detail.Children.Add(meta);
            // สถานะในเครื่อง + สิ่งที่สวิตช์/ติ๊กทำ
            var st = new TextBlock { FontSize = 13, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 12) };
            if (r.Booster) st.Inlines.Add(new Run("ทำตอนกด เร่งเกม (ถ้าติ๊กไว้) — ไม่ค้างผลในเครื่อง") { Foreground = Theme.Muted });
            else if (r.OneShot) st.Inlines.Add(new Run("งานครั้งเดียว — กด ทำเลย หรือติ๊กไว้ให้ทำตอนกด ใช้ชุด") { Foreground = Theme.Muted });
            else
            {
                st.Inlines.Add(new Run("ในเครื่อง: ") { Foreground = Theme.Muted });
                st.Inlines.Add(new Run(r.St == Engine.StNone ? "ไม่ทราบ" : r.St) { Foreground = r.St == Engine.StOn ? Theme.Low : r.St == Engine.StPartial ? Theme.Medium : Theme.Text, FontWeight = FontWeights.SemiBold });
                st.Inlines.Add(new Run(r.On ? "  ·  ปิดสวิตช์ = ย้อนเป็นค่าก่อนใช้ FrameX" : "  ·  เปิดสวิตช์ = ใช้ทันที") { Foreground = Theme.Muted });
            }
            _detail.Children.Add(st);
            _detail.Children.Add(new TextBlock { Text = r.T.Desc, TextWrapping = TextWrapping.Wrap, Foreground = Theme.Text, LineHeight = 20 });

            if (r.P.Count > 0)
            {
                _detail.Children.Add(new TextBlock { Text = "ค่าที่ปรับได้", FontWeight = FontWeights.SemiBold, Foreground = Theme.Accent, Margin = new Thickness(0, 18, 0, 4) });
                if (r.HasSwitch && r.On) _detail.Children.Add(new TextBlock { Text = "รายการนี้ใช้กับเครื่องแล้ว — แก้ค่าแล้วกด ใช้ค่าที่ปรับใหม่ ด้านล่าง", Foreground = Theme.Muted, FontSize = 12.5, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8) });
                foreach (var key in r.P.Keys.ToList()) _detail.Children.Add(ParamEditor(r, key));
                var reset = new Button { Content = "รีเซ็ตเป็นค่าเริ่มต้น", HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 10, 0, 0) };
                reset.Click += (s, e) => Guard(() => { r.P = Engine.MergeParams(r.T, null); MarkCustom(); ShowDetail(r); });
                _detail.Children.Add(reset);
            }
            var btns = new WrapPanel { Margin = new Thickness(0, 18, 0, 0) };
            if (r.HasSwitch && r.On && r.P.Count > 0)
            {
                var again = new Button { Content = "ใช้ค่าที่ปรับใหม่กับเครื่อง", Style = (Style)Theme.Dict["AccentButton"], Margin = new Thickness(0, 0, 6, 6) };
                again.Click += (s, e) => Guard(() => RunRow(r, true, _dry.IsChecked == true, showLog: false));
                btns.Children.Add(again);
            }
            if (r.OneShot && !r.Booster)
            {
                var once = new Button { Content = "ทำเลย", Style = (Style)Theme.Dict["AccentButton"], Margin = new Thickness(0, 0, 6, 6) };
                once.Click += (s, e) => Guard(() => RunOnce(r));
                btns.Children.Add(once);
            }
            if (!r.Booster)
            {
                var sim = new Button { Content = "จำลองรายการนี้", Margin = new Thickness(0, 0, 6, 6), ToolTip = "ดูว่าจะเปลี่ยนอะไรในแท็บ บันทึก โดยไม่แก้เครื่อง" };
                sim.Click += (s, e) => Guard(() => RunRow(r, true, true, showLog: true));
                btns.Children.Add(sim);
            }
            _detail.Children.Add(btns);
        }

        private UIElement ParamEditor(Row r, string key)
        {
            var sp = new StackPanel { Margin = new Thickness(0, 0, 0, 10) };
            object v = r.P[key];
            object def = r.T.Params[key];
            if (def is bool || v is bool)
            {
                var cb = new CheckBox { Content = key, IsChecked = P.ToBool(v) };
                AutomationProperties.SetName(cb, r.T.Name + ": " + key);
                cb.Click += (s, e) => { if (_busy) return; r.P[key] = cb.IsChecked == true; MarkCustom(); };
                sp.Children.Add(cb);
                return sp;
            }
            // ค่าที่มีตัวเลือกตายตัว -> ปุ่มเลือก (กันพิมพ์ผิด) — ค่าที่ไม่อยู่ในรายการ (เช่น affinity 0xFFFF) ยังใช้ช่องพิมพ์
            var opts = Choices(r.T.Id, key);
            string cur = Convert.ToString(v, CultureInfo.InvariantCulture) ?? "";
            if (def is string && opts != null && (cur == "" || opts.Any(o => string.Equals(o.Key, cur, StringComparison.OrdinalIgnoreCase))))
            {
                sp.Children.Add(new TextBlock { Text = key, Foreground = Theme.Muted, FontSize = 12.5, Margin = new Thickness(0, 0, 0, 5) });
                var wrap = new WrapPanel();
                string group = "p_" + r.T.Id + "_" + key;
                foreach (var o in opts)
                {
                    var rb = new RadioButton { Content = o.Value, Tag = o.Key, GroupName = group, Style = (Style)Theme.Dict["Tab"], IsChecked = string.Equals(o.Key, cur, StringComparison.OrdinalIgnoreCase) };
                    AutomationProperties.SetName(rb, key + ": " + o.Value);
                    rb.Checked += (s, e) => { if (_busy || _suppress) return; r.P[key] = (string)((RadioButton)s).Tag; MarkCustom(); };
                    wrap.Children.Add(rb);
                }
                var box = Glass.Card(wrap, new Thickness(0), 19, 0x08); box.Padding = new Thickness(4); box.HorizontalAlignment = HorizontalAlignment.Left;
                sp.Children.Add(box);
                return sp;
            }
            var lbl = new TextBlock { Text = key, Foreground = Theme.Muted, FontSize = 12.5, Margin = new Thickness(0, 0, 0, 3) };
            sp.Children.Add(lbl);
            var tb = new TextBox();
            AutomationProperties.SetName(tb, r.T.Name + ": " + key);
            AutomationProperties.SetLabeledBy(tb, lbl);
            var err = new TextBlock { Foreground = Theme.High, FontSize = 12, Visibility = Visibility.Collapsed, TextWrapping = TextWrapping.Wrap };
            if (def is IList || v is IList)
            {
                tb.AcceptsReturn = true; tb.TextWrapping = TextWrapping.NoWrap; tb.MinHeight = 60; tb.MaxHeight = 180; tb.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
                tb.Text = string.Join("\r\n", new P(new JObj { ["x"] = v }).List("x"));
                sp.Children.Add(new TextBlock { Text = "(หนึ่งรายการต่อบรรทัด)", Foreground = Theme.Muted, FontSize = 12 });
            }
            else if (def is JObj || v is JObj)
            {
                tb.AcceptsReturn = true; tb.TextWrapping = TextWrapping.NoWrap; tb.MinHeight = 60; tb.MaxHeight = 220; tb.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
                tb.Text = string.Join("\r\n", ((JObj)v ?? new JObj()).Select(kv => kv.Key + "=" + (kv.Value is bool b ? (b ? "true" : "false") : Convert.ToString(kv.Value, CultureInfo.InvariantCulture))));
                sp.Children.Add(new TextBlock { Text = "(key=value หนึ่งค่าต่อบรรทัด)", Foreground = Theme.Muted, FontSize = 12 });
            }
            else tb.Text = v is double d ? d.ToString("R", CultureInfo.InvariantCulture) : Convert.ToString(v, CultureInfo.InvariantCulture);

            tb.TextChanged += (s, e) =>
            {
                if (_busy) return;
                string text = tb.Text;
                string problem = null;
                object nv = null;
                if (def is long)
                {
                    if (text.Trim() == "" && key.Contains("Preference") || text.Trim() == "" && key == "BoostMode") nv = "";
                    else if (long.TryParse(text.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out long l)) nv = l;
                    else if (text.Trim().StartsWith("0x", StringComparison.OrdinalIgnoreCase) && long.TryParse(text.Trim().Substring(2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out long hx)) nv = hx;
                    else problem = "ต้องเป็นจำนวนเต็ม";
                }
                else if (def is double)
                {
                    if (double.TryParse(text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out double dd)) nv = dd; else problem = "ต้องเป็นตัวเลข (ใช้ . เป็นจุดทศนิยม)";
                }
                else if (def is IList)
                    nv = text.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries).Select(x => x.Trim()).Where(x => x != "").Cast<object>().ToList();
                else if (def is JObj)
                {
                    var o = new JObj();
                    foreach (var line in text.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
                    {
                        int i = line.IndexOf('=');
                        if (i <= 0) { problem = "บรรทัด '" + line + "' ต้องเป็น key=value"; break; }
                        o[line.Substring(0, i).Trim()] = line.Substring(i + 1).Trim();
                    }
                    nv = o;
                }
                else nv = text;
                if (problem != null) { tb.BorderBrush = Theme.High; err.Text = problem + " — ยังใช้ค่าเดิม"; err.Visibility = Visibility.Visible; return; }
                tb.BorderBrush = Theme.Line; err.Visibility = Visibility.Collapsed;
                r.P[key] = nv;
                MarkCustom();
            };
            sp.Children.Add(tb);
            sp.Children.Add(err);
            return sp;
        }

        // ================================================================ actions
        private void CheckStatus() => CheckStatus(null);

        private void CheckStatus(Action then)
        {
            var snapshot = _rows.Select(r => new { r, p = r.P.Clone() }).ToList();
            var states = new Dictionary<Row, string>();
            RunBusy("กำลังตรวจสถานะ...", () =>
            {
                var applied = AppliedIds();
                foreach (var s in snapshot) states[s.r] = ComputeState(s.r.T, s.p, applied);
            }, () =>
            {
                foreach (var kv in states) SetState(kv.Key, kv.Value);
                Fmo.Log($"ตรวจสถานะ: ใช้แล้ว {states.Count(x => x.Value == Engine.StOn)} / บางส่วน {states.Count(x => x.Value == Engine.StPartial)} / {states.Count} รายการ", LogLevel.OK);
                if (_sel != null) ShowDetail(_sel);
                if (then != null) Dispatcher.BeginInvoke(then, DispatcherPriority.Background);
            }, showLog: false);
        }

        /// <summary>tweak ที่เคย apply แต่ถูก Windows Update เปลี่ยนกลับ</summary>
        private void CheckDrift(bool quietIfNone)
        {
            List<Drift.Item> items = null;
            RunBusy("ตรวจค่าที่ถูกเปลี่ยนกลับ...", () => items = Drift.Check(), () =>
            {
                if (items == null) return;
                if (items.Count == 0) { if (!quietIfNone) Notify("ไม่มี tweak ที่ถูก Windows เปลี่ยนกลับ", LogLevel.OK); return; }
                Fmo.Log(Drift.Describe(items).Replace("\n", "  "), LogLevel.WARN);
                var fs = items.Select(i => new Finding(i.State == Engine.StPartial ? "WARN" : "BAD", i.T.Category, $"{i.T.Name} [{i.T.Id}] — ตอนนี้: {i.State}", string.IsNullOrEmpty(i.AppliedBuild) ? "" : "apply ไว้ตอน build " + i.AppliedBuild)).ToList();
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    var w = new FindingsWindow(this, "ค่าถูกเปลี่ยนกลับ", fs, Drift.Describe(items).Split('\n')[0] + "\nมักเกิดหลัง Windows Update / feature update / ติดตั้ง driver ใหม่", "ใช้อีกครั้ง (" + items.Count + ")");
                    if (w.ShowDialog() == true)
                        RunBusy("กำลังใช้ค่าอีกครั้ง...", () => Drift.Reapply(items), () => Dispatcher.BeginInvoke(new Action(CheckStatus), DispatcherPriority.Background));
                }), DispatcherPriority.Background);
            }, showLog: !quietIfNone);
        }

        private void ShowFindings(string title, List<Finding> f, string header = null)
        {
            if (f == null) return;
            Dispatcher.BeginInvoke(new Action(() => new FindingsWindow(this, title, f, header).Show()), DispatcherPriority.Background);
        }

        /// <summary>ใช้ชุด: ใช้รายการที่ติ๊กไว้และยังไม่ได้ใช้ (ยืนยันครั้งเดียว — รวมคำเตือนความเสี่ยงสูงไว้ในกล่องเดียวกัน)</summary>
        private void DoApply()
        {
            bool dry = _dry.IsChecked == true;
            var sel = _rows.Where(IsPending).ToList();
            if (sel.Count == 0) { Notify(_rows.Any(r => r.En && !r.Booster) ? "ทุกรายการที่ติ๊กไว้ใช้กับเครื่องแล้ว" : "ยังไม่ได้ติ๊กรายการ — ติ๊กช่องหน้ารายการ หรือเลือกชุด ปลอดภัย / สมดุล / สุดขีด", LogLevel.INFO, log: false); return; }
            var high = sel.Where(r => r.T.Risk == "High").ToList();
            int reboot = sel.Count(r => r.T.Reboot);
            bool rp = _rp.IsChecked == true;
            if (!dry)
            {
                string msg = $"ใช้ {sel.Count} รายการที่ติ๊กไว้กับเครื่องนี้?" +
                             (high.Count > 0 ? "\n\nความเสี่ยงสูง — ลดความปลอดภัยของระบบ:\n" + string.Join("\n", high.Select(h => "• " + h.T.Name)) : "") +
                             (reboot > 0 ? $"\n\n{reboot} รายการต้องรีสตาร์ตเครื่องถึงจะมีผลเต็มที่" : "") +
                             "\n\n" + (rp ? "สร้าง Restore Point ก่อน · " : "") + "ทุกการเปลี่ยนมี backup — ย้อนได้ที่ปุ่ม กู้คืน · กด หยุด ระหว่างทำได้";
                if (!Confirm(msg, $"ใช้ {sel.Count} รายการ", icon: high.Count > 0 ? MessageBoxImage.Warning : MessageBoxImage.Question)) return;
            }
            var ids = new HashSet<string>(sel.Select(r => r.T.Id));
            var cfg = Engine.FullConfig(_rows.ToDictionary(r => r.T.Id, r => ids.Contains(r.T.Id)), _rows.ToDictionary(r => r.T.Id, r => r.P), _preset ?? "Custom", rp, Fmo.FiveMRoot ?? "");
            Engine.ApplyResult res = null;
            RunBusy(dry ? "กำลังจำลอง..." : "กำลังใช้ชุด...", () => res = Engine.ApplyConfig(cfg, dry, !rp, () => _cancel, (i, n, name) => Progress($"{i}/{n} — {name}", (i - 1) / (double)Math.Max(1, n))), () =>
            {
                if (!dry) SaveLast();   // ปรับจริงแล้ว -> จำไว้ (กรณีรีสตาร์ตเครื่องโดยไม่ได้ปิดโปรแกรม)
                if (res != null)
                {
                    int ok = res.Results.Count(x => (string)x.Value == "OK"), part = res.Results.Count(x => (string)x.Value == "Partial"), fail = res.Results.Count(x => (string)x.Value == "Failed"), skip = res.Results.Count(x => (string)x.Value == "Skipped");
                    string sum = dry ? $"จำลอง {res.Results.Count} รายการแล้ว — ดูสิ่งที่จะเปลี่ยนในแท็บ บันทึก" : $"ใช้แล้ว {ok + part} รายการ" + (fail > 0 ? $" · ไม่สำเร็จ {fail}" : "") + (skip > 0 ? $" · ข้าม {skip}" : "");
                    Notify(sum, fail > 0 ? LogLevel.WARN : LogLevel.OK, fail + skip > 0 || dry ? "ดูบันทึก" : null, ShowLog, 8, log: false);
                }
                if (res != null && res.NeedReboot && !dry) ThaiBox.Show(this, "เสร็จแล้ว — บางรายการต้องรีสตาร์ตเครื่องเพื่อให้มีผลเต็มที่", Fmo.Brand, MessageBoxButton.OK, MessageBoxImage.Information);
                if (!dry) Dispatcher.BeginInvoke(new Action(CheckStatus), DispatcherPriority.Background);
            }, cancellable: true);
        }

        /// <summary>
        /// กดสวิตช์ของแถว: เปิด = ใช้รายการนี้ทันที (มี backup), ปิด = ย้อนเป็นค่าก่อนใช้โปรแกรม — ไม่เปลี่ยนติ๊ก (ชุด)
        /// สวิตช์ตั้งตามสถานะจริงหลังทำเสร็จ (ล้มเหลว = เด้งกลับ / จำลอง = กลับเหมือนเดิม)
        /// </summary>
        private void ToggleRow(Row r, bool on)
        {
            bool dry = _dry.IsChecked == true;
            if (on && !dry && r.T.Risk == "High" &&
                !Confirm($"'{r.T.Name}' ความเสี่ยงสูง — ลดความปลอดภัยของระบบ\n\n{Summary(r.T.Desc)}\n\nใช้กับเครื่องตอนนี้เลยไหม? (ย้อนได้ด้วยการปิดสวิตช์)", "ใช้เลย", icon: MessageBoxImage.Warning))
            { r.Cb.IsChecked = r.On; return; }
            RunRow(r, on, dry, showLog: false);
        }

        /// <summary>งานครั้งเดียว (ล้าง cache / Temp / flush DNS)</summary>
        private void RunOnce(Row r)
        {
            bool dry = _dry.IsChecked == true;
            if (!dry && r.T.Id == "fivem.cache" && !Confirm("ล้าง Cache FiveM?\n\nต้องปิดเกมก่อน — เข้าเซิร์ฟเวอร์ครั้งถัดไปจะโหลดนานขึ้น", "ล้าง cache")) return;
            if (!dry && r.T.Id == "sys.temp" && !Confirm("ล้างไฟล์ชั่วคราว (Temp)?\n\nลบถาวร — ไฟล์ที่โปรแกรมอื่นใช้อยู่จะถูกข้ามเอง", "ล้าง Temp")) return;
            RunRow(r, true, dry, showLog: dry);
        }

        /// <summary>ใช้ / ย้อน tweak เดียว แล้วตรวจสถานะเฉพาะแถวนั้น (เร็วกว่าตรวจทั้งหมด) + แจ้งผลพร้อมปุ่มย้อน</summary>
        /// <param name="showLog">false = ไม่สลับไปแท็บบันทึก (กดสวิตช์) — ยกเว้นมีปัญหา</param>
        private void RunRow(Row r, bool on, bool dry, bool showLog)
        {
            var p = r.P.Clone();
            string result = null, state = null;
            string verb = dry ? "กำลังจำลอง: " : on ? (r.OneShot ? "กำลังทำ: " : "กำลังใช้: ") : "กำลังย้อนกลับ: ";
            RunBusy(verb + r.T.Name, () =>
            {
                if (on) result = Engine.RunSingle(r.T.Id, p, dry);
                else result = Backup.RevertTweak(r.T.Id) ? "OK" : "Failed";
                if (!dry) state = ComputeState(r.T, p, AppliedIds());
            }, () =>
            {
                if (dry)
                {
                    SetState(r, r.St);   // สวิตช์กลับเป็นสถานะจริง (จำลองไม่แก้เครื่อง)
                    ShowLog();
                    Notify($"จำลอง '{r.T.Name}' แล้ว — สิ่งที่จะเปลี่ยนอยู่ในแท็บ บันทึก (ไม่ได้แก้เครื่อง)", LogLevel.INFO, log: false);
                    return;
                }
                if (state != null) SetState(r, state);
                bool ok = result == "OK" || result == "Partial";
                if (on && ok)
                {
                    string done = r.OneShot ? $"ทำ '{r.T.Name}' แล้ว" : $"ใช้ '{r.T.Name}' แล้ว" + (result == "Partial" ? " (บางส่วน)" : "");
                    if (r.T.Reboot) done += " — รีสตาร์ตเครื่องเพื่อให้มีผลเต็มที่";
                    Notify(done, r.T.Reboot || result == "Partial" ? LogLevel.WARN : LogLevel.OK, r.HasSwitch ? "ย้อน" : null, () => Guard(() => RunRow(r, false, false, false)), 8, log: false);
                }
                else if (!on && ok) Notify($"ย้อน '{r.T.Name}' กลับเป็นค่าเดิมแล้ว", LogLevel.OK, "ใช้อีกครั้ง", () => Guard(() => ToggleRow(r, true)), 8, log: false);
                else if (result == "Skipped") { ShowLog(); Notify($"ข้าม '{r.T.Name}' — ดูเหตุผลในแท็บ บันทึก", LogLevel.WARN, log: false); }
                else { ShowLog(); Notify(on ? $"ใช้ '{r.T.Name}' ไม่สำเร็จ — ดูสาเหตุในแท็บ บันทึก" : $"ย้อน '{r.T.Name}' ไม่ได้ — ดูสาเหตุในแท็บ บันทึก", LogLevel.WARN, log: false); }
                if (r.Cb != null) r.Cb.IsChecked = r.On;
                if (_sel == r) ShowDetail(r);
                SaveLast();
            }, showLog: showLog, readOnly: false);
        }

        private void ShowRestore()
        {
            new RestoreWindow(this, (msg, work) => RunBusy(msg, work, () => Dispatcher.BeginInvoke(new Action(CheckStatus), DispatcherPriority.Background))).Show();
        }

        private void DoBoost()
        {
            var pa = _rows.Where(r => r.T.Category == "Booster").ToDictionary(r => r.T.Id, r => r.P.Clone());
            var en = _rows.Where(r => r.T.Category == "Booster" && r.En).Select(r => r.T.Id).ToList();
            if (en.Count == 0) { Notify("ยังไม่ได้ติ๊กรายการในหมวด Game Booster — จะทำแค่ flush DNS (ติ๊กได้ที่หมวด Game Booster)", LogLevel.INFO, "ไปที่หมวด", () => { foreach (var rb in FindSide("Booster")) rb.IsChecked = true; }, 8, log: false); }
            if (en.Contains("booster.killbg") && !Confirm("Game Booster จะปิดโปรแกรมเหล่านี้ (งานที่ยังไม่ save จะหาย):\n" + string.Join(", ", new P(pa["booster.killbg"]).List("Processes")) + "\n\nทำต่อไหม?", "ปิดโปรแกรมแล้วเร่งเกม", icon: MessageBoxImage.Warning)) return;
            RunBusy("Game Booster...", () => Engine.Boost(pa, en), () => Notify("เร่งเกมแล้ว — เปิดเกมได้เลย", LogLevel.OK, log: false));
        }

        private IEnumerable<RadioButton> FindSide(string key) =>
            _list == null ? Enumerable.Empty<RadioButton>() : _badges.TryGetValue(key, out var b) ? new[] { FindParent<RadioButton>(b) }.Where(x => x != null) : Enumerable.Empty<RadioButton>();

        private static T FindParent<T>(DependencyObject d) where T : DependencyObject
        {
            while (d != null) { if (d is T t) return t; d = d is Visual ? VisualTreeHelper.GetParent(d) ?? LogicalTreeHelper.GetParent(d) : LogicalTreeHelper.GetParent(d); }
            return null;
        }

        private void RunSingleTool(string id, JObj over, string msg, string done = null) =>
            RunBusy(msg, () => Engine.RunSingle(id, over, false), () => { if (done != null) Notify(done, LogLevel.OK, log: false); Dispatcher.BeginInvoke(new Action(CheckStatus), DispatcherPriority.Background); });

        // ================================================================ FPS: ประวัติ / กระตุก / profiler / จำกัด FPS / mods
        private void ShowFpsHistory()
        {
            List<FpsHistory.Point> pts = null; List<Finding> f = null, st = null;
            RunBusy("กำลังอ่านประวัติ FPS...", () => { pts = FpsHistory.Points(); f = FpsHistory.Findings(pts); st = pts.Count > 0 ? Stutter.Findings() : null; },
                () => { if (pts != null) Dispatcher.BeginInvoke(new Action(() => new FpsHistoryWindow(this, pts, f, st).Show()), DispatcherPriority.Background); }, showLog: false);
        }

        private void ShowStutter()
        {
            List<Finding> f = null;
            RunBusy("กำลังวิเคราะห์การกระตุก...", () => f = Stutter.Findings(), () => ShowFindings("ทำไมเกมสะดุด", f,
                "Auto mode จับเวลาที่เฟรมกระตุก (PresentMon) แล้วดูว่าในวินาทีนั้นมีโปรแกรมไหนแย่ง CPU / การ์ดจอ / ดิสก์ หรือ driver / VRAM / ความร้อนมีปัญหา — ผู้ต้องสงสัย = สิ่งที่เกิดตอนกระตุกบ่อยกว่าตอนปกติชัดเจน · กราฟ FPS ดูได้ที่ ประวัติ FPS"), showLog: false);
        }

        private ProfilerWindow _profiler;

        private void ProfilerTool()
        {
            if (_profiler != null && _profiler.IsLoaded) { _profiler.Activate(); return; }
            _profiler = new ProfilerWindow(this, AnalyzeProfile);
            _profiler.Show();
        }

        private void AnalyzeProfile(string file)
        {
            ScriptProfiler.Report rep = null;
            RunBusy("กำลังอ่านไฟล์ profiler...", () => rep = ScriptProfiler.Analyze(file), () =>
            {
                if (rep == null) return;
                var f = ScriptProfiler.Findings(rep);
                Fmo.Log($"profiler: สคริปต์รวม {rep.ScriptMsPerFrame:0.00} ms/เฟรม · หนักสุด {(rep.Resources.Count > 0 ? rep.Resources[0].Name + $" {rep.Resources[0].MsPerFrame:0.00} ms/เฟรม" : "-")}", LogLevel.OK);
                var r = rep;
                Dispatcher.BeginInvoke(new Action(() =>
                    new FindingsWindow(this, "สคริปต์ไหนกิน FPS", f,
                        "จาก FiveM profiler — ms/เฟรม = เวลาที่ resource ใช้ต่อ 1 เฟรม (60 FPS มีเวลาเฟรมละ 16.7 ms) · เกณฑ์ 'ควรดู' ≥ 0.5 ms และ 'ควรแก้' ≥ 2 ms เป็นเกณฑ์ของ FrameX",
                        null, "ปิด", r.Resources.Count > 0 ? "คัดลอกส่งแอดมิน" : null, () => ScriptProfiler.AdminText(r)).Show()), DispatcherPriority.Background);
            }, showLog: false);
        }

        private void FpsCapTool()
        {
            (int cap, string why) sug = (0, "");
            RunBusy("กำลังคำนวณค่าที่แนะนำ...", () => sug = FpsCap.Suggest(),
                () => Dispatcher.BeginInvoke(new Action(() => Guard(() => FpsCapAsk(sug.cap, sug.why))), DispatcherPriority.Background), showLog: false);
        }

        private void FpsCapAsk(int cap, string why)
        {
            bool nvidia = (Fmo.Win.Gpu ?? "").ToUpperInvariant().Contains("NVIDIA");
            var row = _rows.First(r => r.T.Id == "gpu.nvidia");
            var w = new FpsCapWindow(this, cap, why, nvidia, row.P.Str("ProfileName") ?? "FiveM", Nvidia.FrlMax);
            if (w.ShowDialog() != true || !nvidia) return;
            int fps = w.Fps;
            var p = row.P.Clone(); p["MaxFps"] = (long)fps;
            row.P["MaxFps"] = (long)fps;
            MarkCustom();
            if (_sel == row) ShowDetail(row);
            string res = null;
            RunBusy("กำลังตั้ง Max Frame Rate...", () => { Tools.EnsureNpi(Confirm); res = Engine.RunSingle("gpu.nvidia", p, false); }, () =>
            {
                if (res == "OK") Notify(fps == 0 ? "ยกเลิกการจำกัด FPS แล้ว" : $"จำกัด FPS ที่ {fps} แล้ว — เปิด FiveM ใหม่เพื่อให้มีผล", LogLevel.OK);
                else if (res != null) { ShowLog(); Notify("ตั้ง Max Frame Rate ไม่สำเร็จ — ดูสาเหตุในแท็บ บันทึก", LogLevel.WARN, log: false); }
                SaveLast();
                Dispatcher.BeginInvoke(new Action(CheckStatus), DispatcherPriority.Background);
            });
        }

        private void ModsOff()
        {
            var mods = FiveMInsight.ModsState();
            if (mods.Active == 0) { Notify("ไม่มี mods ในโฟลเดอร์ FiveM.app\\mods", LogLevel.INFO); return; }
            string list = string.Join("\n", mods.Files.Take(8).Select(x => $"• {x.name} ({x.bytes / 1048576.0:0} MB)")) + (mods.Files.Count > 8 ? $"\n… และอีก {mods.Files.Count - 8} รายการ" : "");
            if (!Confirm($"ย้าย mods ฝั่ง client {mods.Active} รายการ ({mods.ActiveBytes / 1073741824.0:0.0} GB) ไปพักไว้?\n\n{list}\n\nไม่ลบ — เปิดคืนได้ที่หน้า เครื่องมือ · ต้องปิด FiveM ก่อน", "ย้าย mods ออก")) return;
            RunBusy("กำลังปิด mods...", () => FiveMInsight.SetMods(false), () => Notify("ปิด mods แล้ว — เปิดคืนได้ที่หน้า เครื่องมือ > FiveM", LogLevel.OK, log: false));
        }

        /// <summary>เมนูกระจกมืด (ContextMenu อยู่นอก visual tree ของหน้าต่าง ต้องใส่ธีมเอง) — ใช้กับเมนูคลิกขวาของแถว</summary>
        private ContextMenu NewMenu()
        {
            var m = new ContextMenu { FontFamily = Theme.Font, FontSize = 13 };
            m.Resources.MergedDictionaries.Add(Theme.Dict);
            m.Opened += (s, e) => Anim.Pop((FrameworkElement)s, 0.92, 360);
            return m;
        }

        // ================================================================ หน้าเครื่องมือ (แทนเมนูยาว)
        private static ToolsPage.Tool Tool(string icon, string title, string desc, Action run, string keywords = null, bool primary = false, string badge = null) =>
            new ToolsPage.Tool { Icon = icon, Title = title, Desc = desc, Run = run, Keywords = keywords, Primary = primary, Badge = badge };

        private ToolsPage.Tool Choice(string icon, string title, string desc, params (string label, Action run)[] choices) =>
            new ToolsPage.Tool { Icon = icon, Title = title, Desc = desc, Choices = choices.Where(c => c.label != null).Select(c => new KeyValuePair<string, Action>(c.label, () => Guard(c.run))).ToList() };

        private static ToolsPage.Tool Switch(string icon, string title, string desc, bool on, Action<bool> set, string badge = null) =>
            new ToolsPage.Tool { Icon = icon, Title = title, Desc = desc, On = on, Toggle = set, Badge = badge };

        /// <summary>การ์ดทั้งหมดของหน้าเครื่องมือ (สร้างใหม่ทุกครั้งที่เปิดหน้า — สถานะเป็นค่าปัจจุบัน)</summary>
        private List<ToolsPage.Group> ToolGroups()
        {
            Action G(Action a) => () => Guard(a);
            var groups = new List<ToolsPage.Group>();
            var ap = AutoPlay.Load();
            bool watchOn = false; try { watchOn = Tasks.Exists(Fmo.TaskFolder, Catalog.TaskAutoBoost); } catch { }
            string needWatch = watchOn ? null : "ต้องเปิด Auto mode";

            groups.Add(new ToolsPage.Group("FPS และการกระตุก", "จากการเล่นจริง — Auto mode (รายการ auto.watch) เก็บให้ทุกครั้งที่เล่นเกิน 3 นาที" + (FrameMeter.Available ? "" : " · ตัวเลข FPS ต้องมี PresentMon (ดูกลุ่ม ระหว่างเล่น)"))
                .Add(Tool("", "ประวัติ FPS", "กราฟ FPS ทุกครั้งที่เล่น แยกเซิร์ฟเวอร์ · ก่อน/หลังอัปเดต driver หรือเปลี่ยน tweak", G(ShowFpsHistory), "fps history กราฟ", true, needWatch))
                .Add(Tool("", "ทำไมเกมสะดุด", "โปรแกรม / driver / VRAM / ความร้อนที่เกิดพร้อมกับเฟรมกระตุก", G(ShowStutter), "stutter กระตุก lag", false, needWatch))
                .Add(Tool("", "สคริปต์ไหนของเซิร์ฟเวอร์กิน FPS", "อ่านผล FiveM profiler (F8) แล้วสรุปให้ คัดลอกส่งแอดมินได้", G(ProfilerTool), "profiler script resource แอดมิน"))
                .Add(Tool("", "จำกัด FPS ให้นิ่ง", "แนะนำค่าตามจอและ FPS ที่เครื่องทำได้จริง (ตั้งให้อัตโนมัติบนการ์ด NVIDIA)", G(FpsCapTool), "fps cap limit max frame rate nvidia"))
                .Add(Tool("", "สรุปการเล่นจริง", "ปัญหาที่เกิดซ้ำ: FPS / VRAM / ความร้อน / NUI / DPC", G(() => { List<Finding> f = null; RunBusy("กำลังอ่านสรุปการเล่น...", () => f = PlayStats.Recurring(), () => ShowFindings("สรุปการเล่นจริง", f, "Auto mode เก็บ FPS / VRAM / ความร้อน / NUI / DPC ทุกครั้งที่เล่นเกิน 3 นาที แล้วหาปัญหาที่เกิดซ้ำ"), showLog: false); }), "play stats vram", false, needWatch))
                .Add(Tool("", "Live monitor", "GPU / VRAM / CPU / ความร้อนแบบสด เปิดค้างไว้ระหว่างเล่นได้", G(() => new MonitorWindow(this).Show()), "monitor gpu cpu temp อุณหภูมิ")));

            groups.Add(new ToolsPage.Group("ตรวจเครื่อง")
                .Add(Tool("", "สุขภาพเครื่อง", "สรุปทุกอย่างในหน้าเดียว เรียงตามความด่วน พร้อมปุ่มแก้", G(ShowHealth), "health ตรวจ", true))
                .Add(Tool("", "ตรวจเครื่อง + แนะนำ tweak", "ดูสเป็กแล้วติ๊กชุดที่เหมาะให้ (ยังไม่แก้เครื่อง)", G(ShowDiagnostics), "diagnostics แนะนำ"))
                .Add(Tool("", "Crash ของ FiveM", "30 วันล่าสุด: process ที่ล่ม + module ที่ทำให้ล่ม, TDR / WHEA", G(() => { List<Finding> f = null; RunBusy("กำลังวิเคราะห์ crash...", () => f = Doctor.Crashes(30), () => ShowFindings("Crash ของ FiveM", f, "จาก Windows Event Log (process ที่ล่ม + module ที่ทำให้ล่ม), TDR/WHEA และ log ของ FiveM"), showLog: false); }), "crash ล่ม หลุด"))
                .Add(Tool("", "ค่าที่ Windows เปลี่ยนกลับ", "tweak ที่ถูกคืนค่าหลัง Windows Update / ลง driver ใหม่", G(() => CheckDrift(quietIfNone: false)), "drift update"))
                .Add(Tool("", "โปรแกรมที่ชนกับ FiveM", "ตัวที่ทำให้ crash / FPS ตก / Wi-Fi หลุด (ตรวจจากที่เปิดอยู่ตอนนี้)", G(() => { List<Finding> f = null; RunBusy("กำลังตรวจโปรแกรมที่เปิดอยู่...", () => f = Conflicts.Scan(), () => ShowFindings("โปรแกรมที่ชนกับ FiveM", f, "ตรวจจากโปรแกรมที่เปิดอยู่ตอนนี้ — เปิดโปรแกรมที่ใช้ตอนเล่นตามปกติก่อนตรวจ"), showLog: false); }), "conflict overlay antivirus"))
                .Add(Tool("", "โปรแกรมเปิดพร้อม Windows", "เลือกเปิด/ปิดทีละตัว (Startup apps)", G(() => new StartupWindow(this).ShowDialog()), "startup boot"))
                .Add(Tool("", "ความเข้ากันได้ของเครื่องนี้", "จำลองทุก tweak (ไม่แก้เครื่อง) — ส่งผลให้ผู้พัฒนาถ้ามีรายการผิดพลาด", G(CompatCheck), "compat ทดสอบ")));

            groups.Add(new ToolsPage.Group("วัดผล", "เปิด FiveM เข้าเซิร์ฟเวอร์ แล้วยืนจุดเดิม/ขับเส้นทางเดิมทุกรอบ — กด หยุด ระหว่างวัดได้")
                .Add(Choice("", "วัด FPS (3 รอบ × 40 วินาที)", "เทียบก่อน/หลังปรับ พร้อม GPU / VRAM / ความร้อน / DPC",
                    ("ก่อนปรับ", () => Bench("before", 3, 40)), ("หลังปรับ", () => Bench("after", 3, 40)),
                    ("ตั้งชื่อเอง…", () => { string l = InputWindow.Ask(this, "วัด FPS", "ชื่อการวัด (เช่น hags-on, 1440p, server-x) — จะเทียบกับการวัดครั้งก่อนให้อัตโนมัติ", "test", s => s == "" ? "ใส่ชื่อการวัด" : null, "เริ่มวัด"); if (l != null) Bench(l, 3, 40); })))
                .Add(Tool("", "A/B test ทีละ tweak", "สลับเปิด/ปิดระหว่างเล่น แล้วบอกว่าช่วยจริงไหม", G(AbTest), "ab test เทียบ"))
                .Add(Tool("", "ทดสอบ ping ไปเซิร์ฟเวอร์", "ping / jitter / packet loss ไปยัง IP หรือ cfx.re/join", G(NetTest), "ping network อินเทอร์เน็ต"))
                .Add(Tool("", "ความเร็ว DNS", "วัด DNS แต่ละเจ้า แล้วเลือกตัวที่เร็วที่สุดให้", G(DnsTest), "dns อินเทอร์เน็ต"))
                .Add(Tool("", "รายงาน HTML", "สรุปเครื่อง + ผลวัดทั้งหมดในไฟล์เดียว", G(() => { string f = null; RunBusy("กำลังสร้างรายงาน...", () => f = Tools.Report(), () => { if (f != null) Process.Start(new ProcessStartInfo(f) { UseShellExecute = true }); }); }), "report")));

            var fivem = new ToolsPage.Group("เซิร์ฟเวอร์ และ FiveM")
                .Add(Tool("", "เซิร์ฟเวอร์ของฉัน", "บันทึกเซิร์ฟเวอร์ที่เล่นบ่อย ตั้งกราฟิกตามเซิร์ฟเวอร์แล้วเข้าเลย", G(() => new ServerWindow(this, PlayServer).Show()), "server เซิร์ฟเวอร์", true))
                .Add(Tool("", "แนะนำกราฟิกในเกม", "ทีละรายการตามเครื่องนี้ (gta5_settings.xml) — ชื่อตรงกับเมนูในเกม", G(ShowGfxAdvice), "graphics กราฟิก settings", true))
                .Add(Choice("", "กราฟิกสำเร็จรูป", "ตั้ง gta5_settings.xml ทั้งชุด (backup ไฟล์เดิมอัตโนมัติ · ต้องปิดเกม)",
                    new[] { "Auto", "FPS", "Competitive", "Balanced" }.Select(pr => (pr == "Auto" ? "อัตโนมัติ" : pr, (Action)(() => GfxPreset(pr)))).ToArray()))
                .Add(Tool("", "วิเคราะห์เซิร์ฟเวอร์", "กระตุกเพราะเครื่องหรือเซิร์ฟเวอร์ · เวลาเข้าเซิร์ฟเวอร์ · SCRIPT ERROR (30 วัน)", G(() => { List<Finding> f = null; RunBusy("กำลังอ่าน log ของ FiveM...", () => f = FiveMInsight.ServerFindings(30), () => ShowFindings("วิเคราะห์เซิร์ฟเวอร์ (30 วัน)", f, "อ่านจาก log ของ FiveM: เวลาเข้าเซิร์ฟเวอร์แต่ละขั้น, SCRIPT ERROR แยก resource, เกมค้างเพราะสคริปต์, asset ที่โหลดระหว่างเล่น และไฟล์ที่ดาวน์โหลดจากเซิร์ฟเวอร์ไม่สำเร็จ"), showLog: false); }), "server log loading"))
                .Add(Tool("", "คัดลอกรายงานส่งแอดมิน", "วางใน Discord ของเซิร์ฟเวอร์ได้เลย (ไม่มี IP / ชื่อบัญชี)", G(CopyAdmin), "admin discord"))
                .Add(Tool("", "รวมไฟล์ crash เป็น zip", "บน Desktop สำหรับส่งแอดมิน / ทีม FiveM", G(MakeBundle), "crash zip dump"));
            int plugOn = 0, plugOff = 0; try { (plugOn, plugOff) = FiveMInsight.PluginsState(); } catch { }
            if (plugOn > 0 || plugOff > 0)
                fivem.Add(Choice("", "ReShade / ENB", plugOn > 0 ? $"plugins {plugOn} รายการ — ปิดเพื่อเทียบ FPS (ย้ายออก ไม่ลบ)" : $"ปิดไว้ {plugOff} รายการ",
                    (plugOn > 0 ? "ปิด (ย้ายออก)" : null, () => { if (Confirm("ย้ายไฟล์ใน FiveM.app\\plugins ไปพักไว้?\n\nไม่ลบ — เปิดคืนได้ที่การ์ดเดิม · ต้องปิด FiveM ก่อน", "ย้ายออก")) RunBusy("กำลังปิด plugins...", () => FiveMInsight.SetPlugins(false), () => Notify("ปิด ReShade/ENB แล้ว", LogLevel.OK, log: false)); }),
                    (plugOff > 0 ? $"เปิดคืน ({plugOff})" : null, () => RunBusy("กำลังเปิด plugins...", () => FiveMInsight.SetPlugins(true), () => Notify("เปิด ReShade/ENB คืนแล้ว", LogLevel.OK, log: false)))));
            FiveMInsight.ModsInfo mods = null;
            try { mods = FiveMInsight.ModsState(); } catch { }
            if (mods != null && (mods.Active > 0 || mods.Disabled > 0))
                fivem.Add(Choice("", "Mods ฝั่ง client", mods.Active > 0 ? $"{mods.Active} รายการ ({mods.ActiveBytes / 1073741824.0:0.0} GB) — ปิดเพื่อเทียบ FPS (ย้ายออก ไม่ลบ)" : $"ปิดไว้ {mods.Disabled} รายการ",
                    (mods.Active > 0 ? "ปิด mods" : null, ModsOff),
                    (mods.Disabled > 0 ? $"เปิดคืน ({mods.Disabled})" : null, () => RunBusy("กำลังเปิด mods...", () => FiveMInsight.SetMods(true), () => Notify("เปิด mods คืนแล้ว", LogLevel.OK, log: false)))));
            string curCh = ""; try { curCh = FiveMInsight.Channel() as string ?? ""; } catch { }
            fivem.Add(Choice("", "FiveM Update channel", "ตอนนี้: " + (curCh == "" ? "ไม่ทราบ" : curCh) + " · production = เสถียร (แนะนำ) · canary = ทดสอบรายวัน",
                new[] { "production", "beta", "canary" }.Select(ch => ((ch == curCh ? "✓ " : "") + ch, (Action)(() =>
                {
                    if (ch == curCh) { Notify("ใช้ช่อง " + ch + " อยู่แล้ว", LogLevel.INFO, log: false); return; }
                    if (Confirm($"เปลี่ยน FiveM เป็นช่อง '{ch}'?\n\nต้องปิด FiveM ก่อน — FiveM จะอัปเดต/ดาวน์เกรดเองตอนเปิดครั้งถัดไป (backup CitizenFX.ini อัตโนมัติ)", "เปลี่ยนเป็น " + ch))
                        RunSingleTool("fivem.channel", new JObj { ["Channel"] = ch }, "กำลังเปลี่ยน update channel...", "เปลี่ยนเป็นช่อง " + ch + " แล้ว");
                }))).ToArray()));
            groups.Add(fivem);

            groups.Add(new ToolsPage.Group("ล้างไฟล์")
                .Add(Tool("", "ล้างขยะ", "สแกนดูขนาดก่อน แล้วเลือกเองว่าจะลบอะไร", G(() => new JunkWindow(this).ShowDialog()), "junk clean cache temp เคลียร์", true))
                .Add(Tool("", "ล้าง Cache FiveM", "แก้โหลดค้าง / ภาพเพี้ยน — เข้าเซิร์ฟเวอร์ครั้งถัดไปจะโหลดนานขึ้น", G(() => { if (Confirm("ล้าง Cache FiveM?\n\nต้องปิดเกมก่อน — เข้าเซิร์ฟเวอร์ครั้งถัดไปจะโหลดนานขึ้น", "ล้าง cache")) RunSingleTool("fivem.cache", _rows.First(r => r.T.Id == "fivem.cache").P.Clone(), "กำลังล้าง cache...", "ล้าง Cache FiveM แล้ว"); }), "cache"))
                .Add(Tool("", "ล้างไฟล์ build เก่าของ FiveM", "game-storage ของ build ที่ไม่ได้ใช้แล้ว (ไฟล์ที่ใช้อยู่ไม่ถูกลบ)", G(CleanBuilds), "game-storage build"))
                .Add(Tool("", "ล้าง NUI storage เก่า", "ของเซิร์ฟเวอร์ที่ไม่ได้เข้าเกิน 30 วัน", G(CleanNuiOld), "nui storage")));

            var play = new ToolsPage.Group("ระหว่างเล่น", "สวิตช์ในกลุ่มนี้มีผลทันที" + (watchOn ? "" : " · 3 รายการแรกทำงานเมื่อเปิด Auto mode (รายการ auto.watch ในหมวด อัตโนมัติ)"));
            void ApSwitch(string icon, string title, string desc, bool on, Action<AutoPlay.Settings, bool> set) =>
                play.Add(Switch(icon, title, desc, on, v =>
                {
                    try { var s = AutoPlay.Load(); set(s, v); AutoPlay.Save(s); Notify(title + ": " + (v ? "เปิด" : "ปิด") + (watchOn ? "" : " — จะทำงานเมื่อเปิด Auto mode"), LogLevel.OK); }
                    catch (Exception ex) { Notify("บันทึกไม่ได้: " + ex.Message, LogLevel.ERR); }
                }, needWatch));
            ApSwitch("", "แจ้งสรุปหลังเล่นจบ", "FPS / ความร้อน / VRAM / ปัญหาที่เจอ", ap.Summary, (s, v) => s.Summary = v);
            ApSwitch("", "พัก Windows Update ระหว่างเล่น", "พักการดาวน์โหลดเบื้องหลังตอนเปิด FiveM", ap.PauseUpdates, (s, v) => s.PauseUpdates = v);
            ApSwitch("", "ล้าง cache เมื่อ driver การ์ดจอเปลี่ยน", "ล้าง shader cache + cache FiveM ให้อัตโนมัติ", ap.DriverWatch, (s, v) => s.DriverWatch = v);
            play.Add(Switch("", "FPS / อุณหภูมิมุมจอ", "แถบเล็กมุมจอระหว่างเล่น (เห็นเฉพาะโหมด Windowed Borderless)", OverlayEnabled, v => Guard(() => SetOverlay(v))));
            var ioTool = Switch("", "แถบปุ่มกด (คีย์บอร์ด + เมาส์)", "คีย์บอร์ดฝั่งซ้าย + เมาส์มุมจอ ให้คลิปที่อัดเห็นปุ่มที่กด · ไม่เก็บปุ่มที่กด · ซ่อนตอนพิมพ์แชท", InputSettings.Enabled, v => Guard(() => SetInputOverlay(v)));
            ioTool.Settings = () => Guard(ShowInputOverlaySettings); ioTool.Keywords = "input overlay keyboard mouse คีย์บอร์ด เมาส์ อัดคลิป obs ปุ่มกด";
            play.Add(ioTool);
            var xhTool = Switch("", "Crosshair กลางจอ", "เป้ากลางจอระหว่างเล่น ตั้งค่าแบบ Valorant · นำเข้าโค้ด Valorant ได้ · เห็นเฉพาะโหมด Windowed Borderless", CrosshairHost.Enabled, v => Guard(() => Notify(CrosshairHost.SetEnabled(v), LogLevel.OK)));
            xhTool.Settings = () => Guard(() => CrosshairHost.ShowEditor(this, () => _toolsPage?.Refresh())); xhTool.Keywords = "crosshair เป้า กากบาท เล็ง valorant overlay";
            play.Add(xhTool);
            if (!FrameMeter.Available)
                play.Add(Tool("", "ดาวน์โหลด PresentMon ของ Intel", "จำเป็นสำหรับตัวเลข FPS (ประวัติ FPS / มุมจอ / ทำไมเกมสะดุด)", G(() => RunBusy("ดาวน์โหลด PresentMon...", () => Tools.EnsurePresentMon(Confirm))), "presentmon download"));
            play.Add(Tool("", "Power plan", _curPlan != null ? "ใช้อยู่: " + _curPlan : "เลือก / เพิ่ม power plan (รวมชุด Atom)", G(ShowPower), "power plan พลังงาน"));
            groups.Add(play);

            var app = new ToolsPage.Group("โปรแกรม และ backup")
                .Add(Tool("", "กู้คืน / ย้อนการปรับแต่ง", "เลือกครั้งที่ต้องการย้อน หรือย้อนทั้งหมดกลับเป็นค่าก่อนใช้ FrameX", G(ShowRestore), "restore backup ย้อน undo", true))
                .Add(Choice("", "โค้ดแชร์ชุดตั้งค่า", "ส่งรายการที่ติ๊กให้เพื่อน (ไม่มี path / ข้อมูลส่วนตัว)", ("คัดลอกของฉัน", CopyShareCode), ("นำเข้าของเพื่อน…", ImportShareCode)))
                .Add(Choice("", "ไฟล์ config (.json)", "นำเข้า/ส่งออกรายการที่ติ๊กและค่าที่ปรับ", ("นำเข้า…", ImportConfig), ("ส่งออก…", ExportConfig)))
                .Add(Choice("", "ปุ่มลัด + ค่า FiveM", "สำรอง/คืนค่าตั้งของ FiveM เป็นไฟล์ zip", ("สำรองไว้ที่ Desktop", BackupFiveM), ("คืนจาก zip…", RestoreFiveM)))
                .Add(Tool("", "โฟลเดอร์ FiveM", "ตอนนี้: " + FiveMFolderText(), G(PickFiveM), "fivem path folder"))
                .Add(Tool("", "NVIDIA Profile Inspector", "ดาวน์โหลด (ใช้กับรายการ gpu.nvidia และ จำกัด FPS)", G(() => RunBusy("ดาวน์โหลด...", () => Tools.EnsureNpi(Confirm))), "npi nvidia download"));
            if (Fmo.IsInstalledCopy)
            {
                app.Add(Switch("", "เปิด FrameX เองเมื่อเปิดเครื่อง", "ให้ Auto mode / แถบมุมจอ ทำงานโดยไม่ต้องเปิดเอง", AutoMode.AutoStartEnabled, v =>
                {
                    try { AutoMode.SetAutoStart(v); Notify(v ? "จะเปิด FrameX เองเมื่อเปิดเครื่อง" : "ปิดการเปิดเองเมื่อเปิดเครื่องแล้ว", LogLevel.OK); }
                    catch (Exception ex) { Notify("ตั้งค่าไม่ได้: " + Engine.Unwrap(ex).Message, LogLevel.ERR); }
                }));
                app.Add(Choice("", _update != null ? $"มีเวอร์ชันใหม่ {_update.Version}" : "อัปเดตโปรแกรม", $"ตอนนี้ {Installer.Version}" + (Updater.Repo == null ? " · ยังไม่ได้ตั้งแหล่งอัปเดต" : " · จาก github.com/" + Updater.Repo),
                    (_update != null ? "อัปเดตเลย" : "ตรวจอัปเดต", () => CheckUpdate(false)),
                    ("ตั้งแหล่งอัปเดต…", () =>
                    {
                        string r = InputWindow.Ask(this, "แหล่งอัปเดต", "GitHub repo ที่ปล่อย FrameX (เช่น myname/framex หรือลิงก์ github.com/...)\nเว้นว่าง = ปิดการตรวจอัปเดต", Updater.Repo ?? "", null, "บันทึก");
                        if (r != null) { Updater.SetRepo(r); Notify(r == "" ? "ปิดการตรวจอัปเดตแล้ว" : "ตั้งแหล่งอัปเดตแล้ว", LogLevel.OK, log: false); }
                    })));
            }
            app.Add(Tool("", "เปิดโฟลเดอร์โปรแกรม", "backup / log / config", G(() => Process.Start(new ProcessStartInfo(Fmo.Root) { UseShellExecute = true })), "folder log"));
            if (Fmo.IsInstalledCopy)
                app.Add(Tool("", "ถอนการติดตั้ง FrameX…", "ลบโปรแกรมออกจากเครื่อง (ค่าที่ปรับไว้ไม่ถูกย้อนเอง — ใช้ กู้คืน ก่อนถ้าต้องการ)", G(() =>
                {
                    if (!Confirm("ถอนการติดตั้ง FrameX?\n\nค่าที่ปรับไว้กับเครื่องจะยังอยู่ — ถ้าต้องการย้อน ให้ใช้ กู้คืน > ย้อนทั้งหมด ก่อน", "ถอนการติดตั้ง", dangerous: true, icon: MessageBoxImage.Warning)) return;
                    Process.Start(new ProcessStartInfo(Fmo.ExePath, "/uninstall") { UseShellExecute = false }); Close();
                }), "uninstall ลบโปรแกรม"));
            groups.Add(app);
            return groups;
        }

        private static string FiveMFolderText()
        {
            try { return Fmo.FiveMRoot ?? FiveM.Paths().Root ?? "ไม่พบ — กดเพื่อเลือก FiveM.exe"; } catch { return "ไม่พบ — กดเพื่อเลือก FiveM.exe"; }
        }

        private void GfxPreset(string pr)
        {
            string extra = "";
            if (pr == "Auto") { var (ap, tex, why) = Graphics.AutoPick(); extra = $"\n\n{why}\n→ ใช้ profile {ap}, TextureQuality {(tex == 0 ? "Normal" : tex == 1 ? "High" : "Very High")}"; }
            if (FiveM.Running()) { ThaiBox.Show(this, "ปิด FiveM ก่อน — เกมจะเขียนทับค่าตอนปิด", Fmo.Brand, MessageBoxButton.OK, MessageBoxImage.Information); return; }
            if (Confirm($"ตั้งกราฟิก FiveM เป็น '{(pr == "Auto" ? "อัตโนมัติ" : pr)}'? (backup ไฟล์เดิมอัตโนมัติ){extra}", "ตั้งกราฟิก"))
                RunSingleTool("fivem.graphics", new JObj { ["Profile"] = pr }, "กำลังปรับกราฟิก...", "ตั้งกราฟิกแล้ว — มีผลเมื่อเปิดเกมครั้งถัดไป");
        }

        private void ImportConfig()
        {
            var d = new Microsoft.Win32.OpenFileDialog { InitialDirectory = Path.Combine(Fmo.Root, "config"), Filter = "config (*.json)|*.json" };
            if (d.ShowDialog(this) != true) return;
            LoadConfig(Engine.LoadConfig(d.FileName), null); MarkCustom();
            Notify($"นำเข้า {Path.GetFileName(d.FileName)} แล้ว — ติ๊กรายการให้แล้ว ยังไม่แก้เครื่อง (กด ใช้ชุด เพื่อใช้)", LogLevel.OK);
        }

        private void ExportConfig()
        {
            var d = new Microsoft.Win32.SaveFileDialog { InitialDirectory = Path.Combine(Fmo.Root, "config"), FileName = "user.json", Filter = "config (*.json)|*.json" };
            if (d.ShowDialog(this) != true) return;
            Json.WriteFile(d.FileName, CurrentConfig(Path.GetFileNameWithoutExtension(d.FileName)));
            Notify("ส่งออก " + d.FileName + " แล้ว", LogLevel.OK);
        }

        private void BackupFiveM()
        {
            string z = null;
            RunBusy("กำลังสำรองค่า FiveM...", () => z = FiveMSettings.Export(), () =>
            {
                if (z == null) return;
                Notify("สำรองค่า FiveM ไว้ที่ Desktop แล้ว", LogLevel.OK, log: false);
                try { Process.Start(new ProcessStartInfo("explorer.exe", "/select,\"" + z + "\"") { UseShellExecute = false }); } catch { }
            });
        }

        private void RestoreFiveM()
        {
            var d = new Microsoft.Win32.OpenFileDialog { Title = "เลือกไฟล์สำรองค่า FiveM", Filter = "FiveM settings (*.zip)|*.zip", InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory) };
            if (d.ShowDialog(this) != true) return;
            var items = FiveMSettings.Peek(d.FileName);
            if (items.Count == 0) { ThaiBox.Show(this, "ไฟล์นี้ไม่ใช่ไฟล์สำรองค่า FiveM ของโปรแกรมนี้", Fmo.Brand, MessageBoxButton.OK, MessageBoxImage.Warning); return; }
            if (!Confirm("คืนค่าเหล่านี้ทับของเดิม? (ไฟล์เดิมถูก backup ย้อนได้ · ต้องปิด FiveM ก่อน)\n\n" + string.Join("\n", items.Select(x => "• " + x)), "คืนค่า")) return;
            string f = d.FileName;
            RunBusy("กำลังคืนค่า FiveM...", () => FiveMSettings.Import(f), () => Notify("คืนค่า FiveM แล้ว", LogLevel.OK, log: false));
        }

        private void Bench(string label, int runs, int seconds)
        {
            if (!Confirm($"วัด FPS {runs} รอบ × {seconds} วินาที (ชื่อ: {label}) ≈ {runs * (seconds + 3) / 60.0:0.#} นาที\n\nเปิด FiveM เข้าเซิร์ฟเวอร์ ยืนจุดเดิม/ขับเส้นทางเดิมทุกรอบ แล้วกด เริ่มวัด และสลับไปที่เกมทันที\nระหว่างวัดจะเก็บ GPU / VRAM / ความร้อน / DPC ไปด้วย · หยุดกลางทางได้ที่ปุ่ม หยุด", "เริ่มวัด")) return;
            Perf.Series s = null;
            RunBusy($"กำลังวัด FPS ({label}) — สลับไปที่เกมได้เลย", () => s = Perf.Benchmark(runs, seconds, label, Confirm, () => _cancel), () =>
            {
                if (s != null) ShowFindings("ผลวัด FPS — " + label, Perf.Findings(s), s.Tweaks.Count > 0 ? $"tweak ที่ใช้อยู่ระหว่างวัด ({s.Tweaks.Count}): {string.Join(", ", s.Tweaks)}" : null);
            }, cancellable: true);
        }

        /// <summary>A/B test: หน้าต่างเลือก tweak มีคำแนะนำและปุ่ม เริ่มทดสอบ แล้ว (ไม่ถามซ้ำ)</summary>
        private void AbTest()
        {
            var w = new AbWindow(this);
            if (w.ShowDialog() != true) return;
            string id = w.TweakId; int rounds = w.Rounds, secs = w.Seconds;
            Perf.AbResult r = null;
            RunBusy($"A/B test: {Engine.Get(id)?.Name ?? id} — สลับไปที่เกมได้เลย", () => r = Perf.AbTest(id, rounds, secs, Confirm, () => _cancel), () =>
            {
                if (r != null) ShowFindings("A/B test — " + (Engine.Get(id)?.Name ?? id), Perf.AbFindings(r));
                Dispatcher.BeginInvoke(new Action(CheckStatus), DispatcherPriority.Background);
            }, cancellable: true);
        }

        private void CleanNuiOld()
        {
            List<FiveMInsight.NuiCtx> old = null;
            RunBusy("กำลังตรวจ NUI storage...", () => old = FiveMInsight.NuiContexts().Where(x => (DateTime.Now - x.LastUsed).TotalDays > 30).ToList(), () =>
            {
                if (old == null) return;
                if (old.Count == 0) { Notify("ไม่มี NUI storage ของเซิร์ฟเวอร์ที่ไม่ได้เข้าเกิน 30 วัน — ไม่มีอะไรต้องล้าง", LogLevel.OK); return; }
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    if (!Confirm($"ลบ NUI storage ของ {old.Count} เซิร์ฟเวอร์ ({old.Sum(x => x.MB):0} MB)?\n\n" + string.Join("\n", old.Select(x => $"• {x.Name} — {x.MB:0} MB, ใช้ล่าสุด {x.LastUsed:yyyy-MM-dd}")) +
                                 "\n\nเป็นข้อมูลที่ UI ของเซิร์ฟเวอร์เก็บในเครื่อง (ตำแหน่ง HUD, ค่าตั้งโทรศัพท์) — ถ้ากลับไปเล่นเซิร์ฟเวอร์นั้น ค่าเหล่านี้จะเริ่มใหม่ · ลบถาวร", $"ลบ {old.Sum(x => x.MB):0} MB", dangerous: true, icon: MessageBoxImage.Warning)) return;
                    RunBusy("กำลังล้าง NUI storage...", () => FiveMInsight.CleanNui(30, false), () => Notify("ล้าง NUI storage เก่าแล้ว", LogLevel.OK, log: false));
                }), DispatcherPriority.Background);
            }, showLog: false);
        }

        /// <summary>คัดลอกรายงานสำหรับแอดมินเซิร์ฟเวอร์ลง clipboard</summary>
        private void CopyAdmin()
        {
            string text = null;
            RunBusy("กำลังสร้างรายงานสำหรับแอดมิน...", () => text = FiveMInsight.AdminText(30), () =>
            {
                if (string.IsNullOrEmpty(text)) { Notify("ไม่พบประวัติการเข้าเซิร์ฟเวอร์ใน log 30 วันล่าสุด — เข้าเซิร์ฟเวอร์ก่อนแล้วลองใหม่", LogLevel.WARN); return; }
                try { Clipboard.SetText(text); } catch (Exception e) { Notify("คัดลอกไม่ได้: " + e.Message, LogLevel.ERR); return; }
                Notify("คัดลอกรายงานแล้ว — วางใน Discord ของเซิร์ฟเวอร์ได้เลย (Ctrl+V)", LogLevel.OK);
                var t = text;
                Dispatcher.BeginInvoke(new Action(() => new FindingsWindow(this, "คัดลอกรายงานแล้ว (Ctrl+V เพื่อวาง)", t.Split('\n').Select(l => new Finding("INFO", "", l.TrimEnd('\r'))), "ข้อความนี้อยู่ใน clipboard แล้ว — ไม่มี IP / ชื่อบัญชี / ชื่อเครื่อง", null, "ปิด", "คัดลอกอีกครั้ง", () => t).Show()), DispatcherPriority.Background);
            }, showLog: false);
        }

        private HealthWindow _health;

        /// <summary>สุขภาพเครื่อง: รวมผลทุกตัวตรวจไว้หน้าเดียว</summary>
        private void ShowHealth()
        {
            if (_health == null || !_health.IsLoaded)
            {
                _health = new HealthWindow(this, HealthAction);
                _health.Recheck = () => { if (!_busy) RunHealth(); };
                _health.Show();
            }
            else _health.Activate();
            RunHealth();
        }

        private void RunHealth()
        {
            Health.Report rep = null;
            var w = _health;
            RunBusy("กำลังตรวจสุขภาพเครื่อง...", () => rep = Health.Build(step => w?.Dispatcher.BeginInvoke(new Action(() => w.SetBusy(step)))), () =>
            {
                if (rep != null && w != null && w.IsLoaded) w.SetReport(rep);
            }, showLog: false);
        }

        private void HealthAction(string id)
        {
            if (_busy) { Notify("กำลังทำงานอยู่ — รอให้เสร็จก่อน", LogLevel.WARN, log: false); return; }
            Action recheckAfter = () => Dispatcher.BeginInvoke(new Action(() => { if (_health != null && _health.IsLoaded && !_busy) RunHealth(); }), DispatcherPriority.ApplicationIdle);
            try
            {
                if (id.StartsWith("apply:", StringComparison.Ordinal))
                {
                    var row = _rows.FirstOrDefault(r => r.T.Id == id.Substring(6));
                    if (row == null) return;
                    // ยืนยันครั้งเดียว (รวมคำเตือนความเสี่ยงสูงไว้ในกล่องเดียวกัน)
                    if (!Confirm($"ใช้ '{row.T.Name}' กับเครื่องนี้?" + (row.T.Risk == "High" ? "\n\nความเสี่ยงสูง — ลดความปลอดภัยของระบบ" : "") +
                                 $"\n\nค่าเดิมถูก backup — ย้อนได้ด้วยการปิดสวิตช์ของรายการนี้{(row.T.Reboot ? "\n(ต้องรีสตาร์ตเครื่องถึงมีผลเต็มที่)" : "")}", "ใช้เลย", icon: row.T.Risk == "High" ? MessageBoxImage.Warning : MessageBoxImage.Question)) return;
                    var p = row.P.Clone();
                    RunBusy("กำลังใช้: " + row.T.Name, () => Engine.RunSingle(row.T.Id, p, false), () => { Notify($"ใช้ '{row.T.Name}' แล้ว", LogLevel.OK, log: false); Dispatcher.BeginInvoke(new Action(CheckStatus), DispatcherPriority.Background); recheckAfter(); });
                    return;
                }
                if (id.StartsWith("graphics:", StringComparison.Ordinal))
                {
                    var (ap, tex, why) = Graphics.AutoPick();
                    if (Confirm($"ตั้งกราฟิก FiveM เป็น อัตโนมัติ?\n\n{why}\n→ profile {ap}, TextureQuality {(tex == 0 ? "Normal" : tex == 1 ? "High" : "Very High")}\n(ต้องปิด FiveM ก่อน, backup ไฟล์เดิมอัตโนมัติ)", "ตั้งกราฟิก"))
                        RunSingleTool("fivem.graphics", new JObj { ["Profile"] = "Auto" }, "กำลังปรับกราฟิก...", "ตั้งกราฟิกแล้ว — มีผลเมื่อเปิดเกมครั้งถัดไป");
                    return;
                }
                switch (id)
                {
                    case "drift": CheckDrift(quietIfNone: false); break;
                    case "cleanbuilds": CleanBuilds(); break;
                    case "mods-off": ModsOff(); break;
                    case "cleannui": CleanNuiOld(); break;
                    case "cleancache": if (Confirm("ล้าง Cache FiveM?\n\nต้องปิดเกมก่อน — เข้าเซิร์ฟเวอร์ครั้งถัดไปจะโหลดนานขึ้น", "ล้าง cache")) RunSingleTool("fivem.cache", _rows.First(r => r.T.Id == "fivem.cache").P.Clone(), "กำลังล้าง cache...", "ล้าง Cache FiveM แล้ว"); break;
                    case "admin": CopyAdmin(); break;
                    case "monitor": new MonitorWindow(this).Show(); break;
                    case "crashes": { List<Finding> f = null; RunBusy("กำลังวิเคราะห์ crash...", () => f = Doctor.Crashes(30), () => ShowFindings("Crash ของ FiveM", f), showLog: false); break; }
                }
            }
            catch (Exception e) { Fmo.Log("ผิดพลาด: " + Engine.Unwrap(e).Message, LogLevel.ERR); Notify("ผิดพลาด: " + Engine.Unwrap(e).Message, LogLevel.ERR, "ดูบันทึก", ShowLog, log: false); }
        }

        private void CleanBuilds()
        {
            List<FiveMInsight.StorageFile> rm = null; string why = null;
            RunBusy("กำลังตรวจไฟล์ game-storage...", () => (rm, why) = FiveMInsight.StaleStorage(), () =>
            {
                if (rm == null) return;
                if (rm.Count == 0) { Notify("ไม่มีไฟล์ build เก่าที่ลบได้อย่างปลอดภัย — " + why, LogLevel.OK); return; }
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    double gb = rm.Sum(x => x.Bytes) / 1073741824.0;
                    if (!Confirm($"ลบไฟล์เกมของ build/client เก่า {rm.Count} ไฟล์ ({gb:0.0} GB)?\n({why})\n\n" + string.Join("\n", rm.Select(x => $"• {x.Name} — {x.Bytes / 1048576} MB")) +
                                 "\n\nไฟล์ที่เกมใช้อยู่จะไม่ถูกลบ — ถ้าภายหลังเข้าเซิร์ฟเวอร์ที่ใช้ build อื่น FiveM จะสร้างไฟล์ใหม่เอง (โหลดนานขึ้นครั้งแรก) · ลบถาวร", $"ลบ {gb:0.0} GB", dangerous: true, icon: MessageBoxImage.Warning)) return;
                    RunBusy("กำลังลบไฟล์ build เก่า...", () => FiveMInsight.CleanStorage(rm, false), () => Notify($"ลบไฟล์ build เก่าแล้ว (~{gb:0.0} GB)", LogLevel.OK, log: false));
                }), DispatcherPriority.Background);
            }, showLog: false);
        }

        private void NetTest()
        {
            string last = Doctor.NetHistory().LastOrDefault()?.Str("Target") ?? "";
            string target = InputWindow.Ask(this, "ทดสอบ ping ไปเซิร์ฟเวอร์", "IP:port ของเซิร์ฟเวอร์ (เช่น 1.2.3.4:30120) หรือ cfx.re/join/xxxxxx\n(ดู IP ได้จาก F8 console ตอนเข้าเซิร์ฟเวอร์)", last,
                s => s == "" ? "ใส่ IP:port หรือ cfx.re/join/…" : s.Contains(" ") ? "ห้ามมีช่องว่าง" : null, "ถัดไป");
            if (string.IsNullOrWhiteSpace(target)) return;
            string label = InputWindow.Ask(this, "ทดสอบ ping", "ชื่อการวัด (เช่น before / after-net) — ใช้เทียบกับครั้งก่อน · ใช้เวลาประมาณ 1 นาที", "test", s => s == "" ? "ใส่ชื่อการวัด" : null, "เริ่มทดสอบ");
            if (label == null) return;
            List<Finding> f = null;
            RunBusy("กำลังทดสอบเครือข่าย (~1 นาที)...", () => f = Doctor.NetTest(target, label, 60, () => _cancel).findings, () => ShowFindings("ทดสอบเครือข่าย", f), cancellable: true);
        }

        // ================================================================ ฟีเจอร์ชุดใหม่: แชร์ / crash zip / DNS / เซิร์ฟเวอร์ / อัปเดต / compat
        private void CopyShareCode()
        {
            string code = Share.Encode(CurrentConfig());
            try { Clipboard.SetText(code); } catch (Exception e) { Notify("คัดลอกไม่ได้: " + e.Message, LogLevel.ERR); return; }
            int n = _rows.Count(r => r.En);
            Fmo.Log($"คัดลอกโค้ดแชร์ ({n} รายการ, {code.Length} ตัวอักษร)", LogLevel.OK);
            Notify($"คัดลอกโค้ดแชร์แล้ว ({n} รายการที่ติ๊กไว้) — วางใน Discord/LINE ได้เลย · เพื่อนนำเข้าที่ เครื่องมือ > โค้ดแชร์ชุดตั้งค่า (ไม่มี path / ข้อมูลส่วนตัวในโค้ด)", LogLevel.OK, seconds: 10, log: false);
        }

        private void ImportShareCode()
        {
            string pre = "";
            try { string c = Clipboard.GetText(); if (c != null && Share.LooksLikeCode(c)) pre = c.Trim(); } catch { }
            string code = InputWindow.Ask(this, "นำเข้าโค้ดแชร์", "วางโค้ดที่เพื่อนส่งมา (ขึ้นต้นด้วย FX1-)", pre, s => s.StartsWith("FX1-", StringComparison.Ordinal) || s.StartsWith("5MO1-", StringComparison.Ordinal) ? null : "โค้ดต้องขึ้นต้นด้วย FX1- — คัดลอกมาให้ครบทั้งข้อความ", "ถัดไป");
            if (string.IsNullOrWhiteSpace(code)) return;
            var (cfg, summary) = Share.Decode(code);
            int high = summary.Count(s => s.StartsWith("⚠"));
            string list = string.Join("\n", summary.Take(25).Select(s => "• " + s)) + (summary.Count > 25 ? $"\n… และอีก {summary.Count - 25} รายการ" : "");
            if (!Confirm($"ติ๊กตามชุด '{cfg.Str("name")}' ({summary.Count} รายการ){(high > 0 ? $" — มีรายการความเสี่ยงสูง {high} รายการ (⚠)" : "")}?\n\n{list}\n\nแค่ติ๊กรายการให้ (ยังไม่แก้เครื่อง) — ตรวจแล้วกด ใช้ชุด เอง", "ติ๊กตามชุดนี้", icon: high > 0 ? MessageBoxImage.Warning : MessageBoxImage.Question)) return;
            LoadConfig(cfg, null); MarkCustom();
            Notify($"ติ๊กตามโค้ดแชร์ '{cfg.Str("name")}' แล้ว — ตรวจรายการแล้วกด ใช้ชุด", LogLevel.OK);
        }

        private void MakeBundle()
        {
            bool dumps = ThaiBox.Show(this, "ใส่ไฟล์ crash dump (.dmp) ด้วยไหม?\n\n.dmp ช่วยทีม FiveM หาสาเหตุได้แม่นขึ้น แต่มีข้อมูลในหน่วยความจำของเกมตอนล่ม (อาจมีข้อมูลส่วนตัว) — ส่งให้คนที่ไว้ใจเท่านั้น\n\nถ้าไม่ใส่ จะมีเฉพาะ log และผลวิเคราะห์ (ลบชื่อผู้ใช้ / IP แล้ว)",
                Fmo.Brand, MessageBoxButton.YesNo, MessageBoxImage.Question, "ใส่ .dmp ด้วย", "เฉพาะ log", dangerous: true) == MessageBoxResult.Yes;
            string f = null;
            RunBusy("กำลังรวมไฟล์ crash...", () => f = Bundle.Create(dumps), () =>
            {
                if (f == null) return;
                Notify("สร้าง zip บน Desktop แล้ว — " + Path.GetFileName(f), LogLevel.OK, log: false);
                try { Process.Start(new ProcessStartInfo("explorer.exe", "/select,\"" + f + "\"") { UseShellExecute = false }); } catch { }
            });
        }

        private void DnsTest()
        {
            List<DnsBench.Result> rs = null;
            RunBusy("กำลังวัดความเร็ว DNS...", () => rs = DnsBench.Run(s => Progress("DNS: " + s, null), () => _cancel), () =>
            {
                if (rs == null) return;
                ShowFindings("ความเร็ว DNS", DnsBench.Findings(rs), "วัดตรงไปที่ DNS แต่ละเจ้า (ไม่ผ่าน cache ของ Windows) · ● = ที่ใช้อยู่");
                if (!DnsBench.ShouldSwitch(rs)) { Notify("DNS ที่ใช้อยู่เร็วพอแล้ว — ไม่ต้องเปลี่ยน", LogLevel.OK, log: false); return; }
                var best = DnsBench.Best(rs);
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    if (Confirm($"ตั้ง DNS เป็น {best.Name} ({string.Join(", ", best.Servers)})?\n\nค่าเดิมถูก backup — ย้อนได้ด้วยการปิดสวิตช์ของรายการ net.dns หรือปุ่ม กู้คืน", "ตั้งเป็น " + best.Name))
                        RunSingleTool("net.dns", new JObj { ["Servers"] = best.Servers.Cast<object>().ToList() }, "กำลังตั้ง DNS...", "ตั้ง DNS เป็น " + best.Name + " แล้ว");
                }), DispatcherPriority.ApplicationIdle);
            }, cancellable: true);
        }

        private void ShowPower()
        {
            Hardware hw = null;
            RunBusy("กำลังตรวจเครื่อง...", () => hw = Diagnostics.Detect(), () =>
            {
                if (hw == null) return;
                Dispatcher.BeginInvoke(new Action(() =>
                    new PowerWindow(this, hw, (msg, work, done) => RunBusy(msg, work, () =>
                    {
                        done?.Invoke();
                        RefreshPlanLabel();
                        Dispatcher.BeginInvoke(new Action(CheckStatus), DispatcherPriority.Background);
                    })).Show()), DispatcherPriority.ApplicationIdle);
            }, showLog: false);
        }

        private void ShowGfxAdvice()
        {
            Dictionary<string, GfxAdvisor.Advice> all = null; string goal = null;
            RunBusy("กำลังดูสเป็กเครื่องและค่ากราฟิกปัจจุบัน...", () =>
            {
                var hw = Diagnostics.Detect();
                goal = GfxAdvisor.DefaultGoal(hw);
                all = GfxAdvisor.Goals.ToDictionary(g => g, g => GfxAdvisor.Build(hw, g));
            }, () =>
            {
                if (all == null) return;
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    var w = new GfxWindow(this, all, goal);
                    if (w.ShowDialog() != true) return;
                    var adv = w.Selected;
                    if (FiveM.Running()) { ThaiBox.Show(this, "ปิด FiveM ก่อน — เกมจะเขียนทับค่าตอนปิด\n(หรือปรับเองในเกมตามรายการนี้ได้เลย ที่ Esc > Settings > Graphics)", Fmo.Brand, MessageBoxButton.OK, MessageBoxImage.Information); return; }
                    RunSingleTool("fivem.graphics", new JObj { ["Profile"] = "Custom", ["Settings"] = adv.Settings }, "กำลังตั้งกราฟิกตามที่แนะนำ...", "ตั้งกราฟิกตามที่แนะนำแล้ว — มีผลเมื่อเปิดเกมครั้งถัดไป");
                }), DispatcherPriority.ApplicationIdle);
            }, showLog: false);
        }

        private void PlayServer(ServerProfile p)
        {
            if (_busy) { Notify("กำลังทำงานอยู่ — รอให้เสร็จก่อน", LogLevel.WARN, log: false); return; }
            RunBusy("กำลังเข้าเซิร์ฟเวอร์ " + p.Name + "...", () => ServerProfiles.Play(p), () => Notify("กำลังเปิด FiveM เข้าเซิร์ฟเวอร์ " + p.Name, LogLevel.OK, log: false));
        }

        private void CheckUpdate(bool quiet)
        {
            if (Updater.Repo == null) { Notify("ยังไม่ได้ตั้งแหล่งอัปเดต — ตั้งได้ที่การ์ด อัปเดตโปรแกรม > ตั้งแหล่งอัปเดต", LogLevel.WARN); return; }
            Updater.Info info = _update;
            RunBusy("กำลังตรวจอัปเดต...", () => { if (info == null) info = Updater.Check(); }, () =>
            {
                if (info == null) return;
                if (!info.Newer) { Notify($"ใช้เวอร์ชันล่าสุดแล้ว ({Installer.Version})", LogLevel.OK); return; }
                _update = info;
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    if (FiveM.Running()) { ThaiBox.Show(this, $"มีเวอร์ชันใหม่ {info.Version} — ปิด FiveM ก่อนแล้วกดอัปเดตอีกครั้ง\n(ไม่อัปเดตระหว่างเล่น)", Fmo.Brand, MessageBoxButton.OK, MessageBoxImage.Information); return; }
                    if (!Confirm($"อัปเดตเป็น {info.Version} (ตอนนี้ {Installer.Version}) — ดาวน์โหลด {info.SizeMB} MB จาก github.com/{Updater.Repo}\n\n{info.Notes}\n\nโปรแกรมจะตรวจไฟล์ (SHA256 / ลายเซ็น) ก่อนติดตั้ง แล้วเปิดใหม่เอง", "ดาวน์โหลดและอัปเดต")) return;
                    string setup = null;
                    RunBusy("กำลังดาวน์โหลดเวอร์ชันใหม่...", () => setup = Updater.Download(info), () =>
                    {
                        if (setup == null) return;
                        Updater.StartInstall(setup);
                        Dispatcher.BeginInvoke(new Action(Close), DispatcherPriority.Background);   // ปิดตัวเองให้ตัวติดตั้งเขียนทับได้
                    });
                }), DispatcherPriority.ApplicationIdle);
            }, showLog: false);
        }

        private void CompatCheck()
        {
            List<string> lines = null;
            RunBusy("กำลังตรวจความเข้ากันได้...", () => lines = Diagnostics.CompatCheck(s => Progress("ตรวจ " + s, null)), () =>
            {
                if (lines == null) return;
                ShowFindings("ความเข้ากันได้ของเครื่องนี้", lines.Select(l => new Finding(l.StartsWith("FAIL") ? "BAD" : "INFO", "", l.StartsWith("FAIL ") ? l.Substring(5) : l)).ToList(),
                    "อ่านสถานะ + จำลองทุก tweak ที่รองรับเครื่องนี้ (ไม่แก้ไขเครื่อง) — ส่งไฟล์ผลใน logs ให้ผู้พัฒนาได้ถ้ามีรายการผิดพลาด");
            }, showLog: false);
        }

        private void PickFiveM()
        {
            var d = new Microsoft.Win32.OpenFileDialog { Title = "เลือก FiveM.exe", Filter = "FiveM.exe|FiveM.exe", InitialDirectory = FiveM.Paths().Root };
            if (d.ShowDialog(this) != true) return;
            Fmo.FiveMRoot = Path.GetDirectoryName(d.FileName);
            try { Json.WriteFile(SettingsFile, new JObj { ["fivemPath"] = Fmo.FiveMRoot }); } catch { }
            Notify("โฟลเดอร์ FiveM: " + Fmo.FiveMRoot, LogLevel.OK);
            if (_page == "tools") _toolsPage.ShowPage();
        }

        private void LoadSettings()
        {
            try { if (File.Exists(SettingsFile) && Json.ReadFile(SettingsFile) is JObj o && !string.IsNullOrWhiteSpace(o.Str("fivemPath"))) Fmo.FiveMRoot = o.Str("fivemPath"); } catch { }
        }

        private void ShowDiagnostics()
        {
            Hardware hw = null; List<Finding> f = null; JObj cfg = null; List<string> notes = null;
            RunBusy("กำลังตรวจเครื่อง...", () =>
            {
                hw = Diagnostics.Detect(); f = Diagnostics.Run(hw);
                var rec = Diagnostics.Recommend(hw); cfg = rec.config; notes = rec.notes;
            }, () =>
            {
                if (f == null) return;
                var w = new DiagWindow(this, f, notes);
                if (w.ShowDialog() == true)
                {
                    LoadConfig(cfg, null); _preset = "Recommended"; _presetDesc.Text = "แนะนำ — ปรับจากชุด สมดุล ตามเครื่องนี้"; UpdateCounts();
                    _navAll.IsChecked = true;
                    Notify($"ติ๊กชุดที่แนะนำแล้ว — ยังไม่แก้เครื่อง · ตรวจรายการแล้วกด ใช้ชุด ({_rows.Count(IsPending)})", LogLevel.OK);
                }
            }, showLog: false);
        }
    }
}
