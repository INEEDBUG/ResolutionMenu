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
    // Bind the confirmation to one desktop process. Never stop Explorer by image name.
    internal sealed class ExplorerRestart : IDisposable
    {
        const string Recovery = "若桌面消失，请按 Ctrl + Shift + Esc，在任务管理器中运行新任务 explorer.exe。若只有任务栏卡住，请先保存工作，再注销并重新登录。";
        readonly Process target;
        readonly int session;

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

        internal ExplorerRestart()
        {
            using (var identity = WindowsIdentity.GetCurrent()) {
                if (new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator))
                    throw new InvalidOperationException("请以普通用户身份打开分辨率菜单，再重启资源管理器。");
            }
            using (var self = Process.GetCurrentProcess()) session = self.SessionId;
            uint pid = Owner(GetShellWindow());
            if (pid == 0 || Owner(Tray) != pid)
                throw new InvalidOperationException("无法确认桌面和任务栏所属进程，请稍后再试。");
            target = Process.GetProcessById((int)pid);
            try {
                // Opening the handle before asking keeps it tied to this process, even if it exits.
                if (target.Handle == IntPtr.Zero) throw new InvalidOperationException("无法打开资源管理器。");
                Preflight();
            } catch { target.Dispose(); throw; }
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

        internal static void CheckEligibility(bool matching, bool busy)
        {
            if (!matching)
                throw new InvalidOperationException("桌面进程已变化或无法确认身份。已取消重启，请重新尝试。");
            if (busy)
                throw new InvalidOperationException("检测到资源管理器可能正在执行文件操作或等待确认。请先完成操作并关闭相关对话框。");
        }

        internal void Preflight()
        {
            bool busy = Busy();
            CheckEligibility(!target.HasExited && target.SessionId == session &&
                string.Equals(target.MainModule.FileName, ShellPath, StringComparison.OrdinalIgnoreCase) &&
                Owner(GetShellWindow()) == target.Id && Owner(Tray) == target.Id && !target.HasExited, busy);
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
                if (pid != 0 && pid != target.Id && pid == Owner(bar) && Responding(shell) && Responding(bar))
                    return true;
                Thread.Sleep(120);
            } while (clock.ElapsedMilliseconds < milliseconds);
            return false;
        }

        internal void Restart()
        {
            Run(Preflight, delegate { StopAndWait(target); }, WaitForShell, DesktopMissing, LaunchShell);
        }

        static bool DesktopMissing()
        {
            return GetShellWindow() == IntPtr.Zero && Tray == IntPtr.Zero;
        }

        // The operating system normally launches the next shell. Never launch over a partial desktop.
        static void LaunchShell()
        {
            if (!DesktopMissing()) return;
            using (var process = Process.Start(new ProcessStartInfo(ShellPath) {
                UseShellExecute = false, WorkingDirectory = Environment.GetFolderPath(Environment.SpecialFolder.Windows)
            })) {
                if (process == null) throw new InvalidOperationException(Recovery);
            }
        }

        internal static void StopAndWait(Process process)
        {
            process.Kill();
            if (!process.WaitForExit(10000))
                throw new InvalidOperationException("资源管理器未能及时退出，已停止重试。" + Recovery);
        }

        internal static void Run(Action preflight, Action stopAndWait, Func<int,bool> wait, Func<bool> missing, Action launch)
        {
            preflight();
            stopAndWait();
            if (wait(5500)) return;
            if (missing()) launch();
            if (!wait(20000)) throw new InvalidOperationException("未能确认新桌面和任务栏已响应。" + Recovery);
        }

        public void Dispose() { target.Dispose(); }
    }
}
