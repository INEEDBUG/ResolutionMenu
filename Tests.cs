using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Microsoft.Win32;

namespace ResolutionMenu
{
    internal static class Tests
    {
        private const string ShellPath = @"Software\Classes\DesktopBackground\Shell";
        private const string MenuName = "ResolutionMenu.45C65146EFA44B96A2E8CAFD97BA82FC";
        private const string Executable = @"C:\Resolution Test\中文目录\分辨率菜单.exe";
        private const string AlternateExecutable = @"C:\Resolution Test\备用目录\分辨率菜单.exe";
        private static readonly Mode Home = new Mode("test primary", 2560, 1440, 144);
        private static readonly Mode Game = new Mode("test primary", 1920, 1080, 120);

        [STAThread]
        private static int Main(string[] args)
        {
            if (args.SequenceEqual(new[] { "--restart-fixture" })) {
                System.Threading.Thread.Sleep(10000);
                return 0;
            }
            try { return Run(); }
            catch (Exception ex) { Console.Error.WriteLine(ex.GetType().Name + ": " + ex.Message); return 1; }
        }
        static int Run()
        {
            RestartTests.Run();
            ClassicTests.Run();
            TestMenuStore();
            Console.WriteLine("PASS isolated menu creation, update, removal, and ownership checks");

            TestChoose();
            TestSwitch();
            Console.WriteLine("PASS argument handling, confirmation, and rollback with simulated modes");

            int count = TestLiveDisplay();
            Console.WriteLine("PASS primary display validation for {0} available modes without switching", count);
            UiTests.Run();
            return 0;
        }

        private static void TestMenuStore()
        {
            string testPath = @"Software\ResolutionMenuTests_" + Guid.NewGuid().ToString("N");
            try
            {
                using (RegistryKey root = Registry.CurrentUser.CreateSubKey(testPath, RegistryKeyPermissionCheck.ReadWriteSubTree, RegistryOptions.Volatile))
                {
                    var store = new MenuStore(root);
                    Assert(store.Read().Length == 0 && store.Original == null && store.InstalledPath == null, "New store is empty.");
                    store.Remove();

                    string[] firstSizes = { "1920x1080", "2560x1440", "1280x720" };
                    string[] revisedSizes = { "1280x720", "1920x1080" };
                    store.Save(Executable, firstSizes, Home);
                    AssertStored(root, Executable, firstSizes, Home);

                    store.Save(AlternateExecutable, revisedSizes, Game);
                    AssertStored(root, AlternateExecutable, revisedSizes, Home);

                    TestInvalidMenuInput(store);
                    AssertStored(root, AlternateExecutable, revisedSizes, Home);

                    using (RegistryKey menu = root.OpenSubKey(ShellPath + "\\" + MenuName, true))
                        menu.SetValue("ForeignValue", "preserved");

                    Expect<InvalidOperationException>(() => store.Read(), "Modified menu read");
                    Expect<InvalidOperationException>(() => store.Save(Executable, firstSizes, Home), "Modified menu save");
                    Expect<InvalidOperationException>(() => store.Remove(), "Modified menu removal");
                    using (RegistryKey menu = root.OpenSubKey(ShellPath + "\\" + MenuName, true))
                    {
                        Assert(Equals(menu.GetValue("ForeignValue"), "preserved"), "Modified menu value was preserved.");
                        menu.DeleteValue("ForeignValue");
                    }
                    AssertStored(root, AlternateExecutable, revisedSizes, Home);

                    using (RegistryKey neighbor = root.CreateSubKey(ShellPath + @"\AnotherApp", RegistryKeyPermissionCheck.ReadWriteSubTree, RegistryOptions.Volatile))
                        neighbor.SetValue("MUIVerb", "unrelated");

                    store.Remove();
                    store.Remove();
                    Assert(store.Read().Length == 0 && store.Original == null && store.InstalledPath == null, "Removed menu is empty.");
                    using (RegistryKey shell = root.OpenSubKey(ShellPath))
                    {
                        Assert(!shell.GetSubKeyNames().Contains(MenuName), "Removed menu key is absent.");
                        using (RegistryKey neighbor = shell.OpenSubKey("AnotherApp"))
                            Assert(Equals(neighbor.GetValue("MUIVerb"), "unrelated"), "Unrelated menu was preserved.");
                    }

                    store.Save(Executable, revisedSizes, Game);
                    AssertStored(root, Executable, revisedSizes, Game);
                    store.Remove();

                    using (RegistryKey foreign = root.CreateSubKey(ShellPath + "\\" + MenuName, RegistryKeyPermissionCheck.ReadWriteSubTree, RegistryOptions.Volatile))
                        foreign.SetValue("MUIVerb", "foreign");

                    Expect<InvalidOperationException>(() => store.Read(), "Same-name foreign menu read");
                    Expect<InvalidOperationException>(() => store.Save(Executable, firstSizes, Home), "Same-name foreign menu save");
                    Expect<InvalidOperationException>(() => store.Remove(), "Same-name foreign menu removal");
                    using (RegistryKey foreign = root.OpenSubKey(ShellPath + "\\" + MenuName))
                        Assert(foreign.ValueCount == 1 && foreign.SubKeyCount == 0 && Equals(foreign.GetValue("MUIVerb"), "foreign"),
                            "Same-name foreign menu was preserved.");
                }
            }
            finally
            {
                Registry.CurrentUser.DeleteSubKeyTree(testPath, false);
            }
        }

        private static void AssertStored(RegistryKey root, string executable, string[] sizes, Mode original)
        {
            var store = new MenuStore(root);
            Assert(store.Read().SequenceEqual(sizes) && store.InstalledPath == executable && SameMode(store.Original, original),
                "Stored selection, order, path, and original mode round-trip.");

            string quotedExecutable = "\"" + executable + "\"";
            using (RegistryKey menu = root.OpenSubKey(ShellPath + "\\" + MenuName))
            using (RegistryKey submenu = menu.OpenSubKey("shell"))
            {
                Assert(Equals(menu.GetValue("MUIVerb"), "切换分辨率") && Equals(menu.GetValue("Icon"), quotedExecutable + ",0") &&
                    Equals(menu.GetValue("SubCommands"), ""), "Parent label, icon, and cascade.");
                string[] orderedNames = Enumerable.Range(0, sizes.Length)
                    .Select(index => index.ToString("D10", CultureInfo.InvariantCulture)).Concat(new[] { "Home", "Manage" }).ToArray();
                Assert(submenu.GetSubKeyNames().OrderBy(name => name, StringComparer.Ordinal).SequenceEqual(orderedNames),
                    "Expected item count, names, and sort order.");

                for (int index = 0; index < sizes.Length; index++)
                {
                    AssertVerb(submenu, orderedNames[index], sizes[index].Replace("x", " × "),
                        quotedExecutable + " --switch " + sizes[index].Replace('x', ' '), index == sizes.Length - 1);
                }
                AssertVerb(submenu, "Home", "恢复日常分辨率", quotedExecutable + " --restore", false);
                AssertVerb(submenu, "Manage", "管理分辨率…", quotedExecutable, false);
            }
        }

        private static void AssertVerb(RegistryKey submenu, string name, string label, string command, bool separator)
        {
            using (RegistryKey item = submenu.OpenSubKey(name))
            using (RegistryKey action = item.OpenSubKey("command"))
            {
                Assert(Equals(item.GetValue("MUIVerb"), label), "Verb label.");
                Assert(Equals(action.GetValue(""), command) && action.GetValueKind("") == RegistryValueKind.String,
                    "Command path quoting and arguments.");
                Assert(Equals(item.GetValue("CommandFlags"), separator ? (object)0x40 : null), "Separator placement.");
            }
        }

        private static void TestInvalidMenuInput(MenuStore store)
        {
            foreach (string path in new[] { null, "relative.exe", @"C:\test.txt", @"C:\%TEMP%\test.exe", "C:\\a\"b.exe" })
            {
                var error = Expect<ArgumentException>(() => store.Save(path, new[] { "1920x1080" }, Home), "Invalid executable path");
                Assert(error.ParamName == "exePath", "Invalid path parameter is identified.");
            }

            var invalidSelections = new[]
            {
                null, new string[0], new[] { "1920x1080", "1920x1080" }, new[] { "0x1080" },
                new[] { "01920x1080" }, new[] { "1920X1080" }, new[] { "2147483648x1080" }, new string[] { null }
            };
            foreach (string[] sizes in invalidSelections)
            {
                var error = Expect<ArgumentException>(() => store.Save(Executable, sizes, Home), "Invalid resolution selection");
                Assert(error.ParamName == "sizes", "Invalid selection parameter is identified.");
            }
        }

        private static void TestChoose()
        {
            string[] args = { "--switch", "1920", "1080" };
            string[] saved = { "1920x1080" };
            Mode[] modes = { Home, Game };
            Assert(ReferenceEquals(Program.Choose(args, saved, modes), Game), "Saved supported mode is selected from current modes.");
            Expect<ArgumentException>(() => Program.Choose(new[] { "--switch", "1920" }, saved, modes), "Missing argument");
            Expect<ArgumentException>(() => Program.Choose(new[] { "--unknown", "1920", "1080" }, saved, modes), "Unknown command");
            Expect<InvalidOperationException>(() => Program.Choose(args, new[] { "2560x1440" }, modes), "Removed shortcut");
            Expect<InvalidOperationException>(() => Program.Choose(args, saved, new[] { Home }), "Saved mode no longer supported");
        }

        private static void TestSwitch()
        {
            var calls = new List<string>();
            Action<Mode> validate = mode =>
            {
                Assert(ReferenceEquals(mode, Game), "Validation receives the target.");
                calls.Add("validate");
            };
            Action<Mode> apply = mode =>
            {
                Assert(ReferenceEquals(mode, Game) || ReferenceEquals(mode, Home), "Apply receives the target or the original mode.");
                calls.Add(ReferenceEquals(mode, Game) ? "apply target" : "restore original");
            };
            Func<Mode, bool> keep = mode =>
            {
                Assert(ReferenceEquals(mode, Game), "Confirmation receives the target.");
                calls.Add("confirm");
                return true;
            };

            Assert(Program.Switch(Home, Game, validate, apply, keep), "Confirmed switch succeeds.");
            AssertCalls(calls, "validate", "apply target", "confirm");
            Assert(!Program.Switch(Home, Game, validate, apply, mode => { calls.Add("timeout"); return false; }),
                "Unconfirmed switch returns false.");
            AssertCalls(calls, "validate", "apply target", "timeout", "restore original");

            Assert(Program.Switch(Home, new Mode(Home.Device, Home.Width, Home.Height, Home.Hz), validate, apply, keep),
                "Already active mode succeeds.");
            AssertCalls(calls);
            Expect<InvalidOperationException>(() => Program.Switch(Home, null, validate, apply, keep), "Missing target");
            Expect<InvalidOperationException>(() => Program.Switch(Home, new Mode("test secondary", Game.Width, Game.Height, Game.Hz),
                validate, apply, keep), "Wrong display");
            AssertCalls(calls);

            var stale = new InvalidOperationException("Simulated stale mode");
            var rejected = Expect<InvalidOperationException>(() => Program.Switch(Home, Game, mode =>
            {
                validate(mode);
                throw stale;
            }, apply, keep), "Validation failure");
            Assert(ReferenceEquals(rejected, stale), "Validation failure is reported.");
            AssertCalls(calls, "validate");

            var switchError = new InvalidOperationException("Simulated switch failure");
            var reported = Expect<InvalidOperationException>(() => Program.Switch(Home, Game, validate, mode =>
            {
                apply(mode);
                if (ReferenceEquals(mode, Game))
                    throw switchError;
            }, keep), "Apply failure");
            Assert(ReferenceEquals(reported, switchError), "Apply failure is reported after restoration.");
            AssertCalls(calls, "validate", "apply target", "restore original");

            var restoreError = new InvalidOperationException("Simulated restore failure");
            var failed = Expect<InvalidOperationException>(() => Program.Switch(Home, Game, validate, mode =>
            {
                apply(mode);
                if (ReferenceEquals(mode, Home))
                    throw restoreError;
            }, mode => false), "Restore failure");
            Assert(ReferenceEquals(failed.InnerException, restoreError) && failed.Message.Contains(Program.Label(Home)),
                "Restore failure identifies the original resolution and preserves the error.");
            AssertCalls(calls, "validate", "apply target", "restore original");
        }

        private static int TestLiveDisplay()
        {
            Mode before = Display.Current();
            var daily = new List<Mode>();
            List<Mode> modes = Display.Available(daily);
            Assert(daily.Any(mode => SameMode(mode, before)), "Daily modes include the active primary mode.");
            Assert(daily.All(m => m.Device == before.Device) &&
                daily.Select(m => new { m.Width, m.Height, m.Hz }).Distinct().Count() == daily.Count,
                "Daily mode device and uniqueness checks.");
            foreach (var option in daily) Display.Validate(option);
            Console.WriteLine("PASS {0} distinct daily resolution and refresh rate pairs (validation only)", daily.Count);
            Assert(modes.Any(mode => SameMode(mode, before)), "Available modes include the active primary mode.");
            Assert(modes.All(mode => mode.Device == before.Device), "Available modes belong to the primary display.");
            Assert(modes.Select(Program.Key).Distinct().Count() == modes.Count, "Available resolutions are unique.");
            foreach (Mode mode in modes)
                Display.Validate(mode);

            Mode after = Display.Current();
            Assert(SameMode(before, after), "Primary display resolution and refresh stayed unchanged.");
            var first = before.Snapshot.Value;
            var last = after.Snapshot.Value;
            Assert(first.PositionX == last.PositionX && first.PositionY == last.PositionY && first.Orientation == last.Orientation &&
                first.BitsPerPixel == last.BitsPerPixel && first.DisplayFlags == last.DisplayFlags && first.FixedOutput == last.FixedOutput,
                "Primary display configuration stayed unchanged.");
            return modes.Count;
        }

        private static bool SameMode(Mode first, Mode second)
        {
            return first != null && second != null && first.Device == second.Device &&
                first.Width == second.Width && first.Height == second.Height && first.Hz == second.Hz;
        }

        private static void AssertCalls(List<string> actual, params string[] expected)
        {
            Assert(actual.SequenceEqual(expected), "Switch call order. Expected " + string.Join(", ", expected) +
                ". Received " + string.Join(", ", actual) + ".");
            actual.Clear();
        }

        private static T Expect<T>(Action action, string caseName) where T : Exception
        {
            try
            {
                action();
            }
            catch (T error)
            {
                return error;
            }
            throw new Exception(caseName + " did not throw " + typeof(T).Name + ".");
        }

        private static void Assert(bool condition, string detail)
        {
            if (!condition)
                throw new Exception(detail);
        }
    }
}
