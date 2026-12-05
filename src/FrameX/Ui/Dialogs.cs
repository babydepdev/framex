using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using FrameX.Core;
using FrameX.Tweaks;

namespace FrameX.Ui
{
    internal static class Dlg
    {
        public static void Setup(Window w, Window owner, string title, double width, double height)
        {
            Theme.Apply(w);
            w.Owner = owner; w.Title = title; w.Width = width; w.Height = height;
            w.WindowStartupLocation = WindowStartupLocation.CenterOwner;
            w.FontSize = 13;
            w.ShowInTaskbar = false;
        }

        /// <summary>หัวข้อใหญ่ + คำอธิบายรองแบบ macOS</summary>
        public static UIElement Header(string title, string sub)
        {
            var sp = new StackPanel { Margin = new Thickness(4, 0, 4, 14) };
            sp.Children.Add(new TextBlock { Text = title, FontFamily = Theme.Font, FontSize = 24, FontWeight = FontWeights.SemiBold });
            if (!string.IsNullOrEmpty(sub)) sp.Children.Add(new TextBlock { Text = sub, Foreground = Theme.Muted, FontSize = 12.5, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 3, 0, 0) });
            return sp;
        }

        public static Border Pill(string text, Brush fg)
        {
            var c = ((SolidColorBrush)fg).Color;
            return new Border
            {
                CornerRadius = new CornerRadius(10), Padding = new Thickness(9, 2, 9, 3), VerticalAlignment = VerticalAlignment.Top,
                Background = new SolidColorBrush(Color.FromArgb(0x30, c.R, c.G, c.B)),
                Child = new TextBlock { Text = text, Foreground = fg, FontSize = 12, FontWeight = FontWeights.SemiBold }
            };
        }
    }

    /// <summary>ผลตรวจเครื่อง + ปุ่ม 'ใช้ tweak ที่แนะนำ'</summary>
    public sealed class DiagWindow : Window
    {
        public DiagWindow(Window owner, List<Finding> findings, List<string> notes)
        {
            Dlg.Setup(this, owner, "ตรวจเครื่อง", 900, 700);
            var dp = new DockPanel { Margin = new Thickness(22, 4, 22, 20) };
            int bad = findings.Count(f => f.Level == "BAD"), warn = findings.Count(f => f.Level == "WARN");
            var head = Dlg.Header("ผลตรวจเครื่อง", bad + warn == 0 ? "ไม่พบปัญหาที่ต้องแก้" : $"ควรแก้ {bad} · ควรดู {warn} รายการ");
            DockPanel.SetDock(head, Dock.Top); dp.Children.Add(head);

            var btns = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 14, 0, 0) };
            var close = new Button { Content = "ปิด", Margin = new Thickness(0, 0, 8, 0), MinWidth = 90, IsCancel = true };
            var use = new Button { Content = "ติ๊กชุดที่แนะนำ", Style = (Style)Theme.Dict["AccentButton"], ToolTip = "ติ๊กรายการที่เหมาะกับเครื่องนี้ให้ — ยังไม่แก้เครื่อง จนกว่าจะกด ใช้ชุด" };
            close.Click += (s, e) => { DialogResult = false; };
            use.Click += (s, e) => { DialogResult = true; };
            btns.Children.Add(close); btns.Children.Add(use);
            DockPanel.SetDock(btns, Dock.Bottom); dp.Children.Add(btns);

            var sp = new StackPanel { Margin = new Thickness(0, 0, 6, 0) };
            var order = new Dictionary<string, int> { ["BAD"] = 0, ["WARN"] = 1, ["INFO"] = 2, ["OK"] = 3 };
            foreach (var f in findings.OrderBy(x => order.TryGetValue(x.Level, out var o) ? o : 9))
            {
                SolidColorBrush c = f.Level == "OK" ? Theme.Low : f.Level == "INFO" ? Theme.Info : f.Level == "WARN" ? Theme.Medium : Theme.High;
                string label = f.Level == "OK" ? "ปกติ" : f.Level == "INFO" ? "ข้อมูล" : f.Level == "WARN" ? "ควรดู" : "ควรแก้";
                var g = new Grid();
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(76) });
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                var pill = Dlg.Pill(label, c); pill.HorizontalAlignment = HorizontalAlignment.Left;
                Grid.SetColumn(pill, 0); g.Children.Add(pill);
                var msg = new StackPanel();
                msg.Children.Add(new TextBlock { Text = f.Area, Foreground = Theme.Muted, FontSize = 12 });
                msg.Children.Add(new TextBlock { Text = f.Message, TextWrapping = TextWrapping.Wrap, FontSize = 13.5, Margin = new Thickness(0, 1, 0, 0) });
                if (f.Fix != "") msg.Children.Add(new TextBlock { Text = "→ " + f.Fix, Foreground = Theme.Muted, TextWrapping = TextWrapping.Wrap, FontSize = 12, Margin = new Thickness(0, 4, 0, 0) });
                Grid.SetColumn(msg, 1); g.Children.Add(msg);
                var card = Glass.Card(g, new Thickness(0, 0, 0, 8), 16, 0x0C); card.Padding = new Thickness(14, 11, 14, 11);
                sp.Children.Add(card);
            }
            if (notes.Count > 0)
            {
                var ns = new StackPanel();
                ns.Children.Add(new TextBlock { Text = "แนะนำตามสเป็ก (ปรับจากชุด สมดุล)", FontWeight = FontWeights.SemiBold, Foreground = Theme.Accent, Margin = new Thickness(0, 0, 0, 6) });
                foreach (var n in notes)
                    ns.Children.Add(new TextBlock { Text = n.Trim(), TextWrapping = TextWrapping.Wrap, Foreground = n.StartsWith("+") ? Theme.Low : n.StartsWith("-") ? Theme.Medium : Theme.Muted, Margin = new Thickness(0, 0, 0, 3) });
                var nc = Glass.Card(ns, new Thickness(0, 6, 0, 0), 16, 0x0C); nc.Padding = new Thickness(14, 12, 14, 12);
                sp.Children.Add(nc);
            }
            dp.Children.Add(new ScrollViewer { Content = sp, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
            Glass.Chrome(this, dp, null, resizable: true);
        }
    }

    /// <summary>จัดการ startup apps ทีละตัว (StartupApproved — กลไกเดียวกับ Task Manager)</summary>
    public sealed class StartupWindow : Window
    {
        private readonly StackPanel _sp = new StackPanel { Margin = new Thickness(0, 0, 6, 0) };

        public StartupWindow(Window owner)
        {
            Dlg.Setup(this, owner, "Startup apps", 780, 620);
            var dp = new DockPanel { Margin = new Thickness(22, 4, 22, 20) };
            var head = Dlg.Header("โปรแกรมเปิดพร้อม Windows", "เปิดสวิตช์ = ให้เปิดพร้อม Windows · ทุกการเปลี่ยนแปลงถูก backup (ย้อนได้ที่รายการ sys.startup)");
            DockPanel.SetDock(head, Dock.Top); dp.Children.Add(head);
            var close = new Button { Content = "ปิด", HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 14, 0, 0), MinWidth = 90, IsCancel = true };
            close.Click += (s, e) => Close();
            DockPanel.SetDock(close, Dock.Bottom); dp.Children.Add(close);
            dp.Children.Add(new ScrollViewer { Content = _sp, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
            Glass.Chrome(this, dp, null, resizable: true);
            Reload();
        }

        private void Reload()
        {
            _sp.Children.Clear();
            List<StartupItem> items;
            try { items = Startup.Items(); } catch (Exception e) { _sp.Children.Add(new TextBlock { Text = e.Message, Foreground = Theme.High }); return; }
            if (items.Count == 0) _sp.Children.Add(new TextBlock { Text = "ไม่มีโปรแกรมเปิดพร้อม Windows", Foreground = Theme.Muted });
            foreach (var it in items.OrderBy(x => x.Name, StringComparer.OrdinalIgnoreCase))
            {
                var g = new Grid();
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                var txt = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
                var nameLine = new StackPanel { Orientation = Orientation.Horizontal };
                nameLine.Children.Add(new TextBlock { Text = it.Name, FontSize = 14, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis });
                var src = Dlg.Pill(it.Source, Theme.Muted); src.Margin = new Thickness(8, 1, 0, 0);
                nameLine.Children.Add(src);
                txt.Children.Add(nameLine);
                txt.Children.Add(new TextBlock { Text = it.Command, Foreground = Theme.Muted, FontSize = 12, Margin = new Thickness(0, 3, 12, 0), TextTrimming = TextTrimming.CharacterEllipsis, ToolTip = it.Command });
                Grid.SetColumn(txt, 0); g.Children.Add(txt);
                var cb = new CheckBox { IsChecked = it.Enabled, Tag = it, VerticalAlignment = VerticalAlignment.Center };
                System.Windows.Automation.AutomationProperties.SetName(cb, it.Name);
                cb.Click += (s, e) =>
                {
                    var item = (StartupItem)((CheckBox)s).Tag;
                    bool on = ((CheckBox)s).IsChecked == true;
                    try
                    {
                        Backup.Start(); Fmo.CurrentTweak = "sys.startup";
                        Startup.Set(item, on);
                        var b = Backup.Save(new[] { "sys.startup" }, keep: false);
                        if (b != null) Fmo.Log("backup: " + b);
                    }
                    catch (Exception ex) { Fmo.Log("เปลี่ยน startup ไม่ได้: " + ex.Message, LogLevel.ERR); ((CheckBox)s).IsChecked = !on; }
                };
                Grid.SetColumn(cb, 1); g.Children.Add(cb);
                var card = Glass.Card(g, new Thickness(0, 0, 0, 8), 16, 0x0C); card.Padding = new Thickness(16, 11, 14, 11);
                _sp.Children.Add(card);
            }
        }
    }
}
