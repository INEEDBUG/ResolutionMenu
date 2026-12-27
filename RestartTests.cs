using System;
using System.Collections.Generic;

namespace ResolutionMenu
{
    internal static class RestartTests
    {
        internal static void Run()
        {
            if (!ExplorerRestart.BlockingWindow("OperationStatusWindow") ||
                !ExplorerRestart.BlockingWindow("#32770") || ExplorerRestart.BlockingWindow("Shell_TrayWnd"))
                throw new Exception("Incorrect transfer window detection");
            ExplorerRestart.CheckEligibility(true,true,false);
            MustRefuse(delegate { ExplorerRestart.CheckEligibility(false,true,false); });
            MustRefuse(delegate { ExplorerRestart.CheckEligibility(true,false,false); });
            MustRefuse(delegate { ExplorerRestart.CheckEligibility(true,true,true); });

            Simulate(0,0, true, false, false, false, "stop,restart,check");
            Simulate(351,0, true, false, false, false, "stop,restart,check");
            Simulate(0,352, false, true, true, false, "stop,restart,check,missing,launch,check");
            Simulate(0,0, false, false, true, false, "stop,restart,check,missing,check");
            Simulate(351,352, false, false, false, true, "stop,restart,check,missing,check");
            Simulate(0,0, false, true, false, true, "stop,restart,check,missing,launch,check");
            SimulateRetirement(true, true, true, true, "safe,confirm,safe,end");
            SimulateRetirement(false, true, true, false, "safe");
            SimulateRetirement(true, false, true, false, "safe,confirm");
            SimulateRetirement(true, true, false, false, "safe,confirm,safe");

            const string triedRecovery = "stop,restart,check,missing,check,recover,check";
            Simulate(351, 352, false, false, false, false, triedRecovery, () => true, true, 30000);
            Simulate(351, 0, false, false, false, true, triedRecovery, () => true, false, 30000);
            Simulate(351, 0, false, false, false, false, triedRecovery, () => false, true, 2000);
            Simulate(351, 0, false, false, false, true, triedRecovery, () => false, false, 2000);

            const string noRecovery = "stop,restart,check,missing,check";
            Simulate(0, 351, false, false, false, true, noRecovery, () => true);
            Simulate(352, 351, false, false, false, true, noRecovery, () => true);
            Simulate(351, 0, true, false, false, false, "stop,restart,check", () => true);
            Simulate(351, 0, false, false, true, false, noRecovery, () => true);

            Console.WriteLine("PASS simulated shell restart, opt-in retirement, and final recovery checks");
        }

        static void SimulateRetirement(bool safeBefore, bool approved, bool safeAfter, bool expectedResult, string expectedOrder)
        {
            var events = new List<string>();
            int safetyChecks = 0;
            bool result = ExplorerRestart.ConfirmRetirement(
                delegate { events.Add("safe"); return safetyChecks++ == 0 ? safeBefore : safeAfter; },
                delegate { events.Add("confirm"); return approved; },
                delegate { events.Add("end"); });

            if (result != expectedResult || string.Join(",", events) != expectedOrder)
                throw new Exception("Unexpected retirement decision or call order. Expected " + expectedOrder + ".");
        }

        static void Simulate(int stop, int restart, bool first, bool missing, bool second, bool fails, string expected,
            Func<bool> recover = null, bool third = false, int finalWait = 0)
        {
            var events = new List<string>();
            var waits = new List<int>();
            Func<bool> attemptRecovery = null;
            if (recover != null)
                attemptRecovery = delegate { events.Add("recover"); return recover(); };

            Action run = delegate {
                ExplorerRestart.Run(
                    delegate { events.Add("stop"); return stop; },
                    delegate { events.Add("restart"); return restart; },
                    delegate(int ms) {
                        events.Add("check");
                        waits.Add(ms);
                        if (waits.Count == 1) return first;
                        if (waits.Count == 2) return second;
                        return third;
                    },
                    delegate { events.Add("missing"); return missing; },
                    delegate { events.Add("launch"); },
                    attemptRecovery);
            };
            if (fails) MustRefuse(run); else run();

            if (string.Join(",", events) != expected)
                throw new Exception("Unexpected shell restart sequence. Expected " + expected + ".");
            int expectedWaits = first ? 1 : finalWait == 0 ? 2 : 3;
            if (waits.Count != expectedWaits || waits[0] != 5500 || (waits.Count > 1 && waits[1] != 9500) ||
                (waits.Count == 3 && waits[2] != finalWait))
                throw new Exception("Unexpected shell restart wait durations: " + string.Join(",", waits) + ".");
        }

        static void MustRefuse(Action action)
        {
            try { action(); }
            catch (InvalidOperationException) { return; }
            throw new Exception("Expected restart refusal");
        }
    }
}