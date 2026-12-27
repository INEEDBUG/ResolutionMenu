using System;
using System.Linq;
using System.IO;
using Microsoft.Win32;

namespace ResolutionMenu
{
    internal static class ClassicTests
    {
        private const string ClassA = @"Software\Classes\CLSID\{86ca1aa0-34aa-4e8b-a509-50c905bae2a2}";
        private const string ClassB = @"Software\Classes\CLSID\{51668040-5e31-4023-bbe3-149163bd80f1}";
        private const string InprocA = ClassA + @"\InprocServer32";
        private const string InprocB = ClassB + @"\InprocServer32";
        private const string Exe = @"C:\Resolution Test\ResolutionMenu.exe";
        private const string MenuPath = @"Software\Classes\DesktopBackground\Shell\ResolutionMenu.45C65146EFA44B96A2E8CAFD97BA82FC";
        private static readonly string[] DailyNames = { "DailyDevice", "DailyWidth", "DailyHeight", "DailyHz" };
        private static readonly Mode DailyChoice = new Mode("test primary", 1280, 720, 60);
        private static readonly Mode Original = new Mode("test primary", 2560, 1440, 144);
        private static readonly Mode Current = new Mode("test primary", 1920, 1080, 120);
        private static readonly string[] Sizes = { "1920x1080", "2560x1440" };

        internal static void Run()
        {
            WithRegistry(TestInterruptedApply);
            WithRegistry(TestDrift);
            WithRegistry(TestUpgrade);
            WithRegistry(root => TestEnabledUpgrade(root, "v1.1.0"));
            WithRegistry(root => TestEnabledUpgrade(root, "v1.2.0"));
            WithRegistry(TestDailyState);
            WithRegistry(TestLifecycle);
            WithRegistry(TestPreservesExistingKeys);
            WithRegistry(TestPreservesLaterKeys);
            WithRegistry(root => TestConflict(root, InprocA, InprocB, "foreign server", RegistryValueKind.String));
            WithRegistry(root => TestConflict(root, InprocB, InprocA, 0, RegistryValueKind.DWord));
            Console.WriteLine("PASS isolated classic menu opt-in, restore, and conflict handling");
        }

        private static void TestInterruptedApply(RegistryKey root)
        {
            var plan = new ClassicMenu(root, RegistryOptions.Volatile, null, true);
            using (var key = Create(root, InprocB)) key.SetValue("", "concurrent");
            bool refused = false;
            try { plan.Apply(); }
            catch (InvalidOperationException) { refused = true; }
            Assert(refused, "Concurrent second change must interrupt apply");
            AssertValue(root, InprocA, "", "", RegistryValueKind.String);
            plan.Undo();
            AssertAbsent(root, ClassA);
            AssertValue(root, InprocB, "", "concurrent", RegistryValueKind.String);
        }

        private static void TestDrift(RegistryKey root)
        {
            using (var key = Create(root, InprocA)) key.SetValue("", "");
            var store = new MenuStore(root);
            store.Save(Exe, Sizes, Original, true);
            using (var key = root.OpenSubKey(InprocA, true)) key.DeleteValue("");
            bool refused = false;
            try { store.Save(Exe, Sizes, Current, true); }
            catch (InvalidOperationException) { refused = true; }
            Assert(refused, "An existing override removed outside the tool must not be silently recreated.");
            using (var key = root.OpenSubKey(InprocB, true)) key.SetValue("", "other");
            store.Remove();
            using (var key = root.OpenSubKey(InprocA)) Assert(!key.GetValueNames().Contains(""), "Keep external removal");
            AssertValue(root, InprocB, "", "other", RegistryValueKind.String);
        }

        private static void TestUpgrade(RegistryKey root)
        {
            string bin = AppDomain.CurrentDomain.BaseDirectory;
            string old = Path.Combine(bin, "v1.0", "ResolutionMenu.exe");
            if (!File.Exists(old)) {
                Console.WriteLine("SKIP optional v1.0 upgrade fixture (no archived binary)");
                return;
            }
            string folder = Path.Combine(bin, "upgrade-" + Guid.NewGuid().ToString("N"));
            string source = Path.Combine(bin, "ResolutionMenu.exe");
            var store = new MenuStore(root);
            var installed = new InstalledCopy(source, folder);
            Directory.CreateDirectory(folder);
            File.Copy(old, installed.Target);
            store.Save(installed.Target, Sizes, Original, false);
            using (var key = Create(root, InprocB)) key.SetValue("", "external");
            bool refused = false;
            try { installed.Save(store, Sizes, Current, true); }
            catch (InvalidOperationException) { refused = true; }
            Assert(refused && File.ReadAllBytes(old).SequenceEqual(File.ReadAllBytes(installed.Target)), "Upgrade rollback");
            Assert(!store.ClassicEnabled && Directory.GetFiles(folder).Length==1, "Clean rollback");
            using (var key = root.OpenSubKey(InprocB, true)) key.DeleteValue("");
            installed.Save(store, Sizes, Current, true);
            Assert(store.Read().SequenceEqual(Sizes) && store.ClassicEnabled && store.Original.Width==Original.Width,
                "Upgrade preserves daily mode and selections");
            Assert(File.ReadAllBytes(source).SequenceEqual(File.ReadAllBytes(installed.Target)), "Upgrade bytes");
            AssertEnabled(root);
            installed.Remove(store);
            AssertAbsent(root, ClassA);
            Assert(!Directory.Exists(folder) && store.Read().Length==0, "Upgrade/reset cleanup");
            Console.WriteLine("PASS 1.0 to current upgrade, failed save rollback, and reset in a private fixture");
        }


        private static void TestEnabledUpgrade(RegistryKey root, string version)
        {
            string bin = AppDomain.CurrentDomain.BaseDirectory;
            string old = Path.Combine(bin, version, "ResolutionMenu.exe");
            if (!File.Exists(old)) {
                Console.WriteLine("SKIP optional {0} upgrade fixture (no archived binary)", version);
                return;
            }

            string folder = Path.Combine(bin, "upgrade-" + Guid.NewGuid().ToString("N"));
            string source = Path.Combine(bin, "ResolutionMenu.exe");
            var installed = new InstalledCopy(source, folder);
            var store = new MenuStore(root);
            Directory.CreateDirectory(folder);
            File.Copy(old, installed.Target);
            SaveLegacyMenu(root, store, installed.Target);

            bool refused = false;
            try { installed.Save(store, new[] { "invalid" }, Current, true, DailyChoice); }
            catch (ArgumentException error) { refused = error.ParamName == "sizes"; }
            Assert(refused && File.ReadAllBytes(old).SequenceEqual(File.ReadAllBytes(installed.Target)), version + " failed upgrade restored the old binary.");
            Assert(Directory.GetFiles(folder).Length == 1, version + " failed upgrade removed temporary files.");
            AssertMenu(new MenuStore(root), true, installed.Target);
            AssertEnabled(root);

            installed.Save(store, Sizes, Current, true, DailyChoice);
            Assert(File.ReadAllBytes(source).SequenceEqual(File.ReadAllBytes(installed.Target)), version + " upgrade installed current bytes.");
            Assert(Directory.GetFiles(folder).Length == 1, version + " upgrade removed temporary files.");
            AssertMenu(new MenuStore(root), true, installed.Target, DailyChoice);
            AssertEnabled(root);

            bool callbackRan = false;
            var callbackFailure = new InvalidOperationException("Simulated reset callback failure");
            try {
                installed.Remove(store, () =>
                {
                    var reloaded = new MenuStore(root);
                    Assert(reloaded.Read().Length == 0 && reloaded.Original == null && reloaded.Daily == null,
                        "Reset clears both modes before calling back.");
                    AssertAbsent(root, ClassA);
                    AssertAbsent(root, ClassB);
                    Assert(File.Exists(installed.Target), "Reset calls back before removing the local copy.");
                    callbackRan = true;
                    throw callbackFailure;
                });
            } catch (InvalidOperationException error) {
                if (!ReferenceEquals(error, callbackFailure)) throw;
            }
            Assert(callbackRan && !Directory.Exists(folder), "Reset cleans up even when its callback fails.");
            Console.WriteLine("PASS {0} upgrade, separate daily mode, rollback, and reset in a private fixture", version);
        }

        private static void TestDailyState(RegistryKey root)
        {
            var store = new MenuStore(root);
            SaveLegacyMenu(root, store, Exe);
            AssertMenu(new MenuStore(root), true);

            store.Save(Exe, Sizes, Current, true, DailyChoice);
            AssertMenu(new MenuStore(root), true, Exe, DailyChoice);
            store.Save(Exe, Sizes, Current, true);
            AssertMenu(new MenuStore(root), true, Exe, DailyChoice);
            store.Save(Exe, Sizes, DailyChoice, true, Current);
            AssertMenu(new MenuStore(root), true, Exe, Current);

            using (RegistryKey menu = root.OpenSubKey(MenuPath, true))
                menu.DeleteValue("DailyHeight");

            ExpectMenuConflict(() => new MenuStore(root).Read());
            ExpectMenuConflict(() => store.Save(Exe, Sizes, Current, false, DailyChoice));
            ExpectMenuConflict(() => store.Remove());
            using (RegistryKey menu = root.OpenSubKey(MenuPath, true))
            {
                Assert(!menu.GetValueNames().Contains("DailyHeight"), "Failed operations preserved the incomplete daily registry entry.");
                menu.SetValue("DailyHeight", Current.Height, RegistryValueKind.DWord);
            }
            AssertMenu(new MenuStore(root), true, Exe, Current);
            AssertEnabled(root);

            store.Remove();
            Assert(store.Read().Length == 0 && store.Original == null && store.Daily == null, "Removal clears original and daily modes.");
            AssertAbsent(root, MenuPath);
        }

        private static void SaveLegacyMenu(RegistryKey root, MenuStore store, string path)
        {
            store.Save(path, Sizes, Original, true, DailyChoice);
            using (RegistryKey menu = root.OpenSubKey(MenuPath, true))
            {
                foreach (string name in DailyNames)
                    menu.DeleteValue(name);
            }
        }

        private static void ExpectMenuConflict(Action action)
        {
            try { action(); }
            catch (InvalidOperationException) { return; }
            throw new Exception("Incomplete daily registry entry was accepted.");
        }

        private static void TestLifecycle(RegistryKey root)
        {
            var store = new MenuStore(root);
            store.Save(Exe, Sizes, Original, true);
            AssertMenu(new MenuStore(root), true);
            AssertEnabled(root);

            store.Save(Exe, Sizes, Current, true);
            AssertMenu(new MenuStore(root), true);
            AssertEnabled(root);

            store.Save(Exe, Sizes, Current, false);
            AssertMenu(new MenuStore(root), false);
            AssertAbsent(root, ClassA);
            AssertAbsent(root, ClassB);

            store.Save(Exe, Sizes, Current, true);
            AssertEnabled(root);
            var reloaded = new MenuStore(root);
            reloaded.Remove();
            Assert(reloaded.Read().Length == 0 && !reloaded.ClassicEnabled, "Reset removed menu and classic opt-in.");
            AssertAbsent(root, ClassA);
            AssertAbsent(root, ClassB);
        }

        private static void TestPreservesExistingKeys(RegistryKey root)
        {
            using (RegistryKey server = Create(root, InprocA))
                server.SetValue("", "", RegistryValueKind.String);
            using (RegistryKey parent = Create(root, ClassB))
                parent.SetValue("OriginalName", "original class");
            using (RegistryKey nested = Create(root, InprocB + @"\OriginalChild"))
                nested.SetValue("Data", 73, RegistryValueKind.DWord);
            using (RegistryKey server = root.OpenSubKey(InprocB, true))
                server.SetValue("OriginalName", "original server");

            var store = new MenuStore(root);
            store.Save(Exe, Sizes, Original, true);
            AssertEnabled(root);

            using (RegistryKey sibling = Create(root, ClassA + @"\AddedLater"))
                sibling.SetValue("Data", "later sibling");
            using (RegistryKey server = root.OpenSubKey(InprocB, true))
                server.SetValue("AddedLater", "later value");

            store.Save(Exe, Sizes, Current, false);
            AssertMenu(new MenuStore(root), false);
            AssertOriginalValues(root);

            store.Save(Exe, Sizes, Current, true);
            new MenuStore(root).Remove();
            AssertOriginalValues(root);
        }

        private static void AssertOriginalValues(RegistryKey root)
        {
            AssertValue(root, InprocA, "", "", RegistryValueKind.String);
            AssertValue(root, ClassA + @"\AddedLater", "Data", "later sibling", RegistryValueKind.String);
            AssertValue(root, ClassB, "OriginalName", "original class", RegistryValueKind.String);
            AssertValue(root, InprocB, "OriginalName", "original server", RegistryValueKind.String);
            AssertValue(root, InprocB, "AddedLater", "later value", RegistryValueKind.String);
            AssertValue(root, InprocB + @"\OriginalChild", "Data", 73, RegistryValueKind.DWord);
            using (RegistryKey server = root.OpenSubKey(InprocB))
                Assert(server != null && !server.GetValueNames().Contains(""), "Restore preserved the missing default.");
        }

        private static void TestPreservesLaterKeys(RegistryKey root)
        {
            var store = new MenuStore(root);
            store.Save(Exe, Sizes, Original, true);

            using (RegistryKey sibling = Create(root, ClassA + @"\AddedLater"))
                sibling.SetValue("Data", "later sibling");
            using (RegistryKey server = root.OpenSubKey(InprocB, true))
                server.SetValue("AddedLater", "later value");

            store.Remove();
            AssertAbsent(root, InprocA);
            AssertValue(root, ClassA + @"\AddedLater", "Data", "later sibling", RegistryValueKind.String);
            AssertValue(root, InprocB, "AddedLater", "later value", RegistryValueKind.String);
            using (RegistryKey server = root.OpenSubKey(InprocB))
                Assert(server != null && !server.GetValueNames().Contains(""), "Reset removed only the created default.");
        }

        private static void TestConflict(RegistryKey root, string conflict, string other, object value, RegistryValueKind kind)
        {
            var store = new MenuStore(root);
            store.Save(Exe, Sizes, Original, false);
            using (RegistryKey server = Create(root, conflict))
                server.SetValue("", value, kind);

            bool refused = false;
            try
            {
                store.Save(@"C:\Resolution Test\Other.exe", new[] { "1280x720" }, Current, true);
            }
            catch (InvalidOperationException)
            {
                refused = true;
            }

            Assert(refused, "Enabling with a conflicting server default was refused.");
            AssertMenu(new MenuStore(root), false);
            AssertValue(root, conflict, "", value, kind);
            AssertAbsent(root, other);
        }

        private static void WithRegistry(Action<RegistryKey> test)
        {
            string path = @"Software\ResolutionMenuTests_" + Guid.NewGuid().ToString("N");
            try
            {
                using (RegistryKey root = Create(Registry.CurrentUser, path))
                    test(root);
            }
            finally
            {
                Registry.CurrentUser.DeleteSubKeyTree(path, false);
            }
        }

        private static RegistryKey Create(RegistryKey parent, string path)
        {
            return parent.CreateSubKey(path, RegistryKeyPermissionCheck.ReadWriteSubTree, RegistryOptions.Volatile);
        }

        private static void AssertMenu(MenuStore store, bool enabled, string path = Exe, Mode daily = null)
        {
            Assert(store.Read().SequenceEqual(Sizes) && store.InstalledPath == path && store.ClassicEnabled == enabled,
                "Saved menu selection, executable, and classic opt-in persisted.");
            Mode savedOriginal = store.Original;
            Assert(savedOriginal != null && savedOriginal.Device == Original.Device && savedOriginal.Width == Original.Width &&
                savedOriginal.Height == Original.Height && savedOriginal.Hz == Original.Hz, "The original mode was preserved.");
            Mode expected = daily ?? Original;
            Mode savedDaily = store.Daily;
            Assert(savedDaily != null && savedDaily.Device == expected.Device && savedDaily.Width == expected.Width &&
                savedDaily.Height == expected.Height && savedDaily.Hz == expected.Hz, "The daily mode persisted independently.");
        }

        private static void AssertEnabled(RegistryKey root)
        {
            AssertValue(root, InprocA, "", "", RegistryValueKind.String);
            AssertValue(root, InprocB, "", "", RegistryValueKind.String);
        }

        private static void AssertValue(RegistryKey root, string path, string name, object expected, RegistryValueKind kind)
        {
            using (RegistryKey key = root.OpenSubKey(path))
                Assert(key != null && Equals(key.GetValue(name), expected) && key.GetValueKind(name) == kind,
                    "Expected registry value and kind at " + path + ".");
        }

        private static void AssertAbsent(RegistryKey root, string path)
        {
            using (RegistryKey key = root.OpenSubKey(path))
                Assert(key == null, "Expected registry key absent at " + path + ".");
        }

        private static void Assert(bool condition, string detail)
        {
            if (!condition)
                throw new Exception(detail);
        }
    }
}
