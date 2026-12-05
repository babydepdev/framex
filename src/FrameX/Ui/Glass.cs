using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Shapes;
using System.Windows.Shell;

namespace FrameX.Ui
{
    /// <summary>
    /// ระบบกระจกแบบ Liquid Glass:
    ///   - ฉากหลังก้อนแสงไล่สี (วาดในโปรแกรม, cache เป็น bitmap)
    ///   - พื้นผิวกระจก: เนื้อใส + ขอบสะท้อนแสง 2 มุม (บนซ้าย/ล่างขวา) + ขอบใน + แสงเงาลอย
    ///   - หน้าต่างไร้ขอบ มุมโค้ง เงาลอย ปุ่ม traffic lights แบบ macOS
    /// </summary>
    public static class Glass
    {
        public const double Radius = 22;

        private static SolidColorBrush S(byte a, byte r, byte g, byte b) { var x = new SolidColorBrush(Color.FromArgb(a, r, g, b)); x.Freeze(); return x; }
        private static Color C(byte a, byte r, byte g, byte b) => Color.FromArgb(a, r, g, b);

        private static LinearGradientBrush Lin(Point a, Point b, params (Color c, double o)[] stops)
        {
            var g = new LinearGradientBrush { StartPoint = a, EndPoint = b };
            foreach (var s in stops) g.GradientStops.Add(new GradientStop(s.c, s.o));
            g.Freeze();
            return g;
        }

        // ---------------------------------------------------------------- brushes
        /// <summary>ขอบกระจกแบบ liquid: สว่างจัดที่มุมบนซ้าย จางตรงกลาง แล้วสว่างอีกครั้งที่มุมล่างขวา</summary>
        public static Brush Rim(byte top = 0xA8, byte bottom = 0x5C) =>
            Lin(new Point(0, 0), new Point(1, 1),
                (C(top, 255, 255, 255), 0), (C((byte)(top / 3), 255, 255, 255), 0.22), (C(0x0C, 255, 255, 255), 0.5),
                (C((byte)(bottom / 3), 255, 255, 255), 0.8), (C(bottom, 255, 255, 255), 1));

        /// <summary>ขอบใน (เส้นที่สอง) ให้ความรู้สึกกระจกหนา</summary>
        private static Brush InnerRim() =>
            Lin(new Point(0, 0), new Point(0, 1), (C(0x24, 255, 255, 255), 0), (C(0x00, 255, 255, 255), 0.35), (C(0x00, 255, 255, 255), 0.75), (C(0x12, 255, 255, 255), 1));

        /// <summary>เนื้อกระจก</summary>
        /// <summary>กระจกโหมดมืดแบบ Apple: สีเทาอมน้ำเงินเข้มโปร่งแสง (ให้ตัวหนังสือขาวอ่านชัดบนฉากหลังสีสด)</summary>
        public static Brush Dark(byte alpha = 0x58) =>
            Lin(new Point(0, 0), new Point(1, 1), (C(alpha, 0x24, 0x26, 0x33), 0), (C((byte)Math.Max(0, alpha - 0x10), 0x12, 0x13, 0x1C), 1));

        public static Brush Fill(byte alpha = 0x16) =>
            Lin(new Point(0, 0), new Point(1, 1), (C((byte)Math.Min(255, alpha + 0x0C), 255, 255, 255), 0), (C(alpha, 255, 255, 255), 0.5), (C((byte)Math.Max(0, alpha - 0x08), 255, 255, 255), 1));

        private static Brush Sheen() =>
            Lin(new Point(0, 0), new Point(0, 1), (C(0x10, 255, 255, 255), 0), (C(0x00, 255, 255, 255), 0.42));

        // ---------------------------------------------------------------- surfaces
        /// <summary>
        /// พื้นผิวกระจกเต็มรูปแบบ (เงาลอย + เนื้อ + ขอบสองชั้น + แสงเงา) — ใช้กับแผงใหญ่ไม่กี่ชิ้น
        /// </summary>
        public static Grid Surface(UIElement child, Thickness margin, Thickness padding, double radius = 24, bool shadow = true, byte fill = 0x16)
        {
            var g = new Grid { Margin = margin };
            if (shadow)
            {
                var sh = new Border
                {
                    CornerRadius = new CornerRadius(radius), Background = S(0x48, 0, 0, 0), Margin = new Thickness(6, 14, 6, -8),
                    Effect = new BlurEffect { Radius = 26, RenderingBias = RenderingBias.Performance }, IsHitTestVisible = false,
                    CacheMode = new BitmapCache()
                };
                g.Children.Add(sh);
            }
            g.Children.Add(new Border { CornerRadius = new CornerRadius(radius), Background = Dark(0x78) });   // ทึบขึ้นให้ตัวหนังสือรองอ่านชัดบนฉากหลังสีสด
            g.Children.Add(new Border { CornerRadius = new CornerRadius(radius), Background = Fill(fill), BorderBrush = Rim(), BorderThickness = new Thickness(1.2) });
            g.Children.Add(new Border { CornerRadius = new CornerRadius(Math.Max(0, radius - 1.5)), Margin = new Thickness(1.5), BorderBrush = InnerRim(), BorderThickness = new Thickness(1), IsHitTestVisible = false });
            g.Children.Add(new Border { CornerRadius = new CornerRadius(radius), Background = Sheen(), IsHitTestVisible = false });
            g.Children.Add(new Border { Padding = padding, Child = child });
            return g;
        }

        /// <summary>การ์ดกระจกแบบเบา (ไม่มีเงา) — ใช้ได้หลายชิ้น</summary>
        public static Border Card(UIElement child, Thickness margin, double radius = 18, byte fill = 0x12)
        {
            return new Border
            {
                Child = child, Margin = margin, CornerRadius = new CornerRadius(radius),
                Background = Dark((byte)Math.Min(255, 0x64 + fill * 2)), BorderBrush = Rim(0x90, 0x50), BorderThickness = new Thickness(1)
            };
        }

        // ---------------------------------------------------------------- wallpaper
        private static Ellipse Blob(Color c, double w, double h, double x, double y, byte alpha = 0xC0)
        {
            var rg = new RadialGradientBrush();
            rg.GradientStops.Add(new GradientStop(Color.FromArgb(alpha, c.R, c.G, c.B), 0));
            rg.GradientStops.Add(new GradientStop(Color.FromArgb((byte)(alpha / 3), c.R, c.G, c.B), 0.5));
            rg.GradientStops.Add(new GradientStop(Color.FromArgb(0, c.R, c.G, c.B), 1));
            rg.Freeze();
            var e = new Ellipse { Width = w, Height = h, Fill = rg };
            Canvas.SetLeft(e, x); Canvas.SetTop(e, y);
            return e;
        }

        private static Path Ribbon(string data, Color a, Color b, double opacity)
        {
            var p = new Path
            {
                Data = Geometry.Parse(data), Opacity = opacity,
                Fill = Lin(new Point(0, 0), new Point(1, 1), (a, 0), (b, 1))
            };
            return p;
        }

        /// <summary>ฉากหลังก้อนแสงไล่สี (ขนาดคงที่ 1600x1000 ยืดเต็มหน้าต่างแบบ UniformToFill)</summary>
        public static UIElement Wallpaper()
        {
            var cv = new Canvas { Width = 1600, Height = 1000, ClipToBounds = true };
            cv.Children.Add(new Rectangle { Width = 1600, Height = 1000, Fill = Lin(new Point(0, 0), new Point(1, 1), (C(255, 0x0B, 0x0D, 0x1F), 0), (C(255, 0x14, 0x0C, 0x24), 0.55), (C(255, 0x08, 0x10, 0x22), 1)) });
            cv.Children.Add(Blob(Color.FromRgb(0xE3, 0x14, 0x1B), 1000, 900, -320, -380, 0xB0));   // แดง (สีแบรนด์ FrameX)
            cv.Children.Add(Blob(Color.FromRgb(0x8E, 0x0A, 0x12), 900, 800, 420, 420, 0xA0));     // แดงเข้ม
            cv.Children.Add(Blob(Color.FromRgb(0x5A, 0x60, 0x6B), 1100, 1000, 900, -200, 0xA0));  // เทาเหล็ก
            cv.Children.Add(Blob(Color.FromRgb(0xC8, 0xCD, 0xD6), 600, 520, 1150, 620, 0x50));    // เงิน
            cv.Children.Add(Blob(Color.FromRgb(0xFF, 0x2A, 0x2A), 700, 600, -120, 560, 0x80));    // แดงสด
            // ริบบิ้นโค้งแบบวอลเปเปอร์ macOS
            var ribbons = new Canvas { Width = 1600, Height = 1000, Effect = new BlurEffect { Radius = 40 } };
            ribbons.Children.Add(Ribbon("M -100,720 C 300,520 620,900 1000,640 S 1500,380 1750,560 L 1750,820 C 1400,700 1100,980 700,960 S 100,860 -100,980 Z", C(0xFF, 0xFF, 0x2A, 0x2A), C(0xFF, 0x7A, 0x00, 0x0A), 0.42));
            ribbons.Children.Add(Ribbon("M -100,260 C 260,120 520,360 860,240 S 1380,40 1750,180 L 1750,300 C 1380,200 1080,420 760,380 S 220,260 -100,400 Z", C(0xFF, 0x5A, 0x8B, 0xFF), C(0xFF, 0x22, 0xD3, 0xEE), 0.35));
            cv.Children.Add(ribbons);
            // หรี่ฉากหลังเล็กน้อย ให้ตัวหนังสือบนกระจกใสอ่านง่าย
            cv.Children.Add(new Rectangle { Width = 1600, Height = 1000, Fill = S(0x88, 0x05, 0x06, 0x10) });
            var vb = new Viewbox { Stretch = Stretch.UniformToFill, Child = cv, IsHitTestVisible = false, CacheMode = new BitmapCache() };
            // ฉากหลังต้องไม่กำหนดขนาดหน้าต่าง (หน้าต่าง SizeToContent เช่นกล่อง confirm จะยืดตามภาพ 1600x1000)
            return new FillOnly { Child = vb, IsHitTestVisible = false, ClipToBounds = true };
        }

        /// <summary>วัดขนาดเป็น 0 (ไม่ดันขนาด parent) แต่จัดวางเต็มพื้นที่ที่ได้รับ</summary>
        private sealed class FillOnly : Decorator
        {
            // วัด child ครั้งเดียวด้วย constraint เดิม (ห้ามวัดสลับค่าระหว่าง measure/arrange — ทำให้ layout วนไม่จบและหน้าจอไม่อัปเดต)
            protected override Size MeasureOverride(Size constraint) { Child?.Measure(constraint); return new Size(0, 0); }
            protected override Size ArrangeOverride(Size arrangeSize) { Child?.Arrange(new Rect(arrangeSize)); return arrangeSize; }
            protected override void OnChildDesiredSizeChanged(UIElement child) { }   // ขนาด child ไม่มีผลต่อ parent
        }

        // ---------------------------------------------------------------- traffic lights
        private static Button Light(Color c, string glyph, string tip, RoutedEventHandler click, bool enabled = true)
        {
            // วงกลมเห็น 14px แต่พื้นที่กด 24px (กดง่ายขึ้นโดยหน้าตาเหมือนเดิม)
            var b = new Button { Width = 24, Height = 24, Margin = new Thickness(0, 0, 0, 0), Cursor = Cursors.Hand, ToolTip = tip, Focusable = false, IsEnabled = enabled };
            System.Windows.Automation.AutomationProperties.SetName(b, tip);
            var fill = S(enabled ? c.A : (byte)0x40, enabled ? c.R : (byte)255, enabled ? c.G : (byte)255, enabled ? c.B : (byte)255);
            var t = new ControlTemplate(typeof(Button));
            var grid = new FrameworkElementFactory(typeof(Grid));
            grid.SetValue(Panel.BackgroundProperty, Brushes.Transparent);
            var el = new FrameworkElementFactory(typeof(Ellipse));
            el.SetValue(FrameworkElement.WidthProperty, 14.0); el.SetValue(FrameworkElement.HeightProperty, 14.0);
            el.SetValue(Shape.FillProperty, fill); el.SetValue(Shape.StrokeProperty, S(0x50, 0, 0, 0)); el.SetValue(Shape.StrokeThicknessProperty, 0.5);
            var tx = new FrameworkElementFactory(typeof(TextBlock));
            tx.Name = "g";
            tx.SetValue(TextBlock.TextProperty, glyph); tx.SetValue(TextBlock.FontSizeProperty, 10.0); tx.SetValue(TextBlock.FontWeightProperty, FontWeights.Bold);
            tx.SetValue(TextBlock.ForegroundProperty, S(0xA0, 0x40, 0x10, 0x00));
            tx.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            tx.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            tx.SetValue(FrameworkElement.MarginProperty, new Thickness(0, -2, 0, 0));
            tx.SetValue(UIElement.VisibilityProperty, Visibility.Hidden);
            grid.AppendChild(el); grid.AppendChild(tx);
            t.VisualTree = grid;
            var hover = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
            hover.Setters.Add(new Setter(UIElement.VisibilityProperty, Visibility.Visible, "g"));
            t.Triggers.Add(hover);
            b.Template = t;
            if (click != null) b.Click += click;
            return b;
        }

        // ---------------------------------------------------------------- window chrome
        /// <summary>
        /// ห่อเนื้อหาด้วยหน้าต่างกระจก — เรียกใน constructor ก่อน Show
        /// overlayTitle = true: เนื้อหาเต็มหน้าต่าง ปุ่ม traffic lights ลอยทับมุมซ้ายบน (แบบ sidebar ของ macOS)
        /// </summary>
        public static void Chrome(Window w, UIElement content, string title, bool resizable, bool overlayTitle = false)
        {
            const double shadowPad = 34;   // พื้นที่โปร่งใสรอบหน้าต่าง ต้องกว้างกว่าเงา ไม่งั้นเงาโดนตัดเป็นขอบเหลี่ยม
            w.WindowStyle = WindowStyle.None;
            w.AllowsTransparency = true;
            w.Background = Brushes.Transparent;
            w.ResizeMode = resizable ? ResizeMode.CanResize : ResizeMode.NoResize;
            WindowChrome.SetWindowChrome(w, new WindowChrome
            {
                CaptionHeight = 0, ResizeBorderThickness = resizable ? new Thickness(shadowPad + 4) : new Thickness(0),
                GlassFrameThickness = new Thickness(0), CornerRadius = new CornerRadius(0), UseAeroCaptionButtons = false
            });
            if (!double.IsNaN(w.Width)) w.Width += shadowPad * 2;
            if (!double.IsNaN(w.Height)) w.Height += shadowPad * 2;

            var outer = new Grid { Margin = new Thickness(shadowPad) };
            // เงาหน้าต่างลอย
            var shadow = new Border
            {
                CornerRadius = new CornerRadius(Radius), Background = S(0x60, 0, 0, 0), Margin = new Thickness(14, 20, 14, -2),
                Effect = new BlurEffect { Radius = 28 }, IsHitTestVisible = false, CacheMode = new BitmapCache()
            };
            outer.Children.Add(shadow);

            var frame = new Border { CornerRadius = new CornerRadius(Radius), ClipToBounds = true, SnapsToDevicePixels = true };
            var clipHost = new Grid();
            frame.SizeChanged += (s, e) =>
            {
                double r = w.WindowState == WindowState.Maximized ? 0 : Radius;
                clipHost.Clip = new RectangleGeometry(new Rect(0, 0, frame.ActualWidth, frame.ActualHeight), r, r);
            };
            clipHost.Children.Add(Wallpaper());

            var bar = new Grid { Height = 44, Background = Brushes.Transparent, VerticalAlignment = VerticalAlignment.Top };
            var lights = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(14, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Left };
            lights.Children.Add(Light(Color.FromRgb(0xFF, 0x5F, 0x57), "×", "ปิด", (s, e) => w.Close()));
            lights.Children.Add(Light(Color.FromRgb(0xFE, 0xBC, 0x2E), "–", "ย่อ", (s, e) => w.WindowState = WindowState.Minimized, w.Owner == null));
            lights.Children.Add(Light(Color.FromRgb(0x28, 0xC8, 0x40), "+", "ขยาย", (s, e) => w.WindowState = w.WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized, resizable));
            if (!string.IsNullOrEmpty(title))
                bar.Children.Add(new TextBlock { Text = title, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Foreground = S(0xB8, 255, 255, 255), FontSize = 13, FontWeight = FontWeights.SemiBold, IsHitTestVisible = false });
            bar.MouseLeftButtonDown += (s, e) =>
            {
                if (e.ClickCount == 2 && resizable) { w.WindowState = w.WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized; return; }
                try { w.DragMove(); } catch { }
            };

            if (overlayTitle)
            {
                clipHost.Children.Add(content);
                bar.HorizontalAlignment = HorizontalAlignment.Left; bar.Width = 104;   // เฉพาะมุมซ้ายบน ไม่บังเนื้อหา
                bar.Children.Add(lights);
                clipHost.Children.Add(bar);
            }
            else
            {
                var dock = new DockPanel();
                bar.Children.Add(lights);
                DockPanel.SetDock(bar, Dock.Top);
                dock.Children.Add(bar);
                dock.Children.Add(content);
                clipHost.Children.Add(dock);
            }
            // ขอบกระจกของหน้าต่าง
            clipHost.Children.Add(new Border { CornerRadius = new CornerRadius(Radius), BorderBrush = Rim(0x70, 0x30), BorderThickness = new Thickness(1), IsHitTestVisible = false });
            frame.Child = clipHost;
            outer.Children.Add(frame);
            // เปิดหน้าต่างแบบขยายเด้งเข้า (spring)
            w.Loaded += (s, e) => Anim.Pop(outer, 0.94, 560);
            w.Content = outer;

            // ลากหน้าต่างจากพื้นที่ว่างได้ด้วย (แบบ unified toolbar ของ macOS)
            w.MouseLeftButtonDown += (s, e) =>
            {
                if (e.Handled || e.ClickCount != 1) return;
                if (e.OriginalSource is FrameworkElement fe && (fe == frame || fe == clipHost || fe.Tag as string == "drag"))
                    try { w.DragMove(); } catch { }
            };

            w.StateChanged += (s, e) =>
            {
                bool max = w.WindowState == WindowState.Maximized;
                // ไร้ขอบตอน maximize จะล้นจอ -> ใช้ margin น้อยลงและตัดมุมโค้ง
                outer.Margin = max ? new Thickness(7) : new Thickness(shadowPad);
                shadow.Visibility = max ? Visibility.Collapsed : Visibility.Visible;
                double r = max ? 0 : Radius;
                frame.CornerRadius = new CornerRadius(r);
                clipHost.Clip = new RectangleGeometry(new Rect(0, 0, frame.ActualWidth, frame.ActualHeight), r, r);
            };
        }

        /// <summary>ไอคอนจากฟอนต์ระบบ (Segoe Fluent Icons บน Win11 / Segoe MDL2 Assets บน Win10)</summary>
        public static TextBlock Icon(string glyph, double size, Brush fg) =>
            new TextBlock { Text = glyph, FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"), FontSize = size, Foreground = fg, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
    }
}
