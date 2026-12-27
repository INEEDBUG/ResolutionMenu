using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Reflection;

namespace ResolutionMenu
{
    internal static class RestartTests
    {
        internal static void Run()
        {
            if (!ExplorerRestart.BlockingWindow("OperationStatusWindow") ||
                !ExplorerRestart.BlockingWindow("#32770") || ExplorerRestart.BlockingWindow("Shell_TrayWnd"))
                throw new Exception("Incorrect file operation detection");
            ExplorerRestart.CheckEligibility(true, false);
            MustRefuse(() => ExplorerRestart.CheckEligibility(false, false));
            MustRefuse(() => ExplorerRestart.CheckEligibility(true, true));
            MustRefuse(() => ExplorerRestart.Run(
                () => ExplorerRestart.CheckEligibility(false, false),
                () => { throw new Exception("Terminated after failed preflight"); },
                ms => false, () => true, () => { throw new Exception("Unexpected fallback"); }));
            MustRefuse(() => ExplorerRestart.Run(
                () => {}, () => { throw new InvalidOperationException("Simulated timeout"); },
                ms => { throw new Exception("Waited for new shell before exit"); },
                () => true, () => { throw new Exception("Unexpected fallback"); }));
            Simulate(true, false, false, "check,stop,wait");
            Simulate(false, false, true, "check,stop,wait,missing,wait");
            Simulate(false, true, true, "check,stop,wait,missing,launch,wait");
            Simulate(false, true, false, "check,stop,wait,missing,launch,wait");
            Simulate(false, false, false, "check,stop,wait,missing,wait");

            // Use our own short-lived test process. Never call Restart against the user's desktop.
            string exe = Assembly.GetExecutingAssembly().Location;
            using (var child = Process.Start(new ProcessStartInfo(exe, "--restart-fixture") {
                UseShellExecute = false, CreateNoWindow = true
            })) {
                if (child == null || child.HasExited || child.Handle == IntPtr.Zero) throw new Exception("Child failed to start");
                ExplorerRestart.StopAndWait(child);
                if (!child.HasExited || child.ExitCode == 0) throw new Exception("Child exited normally");
            }
            Console.WriteLine("PASS test child termination, safety checks, automatic launch, partial desktop, fallback and timeouts");
        }

        static void Simulate(bool first, bool missing, bool second, string expected)
        {
            var events = new List<string>();
            int checks = 0;
            Action run = () => ExplorerRestart.Run(
                () => events.Add("check"), () => events.Add("stop"),
                ms => { events.Add("wait"); return checks++ == 0 ? first : second; },
                () => { events.Add("missing"); return missing; }, () => events.Add("launch"));
            if (first || second) run(); else MustRefuse(run);
            if (string.Join(",",events) != expected) throw new Exception("Unexpected shell restart sequence");
        }

        static void MustRefuse(Action action)
        {
            try { action(); }
            catch (InvalidOperationException) { return; }
            throw new Exception("Expected restart refusal");
        }
    }
}
