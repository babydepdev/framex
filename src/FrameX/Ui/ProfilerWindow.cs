using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using FrameX.Core;
using FrameX.Tweaks;

namespace FrameX.Ui
{
    /// <summary>
    /// สคริปต์ไหนของเซิร์ฟเวอร์กิน FPS: ขั้นตอนในเกม (มีปุ่มคัดลอกทุกคำสั่ง) + คอยดูไฟล์ผลใหม่เอง แล้วกดวิเคราะห์
    /// เปิดค้างไว้ได้ระหว่างเล่น (ไม่ใช่กล่องที่ต้องปิดก่อน)
    /// </summary>
    public sealed class ProfilerWindow : Window
    {
        private readonly Action<string> _analyze;
        private readonly TextBlock _status, _file;
        private readonly Button _go;
        private readonly DispatcherTimer _poll;
        private readonly DateTime _opened = DateTime.Now;
        private FileInfo _latest;

        public ProfilerWindow(Window owner, Action<string> analyze)
        {
            _analyze = analyze;
            Dlg.Setup(this, owner, "สคริปต์ไหนกิน FPS", 760, 720);
            ShowInTaskbar = true;
            var dp = new DockPanel { Margin = new Thickness(22, 4, 22, 20) };
            var head = Dlg.Header("สคริปต์ไหนของเซิร์ฟเวอร์กิน FPS", "ใช้ profiler ที่มากับ FiveM บันทึก 500 เฟรม แล้วให้ FrameX อ่านผล — เปิดหน้าต่างนี้ค้างไว้ระหว่างทำในเกมได้");
            DockPanel.SetDock(head, Dock.Top); dp.Children.Add(head);

            var close = new Button { Content = "ปิด", MinWidth = 90, IsCancel = true, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 14, 0, 0) };
            close.Click += (s, e) => Close();
            DockPanel.SetDock(close, Dock.Bottom); dp.Children.Add(close);

            var sp = new StackPanel { Margin = new Thickness(0, 0, 6, 0) };
            sp.Children.Add(Step(1, "เข้าเซิร์ฟเวอร์ แล้วไปยืนจุดที่ FPS ต่ำ", null));
            sp.Children.Add(Step(2, "กด F8 เปิด console แล้ววางคำสั่งนี้ (บันทึก 500 เฟรม)", ScriptProfiler.RecordCmd));
            sp.Children.Add(Step(3, "รอจนบันทึกเสร็จ — ดูความคืบหน้าได้ด้วยคำสั่งนี้", "profiler status"));
            sp.Children.Add(Step(4, "บันทึกผลเป็นไฟล์", ScriptProfiler.SaveCmd));

            // ---- สถานะไฟล์ผล
            var st = new StackPanel();
            _status = new TextBlock { FontSize = 14, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap };
            AutomationProperties.SetLiveSetting(_status, AutomationLiveSetting.Polite);
            _file = new TextBlock { Foreground = Theme.Muted, FontSize = 12, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 3, 0, 0) };
            st.Children.Add(_status); st.Children.Add(_file);
            var btns = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 10, 0, 0) };
            _go = new Button { Content = "วิเคราะห์ไฟล์นี้", Style = (Style)Theme.Dict["AccentButton"], IsEnabled = false, Margin = new Thickness(0, 0, 8, 0) };
            _go.Click += (s, e) => { if (_latest != null) _analyze(_latest.FullName); };
            var pick = new Button { Content = "เลือกไฟล์เอง…" };
            pick.Click += (s, e) => Pick();
            btns.Children.Add(_go); btns.Children.Add(pick);
            st.Children.Add(btns);
            var stCard = Glass.Card(st, new Thickness(0, 6, 0, 0), 16, 0x18); stCard.Padding = new Thickness(16, 14, 16, 14);
            sp.Children.Add(stCard);
            dp.Children.Add(new ScrollViewer { Content = sp, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
            Glass.Chrome(this, dp, null, resizable: true);

            // หาไฟล์ใหม่เองทุก 2 วินาที (ค้นใน FiveM.app / Documents / Desktop / Downloads)
            _poll = new DispatcherTimer(TimeSpan.FromSeconds(2), DispatcherPriority.Background, (s, e) => Refresh(), Dispatcher);
            Loaded += (s, e) => { Refresh(); _poll.Start(); };
            Closed += (s, e) => _poll.Stop();
            if (owner is MainWindow mw)
            {
                Action<bool, string> h = (busy, msg) => { _go.IsEnabled = !busy && _latest != null; pick.IsEnabled = !busy; if (busy && msg != null) _status.Text = msg; else if (!busy) Refresh(); };
                mw.BusyChanged += h;
                Closed += (s, e) => mw.BusyChanged -= h;
            }
        }

        private static UIElement Step(int n, string text, string cmd)
        {
            var g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            var num = new Border
            {
                Width = 28, Height = 28, CornerRadius = new CornerRadius(14), Margin = new Thickness(0, 0, 12, 0), VerticalAlignment = VerticalAlignment.Top,
                Background = new SolidColorBrush(Color.FromArgb(0x40, 0xFF, 0x3B, 0x3B)),
                Child = new TextBlock { Text = n.ToString(Fmo.IC), FontWeight = FontWeights.SemiBold, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center }
            };
            Grid.SetColumn(num, 0); g.Children.Add(num);
            var sp = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            sp.Children.Add(new TextBlock { Text = text, FontSize = 13.5, TextWrapping = TextWrapping.Wrap });
            if (cmd != null)
            {
                var row = new DockPanel { Margin = new Thickness(0, 8, 0, 0) };
                var copy = new Button { Content = "คัดลอก", Padding = new Thickness(14, 5, 14, 5), Margin = new Thickness(8, 0, 0, 0) };
                AutomationProperties.SetName(copy, "คัดลอกคำสั่ง " + cmd);
                copy.Click += (s, e) =>
                {
                    try { Clipboard.SetText(cmd); copy.Content = "คัดลอกแล้ว ✓"; }
                    catch { copy.Content = "คัดลอกไม่ได้"; }
                };
                DockPanel.SetDock(copy, Dock.Right); row.Children.Add(copy);
                var tb = new TextBox { Text = cmd, IsReadOnly = true, FontFamily = new FontFamily("Consolas, Cascadia Mono, Courier New"), FontSize = 13.5 };
                AutomationProperties.SetName(tb, "คำสั่ง");
                row.Children.Add(tb);
                sp.Children.Add(row);
            }
            Grid.SetColumn(sp, 1); g.Children.Add(sp);
            var c = Glass.Card(g, new Thickness(0, 0, 0, 8), 16, 0x0C); c.Padding = new Thickness(14, 12, 14, 12);
            return c;
        }

        private void Refresh()
        {
            List<FileInfo> c;
            try { c = ScriptProfiler.Candidates(); } catch { c = new List<FileInfo>(); }
            _latest = c.FirstOrDefault();
            if (_latest == null)
            {
                _status.Text = "กำลังรอไฟล์ผล… (ทำขั้นที่ 1-4 ในเกม)";
                _status.Foreground = Theme.Text;
                _file.Text = "FrameX จะเจอไฟล์ framex.json เองภายในไม่กี่วินาทีหลังพิมพ์คำสั่งขั้นที่ 4";
                _go.IsEnabled = false;
                return;
            }
            bool fresh = _latest.LastWriteTime >= _opened.AddMinutes(-1);
            _status.Text = fresh ? $"พบไฟล์ผลใหม่ ({_latest.LastWriteTime:HH:mm}) — กด วิเคราะห์ไฟล์นี้" : $"พบไฟล์ผลเก่า ({_latest.LastWriteTime:HH:mm}) — วิเคราะห์ได้ หรือบันทึกใหม่ตามขั้นที่ 1-4";
            _status.Foreground = fresh ? Theme.Low : Theme.Text;
            _file.Text = _latest.FullName;
            _go.IsEnabled = true;
        }

        private void Pick()
        {
            var d = new Microsoft.Win32.OpenFileDialog { Filter = "FiveM profiler (*.json)|*.json|ทุกไฟล์|*.*", Title = "เลือกไฟล์จาก profiler saveJSON" };
            if (_latest != null) { d.InitialDirectory = _latest.DirectoryName; d.FileName = _latest.Name; }
            else if (Directory.Exists(FiveM.Paths().App)) d.InitialDirectory = FiveM.Paths().App;
            if (d.ShowDialog(this) == true) _analyze(d.FileName);
        }
    }

    /// <summary>จำกัด FPS ให้นิ่ง — ทุกอย่างในหน้าเดียว (ค่าแนะนำ + ช่องตัวเลข + สิ่งที่จะถูกเขียน) แทนกล่องถามหลายชั้น</summary>
    public sealed class FpsCapWindow : Window
    {
        public int Fps { get; private set; }

        public FpsCapWindow(Window owner, int suggest, string why, bool nvidia, string profileName, int max)
        {
            Dlg.Setup(this, owner, "จำกัด FPS ให้นิ่ง", 640, 520);
            SizeToContent = SizeToContent.Height;
            var sp = new StackPanel { Margin = new Thickness(22, 4, 22, 20) };
            sp.Children.Add(Dlg.Header("จำกัด FPS ให้นิ่ง", null));
            var rec = new StackPanel();
            rec.Children.Add(new TextBlock { Text = suggest > 0 ? $"แนะนำ {suggest} FPS" : "ยังแนะนำค่าไม่ได้", FontSize = 16, FontWeight = FontWeights.SemiBold, Foreground = Theme.Accent });
            rec.Children.Add(new TextBlock { Text = why, Foreground = Theme.Muted, FontSize = 12.5, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 3, 0, 0) });
            var rc = Glass.Card(rec, new Thickness(0, 0, 0, 14), 16, 0x0C); rc.Padding = new Thickness(16, 12, 16, 12);
            sp.Children.Add(rc);

            var btns = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 16, 0, 0) };
            if (!nvidia)
            {
                // การ์ดจอนี้ FrameX ตั้งให้ไม่ได้ -> บอกวิธีตั้งเอง (เลือก/คัดลอกข้อความได้)
                sp.Children.Add(new TextBlock { Text = "การ์ดจอนี้ FrameX ตั้งให้เองไม่ได้ — ตั้งเองตามนี้:", FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 6) });
                sp.Children.Add(new TextBox { Text = FpsCap.ManualSteps(suggest), IsReadOnly = true, TextWrapping = TextWrapping.Wrap, Template = ThaiBox.PlainText(), Background = Brushes.Transparent, BorderThickness = new Thickness(0) });
                var ok = new Button { Content = "ปิด", MinWidth = 90, IsCancel = true, IsDefault = true, Style = (Style)Theme.Dict["AccentButton"] };
                ok.Click += (s, e) => DialogResult = false;
                btns.Children.Add(ok);
                sp.Children.Add(btns);
                Glass.Chrome(this, sp, null, resizable: false);
                return;
            }

            var lbl = new TextBlock { Text = $"FPS สูงสุด (0 = ไม่จำกัด, สูงสุด {max})", Margin = new Thickness(0, 0, 0, 6) };
            sp.Children.Add(lbl);
            var row = new StackPanel { Orientation = Orientation.Horizontal };
            var tb = new TextBox { Text = suggest > 0 ? suggest.ToString(Fmo.IC) : "", Width = 140, FontSize = 15 };
            AutomationProperties.SetName(tb, "FPS สูงสุด");
            AutomationProperties.SetLabeledBy(tb, lbl);
            row.Children.Add(tb);
            var none = new Button { Content = "ไม่จำกัด", Margin = new Thickness(8, 0, 0, 0) };
            none.Click += (s, e) => tb.Text = "0";
            row.Children.Add(none);
            if (suggest > 0)
            {
                var useRec = new Button { Content = $"ใช้ค่าแนะนำ ({suggest})", Margin = new Thickness(8, 0, 0, 0) };
                useRec.Click += (s, e) => tb.Text = suggest.ToString(Fmo.IC);
                row.Children.Add(useRec);
            }
            sp.Children.Add(row);
            var msg = new TextBlock { FontSize = 12.5, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(2, 6, 0, 0) };
            sp.Children.Add(msg);
            sp.Children.Add(new TextBlock
            {
                Text = $"จะเขียนลงโพรไฟล์ NVIDIA '{profileName}' ของ FiveM พร้อมค่าอื่นของรายการ gpu.nvidia (Prefer max performance / Low latency / Texture filter) ผ่าน NVIDIA Profile Inspector\n" +
                       "มีผลเมื่อเปิด FiveM ครั้งถัดไป · ย้อนกลับ: ตั้งเป็น 0 (ไม่จำกัด)",
                Foreground = Theme.Muted, FontSize = 12.5, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 14, 0, 0)
            });

            var cancel = new Button { Content = "ยกเลิก", Margin = new Thickness(0, 0, 8, 0), IsCancel = true, MinWidth = 90 };
            var go = new Button { Style = (Style)Theme.Dict["AccentButton"], IsDefault = true, MinWidth = 140 };
            cancel.Click += (s, e) => DialogResult = false;
            btns.Children.Add(cancel); btns.Children.Add(go);
            sp.Children.Add(btns);

            int? Parse() => int.TryParse(tb.Text.Trim(), System.Globalization.NumberStyles.Integer, Fmo.IC, out int v) && v >= 0 && v <= max ? v : (int?)null;
            void Update()
            {
                var v = Parse();
                go.IsEnabled = v != null;
                go.Content = v == null ? "ตั้งค่า" : v == 0 ? "ยกเลิกการจำกัด FPS" : $"ตั้ง {v} FPS";
                if (v == null) { msg.Text = tb.Text.Trim() == "" ? "ใส่ตัวเลข" : $"ต้องเป็นตัวเลข 0 – {max}"; msg.Foreground = Theme.High; }
                else if (v > 0 && v < 30) { msg.Text = $"{v} FPS ต่ำมาก — เกมจะดูกระตุก ปกติควร 60 ขึ้นไป"; msg.Foreground = Theme.Medium; }
                else { msg.Text = ""; }
            }
            tb.TextChanged += (s, e) => Update();
            go.Click += (s, e) => { var v = Parse(); if (v == null) return; Fps = v.Value; DialogResult = true; };
            Update();
            Glass.Chrome(this, sp, null, resizable: false);
            Loaded += (s, e) => { tb.Focus(); tb.SelectAll(); };
        }
    }
}
