using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using FrameX.Tweaks;

namespace FrameX.Ui
{
    /// <summary>ประวัติ FPS จากการเล่นจริง: กราฟ FPS เฉลี่ย / 1% low ทุกครั้งที่เล่น + เส้นบอกจุดที่เปลี่ยน driver / ชุด tweak + ผลวิเคราะห์</summary>
    public sealed class FpsHistoryWindow : Window
    {
        private readonly List<FpsHistory.Point> _pts;
        private readonly Canvas _chart = new Canvas { Height = 220, ClipToBounds = true };

        public FpsHistoryWindow(Window owner, List<FpsHistory.Point> pts, List<Finding> findings, List<Finding> stutter)
        {
            _pts = pts;
            Dlg.Setup(this, owner, "ประวัติ FPS", 980, 780);
            ShowInTaskbar = true;
            var dp = new DockPanel { Margin = new Thickness(18) };
            var close = new Button { Content = "ปิด", HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 12, 0, 0) };
            close.Click += (s, e) => Close();
            DockPanel.SetDock(close, Dock.Bottom); dp.Children.Add(close);
            var head = Dlg.Header("ประวัติ FPS จากการเล่นจริง", "Auto mode วัด FPS ทุกครั้งที่เล่นเกิน 3 นาที (PresentMon) — เทียบแยกเซิร์ฟเวอร์, ก่อน/หลังเปลี่ยน driver การ์ดจอ, ก่อน/หลังเปลี่ยนชุด tweak และหาว่าอะไรทำให้กระตุก");
            DockPanel.SetDock(head, Dock.Top); dp.Children.Add(head);

            var body = new StackPanel();
            if (pts.Count >= 2)
            {
                var chartBox = new StackPanel();
                var legend = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 8) };
                void Key(string text, Brush b, bool dashed = false)
                {
                    legend.Children.Add(new Line { X1 = 0, Y1 = 7, X2 = 18, Y2 = 7, Stroke = b, StrokeThickness = 2.5, StrokeDashArray = dashed ? new DoubleCollection { 3, 2 } : null, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0) });
                    legend.Children.Add(new TextBlock { Text = text, Foreground = Theme.Muted, FontSize = 12, Margin = new Thickness(0, 0, 18, 0) });
                }
                Key("FPS เฉลี่ย", Theme.Info); Key("1% low", Theme.Medium); Key("เปลี่ยน driver", Theme.Accent, true); Key("เปลี่ยนชุด tweak", TweakLine, true);
                chartBox.Children.Add(legend);
                chartBox.Children.Add(_chart);
                chartBox.Children.Add(new TextBlock { Text = "ชี้ที่จุดเพื่อดูรายละเอียดแต่ละครั้ง · ตาราง 10 ครั้งล่าสุดอยู่ด้านล่าง", Foreground = Theme.Muted, FontSize = 12, Margin = new Thickness(0, 6, 0, 0) });
                System.Windows.Automation.AutomationProperties.SetName(_chart, "กราฟ FPS เฉลี่ยและ 1% low ของการเล่นแต่ละครั้ง");
                _chart.SizeChanged += (s, e) => Draw();
                var card = Glass.Card(chartBox, new Thickness(0, 0, 0, 12), 16, 0x0C);
                card.Padding = new Thickness(14, 12, 14, 12);
                body.Children.Add(card);
            }
            foreach (var f in findings) body.Children.Add(FindingsWindow.Row(f));
            if (pts.Count > 0) body.Children.Add(Recent(pts));
            if (stutter != null && stutter.Count > 0)
            {
                body.Children.Add(new TextBlock { Text = "ทำไมเกมสะดุด (จากการเล่นชุดเดียวกัน)", FontWeight = FontWeights.SemiBold, Foreground = Theme.Accent, Margin = new Thickness(0, 10, 0, 8) });
                foreach (var f in stutter) body.Children.Add(FindingsWindow.Row(f));
            }
            dp.Children.Add(new ScrollViewer { Content = body, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
            Glass.Chrome(this, dp, Title, resizable: true);
        }

        /// <summary>เส้นเปลี่ยนชุด tweak: ขาวจาง (เดิมสีเทาจางเกินมองไม่เห็นบนพื้นมืด)</summary>
        private static readonly Brush TweakLine = new SolidColorBrush(Color.FromArgb(0xC0, 0xE6, 0xE6, 0xF0));

        /// <summary>ตาราง 10 ครั้งล่าสุด — อ่านค่าได้โดยไม่ต้องชี้เมาส์ที่จุด (คีย์บอร์ด/screen reader อ่านได้)</summary>
        private static UIElement Recent(List<FpsHistory.Point> pts)
        {
            var g = new Grid();
            foreach (var w in new[] { 120.0, -1, 80, 80, 70, 90 })
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = w < 0 ? new GridLength(1, GridUnitType.Star) : new GridLength(w) });
            int row = 0;
            void Cell(string text, int col, bool head, Brush fg = null, TextAlignment al = TextAlignment.Left)
            {
                var t = new TextBlock { Text = text, FontSize = head ? 12 : 13, Foreground = fg ?? (head ? Theme.Muted : Theme.Text), FontWeight = head ? FontWeights.SemiBold : FontWeights.Normal, TextAlignment = al, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 3, 8, 3) };
                Grid.SetRow(t, row); Grid.SetColumn(t, col); g.Children.Add(t);
            }
            g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            Cell("เมื่อ", 0, true); Cell("เซิร์ฟเวอร์", 1, true); Cell("FPS เฉลี่ย", 2, true, null, TextAlignment.Right); Cell("1% low", 3, true, null, TextAlignment.Right); Cell("นาที", 4, true, null, TextAlignment.Right); Cell("กระตุก/นาที", 5, true, null, TextAlignment.Right);
            foreach (var p in pts.Skip(Math.Max(0, pts.Count - 10)).Reverse())
            {
                row++; g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                Cell(p.Time.ToString("d MMM HH:mm", CultureInfo.CurrentCulture), 0, false, Theme.Muted);
                Cell(string.IsNullOrEmpty(p.Label) ? "ไม่ทราบเซิร์ฟเวอร์" : p.Label, 1, false);
                Cell(p.Avg.ToString("0", CultureInfo.InvariantCulture), 2, false, Theme.Info, TextAlignment.Right);
                Cell(p.Low1.ToString("0", CultureInfo.InvariantCulture), 3, false, Theme.Medium, TextAlignment.Right);
                Cell(p.Minutes.ToString("0", CultureInfo.InvariantCulture), 4, false, null, TextAlignment.Right);
                Cell(p.HitchPerMin >= 0 ? p.HitchPerMin.ToString("0.0", CultureInfo.InvariantCulture) : "-", 5, false, null, TextAlignment.Right);
            }
            var sp = new StackPanel();
            sp.Children.Add(new TextBlock { Text = "10 ครั้งล่าสุด", FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 6) });
            sp.Children.Add(g);
            var c = Glass.Card(sp, new Thickness(0, 4, 0, 8), 16, 0x0C); c.Padding = new Thickness(14, 12, 14, 10);
            return c;
        }

        private void Draw()
        {
            _chart.Children.Clear();
            double w = _chart.ActualWidth, h = _chart.ActualHeight;
            if (w < 50 || h < 50 || _pts.Count < 2) return;
            const double left = 40, bottom = 22, top = 8, right = 10;
            double max = Math.Max(30, _pts.Max(p => p.Avg)) * 1.1;
            double X(int i) => left + (w - left - right) * i / (_pts.Count - 1);
            double Y(double v) => top + (h - top - bottom) * (1 - Math.Min(v, max) / max);
            var grid = new SolidColorBrush(Color.FromArgb(0x24, 255, 255, 255));
            foreach (double v in new[] { 0, max / 3, max * 2 / 3 }.Select(x => Math.Round(x / 10) * 10).Distinct())
            {
                _chart.Children.Add(new Line { X1 = left, X2 = w - right, Y1 = Y(v), Y2 = Y(v), Stroke = grid, StrokeThickness = 1 });
                var t = new TextBlock { Text = v.ToString("0", CultureInfo.InvariantCulture), Foreground = Theme.Muted, FontSize = 12 };
                Canvas.SetLeft(t, 0); Canvas.SetTop(t, Y(v) - 8); _chart.Children.Add(t);
            }
            // หน่วยของแกนตั้ง
            var unit = new TextBlock { Text = "FPS", Foreground = Theme.Muted, FontSize = 12, FontWeight = FontWeights.SemiBold };
            Canvas.SetLeft(unit, 0); Canvas.SetTop(unit, 0); _chart.Children.Add(unit);
            // เส้นแนวตั้ง: จุดที่เปลี่ยน driver (แดง) / ชุด tweak (ขาวจาง)
            for (int i = 1; i < _pts.Count; i++)
            {
                bool drv = _pts[i].Driver != "" && _pts[i - 1].Driver != "" && _pts[i].Driver != _pts[i - 1].Driver;
                bool tw = _pts[i].TweakSig != null && _pts[i - 1].TweakSig != null && _pts[i].TweakSig != _pts[i - 1].TweakSig;
                if (!drv && !tw) continue;
                double x = (X(i) + X(i - 1)) / 2;
                _chart.Children.Add(new Line { X1 = x, X2 = x, Y1 = top, Y2 = h - bottom, Stroke = drv ? Theme.Accent : TweakLine, StrokeThickness = 1.8, StrokeDashArray = new DoubleCollection { 3, 2 } });
            }
            void Series(Func<FpsHistory.Point, double> f, Brush b)
            {
                var pl = new Polyline { Stroke = b, StrokeThickness = 2.2, StrokeLineJoin = PenLineJoin.Round };
                for (int i = 0; i < _pts.Count; i++) pl.Points.Add(new Point(X(i), Y(f(_pts[i]))));
                _chart.Children.Add(pl);
                for (int i = 0; i < _pts.Count; i++)
                {
                    var p = _pts[i];
                    var dot = new Ellipse { Width = 10, Height = 10, Fill = b, Stroke = new SolidColorBrush(Color.FromArgb(0x90, 0, 0, 0)), StrokeThickness = 1, ToolTip = $"{p.Time:d MMM HH:mm} · {(string.IsNullOrEmpty(p.Label) ? "ไม่ทราบเซิร์ฟเวอร์" : p.Label)}\nFPS เฉลี่ย {p.Avg:0} · 1% low {p.Low1:0} · {p.Minutes:0} นาที" + (p.HitchPerMin >= 0 ? $"\nกระตุก {p.HitchPerMin:0.0} ครั้ง/นาที" : "") };
                    Canvas.SetLeft(dot, X(i) - 5); Canvas.SetTop(dot, Y(f(p)) - 5); ToolTipService.SetInitialShowDelay(dot, 100);
                    _chart.Children.Add(dot);
                }
            }
            Series(p => p.Low1, Theme.Medium);
            Series(p => p.Avg, Theme.Info);
            // วันที่ใต้กราฟ (หัว/ท้าย/กลาง)
            foreach (int i in new[] { 0, _pts.Count / 2, _pts.Count - 1 }.Distinct())
            {
                var t = new TextBlock { Text = _pts[i].Time.ToString("d MMM", CultureInfo.CurrentCulture), Foreground = Theme.Muted, FontSize = 12 };
                t.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                Canvas.SetLeft(t, Math.Max(left, Math.Min(w - right - t.DesiredSize.Width, X(i) - t.DesiredSize.Width / 2))); Canvas.SetTop(t, h - bottom + 4);
                _chart.Children.Add(t);
            }
        }
    }
}
