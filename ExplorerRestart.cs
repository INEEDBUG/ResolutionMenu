using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Text;
using System.Threading;

namespace ResolutionMenu
{
    // Register one process by PID and creation time. Never use a process-name-wide shutdown.
    internal sealed class ExplorerRestart : IDisposable
    {
        const int ExplorerType = 4;
        const uint ShutdownOnlyRegistered = 0x10;
        internal const string Recovery = "若桌面消失，请按 Ctrl + Shift + Esc，在任务管理器中运行新任务 explorer.exe。若只有任务栏卡住，请先保存工作，再注销并重新登录。";
        readonly uint handle;
        readonly int session;
        readonly UniqueProcess target;
        bool disposed;

        [StructLayout(LayoutKind.Sequential)]
        struct UniqueProcess
        {
            public uint Pid;
            public System.Runtime.InteropServices.ComTypes.FILETIME Started;
        }

        [StructLayout(LayoutKind.Sequential, CharSet=CharSet.Unicode)]
        struct ProcessInfo
        {
            public UniqueProcess Process;
            [MarshalAs(UnmanagedType.ByValTStr,SizeConst=256)] public string AppName;
            [MarshalAs(UnmanagedType.ByValTStr,SizeConst=64)] public string Service;
            public int Type;
            public uint Status;
            public int Session;
            [MarshalAs(UnmanagedType.Bool)] public bool Restartable;
        }

        [DllImport("rstrtmgr.dll", CharSet=CharSet.Unicode, ExactSpelling=true)]
        static extern int RmStartSession(out uint handle, uint flags, StringBuilder key);
        [DllImport("rstrtmgr.dll")]
        static extern int RmRegisterResources(uint handle, uint files, IntPtr names, uint apps, [In] UniqueProcess[] processes, uint serviceCount, IntPtr services);
        [DllImport("rstrtmgr.dll")]
        static extern int RmGetList(uint handle, out uint need, ref uint count, [In, Out] ProcessInfo[] apps, out uint reasons);
        [DllImport("rstrtmgr.dll")] static extern int RmShutdown(uint handle, uint flags, IntPtr progress);
        [DllImport("rstrtmgr.dll")] static extern int RmRestart(uint handle, uint flags, IntPtr progress);
        [DllImport("rstrtmgr.dll")] static extern int RmEndSession(uint handle);

        [DllImport("user32.dll")] static extern IntPtr GetShellWindow();
        [DllImport("user32.dll", CharSet=CharSet.Unicode)] static extern IntPtr FindWindow(string cls,string text);
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr window, out uint process);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr w);
        [DllImport("user32.dll", CharSet=CharSet.Unicode)] static extern int GetClassName(IntPtr w, StringBuilder text, int length);
        [DllImport("user32.dll")] static extern IntPtr SendMessageTimeout(IntPtr w, uint message, IntPtr wp, IntPtr lp, uint flags, uint ms, out IntPtr value);
        delegate bool WindowCallback(IntPtr w, IntPtr data);
        [DllImport("user32.dll")] static extern bool EnumWindows(WindowCallback callback, IntPtr data);

        static string ShellPath { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe"); } }
        static IntPtr Tray { get { return FindWindow("Shell_TrayWnd", null); } }
        static uint Owner(IntPtr window)
        {
            uint pid;
            return window != IntPtr.Zero && GetWindowThreadProcessId(window,out pid)!=0 ? pid : 0;
        }

        static void Check(int error)
        {
            if (error != 0) throw new Win32Exception(error,"Windows 重新启动管理器返回错误 " + error + "。");
        }

        internal ExplorerRestart()
        {
            using (var identity = WindowsIdentity.GetCurrent()) {
                if (new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator))
                    throw new InvalidOperationException("请以普通用户身份打开分辨率菜单，再重启资源管理器。");
            }
            uint pid = Owner(GetShellWindow());
            if (pid == 0 || Owner(Tray) != pid) throw new InvalidOperationException("暂时无法确认桌面和任务栏所属进程，请稍后重试。");
            using (var self = Process.GetCurrentProcess())
            using (var shell = Process.GetProcessById((int)pid)) {
                session = self.SessionId;
                if (shell.SessionId != session || !string.Equals(shell.MainModule.FileName,ShellPath,StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException("当前桌面没有使用本会话的 Windows 资源管理器。");
                long time = shell.StartTime.ToFileTimeUtc();
                target.Pid = pid;
                target.Started.dwLowDateTime = unchecked((int)time);
                target.Started.dwHighDateTime = unchecked((int)(time>>32));
            }
            Check(RmStartSession(out handle,0,new StringBuilder(33)));
            try { Check(RmRegisterResources(handle,0,IntPtr.Zero,1,new[]{target},0,IntPtr.Zero)); }
            catch { Dispose(); throw; }
        }

        internal static bool BlockingWindow(string name)
        {
            return name == "OperationStatusWindow" || name == "ProgressDialog" ||
                name == "FileOperation" || name == "TaskDialog" || name == "#32770" ||
                name == "OperationStatusWindowClass";
        }

        internal static bool Busy()
        {
            bool busy = false;
            var name = new StringBuilder(128);
            // Only query the window class and owning program, never a window title or a file name.
            WindowCallback inspect = delegate(IntPtr w, IntPtr unused) {
                if (!IsWindowVisible(w) || GetClassName(w, name, name.Capacity) == 0 || !BlockingWindow(name.ToString()))
                    return true;
                uint owner = Owner(w);
                if (owner == 0) return true;
                try {
                    using (var p = Process.GetProcessById((int)owner)) {
                        if (string.Equals(p.ProcessName,"explorer",StringComparison.OrdinalIgnoreCase))
                            busy = true;
                    }
                } catch (ArgumentException) {
                    // This window's process exited between enumeration and inspection.
                } catch (InvalidOperationException) { busy = true; }
                  catch (Win32Exception) { busy = true; }
                return !busy;
            };
            bool enumerated = EnumWindows(inspect, IntPtr.Zero);
            return busy || !enumerated;
        }

        internal static void CheckEligibility(bool matching, bool registered, bool busy)
        {
            if (!matching || !registered)
                throw new InvalidOperationException("无法确认当前资源管理器可安全重启。请稍后重试，或注销后重新登录。");
            if (busy)
                throw new InvalidOperationException("检测到资源管理器可能正在执行文件操作或等待确认。请先完成操作并关闭相关对话框。");
        }

        // No shutdown is requested by this method. Tests use it to check the current desktop.
        internal void Preflight()
        {
            if (disposed) throw new ObjectDisposedException("ExplorerRestart");
            uint needed, count = 1, reasons;
            var list = new ProcessInfo[1];
            Check(RmGetList(handle, out needed, ref count, list, out reasons));
            var app = list[0];
            bool match = needed == 1 && count == 1 && reasons == 0 && app.Type == ExplorerType
                && app.Process.Pid == target.Pid && app.Session == session
                && app.Process.Started.dwHighDateTime == target.Started.dwHighDateTime
                && app.Process.Started.dwLowDateTime == target.Started.dwLowDateTime
                && Owner(GetShellWindow()) == target.Pid && Owner(Tray) == target.Pid;
            CheckEligibility(match, app.Restartable, Busy());
        }

        static bool Responding(IntPtr w)
        {
            IntPtr ignored;
            return IsWindowVisible(w) && SendMessageTimeout(w, 0, IntPtr.Zero, IntPtr.Zero, 2, 350, out ignored) != IntPtr.Zero;
        }

        bool WaitForShell(int milliseconds)
        {
            var clock = Stopwatch.StartNew();
            do {
                IntPtr shell = GetShellWindow(), bar = Tray;
                uint pid = Owner(shell);
                if (pid != 0 && pid != target.Pid && pid == Owner(bar) && Responding(shell) && Responding(bar))
                    return true;
                Thread.Sleep(120);
            } while (clock.ElapsedMilliseconds < milliseconds);
            return false;
        }

        static bool HasProtectedWindows(uint targetPid)
        {
            bool blocked = false;
            var name = new StringBuilder(128);
            WindowCallback inspect = delegate(IntPtr w, IntPtr unused) {
                if (Owner(w) != targetPid) return true;
                if (GetClassName(w, name, name.Capacity) == 0) { blocked = true; return false; }
                string cls = name.ToString();
                blocked = BlockingWindow(cls) || cls == "CabinetWClass" || cls == "ExploreWClass"
                    || cls == "Progman" || cls == "Shell_TrayWnd"
                    || (IsWindowVisible(w) && cls != "ThumbnailDeviceHelperWnd");
                return !blocked;
            };
            return !EnumWindows(inspect, IntPtr.Zero) || blocked;
        }

        static bool TrayTimedOut(IntPtr tray)
        {
            if (!IsWindowVisible(tray)) return false;
            IntPtr ignored;
            var clock = Stopwatch.StartNew();
            // A failed API call by itself does not establish a hung taskbar.
            return SendMessageTimeout(tray, 0, IntPtr.Zero, IntPtr.Zero, 0, 1800, out ignored) == IntPtr.Zero
                && clock.ElapsedMilliseconds >= 1600;
        }

        bool CanRetire(Process old, IntPtr desktop, IntPtr tray, uint newPid)
        {
            if (old.HasExited || old.Id != target.Pid || old.SessionId != session ||
                !string.Equals(old.MainModule.FileName, ShellPath, StringComparison.OrdinalIgnoreCase)) return false;
            long time = old.StartTime.ToFileTimeUtc();
            if (unchecked((int)time) != target.Started.dwLowDateTime ||
                unchecked((int)(time >> 32)) != target.Started.dwHighDateTime) return false;

            if (newPid == 0 || newPid == target.Pid || Owner(tray) != newPid || Owner(desktop) != newPid
                || !Responding(desktop) || !TrayTimedOut(tray)) return false;
            using (var current = Process.GetProcessById((int)newPid)) {
                if (current.SessionId != session ||
                    !string.Equals(current.MainModule.FileName, ShellPath, StringComparison.OrdinalIgnoreCase)) return false;
            }
            return !Busy() && !HasProtectedWindows(target.Pid) && !old.HasExited &&
                GetShellWindow() == desktop && Tray == tray && Owner(desktop) == newPid && Owner(tray) == newPid;
        }

        internal static bool ConfirmRetirement(Func<bool> safe, Func<bool> confirm, Action endOld)
        {
            if (!safe() || !confirm() || !safe()) return false;
            endOld();
            return true;
        }

        bool RecoverRetiredShell(Func<int,bool> confirm)
        {
            IntPtr desktop = GetShellWindow(), tray = Tray;
            uint newPid = Owner(desktop);
            if (newPid == 0 || newPid == target.Pid || Owner(tray) != newPid) return false;
            Process old;
            try { old = Process.GetProcessById((int)target.Pid); }
            catch (ArgumentException) { return false; }
            using (old) {
                // Hold the original process handle across the prompt, then verify ownership again.
                if (old.Handle == IntPtr.Zero) return false;
                return ConfirmRetirement(
                    delegate { return CanRetire(old, desktop, tray, newPid); },
                    delegate { return confirm(old.Id); },
                    delegate { old.Kill(); });
            }
        }

        internal static void Restart(Func<int,bool> confirmCleanup)
        {
            using (var rm = new ExplorerRestart()) {
                rm.Preflight();
                Run(delegate { return RmShutdown(rm.handle, ShutdownOnlyRegistered, IntPtr.Zero); },
                    delegate { return RmRestart(rm.handle, 0, IntPtr.Zero); },
                    rm.WaitForShell,
                    delegate { return GetShellWindow() == IntPtr.Zero && Tray == IntPtr.Zero; },
                    delegate {
                        using (var process = Process.Start(new ProcessStartInfo(ShellPath) {
                            UseShellExecute = false, WorkingDirectory = Environment.GetFolderPath(Environment.SpecialFolder.Windows)
                        })) {
                            if (process == null) throw new InvalidOperationException(Recovery);
                        }
                    },
                    delegate { return rm.RecoverRetiredShell(confirmCleanup); });
            }
        }

        // Restart Manager requires RmRestart even after a partial shutdown. Only ERROR_FAIL_SHUTDOWN can trigger a separate recovery prompt.
        internal static void Run(Func<int> shutdown, Func<int> restart, Func<int,bool> wait,
            Func<bool> missing, Action launch, Func<bool> recover = null)
        {
            int stopped = shutdown();
            int started = restart();
            if (wait(5500)) return;
            if (missing()) launch();
            if (wait(9500)) return;
            const int FailShutdown = 351;
            if (stopped == FailShutdown && recover != null && wait(recover() ? 30000 : 2000)) return;
            if (stopped != 0 || started != 0)
                throw new InvalidOperationException("Windows 未能完成重启（" + stopped + " / " + started + "）。" + Recovery);
            throw new InvalidOperationException("未能确认新桌面和任务栏已响应。" + Recovery);
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            Check(RmEndSession(handle));
        }
    }
}
