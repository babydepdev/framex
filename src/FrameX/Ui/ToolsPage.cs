using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

namespace FrameX.Ui
{
    /// <summary>
    /// หน้า "เครื่องมือ" (แทนเมนูยาว ~60 รายการ): การ์ดแบ่งกลุ่ม + ช่องค้นหา
    /// การ์ดกดได้ = เปิดเครื่องมือ · การ์ดที่มีสวิตช์ = ตั้งค่าที่มีผลทันที · การ์ดที่มีปุ่มย่อย = เลือกแบบใดแบบหนึ่ง
    /// </summary>
    public sealed class ToolsPage : DockPanel
    {
        public sealed class Tool
        {
            public string Icon = "", Title, Desc, Keywords, Badge;
            public Action Run;                                  // การ์ดกดได้
            public bool? On; public Action<bool> Toggle;        // สวิตช์ (ทำทันที)
            public Action Settings;                             // ปุ่ม "ตั้งค่า" ข้างสวิตช์ (ถ้ามี)
            public List<KeyValuePair<string, Action>> Choices;  // ปุ่มย่อยในการ์ด
            public bool Primary;                                // แนะนำ (ไอคอนสีแดง)
        }

        public sealed class Group
        {
            public string Title, Sub;
            public List<Tool> Tools = new List<Tool>();
            public Group(string title, string sub = null) { Title = title; Sub = sub; }
            public Group Add(Tool t) { if (t != null) Tools.Add(t); return this; }
        }

        private readonly Func<List<Group>> _source;
        private readonly TextBox _search;
        private readonly TextBlock _hint;
        private readonly StackPanel _body = new StackPanel { Margin = new Thickness(0, 0, 6, 8) };
        private List<Group> _groups = new List<Group>();
        private int _cols = 2;

        public ToolsPage(Func<List<Group>> source)
        {
            _source = source;
            Margin = new Thickness(18, 14, 10, 12);
            var head = new DockPanel { Margin = new Thickness(6, 8, 4, 14), Background = Brushes.Transparent, Tag = "drag" };
            // ช่องค้นหา (มีข้อความบอกในช่องเมื่อว่าง)
            var box = new Grid { Width = 300, VerticalAlignment = VerticalAlignment.Center };
            _search = new TextBox { Padding = new Thickness(34, 8, 10, 8) };
            AutomationProperties.SetName(_search, "ค้นหาเครื่องมือ");
            var glyph = Glass.Icon("", 13, Theme.Muted); glyph.HorizontalAlignment = HorizontalAlignment.Left; glyph.Margin = new Thickness(13, 0, 0, 0); glyph.IsHitTestVisible = false;
            // ตำแหน่งข้อความจริง = ขอบ 1 + Padding.Left + ระยะในของ WPF 2px → placeholder ต้องเริ่มตรงนั้นพอดี
            _hint = new TextBlock { Text = "ค้นหา เช่น FPS, crash, cache", Foreground = Theme.Muted, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(1 + _search.Padding.Left + 2, 0, 0, 0), IsHitTestVisible = false };
            box.Children.Add(_search); box.Children.Add(glyph); box.Children.Add(_hint);
            _search.TextChanged += (s, e) => { _hint.Visibility = _search.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed; Render(); };
            _search.KeyDown += (s, e) => { if (e.Key == Key.Escape && _search.Text.Length > 0) { _search.Text = ""; e.Handled = true; } };
            DockPanel.SetDock(box, Dock.Right); head.Children.Add(box);
            var titles = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Tag = "drag" };
            titles.Children.Add(new TextBlock { Text = "เครื่องมือ", FontFamily = Theme.Font, FontSize = 28, FontWeight = FontWeights.SemiBold, Tag = "drag" });
            titles.Children.Add(new TextBlock { Text = "ตรวจ วัดผล และจัดการ FiveM — กดการ์ดเพื่อเปิด · สวิตช์ในหน้านี้มีผลทันที", Foreground = Theme.Muted, FontSize = 12.5, Margin = new Thickness(0, 2, 0, 0), Tag = "drag", TextTrimming = TextTrimming.CharacterEllipsis });
            head.Children.Add(titles);
            DockPanel.SetDock(head, Dock.Top); Children.Add(head);
            Children.Add(new ScrollViewer { Content = _body, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
            SizeChanged += (s, e) => { int c = ActualWidth < 820 ? 1 : 2; if (c != _cols) { _cols = c; Render(); } };
        }

        /// <summary>สร้างการ์ดใหม่ทุกครั้งที่เปิดหน้า (สถานะสวิตช์/จำนวน mods ฯลฯ เป็นค่าปัจจุบัน)</summary>
        public void ShowPage()
        {
            try { _groups = _source() ?? new List<Group>(); } catch { _groups = new List<Group>(); }
            Render();
            Anim.Enter(_body, 0, 14, 0, 420);
        }

        /// <summary>อ่านสถานะใหม่หลังทำงานเสร็จ (ไม่มี animation — ไม่กะพริบ)</summary>
        public void Refresh()
        {
            try { _groups = _source() ?? _groups; } catch { }
            Render();
        }

        public void FocusSearch() { _search.Focus(); }

        private static bool Match(Tool t, string q) =>
            (t.Title ?? "").IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0 || (t.Desc ?? "").IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0 ||
            (t.Keywords ?? "").IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0 || (t.Choices ?? new List<KeyValuePair<string, Action>>()).Any(c => c.Key.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0);

        private void Render()
        {
            _body.Children.Clear();
            string q = _search.Text.Trim();
            int shown = 0;
            foreach (var g in _groups)
            {
                var tools = q == "" ? g.Tools : g.Tools.Where(t => Match(t, q)).ToList();
                if (tools.Count == 0) continue;
                _body.Children.Add(new TextBlock { Text = g.Title, FontSize = 15, FontWeight = FontWeights.SemiBold, Foreground = Theme.Accent, Margin = new Thickness(4, shown == 0 ? 0 : 14, 0, string.IsNullOrEmpty(g.Sub) ? 8 : 2) });
                if (!string.IsNullOrEmpty(g.Sub)) _body.Children.Add(new TextBlock { Text = g.Sub, Foreground = Theme.Muted, FontSize = 12.5, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(4, 0, 0, 8) });
                var grid = new UniformGrid { Columns = _cols };
                foreach (var t in tools) grid.Children.Add(Card(t));
                _body.Children.Add(grid);
                shown += tools.Count;
            }
            if (shown == 0)
                _body.Children.Add(new TextBlock { Text = q == "" ? "ไม่มีเครื่องมือ" : $"ไม่พบเครื่องมือที่ตรงกับ \"{q}\" — ลองคำอื่น เช่น FPS, กราฟิก, ล้าง, backup", Foreground = Theme.Muted, FontSize = 13, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(4, 8, 0, 0) });
        }

        private static UIElement IconBubble(Tool t) => new Border
        {
            Width = 36, Height = 36, CornerRadius = new CornerRadius(11), Margin = new Thickness(0, 0, 12, 0), VerticalAlignment = VerticalAlignment.Top,
            Background = t.Primary ? new SolidColorBrush(Color.FromArgb(0x50, 0xFF, 0x3B, 0x3B)) : Glass.Fill(0x1C), BorderBrush = Glass.Rim(0xA0, 0x50), BorderThickness = new Thickness(1),
            Child = Glass.Icon(t.Icon, 15, t.Primary ? Brushes.White : Theme.Text)
        };

        private static StackPanel Texts(Tool t)
        {
            var sp = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            var title = new TextBlock { FontSize = 14, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap };
            title.Inlines.Add(new System.Windows.Documents.Run(t.Title));
            if (!string.IsNullOrEmpty(t.Badge))
                title.Inlines.Add(new System.Windows.Documents.InlineUIContainer(new Border
                {
                    CornerRadius = new CornerRadius(8), Padding = new Thickness(7, 0, 7, 1), Margin = new Thickness(8, 0, 0, -2),
                    Background = new SolidColorBrush(Color.FromArgb(0x30, 0xFF, 0xD6, 0x0A)),
                    Child = new TextBlock { Text = t.Badge, FontSize = 12, FontWeight = FontWeights.Normal, Foreground = Theme.Medium }
                }) { BaselineAlignment = BaselineAlignment.Center });
            sp.Children.Add(title);
            if (!string.IsNullOrEmpty(t.Desc)) sp.Children.Add(new TextBlock { Text = t.Desc, Foreground = Theme.Muted, FontSize = 12.5, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 3, 0, 0) });
            return sp;
        }

        private static UIElement Card(Tool t)
        {
            var g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var ic = IconBubble(t); Grid.SetColumn(ic, 0); g.Children.Add(ic);
            var tx = Texts(t); Grid.SetColumn(tx, 1); g.Children.Add(tx);
            var margin = new Thickness(0, 0, 8, 8);

            // ---- สวิตช์ตั้งค่า (ทำทันที)
            if (t.Toggle != null)
            {
                var cb = new CheckBox { IsChecked = t.On == true, Margin = new Thickness(12, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
                AutomationProperties.SetName(cb, t.Title);
                AutomationProperties.SetHelpText(cb, t.Desc ?? "");
                cb.Click += (s, e) => t.Toggle(cb.IsChecked == true);
                if (t.Settings != null)
                {
                    var right = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
                    var set = new Button { Content = "ตั้งค่า", Padding = new Thickness(10, 4, 10, 4), FontSize = 12.5, Margin = new Thickness(12, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
                    AutomationProperties.SetName(set, t.Title + ": ตั้งค่า");
                    set.Click += (s, e) => t.Settings();
                    right.Children.Add(set); right.Children.Add(cb);
                    Grid.SetColumn(right, 2); g.Children.Add(right);
                }
                else { Grid.SetColumn(cb, 2); g.Children.Add(cb); }
                var c = Glass.Card(g, margin, 16, 0x0C); c.Padding = new Thickness(14, 12, 14, 12);
                // กดที่การ์ดตรงไหนก็ได้ = สลับสวิตช์
                c.Cursor = Cursors.Hand;
                c.MouseLeftButtonUp += (s, e) => { if (e.OriginalSource is DependencyObject d && (IsIn<CheckBox>(d) || IsIn<ButtonBase>(d))) return; cb.IsChecked = cb.IsChecked != true; t.Toggle(cb.IsChecked == true); };
                return c;
            }

            // ---- ปุ่มย่อยหลายแบบ
            if (t.Choices != null && t.Choices.Count > 0)
            {
                var wrap = new WrapPanel { Margin = new Thickness(0, 8, 0, 0) };
                foreach (var ch in t.Choices)
                {
                    var b = new Button { Content = ch.Key, Padding = new Thickness(12, 5, 12, 5), Margin = new Thickness(0, 0, 6, 4), FontSize = 12.5 };
                    AutomationProperties.SetName(b, t.Title + ": " + ch.Key);
                    var act = ch.Value;
                    b.Click += (s, e) => act?.Invoke();
                    wrap.Children.Add(b);
                }
                tx.Children.Add(wrap);
                var c = Glass.Card(g, margin, 16, 0x0C); c.Padding = new Thickness(14, 12, 14, 10);
                return c;
            }

            // ---- การ์ดกดได้
            var chev = Glass.Icon("", 11, Theme.Muted); chev.Margin = new Thickness(10, 0, 0, 0);
            Grid.SetColumn(chev, 2); g.Children.Add(chev);
            var btn = new Button { Content = g, Style = (Style)Theme.Dict["CardButton"], Margin = margin };
            AutomationProperties.SetName(btn, t.Title);
            AutomationProperties.SetHelpText(btn, t.Desc ?? "");
            btn.Click += (s, e) => t.Run?.Invoke();
            return btn;
        }

        private static bool IsIn<T>(DependencyObject d) where T : DependencyObject
        {
            while (d != null) { if (d is T) return true; d = d is Visual || d is System.Windows.Media.Media3D.Visual3D ? VisualTreeHelper.GetParent(d) : LogicalTreeHelper.GetParent(d); }
            return false;
        }
    }
}
