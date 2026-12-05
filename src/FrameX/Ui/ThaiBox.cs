using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using FrameX.Core;

namespace FrameX.Ui
{
    /// <summary>กล่องข้อความภาษาไทย (แทน MessageBox ของ Windows ที่ปุ่ม Yes/No/OK เป็นภาษาของระบบ)</summary>
    public static class ThaiBox
    {
        public static MessageBoxResult Show(string text, string title, MessageBoxButton buttons, MessageBoxImage icon) => Show(null, text, title, buttons, icon);

        /// <param name="yesText">ข้อความปุ่มยืนยัน (ควรเป็นคำกริยา เช่น "ปรับแต่ง") — ค่าเริ่ม "ใช่"</param>
        /// <param name="noText">ข้อความปุ่มยกเลิก — ค่าเริ่ม "ไม่"</param>
        /// <param name="dangerous">ลบถาวร/ทำย้อนไม่ได้ -> ปุ่ม Enter = ยกเลิก (กันกด Enter ผ่าน ๆ แล้วลบ)</param>
        public static MessageBoxResult Show(Window owner, string text, string title, MessageBoxButton buttons, MessageBoxImage icon, string yesText = null, string noText = null, bool dangerous = false)
        {
            var result = buttons == MessageBoxButton.YesNo ? MessageBoxResult.No : MessageBoxResult.OK;
            var w = new Window
            {
                Title = title, SizeToContent = SizeToContent.WidthAndHeight, ResizeMode = ResizeMode.NoResize,
                WindowStartupLocation = owner != null && owner.IsVisible ? WindowStartupLocation.CenterOwner : WindowStartupLocation.CenterScreen,
                FontSize = 14,
                ShowInTaskbar = owner == null, MinWidth = 460, MaxWidth = 680
            };
            Theme.Apply(w);
            if (owner != null && owner.IsVisible) w.Owner = owner;

            string glyph; Brush color;
            switch (icon)
            {
                case MessageBoxImage.Error: glyph = "✕"; color = Theme.High; break;
                case MessageBoxImage.Warning: glyph = "!"; color = Theme.Medium; break;
                case MessageBoxImage.Question: glyph = "?"; color = Theme.Accent; break;
                default: glyph = "i"; color = Theme.Info; break;
            }
            var root = new DockPanel { Margin = new Thickness(24, 22, 24, 18) };
            var btns = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 20, 0, 0) };
            DockPanel.SetDock(btns, Dock.Bottom);
            if (buttons == MessageBoxButton.YesNo)
            {
                var no = new Button { Content = noText ?? "ไม่", MinWidth = 90, Margin = new Thickness(0, 0, 8, 0), IsCancel = true, IsDefault = dangerous };
                var yes = new Button { Content = yesText ?? "ใช่", MinWidth = 90, IsDefault = !dangerous, Style = (Style)Theme.Dict["AccentButton"] };
                w.Loaded += (s, e) => (dangerous ? no : yes).Focus();
                no.Click += (s, e) => { result = MessageBoxResult.No; w.Close(); };
                yes.Click += (s, e) => { result = MessageBoxResult.Yes; w.Close(); };
                btns.Children.Add(no); btns.Children.Add(yes);
            }
            else
            {
                var ok = new Button { Content = "ตกลง", MinWidth = 90, IsDefault = true, IsCancel = true, Style = (Style)Theme.Dict["AccentButton"] };
                ok.Click += (s, e) => { result = MessageBoxResult.OK; w.Close(); };
                btns.Children.Add(ok);
            }
            root.Children.Add(btns);
            var badge = new Border
            {
                Width = 36, Height = 36, CornerRadius = new CornerRadius(18), BorderBrush = color, BorderThickness = new Thickness(2),
                VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 0, 16, 0),
                Child = new TextBlock { Text = glyph, Foreground = color, FontWeight = FontWeights.Bold, FontSize = 18, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center }
            };
            DockPanel.SetDock(badge, Dock.Left);
            root.Children.Add(badge);
            // ข้อความเลือก/คัดลอกได้ (เช่น คำสั่งที่ต้องพิมพ์ในเกม) — TextBox อ่านอย่างเดียว ไม่มีกรอบ
            var body = new TextBox
            {
                Text = text, TextWrapping = TextWrapping.Wrap, IsReadOnly = true, BorderThickness = new Thickness(0), Background = Brushes.Transparent,
                Padding = new Thickness(0), VerticalAlignment = VerticalAlignment.Center, IsTabStop = false, Cursor = System.Windows.Input.Cursors.Arrow,
                Template = PlainText()
            };
            System.Windows.Automation.AutomationProperties.SetName(body, text);
            root.Children.Add(body);
            Glass.Chrome(w, root, title, resizable: false);
            try { w.ShowDialog(); } catch { }
            return result;
        }

        /// <summary>TextBox แบบตัวหนังสือล้วน (ไม่มีกรอบ/พื้น) — ใช้แสดงข้อความที่ให้เลือกคัดลอกได้</summary>
        public static ControlTemplate PlainText()
        {
            var t = new ControlTemplate(typeof(TextBox));
            t.VisualTree = new FrameworkElementFactory(typeof(ScrollViewer)) { Name = "PART_ContentHost" };
            return t;
        }
    }
}
