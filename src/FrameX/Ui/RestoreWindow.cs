using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using FrameX.Core;
using FrameX.Tweaks;

namespace FrameX.Ui
{
    /// <summary>
    /// กู้คืน: แสดง backup เป็นภาษาคน (เมื่อไร · ทำอะไรไป · กี่รายการ) แทนชื่อไฟล์
    /// + ย้อนทุกอย่างกลับเป็นค่าก่อนใช้ FrameX + เปิด System Restore ของ Windows
    /// </summary>
    public sealed class RestoreWindow : Window
    {
        private readonly StackPanel _sp = new StackPanel { Margin = new Thickness(0, 0, 6, 0) };
        private readonly TextBlock _sub;
        private readonly Func<string, Action, bool> _run;   // (ข้อความ, งาน) -> รันในหน้าหลัก (false = กำลังทำงานอื่นอยู่)

        private sealed class Entry { public FileInfo File; public DateTime When; public List<string> Tweaks = new List<string>(); public int Points; public HashSet<string> Touched = new HashSet<string>(StringComparer.OrdinalIgnoreCase); }

        public RestoreWindow(Window owner, Func<string, Action, bool> run)
        {
            _run = run;
            Dlg.Setup(this, owner, "กู้คืน", 860, 760);
            var dp = new DockPanel { Margin = new Thickness(22, 4, 22, 20) };
            var top = new StackPanel();
            top.Children.Add(Dlg.Header("กู้คืน / ย้อนการปรับแต่ง", null));
            _sub = new TextBlock { Foreground = Theme.Muted, FontSize = 12.5, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(4, -8, 4, 12),
                Text = "ทุกครั้งที่ FrameX แก้เครื่อง (กด ใช้ชุด หรือเปิด/ปิดสวิตช์) จะเก็บค่าเดิมไว้ 1 ชุด — เลือกครั้งที่ต้องการย้อน หรือย้อนทั้งหมดกลับเป็นค่าก่อนใช้ FrameX" };
            top.Children.Add(_sub);
            DockPanel.SetDock(top, Dock.Top); dp.Children.Add(top);

            var bar = new DockPanel { Margin = new Thickness(0, 14, 0, 0) };
            var close = new Button { Content = "ปิด", MinWidth = 90, IsCancel = true };
            close.Click += (s, e) => Close();
            DockPanel.SetDock(close, Dock.Right); bar.Children.Add(close);
            var left = new StackPanel { Orientation = Orientation.Horizontal };
            var other = new Button { Content = "เลือกไฟล์ backup อื่น…", Margin = new Thickness(0, 0, 8, 0), ToolTip = "ไฟล์ backup_*.json / restored_*.json จากโฟลเดอร์ backups" };
            other.Click += (s, e) => PickFile();
            var rstrui = new Button { Content = "System Restore ของ Windows…", ToolTip = "ย้อนทั้งเครื่องไปยัง Restore Point (สร้างให้ตอนกด ใช้ชุด ถ้าติ๊ก Restore Point ไว้)" };
            rstrui.Click += (s, e) => { try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("rstrui.exe") { UseShellExecute = true }); } catch (Exception ex) { ThaiBox.Show(this, "เปิด System Restore ไม่ได้: " + ex.Message, Fmo.Brand, MessageBoxButton.OK, MessageBoxImage.Warning); } };
            left.Children.Add(other); left.Children.Add(rstrui);
            bar.Children.Add(left);
            DockPanel.SetDock(bar, Dock.Bottom); dp.Children.Add(bar);

            dp.Children.Add(new ScrollViewer { Content = _sp, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
            Glass.Chrome(this, dp, null, resizable: true);
            if (owner is MainWindow mw)
            {
                Action<bool, string> h = (busy, msg) => { _sp.IsEnabled = !busy; other.IsEnabled = !busy; if (!busy) Reload(); };
                mw.BusyChanged += h;
                Closed += (s, e) => mw.BusyChanged -= h;
            }
            Reload();
        }

        private static List<Entry> ReadAll()
        {
            var list = new List<Entry>();
            foreach (var f in Backup.List())
            {
                var e = new Entry { File = f, When = f.LastWriteTime };
                try
                {
                    if (Json.ReadFile(f.FullName) is JObj o)
                    {
                        if (DateTime.TryParse(o.Str("Created"), CultureInfo.InvariantCulture, DateTimeStyles.AssumeLocal, out var c)) e.When = c;
                        e.Tweaks = (o["Tweaks"] as List<object> ?? new List<object>()).Select(x => Convert.ToString(x, CultureInfo.InvariantCulture)).Where(x => !string.IsNullOrEmpty(x)).ToList();
                        var items = (o["Items"] as List<object> ?? new List<object>()).OfType<JObj>().ToList();
                        e.Points = items.Count;
                        foreach (var it in items) { string tw = it.Str("Tweak"); if (!string.IsNullOrEmpty(tw)) e.Touched.Add(tw); }
                    }
                }
                catch { }
                list.Add(e);
            }
            return list;
        }

        private static string TweakName(string id) => Engine.Get(id)?.Name ?? id;

        private void Reload()
        {
            _sp.Children.Clear();
            List<Entry> all;
            try { all = ReadAll(); }
            catch (Exception e) { _sp.Children.Add(new TextBlock { Text = "อ่านรายการ backup ไม่ได้: " + e.Message, Foreground = Theme.High, TextWrapping = TextWrapping.Wrap }); return; }

            // ---- ย้อนทั้งหมด
            // เฉพาะ tweak ที่มีค่าเดิมเก็บไว้จริง (ตัวที่ถูกข้าม/ล้มเหลวไม่มีอะไรให้ย้อน)
            var ids = all.SelectMany(x => x.Touched).Distinct(StringComparer.OrdinalIgnoreCase).Where(id => Engine.Get(id) != null && !Drift.IsOneShot(Engine.Get(id))).ToList();
            {
                var l = new StackPanel();
                l.Children.Add(new TextBlock { Text = "ย้อนทุกอย่างกลับเป็นค่าก่อนใช้ FrameX", FontSize = 15, FontWeight = FontWeights.SemiBold });
                l.Children.Add(new TextBlock
                {
                    Text = ids.Count == 0 ? "ยังไม่มีอะไรให้ย้อน — FrameX ยังไม่เคยแก้เครื่องนี้" : $"{ids.Count} รายการที่ FrameX เคยแก้ จะกลับเป็นค่าแรกก่อนโปรแกรมแตะ (ไฟล์ตั้งค่าเกมจะกลับเป็นสำเนาแรก) · แนะนำให้รีสตาร์ทเครื่องหลังย้อน",
                    Foreground = Theme.Muted, FontSize = 12.5, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 3, 0, 0)
                });
                var b = new Button { Content = "ย้อนทั้งหมด", Style = (Style)Theme.Dict["AccentButton"], IsEnabled = ids.Count > 0, MinWidth = 120 };
                b.Click += (s, e) => RevertAll(ids);
                _sp.Children.Add(Card(l, b, 0x16));
            }

            if (all.Count == 0)
            {
                var empty = new StackPanel { Margin = new Thickness(4, 18, 4, 0) };
                empty.Children.Add(new TextBlock { Text = "ยังไม่มีประวัติการแก้เครื่อง", FontSize = 15, FontWeight = FontWeights.SemiBold });
                empty.Children.Add(new TextBlock { Text = "รายการจะขึ้นที่นี่หลังกด ใช้ชุด หรือเปิด/ปิดสวิตช์ในหน้าหลัก — ทุกครั้งมีค่าเดิมเก็บไว้ ย้อนได้จากหน้านี้", Foreground = Theme.Muted, FontSize = 12.5, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 0) });
                _sp.Children.Add(empty);
                return;
            }
            _sp.Children.Add(new TextBlock { Text = $"ย้อนทีละครั้ง ({all.Count})", FontWeight = FontWeights.SemiBold, Foreground = Theme.Accent, Margin = new Thickness(4, 10, 0, 6) });
            foreach (var e in all)
            {
                var l = new StackPanel();
                string what = e.Tweaks.Count == 0 ? "ไม่ทราบรายการ"
                    : e.Tweaks.Count == 1 ? TweakName(e.Tweaks[0])
                    : $"{e.Tweaks.Count} รายการ: " + string.Join(", ", e.Tweaks.Take(3).Select(TweakName)) + (e.Tweaks.Count > 3 ? $" และอีก {e.Tweaks.Count - 3}" : "");
                var title = new TextBlock { FontSize = 14, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap };
                title.Inlines.Add(new System.Windows.Documents.Run(When(e.When) + "  ·  ") { Foreground = Theme.Muted });
                title.Inlines.Add(new System.Windows.Documents.Run(what));
                l.Children.Add(title);
                l.Children.Add(new TextBlock { Text = (e.Tweaks.Count == 1 ? "รายการเดียว" : "ใช้ทั้งชุด") + $" · เปลี่ยน {e.Points} จุด", Foreground = Theme.Muted, FontSize = 12, Margin = new Thickness(0, 3, 0, 0) });
                l.ToolTip = e.File.Name + (e.Tweaks.Count > 3 ? "\n" + string.Join("\n", e.Tweaks.Select(TweakName)) : "");
                var b = new Button { Content = "ย้อนครั้งนี้", MinWidth = 110 };
                var cur = e;
                b.Click += (s, ev) =>
                {
                    if (ThaiBox.Show(this, $"ย้อนการแก้เมื่อ {When(cur.When)}?\n\n{string.Join("\n", cur.Tweaks.Take(12).Select(x => "• " + TweakName(x)))}{(cur.Tweaks.Count > 12 ? $"\n… และอีก {cur.Tweaks.Count - 12}" : "")}\n\nค่าจะกลับเป็นแบบก่อนการแก้ครั้งนั้น",
                            Fmo.Brand, MessageBoxButton.YesNo, MessageBoxImage.Question, "ย้อนกลับ", "ยกเลิก") != MessageBoxResult.Yes) return;
                    string f = cur.File.FullName;
                    Start("กำลังกู้คืน…", () => Backup.RestoreFile(f));
                };
                _sp.Children.Add(Card(l, b, 0x0C));
            }
        }

        private static string When(DateTime t)
        {
            var th = CultureInfo.GetCultureInfo("th-TH");
            if (t.Date == DateTime.Today) return "วันนี้ " + t.ToString("HH:mm", th);
            if (t.Date == DateTime.Today.AddDays(-1)) return "เมื่อวาน " + t.ToString("HH:mm", th);
            return t.ToString("d MMM HH:mm", th);
        }

        private static Border Card(UIElement left, Button b, byte fill)
        {
            var g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            Grid.SetColumn(left, 0); g.Children.Add(left);
            b.VerticalAlignment = VerticalAlignment.Center; b.Margin = new Thickness(12, 0, 0, 0);
            Grid.SetColumn(b, 1); g.Children.Add(b);
            var c = Glass.Card(g, new Thickness(0, 0, 0, 8), 16, fill); c.Padding = new Thickness(16, 12, 14, 12);
            return c;
        }

        private void Start(string msg, Action work)
        {
            if (!_run(msg, work)) ThaiBox.Show(this, "กำลังทำงานอื่นอยู่ — รอให้เสร็จก่อน", Fmo.Brand, MessageBoxButton.OK, MessageBoxImage.Information);
        }

        private void RevertAll(List<string> ids)
        {
            if (ThaiBox.Show(this, $"ย้อน {ids.Count} รายการกลับเป็นค่าก่อนใช้ FrameX?\n\n{string.Join("\n", ids.Take(15).Select(x => "• " + TweakName(x)))}{(ids.Count > 15 ? $"\n… และอีก {ids.Count - 15}" : "")}\n\nแนะนำให้รีสตาร์ทเครื่องหลังย้อน",
                    Fmo.Brand, MessageBoxButton.YesNo, MessageBoxImage.Warning, "ย้อนทั้งหมด", "ยกเลิก") != MessageBoxResult.Yes) return;
            Start("กำลังย้อนทั้งหมด…", () =>
            {
                int fail = 0;
                foreach (var id in ids) { try { if (!Backup.RevertTweak(id)) fail++; } catch (Exception e) { fail++; Fmo.Log($"ย้อน {id} ไม่ได้: {Engine.Unwrap(e).Message}", LogLevel.ERR); } }
                Fmo.Log(fail == 0 ? "ย้อนทั้งหมดเสร็จแล้ว — แนะนำให้รีสตาร์ทเครื่อง" : $"ย้อนเสร็จ แต่มี {fail} รายการที่ไม่สำเร็จ (ดูรายละเอียดด้านบน)", fail == 0 ? LogLevel.OK : LogLevel.WARN);
            });
        }

        private void PickFile()
        {
            var d = new Microsoft.Win32.OpenFileDialog { InitialDirectory = Backup.Dir, Filter = "backup (*.json)|backup_*.json;restored_*.json", Title = "เลือกไฟล์ backup" };
            if (d.ShowDialog(this) != true) return;
            if (ThaiBox.Show(this, "กู้คืนจาก " + Path.GetFileName(d.FileName) + " ?", Fmo.Brand, MessageBoxButton.YesNo, MessageBoxImage.Question, "กู้คืน", "ยกเลิก") != MessageBoxResult.Yes) return;
            string f = d.FileName;
            Start("กำลังกู้คืน…", () => Backup.RestoreFile(f));
        }
    }
}
