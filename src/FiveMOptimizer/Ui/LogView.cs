using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using FiveMOptimizer.Core;

namespace FiveMOptimizer.Ui
{
    /// <summary>
    /// log แบบ timeline (แทนข้อความดิบ monospace):
    ///   ===== ... =====  -> การ์ดสรุป (นับ OK/Skipped/Failed เป็นป้ายสี)
    ///   ▶ ชื่อ [id]      -> หัวข้อ tweak
    ///   บรรทัดอื่น        -> ไอคอนระดับ + ข้อความ (path registry ย่อ, "(ตั้งไว้แล้ว)"/"[จำลอง]" เป็นป้าย) + เวลา
    /// เลื่อนตามบรรทัดใหม่อัตโนมัติ ยกเว้นผู้ใช้เลื่อนขึ้นไปอ่านอยู่
    /// </summary>
    public sealed class LogView : DockPanel
    {
        private readonly StackPanel _items = new StackPanel { Margin = new Thickness(10, 6, 12, 10) };
        private readonly ScrollViewer _sv;
        private readonly List<string> _raw = new List<string>();
        private bool _follow = true;
        private const int MaxItems = 1500;

        private static readonly Regex LineRx = new Regex(@"^\[(\d\d:\d\d:\d\d)\] \[(\w+)\s*\] ?(.*)$", RegexOptions.Singleline);
        private static readonly Regex IdRx = new Regex(@"^(.*?)\s*\[([a-z0-9]+\.[a-z0-9]+)\]\s*$");
        private static readonly Regex RegRx = new Regex(@"(HK(?:LM|CU)\\[^=]+?)(?=\s*(?:=|:|->|$))");
        private static readonly Regex CountRx = new Regex(@"(OK|Partial|Skipped|Failed)=(\d+)");
        private static readonly FontFamily Mono = new FontFamily("Cascadia Mono, Consolas");

        public LogView()
        {
            // แถบเครื่องมือ
            var bar = new DockPanel { Margin = new Thickness(14, 2, 14, 0) };
            Button Small(string glyph, string tip, RoutedEventHandler click)
            {
                var b = new Button { Content = Glass.Icon(glyph, 12, Theme.Text), Padding = new Thickness(10, 5, 10, 5), Margin = new Thickness(6, 0, 0, 0), ToolTip = tip };
                System.Windows.Automation.AutomationProperties.SetName(b, tip);
                b.Click += click;
                return b;
            }
            var open = Small("\uE8DA", "เปิดไฟล์ log", (s, e) => { try { Process.Start(new ProcessStartInfo(Fmo.LogFile) { UseShellExecute = true }); } catch { } });
            var clear = Small("\uE74D", "ล้างหน้าจอ (ไฟล์ log ยังอยู่)", (s, e) => Clear());
            var copy = Small("\uE8C8", "คัดลอก log ทั้งหมด", (s, e) => { try { Clipboard.SetText(string.Join(Environment.NewLine, _raw)); } catch { } });
            foreach (var b in new[] { open, clear, copy }) { DockPanel.SetDock(b, Dock.Right); bar.Children.Add(b); }
            bar.Children.Add(new TextBlock { Text = "บันทึกการทำงาน", Foreground = Theme.Muted, FontSize = 12, VerticalAlignment = VerticalAlignment.Center });
            DockPanel.SetDock(bar, Dock.Top);
            Children.Add(bar);

            _sv = new ScrollViewer { Content = _items, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
            _sv.ScrollChanged += (s, e) =>
            {
                // เลื่อนตามอัตโนมัติเฉพาะเมื่ออยู่ล่างสุด (ผู้ใช้เลื่อนขึ้นไปอ่าน = หยุดตาม)
                if (e.ExtentHeightChange == 0) _follow = _sv.VerticalOffset >= _sv.ScrollableHeight - 24;
            };
            var card = Glass.Card(_sv, new Thickness(14, 8, 14, 14), 16, 0x00);
            card.Background = Theme.Inset;
            Children.Add(card);
        }

        public void Clear() { _items.Children.Clear(); _raw.Clear(); _follow = true; }

        public void ScrollToEnd() { _follow = true; _sv.ScrollToEnd(); }

        public void Add(string line, LogLevel lv)
        {
            _raw.Add(line);
            var m = LineRx.Match(line ?? "");
            string time = m.Success ? m.Groups[1].Value : "", msg = m.Success ? m.Groups[3].Value : line;
            UIElement el;
            if (msg.TrimStart().StartsWith("=====")) el = Banner(msg.Trim().Trim('=').Trim(), time);   // หัว/สรุปงาน (สรุปถูกบันทึกเป็น OK/WARN)
            else if (lv == LogLevel.HEAD && msg.TrimStart().StartsWith("▶")) el = Section(msg.TrimStart().TrimStart('▶').Trim(), time);
            else el = Entry(msg, lv, time);
            _items.Children.Add(el);
            while (_items.Children.Count > MaxItems) _items.Children.RemoveAt(0);
            while (_raw.Count > MaxItems * 2) _raw.RemoveAt(0);
        }

        /// <summary>เรียกหลังเพิ่มหลายบรรทัด (ครั้งเดียวต่อรอบ) — เลื่อนลงถ้ากำลังตามอยู่</summary>
        public void Flushed() { if (_follow) _sv.ScrollToEnd(); }

        // ---------------------------------------------------------------- renderers
        private static TextBlock Time(string t) =>
            new TextBlock { Text = t.Length >= 5 ? t.Substring(0, 5) : t, FontFamily = Mono, FontSize = 10.5, Foreground = new SolidColorBrush(Color.FromArgb(0x80, 255, 255, 255)), VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 2, 0, 0), ToolTip = t };

        private static Border Chip(string text, SolidColorBrush fg, double size = 10.5)
        {
            var c = fg.Color;
            return new Border
            {
                CornerRadius = new CornerRadius(7), Padding = new Thickness(6, 0, 6, 1), Margin = new Thickness(6, 0, 0, -2),
                Background = new SolidColorBrush(Color.FromArgb(0x2C, c.R, c.G, c.B)),
                Child = new TextBlock { Text = text, FontSize = size, Foreground = fg }
            };
        }

        private UIElement Banner(string text, string time)
        {
            var sp = new StackPanel();
            var counts = CountRx.Matches(text).Cast<Match>().ToList();
            bool done = counts.Count > 0;
            string title = done ? Regex.Replace(text, @"(OK|Partial|Skipped|Failed)=\d+,?\s*", "").Trim().TrimEnd(':').Trim() : text;
            var head = new DockPanel();
            var t = Time(time); DockPanel.SetDock(t, Dock.Right); head.Children.Add(t);
            head.Children.Add(new TextBlock { Text = title, FontWeight = FontWeights.SemiBold, FontSize = 13, TextWrapping = TextWrapping.Wrap, Foreground = Theme.Text });
            sp.Children.Add(head);
            if (done)
            {
                var row = new WrapPanel { Margin = new Thickness(-6, 6, 0, 0) };
                foreach (var c in counts)
                {
                    string k = c.Groups[1].Value; string n = c.Groups[2].Value;
                    var b = k == "OK" ? Theme.Low : k == "Failed" ? Theme.High : k == "Partial" ? Theme.Medium : Theme.Muted;
                    string th = k == "OK" ? "สำเร็จ" : k == "Failed" ? "ล้มเหลว" : k == "Partial" ? "บางส่วน" : "ข้าม";
                    row.Children.Add(Chip($"{th} {n}", b, 11.5));
                }
                sp.Children.Add(row);
            }
            var accent = done && counts.Any(c => c.Groups[1].Value == "Failed") ? Theme.High : done ? Theme.Low : Theme.Accent;
            return new Border
            {
                Child = sp, Margin = new Thickness(0, 10, 0, 8), Padding = new Thickness(12, 9, 12, 10), CornerRadius = new CornerRadius(12),
                Background = new SolidColorBrush(Color.FromArgb(0x20, accent.Color.R, accent.Color.G, accent.Color.B)),
                BorderBrush = new SolidColorBrush(Color.FromArgb(0x60, accent.Color.R, accent.Color.G, accent.Color.B)), BorderThickness = new Thickness(1)
            };
        }

        private UIElement Section(string text, string time)
        {
            var g = new DockPanel { Margin = new Thickness(0, 10, 0, 3) };
            var t = Time(time); DockPanel.SetDock(t, Dock.Right); g.Children.Add(t);
            var dot = new Border { Width = 6, Height = 6, CornerRadius = new CornerRadius(3), Background = Theme.Accent, Margin = new Thickness(2, 7, 9, 0), VerticalAlignment = VerticalAlignment.Top };
            DockPanel.SetDock(dot, Dock.Left); g.Children.Add(dot);
            var tb = new TextBlock { FontWeight = FontWeights.SemiBold, FontSize = 13, TextWrapping = TextWrapping.Wrap, Foreground = Theme.Text };
            var m = IdRx.Match(text);
            tb.Inlines.Add(new Run(m.Success ? m.Groups[1].Value : text));
            if (m.Success) tb.Inlines.Add(new InlineUIContainer(Chip(m.Groups[2].Value, Theme.Muted)) { BaselineAlignment = BaselineAlignment.Center });
            g.Children.Add(tb);
            return g;
        }

        private UIElement Entry(string msg, LogLevel lv, string time)
        {
            bool sub = msg.StartsWith("  ");
            string text = msg.Trim();
            string glyph; SolidColorBrush color;
            switch (lv)
            {
                case LogLevel.OK: glyph = "\uE73E"; color = Theme.Low; break;
                case LogLevel.WARN: glyph = "\uE7BA"; color = Theme.Medium; break;
                case LogLevel.ERR: glyph = "\uE711"; color = Theme.High; break;
                case LogLevel.DRY: glyph = "\uE7B3"; color = Theme.Dry; break;
                default: glyph = "\uE915"; color = Theme.Muted; break;   // จุดเล็ก
            }
            var g = new Grid { Margin = new Thickness(sub ? 15 : 0, 1, 0, 1) };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(18) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var ic = Glass.Icon(glyph, lv == LogLevel.INFO ? 6 : 11, color);
            ic.VerticalAlignment = VerticalAlignment.Top; ic.Margin = new Thickness(0, lv == LogLevel.INFO ? 6 : 3, 0, 0);
            Grid.SetColumn(ic, 0); g.Children.Add(ic);

            bool already = text.Contains("(ตั้งไว้แล้ว)"); text = text.Replace("(ตั้งไว้แล้ว)", "").TrimEnd();
            bool dry = text.StartsWith("[จำลอง]"); if (dry) text = text.Substring(7).Trim();
            string full = text;
            text = RegRx.Replace(text, mm => ShortPath(mm.Groups[1].Value));
            var tb = new TextBlock
            {
                TextWrapping = TextWrapping.Wrap, FontSize = 12, LineHeight = 17,
                Foreground = lv == LogLevel.INFO ? new SolidColorBrush(Color.FromArgb(0xD8, 255, 255, 255)) : color
            };
            if (dry) tb.Inlines.Add(new InlineUIContainer(Chip("จำลอง", Theme.Dry)) { BaselineAlignment = BaselineAlignment.Center });
            if (dry) tb.Inlines.Add(new Run(" "));
            tb.Inlines.Add(new Run(text));
            if (already) tb.Inlines.Add(new InlineUIContainer(Chip("ตั้งไว้แล้ว", Theme.Muted)) { BaselineAlignment = BaselineAlignment.Center });
            if (full != text) tb.ToolTip = new TextBlock { Text = full, TextWrapping = TextWrapping.Wrap, MaxWidth = 560 };
            Grid.SetColumn(tb, 1); g.Children.Add(tb);
            if (!sub) { var t = Time(time); t.Margin = new Thickness(8, 2, 0, 0); Grid.SetColumn(t, 2); g.Children.Add(t); }
            return g;
        }

        /// <summary>HKLM\SYSTEM\...\Memory Management\FeatureSettingsOverride -> HKLM\…\Memory Management\FeatureSettingsOverride</summary>
        private static string ShortPath(string p)
        {
            var parts = p.TrimEnd().Split('\\');
            if (parts.Length <= 3) return p.TrimEnd();
            return parts[0] + "\\…\\" + parts[parts.Length - 2] + "\\" + parts[parts.Length - 1];
        }
    }
}
