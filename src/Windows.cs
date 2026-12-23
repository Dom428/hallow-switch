// Hallow Switch - which windows are in the list, in which order, and the search over them.
//   The rules are Alt+Tab's: visible; not a tool window or a no-activate window (unless it says WS_EX_APPWINDOW); the owner rule
//   (Raymond Chen's "walk up to the root owner, then down the last-active-popup chain to the first visible window" - so an app with
//   a hidden owner window still gets one entry and a dialog never gets a second one); not cloaked (DWMWA_CLOAKED: suspended store
//   apps, windows on another virtual desktop - those can be shown with "All desktops"); a title; never the shell or our own windows.
//   Order: most recently used (foreground changes, seeded from the Z-order Windows keeps, which is already MRU). Nothing here changes
//   a window - it only reads.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;

namespace HallowSwitch
{
    public class Win
    {
        public IntPtr Handle;
        public string Title = "", ClassName = "", AppName = "", ProcessName = "", ExePath;
        public int Pid, Monitor;          // Monitor: 0 = primary, then left to right
        public bool Minimized, OtherDesktop, IsGame;
        public bool Pinned;               // 1.2: pinned to the top (1.3: the window, or its app by exe name)
        public int Order;                // position in the MRU list (0 = the window in front)
        // --snap / tests: a made-up picture instead of a live thumbnail
        public int FakeKind = -1; public string FakeColor; public double FakeAspect = 1.6;
        public override string ToString() { return "window"; }   // never the title (logs, crash reports)
    }

    public class FilterOptions { public bool ShowMinimized = true, AllDesktops; public int OwnPid; }

    // what the filter needs to know about a window - the real one asks Windows, the fake one is a made-up desktop for tests
    public interface IWinApi
    {
        List<IntPtr> TopLevel();             // EnumWindows order (top of the Z-order first)
        bool Visible(IntPtr h);
        int ExStyle(IntPtr h);
        IntPtr RootOwner(IntPtr h);          // GetAncestor(GA_ROOTOWNER)
        IntPtr LastActivePopup(IntPtr h);
        int Cloaked(IntPtr h);               // DWMWA_CLOAKED: 0, 1 app, 2 shell (other desktop), 4 inherited
        bool? OnCurrentDesktop(IntPtr h);    // IVirtualDesktopManager; null = couldn't ask
        string Title(IntPtr h);
        string Class(IntPtr h);
        bool Iconic(IntPtr h);
        int Pid(IntPtr h);
        int MonitorIndex(IntPtr h);
        bool IsShellWindow(IntPtr h);
    }

    public static class WindowFilter
    {
        public const int WS_EX_TOOLWINDOW = 0x80, WS_EX_APPWINDOW = 0x40000, WS_EX_NOACTIVATE = 0x08000000;
        static readonly HashSet<string> ShellClasses = new HashSet<string>(StringComparer.Ordinal) { "Progman", "WorkerW", "Shell_TrayWnd", "Shell_SecondaryTrayWnd", "Windows.UI.Core.CoreWindow", "XamlExplorerHostIslandWindow", "ForegroundStaging" };

        // null = in the list; otherwise why not (a short key - counted by --count-windows, never with a title)
        public static string Reason(IWinApi api, IntPtr h, FilterOptions o, out bool otherDesktop)
        {
            otherDesktop = false;
            if (!api.Visible(h)) return "invisible";
            if (o != null && o.OwnPid != 0 && api.Pid(h) == o.OwnPid) return "own";
            var cls = api.Class(h) ?? "";
            if (api.IsShellWindow(h) || ShellClasses.Contains(cls)) return "shell";
            int ex = api.ExStyle(h); bool appWindow = (ex & WS_EX_APPWINDOW) != 0;
            if ((ex & WS_EX_TOOLWINDOW) != 0 && !appWindow) return "tool";
            if ((ex & WS_EX_NOACTIVATE) != 0 && !appWindow) return "noactivate";
            if (!appWindow && OwnerWalk(api, h) != h) return "owned";
            int cloak = api.Cloaked(h);
            if (cloak != 0)
            {
                var cur = api.OnCurrentDesktop(h);
                bool elsewhere = (cloak & 2) != 0 && cur != true;   // the shell cloaks windows on the other virtual desktops
                if (!elsewhere) return "cloaked";
                if (o == null || !o.AllDesktops) return "other-desktop";
                otherDesktop = true;
            }
            if (string.IsNullOrWhiteSpace(api.Title(h))) return "untitled";
            if (o != null && !o.ShowMinimized && api.Iconic(h)) return "minimized";
            return null;
        }
        // up to the root owner, then down the last-active-popup chain while the window there is hidden
        public static IntPtr OwnerWalk(IWinApi api, IntPtr h)
        {
            var walk = api.RootOwner(h); if (walk == IntPtr.Zero) walk = h;
            for (int guard = 0; guard < 50 && !api.Visible(walk); guard++)
            {
                var next = api.LastActivePopup(walk);
                if (next == IntPtr.Zero || next == walk) break;
                walk = next;
            }
            return walk;
        }

        // every top-level window through the filter, in Z-order; reasons = how many were left out and why
        public static List<Win> Build(IWinApi api, FilterOptions o, Dictionary<string, int> reasons)
        {
            var list = new List<Win>();
            foreach (var h in api.TopLevel())
            {
                bool other; string why;
                try { why = Reason(api, h, o, out other); } catch { why = "error"; other = false; }
                if (reasons != null) { var k = why ?? "listed"; int n; reasons.TryGetValue(k, out n); reasons[k] = n + 1; }
                if (why != null) continue;
                list.Add(new Win { Handle = h, Title = api.Title(h) ?? "", ClassName = api.Class(h) ?? "", Pid = api.Pid(h), Minimized = api.Iconic(h), Monitor = api.MonitorIndex(h), OtherDesktop = other });
            }
            return list;
        }
    }

    // ---- most recently used: foreground changes stamp a window; the first list is seeded from the Z-order
    public class Mru
    {
        readonly Dictionary<IntPtr, long> stamp = new Dictionary<IntPtr, long>();
        long tick = 1000000;
        public int Count { get { return stamp.Count; } }
        public void Touch(IntPtr h) { if (h != IntPtr.Zero) stamp[h] = ++tick; }
        public void Forget(IntPtr h) { stamp.Remove(h); }
        // windows we haven't seen yet get a stamp below every known one, in Z-order
        public void Seed(IList<IntPtr> zOrder)
        {
            long low = stamp.Count == 0 ? tick : stamp.Values.Min();
            int n = zOrder.Count(h => !stamp.ContainsKey(h)), i = 0;
            foreach (var h in zOrder) if (!stamp.ContainsKey(h)) stamp[h] = low - 1 - i++;
        }
        public void Prune(ICollection<IntPtr> alive) { foreach (var h in stamp.Keys.Where(k => !alive.Contains(k)).ToList()) stamp.Remove(h); }
        // 1.2: lower = used more recently (windows never stamped last)
        public long Rank(IntPtr h) { long s; return stamp.TryGetValue(h, out s) ? -s : long.MaxValue; }
        // newest first; windows never stamped keep their Z-order after the stamped ones
        public List<Win> Sort(List<Win> zOrdered)
        {
            var idx = new Dictionary<IntPtr, int>(); for (int i = 0; i < zOrdered.Count; i++) idx[zOrdered[i].Handle] = i;
            var r = zOrdered.OrderByDescending(w => { long s; return stamp.TryGetValue(w.Handle, out s) ? s : long.MinValue; }).ThenBy(w => idx[w.Handle]).ToList();
            for (int i = 0; i < r.Count; i++) r[i].Order = i;
            return r;
        }
    }

    // ---- type to search: every word must match the title or the app name; fuzzy (letters in order), best first, then MRU
    public static class Fuzzy
    {
        // -1 = no match; higher = better
        public static int Score(string query, string text)
        {
            if (string.IsNullOrEmpty(query)) return 0;
            if (string.IsNullOrEmpty(text)) return -1;
            var q = query.ToLowerInvariant(); var t = text.ToLowerInvariant();
            int at = t.IndexOf(q, StringComparison.Ordinal);
            if (at >= 0)
            {
                int s = 1000 + q.Length * 10 - Math.Min(at, 200);
                if (at == 0) s += 300; else if (WordStart(text, at)) s += 200;
                return s;
            }
            // letters in order: word starts and runs score more, gaps less
            int score = 0, ti = 0, run = 0, first = -1;
            foreach (var c in q)
            {
                int found = -1;
                // prefer the next word start that has this letter, then any position
                for (int k = ti; k < t.Length; k++) if (t[k] == c && WordStart(text, k)) { found = k; break; }
                int plain = t.IndexOf(c, ti);
                if (plain < 0) return -1;
                if (found < 0 || (plain == ti)) found = plain;
                if (first < 0) first = found;
                score += 10;
                if (WordStart(text, found)) score += 25;
                if (found == ti && ti > 0) { run++; score += 8 * run; } else run = 0;
                score -= Math.Min(found - ti, 15);
                ti = found + 1;
            }
            return Math.Max(1, score - Math.Min(first, 30));
        }
        static bool WordStart(string s, int i)
        {
            if (i <= 0) return true;
            char p = s[i - 1], c = s[i];
            if (!char.IsLetterOrDigit(p)) return true;
            return char.IsUpper(c) && char.IsLower(p) || char.IsDigit(c) && !char.IsDigit(p);
        }
        public static int Match(string query, Win w)
        {
            if (string.IsNullOrWhiteSpace(query)) return 0;
            int total = 0;
            foreach (var term in query.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries))
            {
                int a = Score(term, w.Title), b = Score(term, w.AppName), c = Score(term, w.ProcessName);
                int best = Math.Max(a, Math.Max(b - 50, c - 100));   // the title counts a bit more than the app
                if (a < 0 && b < 0 && c < 0) return -1;
                total += Math.Max(best, 1);
            }
            return total;
        }
        // 1.5: which letters of text a search matched (for the highlight) - the same choices Score makes, for every word of the search
        // that matches this text (a word that only matched the app name highlights nothing here). Sorted, each index once.
        public static List<int> Positions(string query, string text)
        {
            var r = new SortedSet<int>();
            if (string.IsNullOrWhiteSpace(query) || string.IsNullOrEmpty(text)) return r.ToList();
            var t = text.ToLowerInvariant();
            foreach (var term in query.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries))
            {
                var q = term.ToLowerInvariant();
                int at = t.IndexOf(q, StringComparison.Ordinal);
                if (at >= 0) { for (int i = 0; i < q.Length; i++) r.Add(at + i); continue; }
                var mine = new List<int>(); int ti = 0; bool ok = true;
                foreach (var c in q)
                {
                    int found = -1;
                    for (int k = ti; k < t.Length; k++) if (t[k] == c && WordStart(text, k)) { found = k; break; }
                    int plain = t.IndexOf(c, ti);
                    if (plain < 0) { ok = false; break; }
                    if (found < 0 || plain == ti) found = plain;
                    mine.Add(found); ti = found + 1;
                }
                if (ok) foreach (var i in mine) r.Add(i);
            }
            return r.ToList();
        }
        // the list for a search (MRU order kept between equal scores)
        public static List<Win> Filter(List<Win> mruOrdered, string query)
        {
            if (string.IsNullOrWhiteSpace(query)) return mruOrdered.ToList();
            return mruOrdered.Select(w => new { w, s = Match(query, w) }).Where(x => x.s >= 0).OrderByDescending(x => x.s).ThenBy(x => x.w.Order).Select(x => x.w).ToList();
        }
    }

    // ---- groups by monitor (primary first); within a group the order stays
    public class Group { public int Monitor; public string Name; public List<Win> Items = new List<Win>(); public Win App; }   // App: 1.2, the first window of an app group (its icon)
    public static class Grouping
    {
        public static List<Group> By(List<Win> list, bool byMonitor, Func<int, string> name)
        {
            if (!byMonitor) return new List<Group> { new Group { Monitor = -1, Name = null, Items = list.ToList() } };
            return list.GroupBy(w => w.Monitor).OrderBy(g => g.Key).Select(g => new Group { Monitor = g.Key, Name = name(g.Key), Items = g.ToList() }).ToList();
        }
        // 1.2: by app - pinned windows keep their own group on top, then one group per app in the order its newest window comes
        // (so the app you used last is first); within a group the order stays. Key: the exe (process name), else the app name.
        public static List<Group> ByApp(List<Win> list)
        {
            var groups = new List<Group>();
            var pinned = list.Where(w => w.Pinned).ToList();
            if (pinned.Count > 0) groups.Add(new Group { Monitor = -2, Name = "Pinned", Items = pinned });
            foreach (var g in list.Where(w => !w.Pinned).GroupBy(AppKey, StringComparer.OrdinalIgnoreCase))
            {
                var first = g.First();
                groups.Add(new Group { Monitor = -1, Name = string.IsNullOrEmpty(first.AppName) ? (string.IsNullOrEmpty(first.ProcessName) ? first.Title : first.ProcessName) : first.AppName, Items = g.ToList(), App = first });
            }
            return groups;
        }
        public static string AppKey(Win w) { return !string.IsNullOrEmpty(w.ProcessName) ? w.ProcessName : !string.IsNullOrEmpty(w.AppName) ? w.AppName : w.Title ?? ""; }
        public static string MonitorName(int i, int count) { return i == 0 ? (count > 1 ? "Display 1 (main)" : "Display 1") : "Display " + (i + 1); }
    }

    // ================================================================ the real desktop (read only)
    public class RealWinApi : IWinApi
    {
        IVirtualDesktopManager vdm; bool vdmTried;
        readonly IntPtr shell = Native.GetShellWindow();
        List<Native.RECT> monitors;
        public List<IntPtr> TopLevel()
        {
            var l = new List<IntPtr>();
            Native.EnumWindows((h, lp) => { l.Add(h); return true; }, IntPtr.Zero);
            return l;
        }
        public bool Visible(IntPtr h) { return Native.IsWindowVisible(h); }
        public int ExStyle(IntPtr h) { return Native.GetWindowLong(h, -20); }
        public IntPtr RootOwner(IntPtr h) { return Native.GetAncestor(h, 3); }
        public IntPtr LastActivePopup(IntPtr h) { return Native.GetLastActivePopup(h); }
        public int Cloaked(IntPtr h) { return Native.Cloaked(h); }
        public bool? OnCurrentDesktop(IntPtr h)
        {
            try
            {
                if (!vdmTried) { vdmTried = true; vdm = (IVirtualDesktopManager)new VirtualDesktopManagerClass(); }
                if (vdm == null) return null;
                int on; return vdm.IsWindowOnCurrentVirtualDesktop(h, out on) == 0 ? (bool?)(on != 0) : null;
            }
            catch { return null; }
        }
        public string Title(IntPtr h) { return Native.Text(h); }
        public string Class(IntPtr h) { return Native.Class(h); }
        public bool Iconic(IntPtr h) { return Native.IsIconic(h); }
        public int Pid(IntPtr h) { int p; Native.GetWindowThreadProcessId(h, out p); return p; }
        public bool IsShellWindow(IntPtr h) { return h == shell; }
        // 0 = the primary monitor, then the others left to right
        public int MonitorIndex(IntPtr h)
        {
            if (monitors == null) monitors = Monitors();
            var r = Native.MonitorRect(h, false);
            int i = monitors.FindIndex(m => m.Left == r.Left && m.Top == r.Top && m.Right == r.Right && m.Bottom == r.Bottom);
            return i < 0 ? 0 : i;
        }
        public static List<Native.RECT> Monitors()
        {
            var l = new List<Native.RECT>();
            Native.EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, (IntPtr m, IntPtr dc, ref Native.RECT r, IntPtr lp) => { l.Add(r); return true; }, IntPtr.Zero);
            return l.OrderBy(r => r.Left == 0 && r.Top == 0 ? 0 : 1).ThenBy(r => r.Left).ThenBy(r => r.Top).ToList();
        }
        public int MonitorCount { get { if (monitors == null) monitors = Monitors(); return monitors.Count; } }
    }

    // app names (the exe's description, like Task Manager) and process names - cached by exe
    public static class AppNames
    {
        static readonly Dictionary<string, string> names = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        static readonly Dictionary<int, string> paths = new Dictionary<int, string>();
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string cls, string title);
        public static void Fill(Win w)
        {
            int pid = w.Pid;
            // store apps: the frame belongs to ApplicationFrameHost; the app is the CoreWindow inside it
            if (w.ClassName == "ApplicationFrameWindow")
            {
                var core = FindWindowEx(w.Handle, IntPtr.Zero, "Windows.UI.Core.CoreWindow", null);
                if (core != IntPtr.Zero) { int p; Native.GetWindowThreadProcessId(core, out p); if (p != 0) pid = p; }
            }
            string path;
            if (!paths.TryGetValue(pid, out path)) { path = Native.ExePath(pid); paths[pid] = path; if (paths.Count > 500) paths.Clear(); }
            w.ExePath = path;
            w.ProcessName = path == null ? "" : Path.GetFileNameWithoutExtension(path);
            w.AppName = Friendly(path, w.ProcessName);
            if (w.ClassName == "ApplicationFrameWindow" && pid == w.Pid) w.AppName = w.Title;   // suspended / not found: the title is the app
        }
        public static string Friendly(string exe, string fallback)
        {
            if (exe == null) return fallback ?? "";
            string n;
            if (names.TryGetValue(exe, out n)) return n;
            n = GameWatcher.Friendly(exe, fallback);
            names[exe] = n; return n;
        }
    }

    // ================================================================ a made-up desktop (tests, test mode, --snap)
    public class FakeWin
    {
        public IntPtr H; public string Title = "", Class = "Fake", Process = "app", App = "App";
        public bool Visible = true, Iconic; public int Ex, Cloak, Pid = 100, Monitor; public bool? OnDesktop = true;
        public IntPtr Owner; public IntPtr LastPopup;   // LastPopup: what GetLastActivePopup returns for this (as a root owner)
        public int Kind = 0; public string Color = "#4A6FA5"; public double Aspect = 1.6; public bool Game;
    }
    public class FakeWinApi : IWinApi
    {
        public readonly List<FakeWin> Windows = new List<FakeWin>();   // top of the Z-order first
        public IntPtr ShellHandle = new IntPtr(1);
        int next = 0x1000;
        public FakeWin Add(string title, Action<FakeWin> setup)
        {
            var w = new FakeWin { H = new IntPtr(next += 0x10), Title = title };
            if (setup != null) setup(w);
            Windows.Add(w); return w;
        }
        FakeWin W(IntPtr h) { return Windows.FirstOrDefault(x => x.H == h); }
        public List<IntPtr> TopLevel() { return Windows.Select(w => w.H).ToList(); }
        public bool Visible(IntPtr h) { var w = W(h); return w != null && w.Visible; }
        public int ExStyle(IntPtr h) { var w = W(h); return w == null ? 0 : w.Ex; }
        public IntPtr RootOwner(IntPtr h)
        {
            var w = W(h); if (w == null) return IntPtr.Zero;
            for (int g = 0; g < 50 && w.Owner != IntPtr.Zero; g++) { var o = W(w.Owner); if (o == null) break; w = o; }
            return w.H;
        }
        public IntPtr LastActivePopup(IntPtr h) { var w = W(h); return w == null ? IntPtr.Zero : w.LastPopup == IntPtr.Zero ? h : w.LastPopup; }
        public int Cloaked(IntPtr h) { var w = W(h); return w == null ? 0 : w.Cloak; }
        public bool? OnCurrentDesktop(IntPtr h) { var w = W(h); return w == null ? null : w.OnDesktop; }
        public string Title(IntPtr h) { var w = W(h); return w == null ? "" : w.Title; }
        public string Class(IntPtr h) { var w = W(h); return w == null ? "" : w.Class; }
        public bool Iconic(IntPtr h) { var w = W(h); return w != null && w.Iconic; }
        public int Pid(IntPtr h) { var w = W(h); return w == null ? 0 : w.Pid; }
        public int MonitorIndex(IntPtr h) { var w = W(h); return w == null ? 0 : w.Monitor; }
        public bool IsShellWindow(IntPtr h) { return h == ShellHandle; }
        public void FillNames(Win x) { var w = W(x.Handle); if (w == null) return; x.AppName = w.App; x.ProcessName = w.Process; x.ExePath = null; x.FakeKind = w.Kind; x.FakeColor = w.Color; x.FakeAspect = w.Aspect; x.IsGame = w.Game; }

        // the made-up desktop for test mode and --snap (invented apps and titles only)
        public static FakeWinApi Sample()
        {
            var f = new FakeWinApi();
            f.Add("Quarterly report - Writer", w => { w.App = "Writer"; w.Process = "writer"; w.Kind = 1; w.Color = "#3E6FD8"; w.Pid = 201; });
            f.Add("Aurora Drift", w => { w.App = "Aurora Drift"; w.Process = "auroradrift"; w.Kind = 4; w.Color = "#1E7F6E"; w.Aspect = 1.78; w.Game = true; w.Pid = 202; w.Monitor = 1; });
            f.Add("Inbox (3) - Mail", w => { w.App = "Mail"; w.Process = "mail"; w.Kind = 2; w.Color = "#2A8BD6"; w.Pid = 203; });
            f.Add("website - Code Editor", w => { w.App = "Code Editor"; w.Process = "codeeditor"; w.Kind = 3; w.Color = "#6C4BC2"; w.Pid = 204; w.Monitor = 1; });
            f.Add("Holiday photos - Files", w => { w.App = "Files"; w.Process = "files"; w.Kind = 5; w.Color = "#C9902A"; w.Pid = 205; });
            f.Add("Terminal", w => { w.App = "Terminal"; w.Process = "terminal"; w.Kind = 6; w.Color = "#2B2B2B"; w.Pid = 206; w.Monitor = 1; });
            f.Add("Weekend playlist - Music", w => { w.App = "Music"; w.Process = "music"; w.Kind = 7; w.Color = "#C2456B"; w.Pid = 207; w.Iconic = true; });
            f.Add("Recipe ideas - Notes", w => { w.App = "Notes"; w.Process = "notes"; w.Kind = 1; w.Color = "#D8B43E"; w.Pid = 208; w.Aspect = 0.8; });
            f.Add("Calculator", w => { w.App = "Calculator"; w.Process = "calculator"; w.Kind = 8; w.Color = "#505A6B"; w.Pid = 209; w.Aspect = 0.7; w.Monitor = 1; });
            // left out by the rules (shown in tests, never in the list)
            var owner = f.Add("", w => { w.Visible = false; w.Pid = 210; });
            f.Add("Save as", w => { w.Owner = owner.H; w.Pid = 210; w.Visible = false; });
            f.Add("Tool palette", w => { w.Ex = WindowFilter.WS_EX_TOOLWINDOW; w.Pid = 211; });
            f.Add("Settings", w => { w.Cloak = 1; w.Pid = 212; });
            f.Add("Budget 2026 - Sheets", w => { w.Cloak = 2; w.OnDesktop = false; w.App = "Sheets"; w.Process = "sheets"; w.Kind = 1; w.Color = "#2E9E5B"; w.Pid = 213; });
            return f;
        }
    }
}
