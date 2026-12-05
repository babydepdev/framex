using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using FrameX.Core;
using FrameX.Tweaks;

namespace FrameX.Ui
{
    /// <summary>แสดงรายการผล (Finding) ทั่วไป — ใช้กับผลวัด FPS / A/B / crash / เครือข่าย / drift</summary>
    public sealed class FindingsWindow : Window
    {
        /// <param name="copyText">ปุ่มคัดลอก (ไม่ปิดหน้าต่าง กดแล้วขึ้น 'คัดลอกแล้ว ✓') — copy คืนข้อความที่จะใส่ clipboard</param>
        public FindingsWindow(Window owner, string title, IEnumerable<Finding> findings, string header = null, string okText = null, string closeText = null, string copyText = null, Func<string> copy = null)
        {
            Dlg.Setup(this, owner, title, 920, 640);
            var dp = new DockPanel { Margin = new Thickness(18) };
            var btns = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 12, 0, 0) };
            if (copyText != null && copy != null)
            {
                var cp = new Button { Content = copyText, Margin = new Thickness(0, 0, 8, 0), Style = okText == null ? (Style)Theme.Dict["AccentButton"] : null };
                cp.Click += (s, e) =>
                {
                    try { Clipboard.SetText(copy()); cp.Content = "คัดลอกแล้ว ✓ — วางได้เลย (Ctrl+V)"; Fmo.Log(title + ": คัดลอกแล้ว", LogLevel.OK); }
                    catch (Exception ex) { cp.Content = "คัดลอกไม่ได้ — ลองอีกครั้ง"; Fmo.Log("คัดลอกไม่ได้: " + ex.Message, LogLevel.WARN); }
                };
                btns.Children.Add(cp);
            }
            var close = new Button { Content = closeText ?? (okText == null ? "ปิด" : "ไม่ใช่ตอนนี้"), Margin = new Thickness(0, 0, 8, 0), IsCancel = true };
            close.Click += (s, e) => { if (okText == null) Close(); else DialogResult = false; };
            btns.Children.Add(close);
            if (okText != null)
            {
                var ok = new Button { Content = okText, Style = (Style)Theme.Dict["AccentButton"] };
                ok.Click += (s, e) => DialogResult = true;
                btns.Children.Add(ok);
            }
            DockPanel.SetDock(btns, Dock.Bottom); dp.Children.Add(btns);
            if (!string.IsNullOrEmpty(header))
            {
                var h = new TextBlock { Text = header, Foreground = Theme.Muted, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 12) };
                DockPanel.SetDock(h, Dock.Top); dp.Children.Add(h);
            }
            var sp = new StackPanel();
            foreach (var f in findings ?? Enumerable.Empty<Finding>()) sp.Children.Add(Row(f));
            if (sp.Children.Count == 0) sp.Children.Add(Row(new Finding("OK", "", "ไม่พบรายการ — ไม่มีอะไรต้องแก้ตอนนี้")));
            dp.Children.Add(new ScrollViewer { Content = sp, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
            Glass.Chrome(this, dp, Title, resizable: true);
        }

        /// <summary>การ์ดกระจก 1 รายการ: ป้ายระดับภาษาไทย + หมวด + ข้อความ + วิธีแก้ (extra = ปุ่มด้านขวา ถ้ามี)</summary>
        public static UIElement Row(Finding f) => Row(f, null);

        public static UIElement Row(Finding f, UIElement extra)
        {
            SolidColorBrush c = f.Level == "OK" ? Theme.Low : f.Level == "INFO" ? Theme.Info : f.Level == "WARN" ? Theme.Medium : Theme.High;
            string label = f.Level == "OK" ? "ปกติ" : f.Level == "INFO" ? "ข้อมูล" : f.Level == "WARN" ? "ควรดู" : "ควรแก้";
            var g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(76) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var pill = Dlg.Pill(label, c); pill.HorizontalAlignment = HorizontalAlignment.Left;
            Grid.SetColumn(pill, 0); g.Children.Add(pill);
            var msg = new StackPanel();
            if (!string.IsNullOrEmpty(f.Area)) msg.Children.Add(new TextBlock { Text = f.Area, Foreground = Theme.Muted, FontSize = 11.5 });
            msg.Children.Add(new TextBlock { Text = f.Message, TextWrapping = TextWrapping.Wrap, FontSize = 13.5, Margin = new Thickness(0, 1, 0, 0) });
            if (!string.IsNullOrEmpty(f.Fix)) msg.Children.Add(new TextBlock { Text = "→ " + f.Fix, Foreground = Theme.Muted, TextWrapping = TextWrapping.Wrap, FontSize = 12, Margin = new Thickness(0, 4, 0, 0) });
            Grid.SetColumn(msg, 1); g.Children.Add(msg);
            if (extra != null) { Grid.SetColumn(extra, 2); g.Children.Add(extra); }
            var card = Glass.Card(g, new Thickness(0, 0, 0, 8), 16, 0x0C);
            card.Padding = new Thickness(14, 11, 14, 11);
            return card;
        }
    }

    /// <summary>สุขภาพเครื่อง: สรุปทุกอย่างหน้าเดียว เรียงตามความด่วน พร้อมปุ่มแก้</summary>
    public sealed class HealthWindow : Window
    {
        private readonly StackPanel _body = new StackPanel();
        private readonly TextBlock _head, _sub;
        private readonly Action<string> _onAction;
        public Action Recheck;

        public HealthWindow(Window owner, Action<string> onAction)
        {
            Dlg.Setup(this, owner, "สุขภาพเครื่อง", 980, 760);
            ShowInTaskbar = true;
            _onAction = onAction;
            var dp = new DockPanel { Margin = new Thickness(18) };
            var top = new StackPanel { Margin = new Thickness(0, 0, 0, 12) };
            _head = new TextBlock { Text = "กำลังตรวจ...", FontSize = 20, FontWeight = FontWeights.SemiBold, Foreground = Theme.Accent };
            _sub = new TextBlock { Text = "รวมผลจาก: ค่าที่ถูก Windows เปลี่ยนกลับ · การเล่นจริง (Auto mode) · ตรวจเครื่อง · log ของเซิร์ฟเวอร์ · crash", Foreground = Theme.Muted, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 0) };
            top.Children.Add(_head); top.Children.Add(_sub);
            DockPanel.SetDock(top, Dock.Top); dp.Children.Add(top);
            var btns = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 12, 0, 0) };
            var re = new Button { Content = "ตรวจใหม่", Margin = new Thickness(0, 0, 8, 0) };
            var close = new Button { Content = "ปิด", IsCancel = true };
            re.Click += (s, e) => Recheck?.Invoke();
            close.Click += (s, e) => Close();
            btns.Children.Add(re); btns.Children.Add(close);
            DockPanel.SetDock(btns, Dock.Bottom); dp.Children.Add(btns);
            dp.Children.Add(new ScrollViewer { Content = _body, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
            Glass.Chrome(this, dp, Title, resizable: true);
            // ระหว่างหน้าหลักทำงาน (เช่น กดปุ่มแก้ในหน้านี้) ปุ่มทั้งหมดในหน้านี้กดไม่ได้ + บอกว่ากำลังทำอะไร
            if (owner is MainWindow mw)
            {
                Action<bool, string> h = (busy, msg) =>
                {
                    _body.IsEnabled = !busy; re.IsEnabled = !busy;
                    if (busy && msg != null && _head.Text != "กำลังตรวจ...") _sub.Text = msg;
                };
                mw.BusyChanged += h;
                Closed += (s, e) => mw.BusyChanged -= h;
            }
        }

        public void SetBusy(string step) { _head.Text = "กำลังตรวจ..."; _sub.Text = step; }

        public void SetReport(Health.Report r)
        {
            _head.Text = Health.Headline(r);
            _head.Foreground = r.Bad > 0 ? Theme.High : r.Warn > 0 ? Theme.Medium : Theme.Low;
            _sub.Text = $"ตรวจเมื่อ {DateTime.Now:HH:mm} — กดปุ่มด้านขวาของแต่ละรายการเพื่อแก้" + (r.Errors.Count > 0 ? "\nตรวจบางส่วนไม่สำเร็จ: " + string.Join(" | ", r.Errors) : "");
            _body.Children.Clear();
            void Section(string title, string level, bool collapsed)
            {
                var items = r.Items.Where(x => x.Level == level).ToList();
                if (items.Count == 0) return;
                var head = new TextBlock { Text = $"{title} ({items.Count})", FontWeight = FontWeights.SemiBold, Foreground = level == "BAD" ? Theme.High : level == "WARN" ? Theme.Medium : level == "INFO" ? Theme.Info : Theme.Low, Margin = new Thickness(0, 14, 0, 6) };
                var list = new StackPanel { Visibility = collapsed ? Visibility.Collapsed : Visibility.Visible };
                foreach (var f in items) list.Children.Add(ItemRow(f));
                if (collapsed)
                {
                    var tg = new Button { Content = $"แสดง{title} ({items.Count})", HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 14, 0, 6) };
                    tg.Click += (s, e) => { list.Visibility = Visibility.Visible; tg.Visibility = Visibility.Collapsed; };
                    _body.Children.Add(tg);
                }
                else _body.Children.Add(head);
                _body.Children.Add(list);
            }
            Section("ต้องแก้ด่วน", "BAD", false);
            Section("ควรดู", "WARN", false);
            Section("ข้อมูล", "INFO", false);
            Section("รายการที่ปกติ", "OK", true);
        }

        private UIElement ItemRow(Finding f)
        {
            // ปุ่มแก้อยู่ในการ์ดเดียวกัน (ชิดขวา กลางแนวตั้ง)
            Button b = null;
            if (f.ActionId != null)
            {
                b = new Button { Content = f.ActionLabel ?? "แก้", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 0, 0), Padding = new Thickness(14, 6, 14, 6), FontSize = 12 };
                if (f.Level == "BAD") b.Style = (Style)Theme.Dict["AccentButton"];
                string id = f.ActionId;
                b.Click += (s, e) => _onAction?.Invoke(id);
            }
            return FindingsWindow.Row(f, b);
        }
    }

    /// <summary>กล่องรับข้อความ 1 บรรทัด</summary>
    public sealed class InputWindow : Window
    {
        private readonly TextBox _tb;
        public string Value => _tb.Text;

        /// <param name="validate">คืนข้อความผิดพลาด (แสดงใต้ช่อง ไม่ปิดหน้าต่าง) หรือ null = ใช้ได้</param>
        private InputWindow(Window owner, string title, string prompt, string def, Func<string, string> validate, string okText)
        {
            Dlg.Setup(this, owner, title, 560, 240);
            SizeToContent = SizeToContent.Height;
            var sp = new StackPanel { Margin = new Thickness(18) };
            var lbl = new TextBlock { Text = prompt, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8) };
            sp.Children.Add(lbl);
            _tb = new TextBox { Text = def ?? "", Margin = new Thickness(0, 0, 0, 4) };
            System.Windows.Automation.AutomationProperties.SetName(_tb, title);
            System.Windows.Automation.AutomationProperties.SetLabeledBy(_tb, lbl);
            sp.Children.Add(_tb);
            var err = new TextBlock { Foreground = Theme.High, FontSize = 12.5, TextWrapping = TextWrapping.Wrap, Visibility = Visibility.Collapsed, Margin = new Thickness(2, 2, 0, 0) };
            sp.Children.Add(err);
            var btns = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 12, 0, 0) };
            var cancel = new Button { Content = "ยกเลิก", Margin = new Thickness(0, 0, 8, 0), IsCancel = true };
            var ok = new Button { Content = okText ?? "ตกลง", Style = (Style)Theme.Dict["AccentButton"], IsDefault = true };
            cancel.Click += (s, e) => DialogResult = false;
            ok.Click += (s, e) =>
            {
                string problem = validate?.Invoke(_tb.Text.Trim());
                if (problem != null) { err.Text = problem; err.Visibility = Visibility.Visible; _tb.BorderBrush = Theme.High; _tb.Focus(); _tb.SelectAll(); return; }
                DialogResult = true;
            };
            _tb.TextChanged += (s, e) => { if (err.Visibility == Visibility.Visible) { err.Visibility = Visibility.Collapsed; _tb.ClearValue(Control.BorderBrushProperty); } };
            btns.Children.Add(cancel); btns.Children.Add(ok);
            sp.Children.Add(btns);
            Glass.Chrome(this, sp, Title, resizable: false);
            Loaded += (s, e) => { _tb.Focus(); _tb.SelectAll(); };
        }

        public static string Ask(Window owner, string title, string prompt, string def = "", Func<string, string> validate = null, string okText = null)
        {
            var w = new InputWindow(owner, title, prompt, def, validate, okText);
            return w.ShowDialog() == true ? w.Value.Trim() : null;
        }
    }

    /// <summary>เลือก tweak + จำนวนรอบสำหรับ A/B test</summary>
    public sealed class AbWindow : Window
    {
        private readonly ComboBox _tw, _rounds, _secs;
        public string TweakId => (string)((ComboBoxItem)_tw.SelectedItem)?.Tag;
        public int Rounds => (int)((ComboBoxItem)_rounds.SelectedItem).Tag;
        public int Seconds => (int)((ComboBoxItem)_secs.SelectedItem).Tag;

        public AbWindow(Window owner)
        {
            Dlg.Setup(this, owner, "A/B test ทีละ tweak", 640, 420);
            SizeToContent = SizeToContent.Height;
            var sp = new StackPanel { Margin = new Thickness(18) };
            sp.Children.Add(new TextBlock
            {
                TextWrapping = TextWrapping.Wrap, Foreground = Theme.Muted, Margin = new Thickness(0, 0, 0, 12),
                Text = "โปรแกรมจะสลับ เปิด/ปิด tweak ระหว่างที่คุณเล่น (ลำดับ ปิด-เปิด-เปิด-ปิด) วัด FPS ทุกช่วง แล้วบอกว่าช่วยจริงไหมโดยเทียบกับความแกว่งปกติของเกม\n" +
                       "จบแล้วคืนค่าเดิมให้อัตโนมัติ — ระหว่างทดสอบให้ยืน/ขับเส้นทางเดิมและอยู่หน้าจอเกมตลอด\n" +
                       "รองรับเฉพาะ tweak ที่มีผลทันทีโดยไม่ต้องรีสตาร์ตหรือเปิดเกมใหม่\n\n" +
                       "ก่อนกด เริ่มทดสอบ: เปิด FiveM เข้าเซิร์ฟเวอร์ ไปยืนจุดที่จะวัด — กดแล้วสลับไปหน้าจอเกมทันที (หยุดกลางทางได้ที่ปุ่ม หยุด ในหน้าหลัก)"
            });
            sp.Children.Add(new TextBlock { Text = "Tweak", Margin = new Thickness(0, 0, 0, 4) });
            _tw = new ComboBox { Margin = new Thickness(0, 0, 0, 10) };
            foreach (var id in Perf.AbTweaks)
            {
                var t = Engine.Get(id); if (t == null || !t.Supported(Fmo.Win)) continue;
                _tw.Items.Add(new ComboBoxItem { Content = $"{t.Name}  [{id}]", Tag = id });
            }
            _tw.SelectedIndex = 0;
            sp.Children.Add(_tw);
            var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 14) };
            row.Children.Add(new TextBlock { Text = "รอบ", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) });
            _rounds = new ComboBox { Width = 110, Margin = new Thickness(0, 0, 20, 0) };
            foreach (int r in new[] { 2, 3, 4 }) _rounds.Items.Add(new ComboBoxItem { Content = $"{r} รอบ", Tag = r });
            _rounds.SelectedIndex = 0;
            row.Children.Add(_rounds);
            row.Children.Add(new TextBlock { Text = "ช่วงละ", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) });
            _secs = new ComboBox { Width = 120 };
            foreach (int s in new[] { 20, 30, 45, 60 }) _secs.Items.Add(new ComboBoxItem { Content = $"{s} วินาที", Tag = s });
            _secs.SelectedIndex = 1;
            row.Children.Add(_secs);
            var est = new TextBlock { Foreground = Theme.Muted, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(16, 0, 0, 0) };
            void Est() { try { est.Text = $"≈ {Rounds * 2 * (Seconds + 7) / 60.0:0.#} นาที"; } catch { } }
            _rounds.SelectionChanged += (s, e) => Est(); _secs.SelectionChanged += (s, e) => Est(); Est();
            row.Children.Add(est);
            sp.Children.Add(row);
            System.Windows.Automation.AutomationProperties.SetName(_tw, "Tweak ที่จะทดสอบ");
            System.Windows.Automation.AutomationProperties.SetName(_rounds, "จำนวนรอบ");
            System.Windows.Automation.AutomationProperties.SetName(_secs, "วินาทีต่อช่วง");
            var btns = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
            var cancel = new Button { Content = "ยกเลิก", Margin = new Thickness(0, 0, 8, 0), IsCancel = true };
            var ok = new Button { Content = "เริ่มทดสอบ", Style = (Style)Theme.Dict["AccentButton"], IsDefault = true };
            cancel.Click += (s, e) => DialogResult = false;
            ok.Click += (s, e) => { if (TweakId != null) DialogResult = true; };
            btns.Children.Add(cancel); btns.Children.Add(ok);
            sp.Children.Add(btns);
            Glass.Chrome(this, sp, Title, resizable: false);
        }
    }

    /// <summary>Live monitor: GPU / VRAM / CPU / ความร้อน / DPC อัปเดตทุก 1 วินาที</summary>
    public sealed class MonitorWindow : Window
    {
        private readonly Sampler _s;
        private readonly DispatcherTimer _t;
        private readonly Dictionary<string, TextBlock> _v = new Dictionary<string, TextBlock>();
        private readonly TextBlock _hint;
        private readonly StackPanel _find = new StackPanel();
        private DateTime _pidCheck = DateTime.MinValue;
        private bool _gotData;

        public MonitorWindow(Window owner)
        {
            Dlg.Setup(this, owner, "Live monitor", 720, 640);
            ShowInTaskbar = true;
            Topmost = false;
            var dp = new DockPanel { Margin = new Thickness(18) };
            _hint = new TextBlock { Foreground = Theme.Muted, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 12) };
            DockPanel.SetDock(_hint, Dock.Top); dp.Children.Add(_hint);
            var btns = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 12, 0, 0) };
            var sum = new Button { Content = "สรุปผลที่เก็บมา", Margin = new Thickness(0, 0, 8, 0) };
            var close = new Button { Content = "ปิด", IsCancel = true };
            btns.Children.Add(sum); btns.Children.Add(close);
            DockPanel.SetDock(btns, Dock.Bottom); dp.Children.Add(btns);

            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(190) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            string[] rows = { "GPU ใช้งาน", "FiveM ใช้ GPU", "VRAM", "FiveM ใช้ VRAM", "GPU อุณหภูมิ / clock", "GPU power", "GPU ลดความเร็ว", "CPU ใช้งาน", "CPU ความเร็ว (% ของ base)", "FiveM ใช้ CPU", "NUI ของเซิร์ฟเวอร์ (HUD/โทรศัพท์)", "DPC / ISR", "เซนเซอร์ระบบ (ACPI)" };
            for (int i = 0; i < rows.Length; i++)
            {
                grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                var k = new TextBlock { Text = rows[i], Foreground = Theme.Muted, Margin = new Thickness(0, 3, 0, 3) };
                var v = new TextBlock { Text = "กำลังวัด…", Foreground = Theme.Muted, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 4, 0, 4), TextWrapping = TextWrapping.Wrap };
                Grid.SetRow(k, i); Grid.SetRow(v, i); Grid.SetColumn(v, 1);
                grid.Children.Add(k); grid.Children.Add(v);
                _v[rows[i]] = v;
            }
            var body = new StackPanel();
            var gridCard = Glass.Card(grid, new Thickness(0), 16, 0x0C); gridCard.Padding = new Thickness(16, 10, 16, 10);
            body.Children.Add(gridCard);
            body.Children.Add(new TextBlock { Text = "ผลสรุป", FontWeight = FontWeights.SemiBold, Foreground = Theme.Accent, Margin = new Thickness(0, 16, 0, 6) });
            _find.Children.Add(new TextBlock { Text = "เล่นสักพักแล้วกด \"สรุปผลที่เก็บมา\" — จะบอกว่ากระตุกเพราะ GPU / VRAM / CPU / ความร้อน หรือ NUI ของเซิร์ฟเวอร์", Foreground = Theme.Muted, TextWrapping = TextWrapping.Wrap });
            body.Children.Add(_find);
            dp.Children.Add(new ScrollViewer { Content = body, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
            Glass.Chrome(this, dp, Title, resizable: true);

            _s = new Sampler(GamePid());
            _s.Start();
            UpdateHint();
            _t = new DispatcherTimer(TimeSpan.FromSeconds(1), DispatcherPriority.Background, (s, e) => Tick(), Dispatcher);
            _t.Start();
            sum.Click += (s, e) => ShowSummary();
            close.Click += (s, e) => Close();
            Closed += (s, e) => { _t.Stop(); try { _s.Stop(); _s.Dispose(); } catch { } };
        }

        private static int GamePid()
        {
            var g = FiveM.GameProcesses(); int pid = g.Count > 0 ? g[0].Id : 0;
            foreach (var x in g) x.Dispose();
            return pid;
        }

        private void UpdateHint() => _hint.Text = _s.Pid > 0
            ? "กำลังติดตาม FiveM — เล่นตามปกติแล้วกลับมาดู (หน้าต่างนี้เปิดค้างไว้ได้) ค่าสูงสุดจะถูกเก็บไว้ในผลสรุป"
            : "ยังไม่พบ FiveM — แสดงค่าทั้งระบบ (เปิดเกมแล้วโปรแกรมจะจับเองภายใน 5 วินาที)";

        private static string V(double v, string unit, string fmt = "0") => v < 0 ? "-" : v.ToString(fmt, Fmo.IC) + unit;

        private void Tick()
        {
            if ((DateTime.Now - _pidCheck).TotalSeconds >= 5)
            {
                _pidCheck = DateTime.Now;
                int pid = GamePid();
                if (pid != _s.Pid) { _s.Pid = pid; UpdateHint(); }
            }
            var x = _s.Latest; if (x == null) return;
            if (!_gotData) { _gotData = true; foreach (var tb in _v.Values) tb.Foreground = Theme.Text; }   // ข้อมูลชุดแรกมาแล้ว: เลิกสีจาง "กำลังวัด…"
            _v["GPU ใช้งาน"].Text = V(x.GpuUtil, " %");
            _v["FiveM ใช้ GPU"].Text = V(x.GameGpuUtil, " %");
            bool vfull = x.VramTotalMB > 0 && x.VramUsedMB > 0 && x.VramUsedMB / x.VramTotalMB >= 0.95;
            _v["VRAM"].Text = x.VramUsedMB < 0 ? "-" : $"{x.VramUsedMB / 1024:0.0} / {V(x.VramTotalMB / 1024, " GB", "0.0")}" + (x.VramTotalMB > 0 ? $"  ({x.VramUsedMB / x.VramTotalMB * 100:0}%)" : "");
            _v["VRAM"].Foreground = vfull ? Theme.High : Theme.Text;
            _v["FiveM ใช้ VRAM"].Text = V(x.VramGameMB / 1024, " GB", "0.00");
            _v["GPU อุณหภูมิ / clock"].Text = $"{V(x.GpuTempC, " °C")}" + (x.GpuHotspotC >= 0 ? $" (hotspot {V(x.GpuHotspotC, " °C")})" : "") + (x.GpuMemTempC >= 0 ? $" · VRAM {V(x.GpuMemTempC, " °C")}" : "") +
                                              $"  /  {V(x.GpuClockMHz, " MHz")}" + (x.GpuFanPct >= 0 ? $" · พัดลม {x.GpuFanPct:0}%" : "") + (x.GpuTempC < 0 ? "  (อ่านไม่ได้: ต้องมี driver NVIDIA หรือ AMD Adrenalin)" : "");
            _v["GPU อุณหภูมิ / clock"].Foreground = x.GpuHotspotC >= 105 || x.GpuTempC >= 90 ? Theme.High : x.GpuHotspotC >= 95 || x.GpuTempC >= 85 ? Theme.Medium : Theme.Text;
            _v["GPU power"].Text = x.GpuPowerW < 0 ? "-" : x.GpuPowerLimitW > 0 ? $"{x.GpuPowerW:0} / {x.GpuPowerLimitW:0} W" : $"{x.GpuPowerW:0} W";
            // NVIDIA: throttle reasons จาก driver / AMD: ไม่มีสถานะ throttle ตรง ๆ -> ใช้ hotspot ใกล้ 110°C เป็นตัวบอก
            string thr = x.ThrottleMask >= 0 ? ((x.ThrottleMask & Sampler.NvThermalMask) != 0 ? "ความร้อน!" : (x.ThrottleMask & 0x04) != 0 ? "power limit (ปกติเมื่อทำงานเต็ม)" : "ไม่")
                       : x.GpuHotspotC >= 0 ? (x.GpuHotspotC >= 105 ? "ความร้อน!" : "ไม่ (hotspot ยังห่างจุดลดความเร็ว ~110°C)") : "-";
            _v["GPU ลดความเร็ว"].Text = thr;
            _v["GPU ลดความเร็ว"].Foreground = thr == "ความร้อน!" ? Theme.High : Theme.Text;
            _v["CPU ใช้งาน"].Text = V(x.CpuUtil, " %");
            _v["CPU ความเร็ว (% ของ base)"].Text = V(x.CpuPerf, " %");
            _v["CPU ความเร็ว (% ของ base)"].Foreground = x.CpuPerf > 0 && x.CpuPerf < 85 && x.CpuUtil > 30 ? Theme.Medium : Theme.Text;
            _v["FiveM ใช้ CPU"].Text = V(x.GameCpu, " % ของทั้งเครื่อง", "0.0");
            bool nuiHeavy = x.NuiCpu >= 8 || (x.GameCpu > 0 && x.NuiCpu >= x.GameCpu * 0.35) || x.NuiGpu >= 8;
            _v["NUI ของเซิร์ฟเวอร์ (HUD/โทรศัพท์)"].Text = x.NuiCount == 0 ? "-" : $"CPU {V(x.NuiCpu, " %", "0.0")} · GPU {V(x.NuiGpu, " %", "0.0")} · RAM {V(x.NuiRamMB, " MB")} ({x.NuiCount} process)" + (nuiHeavy ? "  — หนัก!" : "");
            _v["NUI ของเซิร์ฟเวอร์ (HUD/โทรศัพท์)"].Foreground = nuiHeavy ? Theme.Medium : Theme.Text;
            _v["DPC / ISR"].Text = $"{V(x.DpcPct, " %", "0.0")} / {V(x.IntPct, " %", "0.0")}";
            _v["DPC / ISR"].Foreground = x.DpcPct >= 5 ? Theme.Medium : Theme.Text;
            _v["เซนเซอร์ระบบ (ACPI)"].Text = V(x.ZoneTempC, " °C");
        }

        private void ShowSummary()
        {
            // สรุปจาก sampler ปัจจุบันโดยไม่หยุด: สร้าง sampler ชั่วคราวไม่ได้ จึงใช้ข้อมูลที่เก็บ
            _find.Children.Clear();
            var sum = Sampler.Summarize(_s.Snapshot(), Vram.TotalMB());
            foreach (var f in sum.Findings()) _find.Children.Add(FindingsWindow.Row(f));
            if (_find.Children.Count == 0) _find.Children.Add(new TextBlock { Text = "ยังไม่มีข้อมูล", Foreground = Theme.Muted });
        }
    }
}
