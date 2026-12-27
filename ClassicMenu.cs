using System;
using System.Linq;
using System.Collections.Generic;
using Microsoft.Win32;

namespace ResolutionMenu
{
    // Only the two per-user default values are in scope. Existing values are never overwritten.
    internal sealed class ClassicMenu
    {
        private const string Parent = @"Software\Classes\CLSID\";
        private const string Server = @"\InprocServer32";
        private static readonly string[] Classes = {
            Parent + "{86ca1aa0-34aa-4e8b-a509-50c905bae2a2}",
            Parent + "{51668040-5e31-4023-bbe3-149163bd80f1}"
        };
        // The backup distinguishes a missing class, missing server, missing value and an existing override.
        private const char MissingClass = 'A', MissingServer = 'B', MissingValue = 'C', Empty = 'E', Other = 'X';
        private readonly RegistryKey root;
        private readonly RegistryOptions options;
        private readonly string original, before;
        private readonly bool[] touched = new bool[Classes.Length];
        internal readonly string Backup;
        internal bool Changed { get { return touched.Any(t => t); } }
        internal bool ExternalChange { get; private set; }

        internal static bool Valid(string value)
        {
            return value != null && value.Length == Classes.Length && value.All(c => "ABCE".Contains(c));
        }

        internal ClassicMenu(RegistryKey root, RegistryOptions options, string original, bool enable)
        {
            this.root = root;
            this.options = options;
            this.original = original;
            if (original == null && !enable) return;
            before = new string(Classes.Select(State).ToArray());
            if (enable) {
                if (before.Contains(Other))
                    throw new InvalidOperationException("系统已有其他程序的右键设置，未覆盖。请取消勾选经典菜单后再保存。");
                if (original != null && Enumerable.Range(0, Classes.Length).Any(i => original[i] == Empty && before[i] != Empty))
                    throw new InvalidOperationException("原有的经典菜单设置已在外部移除。请先取消勾选并保存，再按需启用。");
                Backup = original ?? before;
            }
        }

        char State(string path)
        {
            using (var cls = root.OpenSubKey(path)) {
                if (cls == null) return MissingClass;
                using (var server = cls.OpenSubKey("InprocServer32")) {
                    if (server == null) return MissingServer;
                    if (!server.GetValueNames().Contains("")) return MissingValue;
                    return server.GetValueKind("") == RegistryValueKind.String && Equals(server.GetValue(""), "")
                        ? Empty : Other;
                }
            }
        }

        internal void Apply()
        {
            if (before == null) return;
            for (int i = 0; i < Classes.Length; i++) {
                string path = Classes[i];
                if (Backup == null && original[i] == Empty) continue;
                if (State(path) != before[i])
                    throw new InvalidOperationException("右键设置刚刚发生了变化，请重新打开程序。");
                if (Backup != null) {
                    if (before[i] == Empty) continue;
                    touched[i] = true;
                    WriteEmpty(path);
                } else if (before[i] == Empty) {
                    touched[i] = true;
                    Restore(path, original[i]);
                } else if (before[i] == Other) {
                    ExternalChange = true;
                }
            }
        }

        internal void Undo()
        {
            var errors = new List<Exception>();
            for (int i = Classes.Length - 1; i >= 0; i--) {
                if (!touched[i]) continue;
                try {
                    if (State(Classes[i]) == before[i]) continue;
                    if (before[i] == Empty) WriteEmpty(Classes[i]);
                    else Restore(Classes[i], before[i]);
                } catch (Exception e) { errors.Add(e); }
            }
            if (errors.Count != 0) throw new AggregateException(errors);
        }

        void WriteEmpty(string path)
        {
            using (var key = root.CreateSubKey(path + Server, RegistryKeyPermissionCheck.Default, options)) {
                if (!key.GetValueNames().Contains(""))
                    key.SetValue("", "", RegistryValueKind.String);
                if (State(path) != Empty) throw new InvalidOperationException("无法确认经典菜单设置已生效。");
            }
        }

        void Restore(string path, char baseline)
        {
            string fullPath = path + Server;
            if (State(path) == Empty) {
                using (var key = root.OpenSubKey(fullPath, true)) {
                    if (key != null && key.GetValueKind("") == RegistryValueKind.String && Equals(key.GetValue(""), ""))
                        key.DeleteValue("", false);
                }
            }
            if (baseline == MissingClass || baseline == MissingServer) DeleteIfEmpty(fullPath);
            if (baseline == MissingClass) DeleteIfEmpty(path);
            if (State(path) == Empty) throw new InvalidOperationException("未能撤销经典菜单设置。");
        }

        void DeleteIfEmpty(string path)
        {
            using (var key = root.OpenSubKey(path)) {
                if (key == null || key.ValueCount != 0 || key.SubKeyCount != 0) return;
            }
            root.DeleteSubKey(path, false);
        }
    }
}