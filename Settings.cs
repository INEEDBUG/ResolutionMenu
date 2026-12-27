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
        Mode initial;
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
            rows = Get<StackPanel>("Modes");
            preview = Get<StackPanel>("Preview");
            classic = Get<CheckBox>("Classic");
            Get<Grid>("Details").SizeChanged += delegate(object sender, SizeChangedEventArgs e) {
                Get<TextBlock>("ClassicNote").Visibility = e.NewSize.Height < 325 ? Visibility.Collapsed : Visibility.Visible;
                Get<TextBlock>("Hints").Visibility = e.NewSize.Height < 300 ? Visibility.Collapsed : Visibility.Visible;
            };
            Get<Button>("License").Click += delegate {
                using (var input = new System.IO.StreamReader(Program.Resource("LICENSE"))) {
                    var text = new TextBox { Text = input.ReadToEnd(), IsReadOnly = true, TextWrapping = TextWrapping.Wrap,
                        VerticalScrollBarVisibility = ScrollBarVisibility.Auto, BorderThickness = new Thickness(0),
                        Padding = new Thickness(18), FontFamily = new FontFamily("Consolas"), FontSize = 14 };
                    new Window { Title = "ResolutionMenu 1.1  ·  MITNC-1.0", Owner = Window, Content = text,
                        WindowStartupLocation = WindowStartupLocation.CenterOwner, Width = Window.ActualWidth * .92,
                        Height = Window.ActualHeight * .95, Icon = Window.Icon }.ShowDialog();
                }
            };
            save = Get<Button>("Save");
            reset = Get<Button>("Reset");
            Get<Button>("Refresh").Click += delegate { Execute(delegate { Refresh(Selected()); }); };
            save.Click += delegate { Execute(Save); };
            reset.Click += delegate { Execute(Reset); };
        }

        void Execute(Action action)
        {
            try { Program.WithLock(action); }
            catch (Exception e) { MessageBox.Show(Window, e.Message, Program.Title, MessageBoxButton.OK, MessageBoxImage.Warning); }
        }

        internal void Load() { Refresh(null); }
        void Refresh(string[] choices)
        {
            saved = store.Read();
            if (choices == null || savedClassic != store.ClassicEnabled) classic.IsChecked = store.ClassicEnabled;
            savedClassic = store.ClassicEnabled;
            reset.IsEnabled = saved.Length != 0;
            try {
                var current = Display.Current();
                var available = Display.Available();
                Render(current, available, saved, choices);
            } catch (InvalidOperationException e) {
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

        internal void Render(Mode current, List<Mode> modes, string[] registered, string[] choices)
        {
            initial = current;
            saved = registered;
            var selected = choices ?? (saved.Length == 0
                ? new[] { Program.Key(current), "1920x1080", "1568x1080" } : saved);
            reset.IsEnabled = saved.Length != 0;
            Get<TextBlock>("Current").Text = Program.Label(current) + "   ·   " + Program.Rate(current);
            Get<TextBlock>("Count").Text = modes.Count + " 档";
            Mode daily = store.Original ?? current;
            Get<TextBlock>("Daily").Text = "日常  " + Program.Label(daily) + "  ·  " + Program.Rate(daily);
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
            save.IsEnabled = choices.Length != 0 && choices.Length <= MenuStore.Limit;
            if (choices.Length > MenuStore.Limit) {
                Get<TextBlock>("Status").Text = "最多可选 14 档，请取消 " + (choices.Length - MenuStore.Limit) + " 档。";
                return;
            }
            Get<TextBlock>("Status").Text = choices.Length == 0 ? "请至少选择一档分辨率。" :
                saved.Except(rows.Children.OfType<CheckBox>().Select(c => Program.Key((Mode)c.Tag))).Any()
                ? "有旧选项已不可用，保存后将移除。" : saved.Length == 0
                ? "首次保存会记录日常分辨率，不会切屏。" : "优先保留主屏当前刷新率。";
        }

        void CheckFresh()
        {
            if (!store.Read().SequenceEqual(saved) || savedClassic != store.ClassicEnabled)
                throw new InvalidOperationException("菜单已在其他窗口修改，请重新检测后再操作。");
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
            copy.Save(store, choices, now, classic.IsChecked == true);
            savedClassic = store.ClassicEnabled;
            saved = choices;
            reset.IsEnabled = true;
            UpdatePreview();
            MessageBox.Show(Window, "已保存 " + choices.Length + " 档分辨率。右键点击桌面空白处，选择“切换分辨率”。\n\n" +
                (store.ClassicChanged ? "右键样式已更改，请重启 Windows 资源管理器或重新登录后查看。"
                   : savedClassic ? "已保留经典菜单设置。" : "Windows 11 若未直接显示，请点“显示更多选项”或按住 Shift 右键。") +
                (store.ClassicExternal ? "\n检测到其他程序修改的设置，已保留。" : "") +
                (copy.CleanupWarning == null ? "" : "\n已保留旧版备份 " + copy.CleanupWarning) +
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
                    "日常分辨率不可用", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes)
                    return;
                now = null;
            }
            if (now != null && !Program.Switch(now, original, Display.Validate, Display.Apply, Program.Confirm)) return;
            copy.Remove(store);
            Window.Close();
        }
    }
}
