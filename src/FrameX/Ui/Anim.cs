using System;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace FrameX.Ui
{
    /// <summary>spring แบบ iOS: เข้าเร็ว เด้งเกินเล็กน้อย (~4%) แล้วนิ่ง</summary>
    public sealed class SpringEase : IEasingFunction
    {
        public double Damping = 8, Frequency = 8;
        public double Ease(double t)
        {
            if (t <= 0) return 0;
            if (t >= 1) return 1;
            return 1 - Math.Exp(-Damping * t) * Math.Cos(Frequency * t);
        }
    }

    /// <summary>animation ที่ใช้ซ้ำ (ทุกตัวจบเอง ไม่มีวนไม่รู้จบ)</summary>
    public static class Anim
    {
        public static readonly IEasingFunction Spring = new SpringEase();
        public static readonly IEasingFunction Out = new CubicEase { EasingMode = EasingMode.EaseOut };

        /// <summary>ผู้ใช้ปิด "ภาพเคลื่อนไหวใน Windows" (Settings > Accessibility > Visual effects) -> แสดงผลทันที ไม่ไหล/เด้ง</summary>
        public static bool Reduced
        {
            get { try { return !SystemParameters.ClientAreaAnimation; } catch { return false; } }
        }

        private static DoubleAnimation A(double? from, double to, double ms, IEasingFunction ease, double delayMs = 0) =>
            new DoubleAnimation { From = from, To = to, Duration = TimeSpan.FromMilliseconds(ms), EasingFunction = ease, BeginTime = TimeSpan.FromMilliseconds(delayMs) };

        private static TranslateTransform Translate(UIElement el)
        {
            if (el.RenderTransform is TranslateTransform t && !t.IsFrozen) return t;
            var nt = new TranslateTransform();
            el.RenderTransform = nt;
            return nt;
        }

        /// <summary>ไหลเข้าจากด้านล่าง + fade (ใช้กับแถวรายการแบบไล่ทีละแถว)</summary>
        public static void Enter(UIElement el, double delayMs = 0, double dy = 16, double dx = 0, double ms = 520)
        {
            var t = Translate(el);
            if (Reduced)
            {
                el.BeginAnimation(UIElement.OpacityProperty, null); el.Opacity = 1;
                t.BeginAnimation(TranslateTransform.XProperty, null); t.BeginAnimation(TranslateTransform.YProperty, null); t.X = 0; t.Y = 0;
                return;
            }
            el.Opacity = 0;
            var fade = A(0, 1, ms * 0.6, Out, delayMs);
            // จบแล้วคืนค่าจริง (Opacity=1, เลื่อน=0) และถอด animation ออก
            // ไม่งั้นถ้ามีโค้ดล้าง animation ทีหลัง ค่าจริงยังเป็น 0 -> แถวล่องหนแต่ยังกินที่
            fade.Completed += (s, e) => { el.BeginAnimation(UIElement.OpacityProperty, null); el.Opacity = 1; };
            el.BeginAnimation(UIElement.OpacityProperty, fade);
            if (dy != 0) { var ay = A(dy, 0, ms, Spring, delayMs); ay.Completed += (s, e) => { t.BeginAnimation(TranslateTransform.YProperty, null); t.Y = 0; }; t.BeginAnimation(TranslateTransform.YProperty, ay); }
            if (dx != 0) { var ax = A(dx, 0, ms, Spring, delayMs); ax.Completed += (s, e) => { t.BeginAnimation(TranslateTransform.XProperty, null); t.X = 0; }; t.BeginAnimation(TranslateTransform.XProperty, ax); }
        }

        /// <summary>ขยายเด้งเข้า (หน้าต่าง/dialog แบบ alert ของ iOS)</summary>
        public static void Pop(FrameworkElement el, double from = 0.9, double ms = 520)
        {
            el.RenderTransformOrigin = new Point(0.5, 0.5);
            if (Reduced) { el.Opacity = 1; return; }
            var s = new ScaleTransform(from, from);
            el.RenderTransform = s;
            el.Opacity = 0;
            el.BeginAnimation(UIElement.OpacityProperty, A(0, 1, ms * 0.45, Out));
            s.BeginAnimation(ScaleTransform.ScaleXProperty, A(from, 1, ms, Spring));
            s.BeginAnimation(ScaleTransform.ScaleYProperty, A(from, 1, ms, Spring));
        }

        public static void Fade(UIElement el, double to, double ms = 220) =>
            el.BeginAnimation(UIElement.OpacityProperty, A(null, to, ms, Out));

        /// <summary>กว้างแบบ spring (แถบความคืบหน้า)</summary>
        public static void Width(FrameworkElement el, double to, double ms = 700)
        {
            double from = double.IsNaN(el.Width) ? 0 : el.ActualWidth;
            if (Reduced) { el.BeginAnimation(FrameworkElement.WidthProperty, null); el.Width = Math.Max(0, to); return; }
            el.BeginAnimation(FrameworkElement.WidthProperty, A(from, Math.Max(0, to), ms, Spring));
        }

        /// <summary>ตัวเลขนับขึ้น/ลง (เหมือนตัวเลขใน widget ของ iOS)</summary>
        public static void Count(TextBlock tb, int to, Func<int, string> format, double ms = 650)
        {
            int from = tb.Tag is int prev ? prev : 0;
            tb.Tag = to;
            if (from == to || Reduced) { tb.Text = format(to); return; }
            // นับด้วยเฟรมของ WPF (CompositionTarget.Rendering) จนครบเวลาแล้วหยุดเอง
            var start = DateTime.UtcNow;
            EventHandler tick = null;
            tick = (s, e) =>
            {
                if (!(tb.Tag is int cur) || cur != to) { CompositionTarget.Rendering -= tick; return; }   // มีการนับรอบใหม่ทับ
                double p = Math.Min(1, (DateTime.UtcNow - start).TotalMilliseconds / ms);
                tb.Text = format((int)Math.Round(from + (to - from) * Out.Ease(p)));
                if (p >= 1) CompositionTarget.Rendering -= tick;
            };
            tb.Text = format(from);
            CompositionTarget.Rendering += tick;
        }
    }
}
