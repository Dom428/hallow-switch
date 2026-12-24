// Hallow Switch unit tests. Strict rules: HALLOW_SWITCH_TESTDIR = test mode (data in a temp folder, its own pipe and mutex, no
// hotkey, no keyboard hook, no foreground hook, no tray, no update check), windows come from a made-up desktop (FakeWinApi), switching
// and closing only record (RecordingActions), the Alt+Tab decisions are driven by injected fake key events. Two tiny real checks use
// only windows this test makes itself (an off-screen DWM thumbnail) or last a few milliseconds and pass every key on (the hook smoke
// test - since 1.1.1 only with HALLOW_SWITCH_LIVE_HOOK_TEST=1, because it hooks the real keyboard). Every file a test makes is deleted
// again by name - never a recursive delete.
//   tests\SwitchTests.exe
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;

namespace HallowSwitch.Tests
{
    public static class Run
    {
        static int pass, fail;
        static void Ok(bool c, string name) { if (c) { pass++; Console.WriteLine("ok   " + name); } else { fail++; Console.WriteLine("FAIL " + name); } }
        static string Dir;
        static Application app;

        [STAThread]
        public static int Main(string[] args)
        {
            Dir = Path.Combine(Path.GetTempPath(), "HallowSwitchTest" + Process.GetCurrentProcess().Id);
            Environment.SetEnvironmentVariable("HALLOW_SWITCH_TESTDIR", Dir);
            Environment.SetEnvironmentVariable("HALLOW_SYSTEM_LIGHT", "0");
            Directory.CreateDirectory(Dir);
            try
            {
                Ok(Paths.TestMode && Paths.Dir == Dir, "test mode is on (data in the temp folder)");
                Filtering();
                OwnerRules();
                Cloaking();
                SampleDesktop();
                MruOrder();
                Search();
                Groups();
                HookDecisions();
                HookFallback();
                HookSafety();
                Guard();
                Bringing();
                ThumbMaths();
                HotkeyRules();
                CrashScrub();
                app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown }; Program.LoadTheme(app);
                PopupBehaviour();
                ControllerAndPipe();
                RealThumbnailOwnWindows();
                Tests12.All(Ok);   // tests\SwitchTests12.cs (1.2: group by app, pins, recently closed, update text)
                Tests13.All(Ok);   // tests\SwitchTests13.cs (1.3: hidden apps, pins that survive a restart - exe names only)
                Tests14.All(Ok);   // tests\SwitchTests14.cs (1.4: same-app cycling, close all of an app, move to another display)
                Tests15.All(Ok);   // tests\SwitchTests15.cs (1.5: the preview, search highlight and keys, several windows at once, reordering pins, game exceptions)
                Tests16.All(Ok);   // tests\SwitchTests16.cs (1.6: several marked windows moved at once, mark all of an app, the hint and the menu)
                // 1.1.1: the real keyboard hook only when asked for (it hooks this PC's real keyboard for a moment)
                if (Environment.GetEnvironmentVariable("HALLOW_SWITCH_LIVE_HOOK_TEST") == "1") HookSmoke();
                else Console.WriteLine("skip hook smoke test (set HALLOW_SWITCH_LIVE_HOOK_TEST=1 to run it - it hooks the real keyboard for 25 ms)");
            }
            catch (Exception e) { fail++; Console.WriteLine("FAIL exception: " + e); }
            Cleanup();
            Console.WriteLine(pass + " passed, " + fail + " failed");
            return fail == 0 ? 0 : 1;
        }

        static string Why(FakeWinApi f, FakeWin w, FilterOptions o) { bool other; return WindowFilter.Reason(f, w.H, o, out other) ?? "listed"; }
        static FilterOptions Opts() { return new FilterOptions { ShowMinimized = true }; }

        // ---------------- the Alt+Tab rules on made-up windows
        static void Filtering()
        {
            var f = new FakeWinApi();
            var normal = f.Add("Report", null);
            var hidden = f.Add("Hidden", w => w.Visible = false);
            var tool = f.Add("Palette", w => w.Ex = WindowFilter.WS_EX_TOOLWINDOW);
            var toolApp = f.Add("Tool but app", w => w.Ex = WindowFilter.WS_EX_TOOLWINDOW | WindowFilter.WS_EX_APPWINDOW);
            var noAct = f.Add("Overlay", w => w.Ex = WindowFilter.WS_EX_NOACTIVATE);
            var untitled = f.Add("", null);
            var spaces = f.Add("   ", null);
            var prog = f.Add("Program Manager", w => w.Class = "Progman");
            var core = f.Add("Store app core", w => w.Class = "Windows.UI.Core.CoreWindow");
            var shell = f.Add("Desktop", null); f.ShellHandle = shell.H;
            var mine = f.Add("Hallow Switch", w => w.Pid = 4242);
            var mini = f.Add("Minimized one", w => w.Iconic = true);
            var o = Opts(); o.OwnPid = 4242;
            Ok(Why(f, normal, o) == "listed", "filter: a plain visible titled window is listed");
            Ok(Why(f, hidden, o) == "invisible", "filter: an invisible window is left out");
            Ok(Why(f, tool, o) == "tool", "filter: a tool window is left out");
            Ok(Why(f, toolApp, o) == "listed", "filter: a tool window with WS_EX_APPWINDOW is listed");
            Ok(Why(f, noAct, o) == "noactivate", "filter: a no-activate window (overlay) is left out");
            Ok(Why(f, untitled, o) == "untitled" && Why(f, spaces, o) == "untitled", "filter: windows without a title are left out");
            Ok(Why(f, prog, o) == "shell" && Why(f, core, o) == "shell" && Why(f, shell, o) == "shell", "filter: the desktop, shell and store-app core windows are left out");
            Ok(Why(f, mine, o) == "own", "filter: Hallow Switch's own windows are left out");
            Ok(Why(f, mini, o) == "listed", "filter: minimized windows are listed by default (like Alt+Tab)");
            Ok(Why(f, mini, new FilterOptions { ShowMinimized = false }) == "minimized", "filter: ... and left out when \"Show minimized\" is off");
            var built = WindowFilter.Build(f, o, null);
            Ok(built.Count == 3 && built[0].Handle == normal.H && built.Any(w => w.Handle == mini.H && w.Minimized), "filter: Build keeps the Z-order and marks minimized windows");
        }
        static void OwnerRules()
        {
            var f = new FakeWinApi();
            var main = f.Add("Editor", null);
            var dialog = f.Add("Save as", w => w.Owner = main.H);
            main.LastPopup = dialog.H;
            Ok(Why(f, main, Opts()) == "listed", "owner: an app window with an open dialog is listed once");
            Ok(Why(f, dialog, Opts()) == "owned", "owner: its owned dialog doesn't get a second entry");
            // a hidden owner window (old-style apps): the visible window it owns is the app's one entry
            var ghost = f.Add("", w => w.Visible = false);
            var appWin = f.Add("Legacy app", w => w.Owner = ghost.H);
            ghost.LastPopup = appWin.H;
            Ok(Why(f, appWin, Opts()) == "listed" && Why(f, ghost, Opts()) == "invisible", "owner: an app with a hidden owner still gets one entry");
            // a chain: hidden root -> hidden middle -> visible leaf
            var root = f.Add("", w => w.Visible = false);
            var mid = f.Add("mid", w => { w.Owner = root.H; w.Visible = false; });
            var leaf = f.Add("Leaf dialog", w => w.Owner = mid.H);
            root.LastPopup = mid.H; mid.LastPopup = leaf.H;
            Ok(Why(f, leaf, Opts()) == "listed" && Why(f, mid, Opts()) == "invisible", "owner: walks down the last-active-popup chain to the first visible window");
            var owned2 = f.Add("Owned but app window", w => { w.Owner = main.H; w.Ex = WindowFilter.WS_EX_APPWINDOW; });
            Ok(Why(f, owned2, Opts()) == "listed", "owner: an owned window with WS_EX_APPWINDOW is listed");
            var sibling = f.Add("Find dialog", w => w.Owner = main.H);   // owned, not the last active popup
            Ok(Why(f, sibling, Opts()) == "owned", "owner: other owned windows of a visible owner are left out");
            var loop = f.Add("Self loop", null); loop.LastPopup = loop.H;
            Ok(Why(f, loop, Opts()) == "listed", "owner: a window that is its own last popup is fine (no endless walk)");
        }
        static void Cloaking()
        {
            var f = new FakeWinApi();
            var app = f.Add("Suspended store app", w => w.Cloak = 1);
            var other = f.Add("On desktop 2", w => { w.Cloak = 2; w.OnDesktop = false; });
            var unknown = f.Add("Shell-cloaked, desktop unknown", w => { w.Cloak = 2; w.OnDesktop = null; });
            var here = f.Add("Shell-cloaked but on this desktop", w => { w.Cloak = 2; w.OnDesktop = true; });
            var inherited = f.Add("Inherited cloak", w => w.Cloak = 4);
            Ok(Why(f, app, Opts()) == "cloaked", "cloak: an app-cloaked (suspended) window is left out");
            Ok(Why(f, other, Opts()) == "other-desktop" && Why(f, unknown, Opts()) == "other-desktop", "cloak: windows on another virtual desktop are left out by default");
            var all = new FilterOptions { ShowMinimized = true, AllDesktops = true };
            bool od; var r = WindowFilter.Reason(f, other.H, all, out od);
            Ok(r == null && od, "cloak: ... and listed (marked \"other desktop\") with All desktops on");
            Ok(Why(f, here, all) == "cloaked" && Why(f, inherited, all) == "cloaked" && Why(f, app, all) == "cloaked", "cloak: other cloaking stays out even with All desktops on");
            var built = WindowFilter.Build(f, all, null);
            Ok(built.Count == 2 && built.All(w => w.OtherDesktop), "cloak: Build marks the other-desktop windows");
        }
        static void SampleDesktop()
        {
            var reasons = new Dictionary<string, int>();
            var list = WindowFilter.Build(FakeWinApi.Sample(), Opts(), reasons);
            Ok(list.Count == 9, "sample desktop: 9 windows listed (got " + list.Count + ")");
            Ok(reasons["invisible"] == 2 && reasons["tool"] == 1 && reasons["cloaked"] == 1 && reasons["other-desktop"] == 1 && reasons["listed"] == 9, "sample desktop: reasons are counted (2 invisible, 1 tool, 1 cloaked, 1 other desktop)");
        }

        // ---------------- most recently used
        static void MruOrder()
        {
            var f = new FakeWinApi(); var a = f.Add("A", null); var b = f.Add("B", null); var c = f.Add("C", null); var d = f.Add("D", null);
            var m = new Mru();
            var list = WindowFilter.Build(f, Opts(), null);
            m.Seed(list.Select(w => w.Handle).ToList());
            Ok(string.Join("", m.Sort(list).Select(w => w.Title)) == "ABCD", "MRU: seeded from the Z-order");
            m.Touch(c.H);
            Ok(string.Join("", m.Sort(list).Select(w => w.Title)) == "CABD", "MRU: the window brought to the front comes first");
            m.Touch(d.H); m.Touch(a.H);
            var s = m.Sort(list);
            Ok(string.Join("", s.Select(w => w.Title)) == "ADCB" && s[0].Order == 0 && s[3].Order == 3, "MRU: newest first, Order numbers follow");
            var e = f.Add("E", null); var list2 = WindowFilter.Build(f, Opts(), null);
            m.Seed(list2.Select(w => w.Handle).ToList());
            Ok(m.Sort(list2).Last().Title == "E", "MRU: a new window never activated goes after the known ones");
            m.Touch(e.H); Ok(m.Sort(list2).First().Title == "E", "MRU: ... and to the front once it's used");
            f.Windows.Remove(b); var list3 = WindowFilter.Build(f, Opts(), null);
            m.Prune(new HashSet<IntPtr>(list3.Select(w => w.Handle)));
            Ok(m.Count == 4 && m.Sort(list3).Count == 4, "MRU: closed windows are forgotten");
            m.Seed(list3.Select(w => w.Handle).ToList());
            Ok(string.Join("", m.Sort(list3).Select(w => w.Title)) == "EADC", "MRU: seeding again doesn't disturb the known order");
        }

        // ---------------- type to search
        static void Search()
        {
            Ok(Fuzzy.Score("code", "website - Code Editor") > 0, "search: a word in the title matches");
            Ok(Fuzzy.Score("ter", "Terminal") > Fuzzy.Score("ter", "Quarterly report - Writer"), "search: a match at the start beats one in the middle");
            Ok(Fuzzy.Score("qrw", "Quarterly report - Writer") > 0, "search: fuzzy - letters in order, at word starts");
            Ok(Fuzzy.Score("code", "website - Code Editor") > Fuzzy.Score("cde", "website - Code Editor"), "search: a whole substring beats scattered letters");
            Ok(Fuzzy.Score("zzz", "Terminal") < 0 && Fuzzy.Score("lanimret", "Terminal") < 0, "search: letters out of order don't match");
            Ok(Fuzzy.Score("TERM", "terminal") > 0, "search: case doesn't matter");
            Ok(Fuzzy.Score("vsc", "VisualStudioCode") > 0, "search: camelCase word starts count");
            var list = new List<Win> {
                new Win { Handle = new IntPtr(1), Title = "main.cs", AppName = "Visual Studio Code", ProcessName = "code", Order = 0 },
                new Win { Handle = new IntPtr(2), Title = "Inbox (3) - Mail", AppName = "Mail", ProcessName = "mail", Order = 1 },
                new Win { Handle = new IntPtr(3), Title = "Visual notes", AppName = "Notes", ProcessName = "notes", Order = 2 },
                new Win { Handle = new IntPtr(4), Title = "Report", AppName = "Writer", ProcessName = "writer", Order = 3 },
                new Win { Handle = new IntPtr(5), Title = "Report", AppName = "Writer", ProcessName = "writer", Order = 4 } };
            var r = Fuzzy.Filter(list, "visual");
            Ok(r.Count == 2 && r[0].Handle == new IntPtr(3), "search: the app name matches too, but a title match ranks higher");
            Ok(Fuzzy.Filter(list, "inbx").FirstOrDefault() == list[1], "search: \"inbx\" finds Inbox");
            Ok(Fuzzy.Filter(list, "mail inbox").Count == 1 && Fuzzy.Filter(list, "mail zzz").Count == 0, "search: every word must match");
            var same = Fuzzy.Filter(list, "report");
            Ok(same.Count == 2 && same[0].Order == 0 + 3 && same[1].Order == 4, "search: equal scores keep the MRU order");
            Ok(Fuzzy.Filter(list, "").Count == 5 && Fuzzy.Filter(list, "   ").Count == 5, "search: an empty box shows everything");
            Ok(Fuzzy.Filter(list, "writer").Count == 2, "search: by app name alone");
        }
        static void Groups()
        {
            var list = new List<Win> { new Win { Title = "a", Monitor = 1 }, new Win { Title = "b", Monitor = 0 }, new Win { Title = "c", Monitor = 1 }, new Win { Title = "d", Monitor = 2 } };
            var g = Grouping.By(list, true, i => Grouping.MonitorName(i, 3));
            Ok(g.Count == 3 && g[0].Monitor == 0 && g[1].Monitor == 1 && g[2].Monitor == 2, "groups: one per monitor, the main one first");
            Ok(string.Join("", g[1].Items.Select(w => w.Title)) == "ac", "groups: the order inside a group stays");
            Ok(g[0].Name == "Display 1 (main)" && g[2].Name == "Display 3", "groups: names");
            var one = Grouping.By(list, false, null);
            Ok(one.Count == 1 && one[0].Name == null && one[0].Items.Count == 4, "groups: off = one list without a header");
        }

        // ---------------- the Alt+Tab hook's decisions (fake key events - no hook is installed)
        const int ALT = 0xA4, TAB = 0x09, SHIFT = 0xA0, CTRL = 0xA2, WIN = 0x5B, ESC = 0x1B, ENTER = 0x0D, KEY_A = 0x41, F4 = 0x73, LEFT = 0x25, DEL = 0x2E;
        static HookResult K(HookLogic l, int vk, bool down) { return l.Key(vk, down, false, false); }
        static void HookDecisions()
        {
            var l = new HookLogic();
            var r = K(l, ALT, true);
            Ok(!r.Swallow && r.Action == KeyAction.None, "hook: Alt down is passed on");
            r = K(l, TAB, true);
            Ok(r.Swallow && r.Action == KeyAction.Open && r.SendMask && l.Now == HookLogic.State.Session, "hook: Alt+Tab (no game) is taken: switcher opens, the menu-mask key is sent");
            Ok(K(l, TAB, false).Swallow, "hook: ... and its Tab up is swallowed too");
            r = K(l, TAB, true); Ok(r.Swallow && r.Action == KeyAction.Next, "hook: Tab again moves to the next");
            K(l, TAB, false);
            Ok(!K(l, SHIFT, true).Swallow, "hook: Shift is passed on (modifiers are never swallowed)");
            r = K(l, TAB, true); Ok(r.Swallow && r.Action == KeyAction.Prev, "hook: Shift+Tab moves back");
            K(l, TAB, false); K(l, SHIFT, false);
            r = K(l, LEFT, true); Ok(r.Swallow && r.Action == KeyAction.Left, "hook: arrows move while the switcher is up");
            K(l, LEFT, false);
            r = K(l, KEY_A, true); Ok(r.Swallow && r.Action == KeyAction.None, "hook: other keys don't reach the app behind while the switcher is up");
            Ok(K(l, KEY_A, false).Swallow, "hook: ... nor their key up");
            r = K(l, ALT, false);
            Ok(!r.Swallow && r.Action == KeyAction.Commit && l.Now == HookLogic.State.Idle, "hook: letting go of Alt switches (the Alt up itself is passed on)");
            Ok(!K(l, KEY_A, true).Swallow && !K(l, KEY_A, false).Swallow, "hook: after that, keys pass again");

            // Esc / Enter / Delete inside a session
            K(l, ALT, true); K(l, TAB, true); K(l, TAB, false);
            r = K(l, DEL, true); Ok(r.Swallow && r.Action == KeyAction.Close, "hook: Delete closes the selected window (switcher asks for games)");
            K(l, DEL, false);
            r = K(l, ESC, true); Ok(r.Swallow && r.Action == KeyAction.Cancel && l.Now == HookLogic.State.Idle, "hook: Esc cancels");
            Ok(K(l, ESC, false).Swallow, "hook: ... and its key up is swallowed (Windows never sees a lone Esc up)");
            r = K(l, TAB, true); Ok(r.Action == KeyAction.Open, "hook: Tab again with Alt still held reopens");
            K(l, TAB, false);
            r = K(l, ENTER, true); Ok(r.Swallow && r.Action == KeyAction.Commit && l.Now == HookLogic.State.Idle, "hook: Enter switches");
            K(l, ENTER, false);
            r = K(l, ALT, false); Ok(r.Action == KeyAction.None, "hook: no second switch on Alt up after Enter");

            // everything else passes untouched
            var p = new HookLogic();
            Ok(!K(p, TAB, true).Swallow && !K(p, TAB, false).Swallow, "hook: Tab without Alt passes");
            Ok(!K(p, KEY_A, true).Swallow, "hook: letters pass");
            K(p, ALT, true);
            Ok(!K(p, F4, true).Swallow && !K(p, F4, false).Swallow, "hook: Alt+F4 passes");
            K(p, CTRL, true); r = K(p, TAB, true);
            Ok(!r.Swallow && r.Action == KeyAction.None, "hook: Ctrl+Alt+Tab (Windows' sticky switcher) passes");
            K(p, TAB, false); K(p, CTRL, false); K(p, ALT, false);
            K(p, WIN, true); r = K(p, TAB, true); Ok(!r.Swallow, "hook: Win+Tab passes"); K(p, TAB, false); K(p, WIN, false);
            K(p, ALT, true); r = p.Key(TAB, true, true, true); Ok(!r.Swallow && p.Now == HookLogic.State.Idle, "hook: injected Alt+Tab (from software) passes untouched");
            K(p, ALT, false);
            r = p.Key(TAB, true, false, true); Ok(r.Swallow && r.Action == KeyAction.Open, "hook: Alt held before the hook started (only the ALTDOWN flag) still counts");
            p.Key(TAB, false, false, false); K(p, ALT, true); K(p, ALT, false);

            // a game in front: Windows keeps Alt+Tab for the whole Alt press
            var g = new HookLogic(); bool game = true; g.GameInFront = () => game;
            K(g, ALT, true); r = K(g, TAB, true);
            Ok(!r.Swallow && r.Action == KeyAction.None && g.Now == HookLogic.State.Bypass && g.GamePasses == 1, "hook: game in front -> Alt+Tab passes to Windows");
            game = false; K(g, TAB, false);
            Ok(!K(g, TAB, true).Swallow, "hook: ... and keeps passing until Alt is let go (no mid-press takeover)");
            K(g, TAB, false); r = K(g, ALT, false);
            Ok(r.Action == KeyAction.None && g.Now == HookLogic.State.Idle, "hook: no switch on Alt up after passing to Windows");
            K(g, ALT, true); Ok(K(g, TAB, true).Action == KeyAction.Open, "hook: game gone -> taken again"); K(g, TAB, false); K(g, ALT, false);
            var t = new HookLogic(); t.GameInFront = () => { throw new InvalidOperationException(); };
            K(t, ALT, true); Ok(!K(t, TAB, true).Swallow, "hook: when the game check fails, Windows gets Alt+Tab");
            var d = new HookLogic { Enabled = false };
            K(d, ALT, true); Ok(!K(d, TAB, true).Swallow, "hook: disabled = everything passes");
        }
        static void HookFallback()
        {
            var l = new HookLogic();
            K(l, ALT, true); K(l, TAB, true);
            Ok(l.Fallback() && l.Now == HookLogic.State.Bypass && l.Failures == 1, "fallback: no switcher in time -> Windows' Alt+Tab (the Tab is re-sent while Alt is held)");
            Ok(!K(l, TAB, false).Swallow, "fallback: the Tab up then passes");
            Ok(!K(l, TAB, true).Swallow, "fallback: further Tabs go to Windows' switcher");
            Ok(K(l, ALT, false).Action == KeyAction.None, "fallback: no switch of our own on Alt up");
            Ok(!l.Fallback(), "fallback: nothing to do outside a session");
            K(l, ALT, true); K(l, TAB, true); l.Ack(); K(l, TAB, false); K(l, ALT, false);
            Ok(l.Failures == 0, "fallback: a switcher that shows resets the failure count");
            for (int i = 0; i < 3; i++) { K(l, ALT, true); K(l, TAB, true); l.Fallback(); K(l, TAB, false); K(l, ALT, false); }
            Ok(l.GaveUp && l.Fallbacks == 4 && l.Failures == 3, "fallback: three failures in a row -> it gives up");
            K(l, ALT, true); Ok(!K(l, TAB, true).Swallow, "fallback: after giving up, Alt+Tab is Windows' own");
            K(l, TAB, false); K(l, ALT, false);
            // Alt already up when the watchdog fires: nothing to re-send
            var m = new HookLogic(); K(m, ALT, true); K(m, TAB, true); K(m, TAB, false);
            // (Alt up ends the session first, so Fallback finds no session)
            K(m, ALT, false); Ok(!m.Fallback(), "fallback: Alt already let go -> no stray Tab is sent");
        }
        static void HookSafety()
        {
            // the hook keeps no key history: only booleans, counters and the set of swallowed keys awaiting their key up
            var fields = typeof(HookLogic).GetFields(System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public);
            Ok(fields.All(fi => fi.FieldType == typeof(bool) || fi.FieldType == typeof(int) || fi.FieldType == typeof(HookLogic.State) || fi.FieldType == typeof(HashSet<int>) || fi.FieldType == typeof(Func<bool>)), "hook safety: no field could hold typed text (no strings, lists or logs)");
            var l = new HookLogic(); K(l, ALT, true); K(l, TAB, true);
            foreach (var vk in new[] { 0x48, 0x45, 0x4C, 0x4C, 0x4F }) l.Key(vk, true, false, false);
            K(l, ALT, false);
            var set = (HashSet<int>)typeof(HookLogic).GetField("swallowedDown", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).GetValue(l);
            Ok(set.Count == 0, "hook safety: the swallowed-key set is empty once Alt is let go");
            var src = File.Exists(@"..\src\KeyHook.cs") ? File.ReadAllText(@"..\src\KeyHook.cs") : File.Exists(@"src\KeyHook.cs") ? File.ReadAllText(@"src\KeyHook.cs") : null;
            if (src != null) Ok(!src.Contains("File.") && !src.Contains("Console.") && !src.Contains("Debug.") && !src.Contains("Trace."), "hook safety: KeyHook.cs writes nothing anywhere (no File / Console / Debug / Trace)");
            Ok(!new HookHost().Start(), "hook safety: test mode never installs the hook");
        }
        static void Guard()
        {
            Ok(!GameGuard.HookWanted(false, false, false, false, false), "guard: off by default (setting off -> no hook)");
            Ok(GameGuard.HookWanted(true, false, false, false, false), "guard: on -> hook");
            Ok(!GameGuard.HookWanted(true, true, false, false, false), "guard: never in test mode");
            Ok(!GameGuard.HookWanted(true, false, true, false, false), "guard: not after giving up");
            Ok(!GameGuard.HookWanted(true, false, false, true, true), "guard: removed while a game runs next to anti-cheat");
            Ok(GameGuard.HookWanted(true, false, false, true, false) && GameGuard.HookWanted(true, false, false, false, true), "guard: a game alone or anti-cheat alone keeps it (the per-press check still passes games through)");
            Ok(GameGuard.GameInFront(new GameGuard.Front { GameProcess = true }), "guard: a game process in front -> Windows");
            Ok(GameGuard.GameInFront(new GameGuard.Front { CoversMonitor = true }), "guard: a window covering its whole monitor -> Windows");
            Ok(!GameGuard.GameInFront(new GameGuard.Front { CoversMonitor = true, Shell = true }), "guard: ... but not the desktop itself");
            Ok(GameGuard.GameInFront(new GameGuard.Front { NotificationState = 3 }) && GameGuard.GameInFront(new GameGuard.Front { NotificationState = 2 }), "guard: Windows' D3D full screen / busy -> Windows");
            Ok(!GameGuard.GameInFront(new GameGuard.Front { NotificationState = 5 }), "guard: an ordinary window -> the switcher");
            Ok(!GameGuard.GameInFront(new GameGuard.Front { OwnWindow = true, CoversMonitor = true }), "guard: our own switcher in front isn't a game");
            Ok(GameGuard.AntiCheatRunning(new[] { new ProcInfo { Name = "notepad" }, new ProcInfo { Name = "EasyAntiCheat" } }) && GameGuard.AntiCheatRunning(new[] { new ProcInfo { Name = "vgc" } }), "guard: anti-cheat processes are recognised");
            Ok(!GameGuard.AntiCheatRunning(new[] { new ProcInfo { Name = "steam" }, new ProcInfo { Name = null } }), "guard: ordinary processes aren't anti-cheat");
            var gw = new GameWatcher(new FakeProcesses()); gw.Roots.Add(@"D:\SteamLibrary\steamapps\common");
            Ok(gw.IsGame(new ProcInfo { Name = "auroradrift", Path = @"D:\SteamLibrary\steamapps\common\Aurora\AuroraDrift.exe" }, new HashSet<string>()), "guard: a program in a game library is a game");
            Ok(!gw.IsGame(new ProcInfo { Name = "easyanticheat", Path = @"D:\SteamLibrary\steamapps\common\Aurora\EasyAntiCheat.exe" }, new HashSet<string>()), "guard: the anti-cheat helper in the game folder isn't the game");
        }

        // ---------------- bringing to the front (recorded - no real window)
        static void Bringing()
        {
            var h = new IntPtr(0x500); var other = new IntPtr(0x600);
            Func<string, RecordingActions> make = works => { var a = new RecordingActions { WorksAt = works, Fg = other }; a.Alive.Add(h); a.Alive.Add(other); return a; };
            var a1 = make("direct"); Ok(Front.Activate(a1, h) == "direct" && a1.Fg == h && !a1.Log.Contains("attach"), "front: SetForegroundWindow first (it works when the switcher has the focus)");
            var a2 = make("attached"); var r2 = Front.Activate(a2, h);
            Ok(r2 == "attached" && a2.Log.Count(x => x == "attach") == a2.Log.Count(x => x == "detach") && a2.Log.Contains("top"), "front: then AttachThreadInput + BringWindowToTop, always detached again");
            var a3 = make("alt"); Ok(Front.Activate(a3, h) == "alt" && a3.Log.IndexOf("alt-down") < a3.Log.IndexOf("alt-up"), "front: then the Alt-held trick (released again)");
            var a4 = make("switchto"); Ok(Front.Activate(a4, h) == "switchto", "front: SwitchToThisWindow last");
            var a5 = make("never"); Ok(Front.Activate(a5, h) == "failed", "front: says so when Windows refuses");
            var a6 = make("direct"); a6.Minimized.Add(h); Front.Activate(a6, h);
            Ok(a6.Log.IndexOf("restore") >= 0 && a6.Log.IndexOf("restore") < a6.Log.FindIndex(x => x.StartsWith("setfg")), "front: a minimized window is restored first");
            var a7 = make("direct"); Ok(Front.Activate(a7, new IntPtr(0x999)) == "gone" && a7.Log.Count == 0, "front: a window that closed meanwhile is left alone");
            var a8 = make("direct"); Ok(Front.Close(a8, h) && a8.Closed.Single() == h && a8.Log.Single() == "close", "close: WM_CLOSE is posted (the app may still ask to save)");
            Ok(!Front.Close(a8, new IntPtr(0x999)), "close: nothing for a window that's gone");
        }

        static void ThumbMaths()
        {
            var fit = ThumbMath.Fit(new Rect(0, 0, 200, 100), 1600, 900);
            Ok(Math.Abs(fit.Width / fit.Height - 16.0 / 9) < 0.01 && fit.Height <= 100.001 && Math.Abs(fit.X + fit.Width / 2 - 100) < 0.01, "thumbnail: keeps the aspect ratio, centred");
            var tall = ThumbMath.Fit(new Rect(10, 10, 200, 100), 400, 800);
            Ok(Math.Abs(tall.Height - 100) < 0.01 && Math.Abs(tall.Width - 50) < 0.01, "thumbnail: a tall window fits the height");
            var small = ThumbMath.Fit(new Rect(0, 0, 200, 100), 80, 40);
            Ok(small.Width == 80 && small.Height == 40, "thumbnail: a small window is never blown up");
            Ok(ThumbMath.Fit(new Rect(0, 0, 200, 100), 0, 0).IsEmpty, "thumbnail: no size, no thumbnail");
            Rect d, s;
            Ok(ThumbMath.Clip(new Rect(10, 10, 100, 50), new Rect(0, 0, 500, 500), 1000, 500, out d, out s) && d == new Rect(10, 10, 100, 50) && s == new Rect(0, 0, 1000, 500), "thumbnail: fully visible = the whole source");
            Ok(ThumbMath.Clip(new Rect(10, -20, 100, 50), new Rect(0, 0, 500, 500), 1000, 500, out d, out s) && d.Top == 0 && Math.Abs(d.Height - 30) < 0.01 && Math.Abs(s.Top - 200) < 0.01 && Math.Abs(s.Height - 300) < 0.01, "thumbnail: scrolled half out of view = cropped, never drawn outside the list");
            Ok(!ThumbMath.Clip(new Rect(10, 600, 100, 50), new Rect(0, 0, 500, 500), 1000, 500, out d, out s), "thumbnail: out of view = hidden");
        }

        static void HotkeyRules()
        {
            var keep = Hotkey.UnderEsc;
            try
            {
                Hotkey.UnderEsc = () => 0xC0;   // US layout
                var def = Hotkey.Parse(Hotkeys.Default);
                Ok(def.Mods == Hotkey.Alt && def.Vk == 0xC0 && def.ToString() == "Alt+`", "hotkey: the default is Alt+` (the key under Esc)");
                Ok(Hotkeys.Refuse(def) == null && Hotkeys.FamilyClash("Alt+`") == null, "hotkey: Alt+` is allowed and no Hallow app uses it");
                Hotkey.UnderEsc = () => 0xDF;   // UK layout: the key under Esc is VK_OEM_8
                Ok(Hotkey.Parse("Alt+`").Vk == 0xDF && Hotkey.Parse("Alt+`").ToString() == "Alt+`", "hotkey: \"`\" follows the keyboard layout (the key under Esc)");
                Hotkey.UnderEsc = () => 0xF3;   // Japanese: Hankaku/Zenkaku
                Ok(Hotkey.Parse("Alt+`").IsNone, "hotkey: on a Japanese keyboard the input-method key is never taken");
                Hotkey.UnderEsc = () => 0xC0;
                Ok(Hotkeys.Refuse(Hotkey.Parse("Alt+Tab")) != null, "hotkey: Alt+Tab can't be the hotkey (that's the Replace Alt+Tab option)");
                Ok(Hotkeys.Refuse(Hotkey.Parse("Alt+Space")) != null && Hotkeys.FamilyClash("Ctrl+Alt+Space") != null, "hotkey: Hallow Find's keys are refused / warned about");
                Ok(Hotkeys.Refuse(Hotkey.Parse("Win+Tab")) != null && Hotkeys.Refuse(Hotkey.Parse("Win+S")) != null && Hotkeys.Refuse(Hotkey.Parse("Alt+F4")) != null, "hotkey: Windows' keys are refused");
                Ok(Hotkeys.FamilyClash("Ctrl+Alt+M") != null && Hotkeys.FamilyClash("Ctrl+PrtSc") != null && Hotkeys.FamilyClash("Ctrl+Alt+PageUp") != null, "hotkey: Mixer and Capture keys are warned about");
                Ok(Hotkeys.Refuse(Hotkey.Parse("G")) != null, "hotkey: a plain letter is refused");
                // RegisterHotKey is never called: the test pretends which keys are free
                HotkeyHost.TryRegisterForTests = hk => hk.ToString() != "Alt+`";
                Hotkeys.TypesForTests = hk => false;
                var host = new HotkeyHost(); host.Apply(null);
                Ok(host.Active == "Ctrl+Alt+`" && host.UsedFallback && host.Problem != null && host.Problem.Contains("taken"), "hotkey: Alt+` taken -> Ctrl+Alt+`, and Settings says why");
                HotkeyHost.TryRegisterForTests = hk => true; host.Apply(null);
                Ok(host.Active == "Alt+`" && !host.UsedFallback && host.Problem == null, "hotkey: free -> Alt+`");
                host.Apply(""); Ok(host.Active == "" && host.Problem == null, "hotkey: \"\" = no hotkey");
                host.Apply("Alt+Tab"); Ok(host.Active == "" && host.Problem != null, "hotkey: a refused key isn't registered");
                Hotkeys.TypesForTests = hk => hk.Mods == (Hotkey.Ctrl | Hotkey.Alt); HotkeyHost.TryRegisterForTests = hk => hk.ToString() != "Alt+`"; host.Apply(null);
                Ok(host.Active == "" && host.Problem != null, "hotkey: Alt+` taken and Ctrl+Alt+` types a character (AltGr layouts) -> neither is taken");
                HotkeyHost.TryRegisterForTests = hk => false; host.Apply(null);
                Ok(host.Active == "" && host.Problem != null, "hotkey: both taken -> none, and a message");
            }
            finally { Hotkey.UnderEsc = keep; HotkeyHost.TryRegisterForTests = null; Hotkeys.TypesForTests = null; }
        }

        static void CrashScrub()
        {
            var prof = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            var s = Crash.Scrub("Could not open \"Quarterly report - Writer\" at " + prof + @"\Documents\x.txt");
            Ok(!s.Contains("Quarterly") && !s.Contains(prof) && s.Contains("%USERPROFILE%"), "crash reports: titles in quotes and the user's folder are scrubbed");
        }

        // ---------------- the popup (built in memory, never shown)
        static void PopupBehaviour()
        {
            var api = FakeWinApi.Sample(); var src = new FakeWindowSource(api);
            var acts = new RecordingActions(); foreach (var w in api.Windows) acts.Alive.Add(w.H);
            var c = new Controller(false, src, acts, new FakeProcesses());
            var list = c.CurrentList(null);
            var p = c.MakePopup(); p.Monitors = 2;
            Win switched = null; Win closed = null;
            p.Switch = w => switched = w; p.CloseWindow = w => closed = w;
            p.Fill(list, 1, "hotkey");
            Ok(p.Shown.Count == 9 && p.Selected == 1, "popup: lists 9, the previous window starts selected (like Alt+Tab)");
            p.Move(1); Ok(p.Selected == 2, "popup: Tab / right moves on");
            p.Move(-3); Ok(p.Selected == 8, "popup: moving back wraps around");
            p.SizeFor(1920, 1040); int cols = p.Columns;
            p.Select(0); p.MoveGrid(KeyAction.Down); Ok(p.Selected == cols, "popup: Down moves one row (" + cols + " columns)");
            p.MoveGrid(KeyAction.Down); p.MoveGrid(KeyAction.Down); Ok(p.Selected == 8, "popup: Down stops at the last one");
            p.Text = "inbx"; Ok(p.Shown.Count == 1 && p.SelectedWin.Title.StartsWith("Inbox") && p.Selected == 0, "popup: typing filters (fuzzy) and selects the best match");
            p.Commit(); Ok(switched != null && switched.Title.StartsWith("Inbox"), "popup: Enter switches to it");
            p.Fill(list, 1, "hotkey"); p.Text = "zzzz"; Ok(p.Shown.Count == 0 && p.SelectedWin == null, "popup: no match -> nothing selected");
            switched = null; p.Commit(); Ok(switched == null, "popup: Enter with nothing selected does nothing");
            p.Text = ""; Ok(p.Shown.Count == 9, "popup: clearing the box shows all again");
            // Delete: a game asks first, anything else closes straight away
            var game = p.Shown.First(w => w.IsGame); p.Select(p.Shown.IndexOf(game)); p.CloseSelected();
            Ok(p.Confirming && closed == null, "popup: Delete on a game asks first");
            p.CloseSelected(); Ok(closed == game && !p.Confirming && p.Shown.Count == 8, "popup: ... confirming closes it and it leaves the list");
            var notes = p.Shown.First(w => w.AppName == "Notes"); p.Select(p.Shown.IndexOf(notes)); closed = null; p.CloseSelected();
            Ok(closed == notes && !p.Confirming && p.Shown.Count == 7, "popup: Delete on an ordinary window closes it at once (WM_CLOSE)");
            p.AskForGames = false; p.Fill(c.CurrentList(null), 1, "hotkey");
            var g2 = p.Shown.First(w => w.IsGame); closed = null; p.AskClose(g2); Ok(closed == g2, "popup: \"Ask before closing a game\" off -> no question");
            // grouped by monitor: display order follows the groups
            var pg = c.MakePopup(); pg.GroupByMonitor = true; pg.Monitors = 2; pg.Fill(c.CurrentList(null), 0, "hotkey");
            Ok(pg.Shown.Take(5).All(w => w.Monitor == 0) && pg.Shown.Skip(5).All(w => w.Monitor == 1), "popup: grouped by monitor, main display first");
            // the hotkey again while open: cycles
            p.Fill(c.CurrentList(null), 1, "hotkey"); p.Cycle(1); Ok(p.Selected == 2, "popup: the hotkey again moves on");
            p.Close(); pg.Close();
        }

        // ---------------- controller, switching through it, status and the pipe (counts only)
        static void ControllerAndPipe()
        {
            var api = FakeWinApi.Sample(); var src = new FakeWindowSource(api);
            var acts = new RecordingActions(); foreach (var w in api.Windows) acts.Alive.Add(w.H);
            var c = new Controller(false, src, acts, new FakeProcesses());
            Ok(!c.S.ReplaceAltTab, "settings: Replace Alt+Tab is off by default");
            Ok(c.HookState()[1].StartsWith("Off"), "settings: says Alt+Tab is Windows' own");
            Family.Stopping = false; c.Start(true);
            Ok(c.Hook == null, "controller: no keyboard hook in test mode");
            c.SetReplaceAltTab(true);
            Ok(c.Hook == null && c.HookState()[1].StartsWith("Test mode"), "controller: even with Replace Alt+Tab on, test mode never hooks");
            c.SetReplaceAltTab(false);
            var list = c.CurrentList(null);
            var target = list[3];
            c.SwitchTo(target);
            Ok(c.LastSwitch == "direct" && acts.Fg == target.Handle && c.Switches == 1, "controller: switching brings the window forward (recorded)");
            Ok(c.CurrentList(null)[0].Handle == target.Handle, "controller: ... and it becomes the most recent");
            acts.Alive.Remove(list[2].Handle); c.SwitchTo(list[2]);
            Ok(c.LastSwitch == "gone" && c.Switches == 1, "controller: a window that closed meanwhile isn't counted");
            c.CloseWin(list[5]); Ok(c.Closes == 1 && acts.Closed.Contains(list[5].Handle), "controller: closing posts WM_CLOSE (recorded)");

            var titles = list.Select(w => w.Title).Concat(list.Select(w => w.AppName)).Where(t => !string.IsNullOrEmpty(t) && t.Length > 3).Distinct().ToList();
            var json = c.StatusJson();
            Ok(json.Contains("\"app\":\"Switch\"") && json.Contains("\"windows\":9") && json.Contains("\"replaceAltTab\":false") && json.Contains("\"altTabHook\":false"), "status: counts and states");
            Ok(titles.All(t => !json.Contains(t)), "status: no window title or app name in it");
            c.WriteStatusNow();
            var file = Path.Combine(Dir, "status.json");
            Ok(File.Exists(file) && titles.All(t => !File.ReadAllText(file).Contains(t)), "status.json: written in the data folder, no titles");
            Ok(c.Command("ping").StartsWith("ok ") && c.Command("ping").Contains("\"app\":\"Switch\""), "pipe: ping");
            Ok(c.Command("list").StartsWith("error") && c.Command("windows").StartsWith("error") && c.Command("switch 1").StartsWith("error"), "pipe: there's no command that lists or switches windows");
            Ok(c.Command("open nonsense").StartsWith("error") && c.Command("frobnicate").StartsWith("error"), "pipe: unknown commands are errors");
            var menu = c.MenuItems(); var mj = Family.Json(menu);
            Ok(mj.Contains("\"switch\"") && mj.Contains("\"settings\"") && titles.All(t => !mj.Contains(t)), "pipe: Hub's menu (switch, settings), no titles");
            Ok(c.Invoke("hook-on") == "unknown item" && !c.S.ReplaceAltTab, "pipe: the hook can't be turned on over the pipe");
            // over the real (test) pipe, from another thread while this one keeps the UI going
            string ping = null, status = null, quitless = null;
            var pt = new Thread(() => { ping = Family.Send("Switch", "ping", 5000); status = Family.Send("Switch", "status", 8000); quitless = Family.Send("Switch", "titles", 5000); });
            pt.Start();
            var frame = new DispatcherFrame();
            new Thread(() => { pt.Join(20000); frame.Continue = false; }) { IsBackground = true }.Start();
            Dispatcher.PushFrame(frame);
            Ok(ping != null && ping.Contains("\"Switch\""), "pipe: answers over the test pipe (" + Family.PipeName("Switch").Contains(".test") + " = its own test pipe name)");
            Ok(status != null && status.StartsWith("ok {") && titles.All(x => !status.Contains(x)), "pipe: status over the pipe, no titles");
            Ok(quitless != null && quitless.StartsWith("error"), "pipe: titles are refused over the pipe");
            c.StopForTests();
        }

        // ---------------- a real DWM thumbnail, between two windows this test makes itself (off screen, never activated)
        static void RealThumbnailOwnWindows()
        {
            Window a = null, b = null;
            try
            {
                Func<string, Window> make = name => new Window { Title = name, Width = 320, Height = 200, Left = -30000, Top = -30000, WindowStyle = WindowStyle.None, ShowInTaskbar = false, ShowActivated = false, ResizeMode = ResizeMode.NoResize, Background = System.Windows.Media.Brushes.SteelBlue };
                a = make("Hallow Switch test source"); b = make("Hallow Switch test target");
                a.Show(); b.Show();
                var ha = new WindowInteropHelper(a).Handle; var hb = new WindowInteropHelper(b).Handle;
                using (var host = new ThumbHost(hb))
                {
                    var size = host.SourceSize(ha);
                    Ok(!size.IsEmpty && size.Width > 0, "DWM: a thumbnail of our own test window registers and reports its size");
                    Ok(host.Place(ha, new Rect(10, 10, 160, 100), new Rect(0, 0, 320, 200)), "DWM: it can be placed in the target");
                    Ok(!host.Place(ha, new Rect(10, 400, 160, 100), new Rect(0, 0, 320, 200)), "DWM: out of view = hidden");
                }
            }
            catch (Exception e) { Ok(false, "DWM thumbnail test: " + e.Message); }
            finally { if (a != null) a.Close(); if (b != null) b.Close(); }
        }

        // ---------------- the real hook, for a few milliseconds, passing every key on (developer smoke test)
        static void HookSmoke()
        {
            Environment.SetEnvironmentVariable("HALLOW_SWITCH_HOOK_SMOKE", "1");
            try
            {
                var sw = Stopwatch.StartNew(); bool removed;
                bool ok = HookHost.SmokeTest(25, out removed);
                Ok(ok && removed, "hook smoke test: installs, passes everything for 25 ms, removes itself (" + sw.ElapsedMilliseconds + " ms in all)");
            }
            finally { Environment.SetEnvironmentVariable("HALLOW_SWITCH_HOOK_SMOKE", null); }
        }

        static void Cleanup()
        {
            foreach (var n in new[] { "status.json", "status.json.tmp", "settings.json", "settings.json.tmp", "notice.log" })
                try { var f = Path.Combine(Dir, n); if (File.Exists(f)) File.Delete(f); } catch { }
            try { if (Directory.Exists(Path.Combine(Dir, "crashes")) && !Directory.EnumerateFileSystemEntries(Path.Combine(Dir, "crashes")).Any()) Directory.Delete(Path.Combine(Dir, "crashes")); } catch { }
            try { if (!Directory.EnumerateFileSystemEntries(Dir).Any()) Directory.Delete(Dir); else Console.WriteLine("note: left " + Dir + " (not empty)"); } catch { }
        }
    }
}
