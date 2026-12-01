using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using FiveMOptimizer.Tweaks;

namespace FiveMOptimizer.Ui
{
    /// <summary>แนะนำการตั้งค่ากราฟิกในเกมทีละรายการ (ชื่อตามเมนูในเกม) เทียบค่าปัจจุบัน → ค่าแนะนำ</summary>
    public sealed class GfxWindow : Window
    {
        private readonly StackPanel _sp = new StackPanel { Margin = new Thickness(0, 0, 6, 0) };
        private readonly Dictionary<string, GfxAdvisor.Advice> _all;
        private GfxAdvisor.Advice _a;
        private bool _onlyDiff;
        private readonly TextBlock _sub = new TextBlock { Foreground = Theme.Muted, FontSize = 12.5, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(4, 0, 4, 10) };
        private Button _use;

        /// <summary>คำแนะนำที่ผู้ใช้เลือก (ตามเป้าหมาย) ตอนกด ใช้ค่าที่แนะนำ</summary>
        public GfxAdvisor.Advice Selected => _a;

        public GfxWindow(Window owner, Dictionary<string, GfxAdvisor.Advice> all, string goal)
        {
            _all = all; _a = all[goal];
            Dlg.Setup(this, owner, "แนะนำการตั้งค่าในเกม", 900, 760);
            var dp = new DockPanel { Margin = new Thickness(22, 4, 22, 20) };
            var top = new StackPanel();
            top.Children.Add(Dlg.Header("ตั้งค่ากราฟิกในเกมยังไงดี", null));
            top.Children.Add(_sub);
            // เป้าหมาย: เน้น FPS / สมดุล / เน้นภาพสวย
            var seg = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(4, 0, 0, 12) };
            foreach (var g in GfxAdvisor.Goals)
            {
                var rb = new RadioButton { Content = GfxAdvisor.GoalName(g), GroupName = "goal", IsChecked = g == goal, Margin = new Thickness(0, 0, 8, 0), Tag = g };
                if (Theme.Dict.Contains("Tab")) rb.Style = (Style)Theme.Dict["Tab"];   // ปุ่มแบบเดียวกับแท็บชุดค่าในหน้าหลัก
                rb.Checked += (s, e) => { _a = _all[(string)((RadioButton)s).Tag]; Render(); };
                seg.Children.Add(rb);
            }
            top.Children.Add(seg);
            DockPanel.SetDock(top, Dock.Top); dp.Children.Add(top);

            var bar = new DockPanel { Margin = new Thickness(0, 14, 0, 0) };
            var only = new CheckBox { Content = "แสดงเฉพาะที่ควรปรับ", VerticalAlignment = VerticalAlignment.Center };
            only.Click += (s, e) => { _onlyDiff = only.IsChecked == true; Render(); };
            var btns = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
            var close = new Button { Content = "ปิด", Margin = new Thickness(0, 0, 8, 0), MinWidth = 90, IsCancel = true };
            var use = _use = new Button { Style = (Style)Theme.Dict["AccentButton"] };
            use.ToolTip = "เขียนลง gta5_settings.xml (ต้องปิด FiveM ก่อน) — backup ไฟล์เดิมอัตโนมัติ ย้อนได้";
            close.Click += (s, e) => DialogResult = false;
            use.Click += (s, e) => DialogResult = true;
            btns.Children.Add(close); btns.Children.Add(use);
            DockPanel.SetDock(btns, Dock.Right); bar.Children.Add(btns); bar.Children.Add(only);
            DockPanel.SetDock(bar, Dock.Bottom); dp.Children.Add(bar);

            dp.Children.Add(new ScrollViewer { Content = _sp, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
            Glass.Chrome(this, dp, null, resizable: true);
            Render();
        }

        private static Brush ImpactBrush(string i) => i == "สูง" ? Theme.High : i == "กลาง" ? Theme.Medium : Theme.Low;

        private void Render()
        {
            _sp.Children.Clear();
            _sub.Text = _a.Summary + (_a.Differs > 0 ? $"\nควรปรับ {_a.Differs} รายการ — ชื่อตรงกับเมนู Esc > Settings ในเกม" : "\nตั้งไว้ตรงกับที่แนะนำแล้วทุกรายการ 👍");
            if (_use != null) { _use.Content = _a.Differs > 0 ? $"ใช้ค่าที่แนะนำ ({_a.Differs} รายการ)" : "ใช้ค่าที่แนะนำ"; _use.IsEnabled = _a.Differs > 0; }
            if (_a.Items.All(i => i.Current == null))
                _sp.Children.Add(Note("ยังไม่พบ gta5_settings.xml — เปิด FiveM เข้าเซิร์ฟ 1 ครั้งแล้วออก ค่าปัจจุบันจะขึ้นที่นี่ (ดูค่าที่แนะนำได้เลย)", Theme.Medium));
            foreach (var sec in new[] { ("Graphics", "Graphics — หน้าหลัก"), ("Advanced", "Advanced Graphics — กิน CPU หนัก"), ("Display", "Display / หน้าจอ") })
            {
                var items = _a.Items.Where(i => i.Section == sec.Item1 && (!_onlyDiff || i.Differs)).ToList();
                if (items.Count == 0) continue;
                _sp.Children.Add(new TextBlock { Text = sec.Item2, FontWeight = FontWeights.SemiBold, Foreground = Theme.Accent, Margin = new Thickness(4, 8, 0, 6) });
                foreach (var i in items) _sp.Children.Add(Row(i));
            }
            if (_a.Tips.Count > 0)
            {
                var ts = new StackPanel();
                ts.Children.Add(new TextBlock { Text = "นอกเมนูกราฟิก", FontWeight = FontWeights.SemiBold, Foreground = Theme.Accent, Margin = new Thickness(0, 0, 0, 6) });
                foreach (var t in _a.Tips) ts.Children.Add(new TextBlock { Text = "• " + t, TextWrapping = TextWrapping.Wrap, Foreground = Theme.Muted, Margin = new Thickness(0, 0, 0, 4) });
                var tc = Glass.Card(ts, new Thickness(0, 10, 0, 0), 16, 0x0C); tc.Padding = new Thickness(14, 12, 14, 12);
                _sp.Children.Add(tc);
            }
        }

        private static UIElement Note(string text, Brush fg)
        {
            var c = Glass.Card(new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, Foreground = fg }, new Thickness(0, 0, 0, 8), 16, 0x0C);
            c.Padding = new Thickness(14, 11, 14, 11);
            return c;
        }

        private static UIElement Row(GfxAdvisor.Item i)
        {
            var g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(250) });

            var left = new StackPanel { Margin = new Thickness(0, 0, 12, 0) };
            var name = new StackPanel { Orientation = Orientation.Horizontal };
            name.Children.Add(new TextBlock { Text = i.Menu, FontSize = 14, FontWeight = FontWeights.SemiBold });
            var imp = Dlg.Pill("กิน FPS " + i.Impact, ImpactBrush(i.Impact)); imp.Margin = new Thickness(8, 1, 0, 0);
            name.Children.Add(imp);
            if (!i.Apply) { var adv = Dlg.Pill("แนะนำเฉย ๆ", Theme.Muted); adv.Margin = new Thickness(6, 1, 0, 0); name.Children.Add(adv); }
            left.Children.Add(name);
            left.Children.Add(new TextBlock { Text = i.Why, Foreground = Theme.Muted, FontSize = 12, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 3, 0, 0) });
            Grid.SetColumn(left, 0); g.Children.Add(left);

            var vals = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
            bool diff = i.Differs;
            vals.Children.Add(new TextBlock { Text = GfxAdvisor.Label(i.Key, i.Current), Foreground = diff ? Theme.Muted : Theme.Low, FontSize = 13.5, VerticalAlignment = VerticalAlignment.Center,
                TextDecorations = diff ? TextDecorations.Strikethrough : null });
            if (diff)
            {
                vals.Children.Add(new TextBlock { Text = "  →  ", Foreground = Theme.Muted, VerticalAlignment = VerticalAlignment.Center });
                vals.Children.Add(new TextBlock { Text = GfxAdvisor.Label(i.Key, i.Recommended), Foreground = Theme.Accent, FontWeight = FontWeights.SemiBold, FontSize = 14, VerticalAlignment = VerticalAlignment.Center });
            }
            else vals.Children.Add(new TextBlock { Text = i.Current == null ? "" : "  ✓", Foreground = Theme.Low, VerticalAlignment = VerticalAlignment.Center });
            Grid.SetColumn(vals, 1); g.Children.Add(vals);

            var card = Glass.Card(g, new Thickness(0, 0, 0, 8), 16, diff ? (byte)0x16 : (byte)0x0C);
            card.Padding = new Thickness(16, 11, 16, 11);
            return card;
        }
    }
}
