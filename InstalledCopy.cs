using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;

namespace ResolutionMenu
{
    // The registration always points to a local, stable path, independent of the downloaded file.
    internal sealed class InstalledCopy
    {
        internal const string VersionOne = "F11E6824379CA334B189AE255C23127A94F23EBFB5E996B0DD01EEEB030BA539";
        internal const string VersionOneOne = "2820AE448E50720672F3D1B9D53720ABB9F8B2F493588C8AE76D4941692B76AE";
        internal const string VersionOneTwo = "B19098C2764103D4576EB7AD9177BBAEBF0A44F95243FEB00452AD1E682774AA";
        private readonly string source, folder;
        internal readonly string Target;
        internal string CleanupWarning { get; private set; }
        internal InstalledCopy() : this(Assembly.GetExecutingAssembly().Location,
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ResolutionMenu")) {}
        internal InstalledCopy(string source, string folder)
        {
            this.source = source;
            this.folder = folder;
            Target = Path.Combine(folder, "ResolutionMenu.exe");
        }

        static string Hash(string path)
        {
            using (var sha = SHA256.Create())
            using (var file = File.OpenRead(path))
                return BitConverter.ToString(sha.ComputeHash(file)).Replace("-", "");
        }

        static bool IsReleasedVersion(string hash)
        {
            return hash == VersionOne || hash == VersionOneOne || hash == VersionOneTwo;
        }

        private void CheckPath()
        {
            if ((Directory.Exists(folder) && (File.GetAttributes(folder) & FileAttributes.ReparsePoint) != 0)
                || (File.Exists(Target) && (File.GetAttributes(Target) & FileAttributes.ReparsePoint) != 0))
                throw new IOException("应用目录包含重定向，请先检查目录。");
        }

        internal void Save(MenuStore store, string[] sizes, Mode current, bool classic = false, Mode daily = null)
        {
            CleanupWarning = null;
            CheckPath();
            var existing = store.Read();
            bool created = false;
            string hash = Hash(source);
            if (File.Exists(Target)) {
                bool registered = existing.Length != 0 && Target.Equals(store.InstalledPath, StringComparison.OrdinalIgnoreCase);
                string installed = Hash(Target);
                if (registered && IsReleasedVersion(installed) && installed != hash) {
                    Upgrade(store, sizes, current, classic, daily, installed, hash);
                    return;
                }
                if (!registered || installed != hash)
                    throw new IOException("应用目录中已有其他文件，未覆盖。请先从原有版本恢复 Windows 原状，或检查文件。\n" + Target);
            } else {
                Directory.CreateDirectory(folder);
                File.Copy(source, Target, false);
                created = true;
            }
            try {
                if (Hash(Target) != hash) throw new IOException("程序副本校验未通过。");
                store.Save(Target, sizes, current, classic, daily);
            } catch {
                if (created && Hash(Target) == hash && store.Read().Length == 0) {
                    File.Delete(Target);
                    if (Directory.GetFileSystemEntries(folder).Length == 0) Directory.Delete(folder, false);
                }
                throw;
            }
        }

        void Upgrade(MenuStore store, string[] sizes, Mode current, bool classic, Mode daily, string previousHash, string hash)
        {
            // Only upgrade an exact previously released binary at our own registered location.
            string stage = Path.Combine(folder, Guid.NewGuid().ToString("N") + ".new");
            string backup = stage + ".bak";
            File.Copy(source, stage, false);
            try {
                if (Hash(stage) != hash || Hash(Target) != previousHash)
                    throw new IOException("程序副本已变化，无法更新。");
                try {
                    File.Replace(stage, Target, backup);
                    if (Hash(backup) != previousHash || Hash(Target) != hash)
                        throw new IOException("升级校验失败。");
                    store.Save(Target, sizes, current, classic, daily);
                } catch {
                    if (File.Exists(backup) && Hash(backup) == previousHash) {
                        if (!File.Exists(Target)) File.Move(backup, Target);
                        else if (Hash(Target) == hash) File.Replace(backup, Target, null);
                        if (!File.Exists(Target) || Hash(Target) != previousHash)
                            throw new IOException("无法恢复旧版，请保留升级备份。\n" + backup);
                    }
                    throw;
                }
                try {
                    if (Hash(backup) == previousHash) File.Delete(backup);
                } catch (IOException) { CleanupWarning = backup; }
                catch (UnauthorizedAccessException) { CleanupWarning = backup; }
            } finally {
                if (File.Exists(stage) && Hash(stage) == hash) File.Delete(stage);
            }
        }

        internal void Remove(MenuStore store)
        {
            Remove(store, null);
        }

        internal void Remove(MenuStore store, Action afterUnregistered)
        {
            if (store.Read().Length == 0) return;
            var registered = store.InstalledPath;
            store.Remove();
            try {
                if (afterUnregistered != null) afterUnregistered();
            } finally {
                Cleanup(registered);
            }
        }

        private void Cleanup(string registered)
        {
            if (!Target.Equals(registered, StringComparison.OrdinalIgnoreCase) || !File.Exists(Target)) return;
            CheckPath();
            string hash = Hash(source);
            string installed = Hash(Target);
            if (installed != hash && !IsReleasedVersion(installed)) throw new IOException("菜单已移除，应用文件与当前版本不同，已保留。\n" + Target);
            if (!source.Equals(Target, StringComparison.OrdinalIgnoreCase)) {
                File.Delete(Target);
                if (Directory.Exists(folder) && Directory.GetFileSystemEntries(folder).Length == 0)
                    Directory.Delete(folder, false);
                return;
            }

            // Windows locks a running image. After exit, remove only this exact unregistered copy.
            const string cleanup = @"$ErrorActionPreference='Stop'
$p=Get-Process -Id ([int]$env:RMParent) -ErrorAction SilentlyContinue
if ($p -and !$p.WaitForExit(30000)) {exit 1}
$d=[IO.Path]::Combine([Environment]::GetFolderPath('LocalApplicationData'),'ResolutionMenu')
$f=[IO.Path]::Combine($d,'ResolutionMenu.exe')
if (Test-Path -LiteralPath 'HKCU:\Software\Classes\DesktopBackground\Shell\ResolutionMenu.45C65146EFA44B96A2E8CAFD97BA82FC') {exit 2}
if (([IO.File]::GetAttributes($d) -band 1024) -or ([IO.File]::GetAttributes($f) -band 1024)) {exit 3}
if ((Get-FileHash -LiteralPath $f -Algorithm SHA256).Hash -ne $env:RMHash) {exit 4}
[IO.File]::Delete($f)
if (![IO.Directory]::GetFileSystemEntries($d).Length) {[IO.Directory]::Delete($d,$false)}";
            var psi = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe"),
                "-NoProfile -NonInteractive -WindowStyle Hidden -Command \"" + cleanup + "\"") {
                UseShellExecute = false, CreateNoWindow = true, WindowStyle = ProcessWindowStyle.Hidden,
                WorkingDirectory = Environment.SystemDirectory
            };
            psi.EnvironmentVariables["RMParent"] = Process.GetCurrentProcess().Id.ToString();
            psi.EnvironmentVariables["RMHash"] = hash;
            using (Process cleanupProcess = Process.Start(psi)) {
                if (cleanupProcess == null) throw new IOException("菜单已移除，程序副本仍在 " + Target);
            }
        }
    }
}