using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

[assembly: AssemblyTitle("分辨率菜单")]
[assembly: AssemblyProduct("ResolutionMenu")]
[assembly: AssemblyVersion("1.3.0.0")]
namespace ResolutionMenu
{
    internal static class Program
    {
        internal const string Title = "分辨率菜单";
        [STAThread]
        static int Main(string[] args)
        {
            try {
                if (args.Length == 0) {
                    var app = new Application();
                    var settings = new Settings(new MenuStore(), new InstalledCopy());
                    settings.Load();
                    app.Run(settings.Window);
                } else WithLock(delegate {
                    var store = new MenuStore();
                    var saved = store.Read();
                    var current = Display.Current();
                    var target = ResolveTarget(args, store, saved);
                    Switch(current, target, Display.Validate, Display.Apply, Confirm);
                });
                return 0;
            } catch (Exception ex) {
                MessageBox.Show(ex.Message, Title, MessageBoxButton.OK, MessageBoxImage.Warning);
                return 1;
            }
        }

        internal static void WithLock(Action work)
        {
            using (var gate = new Mutex(false, @"Local\ResolutionMenu.45C65146EFA44B96A2E8CAFD97BA82FC")) {
                try {
                    if (!gate.WaitOne(0)) throw new InvalidOperationException("正在处理另一项更改，请稍后再试。");
                } catch (AbandonedMutexException) {
                    // The caller now owns the mutex.
                }
                try { work(); } finally { gate.ReleaseMutex(); }
            }
        }
        internal static string Key(Mode m)
        {
            return m.Width.ToString(CultureInfo.InvariantCulture) + "x" + m.Height.ToString(CultureInfo.InvariantCulture);
        }
        internal static string Label(Mode m) { return Key(m).Replace("x", " × "); }
        internal static string Rate(Mode m) { return m.Hz > 1 ? m.Hz.ToString(CultureInfo.InvariantCulture) + " Hz" : "系统默认"; }
        internal static Mode ResolveTarget(string[] args, MenuStore store, string[] saved)
        {
            return args.SequenceEqual(new[]{"--restore"}) ? store.Daily : Choose(args, saved, Display.Available());
        }
        internal static Mode Choose(string[] args, string[] saved, IEnumerable<Mode> modes)
        {
            if (args.Length != 3 || args[0] != "--switch")
                throw new ArgumentException("请直接打开程序，或从桌面右键菜单选择分辨率。");
            var key = args[1] + "x" + args[2];
            if (!saved.Contains(key)) throw new InvalidOperationException("此快捷项已移除，请重新打开右键菜单。");
            var target = modes.FirstOrDefault(m => Key(m) == key);
            if (target == null)
                throw new InvalidOperationException("当前主屏不再支持这档分辨率。请打开“管理分辨率”重新检测。");
            return target;
        }

        internal static bool Switch(Mode before, Mode target, Action<Mode> validate, Action<Mode> apply, Func<Mode, bool> confirm)
        {
            if (target == null || before.Device != target.Device) throw new InvalidOperationException("主屏或菜单已变化，请重新选择。");
            if (Key(before) == Key(target) && before.Hz == target.Hz) return true;
            validate(target);
            bool kept = false;
            try {
                apply(target);
                kept = confirm(target);
                return kept;
            } finally {
                if (!kept) {
                    try { apply(before); }
                    catch (Exception ex) {
                        throw new InvalidOperationException("自动还原失败。请在 Windows 显示设置中选择 " +
                            Label(before) + "，或注销后重新登录。\n" + ex.Message, ex);
                    }
                }
            }
        }
        internal static Stream Resource(string name) { return typeof(Program).Assembly.GetManifestResourceStream(name); }
        internal static ImageSource Icon()
        {
            using (Stream input = Resource("Screen.ico"))
                return BitmapFrame.Create(input, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
        }

        internal static bool Confirm(Mode target)
        {
            var dialog = new Window {
                Title = Title, Icon = Icon(), WindowStartupLocation = WindowStartupLocation.CenterScreen,
                ResizeMode = ResizeMode.NoResize, SizeToContent = SizeToContent.WidthAndHeight,
                FontFamily = new FontFamily("Microsoft YaHei UI"), FontSize = 14, Topmost = true,
                Background = Brushes.White, Foreground = new SolidColorBrush(Color.FromRgb(22, 36, 59))
            };
            var panel = new StackPanel { Margin = new Thickness(24, 20, 24, 22), Width = 302 };
            var label = new TextBlock { Text = "15 秒后自动还原", Foreground = Brushes.DimGray, Margin = new Thickness(0, 6, 0, 18) };
            var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
            var undo = new Button { Content = "立即还原", Width = 106, Height = 34, IsCancel = true };
            var keep = new Button { Content = "保留更改", Width = 106, Height = 34, Margin = new Thickness(10, 0, 0, 0) };
            panel.Children.Add(new TextBlock { Text = "保留新的分辨率？", FontSize = 20, FontWeight = FontWeights.SemiBold });
            panel.Children.Add(new TextBlock { Text = Label(target) + "   ·   " + Rate(target), FontSize = 16, Margin = new Thickness(0, 12, 0, 0) });
            panel.Children.Add(label);
            buttons.Children.Add(undo); buttons.Children.Add(keep);
            panel.Children.Add(buttons); dialog.Content = panel;
            var clock = Stopwatch.StartNew();
            var timer = new DispatcherTimer(DispatcherPriority.Normal) { Interval = TimeSpan.FromMilliseconds(200) };
            timer.Tick += delegate {
                var left = 15 - (int)clock.Elapsed.TotalSeconds;
                if (left <= 0) dialog.DialogResult = false;
                else label.Text = left + " 秒后自动还原";
            };
            keep.Click += delegate { dialog.DialogResult = clock.Elapsed.TotalSeconds < 15; };
            timer.Start();
            try { return dialog.ShowDialog() == true; }
            finally { timer.Stop(); }
        }
    }
}
