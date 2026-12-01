using System;
using System.Windows;
using FiveMOptimizer.Core;

namespace FiveMOptimizer.Ui
{
    public static class GuiHost
    {
        public static int Run(string[] argv)
        {
            var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            // log แล้วไม่ให้โปรแกรมพัง
            app.DispatcherUnhandledException += (s, e) =>
            {
                Fmo.Log("UI error: " + e.Exception.Message + "\n" + e.Exception.StackTrace, LogLevel.ERR);
                e.Handled = true;
            };
            AppDomain.CurrentDomain.UnhandledException += (s, e) => Fmo.Log("fatal: " + e.ExceptionObject, LogLevel.ERR);

            // เปิดจากที่อื่นที่ไม่ใช่โฟลเดอร์ติดตั้ง -> หน้าติดตั้ง
            if (!Fmo.IsInstalledCopy && Array.FindIndex(argv, x => x.TrimStart('-', '/').Equals("portable", StringComparison.OrdinalIgnoreCase)) < 0)
            {
                var setup = new SetupWindow();
                setup.ShowDialog();
                if (setup.Choice != SetupWindow.Result.RunPortable) return 0;
            }
            var w = new MainWindow();
            // --snapshot <file.png>: วาดหน้าต่างลงไฟล์ภาพนอกจอ (ไม่แย่งโฟกัส ไม่บังเกม) ใช้ตรวจ UI
            int si = Array.FindIndex(argv, x => x.TrimStart('-', '/').Equals("snapshot", StringComparison.OrdinalIgnoreCase));
            if (si >= 0 && si + 1 < argv.Length)
            {
                string outFile = System.IO.Path.GetFullPath(argv[si + 1]);
                w.WindowStartupLocation = WindowStartupLocation.Manual;
                w.Left = -30000; w.Top = -30000; w.ShowActivated = false; w.ShowInTaskbar = false;
                var timer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(5) };
                timer.Tick += (s, e) =>
                {
                    timer.Stop();
                    try
                    {
                        var root = (FrameworkElement)w.Content;
                        var rtb = new System.Windows.Media.Imaging.RenderTargetBitmap((int)root.ActualWidth, (int)root.ActualHeight, 96, 96, System.Windows.Media.PixelFormats.Pbgra32);
                        rtb.Render(root);
                        var enc = new System.Windows.Media.Imaging.PngBitmapEncoder();
                        enc.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(rtb));
                        using (var f = System.IO.File.Create(outFile)) enc.Save(f);
                    }
                    catch (Exception ex) { Fmo.Log("snapshot: " + ex.Message, LogLevel.ERR); }
                    w.Close();
                };
                w.Loaded += (s, e) => timer.Start();
            }
            app.ShutdownMode = ShutdownMode.OnMainWindowClose;
            app.MainWindow = w;
            return app.Run(w);
        }

        public static void ShowError(string msg)
        {
            try { ThaiBox.Show(msg, Fmo.Brand, MessageBoxButton.OK, MessageBoxImage.Error); } catch { }
        }
    }
}
