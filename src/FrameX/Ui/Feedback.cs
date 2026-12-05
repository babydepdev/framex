using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using FrameX.Core;

namespace FrameX.Ui
{
    /// <summary>
    /// แถบ "กำลังทำงาน": ชื่องาน + รายละเอียด (เช่น 3/18 — ปิด Game DVR) + แถบความคืบหน้า + ปุ่ม หยุด (เฉพาะงานที่หยุดกลางทางได้)
    /// </summary>
    public sealed class BusyView : Border
    {
        private readonly TextBlock _msg, _detail;
        private readonly Grid _track;
        private readonly Border _fill, _seg;
        private readonly TranslateTransform _segX = new TranslateTransform();
        private readonly Button _stop;
        private bool _indeterminate;

        public event Action StopClicked;

        public BusyView()
        {
            var dp = new DockPanel();
            _stop = new Button { Content = "หยุด", Padding = new Thickness(16, 6, 16, 6), Margin = new Thickness(12, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, Visibility = Visibility.Collapsed, ToolTip = "หยุดหลังรายการที่กำลังทำอยู่" };
            AutomationProperties.SetName(_stop, "หยุดงานที่กำลังทำ");
            _stop.Click += (s, e) => { _stop.IsEnabled = false; _stop.Content = "กำลังหยุด…"; StopClicked?.Invoke(); };
            DockPanel.SetDock(_stop, Dock.Right); dp.Children.Add(_stop);

            var sp = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            _msg =new TextBlock { FontSize = 13, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis };
            _detail = new TextBlock { FontSize = 12, Foreground = Theme.Muted, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 1, 0, 0) };
            AutomationProperties.SetLiveSetting(_msg, AutomationLiveSetting.Polite);
            sp.Children.Add(_msg); sp.Children.Add(_detail);
            _track = new Grid { Height = 5, Margin = new Thickness(0, 6, 0, 0), ClipToBounds = true };
            _track.Children.Add(new Border { CornerRadius = new CornerRadius(3), Background = new SolidColorBrush(Color.FromArgb(0x30, 255, 255, 255)) });
            var grad = new LinearGradientBrush(Color.FromRgb(0xFF, 0x5A, 0x5A), Color.FromRgb(0xFF, 0x9F, 0x0A), 0);
            _fill = new Border { CornerRadius = new CornerRadius(3), Background = grad, HorizontalAlignment = HorizontalAlignment.Left, Width = 0 };
            _seg = new Border { CornerRadius = new CornerRadius(3), Background = grad, HorizontalAlignment = HorizontalAlignment.Left, Width = 80, RenderTransform = _segX, Visibility = Visibility.Collapsed };
            _track.Children.Add(_fill); _track.Children.Add(_seg);
            _track.SizeChanged += (s, e) => { if (_indeterminate) StartSweep(); };
            sp.Children.Add(_track);
            dp.Children.Add(sp);
            Child = dp;
            AutomationProperties.SetName(this, "สถานะการทำงาน");
        }

        /// <param name="frac">0..1 = รู้ความคืบหน้า, null = ไม่รู้ (แถบวิ่ง)</param>
        public void Set(string msg, string detail, double? frac, bool canStop)
        {
            _msg.Text = msg ?? "กำลังทำงาน…";
            _detail.Text = detail ?? "";
            _detail.Visibility = string.IsNullOrEmpty(detail) ? Visibility.Collapsed : Visibility.Visible;
            if (_stop.Visibility != (canStop ? Visibility.Visible : Visibility.Collapsed))
            {
                _stop.Visibility = canStop ? Visibility.Visible : Visibility.Collapsed;
                _stop.IsEnabled = true; _stop.Content = "หยุด";
            }
            if (frac is double f)
            {
                if (_indeterminate) { _indeterminate = false; _seg.Visibility = Visibility.Collapsed; _segX.BeginAnimation(TranslateTransform.XProperty, null); }
                _fill.Visibility = Visibility.Visible;
                double w = _track.ActualWidth * Math.Max(0, Math.Min(1, f));
                _fill.BeginAnimation(WidthProperty, null);
                _fill.Width = w;
            }
            else if (!_indeterminate)
            {
                _indeterminate = true;
                _fill.Visibility = Visibility.Collapsed;
                _seg.Visibility = Visibility.Visible;
                StartSweep();
            }
            try { (UIElementAutomationPeer.FromElement(_msg) ?? UIElementAutomationPeer.CreatePeerForElement(_msg))?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged); } catch { }
        }

        public void Reset()
        {
            _indeterminate = false;
            _segX.BeginAnimation(TranslateTransform.XProperty, null);
            _seg.Visibility = Visibility.Collapsed;
            _fill.Width = 0;
            _stop.Visibility = Visibility.Collapsed;
        }

        private void StartSweep()
        {
            double w = _track.ActualWidth;
            if (w <= 0) return;
            _seg.Width = Math.Max(40, w * 0.28);
            if (Anim.Reduced) { _segX.BeginAnimation(TranslateTransform.XProperty, null); _segX.X = (w - _seg.Width) / 2; return; }
            // แถบวิ่งซ้ำระหว่างทำงาน — หยุดเมื่อ Reset()/รู้ความคืบหน้า
            _segX.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(-_seg.Width, w, TimeSpan.FromMilliseconds(1300)) { RepeatBehavior = RepeatBehavior.Forever, EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut } });
        }
    }

    /// <summary>
    /// แจ้งเตือนสั้นในหน้าต่าง (แทนการเขียนลง log อย่างเดียว) — หายเองใน 6 วินาที มีปุ่มทำต่อได้ 1 ปุ่ม เช่น "ย้อน"
    /// </summary>
    public sealed class Notice : Border
    {
        private readonly TextBlock _icon, _text;
        private readonly Button _action, _close;
        private readonly DispatcherTimer _timer;
        private Action _act;

        public Notice()
        {
            Visibility = Visibility.Collapsed;
            HorizontalAlignment = HorizontalAlignment.Center;
            VerticalAlignment = VerticalAlignment.Bottom;
            MaxWidth = 640; MinWidth = 280;
            CornerRadius = new CornerRadius(16);
            Background = new SolidColorBrush(Color.FromArgb(0xF4, 0x1E, 0x20, 0x2B));
            BorderBrush = Glass.Rim(0x90, 0x50); BorderThickness = new Thickness(1);
            Padding = new Thickness(14, 10, 8, 10);
            Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 22, ShadowDepth = 6, Direction = 270, Opacity = 0.55 };

            var dp = new DockPanel();
            _close = new Button { Content = "×", Padding = new Thickness(10, 2, 10, 4), Margin = new Thickness(6, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, Background = Brushes.Transparent, BorderBrush = Brushes.Transparent, ToolTip = "ปิด" };
            AutomationProperties.SetName(_close, "ปิดการแจ้งเตือน");
            _close.Click += (s, e) => Hide();
            DockPanel.SetDock(_close, Dock.Right); dp.Children.Add(_close);
            _action = new Button { Padding = new Thickness(14, 5, 14, 5), Margin = new Thickness(10, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, Visibility = Visibility.Collapsed };
            _action.Click += (s, e) => { var a = _act; Hide(); a?.Invoke(); };
            DockPanel.SetDock(_action, Dock.Right); dp.Children.Add(_action);
            _icon = new TextBlock { FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"), FontSize = 15, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0) };
            DockPanel.SetDock(_icon, Dock.Left); dp.Children.Add(_icon);
            _text = new TextBlock { TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center, FontSize = 13 };
            AutomationProperties.SetLiveSetting(_text, AutomationLiveSetting.Assertive);
            dp.Children.Add(_text);
            Child = dp;
            _timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(6) };
            _timer.Tick += (s, e) => { if (!IsMouseOver) Hide(); };
        }

        public void Show(string text, LogLevel lv = LogLevel.OK, string actionText = null, Action action = null, double seconds = 6)
        {
            _text.Text = text;
            switch (lv)
            {
                case LogLevel.ERR: _icon.Text = ""; _icon.Foreground = Theme.High; break;
                case LogLevel.WARN: _icon.Text = ""; _icon.Foreground = Theme.Medium; break;
                case LogLevel.OK: _icon.Text = ""; _icon.Foreground = Theme.Low; break;
                default: _icon.Text = ""; _icon.Foreground = Theme.Info; break;
            }
            _act = action;
            _action.Content = actionText;
            _action.Visibility = actionText != null && action != null ? Visibility.Visible : Visibility.Collapsed;
            if (actionText != null) AutomationProperties.SetName(_action, actionText);
            bool wasVisible = Visibility == Visibility.Visible;
            Visibility = Visibility.Visible;
            if (!wasVisible) Anim.Enter(this, 0, 18, 0, 420);
            _timer.Stop();
            _timer.Interval = TimeSpan.FromSeconds(lv == LogLevel.ERR ? Math.Max(seconds, 10) : seconds);
            _timer.Start();
            try { (UIElementAutomationPeer.FromElement(_text) ?? UIElementAutomationPeer.CreatePeerForElement(_text))?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged); } catch { }
        }

        public void Hide()
        {
            _timer.Stop();
            Visibility = Visibility.Collapsed;
            _act = null;
        }
    }
}
