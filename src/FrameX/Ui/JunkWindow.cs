using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using FrameX.Core;
using FrameX.Tweaks;

namespace FrameX.Ui
{
    /// <summary>เคลียร์ขยะ: สแกนขนาดแต่ละหมวด → เลือก → ยืนยัน → ลบ</summary>
    public sealed class JunkWindow : Window
    {
        private readonly StackPanel _sp = new StackPanel { Margin = new Thickness(0, 0, 6, 0) };
        private readonly TextBlock _sub = new TextBlock { Foreground = Theme.Muted, FontSize = 12.5, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(4, 0, 4, 12) };
        private readonly Button _go, _rescan;
        private readonly List<Junk.Category> _cats = Junk.Categories();
        private readonly Dictionary<string, (CheckBox cb, TextBlock size)> _ui = new Dictionary<string, (CheckBox, TextBlock)>();
        private bool _busy;

        public JunkWindow(Window owner)
        {
            Dlg.Setup(this, owner, "ล้างขยะ", 820, 780);
            var dp = new DockPanel { Margin = new Thickness(22, 4, 22, 20) };
            var top = new StackPanel();
            top.Children.Add(Dlg.Header("ล้างขยะ", null));
            top.Children.Add(_sub);
            DockPanel.SetDock(top, Dock.Top); dp.Children.Add(top);

            var bar = new DockPanel { Margin = new Thickness(0, 14, 0, 0) };
            var btns = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
            var close = new Button { Content = "ปิด", Margin = new Thickness(0, 0, 8, 0), MinWidth = 90, IsCancel = true };
            close.Click += (s, e) => { if (!_busy) Close(); };
            _go = new Button { Content = "ล้างที่เลือก", Style = (Style)Theme.Dict["AccentButton"], IsEnabled = false };
            _go.Click += (s, e) => CleanSelected();
            btns.Children.Add(close); btns.Children.Add(_go);
            _rescan = new Button { Content = "สแกนใหม่", HorizontalAlignment = HorizontalAlignment.Left, IsEnabled = false };
            _rescan.Click += (s, e) => Scan();
            DockPanel.SetDock(btns, Dock.Right); bar.Children.Add(btns); bar.Children.Add(_rescan);
            DockPanel.SetDock(bar, Dock.Bottom); dp.Children.Add(bar);

            dp.Children.Add(new ScrollViewer { Content = _sp, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
            Glass.Chrome(this, dp, null, resizable: true);
            Build();
            Closing += (s, e) => { if (_busy) e.Cancel = true; };
            Loaded += (s, e) => Scan();
        }

        private void Build()
        {
            foreach (var grp in _cats.GroupBy(c => c.Group))
            {
                _sp.Children.Add(new TextBlock { Text = grp.Key, FontWeight = FontWeights.SemiBold, Foreground = Theme.Accent, Margin = new Thickness(4, 8, 0, 6) });
                foreach (var c in grp)
                {
                    var g = new Grid();
                    g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                    g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                    g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                    var cb = new CheckBox { IsChecked = c.Default, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 12, 0), Style = (Style)Theme.Dict["Tick"] };   // ติ๊ก = เลือก (ยังไม่ลบ)
                    System.Windows.Automation.AutomationProperties.SetName(cb, c.Name);
                    cb.Click += (s, e) => UpdateTotal();
                    Grid.SetColumn(cb, 0); g.Children.Add(cb);
                    var left = new StackPanel();
                    var title = new StackPanel { Orientation = Orientation.Horizontal };
                    title.Children.Add(new TextBlock { Text = c.Name, FontSize = 14, FontWeight = FontWeights.SemiBold });
                    if (c.GameClosed) { var p = Dlg.Pill("ต้องปิดเกม", Theme.Muted); p.Margin = new Thickness(8, 1, 0, 0); title.Children.Add(p); }
                    left.Children.Add(title);
                    left.Children.Add(new TextBlock { Text = c.Desc, Foreground = Theme.Muted, FontSize = 12, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 3, 0, 0) });
                    if (c.Warn != null) left.Children.Add(new TextBlock { Text = "⚠ " + c.Warn, Foreground = Theme.Medium, FontSize = 12, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 0) });
                    Grid.SetColumn(left, 1); g.Children.Add(left);
                    var size = new TextBlock { Text = "…", FontSize = 14, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 0, 0), MinWidth = 70, TextAlignment = TextAlignment.Right };
                    Grid.SetColumn(size, 2); g.Children.Add(size);
                    var card = Glass.Card(g, new Thickness(0, 0, 0, 8), 16, 0x0C); card.Padding = new Thickness(14, 11, 16, 11);
                    _sp.Children.Add(card);
                    _ui[c.Id] = (cb, size);
                }
            }
        }

        private void SetBusy(bool b)
        {
            _busy = b; _go.IsEnabled = !b; _rescan.IsEnabled = !b;
            foreach (var u in _ui.Values) u.cb.IsEnabled = !b;
            Cursor = b ? System.Windows.Input.Cursors.AppStarting : null;
        }

        private void Scan()
        {
            SetBusy(true);
            _sub.Text = "กำลังสแกน…";
            foreach (var c in _cats) { c.Bytes = -1; _ui[c.Id].size.Text = "…"; _ui[c.Id].size.Foreground = Theme.Muted; }
            Task.Run(() => Junk.Scan(_cats, c => Dispatcher.BeginInvoke(new Action(() => ShowSize(c)))))
                .ContinueWith(_ => { SetBusy(false); UpdateTotal(); }, TaskScheduler.FromCurrentSynchronizationContext());
        }

        private void ShowSize(Junk.Category c)
        {
            var t = _ui[c.Id].size;
            t.Text = Junk.Human(c.Bytes);
            t.Foreground = c.Bytes >= 1L << 30 ? Theme.Accent : c.Bytes > 0 ? Theme.Text : Theme.Muted;
            UpdateTotal();
        }

        private List<Junk.Category> Selected() => _cats.Where(c => _ui[c.Id].cb.IsChecked == true).ToList();

        private void UpdateTotal()
        {
            long all = _cats.Where(c => c.Bytes > 0).Sum(c => c.Bytes), sel = Selected().Where(c => c.Bytes > 0).Sum(c => c.Bytes);
            bool scanning = _cats.Any(c => c.Bytes < 0);
            _sub.Text = (scanning ? "กำลังสแกน… " : "") + $"พบขยะ {Junk.Human(all)} · เลือกไว้ {Junk.Human(sel)}" +
                        (FiveM.Running() ? "\nFiveM เปิดอยู่ — หมวดที่ 'ต้องปิดเกม' จะถูกข้าม" : "") +
                        "\nลบถาวร (ไม่ผ่านถังขยะ) แต่ทุกหมวดเป็นไฟล์ชั่วคราว/cache ที่สร้างใหม่ได้เอง";
            if (!_busy) _go.IsEnabled = Selected().Count > 0;
            _go.Content = sel > 0 ? $"ล้างที่เลือก ({Junk.Human(sel)})" : "ล้างที่เลือก";
        }

        private void CleanSelected()
        {
            var sel = Selected();
            if (sel.Count == 0) return;
            long est = sel.Where(c => c.Bytes > 0).Sum(c => c.Bytes);
            string list = string.Join("\n", sel.Select(c => $"• {c.Name} — {Junk.Human(c.Bytes)}" + (c.Warn != null ? "  ⚠ " + c.Warn : "")));
            if (ThaiBox.Show(this, $"ลบถาวร ~{Junk.Human(est)}?\n\n{list}\n\nกู้คืนไม่ได้ (ไฟล์ที่กำลังใช้อยู่จะถูกข้ามเอง)", Fmo.Brand, MessageBoxButton.YesNo, MessageBoxImage.Warning, $"ลบ {Junk.Human(est)}", "ยกเลิก", dangerous: true) != MessageBoxResult.Yes) return;
            SetBusy(true);
            long freed = 0;
            Task.Run(() => freed = Junk.Clean(sel, (c, got) => Dispatcher.BeginInvoke(new Action(() => { _ui[c.Id].size.Text = "✓ " + Junk.Human(got); _ui[c.Id].size.Foreground = Theme.Low; }))))
                .ContinueWith(_ =>
                {
                    SetBusy(false);
                    ThaiBox.Show(this, $"เสร็จแล้ว — ได้พื้นที่คืน {Junk.Human(freed)}", Fmo.Brand, MessageBoxButton.OK, MessageBoxImage.Information);
                    Scan();
                }, TaskScheduler.FromCurrentSynchronizationContext());
        }
    }
}
