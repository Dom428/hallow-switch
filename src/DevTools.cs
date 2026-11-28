// Hallow Switch - developer check: "HallowSwitch.exe --count-windows" lists the real top-level windows once through the same filter
// the switcher uses and prints COUNTS ONLY (how many are listed, how many were left out and why) - never a title, class or app name.
// Read only: no window is touched, no settings / tray / hotkey / hook / pipe.
using System;
using System.Collections.Generic;
using System.Linq;

namespace HallowSwitch
{
    public static class DevTools
    {
        public static int CountWindows()
        {
            var o = Family.ConsoleOut();
            var reasons = new Dictionary<string, int>();
            var api = new RealWinApi();
            var opts = new FilterOptions { ShowMinimized = true, AllDesktops = false, OwnPid = System.Diagnostics.Process.GetCurrentProcess().Id };
            var listed = WindowFilter.Build(api, opts, reasons);
            int all = reasons.Values.Sum();
            o.WriteLine("Top-level windows: " + all);
            o.WriteLine("In the switcher:   " + listed.Count + "  (minimized: " + listed.Count(w => w.Minimized) + ", monitors: " + api.MonitorCount + ")");
            foreach (var kv in reasons.Where(k => k.Key != "listed").OrderByDescending(k => k.Value)) o.WriteLine("  left out, " + kv.Key + ": " + kv.Value);
            var withOthers = WindowFilter.Build(api, new FilterOptions { ShowMinimized = true, AllDesktops = true, OwnPid = opts.OwnPid }, null);
            o.WriteLine("With \"other desktops\" on: " + withOthers.Count);
            return 0;
        }
    }
}
