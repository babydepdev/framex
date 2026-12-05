using System;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using FrameX.Core;

namespace FrameX.Ui
{
    /// <summary>หน้าติดตั้ง (เปิด exe จากที่อื่นที่ไม่ใช่ Program Files)</summary>
    public sealed class SetupWindow : Window
    {
        public enum Result { Cancel, Installed, RunPortable }
        public Result Choice = Result.Cancel;

        public SetupWindow()
        {
            Theme.Apply(this);
            Title = "ติดตั้ง FrameX";
            Width = 560; SizeToContent = SizeToContent.Height; ResizeMode = ResizeMode.NoResize;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            Background = Theme.Bg; Foreground = Theme.Text;
            FontSize = 13;
            try { Icon = System.Windows.Interop.Imaging.CreateBitmapSourceFromHIcon(System.Drawing.Icon.ExtractAssociatedIcon(Fmo.ExePath).Handle, Int32Rect.Empty, System.Windows.Media.Imaging.BitmapSizeOptions.FromEmptyOptions()); } catch { }

            bool update = Installer.IsInstalled || Installer.HasLegacyInstall;
            var sp = new StackPanel { Margin = new Thickness(28) };
            var logo = new Image { Source = Theme.Logo, Stretch = System.Windows.Media.Stretch.Uniform, Height = 96, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(-6, 0, 0, 4) };
            System.Windows.Media.RenderOptions.SetBitmapScalingMode(logo, System.Windows.Media.BitmapScalingMode.HighQuality);
            sp.Children.Add(logo);
            sp.Children.Add(new TextBlock { Text = "ปรับแต่ง Windows 10/11 ให้ FiveM ได้ FPS สูงสุด — ทุกการเปลี่ยนแปลงกู้คืนได้", Foreground = Theme.Muted, Margin = new Thickness(0, 4, 0, 18), TextWrapping = TextWrapping.Wrap });
            sp.Children.Add(new TextBlock
            {
                TextWrapping = TextWrapping.Wrap,
                Text = (update ? "พบเวอร์ชันที่ติดตั้งไว้แล้ว — กด 'อัปเดต' เพื่อเขียนทับ (backup / log / config เดิมยังอยู่)\n\n" : "") +
                       "ติดตั้งไปที่:\n" + Installer.Dir + "\n\n" +
                       "• สร้าง shortcut บน Desktop และ Start Menu\n" +
                       "• ถอนการติดตั้งได้จาก Settings > Apps\n" +
                       "• Auto mode / ล้าง cache ตามเวลา ต้องติดตั้งก่อน (task สิทธิ์ admin รันได้เฉพาะจาก Program Files)"
            });
            var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 24, 0, 0) };
            var portable = new Button { Content = "เปิดโดยไม่ติดตั้ง", Margin = new Thickness(0, 0, 8, 0) };
            var cancel = new Button { Content = "ยกเลิก", Margin = new Thickness(0, 0, 8, 0) };
            var install = new Button { Content = update ? "อัปเดต" : "ติดตั้ง", Style = (Style)Theme.Dict["AccentButton"], MinWidth = 110 };
            portable.Click += (s, e) => { Choice = Result.RunPortable; Close(); };
            cancel.Click += (s, e) => { Choice = Result.Cancel; Close(); };
            install.Click += (s, e) =>
            {
                install.IsEnabled = false;
                try
                {
                    if (Installer.Install(silent: false))
                    {
                        Choice = Result.Installed;
                        ThaiBox.Show(this, (update ? "อัปเดตเรียบร้อย" : "ติดตั้งเรียบร้อย") + "\nกำลังเปิดโปรแกรม...", Fmo.Brand, MessageBoxButton.OK, MessageBoxImage.Information);
                        try { Process.Start(new ProcessStartInfo(Installer.Exe) { UseShellExecute = false, WorkingDirectory = Installer.Dir }); } catch (Exception ex) { Fmo.Log("เปิดโปรแกรมไม่ได้: " + ex.Message, LogLevel.WARN); }
                        Close();
                    }
                }
                catch (Exception ex) { ThaiBox.Show(this, ex.Message, Fmo.Brand, MessageBoxButton.OK, MessageBoxImage.Error); }
                finally { install.IsEnabled = true; }
            };
            row.Children.Add(portable); row.Children.Add(cancel); row.Children.Add(install);
            sp.Children.Add(row);
            Glass.Chrome(this, sp, "ติดตั้ง FrameX", resizable: false);
        }
    }
}
