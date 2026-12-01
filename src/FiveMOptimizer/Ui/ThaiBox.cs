using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using FiveMOptimizer.Core;

namespace FiveMOptimizer.Ui
{
    /// <summary>กล่องข้อความภาษาไทย (แทน MessageBox ของ Windows ที่ปุ่ม Yes/No/OK เป็นภาษาของระบบ)</summary>
    public static class ThaiBox
    {
        public static MessageBoxResult Show(string text, string title, MessageBoxButton buttons, MessageBoxImage icon) => Show(null, text, title, buttons, icon);

        /// <param name="yesText">ข้อความปุ่มยืนยัน (ควรเป็นคำกริยา เช่น "ปรับแต่ง") — ค่าเริ่ม "ใช่"</param>
        /// <param name="noText">ข้อความปุ่มยกเลิก — ค่าเริ่ม "ไม่"</param>
        public static MessageBoxResult Show(Window owner, string text, string title, MessageBoxButton buttons, MessageBoxImage icon, string yesText = null, string noText = null)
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
                var no = new Button { Content = noText ?? "ไม่", MinWidth = 90, Margin = new Thickness(0, 0, 8, 0), IsCancel = true };
                var yes = new Button { Content = yesText ?? "ใช่", MinWidth = 90, IsDefault = true, Style = (Style)Theme.Dict["AccentButton"] };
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
            root.Children.Add(new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, LineHeight = 22, VerticalAlignment = VerticalAlignment.Center });
            Glass.Chrome(w, root, title, resizable: false);
            try { w.ShowDialog(); } catch { }
            return result;
        }
    }
}
