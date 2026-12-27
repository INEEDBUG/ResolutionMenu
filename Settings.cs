using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Windows.Media;

namespace ResolutionMenu
{
    internal sealed class Settings
    {
        readonly MenuStore store;
        readonly InstalledCopy copy;
        readonly StackPanel rows, preview;
        readonly Button save, reset;
        readonly CheckBox classic;
        bool savedClassic;
        readonly ComboBox daily;
        Mode initial, savedDaily, savedOriginal;
        string[] saved;
        internal readonly Window Window;
        T Get<T>(string name) where T : class { return (T)Window.FindName(name); }
        internal Settings(MenuStore store, InstalledCopy copy)
        {
            this.store = store;
            this.copy = copy;
            using (var xml = Program.Resource("Settings.xaml")) Window = (Window)XamlReader.Load(xml);
            Window.Icon = Program.Icon();
            Window.Width = Math.Min(Window.Width, SystemParameters.WorkArea.Width);
            Window.Height = Math.Min(Window.Height, SystemParameters.WorkArea.Height);
            ((Grid)Window.Content).SizeChanged += delegate(object sender, SizeChangedEventArgs e) {
                Get<Grid>("Header").Visibility = e.NewSize.Height < 450 ? Visibility.Collapsed : Visibility.Visible;
            };
            rows = Get<StackPanel>("Modes");
            preview = Get<StackPanel>("Preview");
            classic = Get<CheckBox>("Classic");
            daily = Get<ComboBox>("Daily");
            daily.SelectionChanged += delegate { if (initial != null) UpdatePreview(); };
            Get<Grid>("Details").SizeChanged += delegate(object sender, SizeChangedEventArgs e) {
                Get<TextBlock>("ClassicNote").Visibility = e.NewSize.Height < 325 ? Visibility.Collapsed : Visibility.Visible;
                Get<TextBlock>("Hints").Visibility = e.NewSize.Height < 300 ? Visibility.Collapsed : Visibility.Visible;
            };
            Get<Button>("License").Click += delegate {
                using (var input = new System.IO.StreamReader(Program.Resource("LICENSE"))) {
                    var text = new TextBox { Text = input.ReadToEnd(), IsReadOnly = true, TextWrapping = TextWrapping.Wrap,
                        VerticalScrollBarVisibility = ScrollBarVisibility.Auto, BorderThickness = new Thickness(0),
                        Padding = new Thickness(18), FontFamily = new FontFamily("Consolas"), FontSize = 14 };
                    new Window { Title = "ResolutionMenu 1.3  ·  MITNC-1.0", Owner = Window, Content = text,
                        WindowStartupLocation = WindowStartupLocation.CenterOwner, Width = Window.ActualWidth * .92,
                        Height = Window.ActualHeight * .95, Icon = Window.Icon }.ShowDialog();
                }
            };
            save = Get<Button>("Save");
            reset = Get<Button>("Reset");
            Get<Button>("UseCurrent").Click += delegate { Execute(delegate { Refresh(Selected(), true); }); };
            Get<Button>("Refresh").Click += delegate { Execute(delegate { Refresh(Selected()); }); };
            Get<Button>("Restart").Click += delegate { Execute(delegate { OfferRestart(""); }); };
            save.Click += delegate { Execute(Save); };
            reset.Click += delegate { Execute(Reset); };
        }

        void Execute(Action action)
        {
            try { Program.WithLock(action); }
            catch (Exception e) { MessageBox.Show(Window, e.Message, Program.Title, MessageBoxButton.OK, MessageBoxImage.Warning); }
        }

        internal void Load() { Refresh(null); }
        void Refresh(string[] choices, bool useCurrent = false)
        {
            Mode pending = SelectedDaily;
            saved = store.Read();
            if (choices == null || !SameMode(savedDaily, store.Daily)) pending = null;
            if (choices == null || savedClassic != store.ClassicEnabled) classic.IsChecked = store.ClassicEnabled;
            savedClassic = store.ClassicEnabled;
            reset.IsEnabled = saved.Length != 0;
            try {
                var current = Display.Current();
                var dailyModes = new List<Mode>();
                var available = Display.Available(dailyModes);
                Render(current, available, saved, choices, dailyModes, useCurrent ? current : pending);
            } catch (InvalidOperationException e) {
                initial = null;
                savedDaily = store.Daily;
                savedOriginal = store.Original;
                daily.Items.Clear();
                save.IsEnabled = false;
                rows.Children.Clear();
                Get<TextBlock>("Status").Text = e.Message;
            }
        }

        internal string[] Selected()
        {
            return rows.Children.OfType<CheckBox>().Where(c => c.IsChecked == true)
                .Select(c => Program.Key((Mode)c.Tag)).ToArray();
        }

        internal Mode SelectedDaily
        {
            get {
                var item = daily.SelectedItem as ComboBoxItem;
                return item == null ? null : (Mode)item.Tag;
            }
        }

        static bool SameMode(Mode a, Mode b)
        {
            return a == b || (a != null && b != null && a.Device == b.Device &&
                a.Width == b.Width && a.Height == b.Height && a.Hz == b.Hz);
        }

        internal void Render(Mode current, List<Mode> modes, string[] registered, string[] choices,
            List<Mode> dailyModes = null, Mode preferred = null)
        {
            initial = null;
            savedDaily = store.Daily;
            savedOriginal = store.Original;
            saved = registered;
            var selected = choices ?? (saved.Length == 0
                ? new[] { Program.Key(current), "1920x1080", "1568x1080" } : saved);
            reset.IsEnabled = saved.Length != 0;
            Get<TextBlock>("Current").Text = Program.Label(current) + "   ·   " + Program.Rate(current);
            Get<TextBlock>("Count").Text = modes.Count + " 档";
            var original = savedOriginal ?? current;
            Get<TextBlock>("Original").Text = "初始  " + Program.Label(original) + "  ·  " + Program.Rate(original);
            var desired = preferred ?? savedDaily ?? current;
            daily.Items.Clear();
            foreach (var option in dailyModes ?? modes) {
                var item = new ComboBoxItem { Tag = option, Padding = new Thickness(9,5,9,5), Content = Program.Label(option) + "    ·    " + Program.Rate(option) };
                daily.Items.Add(item);
                if (SameMode(desired, option)) daily.SelectedItem = item;
            }
            if (daily.SelectedIndex < 0) {
                daily.Items.Insert(0, new ComboBoxItem { IsEnabled = false, Content = "原模式不可用，请重新选择" });
                daily.SelectedIndex = 0;
            }
            initial = current;
            rows.Children.Clear();
            foreach (Mode m in modes) {
                var content = new DockPanel();
                var rate = new TextBlock { Text = Program.Rate(m), FontSize = 14, FontFamily = new FontFamily("Segoe UI"),
                    Foreground = new SolidColorBrush(Color.FromRgb(77,97,123)), VerticalAlignment = VerticalAlignment.Center };
                DockPanel.SetDock(rate, Dock.Right);
                content.Children.Add(rate);
                var left = new StackPanel { Orientation = Orientation.Horizontal };
                left.Children.Add(new TextBlock { Text = Program.Label(m), FontFamily = new FontFamily("Segoe UI"),
                    FontSize = 16, FontWeight = FontWeights.SemiBold, Foreground = new SolidColorBrush(Color.FromRgb(26,45,73)) });
                if (Program.Key(m) == Program.Key(current))
                    left.Children.Add(new TextBlock { Text = "当前", Margin = new Thickness(12,1,0,0), FontSize = 12,
                        VerticalAlignment = VerticalAlignment.Center, Foreground = new SolidColorBrush(Color.FromRgb(29,88,198)) });
                content.Children.Add(left);
                var box = new CheckBox { Style = (Style)Window.FindResource("Choice"), Content = content,
                    Tag = m, IsChecked = selected.Contains(Program.Key(m)) };
                AutomationProperties.SetName(box, Program.Label(m) + " " + Program.Rate(m));
                box.Checked += delegate { UpdatePreview(); };
                box.Unchecked += delegate { UpdatePreview(); };
                rows.Children.Add(box);
            }
            UpdatePreview();
        }

        void UpdatePreview()
        {
            var choices = Selected();
            preview.Children.Clear();
            foreach (string size in choices)
                preview.Children.Add(new TextBlock { Text = size.Replace("x"," × "), VerticalAlignment = VerticalAlignment.Center,
                    Margin = new Thickness(31,6,0,6), FontSize = 15, FontFamily = new FontFamily("Segoe UI") });
            if (choices.Length == 0)
                preview.Children.Add(new TextBlock { Text = "在左侧选择分辨率", Margin = new Thickness(10,6,0,6), Opacity = .75 });
            Get<TextBlock>("Picked").Text = "已选 " + choices.Length + " / " + MenuStore.Limit;
            save.IsEnabled = initial != null && SelectedDaily != null && choices.Length != 0 && choices.Length <= MenuStore.Limit;
            if (SelectedDaily == null) {
                Get<TextBlock>("Status").Text = "请重新选择日常分辨率。";
                return;
            }
            if (choices.Length > MenuStore.Limit) {
                Get<TextBlock>("Status").Text = "最多可选 14 档，请取消 " + (choices.Length - MenuStore.Limit) + " 档。";
                return;
            }
            Get<TextBlock>("Status").Text = choices.Length == 0 ? "请至少选择一档分辨率。" :
                saved.Except(rows.Children.OfType<CheckBox>().Select(c => Program.Key((Mode)c.Tag))).Any()
                ? "有旧选项已不可用，保存后将移除。" : saved.Length == 0
                ? "首次保存会记录初始模式。保存不会切屏。" : "保存不会切换当前分辨率。";
        }

        void CheckFresh()
        {
            if (!store.Read().SequenceEqual(saved) || savedClassic != store.ClassicEnabled
                || !SameMode(savedDaily, store.Daily) || !SameMode(savedOriginal, store.Original))
                throw new InvalidOperationException("菜单已在其他窗口修改，请重新检测后再操作。");
        }
        internal const string RestartNotice =
            "现在直接结束并重启当前桌面的 Windows 资源管理器吗？\n\n桌面和任务栏会短暂消失，文件夹窗口可能关闭，未完成的文件操作可能中断。" +
            "请先完成复制、移动、删除或解压等文件操作。\n\n不会重启电脑。选择“否”可稍后再操作。";

        void OfferRestart(string message)
        {
            string prefix = message.Length == 0 ? "" : message + "\n\n";
            ExplorerRestart restart;
            try { restart = new ExplorerRestart(); }
            catch (Exception ex) {
                MessageBox.Show(Window, prefix + ex.Message, "无法重启资源管理器", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            using (restart) {
                if (MessageBox.Show(Window, prefix + RestartNotice, "重启资源管理器",
                    MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes) return;
                RunRestart(restart);
            }
        }

        void RunRestart(ExplorerRestart restart)
        {
            var panel = new StackPanel { Margin = new Thickness(24,20,24,22) };
            panel.Children.Add(new TextBlock { Text = "正在重启资源管理器并检查桌面和任务栏…", FontSize = 14 });
            panel.Children.Add(new ProgressBar { IsIndeterminate = true, Height = 5, Margin = new Thickness(0,18,0,0) });
            var progress = new Window {
                Owner = Window, Icon = Window.Icon, Title = Program.Title,
                ResizeMode = ResizeMode.NoResize, WindowStartupLocation = WindowStartupLocation.CenterOwner,
                SizeToContent = SizeToContent.WidthAndHeight, Content = panel, FontFamily = Window.FontFamily
            };
            Exception failure = null;
            bool started = false, finished = false;
            progress.Closing += delegate(object sender, System.ComponentModel.CancelEventArgs e) { e.Cancel = !finished; };
            progress.ContentRendered += async delegate {
                if (started) return;
                started = true;
                try { await System.Threading.Tasks.Task.Run((Action)restart.Restart); }
                catch (Exception e) { failure = e; }
                finally { finished = true; progress.Close(); }
            };
            progress.ShowDialog();
            if (failure != null) {
                MessageBox.Show(Window, failure.Message, "未完成重启", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            Get<TextBlock>("Status").Text = "重启完成，桌面和任务栏已响应。";
        }

        void Save()
        {
            CheckFresh();
            Mode now = Display.Current();
            var choices = Selected();
            var modes = Display.Available();
            if (now.Device != initial.Device || now.Hz != initial.Hz || Program.Key(now) != Program.Key(initial)
                || choices.Except(modes.Select(Program.Key)).Any())
                throw new InvalidOperationException("屏幕配置已变化，请点击“重新检测”再保存。");
            var chosen = SelectedDaily;
            if (chosen == null) throw new InvalidOperationException("请先选择日常分辨率。");
            Display.Validate(chosen);
            copy.Save(store, choices, now, classic.IsChecked == true, chosen);
            savedDaily = store.Daily;
            savedOriginal = store.Original;
            savedClassic = store.ClassicEnabled;
            saved = choices;
            reset.IsEnabled = true;
            UpdatePreview();
            string summary = "已保存 " + choices.Length + " 档分辨率。桌面空白处右键 → 切换分辨率。" +
                (store.ClassicExternal ? "\n已保留其他程序修改的设置。" : "") +
                (copy.CleanupWarning == null ? "" : "\n已保留旧版备份 " + copy.CleanupWarning);
            if (store.ClassicChanged)
                OfferRestart(summary + "\n重启资源管理器或重新登录后可查看新的右键样式。");
            else
                MessageBox.Show(Window, summary + (savedClassic ? "\n已保留经典菜单设置。" :
                    "\nWindows 11 若未直接显示，请点“显示更多选项”或按住 Shift 右键。") +
                    "\n下次开机无需重新运行，原始下载文件可以移走。",
                    "菜单已保存", MessageBoxButton.OK, MessageBoxImage.Information);
        }
        void Reset()
        {
            CheckFresh();
            var original = store.Original;
            if (original == null) return;
            string description = Program.Label(original) + "  ·  " + Program.Rate(original);
            if (MessageBox.Show(Window, "恢复到首次保存的 " + description + "，并移除本工具的右键菜单、配置和本地程序副本？\n\n" +
                (savedClassic ? "将一起撤销本工具添加的经典菜单设置。之后请重启资源管理器或重新登录。\n" : "") +
                "保留原有的右键项、显卡缩放设置和下载文件。",
                "恢复 Windows 原状", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes)
                return;

            Mode now = null;
            try {
                now = Display.Current();
                Display.Validate(original);
            } catch (InvalidOperationException ex) {
                if (MessageBox.Show(Window, ex.Message + "\n\n无法确认原模式可用。是否仅移除本工具，保留当前显示模式？",
                    "初始分辨率不可用", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes)
                    return;
                now = null;
            }
            if (now != null && !Program.Switch(now, original, Display.Validate, Display.Apply, Program.Confirm)) return;
            copy.Remove(store, delegate {
                if (store.ClassicChanged)
                    OfferRestart("已撤销本工具的经典菜单设置。重启资源管理器或重新登录后可查看原来的右键样式。");
            });
            Window.Close();
        }
    }
}
