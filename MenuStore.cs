using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using Microsoft.Win32;

namespace ResolutionMenu
{
    internal sealed class MenuStore
    {
        // Native static cascades accept 16 verbs including Home and Manage.
        internal const int Limit = 14;
        private const string ShellPath = @"Software\Classes\DesktopBackground\Shell";
        private const string MenuKeyName = "ResolutionMenu.45C65146EFA44B96A2E8CAFD97BA82FC";
        private const string OwnerValue = "ResolutionMenuOwner";
        private const string PathValue = "ResolutionMenuPath";
        private const string ClassicValue = "ClassicMenuBaseline";
        private const string SizesValue = "ResolutionMenuSizes";
        private const int SeparatorAfter = 0x40;
        private const int AssociationChanged = 0x08000000;
        private readonly RegistryKey testRoot;

        public Mode Original { get; private set; }
        public Mode Daily { get; private set; }
        internal bool ClassicEnabled { get; private set; }
        internal bool ClassicChanged { get; private set; }
        internal bool ClassicExternal { get; private set; }
        private RegistryOptions Options { get { return testRoot == null ? RegistryOptions.None : RegistryOptions.Volatile; } }
        public string InstalledPath { get; private set; }
        private RegistryKey Create(RegistryKey parent, string name)
        {
            return parent.CreateSubKey(name, RegistryKeyPermissionCheck.Default, Options);
        }
        public MenuStore() { }

        public MenuStore(RegistryKey testRoot)
        {
            if (testRoot == null)
                throw new ArgumentNullException("testRoot", "测试注册表根项不能为空。");
            this.testRoot = testRoot;
        }

        public string[] Read()
        {
            return WithLock(delegate(RegistryKey root)
            {
                using (RegistryKey shell = root.OpenSubKey(ShellPath))
                {
                    MenuState state = ReadOwnedMenu(shell);
                    ClassicEnabled = state != null && state.ClassicBaseline != null;
                    Original = state == null ? null : state.Original;
                    Daily = state == null ? null : state.ExplicitDaily ?? state.Original;
                    InstalledPath = state == null ? null : state.Path;
                    return state == null ? new string[0] : state.Sizes;
                }
            });
        }

        public void Save(string exePath, string[] sizes, Mode current, bool classic = false, Mode daily = null)
        {
            string fullPath = ValidateExePath(exePath);
            string[] selectedSizes = sizes == null ? null : (string[])sizes.Clone();
            ValidateSizes(selectedSizes);
            if (daily != null && !ValidMode(daily.Device, daily.Width, daily.Height, daily.Hz))
                throw new ArgumentException("日常分辨率无效。", "daily");

            WithLock(delegate(RegistryKey root)
            {
                using (RegistryKey shell = Create(root, ShellPath))
                {
                    MenuState previous = ReadOwnedMenu(shell);
                    var change = new ClassicMenu(root, Options, previous == null ? null : previous.ClassicBaseline, classic);
                    Mode original = previous == null ? current : previous.Original;
                    Mode explicitDaily = daily ?? (previous == null ? null : previous.ExplicitDaily);
                    var next = new MenuState(fullPath, selectedSizes, original, explicitDaily, change.Backup);
                    ChangeMenu(shell, previous, next, change);
                    Original = next.Original;
                    Daily = next.ExplicitDaily ?? next.Original;
                    InstalledPath = fullPath;
                }
                NotifyExplorer();
                return true;
            });
        }

        public void Remove()
        {
            WithLock(delegate(RegistryKey root)
            {
                using (RegistryKey shell = root.OpenSubKey(ShellPath, true))
                {
                    MenuState previous = ReadOwnedMenu(shell);
                    if (previous == null)
                        return false;
                    ChangeMenu(shell, previous, null, new ClassicMenu(root, Options, previous.ClassicBaseline, false));
                    Original = null;
                    Daily = null;
                    InstalledPath = null;
                }
                NotifyExplorer();
                return true;
            });
        }

        private T WithLock<T>(Func<RegistryKey, T> operation)
        {
            using (var mutex = new Mutex(false, @"Local\" + MenuKeyName))
            {
                try
                {
                    if (!mutex.WaitOne(TimeSpan.FromSeconds(10)))
                        throw new InvalidOperationException("另一个窗口正在处理右键菜单，请稍后重试。");
                }
                catch (AbandonedMutexException)
                {
                    // The previous process exited. Ownership and exact contents are checked below.
                }

                try
                {
                    return operation(testRoot ?? Registry.CurrentUser);
                }
                finally
                {
                    mutex.ReleaseMutex();
                }
            }
        }

        private static string ValidateExePath(string path)
        {
            if (string.IsNullOrEmpty(path) || path.IndexOfAny(new[] { '"', '%', '*', '?' }) >= 0)
                throw InvalidExePath();

            string windowsPath = path.Replace('/', '\\');
            bool hasDrive = windowsPath.Length >= 3 && windowsPath[1] == ':' && windowsPath[2] == '\\' &&
                ((windowsPath[0] >= 'A' && windowsPath[0] <= 'Z') || (windowsPath[0] >= 'a' && windowsPath[0] <= 'z'));
            bool isUnc = windowsPath.StartsWith(@"\\", StringComparison.Ordinal) &&
                !windowsPath.StartsWith(@"\\.\", StringComparison.Ordinal) && windowsPath.Split('\\').Length >= 5;
            if (!hasDrive && !isUnc)
                throw InvalidExePath();

            string fullPath;
            try
            {
                fullPath = Path.GetFullPath(windowsPath);
            }
            catch (ArgumentException)
            {
                throw InvalidExePath();
            }
            catch (NotSupportedException)
            {
                throw InvalidExePath();
            }
            catch (PathTooLongException)
            {
                throw InvalidExePath();
            }
            if (!string.Equals(Path.GetExtension(fullPath), ".exe", StringComparison.OrdinalIgnoreCase))
                throw InvalidExePath();
            return fullPath;
        }

        private static ArgumentException InvalidExePath()
        {
            return new ArgumentException("请输入有效的 EXE 绝对路径。右键菜单的程序路径不能含有百分号。", "exePath");
        }

        private static void ValidateSizes(string[] sizes)
        {
            if (sizes == null || sizes.Length == 0)
                throw new ArgumentException("请至少选择一个分辨率。", "sizes");

            if (sizes.Length > Limit)
                throw new ArgumentException("最多可选 14 档，另两项留给日常分辨率和管理入口。", "sizes");
            var unique = new HashSet<string>(StringComparer.Ordinal);
            foreach (string size in sizes)
            {
                string[] dimensions = size == null ? new string[0] : size.Split('x');
                int width;
                int height;
                if (dimensions.Length != 2 ||
                    !int.TryParse(dimensions[0], NumberStyles.None, CultureInfo.InvariantCulture, out width) ||
                    !int.TryParse(dimensions[1], NumberStyles.None, CultureInfo.InvariantCulture, out height) ||
                    width <= 0 || height <= 0 ||
                    size != width.ToString(CultureInfo.InvariantCulture) + "x" + height.ToString(CultureInfo.InvariantCulture))
                    throw new ArgumentException("分辨率格式无效，应使用 1920x1080 这样的数字格式。", "sizes");
                if (!unique.Add(size))
                    throw new ArgumentException("分辨率列表中有重复项目。", "sizes");
            }
        }

        private static MenuState ReadOwnedMenu(RegistryKey shell)
        {
            if (shell == null)
                return null;
            using (RegistryKey menu = shell.OpenSubKey(MenuKeyName))
            {
                if (menu == null)
                    return null;
                if (!Equals(menu.GetValue(OwnerValue), MenuKeyName))
                    throw OwnershipConflict();

                string path = menu.GetValue(PathValue, null, RegistryValueOptions.DoNotExpandEnvironmentNames) as string;
                string[] sizes = menu.GetValue(SizesValue) as string[];
                try
                {
                    path = ValidateExePath(path);
                    ValidateSizes(sizes);
                }
                catch (ArgumentException)
                {
                    throw OwnershipConflict();
                }

                Mode original = ReadMode(menu, "Original", false);
                Mode daily = ReadMode(menu, "Daily", true);
                var baseline = menu.GetValue(ClassicValue, null, RegistryValueOptions.DoNotExpandEnvironmentNames) as string;
                if (baseline != null && !ClassicMenu.Valid(baseline)) throw OwnershipConflict();
                var state = new MenuState(path, sizes, original, daily, baseline);
                EnsureExactContents(menu, state.Contents);
                return state;
            }
        }

        private static Mode ReadMode(RegistryKey menu, string prefix, bool optional)
        {
            object device = menu.GetValue(prefix + "Device", null, RegistryValueOptions.DoNotExpandEnvironmentNames);
            object width = menu.GetValue(prefix + "Width");
            object height = menu.GetValue(prefix + "Height");
            object rate = menu.GetValue(prefix + "Hz");
            if (optional && device == null && width == null && height == null && rate == null)
                return null;
            if (!(width is int) || !(height is int) || !(rate is int) ||
                !ValidMode(device as string, (int)width, (int)height, (int)rate))
                throw OwnershipConflict();
            return new Mode((string)device, (int)width, (int)height, (int)rate);
        }

        private static bool ValidMode(string device, int width, int height, int rate)
        {
            return !string.IsNullOrEmpty(device) && width > 0 && height > 0 && rate >= 0;
        }

        private static InvalidOperationException OwnershipConflict()
        {
            return new InvalidOperationException("已存在同名右键菜单，或菜单的注册表内容已被其他程序修改。为保护现有内容，已停止操作。");
        }

        private static void EnsureExactContents(RegistryKey key, MenuNode expected)
        {
            if (key.ValueCount != expected.Values.Count || key.SubKeyCount != expected.Children.Count)
                throw OwnershipConflict();
            foreach (KeyValuePair<string, object> value in expected.Values)
            {
                if (!MatchesValue(key, value.Key, value.Value))
                    throw OwnershipConflict();
            }
            foreach (KeyValuePair<string, MenuNode> child in expected.Children)
            {
                using (RegistryKey subkey = key.OpenSubKey(child.Key))
                {
                    if (subkey == null)
                        throw OwnershipConflict();
                    EnsureExactContents(subkey, child.Value);
                }
            }
        }

        private static bool MatchesValue(RegistryKey key, string name, object expected)
        {
            object actual = key.GetValue(name, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
            if (actual == null || key.GetValueKind(name) != ValueKind(expected))
                return false;
            string[] expectedList = expected as string[];
            if (expectedList == null)
                return Equals(actual, expected);

            string[] actualList = (string[])actual;
            if (actualList.Length != expectedList.Length)
                return false;
            for (int index = 0; index < expectedList.Length; index++)
            {
                if (!string.Equals(actualList[index], expectedList[index], StringComparison.Ordinal))
                    return false;
            }
            return true;
        }

        private static RegistryValueKind ValueKind(object value)
        {
            if (value is int)
                return RegistryValueKind.DWord;
            if (value is string[])
                return RegistryValueKind.MultiString;
            return RegistryValueKind.String;
        }

        private void ChangeMenu(RegistryKey shell, MenuState previous, MenuState next, ClassicMenu change)
        {
            MenuNode before = previous == null ? null : previous.Contents;
            MenuNode after = next == null ? null : next.Contents;
            bool menuStarted = false;
            try
            {
                // Keep the baseline registered until undo succeeds. Save it before adding overrides.
                if (change.Backup == null) change.Apply();
                menuStarted = true;
                Apply(shell, MenuKeyName, before, after);
                if (change.Backup != null) change.Apply();
                ClassicEnabled = change.Backup != null;
                ClassicChanged = change.Changed;
                ClassicExternal = change.ExternalChange;
            }
            catch (Exception updateError)
            {
                var errors = new List<Exception> { updateError };
                try { change.Undo(); }
                catch (Exception e) { errors.Add(e); }
                if (menuStarted) {
                    try { Apply(shell, MenuKeyName, after, before); }
                    catch (Exception e) { errors.Add(e); }
                }
                if (errors.Count > 1)
                    throw new InvalidOperationException("右键设置未完整恢复。请检查相关项的写入权限后重试。", new AggregateException(errors));
                throw new InvalidOperationException("无法修改右键菜单，已恢复原设置。", updateError);
            }
        }

        private void Apply(RegistryKey parent, string name, MenuNode before, MenuNode after)
        {
            // Accept either version during rollback, including an in-progress combination of both.
            using (RegistryKey existing = parent.OpenSubKey(name, true))
            {
                if (existing != null)
                    EnsureKnownContents(existing, before, after);
            }

            if (after == null)
            {
                using (RegistryKey existing = parent.OpenSubKey(name, true))
                {
                    if (existing == null)
                        return;
                    foreach (KeyValuePair<string, MenuNode> child in before.Children)
                        Apply(existing, child.Key, child.Value, null);
                }
                // Non-recursive deletion protects any unexpected subkey left here.
                parent.DeleteSubKey(name, false);
                return;
            }

            using (RegistryKey key = Create(parent, name))
            {
                foreach (KeyValuePair<string, MenuNode> child in after.Children)
                {
                    MenuNode oldChild = null;
                    if (before != null)
                        before.Children.TryGetValue(child.Key, out oldChild);
                    Apply(key, child.Key, oldChild, child.Value);
                }
                foreach (KeyValuePair<string, object> value in after.Values)
                    key.SetValue(value.Key, value.Value, ValueKind(value.Value));

                if (before == null)
                    return;
                foreach (KeyValuePair<string, MenuNode> child in before.Children)
                {
                    if (!after.Children.ContainsKey(child.Key))
                        Apply(key, child.Key, child.Value, null);
                }
                foreach (string valueName in before.Values.Keys)
                {
                    if (!after.Values.ContainsKey(valueName))
                        key.DeleteValue(valueName, false);
                }
            }
        }

        private static void EnsureKnownContents(RegistryKey key, MenuNode before, MenuNode after)
        {
            foreach (string valueName in key.GetValueNames())
            {
                if (!HasKnownValue(key, valueName, before) && !HasKnownValue(key, valueName, after))
                    throw OwnershipConflict();
            }
            foreach (string childName in key.GetSubKeyNames())
            {
                if ((before == null || !before.Children.ContainsKey(childName)) &&
                    (after == null || !after.Children.ContainsKey(childName)))
                    throw OwnershipConflict();
            }
        }

        private static bool HasKnownValue(RegistryKey key, string name, MenuNode state)
        {
            object value;
            return state != null && state.Values.TryGetValue(name, out value) && MatchesValue(key, name, value);
        }

        private void NotifyExplorer()
        {
            if (testRoot == null)
                SHChangeNotify(AssociationChanged, 0, IntPtr.Zero, IntPtr.Zero);
        }

        [DllImport("shell32.dll")]
        private static extern void SHChangeNotify(int eventId, uint flags, IntPtr item1, IntPtr item2);

        private sealed class MenuNode
        {
            public readonly Dictionary<string, object> Values = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
            public readonly Dictionary<string, MenuNode> Children = new Dictionary<string, MenuNode>(StringComparer.OrdinalIgnoreCase);
        }

        private sealed class MenuState
        {
            public readonly string[] Sizes;
            public readonly MenuNode Contents = new MenuNode();

            public readonly Mode Original;
            public readonly Mode ExplicitDaily;
            public readonly string Path;
            public readonly string ClassicBaseline;
            public MenuState(string exePath, string[] sizes, Mode original, Mode explicitDaily, string classicBaseline)
            {
                Sizes = sizes;
                ClassicBaseline = classicBaseline;
                if (classicBaseline != null) Contents.Values.Add(ClassicValue, classicBaseline);
                Original = original;
                ExplicitDaily = explicitDaily;
                Path = exePath;
                AddMode("Original", original);
                if (explicitDaily != null) AddMode("Daily", explicitDaily);
                string executable = "\"" + exePath + "\"";
                Contents.Values.Add(OwnerValue, MenuKeyName);
                Contents.Values.Add(PathValue, exePath);
                Contents.Values.Add(SizesValue, sizes);
                Contents.Values.Add("MUIVerb", "切换分辨率");
                Contents.Values.Add("Icon", executable + ",0");
                Contents.Values.Add("SubCommands", string.Empty);

                var submenu = new MenuNode();
                Contents.Children.Add("shell", submenu);
                for (int index = 0; index < sizes.Length; index++)
                {
                    string size = sizes[index];
                    string name = index.ToString("D10", CultureInfo.InvariantCulture);
                    MenuNode item = AddVerb(submenu, name, size.Replace("x", " × "), executable + " --switch " + size.Replace('x', ' '));
                    if (index == sizes.Length - 1)
                        item.Values.Add("CommandFlags", SeparatorAfter);
                }
                AddVerb(submenu, "Home", "恢复日常分辨率", executable + " --restore");
                AddVerb(submenu, "Manage", "管理分辨率…", executable);
            }

            private void AddMode(string prefix, Mode mode)
            {
                Contents.Values.Add(prefix + "Device", mode.Device);
                Contents.Values.Add(prefix + "Width", mode.Width);
                Contents.Values.Add(prefix + "Height", mode.Height);
                Contents.Values.Add(prefix + "Hz", mode.Hz);
            }

            private static MenuNode AddVerb(MenuNode menu, string name, string label, string command)
            {
                var item = new MenuNode();
                item.Values.Add("MUIVerb", label);
                var action = new MenuNode();
                action.Values.Add(string.Empty, command);
                item.Children.Add("command", action);
                menu.Children.Add(name, item);
                return item;
            }
        }
    }
}
