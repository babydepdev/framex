using System;
using System.Collections;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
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
        private sealed class Row
        {
            public Tweak T; public JObj P; public bool En;
            public Border Root; public CheckBox Cb; public TextBlock State; public System.Windows.Shapes.Ellipse Dot;
        }

        private readonly List<Row> _rows = new List<Row>();
        private readonly Dictionary<string, TextBlock> _badges = new Dictionary<string, TextBlock>();
        private readonly Dictionary<string, RadioButton> _presetTabs = new Dictionary<string, RadioButton>();
        private string _cat = "All";
        private Row _sel;
        private string _preset = "Balanced";
        private bool _busy, _suppress, _justChecked, _busyReadOnly;
        private volatile bool _cancel;

        private StackPanel _list, _detail;
        private ScrollViewer _detailScroll;
        private ColumnDefinition _inspCol;
        private Button _allBtn, _noneBtn;
        private readonly List<TextBlock> _compactLabels = new List<TextBlock>();
        private UIElement _logView;
        private RadioButton _tabDetail, _tabLog;
        private TextBlock _status, _presetDesc, _title;
        private TextBlock _stApplied, _stAppliedSub, _stSel, _stSelSub, _stPreset, _stPresetSub;
        private Border _stBar;
        private LogView _logBox;
        private Button _apply, _tools, _check, _restore, _boost;
        private CheckBox _dry, _rp;
        private readonly ConcurrentQueue<Tuple<string, LogLevel>> _logQ = new ConcurrentQueue<Tuple<string, LogLevel>>();
        private DispatcherTimer _logTimer;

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
            Width = 1380; Height = 880; MinWidth = 1240; MinHeight = 720;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            FontSize = 13;
            try { Icon = System.Windows.Interop.Imaging.CreateBitmapSourceFromHIcon(System.Drawing.Icon.ExtractAssociatedIcon(Fmo.ExePath).Handle, Int32Rect.Empty, System.Windows.Media.Imaging.BitmapSizeOptions.FromEmptyOptions()); } catch { }

            Dispatcher.UnhandledException += (s, e) => { Fmo.Log("UI error: " + e.Exception.Message, LogLevel.ERR); e.Handled = true; };
            LoadSettings();
            foreach (var t in Catalog.All) _rows.Add(new Row { T = t, P = Engine.MergeParams(t, null) });
            Glass.Chrome(this, Build(), null, resizable: true, overlayTitle: true);
            Fmo.LogSink = (line, lv) => _logQ.Enqueue(Tuple.Create(line, lv));
            // ปั๊ม log ลง UI ไม่เกินทุก 60ms (ไม่ BeginInvoke ทีละบรรทัด)
            _logTimer = new DispatcherTimer(TimeSpan.FromMilliseconds(60), DispatcherPriority.Background, (s, e) => FlushLog(), Dispatcher);
            _logTimer.Start();
            Closing += OnClosing;
            SizeChanged += (s, e) => { Responsive(); UpdateCounts(); };
            Closed += (s, e) => { Fmo.LogSink = null; _logTimer.Stop(); _pcPage?.HidePage(); try { _overlay?.Close(); } catch { } _overlay = null; };
            Loaded += (s, e) =>
            {
                // โหลดชุดค่า/ตัวเลือกที่ใช้ล่าสุด (ไม่งั้นทุกครั้งที่เปิดจะกลับเป็น สมดุล)
                if (!LoadLast()) LoadPreset("Balanced");
                StaggerRows();
                Select(_rows[0]);
                Fmo.Log($"พร้อมใช้งาน | {Fmo.Win.OSName} {Fmo.Win.Display} build {Fmo.Win.Build} | log: {Fmo.LogFile}", LogLevel.OK);
                if (!Fmo.IsInstalledCopy) Fmo.Log("โหมดไม่ติดตั้ง (portable) — Auto mode / ล้าง cache ตามเวลา ต้องติดตั้งโปรแกรมก่อน", LogLevel.WARN);
                if (Fmo.UserMismatch()) Fmo.Log($"โปรแกรมรันด้วยบัญชี {Fmo.CurrentUser()} ไม่ใช่บัญชีที่ log on อยู่ — ค่า HKCU/FiveM จะไปลงบัญชีนั้น", LogLevel.WARN);
                CheckStatus(() => CheckDrift(quietIfNone: true));
                if (OverlayEnabled) try { _overlay = new OverlayWindow(); _overlay.Begin(); } catch { _overlay = null; }
                // ตรวจอัปเดตเงียบ ๆ วันละครั้ง (เฉพาะเมื่อผู้ใช้ตั้งแหล่งอัปเดตไว้) — ไม่เด้งหน้าต่าง แค่ขึ้นในเมนู
                if (Fmo.IsInstalledCopy && Updater.DueForCheck())
                    Task.Run(() =>
                    {
                        try
                        {
                            var info = Updater.Check();
                            if (info.Newer) Dispatcher.BeginInvoke(new Action(() => { _update = info; Fmo.Log($"มีเวอร์ชันใหม่ {info.Version} — กดที่เมนู เครื่องมือ > อัปเดต (อัปเดตตอนไม่ได้เปิดเกม)", LogLevel.OK); }));
                        }
                        catch { }
                    });
            };
        }

        private Updater.Info _update;
        private static readonly SolidColorBrush BadgeOn = Theme.B("#FFB0B0");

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
            if (on) Fmo.Log("เปิดแถบ FPS มุมจอแล้ว — ขึ้นเองเมื่อเปิด FiveM (เห็นเฉพาะโหมด Windowed Borderless) · โปรแกรมนี้ต้องเปิดค้างไว้" + (FrameMeter.Available ? "" : " · ตัวเลข FPS ต้องดาวน์โหลด PresentMon ก่อน (เมนูเดียวกัน)"), LogLevel.OK);
            else Fmo.Log("ปิดแถบ FPS มุมจอแล้ว", LogLevel.OK);
        }

        // ================================================================ layout
        private static TextBlock T(string text, double size, Brush fg, FontWeight? w = null, Thickness? m = null) =>
            new TextBlock { Text = text, FontSize = size, Foreground = fg, FontWeight = w ?? FontWeights.Normal, Margin = m ?? new Thickness(0), TextTrimming = TextTrimming.CharacterEllipsis };

        private static readonly FontFamily Display = Theme.Font;

        private UIElement Build()
        {
            var root = new Grid();
            root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(258) });
            root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            _inspCol = new ColumnDefinition { Width = new GridLength(392) };
            root.ColumnDefinitions.Add(_inspCol);

            // ---------------- sidebar (ลอย, ปุ่ม traffic lights อยู่มุมบน)
            var side = new DockPanel();
            // โลโก้ FrameX (มีคำว่า FIVEM OPTIMIZE อยู่ในรูปแล้ว)
            var brand = new Image { Source = Theme.Logo, Stretch = Stretch.Uniform, Margin = new Thickness(12, 40, 12, 14), HorizontalAlignment = HorizontalAlignment.Left, MaxHeight = 74 };
            RenderOptions.SetBitmapScalingMode(brand, BitmapScalingMode.HighQuality);
            System.Windows.Automation.AutomationProperties.SetName(brand, Fmo.Brand);
            DockPanel.SetDock(brand, Dock.Top); side.Children.Add(brand);

            var info = new StackPanel { Margin = new Thickness(18, 10, 18, 18) };
            info.Children.Add(T($"{Fmo.Win.OSName} {Fmo.Win.Display}", 12, Theme.Text, FontWeights.SemiBold));
            info.Children.Add(T($"build {Fmo.Win.Build} · RAM {Fmo.Win.RamGB} GB{(Fmo.Win.IsLaptop ? " · โน้ตบุ๊ก" : "")}", 11.5, Theme.Muted));
            info.Children.Add(T(string.IsNullOrEmpty(Fmo.Win.Cpu) ? "" : Fmo.Win.Cpu.Replace("(R)", "").Replace("(TM)", ""), 11.5, Theme.Muted));
            DockPanel.SetDock(info, Dock.Bottom); side.Children.Add(info);

            var nav = new StackPanel();
            nav.Children.Add(T("ภาพรวม", 11, Theme.Muted, FontWeights.SemiBold, new Thickness(22, 0, 0, 6)));
            nav.Children.Add(PcSideItem());
            nav.Children.Add(PowerSideItem());
            nav.Children.Add(T("หมวด", 11, Theme.Muted, FontWeights.SemiBold, new Thickness(22, 14, 0, 6)));
            nav.Children.Add(SideItem("All", "ทั้งหมด"));
            foreach (var c in Engine.Categories) nav.Children.Add(SideItem(c.Key, (string)c.Value));
            side.Children.Add(new ScrollViewer { Content = nav, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
            var sideSurface = Glass.Surface(side, new Thickness(10, 10, 4, 10), new Thickness(0), 20, shadow: true, fill: 0x0C);
            Grid.SetColumn(sideSurface, 0); root.Children.Add(sideSurface);

            // ---------------- main column
            var main = new DockPanel { Margin = new Thickness(18, 14, 10, 12) };
            var head = new DockPanel { Margin = new Thickness(6, 8, 4, 14), Background = Brushes.Transparent, Tag = "drag" };
            _tools = new Button { Margin = new Thickness(10, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, Padding = new Thickness(14, 8, 16, 8) };
            var toolsContent = new StackPanel { Orientation = Orientation.Horizontal };
            toolsContent.Children.Add(Glass.Icon("", 13, Theme.Text)); var toolsLbl = T("เครื่องมือ", 13, Theme.Text, null, new Thickness(8, 0, 0, 0)); toolsContent.Children.Add(toolsLbl); _compactLabels.Add(toolsLbl);
            _tools.Content = toolsContent;
            System.Windows.Automation.AutomationProperties.SetName(_tools, "เครื่องมือ ▾");
            _tools.Click += (s, e) => Guard(() => Theme.ShowMenu(ToolsMenu(), _tools, alignRightBelow: true));
            DockPanel.SetDock(_tools, Dock.Right); head.Children.Add(_tools);

            var tabs = new StackPanel { Orientation = Orientation.Horizontal };
            foreach (var (key, label) in new[] { ("Safe", "ปลอดภัย"), ("Balanced", "สมดุล"), ("Extreme", "สุดขีด") })
            {
                var rb = new RadioButton { Content = label, Style = (Style)Theme.Dict["Tab"], GroupName = "preset", Tag = key, MinWidth = 78 };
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
                sp.Children.Add(big);
                sub = T("", 12, Theme.Muted, null, new Thickness(0, 2, 0, 0));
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
            stats.Children.Add(Stat(1, "เลือกไว้จะปรับ", "", Color.FromRgb(0xFF, 0x3B, 0x3B), out _stSel, out _stSelSub));
            stats.Children.Add(Stat(2, "ชุดค่า", "", Color.FromRgb(0x64, 0xD2, 0xFF), out _stPreset, out _stPresetSub));
            DockPanel.SetDock(stats, Dock.Top); main.Children.Add(stats);

            // แถบปุ่มลอยด้านล่าง
            var actions = new DockPanel { LastChildFill = false };
            _dry = new CheckBox { Content = "จำลอง", Margin = new Thickness(0, 0, 16, 0), ToolTip = "จำลอง — แสดงว่าจะเปลี่ยนอะไร โดยไม่แก้ไขจริง" };
            _dry.Click += (s, e) => UpdateCounts();
            _rp = new CheckBox { Content = "Restore Point", IsChecked = true, ToolTip = "สร้าง System Restore Point ก่อนปรับแต่ง" };
            actions.Children.Add(_dry); actions.Children.Add(_rp);
            Button IconBtn(string glyph, string text)
            {
                var c = new StackPanel { Orientation = Orientation.Horizontal };
                c.Children.Add(Glass.Icon(glyph, 13, Theme.Text)); var lbl = T(text, 13, Theme.Text, null, new Thickness(7, 0, 0, 0)); c.Children.Add(lbl); _compactLabels.Add(lbl);
                var b = new Button { Content = c, Margin = new Thickness(6, 0, 0, 0), Padding = new Thickness(12, 8, 14, 8) };
                System.Windows.Automation.AutomationProperties.SetName(b, text);
                return b;
            }
            _apply = new Button { Content = "ปรับแต่ง", Style = (Style)Theme.Dict["AccentButton"], FontSize = 15, Padding = new Thickness(34, 11, 34, 11), Margin = new Thickness(12, 0, 0, 0), MinWidth = 150 };
            _apply.Click += (s, e) => Guard(DoApply);
            _boost = IconBtn("", "เร่งเกม");
            _restore = IconBtn("", "กู้คืน");
            _restore.ToolTip = "กู้คืนจาก backup ล่าสุด (ย้อนการปรับแต่งครั้งล่าสุด)";
            _check = IconBtn("", "ตรวจสถานะ");
            _check.Click += (s, e) => Guard(CheckStatus);
            _restore.Click += (s, e) => Guard(() => RestoreFile("latest"));
            _boost.Click += (s, e) => Guard(DoBoost);
            var junkBtn = IconBtn("", "ล้างขยะ");   // ไอคอนถังขยะ — เปิดหน้าสแกน/เลือกก่อนลบเสมอ
            junkBtn.ToolTip = "สแกนขยะ (cache FiveM, build เก่า, Temp, Windows Update ฯลฯ) แล้วเลือกเองว่าจะลบอะไร";
            junkBtn.Click += (s, e) => Guard(() => new JunkWindow(this).ShowDialog());
            foreach (var b in new[] { _apply, _boost, junkBtn, _restore }) { DockPanel.SetDock(b, Dock.Right); actions.Children.Add(b); }
            _check.Padding = new Thickness(12, 5, 14, 5); _check.Margin = new Thickness(6, 0, 0, 0);
            var actionBar = Glass.Surface(actions, new Thickness(0, 12, 0, 0), new Thickness(18, 10, 10, 10), 30, shadow: true, fill: 0x10);
            DockPanel.SetDock(actionBar, Dock.Bottom); main.Children.Add(actionBar);

            // รายการ
            var listHead = new DockPanel { Margin = new Thickness(4, 0, 4, 8) };
            var allBtn = _allBtn = new Button { Content = "เลือกทั้งหมด", Padding = new Thickness(12, 5, 12, 5), Margin = new Thickness(6, 0, 0, 0), FontSize = 12 };
            var noneBtn = _noneBtn = new Button { Content = "ไม่เลือก", Padding = new Thickness(12, 5, 12, 5), Margin = new Thickness(6, 0, 0, 0), FontSize = 12 };
            allBtn.Click += (s, e) => Guard(() => SelectVisible(true));
            noneBtn.Click += (s, e) => Guard(() => SelectVisible(false));
            DockPanel.SetDock(noneBtn, Dock.Right); DockPanel.SetDock(allBtn, Dock.Right); DockPanel.SetDock(_check, Dock.Right);
            listHead.Children.Add(noneBtn); listHead.Children.Add(allBtn); listHead.Children.Add(_check);
            _status = new TextBlock { Foreground = Theme.Muted, VerticalAlignment = VerticalAlignment.Center, FontSize = 12.5 };
            listHead.Children.Add(_status);
            DockPanel.SetDock(listHead, Dock.Top); main.Children.Add(listHead);
            _list = new StackPanel { Margin = new Thickness(0, 0, 6, 4) };
            foreach (var r in _rows) _list.Children.Add(BuildRow(r));
            main.Children.Add(new ScrollViewer { Content = _list, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
            // คอลัมน์กลาง: รายการ tweak (main) หรือหน้า "ข้อมูลเครื่อง" สลับกันแสดง
            _mainCol = main;
            _pcPage = new PcPage { Visibility = Visibility.Collapsed };
            var center = new Grid();
            center.Children.Add(main); center.Children.Add(_pcPage);
            Grid.SetColumn(center, 1); root.Children.Add(center);

            // ---------------- inspector (รายละเอียด / บันทึก)
            var insp = new DockPanel();
            var itabs = new StackPanel { Orientation = Orientation.Horizontal };
            _tabDetail = new RadioButton { Content = "รายละเอียด", Style = (Style)Theme.Dict["Tab"], GroupName = "insp", IsChecked = true, MinWidth = 110 };
            _tabLog = new RadioButton { Content = "บันทึก", Style = (Style)Theme.Dict["Tab"], GroupName = "insp", MinWidth = 110 };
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

        /// <summary>จอแคบ: แผงขวาแคบลง และปุ่มในแถบล่าง/เครื่องมือเหลือแค่ไอคอน (ข้อความอยู่ใน tooltip)</summary>
        private void Responsive()
        {
            if (_inspCol == null) return;
            double w = ActualWidth;
            _inspCol.Width = new GridLength(w < 1420 ? 330 : 392);
            bool compact = w < 1380;
            foreach (var l in _compactLabels)
            {
                l.Visibility = compact ? Visibility.Collapsed : Visibility.Visible;
                if (l.Parent is FrameworkElement p && p.Parent is Button b) b.ToolTip = compact ? l.Text : null;
            }
        }

        private void ShowInspector(bool log)
        {
            if (_detailScroll == null || _logView == null) return;
            _detailScroll.Visibility = log ? Visibility.Collapsed : Visibility.Visible;
            _logView.Visibility = log ? Visibility.Visible : Visibility.Collapsed;
            if (log) _logBox.ScrollToEnd();
            Anim.Enter(log ? _logView : _detailScroll, 0, 10, 0, 380);
        }

        private PcPage _pcPage;
        private UIElement _mainCol;

        /// <summary>เมนู "ข้อมูลเครื่อง" (กลุ่มเดียวกับหมวด — เลือกหมวดอื่นแล้วกลับไปหน้ารายการเอง)</summary>
        private UIElement PcSideItem()
        {
            var dp = new DockPanel();
            var ic = Glass.Icon("", 14, Theme.Text);
            ic.Width = 20; ic.Margin = new Thickness(0, 0, 10, 0);
            DockPanel.SetDock(ic, Dock.Left);
            dp.Children.Add(ic);
            dp.Children.Add(new TextBlock { Text = "ข้อมูลเครื่อง", VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis });
            var rb = new RadioButton { Content = dp, Style = (Style)Theme.Dict["SideItem"], GroupName = "cat", Tag = "PC", HorizontalContentAlignment = HorizontalAlignment.Stretch, ToolTip = "สเปกและสถานะของเครื่อง (ดูอย่างเดียว)" };
            ToolTipService.SetInitialShowDelay(rb, 600);
            System.Windows.Automation.AutomationProperties.SetName(rb, "ข้อมูลเครื่อง");
            rb.Checked += (s, e) =>
            {
                if (_pcPage == null) return;
                _mainCol.Visibility = Visibility.Collapsed;
                _pcPage.Visibility = Visibility.Visible;
                _pcPage.ShowPage();
            };
            rb.Unchecked += (s, e) =>
            {
                if (_pcPage == null) return;
                _pcPage.HidePage();
                _pcPage.Visibility = Visibility.Collapsed;
                _mainCol.Visibility = Visibility.Visible;
            };
            return rb;
        }

        private TextBlock _planLabel;

        /// <summary>เมนู Power plan ใน sidebar: เปิดหน้าเลือก plan (รวมชุด Atom) + แสดง plan ที่ใช้อยู่</summary>
        private UIElement PowerSideItem()
        {
            var dp = new DockPanel();
            var ic = Glass.Icon("", 14, Theme.Text);   // สายฟ้า
            ic.Width = 20; ic.Margin = new Thickness(0, 0, 10, 0);
            DockPanel.SetDock(ic, Dock.Left);
            dp.Children.Add(ic);
            var sp = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            sp.Children.Add(new TextBlock { Text = "Power plan", TextTrimming = TextTrimming.CharacterEllipsis });
            _planLabel = new TextBlock { Foreground = Theme.Muted, FontSize = 11, TextTrimming = TextTrimming.CharacterEllipsis };
            sp.Children.Add(_planLabel);
            dp.Children.Add(sp);
            // ไม่ใช่หน้าในหน้าต่างหลัก -> กดแล้วเปิดหน้าต่าง Power plan และไม่ค้างสถานะถูกเลือก
            var rb = new RadioButton { Content = dp, Style = (Style)Theme.Dict["SideItem"], GroupName = "power", HorizontalContentAlignment = HorizontalAlignment.Stretch, ToolTip = "เลือก / เพิ่ม power plan (รวมชุด Atom 20 แบบ)" };
            ToolTipService.SetInitialShowDelay(rb, 600);
            System.Windows.Automation.AutomationProperties.SetName(rb, "Power plan");
            rb.Click += (s, e) => { rb.IsChecked = false; Guard(ShowPower); };
            // อัปเดตชื่อ plan ที่ใช้อยู่ทุกครั้งที่กลับมาที่หน้าต่างหลัก (เช่น หลังปิดหน้าต่าง Power plan)
            Activated += (s, e) => RefreshPlanLabel();
            RefreshPlanLabel();
            return rb;
        }

        private void RefreshPlanLabel()
        {
            System.Threading.Tasks.Task.Run(() =>
            {
                string name;
                try { name = PowerPlans.List().FirstOrDefault(x => x.Active)?.Name; } catch { name = null; }
                Dispatcher.BeginInvoke(new Action(() => { if (_planLabel != null) _planLabel.Text = name == null ? "" : "ใช้อยู่: " + name; }));
            });
        }

        private UIElement SideItem(string key, string label)
        {
            var dp = new DockPanel();
            var badge = new TextBlock { Foreground = Theme.Muted, FontSize = 11, VerticalAlignment = VerticalAlignment.Center };
            var bb = new Border { Background = new SolidColorBrush(Color.FromArgb(0x1C, 255, 255, 255)), CornerRadius = new CornerRadius(9), Padding = new Thickness(7, 1, 7, 2), Child = badge };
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
            System.Windows.Automation.AutomationProperties.SetName(rb, label);
            rb.Checked += (s, e) => { _cat = (string)((RadioButton)s).Tag; ApplyFilter(); };
            return rb;
        }

        private static string Summary(string desc)
        {
            string first = (desc ?? "").Split('\n')[0].Trim().TrimStart('-', '•', ' ');
            return first.Length > 110 ? first.Substring(0, 108) + "…" : first;
        }

        private static readonly Brush RowFill = Glass.Dark(0x6A), RowFillHover = new LinearGradientBrush(Color.FromArgb(0x80, 0x34, 0x36, 0x46), Color.FromArgb(0x70, 0x1E, 0x20, 0x2A), 45), RowRim = Glass.Rim(0x60, 0x30);
        private static readonly Brush RowSelFill = new LinearGradientBrush(Color.FromArgb(0x88, 0x4A, 0x32, 0x16), Color.FromArgb(0x70, 0x22, 0x1A, 0x14), 45);

        private UIElement BuildRow(Row r)
        {
            var g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var rc = Theme.Risk(r.T.Risk);
            var bubble = new Border
            {
                Width = 40, Height = 40, CornerRadius = new CornerRadius(12), Margin = new Thickness(0, 0, 14, 0), VerticalAlignment = VerticalAlignment.Center,
                Background = Glass.Fill(0x1C), BorderBrush = Glass.Rim(0xA0, 0x50), BorderThickness = new Thickness(1),
                Child = Glass.Icon(CatIcon.TryGetValue(r.T.Category, out var gl) ? gl : "", 16, Theme.Text)
            };
            Grid.SetColumn(bubble, 0); g.Children.Add(bubble);

            var txt = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            // ชื่อ + ป้าย อยู่ใน TextBlock เดียว -> ตัดเป็น "…" เมื่อยาวเกิน ไม่ล้นทับคอลัมน์สถานะ
            var nameLine = new TextBlock { FontSize = 14, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 0, 12, 0) };
            nameLine.Inlines.Add(new Run(r.T.Name));
            Border Chip(string text, Brush fg) => new Border
            {
                CornerRadius = new CornerRadius(8), Padding = new Thickness(7, 0, 7, 1), Margin = new Thickness(8, 0, 0, -2),
                Background = new SolidColorBrush(Color.FromArgb(0x1C, 255, 255, 255)), Child = new TextBlock { Text = text, FontSize = 10.5, FontWeight = FontWeights.Normal, Foreground = fg }
            };
            if (r.T.Reboot) nameLine.Inlines.Add(new InlineUIContainer(Chip("รีสตาร์ท", Theme.Muted)) { BaselineAlignment = BaselineAlignment.Center });
            if (r.T.OS != "All") nameLine.Inlines.Add(new InlineUIContainer(Chip("Win" + r.T.OS, Theme.Info)) { BaselineAlignment = BaselineAlignment.Center });
            txt.Children.Add(nameLine);
            txt.Children.Add(new TextBlock { Text = Summary(r.T.Desc), Foreground = Theme.Muted, FontSize = 12, Margin = new Thickness(0, 3, 12, 0), TextTrimming = TextTrimming.CharacterEllipsis });
            Grid.SetColumn(txt, 1); g.Children.Add(txt);

            var right = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            // สถานะ: จุดสี + ข้อความ
            var stp = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            r.Dot = new System.Windows.Shapes.Ellipse { Width = 7, Height = 7, Fill = Theme.Muted, Margin = new Thickness(0, 1, 6, 0), VerticalAlignment = VerticalAlignment.Center };
            r.State = new TextBlock { Text = "…", Foreground = Theme.Muted, FontSize = 12, VerticalAlignment = VerticalAlignment.Center };
            stp.Children.Add(r.Dot); stp.Children.Add(r.State);
            right.Children.Add(new Border { Width = 92, Child = stp });
            // ความเสี่ยง
            var risk = new StackPanel { Orientation = Orientation.Horizontal, Width = 74, VerticalAlignment = VerticalAlignment.Center };
            risk.Children.Add(Glass.Icon(r.T.Risk == "Low" ? "" : "", 11, rc));
            risk.Children.Add(new TextBlock { Text = "เสี่ยง" + RiskTh(r.T.Risk), Foreground = rc, FontSize = 12, Margin = new Thickness(5, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center });
            right.Children.Add(risk);
            r.Cb = new CheckBox { Tag = r, Margin = new Thickness(6, 0, 0, 0) };
            System.Windows.Automation.AutomationProperties.SetName(r.Cb, r.T.Id);
            // สวิตช์ = ใช้ / ย้อนรายการนี้ทันที (ไม่ต้องกด ปรับแต่ง)
            r.Cb.Click += (s, e) =>
            {
                var cb = (CheckBox)s;
                var row = (Row)cb.Tag;
                if (_busy) { cb.IsChecked = row.En; return; }
                bool on = cb.IsChecked == true;
                Guard(() => ToggleRow(row, on));
            };
            right.Children.Add(r.Cb);
            Grid.SetColumn(right, 2); g.Children.Add(right);

            r.Root = new Border
            {
                Child = g, Tag = r, Background = RowFill, BorderBrush = RowRim, BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(18), Padding = new Thickness(12, 11, 16, 11), Margin = new Thickness(0, 0, 0, 8), Cursor = Cursors.Hand,
                ToolTip = new ToolTip { Content = new TextBlock { Text = r.T.Desc, TextWrapping = TextWrapping.Wrap, MaxWidth = 520 } }
            };
            ToolTipService.SetInitialShowDelay(r.Root, 900);
            if (!r.T.Supported(Fmo.Win)) g.Opacity = 0.45;   // ไม่รองรับเครื่องนี้ (จะถูกข้าม)
            r.Root.MouseEnter += (s, e) => { var row = (Row)((Border)s).Tag; if (row != _sel) row.Root.Background = RowFillHover; };
            r.Root.MouseLeave += (s, e) => { var row = (Row)((Border)s).Tag; if (row != _sel) row.Root.Background = RowFill; };
            r.Root.MouseLeftButtonUp += (s, e) => { if (!(e.OriginalSource is DependencyObject d && IsInCheckBox(d))) Select((Row)((Border)s).Tag); };
            r.Root.MouseRightButtonUp += (s, e) =>
            {
                var row = (Row)((Border)s).Tag;
                Select(row);
                if (_busy) return;
                var m = NewMenu();
                m.Items.Add(MI("ใช้เฉพาะรายการนี้", () => ApplySingle(row, false)));
                m.Items.Add(MI("จำลองเฉพาะรายการนี้", () => ApplySingle(row, true)));
                m.Items.Add(MI("ย้อนกลับรายการนี้ (ค่าก่อนใช้โปรแกรม)", () => RevertRow(row)));
                m.Items.Add(MI("รีเซ็ตค่าที่ปรับเป็นค่าเริ่มต้น", () => { row.P = Engine.MergeParams(row.T, null); MarkCustom(); ShowDetail(row); }));
                Theme.ShowMenu(m, (Border)s, alignRightBelow: false);
            };
            return r.Root;
        }

        private void SetState(Row r, string st)
        {
            r.State.Text = st;
            Brush c = st == Engine.StOn ? Theme.Low : st == Engine.StPartial ? Theme.Medium : st == Engine.StNA ? new SolidColorBrush(Color.FromArgb(0x50, 255, 255, 255)) : Theme.Muted;
            r.State.Foreground = st == Engine.StOn ? Theme.Low : st == Engine.StPartial ? Theme.Medium : Theme.Muted;
            r.Dot.Fill = c;
        }

        /// <summary>ตัวเลือกของ param ที่เป็นค่าตายตัว (ค่า -> ป้ายภาษาไทย)</summary>
        private static List<KeyValuePair<string, string>> Choices(string id, string key)
        {
            KeyValuePair<string, string> K(string k, string label) => new KeyValuePair<string, string>(k, label);
            switch (key)
            {
                case "Profile": return Graphics.ProfileNames.Select(n => K(n, n == "Auto" ? "อัตโนมัติ" : n == "Custom" ? "กำหนดเอง" : n)).ToList();
                case "Mode": return id == "sys.search" ? new List<KeyValuePair<string, string>> { K("demand", "Manual"), K("disabled", "ปิด") } : new List<KeyValuePair<string, string>> { K("disabled", "ปิด"), K("demand", "Manual") };
                case "Priority": return new List<KeyValuePair<string, string>> { K("High", "สูง"), K("AboveNormal", "สูงกว่าปกติ"), K("Normal", "ปกติ"), K("None", "ไม่แตะ") };
                case "Affinity": return new List<KeyValuePair<string, string>> { K("auto", "อัตโนมัติ"), K("ccd0", "CCD0"), K("ccd1", "CCD1"), K("nosmt", "ไม่ใช้ SMT"), K("off", "ไม่แตะ") };
                case "DayOfWeek": return new List<KeyValuePair<string, string>> { K("Monday", "จ."), K("Tuesday", "อ."), K("Wednesday", "พ."), K("Thursday", "พฤ."), K("Friday", "ศ."), K("Saturday", "ส."), K("Sunday", "อา.") };
                case "SchedulingCategory": case "SFIOPriority": return new List<KeyValuePair<string, string>> { K("High", "High"), K("Medium", "Medium"), K("Low", "Low") };
                default: return null;
            }
        }

        private static string RiskTh(string r) => r == "High" ? "สูง" : r == "Medium" ? "กลาง" : "ต่ำ";

        private static readonly Dictionary<string, string> PresetTh = new Dictionary<string, string> { ["Safe"] = "ปลอดภัย", ["Balanced"] = "สมดุล", ["Extreme"] = "สุดขีด", ["Recommended"] = "แนะนำ" };
        private static string PresetName(string k) => k == null ? "กำหนดเอง" : PresetTh.TryGetValue(k, out var t) ? t : k;

        private static bool IsInCheckBox(DependencyObject d)
        {
            while (d != null) { if (d is CheckBox) return true; d = d is Visual || d is System.Windows.Media.Media3D.Visual3D ? VisualTreeHelper.GetParent(d) : LogicalTreeHelper.GetParent(d); }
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
            if (_busy) { Fmo.Log("กำลังทำงานอยู่ — รอให้เสร็จก่อน", LogLevel.WARN); return; }
            try { a(); }
            catch (Exception e) { Fmo.Log("ผิดพลาด: " + Engine.Unwrap(e).Message, LogLevel.ERR); }
        }

        private void SetBusy(bool b, string msg = null)
        {
            _busy = b;
            foreach (var c in new Control[] { _apply, _tools, _check, _restore, _boost, _dry, _rp, _allBtn, _noneBtn }) if (c != null) c.IsEnabled = !b;
            foreach (var t in _presetTabs.Values) t.IsEnabled = !b;
            foreach (var r in _rows) r.Cb.IsEnabled = !b;
            if (_detail != null) _detail.IsEnabled = !b;
            _apply.Content = b ? "กำลังทำ..." : "ปรับแต่ง";
            Cursor = b ? Cursors.AppStarting : null;
            if (msg != null) _status.Text = msg;
            if (_tabDetail != null) _tabDetail.IsEnabled = _tabLog.IsEnabled = true;
        }

        /// <summary>งานหนักรันใน background thread — UI ไม่ค้าง, clear busy ใน finally เสมอ</summary>
        /// <param name="readOnly">งานอ่านอย่างเดียว (ปิดหน้าต่างกลางทางได้) — ไม่ระบุ = เท่ากับ !showLog</param>
        private void RunBusy(string msg, Action work, Action after = null, bool showLog = true, bool? readOnly = null)
        {
            if (_busy) return;
            if (showLog && _tabLog != null) _tabLog.IsChecked = true;   // งานที่ผู้ใช้สั่ง -> เปิดแท็บบันทึกให้เห็นความคืบหน้า
            _busyReadOnly = readOnly ?? !showLog;   // ตรวจสถานะ / ตรวจเครื่อง = อ่านอย่างเดียว ปิดหน้าต่างกลางทางได้
            SetBusy(true, msg);
            _cancel = false;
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
                    try { SetBusy(false); } finally { _busy = false; }
                    UpdateCounts();
                }
            }, TaskScheduler.FromCurrentSynchronizationContext());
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
            _presetDesc.Text = "กำหนดเอง — ปรับเองจากชุดค่าสำเร็จรูป";
            UpdateCounts();
        }

        private void OnClosing(object sender, System.ComponentModel.CancelEventArgs e)
        {
            if (!_busy || _busyReadOnly) { SaveLast(); return; }   // งานอ่านอย่างเดียว (ตรวจสถานะตอนเปิด) ปิดได้ทันที
            e.Cancel = true;
            _cancel = true;
            ThaiBox.Show(this, "กำลังทำงานอยู่ — ปิดหน้าต่างไม่ได้จนกว่างานจะเสร็จ\n(ขอให้หยุดหลังรายการปัจจุบันแล้ว)", Fmo.Brand, MessageBoxButton.OK, MessageBoxImage.Warning);
        }

        private bool Confirm(string msg)
        {
            if (Dispatcher.CheckAccess()) return ThaiBox.Show(this, msg, Fmo.Brand, MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes;
            return Dispatcher.Invoke(() => ThaiBox.Show(this, msg, Fmo.Brand, MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes);
        }

        private void FlushLog()
        {
            if (_logQ.IsEmpty) return;
            int n = 0;
            while (n < 400 && _logQ.TryDequeue(out var it))
            {
                _logBox.Add(it.Item1, it.Item2);
                n++;
            }
            _logBox.Flushed();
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
            foreach (var kv in _badges)
            {
                var rs = _rows.Where(r => kv.Key == "All" || r.T.Category == kv.Key).ToList();
                kv.Value.Text = $"{rs.Count(r => r.En)}/{rs.Count}";
                kv.Value.Foreground = rs.Any(r => r.En) ? BadgeOn : Theme.Muted;   // แดงอ่อน: อ่านออกทั้งบนพื้นใสและแถวที่เลือก (พื้นแดง)
            }
            int sel = _rows.Count(r => r.En), high = _rows.Count(r => r.En && r.T.Risk == "High"), reboot = _rows.Count(r => r.En && r.T.Reboot);
            var vis = _rows.Where(r => _cat == "All" || r.T.Category == _cat).ToList();
            if (!_busy) _status.Text = $"{vis.Count} รายการในหมวดนี้ · เลือก {vis.Count(r => r.En)}";
            // การ์ดสถิติ
            int applied = _rows.Count(r => r.State != null && r.State.Text == Engine.StOn), partial = _rows.Count(r => r.State != null && r.State.Text == Engine.StPartial);
            int supported = _rows.Count(r => r.T.Supported(Fmo.Win));
            if (_stApplied != null)
            {
                Anim.Count(_stApplied, applied, v => $"{v} / {supported}");
                _stAppliedSub.Text = partial > 0 ? $"บางส่วน {partial} รายการ" : "รายการที่รองรับเครื่องนี้";
                double w = (_stBar.Parent as FrameworkElement)?.ActualWidth ?? 0;
                Anim.Width(_stBar, supported == 0 || w <= 0 ? 0 : w * applied / supported);
                Anim.Count(_stSel, sel, v => v.ToString(CultureInfo.InvariantCulture), 400);
                _stSelSub.Text = $"ความเสี่ยงสูง {high} · ต้องรีสตาร์ท {reboot}";
                _stSelSub.Foreground = high > 0 ? Theme.High : Theme.Muted;
                _stPreset.Text = PresetName(_preset);
                _stPresetSub.Text = _dry != null && _dry.IsChecked == true ? "โหมดจำลอง — ไม่แก้ไขจริง" : _preset != null ? "กด ปรับแต่ง เพื่อใช้ทั้งชุด" : "เปิด/ปิดสวิตช์ = ใช้ทันที";
            }
        }

        private void MarkCustom()
        {
            if (_suppress || _preset == null) return;
            _preset = null;
            _suppress = true;
            try { foreach (var t in _presetTabs.Values) t.IsChecked = false; }   // ยกเลิกไฮไลต์เมื่อกลายเป็น Custom
            finally { _suppress = false; }
            _presetDesc.Text = "กำหนดเอง — ปรับเองจากชุดค่าสำเร็จรูป";
            UpdateCounts();
        }

        /// <summary>เลือก/ไม่เลือกทั้งหมดในหมวดที่แสดงอยู่ (batch — อัปเดตตัวนับครั้งเดียว)</summary>
        private void SelectVisible(bool on)
        {
            foreach (var r in _rows.Where(r => _cat == "All" || r.T.Category == _cat))
            {
                if (on && r.T.Risk == "High") continue;   // ไม่เลือก High อัตโนมัติ
                if (on && !r.T.Supported(Fmo.Win)) continue;
                r.En = on; r.Cb.IsChecked = on;
            }
            if (on && _rows.Any(r => (_cat == "All" || r.T.Category == _cat) && r.T.Risk == "High")) Fmo.Log("รายการความเสี่ยงสูง (High) ไม่ถูกเลือกอัตโนมัติ — ติ๊กเองถ้าต้องการ", LogLevel.WARN);
            MarkCustom(); UpdateCounts();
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
                    r.Cb.IsChecked = r.En;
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
            Fmo.Log("โหลดชุดค่า: " + PresetName(key), LogLevel.OK);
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
            var meta = new TextBlock { Margin = new Thickness(0, 4, 0, 12), FontSize = 12, TextWrapping = TextWrapping.Wrap };
            meta.Inlines.Add(new Run(r.T.Id + "  ·  ") { Foreground = Theme.Muted });
            meta.Inlines.Add(new Run("ความเสี่ยง" + RiskTh(r.T.Risk)) { Foreground = Theme.Risk(r.T.Risk) });
            meta.Inlines.Add(new Run((r.T.Reboot ? "  ·  ต้องรีสตาร์ท" : "") + (r.T.OS != "All" ? "  ·  เฉพาะ Windows " + r.T.OS : "") + (r.T.Supported(Fmo.Win) ? "" : "  ·  ไม่รองรับเครื่องนี้")) { Foreground = Theme.Muted });
            _detail.Children.Add(meta);
            _detail.Children.Add(new TextBlock { Text = r.T.Desc, TextWrapping = TextWrapping.Wrap, Foreground = Theme.Text, LineHeight = 20 });

            if (r.P.Count > 0)
            {
                _detail.Children.Add(new TextBlock { Text = "ค่าที่ปรับได้", FontWeight = FontWeights.SemiBold, Foreground = Theme.Accent, Margin = new Thickness(0, 18, 0, 8) });
                foreach (var key in r.P.Keys.ToList()) _detail.Children.Add(ParamEditor(r, key));
                var reset = new Button { Content = "รีเซ็ตเป็นค่าเริ่มต้น", HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 10, 0, 0) };
                reset.Click += (s, e) => Guard(() => { r.P = Engine.MergeParams(r.T, null); MarkCustom(); ShowDetail(r); });
                _detail.Children.Add(reset);
            }
            var btns = new WrapPanel { Margin = new Thickness(0, 18, 0, 0) };
            var one = new Button { Content = "ใช้เฉพาะรายการนี้", Margin = new Thickness(0, 0, 6, 6) };
            var rev = new Button { Content = "ย้อนกลับรายการนี้", Margin = new Thickness(0, 0, 6, 6) };
            one.Click += (s, e) => Guard(() => ApplySingle(r, _dry.IsChecked == true));
            rev.Click += (s, e) => Guard(() => RevertRow(r));
            btns.Children.Add(one); btns.Children.Add(rev);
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
                cb.Click += (s, e) => { if (_busy) return; r.P[key] = cb.IsChecked == true; MarkCustom(); };
                sp.Children.Add(cb);
                return sp;
            }
            // ค่าที่มีตัวเลือกตายตัว -> ปุ่มเลือก (กันพิมพ์ผิด) — ค่าที่ไม่อยู่ในรายการ (เช่น affinity 0xFFFF) ยังใช้ช่องพิมพ์
            var opts = Choices(r.T.Id, key);
            string cur = Convert.ToString(v, CultureInfo.InvariantCulture) ?? "";
            if (def is string && opts != null && (cur == "" || opts.Any(o => string.Equals(o.Key, cur, StringComparison.OrdinalIgnoreCase))))
            {
                sp.Children.Add(new TextBlock { Text = key, Foreground = Theme.Muted, FontSize = 12, Margin = new Thickness(0, 0, 0, 5) });
                var wrap = new WrapPanel();
                string group = "p_" + r.T.Id + "_" + key;
                foreach (var o in opts)
                {
                    var rb = new RadioButton { Content = o.Value, Tag = o.Key, GroupName = group, Style = (Style)Theme.Dict["Tab"], IsChecked = string.Equals(o.Key, cur, StringComparison.OrdinalIgnoreCase) };
                    rb.Checked += (s, e) => { if (_busy || _suppress) return; r.P[key] = (string)((RadioButton)s).Tag; MarkCustom(); };
                    wrap.Children.Add(rb);
                }
                var box = Glass.Card(wrap, new Thickness(0), 19, 0x08); box.Padding = new Thickness(4); box.HorizontalAlignment = HorizontalAlignment.Left;
                sp.Children.Add(box);
                return sp;
            }
            sp.Children.Add(new TextBlock { Text = key, Foreground = Theme.Muted, FontSize = 12, Margin = new Thickness(0, 0, 0, 3) });
            var tb = new TextBox();
            System.Windows.Automation.AutomationProperties.SetName(tb, "param:" + key);
            var err = new TextBlock { Foreground = Theme.High, FontSize = 11, Visibility = Visibility.Collapsed, TextWrapping = TextWrapping.Wrap };
            if (def is IList || v is IList)
            {
                tb.AcceptsReturn = true; tb.TextWrapping = TextWrapping.NoWrap; tb.MinHeight = 60; tb.MaxHeight = 180; tb.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
                tb.Text = string.Join("\r\n", new P(new JObj { ["x"] = v }).List("x"));
                sp.Children.Add(new TextBlock { Text = "(หนึ่งรายการต่อบรรทัด)", Foreground = Theme.Muted, FontSize = 11 });
            }
            else if (def is JObj || v is JObj)
            {
                tb.AcceptsReturn = true; tb.TextWrapping = TextWrapping.NoWrap; tb.MinHeight = 60; tb.MaxHeight = 220; tb.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
                tb.Text = string.Join("\r\n", ((JObj)v ?? new JObj()).Select(kv => kv.Key + "=" + (kv.Value is bool b ? (b ? "true" : "false") : Convert.ToString(kv.Value, CultureInfo.InvariantCulture))));
                sp.Children.Add(new TextBlock { Text = "(key=value หนึ่งค่าต่อบรรทัด)", Foreground = Theme.Muted, FontSize = 11 });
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
                foreach (var s in snapshot) states[s.r] = Engine.State(s.r.T, s.p);
            }, () =>
            {
                foreach (var kv in states)
                {
                    SetState(kv.Key, kv.Value);
                }
                Fmo.Log($"ตรวจสถานะ: ใช้แล้ว {states.Count(x => x.Value == Engine.StOn)} / บางส่วน {states.Count(x => x.Value == Engine.StPartial)} / {states.Count} รายการ", LogLevel.OK);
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
                if (items.Count == 0) { if (!quietIfNone) Fmo.Log("ไม่มี tweak ที่ถูก Windows เปลี่ยนกลับ", LogLevel.OK); return; }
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

        private void DoApply()
        {
            bool dry = _dry.IsChecked == true;
            var sel = _rows.Where(r => r.En).ToList();
            if (sel.Count == 0) { Fmo.Log("ยังไม่ได้เลือก tweak", LogLevel.WARN); return; }
            var high = sel.Where(r => r.T.Risk == "High").ToList();
            if (!dry && high.Count > 0 && !Confirm("รายการความเสี่ยงสูง (High):\n\n" + string.Join("\n", high.Select(h => "• " + h.T.Name)) + "\n\nลดความปลอดภัยของระบบ — ยืนยันใช้ไหม?")) return;
            if (!dry && !Confirm($"ใช้ {sel.Count} รายการ{(_rp.IsChecked == true ? " (สร้าง Restore Point ก่อน)" : "")}?\nทุกการเปลี่ยนแปลงถูก backup และกู้คืนได้")) return;
            var cfg = CurrentConfig();
            bool rp = _rp.IsChecked == true;
            Engine.ApplyResult res = null;
            RunBusy(dry ? "กำลังจำลอง..." : "กำลังปรับแต่ง...", () => res = Engine.ApplyConfig(cfg, dry, !rp, () => _cancel), () =>
            {
                if (!dry) SaveLast();   // ปรับจริงแล้ว -> จำไว้ (กรณีรีสตาร์ทเครื่องโดยไม่ได้ปิดโปรแกรม)
                if (res != null && res.NeedReboot && !dry) ThaiBox.Show(this, "เสร็จแล้ว — บางรายการต้องรีสตาร์ทเครื่องเพื่อให้มีผลเต็มที่", Fmo.Brand, MessageBoxButton.OK, MessageBoxImage.Information);
                if (!dry) Dispatcher.BeginInvoke(new Action(CheckStatus), DispatcherPriority.Background);
            });
        }

        /// <summary>
        /// กดสวิตช์ของแถว: เปิด = ใช้รายการนี้ทันที (มี backup), ปิด = ย้อนเป็นค่าก่อนใช้โปรแกรม — ไม่ต้องกด ปรับแต่ง
        /// หมวด Game Booster ยังเป็นแค่การเลือกว่าจะทำอะไรตอนกด เร่งเกม (เช่น ปิดโปรแกรมเบื้องหลัง ไม่ควรเกิดตอนแค่กดสวิตช์)
        /// </summary>
        private void ToggleRow(Row r, bool on)
        {
            void SetOn(bool v) { r.En = v; r.Cb.IsChecked = v; MarkCustom(); UpdateCounts(); }
            bool dry = _dry.IsChecked == true;
            if (r.T.Category == "Booster")
            {
                SetOn(on);
                if (on) Fmo.Log($"เลือก '{r.T.Name}' แล้ว — จะทำตอนกด เร่งเกม", LogLevel.OK);
                return;
            }
            if (on)
            {
                if (!dry && r.T.Risk == "High" && !Confirm($"'{r.T.Name}' ความเสี่ยงสูง — ยืนยันใช้ไหม?")) { SetOn(false); return; }
                SetOn(true);
                RunRow(r, true, dry, showLog: dry);
                return;
            }
            SetOn(false);
            // ยังไม่เคยใช้กับเครื่อง / ไม่รองรับ -> แค่เอาออกจากชุด ไม่มีอะไรให้ย้อน
            if (r.State.Text == Engine.StOff || r.State.Text == Engine.StNA) return;
            if (dry) { Fmo.Log($"จำลอง: จะย้อน '{r.T.Name}' กลับเป็นค่าก่อนใช้โปรแกรม", LogLevel.OK); return; }
            RunRow(r, false, false, showLog: false);
        }

        private void ApplySingle(Row r, bool dry)
        {
            if (!dry && r.T.Risk == "High" && !Confirm($"'{r.T.Name}' ความเสี่ยงสูง — ยืนยันใช้ไหม?")) return;
            RunRow(r, true, dry, showLog: true);
        }

        private void RevertRow(Row r)
        {
            if (!Confirm($"ย้อน '{r.T.Name}' กลับเป็นค่าก่อนใช้โปรแกรม?")) return;
            RunRow(r, false, false, showLog: true);
        }

        /// <summary>ใช้ / ย้อน tweak เดียว แล้วตรวจสถานะเฉพาะแถวนั้น (เร็วกว่าตรวจทั้งหมด) + ให้สวิตช์ตรงกับผล</summary>
        /// <param name="showLog">false = ไม่สลับไปแท็บบันทึก (กดสวิตช์) — ยกเว้นมีปัญหา</param>
        private void RunRow(Row r, bool on, bool dry, bool showLog)
        {
            var p = r.P.Clone();
            bool wasApplied = r.State.Text == Engine.StOn || r.State.Text == Engine.StPartial;
            string result = null, state = null;
            string verb = dry ? "กำลังจำลอง: " : on ? "กำลังใช้: " : "กำลังย้อนกลับ: ";
            RunBusy(verb + r.T.Name, () =>
            {
                if (on) result = Engine.RunSingle(r.T.Id, p, dry);
                else result = Backup.RevertTweak(r.T.Id) ? "OK" : "Failed";
                if (!dry) state = Engine.State(r.T, p);
            }, () =>
            {
                if (state != null) SetState(r, state);
                if (dry) return;
                bool ok = result == "OK" || result == "Partial";
                // ใช้ไม่สำเร็จ / ถูกข้าม -> สวิตช์กลับเป็นปิด (Game Booster คงการเลือกเดิมไว้)
                if (on && !ok && r.T.Category != "Booster") { r.En = false; r.Cb.IsChecked = false; }
                if (on && ok && r.T.Category != "Booster" && !r.En) { r.En = true; r.Cb.IsChecked = true; MarkCustom(); }
                if (!on && r.T.Category != "Booster" && r.En) { r.En = false; r.Cb.IsChecked = false; MarkCustom(); }
                if (on && ok) Fmo.Log($"ใช้ '{r.T.Name}' แล้ว{(r.T.Reboot ? " — ต้องรีสตาร์ทเครื่องเพื่อให้มีผลเต็มที่" : "")}", r.T.Reboot ? LogLevel.WARN : LogLevel.OK);
                // มีปัญหา -> เปิดแท็บบันทึกให้เห็นสาเหตุ
                if ((on && result != "OK") || (!on && result != "OK" && wasApplied)) _tabLog.IsChecked = true;
                SaveLast();
            }, showLog: showLog, readOnly: false);
        }

        private void RestoreFile(string file)
        {
            if (file == "latest")
            {
                var f = Backup.List().FirstOrDefault();
                if (f == null) { Fmo.Log("ไม่พบไฟล์ backup", LogLevel.WARN); return; }
                if (!Confirm($"กู้คืนจาก {f.Name} ?")) return;
                file = f.FullName;
            }
            RunBusy("กำลังกู้คืน...", () => Backup.RestoreFile(file), () => Dispatcher.BeginInvoke(new Action(CheckStatus), DispatcherPriority.Background));
        }

        private void DoBoost()
        {
            var pa = _rows.Where(r => r.T.Category == "Booster").ToDictionary(r => r.T.Id, r => r.P.Clone());
            var en = _rows.Where(r => r.T.Category == "Booster" && r.En).Select(r => r.T.Id).ToList();
            if (en.Contains("booster.killbg") && !Confirm("Game Booster จะปิดโปรแกรมเหล่านี้ (งานที่ยังไม่ save จะหาย):\n" + string.Join(", ", new P(pa["booster.killbg"]).List("Processes")) + "\n\nทำต่อไหม?")) return;
            RunBusy("Game Booster...", () => Engine.Boost(pa, en));
        }

        private void RunSingleTool(string id, JObj over, string msg) => RunBusy(msg, () => Engine.RunSingle(id, over, false));

        // ================================================================ FPS: ประวัติ / กระตุก / profiler / จำกัด FPS / mods
        private void ShowFpsHistory()
        {
            List<FpsHistory.Point> pts = null; List<Finding> f = null, st = null;
            RunBusy("กำลังอ่านประวัติ FPS...", () => { pts = FpsHistory.Points(); f = FpsHistory.Findings(pts); st = pts.Count > 0 ? Stutter.Findings() : null; },
                () => Dispatcher.BeginInvoke(new Action(() => new FpsHistoryWindow(this, pts, f, st).Show()), DispatcherPriority.Background), showLog: false);
        }

        private void ShowStutter()
        {
            List<Finding> f = null;
            RunBusy("กำลังวิเคราะห์การกระตุก...", () => f = Stutter.Findings(), () => ShowFindings("ทำไมเกมสะดุด", f,
                "Auto mode จับเวลาที่เฟรมกระตุก (PresentMon) แล้วดูว่าในวินาทีนั้นมีโปรแกรมไหนแย่ง CPU / การ์ดจอ / ดิสก์ หรือ driver / VRAM / ความร้อนมีปัญหา — ผู้ต้องสงสัย = สิ่งที่เกิดตอนกระตุกบ่อยกว่าตอนปกติชัดเจน"), showLog: false);
        }

        private void ProfilerTool()
        {
            var cands = ScriptProfiler.Candidates();
            try { Clipboard.SetText(ScriptProfiler.RecordCmd); } catch { }
            string steps = "วิธีบันทึก (ในเกม):\n" +
                           "1) เข้าเซิร์ฟ ไปยืนจุดที่ FPS ต่ำ\n" +
                           "2) กด F8 แล้ววางคำสั่ง (คัดลอกไว้ให้แล้ว — Ctrl+V):  " + ScriptProfiler.RecordCmd + "\n" +
                           "3) รอจนบันทึกเสร็จ (พิมพ์ profiler status เพื่อดูความคืบหน้า)\n" +
                           "4) พิมพ์:  " + ScriptProfiler.SaveCmd + "\n" +
                           "5) กลับมาที่นี่แล้วเลือกไฟล์ framex.json" +
                           (cands.Count > 0 ? $"\n\nพบไฟล์ล่าสุด: {cands[0].Name} ({cands[0].LastWriteTime:HH:mm}) ใน {cands[0].DirectoryName}" : "") +
                           "\n\nเลือกไฟล์ตอนนี้ไหม?";
            if (!Confirm(steps)) return;
            var d = new Microsoft.Win32.OpenFileDialog { Filter = "FiveM profiler (*.json)|*.json|ทุกไฟล์|*.*", Title = "เลือกไฟล์จาก profiler saveJSON" };
            if (cands.Count > 0) { d.InitialDirectory = cands[0].DirectoryName; d.FileName = cands[0].Name; }
            else if (Directory.Exists(FiveM.Paths().App)) d.InitialDirectory = FiveM.Paths().App;
            if (d.ShowDialog(this) != true) return;
            string file = d.FileName;
            ScriptProfiler.Report rep = null;
            RunBusy("กำลังอ่านไฟล์ profiler...", () => rep = ScriptProfiler.Analyze(file), () =>
            {
                if (rep == null) return;
                var f = ScriptProfiler.Findings(rep);
                Fmo.Log($"profiler: สคริปต์รวม {rep.ScriptMsPerFrame:0.00} ms/เฟรม · หนักสุด {(rep.Resources.Count > 0 ? rep.Resources[0].Name + $" {rep.Resources[0].MsPerFrame:0.00} ms/เฟรม" : "-")}", LogLevel.OK);
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    var w = new FindingsWindow(this, "สคริปต์ไหนกิน FPS", f,
                        "จาก FiveM profiler — ms/เฟรม = เวลาที่ resource ใช้ต่อ 1 เฟรม (60 FPS มีเวลาเฟรมละ 16.7 ms) · เกณฑ์ 'ควรดู' ≥ 0.5 ms และ 'ควรแก้' ≥ 2 ms เป็นเกณฑ์ของ FrameX",
                        rep.Resources.Count > 0 ? "คัดลอกส่งแอดมิน" : null, "ปิด");
                    if (w.ShowDialog() != true) return;
                    try { Clipboard.SetText(ScriptProfiler.AdminText(rep)); Fmo.Log("คัดลอกรายงาน profiler แล้ว — วางใน Discord ได้เลย", LogLevel.OK); }
                    catch (Exception ex) { Fmo.Log("คัดลอกไม่ได้: " + ex.Message, LogLevel.WARN); }
                }), DispatcherPriority.Background);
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
            if (!(Fmo.Win.Gpu ?? "").ToUpperInvariant().Contains("NVIDIA"))
            {
                ThaiBox.Show(this, $"แนะนำจำกัด FPS ที่ {(cap > 0 ? cap.ToString(CultureInfo.InvariantCulture) : "?")}\n{why}\n\nการ์ดจอนี้ FrameX ตั้งให้เองไม่ได้ — ตั้งเองตามนี้:\n{FpsCap.ManualSteps(cap)}", Fmo.Brand, MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }
            string v = InputWindow.Ask(this, "จำกัด FPS ให้นิ่ง", why + "\n\nใส่ FPS ที่ต้องการ (0 = ไม่จำกัด) — ตั้งเป็น Max Frame Rate ในโปรไฟล์ NVIDIA ของ FiveM (ผ่าน NVIDIA Profile Inspector) มีผลเมื่อเปิด FiveM ครั้งถัดไป",
                cap > 0 ? cap.ToString(CultureInfo.InvariantCulture) : "");
            if (v == null) return;
            if (!int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out int fps) || fps < 0 || fps > Nvidia.FrlMax) { Fmo.Log($"ค่า FPS ต้องเป็นตัวเลข 0-{Nvidia.FrlMax}", LogLevel.WARN); return; }
            if (fps > 0 && fps < 30 && !Confirm($"จำกัดที่ {fps} FPS ต่ำมาก — แน่ใจไหม?")) return;
            var row = _rows.First(r => r.T.Id == "gpu.nvidia");
            var p = row.P.Clone(); p["MaxFps"] = (long)fps;
            if (!Confirm($"ตั้ง Max Frame Rate = {(fps == 0 ? "ไม่จำกัด" : fps + " FPS")} ในโปรไฟล์ NVIDIA ของ FiveM?\n\nจะอัปเดตโปรไฟล์ '{p.Str("ProfileName")}' พร้อมค่าอื่นของ gpu.nvidia ตามที่ตั้งไว้ในโปรแกรม (Prefer max performance / Low latency / Texture filter)\nย้อนกลับ: ตั้งใหม่เป็น 0 หรือลบโปรไฟล์ใน NVIDIA Profile Inspector")) return;
            row.P["MaxFps"] = (long)fps;
            MarkCustom();
            if (_sel == row) ShowDetail(row);
            string res = null;
            RunBusy("กำลังตั้ง Max Frame Rate...", () => { Tools.EnsureNpi(Confirm); res = Engine.RunSingle("gpu.nvidia", p, false); }, () =>
            {
                if (res == "OK") Fmo.Log(fps == 0 ? "ยกเลิกการจำกัด FPS แล้ว" : $"จำกัด FPS ที่ {fps} แล้ว — เปิด FiveM ใหม่เพื่อให้มีผล", LogLevel.OK);
                SaveLast();
            });
        }

        private void ModsOff()
        {
            var mods = FiveMInsight.ModsState();
            if (mods.Active == 0) { Fmo.Log("ไม่มี mods ในโฟลเดอร์ FiveM.app\\mods", LogLevel.WARN); return; }
            string list = string.Join("\n", mods.Files.Take(8).Select(x => $"• {x.name} ({x.bytes / 1048576.0:0} MB)")) + (mods.Files.Count > 8 ? $"\n… และอีก {mods.Files.Count - 8} รายการ" : "");
            if (!Confirm($"ย้าย mods ฝั่ง client {mods.Active} รายการ ({mods.ActiveBytes / 1073741824.0:0.0} GB) ไปพักไว้?\n\n{list}\n\nไม่ลบ — เปิดคืนได้จากเมนูเดิม · ต้องปิด FiveM ก่อน")) return;
            RunBusy("กำลังปิด mods...", () => FiveMInsight.SetMods(false));
        }

        /// <summary>เมนูกระจกมืด (ContextMenu อยู่นอก visual tree ของหน้าต่าง ต้องใส่ธีมเอง)</summary>
        private ContextMenu NewMenu()
        {
            var m = new ContextMenu { FontFamily = Theme.Font, FontSize = 13 };
            m.Resources.MergedDictionaries.Add(Theme.Dict);
            m.Opened += (s, e) => Anim.Pop((FrameworkElement)s, 0.92, 360);
            return m;
        }

        /// <summary>หัวข้อกลุ่มในเมนู (กดไม่ได้)</summary>
        private static MenuItem Head(string text) => new MenuItem { Header = new TextBlock { Text = text, FontSize = 11, FontWeight = FontWeights.SemiBold, Foreground = Theme.Accent, Margin = new Thickness(0, 2, 0, -2) }, IsHitTestVisible = false, Focusable = false, MinHeight = 0 };

        private ContextMenu ToolsMenu()
        {
            var m = NewMenu();
            var health = MI("★ สุขภาพเครื่อง — สรุปทุกอย่างในหน้าเดียว", ShowHealth);
            health.FontWeight = FontWeights.SemiBold;
            m.Items.Add(health);
            m.Items.Add(new Separator()); m.Items.Add(Head("ตรวจ / วิเคราะห์"));
            m.Items.Add(MI("ตรวจเครื่อง + แนะนำ tweak ตามสเปก", ShowDiagnostics));
            m.Items.Add(MI("ตรวจ crash ของ FiveM (30 วันล่าสุด)", () => { List<Finding> f = null; RunBusy("กำลังวิเคราะห์ crash...", () => f = Doctor.Crashes(30), () => ShowFindings("Crash ของ FiveM", f, "จาก Windows Event Log (process ที่ล่ม + module ที่ทำให้ล่ม), TDR/WHEA และ log ของ FiveM")); }));
            m.Items.Add(MI("ตรวจค่าที่ Windows เปลี่ยนกลับ", () => CheckDrift(quietIfNone: false)));
            m.Items.Add(MI("วิเคราะห์เซิร์ฟ: กระตุกเพราะเครื่องหรือเซิร์ฟ / เวลาเข้า", () =>
            {
                List<Finding> f = null;
                RunBusy("กำลังอ่าน log ของ FiveM...", () => f = FiveMInsight.ServerFindings(30), () => ShowFindings("วิเคราะห์เซิร์ฟ (30 วัน)", f,
                    "อ่านจาก log ของ FiveM: เวลาเข้าเซิร์ฟแต่ละขั้น, SCRIPT ERROR แยก resource, เกมค้างเพราะสคริปต์, asset ที่โหลดระหว่างเล่น และไฟล์ที่ดาวน์โหลดจากเซิร์ฟไม่สำเร็จ"));
            }));
            m.Items.Add(MI("คัดลอกรายงานส่งแอดมินเซิร์ฟ (วางใน Discord ได้เลย)", CopyAdmin));
            m.Items.Add(MI("รวมไฟล์ crash เป็น zip บน Desktop (ส่งแอดมิน/ทีม FiveM)", MakeBundle));
            m.Items.Add(MI("ตรวจโปรแกรมที่ชนกับ FiveM (crash / FPS ตก / Wi-Fi)", () =>
            {
                List<Finding> f = null;
                RunBusy("กำลังตรวจโปรแกรมที่เปิดอยู่...", () => f = Conflicts.Scan(), () => ShowFindings("โปรแกรมที่ชนกับ FiveM", f, "ตรวจจากโปรแกรมที่เปิดอยู่ตอนนี้ — เปิดโปรแกรมที่ใช้ตอนเล่นตามปกติก่อนตรวจ"), showLog: false);
            }));
            m.Items.Add(MI("สรุปการเล่นจริงล่าสุด (เก็บโดย Auto mode)", () => { List<Finding> f = null; RunBusy("กำลังอ่านสรุปการเล่น...", () => f = PlayStats.Recurring(), () => ShowFindings("สรุปการเล่นจริง", f, "Auto mode เก็บ FPS / VRAM / ความร้อน / NUI / DPC ทุกครั้งที่เล่นเกิน 3 นาที แล้วหาปัญหาที่เกิดซ้ำ")); }));
            m.Items.Add(MI("จัดการ Startup apps", () => new StartupWindow(this).ShowDialog()));
            m.Items.Add(new Separator()); m.Items.Add(Head("วัดผล / ทดสอบ"));
            var fpsHist = MI("★ ประวัติ FPS จากการเล่นจริง — แยกเซิร์ฟ / หลังอัปเดต driver / หลังปรับ tweak", ShowFpsHistory);
            fpsHist.FontWeight = FontWeights.SemiBold;
            m.Items.Add(fpsHist);
            m.Items.Add(MI("ทำไมเกมสะดุด — โปรแกรม/driver ที่แย่งเครื่องตอนกระตุก (จากการเล่นจริง)", ShowStutter));
            m.Items.Add(MI("จำกัด FPS ให้นิ่ง — แนะนำค่าตามจอ + FPS ที่เครื่องทำได้จริง...", FpsCapTool));
            m.Items.Add(MI("วัด FPS ก่อนปรับ (3 รอบ × 40 วินาที)", () => Bench("before", 3, 40)));
            m.Items.Add(MI("วัด FPS หลังปรับ (3 รอบ × 40 วินาที)", () => Bench("after", 3, 40)));
            m.Items.Add(MI("วัด FPS กำหนดชื่อเอง...", () =>
            {
                string l = InputWindow.Ask(this, "วัด FPS", "ชื่อการวัด (เช่น hags-on, 1440p, server-x) — จะเทียบกับการวัดครั้งก่อนให้อัตโนมัติ", "test");
                if (!string.IsNullOrWhiteSpace(l)) Bench(l, 3, 40);
            }));
            m.Items.Add(MI("A/B test tweak ทีละตัว...", AbTest));
            m.Items.Add(MI("Live monitor (GPU / VRAM / CPU / ความร้อน)", () => new MonitorWindow(this).Show()));
            m.Items.Add(MI("ทดสอบ ping ไปเซิร์ฟเวอร์...", NetTest));
            m.Items.Add(MI("ทดสอบความเร็ว DNS + เลือกตัวที่เร็วที่สุด", DnsTest));
            m.Items.Add(MI("สร้างรายงาน HTML", () => { string f = null; RunBusy("กำลังสร้างรายงาน...", () => f = Tools.Report(), () => { if (f != null) Process.Start(new ProcessStartInfo(f) { UseShellExecute = true }); }); }));
            m.Items.Add(new Separator()); m.Items.Add(Head("เซิร์ฟ"));
            var srv = MI("★ เซิร์ฟของฉัน — ตั้งกราฟิกตามเซิร์ฟแล้วเข้าเลย", () => new ServerWindow(this, PlayServer).Show());
            srv.FontWeight = FontWeights.SemiBold;
            m.Items.Add(srv);
            m.Items.Add(MI("สคริปต์ไหนของเซิร์ฟกิน FPS — อ่านผล FiveM profiler (F8)...", ProfilerTool));
            m.Items.Add(new Separator()); m.Items.Add(Head("พลังงาน"));
            string curPlan = null;
            try { curPlan = PowerPlans.List().FirstOrDefault(x => x.Active)?.Name; } catch { }
            m.Items.Add(MI("เลือก Power plan..." + (curPlan != null ? $"  (ใช้อยู่: {curPlan})" : ""), ShowPower));

            m.Items.Add(new Separator()); m.Items.Add(Head("ระหว่างเล่น"));
            var ap = AutoPlay.Load();
            bool watchOn = false; try { watchOn = Tasks.Exists(Fmo.TaskFolder, Catalog.TaskAutoBoost); } catch { }
            string needWatch = watchOn ? "" : "  (ต้องเปิด Auto mode)";
            void Toggle(string text, bool on, Action<AutoPlay.Settings> flip)
            {
                m.Items.Add(MI((on ? "✓ " : "    ") + text + needWatch, () =>
                {
                    var s = AutoPlay.Load(); flip(s);
                    AutoPlay.Save(s);
                    Fmo.Log(text + ": " + (on ? "ปิด" : "เปิด") + (watchOn ? "" : " — จะทำงานเมื่อเปิด Auto mode (รายการ auto.watch)"), LogLevel.OK);
                }));
            }
            Toggle("แจ้งสรุปหลังเล่นจบ (FPS / ความร้อน / VRAM / ปัญหา)", ap.Summary, s => s.Summary = !s.Summary);
            Toggle("พัก Windows Update/ดาวน์โหลดเบื้องหลังระหว่างเล่น", ap.PauseUpdates, s => s.PauseUpdates = !s.PauseUpdates);
            Toggle("driver การ์ดจอเปลี่ยน → ล้าง shader cache + cache FiveM ให้", ap.DriverWatch, s => s.DriverWatch = !s.DriverWatch);
            bool ov = OverlayEnabled;
            m.Items.Add(MI((ov ? "✓ " : "    ") + "แสดง FPS / อุณหภูมิมุมจอระหว่างเล่น (โหมด Borderless)", () => SetOverlay(!ov)));
            if (!FrameMeter.Available)
                m.Items.Add(MI("    ดาวน์โหลด PresentMon ของ Intel (จำเป็นสำหรับตัวเลข FPS)", () => RunBusy("ดาวน์โหลด PresentMon...", () => Tools.EnsurePresentMon(Confirm))));
            m.Items.Add(new Separator()); m.Items.Add(Head("กราฟิกในเกม (gta5_settings.xml)"));
            var gadv = MI("★ แนะนำการตั้งค่ากราฟิกในเกม — ทีละรายการตามเครื่องนี้", ShowGfxAdvice);
            gadv.FontWeight = FontWeights.SemiBold;
            m.Items.Add(gadv);
            // ไม่ใช้เมนูย่อย: เครื่องที่ตั้ง MenuShowDelay=0 (tweak sys.visual) เมนูย่อยจะปิดทันทีเมื่อเมาส์แฉลบผ่านรายการอื่น
            var gfx = m;
            foreach (var pr in new[] { "Auto", "FPS", "Competitive", "Balanced" })
                gfx.Items.Add(MI((pr == "Auto" ? "อัตโนมัติ (ตาม VRAM + ความละเอียดจอ)" : pr), () =>
                {
                    string extra = "";
                    if (pr == "Auto") { var (ap, tex, why) = Graphics.AutoPick(); extra = $"\n\n{why}\n→ ใช้ profile {ap}, TextureQuality {(tex == 0 ? "Normal" : tex == 1 ? "High" : "Very High")}"; }
                    if (Confirm($"ตั้งกราฟิก FiveM เป็น '{pr}'? (backup ไฟล์เดิมอัตโนมัติ){extra}")) RunSingleTool("fivem.graphics", new JObj { ["Profile"] = pr }, "กำลังปรับกราฟิก...");
                }));
            m.Items.Add(new Separator()); m.Items.Add(Head("ล้างไฟล์ / FiveM"));
            var junk = MI("★ เคลียร์ขยะ — สแกนดูขนาดก่อน แล้วเลือกเองว่าจะลบอะไร", () => new JunkWindow(this).ShowDialog());
            junk.FontWeight = FontWeights.SemiBold;
            m.Items.Add(junk);
            m.Items.Add(MI("ล้าง Cache FiveM", () => RunSingleTool("fivem.cache", _rows.First(r => r.T.Id == "fivem.cache").P.Clone(), "กำลังล้าง cache...")));
            m.Items.Add(MI("ล้างไฟล์ build เก่าของ FiveM (game-storage)", CleanBuilds));
            m.Items.Add(MI("ล้าง NUI storage ของเซิร์ฟที่ไม่ได้เข้าเกิน 30 วัน", CleanNuiOld));
            var (plugOn, plugOff) = FiveMInsight.PluginsState();
            if (plugOn > 0) m.Items.Add(MI($"ปิด ReShade/ENB (plugins {plugOn} รายการ — ย้ายออก ไม่ลบ)", () => { if (Confirm("ย้ายไฟล์ใน FiveM.app\\plugins ไปพักไว้ (เปิดคืนได้จากเมนูเดิม)?\nต้องปิด FiveM ก่อน")) RunBusy("กำลังปิด plugins...", () => FiveMInsight.SetPlugins(false)); }));
            if (plugOff > 0) m.Items.Add(MI($"เปิด ReShade/ENB คืน ({plugOff} รายการ)", () => RunBusy("กำลังเปิด plugins...", () => FiveMInsight.SetPlugins(true))));
            FiveMInsight.ModsInfo mods = null;
            try { mods = FiveMInsight.ModsState(); } catch { }
            if (mods != null && mods.Active > 0) m.Items.Add(MI($"ปิด mods ฝั่ง client ({mods.Active} รายการ {mods.ActiveBytes / 1073741824.0:0.0} GB — ย้ายออก ไม่ลบ)", ModsOff));
            if (mods != null && mods.Disabled > 0) m.Items.Add(MI($"เปิด mods คืน ({mods.Disabled} รายการ)", () => RunBusy("กำลังเปิด mods...", () => FiveMInsight.SetMods(true))));
            string curCh = FiveMInsight.Channel() as string ?? "";
            var chMenu = m;
            m.Items.Add(new Separator()); m.Items.Add(Head("FiveM Update channel"));
            foreach (var ch in new[] { "production", "beta", "canary" })
                chMenu.Items.Add(MI((ch == curCh ? "✓ " : "") + ch + (ch == "production" ? " (เสถียร — แนะนำ)" : ch == "canary" ? " (ทดสอบรายวัน)" : ""), () =>
                {
                    if (Confirm($"เปลี่ยน FiveM เป็นช่อง '{ch}'?\nต้องปิด FiveM ก่อน — FiveM จะอัปเดต/ดาวน์เกรดเองตอนเปิดครั้งถัดไป (backup CitizenFX.ini อัตโนมัติ)"))
                        RunSingleTool("fivem.channel", new JObj { ["Channel"] = ch }, "กำลังเปลี่ยน update channel...");
                }));
            m.Items.Add(new Separator()); m.Items.Add(Head("ตั้งค่าโปรแกรม"));
            m.Items.Add(MI("ดาวน์โหลด NVIDIA Profile Inspector", () => RunBusy("ดาวน์โหลด...", () => Tools.EnsureNpi(Confirm))));
            m.Items.Add(MI("ตั้งโฟลเดอร์ FiveM...", PickFiveM));
            if (Fmo.IsInstalledCopy)
            {
                bool auto = AutoMode.AutoStartEnabled;
                m.Items.Add(MI((auto ? "✓ " : "") + "เปิด FrameX เองเมื่อเปิดเครื่อง" + (auto ? " (กดเพื่อปิด)" : ""), () =>
                {
                    try { AutoMode.SetAutoStart(!auto); }
                    catch (Exception ex) { Fmo.Log("ตั้งค่าเปิดเองเมื่อเปิดเครื่องไม่ได้: " + Engine.Unwrap(ex).Message, LogLevel.ERR); }
                }));
            }
            if (Fmo.IsInstalledCopy)
            {
                var up = MI(_update != null ? $"★ อัปเดตเป็นเวอร์ชัน {_update.Version} (ตอนนี้ {Installer.Version})" : "ตรวจอัปเดตโปรแกรม" + (Updater.Repo == null ? " (ยังไม่ได้ตั้งแหล่ง)" : ""), () => CheckUpdate(false));
                if (_update != null) { up.FontWeight = FontWeights.SemiBold; up.Foreground = Theme.Accent; }
                m.Items.Add(up);
                m.Items.Add(MI("ตั้งแหล่งอัปเดต (GitHub owner/repo)...", () =>
                {
                    string r = InputWindow.Ask(this, "แหล่งอัปเดต", "GitHub repo ที่ปล่อย FrameX (เช่น myname/framex หรือลิงก์ github.com/...)\nเว้นว่าง = ปิดการตรวจอัปเดต", Updater.Repo ?? "");
                    if (r != null) Updater.SetRepo(r);
                }));
            }
            m.Items.Add(MI("ตรวจความเข้ากันได้ของเครื่องนี้ (ส่งผลให้ผู้พัฒนา)", CompatCheck));
            m.Items.Add(new Separator()); m.Items.Add(Head("Backup / Config"));
            m.Items.Add(MI("กู้คืนจากไฟล์ backup...", () =>
            {
                var d = new Microsoft.Win32.OpenFileDialog { InitialDirectory = Backup.Dir, Filter = "backup (*.json)|backup_*.json;restored_*.json" };
                if (d.ShowDialog(this) == true && Confirm("กู้คืนจาก " + Path.GetFileName(d.FileName) + " ?")) RestoreFile(d.FileName);
            }));
            m.Items.Add(MI("นำเข้า config (.json)...", () =>
            {
                var d = new Microsoft.Win32.OpenFileDialog { InitialDirectory = Path.Combine(Fmo.Root, "config"), Filter = "config (*.json)|*.json" };
                if (d.ShowDialog(this) == true) { LoadConfig(Engine.LoadConfig(d.FileName), null); MarkCustom(); Fmo.Log("นำเข้า " + d.FileName, LogLevel.OK); }
            }));
            m.Items.Add(MI("ส่งออก config (.json)...", () =>
            {
                var d = new Microsoft.Win32.SaveFileDialog { InitialDirectory = Path.Combine(Fmo.Root, "config"), FileName = "user.json", Filter = "config (*.json)|*.json" };
                if (d.ShowDialog(this) == true) { Json.WriteFile(d.FileName, CurrentConfig(Path.GetFileNameWithoutExtension(d.FileName))); Fmo.Log("ส่งออก " + d.FileName, LogLevel.OK); }
            }));
            m.Items.Add(MI("สำรองปุ่มลัด + ค่า FiveM เป็น zip บน Desktop", () =>
            {
                string z = null;
                RunBusy("กำลังสำรองค่า FiveM...", () => z = FiveMSettings.Export(), () =>
                {
                    if (z == null) return;
                    try { Process.Start(new ProcessStartInfo("explorer.exe", "/select,\"" + z + "\"") { UseShellExecute = false }); } catch { }
                });
            }));
            m.Items.Add(MI("คืนปุ่มลัด + ค่า FiveM จาก zip...", () =>
            {
                var d = new Microsoft.Win32.OpenFileDialog { Title = "เลือกไฟล์สำรองค่า FiveM", Filter = "FiveM settings (*.zip)|*.zip", InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory) };
                if (d.ShowDialog(this) != true) return;
                var items = FiveMSettings.Peek(d.FileName);
                if (items.Count == 0) { ThaiBox.Show(this, "ไฟล์นี้ไม่ใช่ไฟล์สำรองค่า FiveM ของโปรแกรมนี้", Fmo.Brand, MessageBoxButton.OK, MessageBoxImage.Warning); return; }
                if (!Confirm("คืนค่าเหล่านี้ทับของเดิม? (ไฟล์เดิมถูก backup ย้อนได้ · ต้องปิด FiveM ก่อน)\n\n" + string.Join("\n", items.Select(x => "• " + x)))) return;
                string f = d.FileName;
                RunBusy("กำลังคืนค่า FiveM...", () => FiveMSettings.Import(f));
            }));
            m.Items.Add(MI("คัดลอกโค้ดแชร์ชุดตั้งค่า (ส่งให้เพื่อน)", CopyShareCode));
            m.Items.Add(MI("นำเข้าโค้ดแชร์จากเพื่อน...", ImportShareCode));
            m.Items.Add(MI("เปิดโฟลเดอร์โปรแกรม (backup / log)", () => Process.Start(new ProcessStartInfo(Fmo.Root) { UseShellExecute = true })));
            if (Fmo.IsInstalledCopy) m.Items.Add(MI("ถอนการติดตั้ง...", () => { Process.Start(new ProcessStartInfo(Fmo.ExePath, "/uninstall") { UseShellExecute = false }); Close(); }));
            return m;
        }

        private void Bench(string label, int runs, int seconds)
        {
            if (!Confirm($"วัด FPS {runs} รอบ × {seconds} วินาที (label: {label}) ≈ {runs * (seconds + 3) / 60.0:0.#} นาที\n\nเปิด FiveM เข้าเซิร์ฟ ยืนจุดเดิม/ขับเส้นทางเดิมทุกรอบ แล้วกด Yes และสลับไปที่เกมทันที\nระหว่างวัดจะเก็บ GPU / VRAM / ความร้อน / DPC ไปด้วย")) return;
            Perf.Series s = null;
            RunBusy("กำลังวัด FPS...", () => s = Perf.Benchmark(runs, seconds, label, Confirm, () => _cancel), () =>
            {
                if (s != null) ShowFindings("ผลวัด FPS — " + label, Perf.Findings(s), s.Tweaks.Count > 0 ? $"tweak ที่ใช้อยู่ระหว่างวัด ({s.Tweaks.Count}): {string.Join(", ", s.Tweaks)}" : null);
            });
        }

        private void AbTest()
        {
            var w = new AbWindow(this);
            if (w.ShowDialog() != true) return;
            string id = w.TweakId; int rounds = w.Rounds, secs = w.Seconds;
            if (!Confirm($"A/B test '{id}' : {rounds} รอบ × 2 × {secs} วินาที\n\nเปิด FiveM เข้าเซิร์ฟ ยืน/ขับเส้นทางเดิม กด Yes แล้วสลับไปที่เกมทันที\nโปรแกรมจะสลับค่า tweak เองระหว่างรอบ และคืนค่าเดิมเมื่อจบ")) return;
            Perf.AbResult r = null;
            RunBusy("A/B test: " + id, () => r = Perf.AbTest(id, rounds, secs, Confirm, () => _cancel), () =>
            {
                if (r != null) ShowFindings("A/B test — " + id, Perf.AbFindings(r));
                Dispatcher.BeginInvoke(new Action(CheckStatus), DispatcherPriority.Background);
            });
        }

        private void CleanNuiOld()
        {
            List<FiveMInsight.NuiCtx> old = null;
            RunBusy("กำลังตรวจ NUI storage...", () => old = FiveMInsight.NuiContexts().Where(x => (DateTime.Now - x.LastUsed).TotalDays > 30).ToList(), () =>
            {
                if (old == null) return;
                if (old.Count == 0) { Fmo.Log("ไม่มี NUI storage ของเซิร์ฟที่ไม่ได้เข้าเกิน 30 วัน", LogLevel.OK); return; }
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    if (!Confirm($"ลบ NUI storage ของ {old.Count} เซิร์ฟ ({old.Sum(x => x.MB):0} MB)?\n\n" + string.Join("\n", old.Select(x => $"• {x.Name} — {x.MB:0} MB, ใช้ล่าสุด {x.LastUsed:yyyy-MM-dd}")) +
                                 "\n\nเป็นข้อมูลที่ UI ของเซิร์ฟเก็บในเครื่อง (ตำแหน่ง HUD, ค่าตั้งโทรศัพท์) — ถ้ากลับไปเล่นเซิร์ฟนั้น ค่าเหล่านี้จะเริ่มใหม่")) return;
                    RunBusy("กำลังล้าง NUI storage...", () => FiveMInsight.CleanNui(30, false));
                }), DispatcherPriority.Background);
            });
        }

        /// <summary>คัดลอกรายงานสำหรับแอดมินเซิร์ฟลง clipboard</summary>
        private void CopyAdmin()
        {
            string text = null;
            RunBusy("กำลังสร้างรายงานสำหรับแอดมิน...", () => text = FiveMInsight.AdminText(30), () =>
            {
                if (string.IsNullOrEmpty(text)) { Fmo.Log("ไม่พบประวัติการเข้าเซิร์ฟใน log 30 วันล่าสุด — เข้าเซิร์ฟก่อนแล้วลองใหม่", LogLevel.WARN); return; }
                try { Clipboard.SetText(text); } catch (Exception e) { Fmo.Log("คัดลอกไม่ได้: " + e.Message, LogLevel.ERR); return; }
                Fmo.Log("คัดลอกรายงานแล้ว — วางใน Discord ของเซิร์ฟได้เลย (Ctrl+V)", LogLevel.OK);
                Dispatcher.BeginInvoke(new Action(() => new FindingsWindow(this, "คัดลอกรายงานแล้ว (Ctrl+V เพื่อวาง)", text.Split('\n').Select(l => new Finding("INFO", "", l.TrimEnd('\r'))), "ข้อความนี้อยู่ใน clipboard แล้ว — ไม่มี IP / ชื่อบัญชี / ชื่อเครื่อง").Show()), DispatcherPriority.Background);
            });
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
            if (_busy) { Fmo.Log("กำลังทำงานอยู่ — รอให้เสร็จก่อน", LogLevel.WARN); return; }
            Action recheckAfter = () => Dispatcher.BeginInvoke(new Action(() => { if (_health != null && _health.IsLoaded && !_busy) RunHealth(); }), DispatcherPriority.ApplicationIdle);
            try
            {
                if (id.StartsWith("apply:", StringComparison.Ordinal))
                {
                    var row = _rows.FirstOrDefault(r => r.T.Id == id.Substring(6));
                    if (row == null) return;
                    if (row.T.Risk == "High" && !Confirm($"'{row.T.Name}' ความเสี่ยงสูง — ยืนยันใช้ไหม?")) return;
                    if (!Confirm($"ใช้ '{row.T.Name}' [{row.T.Id}]?\nค่าเดิมถูก backup และย้อนกลับได้{(row.T.Reboot ? "\n(ต้องรีสตาร์ทเครื่องถึงมีผลเต็มที่)" : "")}")) return;
                    var p = row.P.Clone();
                    RunBusy("กำลังทำงาน: " + row.T.Id, () => Engine.RunSingle(row.T.Id, p, false), () => { Dispatcher.BeginInvoke(new Action(CheckStatus), DispatcherPriority.Background); recheckAfter(); });
                    return;
                }
                if (id.StartsWith("graphics:", StringComparison.Ordinal))
                {
                    var (ap, tex, why) = Graphics.AutoPick();
                    if (Confirm($"ตั้งกราฟิก FiveM เป็น Auto?\n\n{why}\n→ profile {ap}, TextureQuality {(tex == 0 ? "Normal" : tex == 1 ? "High" : "Very High")}\n(ต้องปิด FiveM ก่อน, backup ไฟล์เดิมอัตโนมัติ)"))
                        RunSingleTool("fivem.graphics", new JObj { ["Profile"] = "Auto" }, "กำลังปรับกราฟิก...");
                    return;
                }
                switch (id)
                {
                    case "drift": CheckDrift(quietIfNone: false); break;
                    case "cleanbuilds": CleanBuilds(); break;
                    case "mods-off": ModsOff(); break;
                    case "cleannui": CleanNuiOld(); break;
                    case "cleancache": if (Confirm("ล้าง Cache FiveM? (ต้องปิดเกมก่อน — เข้าเซิร์ฟครั้งถัดไปจะโหลดนานขึ้น)")) RunSingleTool("fivem.cache", _rows.First(r => r.T.Id == "fivem.cache").P.Clone(), "กำลังล้าง cache..."); break;
                    case "admin": CopyAdmin(); break;
                    case "monitor": new MonitorWindow(this).Show(); break;
                    case "crashes": { List<Finding> f = null; RunBusy("กำลังวิเคราะห์ crash...", () => f = Doctor.Crashes(30), () => ShowFindings("Crash ของ FiveM", f)); break; }
                }
            }
            catch (Exception e) { Fmo.Log("ผิดพลาด: " + Engine.Unwrap(e).Message, LogLevel.ERR); }
        }

        private void CleanBuilds()
        {
            List<FiveMInsight.StorageFile> rm = null; string why = null;
            RunBusy("กำลังตรวจไฟล์ game-storage...", () => (rm, why) = FiveMInsight.StaleStorage(), () =>
            {
                if (rm == null) return;
                if (rm.Count == 0) { Fmo.Log("ไม่มีไฟล์ build เก่าที่ลบได้อย่างปลอดภัย — " + why, LogLevel.OK); return; }
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    double gb = rm.Sum(x => x.Bytes) / 1073741824.0;
                    if (!Confirm($"ลบไฟล์เกมของ build/client เก่า {rm.Count} ไฟล์ ({gb:0.0} GB)?\n({why})\n\n" + string.Join("\n", rm.Select(x => $"• {x.Name} — {x.Bytes / 1048576} MB")) +
                                 "\n\nไฟล์ที่เกมใช้อยู่จะไม่ถูกลบ — ถ้าภายหลังเข้าเซิร์ฟที่ใช้ build อื่น FiveM จะสร้างไฟล์ใหม่เอง (โหลดนานขึ้นครั้งแรก)")) return;
                    RunBusy("กำลังลบไฟล์ build เก่า...", () => FiveMInsight.CleanStorage(rm, false));
                }), DispatcherPriority.Background);
            });
        }

        private void NetTest()
        {
            string last = Doctor.NetHistory().LastOrDefault()?.Str("Target") ?? "";
            string target = InputWindow.Ask(this, "ทดสอบ ping ไปเซิร์ฟเวอร์", "IP:port ของเซิร์ฟ (เช่น 1.2.3.4:30120) หรือ cfx.re/join/xxxxxx\n(ดู IP ได้จาก F8 console ตอนเข้าเซิร์ฟ)", last);
            if (string.IsNullOrWhiteSpace(target)) return;
            string label = InputWindow.Ask(this, "ทดสอบ ping", "ชื่อการวัด (เช่น before / after-net) — ใช้เทียบกับครั้งก่อน", "test") ?? "test";
            List<Finding> f = null;
            RunBusy("กำลังทดสอบเครือข่าย...", () => f = Doctor.NetTest(target, label, 60, () => _cancel).findings, () => ShowFindings("ทดสอบเครือข่าย", f));
        }

        // ================================================================ ฟีเจอร์ชุดใหม่: แชร์ / crash zip / DNS / เซิร์ฟ / อัปเดต / compat
        private void CopyShareCode()
        {
            string code = Share.Encode(CurrentConfig());
            try { Clipboard.SetText(code); } catch (Exception e) { Fmo.Log("คัดลอกไม่ได้: " + e.Message, LogLevel.ERR); return; }
            int n = _rows.Count(r => r.En);
            Fmo.Log($"คัดลอกโค้ดแชร์ ({n} รายการ, {code.Length} ตัวอักษร) — วางใน Discord/LINE ให้เพื่อนได้เลย", LogLevel.OK);
            ThaiBox.Show(this, $"คัดลอกโค้ดแชร์แล้ว ({n} รายการที่เลือกอยู่)\n\nเพื่อนเปิด FrameX > เครื่องมือ > นำเข้าโค้ดแชร์จากเพื่อน แล้ววาง\n(ไม่มี path หรือข้อมูลส่วนตัวของเครื่องคุณในโค้ด)", Fmo.Brand, MessageBoxButton.OK, MessageBoxImage.Information);
        }

        private void ImportShareCode()
        {
            string pre = "";
            try { string c = Clipboard.GetText(); if (c != null && c.Contains("5MO1-")) pre = c.Trim(); } catch { }
            string code = InputWindow.Ask(this, "นำเข้าโค้ดแชร์", "วางโค้ดที่เพื่อนส่งมา (ขึ้นต้นด้วย 5MO1-)", pre);
            if (string.IsNullOrWhiteSpace(code)) return;
            var (cfg, summary) = Share.Decode(code);
            int high = summary.Count(s => s.StartsWith("⚠"));
            string list = string.Join("\n", summary.Take(25).Select(s => "• " + s)) + (summary.Count > 25 ? $"\n… และอีก {summary.Count - 25} รายการ" : "");
            if (!Confirm($"โหลดชุด '{cfg.Str("name")}' ({summary.Count} รายการ){(high > 0 ? $" — มีรายการความเสี่ยงสูง {high} รายการ (⚠)" : "")}?\n\n{list}\n\nจะแค่ติ๊กรายการให้ (ยังไม่แก้เครื่อง) — ตรวจแล้วกด ปรับแต่ง เอง")) return;
            LoadConfig(cfg, null); MarkCustom();
            Fmo.Log($"โหลดโค้ดแชร์ '{cfg.Str("name")}' แล้ว — ตรวจรายการแล้วกด ปรับแต่ง", LogLevel.OK);
        }

        private void MakeBundle()
        {
            bool dumps = ThaiBox.Show(this, "ใส่ไฟล์ crash dump (.dmp) ด้วยไหม?\n\n.dmp ช่วยทีม FiveM หาสาเหตุได้แม่นขึ้น แต่มีข้อมูลในหน่วยความจำของเกมตอนล่ม (อาจมีข้อมูลส่วนตัว) — ส่งให้คนที่ไว้ใจเท่านั้น\n\nYes = ใส่ .dmp · No = เฉพาะ log/ผลวิเคราะห์ (ลบชื่อผู้ใช้/IP แล้ว)", Fmo.Brand, MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes;
            string f = null;
            RunBusy("กำลังรวมไฟล์ crash...", () => f = Bundle.Create(dumps), () =>
            {
                if (f == null) return;
                try { Process.Start(new ProcessStartInfo("explorer.exe", "/select,\"" + f + "\"") { UseShellExecute = false }); } catch { }
            });
        }

        private void DnsTest()
        {
            List<DnsBench.Result> rs = null;
            RunBusy("กำลังวัดความเร็ว DNS...", () => rs = DnsBench.Run(s => Dispatcher.BeginInvoke(new Action(() => _status.Text = "DNS: " + s)), () => _cancel), () =>
            {
                if (rs == null) return;
                ShowFindings("ความเร็ว DNS", DnsBench.Findings(rs), "วัดตรงไปที่ DNS แต่ละเจ้า (ไม่ผ่าน cache ของ Windows) · ● = ที่ใช้อยู่");
                if (!DnsBench.ShouldSwitch(rs)) return;
                var best = DnsBench.Best(rs);
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    if (Confirm($"ตั้ง DNS เป็น {best.Name} ({string.Join(", ", best.Servers)})?\nค่าเดิมถูก backup — ย้อนได้ที่รายการ net.dns หรือปุ่ม กู้คืน"))
                        RunSingleTool("net.dns", new JObj { ["Servers"] = best.Servers.Cast<object>().ToList() }, "กำลังตั้ง DNS...");
                }), DispatcherPriority.ApplicationIdle);
            });
        }

        private void ShowPower()
        {
            Hardware hw = null;
            RunBusy("กำลังตรวจเครื่อง...", () => hw = Diagnostics.Detect(), () =>
            {
                if (hw == null) return;
                Dispatcher.BeginInvoke(new Action(() =>
                    new PowerWindow(this, hw, (msg, work) =>
                    {
                        if (_busy) { Fmo.Log("กำลังทำงานอยู่ — รอให้เสร็จก่อน", LogLevel.WARN); return; }
                        RunBusy(msg, work, () => Dispatcher.BeginInvoke(new Action(CheckStatus), DispatcherPriority.Background));
                    }).Show()), DispatcherPriority.ApplicationIdle);
            }, showLog: false);
        }

        private void ShowGfxAdvice()
        {
            Dictionary<string, GfxAdvisor.Advice> all = null; string goal = null;
            RunBusy("กำลังดูสเปกเครื่องและค่ากราฟิกปัจจุบัน...", () =>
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
                    RunSingleTool("fivem.graphics", new JObj { ["Profile"] = "Custom", ["Settings"] = adv.Settings }, "กำลังตั้งกราฟิกตามที่แนะนำ...");
                }), DispatcherPriority.ApplicationIdle);
            }, showLog: false);
        }

        private void PlayServer(ServerProfile p)
        {
            if (_busy) { Fmo.Log("กำลังทำงานอยู่ — รอให้เสร็จก่อน", LogLevel.WARN); return; }
            RunBusy("กำลังเข้าเซิร์ฟ " + p.Name + "...", () => ServerProfiles.Play(p));
        }

        private void CheckUpdate(bool quiet)
        {
            if (Updater.Repo == null) { Fmo.Log("ยังไม่ได้ตั้งแหล่งอัปเดต — เมนู เครื่องมือ > ตั้งแหล่งอัปเดต", LogLevel.WARN); return; }
            Updater.Info info = _update;
            RunBusy("กำลังตรวจอัปเดต...", () => { if (info == null) info = Updater.Check(); }, () =>
            {
                if (info == null) return;
                if (!info.Newer) { Fmo.Log($"ใช้เวอร์ชันล่าสุดแล้ว ({Installer.Version})", LogLevel.OK); return; }
                _update = info;
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    if (FiveM.Running()) { ThaiBox.Show(this, $"มีเวอร์ชันใหม่ {info.Version} — ปิด FiveM ก่อนแล้วกดอัปเดตอีกครั้ง\n(ไม่อัปเดตระหว่างเล่น)", Fmo.Brand, MessageBoxButton.OK, MessageBoxImage.Information); return; }
                    if (!Confirm($"อัปเดตเป็น {info.Version} (ตอนนี้ {Installer.Version}) — ดาวน์โหลด {info.SizeMB} MB จาก github.com/{Updater.Repo}\n\n{info.Notes}\n\nโปรแกรมจะตรวจไฟล์ (SHA256 / ลายเซ็น) ก่อนติดตั้ง แล้วเปิดใหม่เอง")) return;
                    string setup = null;
                    RunBusy("กำลังดาวน์โหลดเวอร์ชันใหม่...", () => setup = Updater.Download(info), () =>
                    {
                        if (setup == null) return;
                        Updater.StartInstall(setup);
                        Dispatcher.BeginInvoke(new Action(Close), DispatcherPriority.Background);   // ปิดตัวเองให้ตัวติดตั้งเขียนทับได้
                    });
                }), DispatcherPriority.ApplicationIdle);
            });
        }

        private void CompatCheck()
        {
            List<string> lines = null;
            RunBusy("กำลังตรวจความเข้ากันได้...", () => lines = Diagnostics.CompatCheck(s => Dispatcher.BeginInvoke(new Action(() => _status.Text = "ตรวจ " + s))), () =>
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
            Fmo.Log("โฟลเดอร์ FiveM: " + Fmo.FiveMRoot, LogLevel.OK);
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
                if (w.ShowDialog() == true) { LoadConfig(cfg, null); _preset = "Recommended"; _presetDesc.Text = "แนะนำ — ปรับจากชุด สมดุล ตามเครื่องนี้"; UpdateCounts(); Fmo.Log("โหลด tweak ที่แนะนำแล้ว — ตรวจรายการแล้วกด ปรับแต่ง", LogLevel.OK); }
            }, showLog: false);
        }
    }
}
