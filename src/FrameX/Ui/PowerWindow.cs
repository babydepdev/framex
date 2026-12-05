using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using FrameX.Core;
using FrameX.Tweaks;

namespace FrameX.Ui
{
    /// <summary>เลือก power plan ที่มีในเครื่อง / เพิ่ม plan ที่โปรแกรมสร้างให้ฟรี / นำเข้าไฟล์ .pow</summary>
    public sealed class PowerWindow : Window
    {
        private readonly StackPanel _sp = new StackPanel { Margin = new Thickness(0, 0, 6, 0) };
        private readonly Func<string, Action, Action, bool> _run;   // (ข้อความ, งาน, เสร็จแล้ว) -> รันในหน้าหลัก (false = มีงานอื่นทำอยู่)
        private readonly string _recId, _recWhy;

        public PowerWindow(Window owner, Hardware hw, Func<string, Action, Action, bool> run)
        {
            _run = run;
            (_recId, _recWhy) = PowerPlans.Recommend(hw);
            Dlg.Setup(this, owner, "Power plan", 820, 760);
            var dp = new DockPanel { Margin = new Thickness(22, 4, 22, 20) };
            var head = Dlg.Header("เลือก Power plan", "แนะนำสำหรับเครื่องนี้: " + _recWhy + "\nทุกการเปลี่ยนถูก backup — ย้อนได้ที่รายการ power.plan หรือปุ่ม กู้คืน");
            DockPanel.SetDock(head, Dock.Top); dp.Children.Add(head);
            // สถานะระหว่างทำงาน (กดปุ่ม ใช้ / เพิ่ม แล้วรู้ว่ากำลังทำ — ปุ่มอื่นกดไม่ได้จนเสร็จ)
            var busy = new TextBlock { Text = "กำลังทำงาน…", Foreground = Theme.Medium, FontWeight = FontWeights.SemiBold, Margin = new Thickness(4, -6, 0, 10), Visibility = Visibility.Collapsed };
            System.Windows.Automation.AutomationProperties.SetLiveSetting(busy, System.Windows.Automation.AutomationLiveSetting.Polite);
            DockPanel.SetDock(busy, Dock.Top); dp.Children.Add(busy);

            var bar = new DockPanel { Margin = new Thickness(0, 14, 0, 0) };
            var close = new Button { Content = "ปิด", MinWidth = 90, IsCancel = true };
            close.Click += (s, e) => Close();
            var imp = new Button { Content = "นำเข้าไฟล์ .pow ที่ดาวน์โหลดเอง...", ToolTip = "ไฟล์ .pow เป็นแค่ค่าตั้งพลังงาน (ไม่ใช่โปรแกรม) — ดาวน์โหลดจากแหล่งที่เชื่อถือได้เท่านั้น" };
            imp.Click += (s, e) => ImportPow();
            DockPanel.SetDock(close, Dock.Right); bar.Children.Add(close);
            imp.HorizontalAlignment = HorizontalAlignment.Left; bar.Children.Add(imp);
            DockPanel.SetDock(bar, Dock.Bottom); dp.Children.Add(bar);

            dp.Children.Add(new ScrollViewer { Content = _sp, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
            Glass.Chrome(this, dp, null, resizable: true);
            if (owner is MainWindow mw)
            {
                Action<bool, string> h = (b, msg) =>
                {
                    _sp.IsEnabled = !b; imp.IsEnabled = !b;
                    busy.Text = msg ?? "กำลังทำงาน…";
                    busy.Visibility = b ? Visibility.Visible : Visibility.Collapsed;
                    Cursor = b ? System.Windows.Input.Cursors.AppStarting : null;
                };
                mw.BusyChanged += h;
                Closed += (s, e) => mw.BusyChanged -= h;
            }
            Reload();
        }

        private void Do(string msg, Action work)
        {
            if (!_run(msg, work, Reload)) ThaiBox.Show(this, "กำลังทำงานอื่นอยู่ — รอให้เสร็จก่อน", Fmo.Brand, MessageBoxButton.OK, MessageBoxImage.Information);
        }

        private static TextBlock Section(string t) => new TextBlock { Text = t, FontWeight = FontWeights.SemiBold, Foreground = Theme.Accent, Margin = new Thickness(4, 8, 0, 6) };

        private Border Card(UIElement left, params Button[] buttons)
        {
            var g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            Grid.SetColumn(left, 0); g.Children.Add(left);
            var bs = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 0, 0) };
            foreach (var b in buttons) { b.Margin = new Thickness(6, 0, 0, 0); bs.Children.Add(b); }
            Grid.SetColumn(bs, 1); g.Children.Add(bs);
            var c = Glass.Card(g, new Thickness(0, 0, 0, 8), 16, 0x0C); c.Padding = new Thickness(16, 11, 14, 11);
            return c;
        }

        private static StackPanel TitleRow(string name, params Border[] pills)
        {
            var sp = new StackPanel { Orientation = Orientation.Horizontal };
            sp.Children.Add(new TextBlock { Text = name, FontSize = 14, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis });
            foreach (var p in pills.Where(x => x != null)) { p.Margin = new Thickness(8, 1, 0, 0); sp.Children.Add(p); }
            return sp;
        }

        private void Reload()
        {
            _sp.Children.Clear();
            List<PowerPlans.Plan> plans;
            try { plans = PowerPlans.List(); }
            catch (Exception e) { _sp.Children.Add(new TextBlock { Text = e.Message, Foreground = Theme.High }); return; }

            // ---- สลับอัตโนมัติตอนเล่น (Auto mode ทำให้)
            {
                var ap = AutoPlay.Load();
                var left = new StackPanel();
                left.Children.Add(TitleRow("สลับอัตโนมัติตอนเล่น FiveM", Dlg.Pill("Auto mode", Theme.Accent)));
                left.Children.Add(new TextBlock { Text = "เปิดเกม = ใช้ plan ที่เลือก · ปิดเกม = กลับ plan เดิม (เครื่องเย็น/ประหยัดไฟตอนไม่ได้เล่น)" + (Tasks.Exists(Fmo.TaskFolder, Catalog.TaskAutoBoost) ? "" : "\n⚠ ต้องเปิด Auto mode (รายการ auto.watch) ก่อนถึงจะทำงาน"),
                    Foreground = Theme.Muted, FontSize = 12, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 3, 0, 0) });
                var cb = new ComboBox { MinWidth = 260 };
                cb.Items.Add(new ComboBoxItem { Content = "ไม่สลับ", Tag = "" });
                foreach (var p in plans.Where(x => x.Guid != PowerPlans.PowerSaver)) cb.Items.Add(new ComboBoxItem { Content = p.Name, Tag = p.Guid });
                cb.SelectedItem = cb.Items.Cast<ComboBoxItem>().FirstOrDefault(i => (string)i.Tag == ap.PowerPlan) ?? cb.Items[0];
                cb.SelectionChanged += (s, e) =>
                {
                    var a = AutoPlay.Load();
                    a.PowerPlan = (string)((ComboBoxItem)cb.SelectedItem).Tag;
                    try { AutoPlay.Save(a); Fmo.Log(a.PowerPlan == "" ? "ปิดการสลับ power plan ตอนเล่น" : "ตอนเล่น FiveM จะใช้ plan: " + ((ComboBoxItem)cb.SelectedItem).Content, LogLevel.OK); }
                    catch (Exception ex) { Fmo.Log("บันทึกไม่ได้: " + ex.Message, LogLevel.ERR); }
                };
                var g = new Grid();
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                Grid.SetColumn(left, 0); g.Children.Add(left);
                cb.VerticalAlignment = VerticalAlignment.Center; cb.Margin = new Thickness(12, 0, 0, 0);
                Grid.SetColumn(cb, 1); g.Children.Add(cb);
                var c = Glass.Card(g, new Thickness(0, 4, 0, 8), 16, 0x16); c.Padding = new Thickness(16, 12, 14, 12);
                _sp.Children.Add(c);
            }

            // ---- plan ในเครื่อง
            _sp.Children.Add(Section("Power plan ในเครื่อง"));
            foreach (var p in plans.OrderByDescending(x => x.Active).ThenBy(x => x.BuiltIn ? 0 : 1).ThenBy(x => x.Name))
            {
                var left = new StackPanel();
                left.Children.Add(TitleRow(p.Name, p.Active ? Dlg.Pill("● ใช้อยู่", Theme.Low) : null, p.BuiltIn ? Dlg.Pill("Windows", Theme.Muted) : PowerPlans.IsPack(p.Guid) ? Dlg.Pill("Atom", Theme.Info) : p.Own ? Dlg.Pill("FrameX", Theme.Accent) : null));
                left.Children.Add(new TextBlock { Text = PowerPlans.Describe(p), Foreground = Theme.Muted, FontSize = 12, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 3, 0, 0) });
                var btns = new List<Button>();
                if (!p.Active)
                {
                    var use = new Button { Content = "ใช้", Style = (Style)Theme.Dict["AccentButton"], MinWidth = 70 };
                    var guid = p.Guid; var name = p.Name;
                    use.Click += (s, e) => Do("กำลังเปลี่ยน power plan...", () => PowerPlans.Activate(guid));
                    btns.Add(use);
                    if (!p.BuiltIn)
                    {
                        var del = new Button { Content = "ลบ" };
                        del.Click += (s, e) =>
                        {
                            if (ThaiBox.Show(this, $"ลบ power plan '{name}'?\n(ลบถาวร — ถ้าเป็นของโปรแกรม เพิ่มใหม่ได้จากด้านล่าง)", Fmo.Brand, MessageBoxButton.YesNo, MessageBoxImage.Warning, "ลบ plan", "ยกเลิก", dangerous: true) == MessageBoxResult.Yes)
                                Do("กำลังลบ power plan...", () => PowerPlans.Delete(guid));
                        };
                        btns.Add(del);
                    }
                }
                _sp.Children.Add(Card(left, btns.ToArray()));
            }

            // ---- ชุดที่สร้างให้ฟรี
            _sp.Children.Add(Section("เพิ่ม power plan (ฟรี — สร้างในเครื่องด้วย powercfg ไม่ต้องดาวน์โหลด)"));
            foreach (var pre in PowerPlans.Presets)
            {
                bool have = plans.Any(x => x.Guid == pre.Guid);
                var left = new StackPanel();
                left.Children.Add(TitleRow(pre.Name, pre.Id == _recId ? Dlg.Pill("★ แนะนำ", Theme.Accent) : null, have ? Dlg.Pill("มีแล้ว", Theme.Muted) : null));
                left.Children.Add(new TextBlock { Text = pre.Desc, Foreground = Theme.Text, FontSize = 12.5, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 3, 0, 0) });
                left.Children.Add(new TextBlock { Text = "ดี: " + pre.Good, Foreground = Theme.Low, FontSize = 12, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 3, 0, 0) });
                left.Children.Add(new TextBlock { Text = "ข้อเสีย: " + pre.Bad, Foreground = Theme.Medium, FontSize = 12, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 1, 0, 0) });
                var b = new Button { Content = have ? "ตั้งค่าใหม่ + ใช้" : "เพิ่ม + ใช้", Style = (Style)Theme.Dict["AccentButton"] };
                string id = pre.Id;
                b.Click += (s, e) => Do("กำลังสร้าง power plan...", () => PowerPlans.UsePreset(id));
                _sp.Children.Add(Card(left, b));
            }
            {
                var left = new StackPanel();
                left.Children.Add(TitleRow("Ultimate Performance (ของ Windows)", _recId == "ultimate" ? Dlg.Pill("★ แนะนำ", Theme.Accent) : null));
                left.Children.Add(new TextBlock { Text = "plan แรงสุดที่ Windows ซ่อนไว้ — เปิดให้ใช้แบบไม่ปรับอะไรเพิ่ม", Foreground = Theme.Muted, FontSize = 12, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 3, 0, 0) });
                var b = new Button { Content = "เปิด + ใช้" };
                b.Click += (s, e) => Do("กำลังเปิด Ultimate Performance...", PowerPlans.AddWindowsUltimate);
                _sp.Children.Add(Card(left, b));
            }

            // ---- ชุด Atom (ไฟล์ .pow ฝังในโปรแกรม)
            if (PowerPlans.Pack.Length > 0)
            {
                _sp.Children.Add(Section($"Power plan ชุด Atom ({PowerPlans.Pack.Length} แบบ — ฝังในโปรแกรม ไม่ต้องดาวน์โหลด)"));
                _sp.Children.Add(new TextBlock
                {
                    Text = "plan จากชุมชนสายปรับแต่ง — หลายตัวปิดการพักของ CPU ทำให้ร้อนและกินไฟตลอด ลองทีละตัวแล้ววัด FPS · plan เดิมถูก backup ย้อนได้ (ย้อน = ลบ plan ที่เพิ่ม)",
                    Foreground = Theme.Muted, FontSize = 12, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(4, 0, 0, 8)
                });
                foreach (var pk in PowerPlans.Pack)
                {
                    var cur = plans.FirstOrDefault(x => x.Guid == pk.Guid);
                    var left = new StackPanel();
                    left.Children.Add(TitleRow(pk.Name, cur?.Active == true ? Dlg.Pill("● ใช้อยู่", Theme.Low) : cur != null ? Dlg.Pill("มีแล้ว", Theme.Muted) : null));
                    if (cur != null && !string.Equals(cur.Name, pk.Name, StringComparison.OrdinalIgnoreCase))
                        left.Children.Add(new TextBlock { Text = "ชื่อใน Windows: " + cur.Name, Foreground = Theme.Muted, FontSize = 12, Margin = new Thickness(0, 3, 0, 0) });
                    if (cur?.Active == true) { _sp.Children.Add(Card(left)); continue; }
                    var b = new Button { Content = cur != null ? "ใช้" : "เพิ่ม + ใช้", MinWidth = 90 };
                    string id = pk.Id;
                    b.Click += (s, e) => Do("กำลังเปลี่ยน power plan...", () => PowerPlans.UsePack(id));
                    _sp.Children.Add(Card(left, b));
                }
            }
            if (_recId == "balanced")
            {
                var bal = plans.FirstOrDefault(x => x.Guid == PowerPlans.Balanced);
                if (bal != null && !bal.Active)
                    _sp.Children.Insert(2, new TextBlock { Text = "★ เครื่องนี้ควรใช้ Balanced: " + _recWhy, Foreground = Theme.Medium, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(4, 0, 0, 8) });
            }
        }

        private void ImportPow()
        {
            var d = new Microsoft.Win32.OpenFileDialog { Title = "เลือกไฟล์ power plan (.pow)", Filter = "Power plan (*.pow)|*.pow" };
            if (d.ShowDialog(this) != true) return;
            if (ThaiBox.Show(this, $"นำเข้าและใช้ '{System.IO.Path.GetFileName(d.FileName)}'?\n\nไฟล์ .pow เป็นแค่ชุดค่าพลังงาน (ไม่ใช่โปรแกรม) แต่ plan จากเว็บบางตัวปิดการพักของ CPU ทำให้ร้อน/กินไฟ — ใช้จากแหล่งที่เชื่อถือได้\nplan เดิมถูก backup ย้อนได้",
                    Fmo.Brand, MessageBoxButton.YesNo, MessageBoxImage.Question, "นำเข้าและใช้", "ยกเลิก") != MessageBoxResult.Yes) return;
            string f = d.FileName;
            Do("กำลังนำเข้า power plan...", () => PowerPlans.Import(f));
        }
    }
}
