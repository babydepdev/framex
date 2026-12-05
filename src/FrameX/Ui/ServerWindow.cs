using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using FrameX.Core;
using FrameX.Tweaks;

namespace FrameX.Ui
{
    /// <summary>เซิร์ฟเวอร์ที่บันทึกไว้: กดเล่น = ตั้งกราฟิกตามเซิร์ฟเวอร์แล้วเข้าเลย / สร้างทางลัดบน Desktop</summary>
    public sealed class ServerWindow : Window
    {
        private readonly StackPanel _sp = new StackPanel { Margin = new Thickness(0, 0, 6, 0) };
        private readonly Action<ServerProfile> _play;
        private List<ServerProfile> _list;

        private static string GfxLabel(string g) => string.IsNullOrEmpty(g) ? "ไม่เปลี่ยนกราฟิก" : g == "Auto" ? "กราฟิก อัตโนมัติ" : "กราฟิก " + g;

        public ServerWindow(Window owner, Action<ServerProfile> play)
        {
            _play = play;
            Dlg.Setup(this, owner, "เซิร์ฟเวอร์ของฉัน", 760, 640);
            var dp = new DockPanel { Margin = new Thickness(22, 4, 22, 20) };
            var head = Dlg.Header("เซิร์ฟเวอร์ของฉัน", "บันทึกเซิร์ฟเวอร์ที่เล่นบ่อยพร้อมกราฟิกที่เหมาะกับเซิร์ฟเวอร์นั้น · กด เล่น = ตั้งกราฟิกให้แล้วเข้าเซิร์ฟเวอร์ทันที (ต้องปิดเกมก่อนถึงจะเปลี่ยนกราฟิกได้)");
            DockPanel.SetDock(head, Dock.Top); dp.Children.Add(head);

            // ฟอร์มเพิ่มเซิร์ฟเวอร์
            var form = new Grid();
            form.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            form.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.2, GridUnitType.Star) });
            form.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(150) });
            form.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var name = new TextBox { Margin = new Thickness(0, 0, 8, 0), ToolTip = "ชื่อที่จำง่าย เช่น เมืองหลัก" };
            var code = new TextBox { Margin = new Thickness(0, 0, 8, 0), ToolTip = "cfx.re/join/xxxxxx หรือ IP:port" };
            var gfx = new ComboBox { Margin = new Thickness(0, 0, 8, 0) };
            foreach (var g in ServerProfiles.GraphicsChoices) gfx.Items.Add(new ComboBoxItem { Content = GfxLabel(g), Tag = g });
            gfx.SelectedIndex = 0;
            var add = new Button { Content = "เพิ่ม", Style = (Style)Theme.Dict["AccentButton"], MinWidth = 80 };
            foreach (var c in new Control[] { name, code, gfx, add }) { c.Height = 36; c.VerticalContentAlignment = VerticalAlignment.Center; }
            UIElement Lbl(string t, UIElement c, int col)
            {
                var s = new StackPanel();
                var l = new TextBlock { Text = t, Foreground = Theme.Muted, FontSize = 12, Margin = new Thickness(0, 0, 0, 3) };
                s.Children.Add(l);
                s.Children.Add(c);
                System.Windows.Automation.AutomationProperties.SetName(c, t);
                System.Windows.Automation.AutomationProperties.SetLabeledBy(c, l);
                Grid.SetColumn(s, col);
                return s;
            }
            form.Children.Add(Lbl("ชื่อ", name, 0));
            form.Children.Add(Lbl("รหัสเซิร์ฟเวอร์ (cfx.re/join/… หรือ IP:port)", code, 1));
            form.Children.Add(Lbl("กราฟิก", gfx, 2));
            add.VerticalAlignment = VerticalAlignment.Bottom; Grid.SetColumn(add, 3); form.Children.Add(add);
            var formCard = Glass.Card(form, new Thickness(0, 0, 0, 12), 16, 0x0C); formCard.Padding = new Thickness(14, 11, 14, 12);
            DockPanel.SetDock(formCard, Dock.Top); dp.Children.Add(formCard);
            var tuneCard = TuneCard();
            DockPanel.SetDock(tuneCard, Dock.Top); dp.Children.Add(tuneCard);
            add.Click += (s, e) =>
            {
                string n = ServerProfiles.CleanName(name.Text), c = ServerProfiles.NormalizeCode(code.Text);
                if (n == "") { ThaiBox.Show(this, "ใส่ชื่อเซิร์ฟเวอร์ก่อน", Fmo.Brand, MessageBoxButton.OK, MessageBoxImage.Warning); return; }
                if (c == null) { ThaiBox.Show(this, "รหัสเซิร์ฟเวอร์ไม่ถูกต้อง — ใช้ cfx.re/join/xxxxxx (ดูได้ในหน้าเซิร์ฟเวอร์ของ FiveM) หรือ IP:port", Fmo.Brand, MessageBoxButton.OK, MessageBoxImage.Warning); return; }
                if (_list.Any(x => x.Name.Equals(n, StringComparison.OrdinalIgnoreCase)) &&
                    ThaiBox.Show(this, $"มีเซิร์ฟเวอร์ชื่อ '{n}' อยู่แล้ว — แทนที่ด้วยรหัส/กราฟิกใหม่?", Fmo.Brand, MessageBoxButton.YesNo, MessageBoxImage.Question, "แทนที่", "ยกเลิก") != MessageBoxResult.Yes) return;
                _list.RemoveAll(x => x.Name.Equals(n, StringComparison.OrdinalIgnoreCase));
                _list.Add(new ServerProfile { Name = n, Code = c, Graphics = (string)((ComboBoxItem)gfx.SelectedItem).Tag });
                Persist(); name.Text = code.Text = ""; Reload();
            };

            var close = new Button { Content = "ปิด", HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 14, 0, 0), MinWidth = 90, IsCancel = true };
            close.Click += (s, e) => Close();
            DockPanel.SetDock(close, Dock.Bottom); dp.Children.Add(close);
            dp.Children.Add(new ScrollViewer { Content = _sp, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
            Glass.Chrome(this, dp, null, resizable: true);
            // ระหว่างหน้าหลักทำงาน (เช่น กำลังตั้งกราฟิก + เข้าเซิร์ฟเวอร์) ปุ่มในรายการกดไม่ได้
            if (owner is MainWindow mw)
            {
                Action<bool, string> h = (b, msg) => { _sp.IsEnabled = !b; Cursor = b ? System.Windows.Input.Cursors.AppStarting : null; };
                mw.BusyChanged += h;
                Closed += (s, e) => mw.BusyChanged -= h;
            }
            _list = ServerProfiles.Load();
            Reload();
        }

        /// <summary>FPS เป้าหมาย: ลดกราฟิกของแต่ละเซิร์ฟเวอร์ให้เองทีละขั้นจนถึงเป้า (วัดผลจากการเล่นจริงใน Auto mode)</summary>
        private UIElement TuneCard()
        {
            var s = AutoTune.Load();
            var g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var txt = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            var on = new CheckBox { Content = "ปรับกราฟิกให้ได้ FPS เป้าหมายอัตโนมัติ", IsChecked = s.Enabled, FontWeight = FontWeights.SemiBold };
            txt.Children.Add(on);
            txt.Children.Add(new TextBlock
            {
                Text = "หลังเล่นเซิร์ฟเวอร์ที่ตั้งกราฟิกไว้ ถ้า FPS เฉลี่ยต่ำกว่าเป้า จะลดกราฟิกของเซิร์ฟเวอร์นั้นลง 1 ขั้น (Balanced → Competitive → FPS) แล้ววัดผลรอบถัดไป — ไม่ดีขึ้นจะคืนค่าเดิมเอง · ต้องเปิด Auto mode + PresentMon และเข้าเซิร์ฟเวอร์ด้วยปุ่ม เล่น",
                Foreground = Theme.Muted, FontSize = 11.5, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 12, 0)
            });
            Grid.SetColumn(txt, 0); g.Children.Add(txt);
            var lbl = new TextBlock { Text = "เป้า FPS", Foreground = Theme.Muted, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) };
            Grid.SetColumn(lbl, 1); g.Children.Add(lbl);
            var target = new TextBox { Text = s.TargetFps.ToString(Fmo.IC), Width = 70, Height = 34, VerticalContentAlignment = VerticalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            System.Windows.Automation.AutomationProperties.SetName(target, "เป้า FPS");
            Grid.SetColumn(target, 2); g.Children.Add(target);
            void SaveTune()
            {
                if (!int.TryParse(target.Text.Trim(), System.Globalization.NumberStyles.Integer, Fmo.IC, out int t) || t < 30 || t > 500) { target.BorderBrush = Theme.High; return; }
                target.BorderBrush = Theme.Line;
                try { AutoTune.Save(new AutoTune.Settings { Enabled = on.IsChecked == true, TargetFps = t }); }
                catch (Exception e) { Fmo.Log("บันทึก FPS เป้าหมายไม่ได้: " + e.Message, LogLevel.ERR); }
                Reload();
            }
            on.Click += (s2, e) => SaveTune();
            target.LostFocus += (s2, e) => SaveTune();
            var card = Glass.Card(g, new Thickness(0, 0, 0, 12), 16, 0x0C); card.Padding = new Thickness(14, 11, 14, 12);
            return card;
        }

        private void Persist()
        {
            try { ServerProfiles.Save(_list); }
            catch (Exception e) { Fmo.Log("บันทึกรายชื่อเซิร์ฟเวอร์ไม่ได้: " + e.Message, LogLevel.ERR); }
        }

        private void Reload()
        {
            _sp.Children.Clear();
            if (_list.Count == 0) _sp.Children.Add(new TextBlock { Text = "ยังไม่มีเซิร์ฟเวอร์ที่บันทึกไว้ — เพิ่มด้านบน", Foreground = Theme.Muted, Margin = new Thickness(4) });
            foreach (var p in _list.OrderBy(x => x.Name, StringComparer.OrdinalIgnoreCase))
            {
                var g = new Grid();
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                var txt = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
                var line = new StackPanel { Orientation = Orientation.Horizontal };
                line.Children.Add(new TextBlock { Text = p.Name, FontSize = 14, FontWeight = FontWeights.SemiBold });
                var pill = Dlg.Pill(GfxLabel(p.Graphics), string.IsNullOrEmpty(p.Graphics) ? Theme.Muted : Theme.Accent); pill.Margin = new Thickness(8, 1, 0, 0);
                line.Children.Add(pill);
                txt.Children.Add(line);
                txt.Children.Add(new TextBlock { Text = p.Code, Foreground = Theme.Muted, FontSize = 11.5, Margin = new Thickness(0, 3, 12, 0) });
                string tune = string.IsNullOrEmpty(p.Graphics) ? null : AutoTune.Status(p.Name);
                if (tune != null) txt.Children.Add(new TextBlock { Text = "FPS เป้าหมาย: " + tune, Foreground = Theme.Info, FontSize = 11.5, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 3, 12, 0) });
                Grid.SetColumn(txt, 0); g.Children.Add(txt);

                var btns = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
                var play = new Button { Content = "▶ เล่น", Style = (Style)Theme.Dict["AccentButton"], Margin = new Thickness(0, 0, 6, 0), MinWidth = 80 };
                var lnk = new Button { Content = "ทางลัด", Margin = new Thickness(0, 0, 6, 0), ToolTip = "สร้างไอคอนบน Desktop — ดับเบิลคลิกเข้าเซิร์ฟเวอร์นี้ได้เลย" };
                var del = new Button { Content = "ลบ" };
                var cur = p;
                Button re = null;
                if (tune != null)
                {
                    re = new Button { Content = "ปรับใหม่", Margin = new Thickness(0, 0, 6, 0), ToolTip = "ล้างผลการปรับ FPS เป้าหมายของเซิร์ฟเวอร์นี้ แล้วเริ่มวัด/ปรับใหม่จากกราฟิกปัจจุบัน" };
                    re.Click += (s, e) => { AutoTune.Reset(cur.Name); Reload(); };
                }
                play.Click += (s, e) => _play?.Invoke(cur);
                lnk.Click += (s, e) =>
                {
                    try { ServerProfiles.CreateShortcut(cur); ThaiBox.Show(this, $"สร้างไอคอน \"FiveM - {cur.Name}\" บน Desktop แล้ว\n(เปิดแล้ว Windows จะถามสิทธิ์ admin เพราะต้องตั้งกราฟิก + backup)", Fmo.Brand, MessageBoxButton.OK, MessageBoxImage.Information); }
                    catch (Exception ex) { Fmo.Log("สร้างทางลัดไม่ได้: " + ex.Message, LogLevel.ERR); }
                };
                System.Windows.Automation.AutomationProperties.SetName(play, "เล่น " + cur.Name);
                System.Windows.Automation.AutomationProperties.SetName(lnk, "สร้างทางลัด " + cur.Name);
                System.Windows.Automation.AutomationProperties.SetName(del, "ลบ " + cur.Name);
                del.Click += (s, e) =>
                {
                    if (ThaiBox.Show(this, $"ลบ '{cur.Name}' ออกจากรายการ?\n(ไม่ลบอะไรในเกม — แค่เอาออกจากรายการนี้ · ไอคอนบน Desktop ถ้าสร้างไว้ยังอยู่)", Fmo.Brand, MessageBoxButton.YesNo, MessageBoxImage.Question, "ลบออก", "ยกเลิก") != MessageBoxResult.Yes) return;
                    _list.Remove(cur); Persist(); Reload();
                };
                btns.Children.Add(play); btns.Children.Add(lnk); if (re != null) btns.Children.Add(re); btns.Children.Add(del);
                Grid.SetColumn(btns, 1); g.Children.Add(btns);
                var card = Glass.Card(g, new Thickness(0, 0, 0, 8), 16, 0x0C); card.Padding = new Thickness(16, 11, 14, 11);
                _sp.Children.Add(card);
            }
        }
    }
}
