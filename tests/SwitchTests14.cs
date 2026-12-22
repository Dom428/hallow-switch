// Hallow Switch 1.4 tests: same-app cycling (Alt+Shift+`), close all of an app (Shift+Delete - asks first, a normal WM_CLOSE per
// window, never for games or Hallow apps) and move to another display (Shift+arrows). Made-up desktops and made-up displays only
// (FakeWinApi, RecordingActions): nothing real is switched, moved, closed or hooked, no hotkey is registered (TryRegisterForTests),
// and the only file touched is settings.json in the test folder (deleted again by name).
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows.Controls;

namespace HallowSwitch.Tests
{
    public static class Tests14
    {
        static Action<bool, string> Ok;
        public static void All(Action<bool, string> ok)
        {
            Ok = ok;
            SameAppPlans(); SameAppKeys(); SameAppHotkey(); SameAppPopup();
            CloseAllPlans(); CloseAllPopup();
            MonitorOrder(); Neighbours(); CarryMaths(); Plans(); Workspace(); MoveController(); MovePopup();
            SettingsAndStatus();
            DeleteSettings();
        }
        static string SettingsPath { get { return Path.Combine(Paths.Dir, "settings.json"); } }
        static void DeleteSettings() { try { if (File.Exists(SettingsPath)) File.Delete(SettingsPath); } catch { } }
        // the made-up desktop plus two more Writer windows (three in all) and the recording actions knowing every window
        static Controller Make(out FakeWinApi api, out RecordingActions acts)
        {
            DeleteSettings();
            api = FakeWinApi.Sample();
            api.Add("Trip plan - Writer", w => { w.App = "Writer"; w.Process = "writer"; w.Kind = 1; w.Pid = 301; });
            api.Add("Letter to Sam - Writer", w => { w.App = "Writer"; w.Process = "writer"; w.Kind = 1; w.Pid = 302; w.Monitor = 1; });
            acts = new RecordingActions(); foreach (var w in api.Windows) acts.Alive.Add(w.H);
            return new Controller(false, new FakeWindowSource(api), acts, new FakeProcesses());
        }
        static Win W(List<Win> l, string title) { return l.FirstOrDefault(w => w.Title == title); }
        static Native.RECT R(int l, int t, int r, int b) { return new Native.RECT { Left = l, Top = t, Right = r, Bottom = b }; }
        static bool Eq(Native.RECT a, Native.RECT b) { return a.Left == b.Left && a.Top == b.Top && a.Right == b.Right && a.Bottom == b.Bottom; }
        static string S(Native.RECT r) { return r.Left + "," + r.Top + "," + r.Right + "," + r.Bottom; }

        // ---------------- which windows a same-app cycle visits
        static void SameAppPlans()
        {
            FakeWinApi api; RecordingActions acts; var c = Make(out api, out acts);
            var mru = c.CurrentList(null).OrderBy(w => c.Mru.Rank(w.Handle)).ToList();
            var p = SameApp.Plan(mru, IntPtr.Zero, 1);
            Ok(p != null && p.App == "Writer" && p.Windows.Count == 3 && p.Windows.All(w => w.ProcessName == "writer"), "same app: the app in front (Writer) - all three of its windows, nothing else");
            Ok(p.Windows[0].Title == "Quarterly report - Writer" && p.Start == 1, "same app: most recently used first, and its previous window starts selected (like Alt+Tab)");
            var visits = SameApp.Visits(p, 5, 1);
            Ok(visits.Count == 6 && visits.All(w => w.ProcessName == "writer") && visits[0] == p.Windows[1] && visits[1] == p.Windows[2] && visits[2] == p.Windows[0] && visits[3] == p.Windows[1], "same app: tapping again visits the app's windows in turn and wraps round - never another app");
            Ok(SameApp.Plan(mru, IntPtr.Zero, -1).Start == 2, "same app: backwards starts on the app's oldest window");
            var mail = W(mru, "Inbox (3) - Mail");
            var pm = SameApp.Plan(mru, mail.Handle, 1);
            Ok(pm.App == "Mail" && pm.Windows.Count == 1 && pm.Start == 0 && pm.Front == mail, "same app: the app of the window in front, even when it isn't the newest (Mail, one window)");
            var trip = W(mru, "Trip plan - Writer");
            var pt = SameApp.Plan(mru, trip.Handle, 1);
            Ok(pt.Windows.Count == 3 && pt.Start == 0, "same app: in front but not the app's newest window - the newest starts selected");
            Ok(SameApp.Plan(mru, new IntPtr(0x7777777), 1).App == "Writer", "same app: a window in front that isn't in the list (the desktop) - the most recently used app");
            Ok(SameApp.Plan(new List<Win> { new Win { Handle = new IntPtr(5), Title = "No app" } }, IntPtr.Zero, 1) == null && SameApp.Plan(new List<Win>(), IntPtr.Zero, 1) == null, "same app: no known app (or no windows) - no plan, the normal switcher opens");
            var f1 = new Win { Handle = new IntPtr(11), Title = "Photos", AppName = "Photos", ProcessName = "ApplicationFrameHost" };
            var f2 = new Win { Handle = new IntPtr(12), Title = "Weather", AppName = "Weather", ProcessName = "ApplicationFrameHost" };
            Ok(SameApp.Key(f1) != SameApp.Key(f2) && SameApp.Plan(new List<Win> { f1, f2 }, IntPtr.Zero, 1).Windows.Count == 1, "same app: two store apps behind the frame host are not one app");
        }

        static void SameAppKeys()
        {
            Ok(SameApp.OnKey(false, false, true) == SameApp.Press.OpenSameApp && SameApp.OnKey(false, false, false) == SameApp.Press.Open, "keys: closed - Alt+Shift+` opens one app's windows, Alt+` all of them");
            Ok(SameApp.OnKey(true, true, true) == SameApp.Press.Next && SameApp.OnKey(true, true, false) == SameApp.Press.Widen, "keys: one app shown - Alt+Shift+` next, Alt+` widens to every window");
            Ok(SameApp.OnKey(true, false, true) == SameApp.Press.Prev && SameApp.OnKey(true, false, false) == SameApp.Press.Next, "keys: every window shown - Shift+` still moves back, ` forward (as in 1.3)");
        }

        // ---------------- the second hotkey (never registered: TryRegisterForTests)
        static void SameAppHotkey()
        {
            var keep = Hotkey.UnderEsc;
            try
            {
                Hotkey.UnderEsc = () => 0xC0;
                Ok(Hotkeys.SameAppFor(Hotkey.Parse("Alt+`")).ToString() == "Alt+Shift+`" && Hotkeys.SameAppFor(Hotkey.Parse("Ctrl+Alt+`")).ToString() == "Ctrl+Alt+Shift+`", "hotkey: the same-app key is the switcher key plus Shift");
                Ok(Hotkeys.SameAppFor(Hotkey.Parse("Ctrl+Shift+K")).IsNone && Hotkeys.SameAppFor(new Hotkey()).IsNone, "hotkey: no same-app key when the key has Shift already (or there's no key)");
                var tried = new List<string>();
                HotkeyHost.TryRegisterForTests = hk => { tried.Add(hk.ToString()); return true; };
                var host = new HotkeyHost(); host.Apply(null); host.ApplySameApp(true);
                Ok(host.Active == "Alt+`" && host.SameAppActive == "Alt+Shift+`" && host.SameAppProblem == null && tried.Contains("Alt+Shift+`"), "hotkey: Alt+Shift+` is asked for next to Alt+`");
                host.ApplySameApp(false);
                Ok(host.SameAppActive == "" && host.SameAppKey.IsNone && host.SameAppProblem == null, "hotkey: switched off - no same-app key");
                HotkeyHost.TryRegisterForTests = hk => hk.ToString() != "Alt+Shift+`";
                host.Apply(null); host.ApplySameApp(true);
                Ok(host.Active == "Alt+`" && host.SameAppActive == "" && host.SameAppProblem != null && host.SameAppProblem.Contains("taken"), "hotkey: Alt+Shift+` taken - the switcher key still works and Settings can say why");
                HotkeyHost.TryRegisterForTests = hk => hk.ToString() != "Alt+`";
                host.Apply(null); host.ApplySameApp(true);
                Ok(host.Active == "Ctrl+Alt+`" && host.SameAppActive == "Ctrl+Alt+Shift+`", "hotkey: with the fallback key the same-app key follows it (Ctrl+Alt+Shift+`)");
                host.Dispose();
            }
            finally { Hotkey.UnderEsc = keep; HotkeyHost.TryRegisterForTests = null; }
        }

        // ---------------- the popup in same-app mode
        static void SameAppPopup()
        {
            FakeWinApi api; RecordingActions acts; var c = Make(out api, out acts);
            c.CurrentList(null); api.Windows.RemoveAll(w => w.Title == "Calculator"); c.CurrentList(null);   // a recently closed window (not shown in same-app mode)
            Ok(c.ShowSameApp(1) && c.Popup != null, "same app: the controller opens it (test mode: filled, never shown)");
            var p = c.Popup;
            Ok(p.SameAppName == "Writer" && p.Shown.Count == 3 && p.Shown.All(w => w.ProcessName == "writer") && p.Selected == 1, "same app: only Writer's windows, its previous one selected");
            Ok(p.ClosedShown.Count == 0 && c.Closed.Count == 1, "same app: recently closed stays out of it");
            Ok(p.SwitchesOnRelease, "same app: letting go of Alt after one tap switches to the app's previous window (like Cmd+` on a Mac)");
            var visited = new List<Win>();
            for (int i = 0; i < 7; i++) { p.Cycle(1); visited.Add(p.SelectedWin); }
            Ok(visited.All(w => w.ProcessName == "writer") && visited.Distinct().Count() == 3, "same app: cycling (the key again) stays inside the app and reaches each window");
            var hint = p.HintLine();
            Ok(hint.Contains("next") && hint.Contains("all windows") && hint.Contains("Shift+Del"), "same app: the hint line says how to go on, widen and close all (" + hint + ")");
            p.Text = "trip";
            Ok(p.Shown.Count == 1 && p.Shown[0].Title == "Trip plan - Writer", "same app: typing searches the app's windows only");
            p.Text = "";
            var keep = p.SelectedWin;
            p.Widen(c.CurrentList(null));
            Ok(p.SameAppName == null && p.Shown.Count == c.WindowCount && p.SelectedWin != null && p.SelectedWin.Handle == keep.Handle, "same app: the switcher key on its own shows every window again, the same window still selected");
            Ok(c.SameAppOpens == 1, "same app: counted for status.json");
            c.ShowSwitcher("hotkey", 1);
            Ok(c.Popup.SameAppName == null && c.Popup.Shown.Count == c.WindowCount, "same app: the next normal open is the full list again");
            p.Close();
        }

        // ---------------- close all: what it would close, and when it won't
        static void CloseAllPlans()
        {
            FakeWinApi api; RecordingActions acts; var c = Make(out api, out acts);
            api.Add("Hallow Hub", w => { w.App = "Hallow Hub"; w.Process = "HallowHub"; w.Pid = 400; });
            var list = c.CurrentList(null);
            var p = CloseAll.Plan(list, W(list, "Trip plan - Writer"), c.IsGameWindow);
            Ok(p.Refused == null && p.Windows.Count == 3 && p.Windows.All(w => w.ProcessName == "writer") && p.App == "Writer", "close all: every Writer window, nothing else");
            Ok(CloseAll.Question(p) == "Close all 3 Writer windows? Each gets a normal close, so Writer can still ask to save.", "close all: the question says how many and that the app may ask to save");
            var g = CloseAll.Plan(list, W(list, "Aurora Drift"), c.IsGameWindow);
            Ok(g.Refused != null && g.Refused.Contains("game") && g.Windows.Count == 0, "close all: never for a game (the app's own game detection)");
            var hub = CloseAll.Plan(list, W(list, "Hallow Hub"), c.IsGameWindow);
            Ok(hub.Refused != null && hub.Refused.Contains("Hallow") && hub.Windows.Count == 0, "close all: never for Hallow's own apps");
            Ok(CloseAll.IsHallow(new Win { ProcessName = "HallowFind" }) && CloseAll.IsHallow(new Win { AppName = "Hallow Mixer" }) && !CloseAll.IsHallow(new Win { ProcessName = "notepad", AppName = "Notepad" }), "close all: Hallow apps are told by exe name or app name");
            var odd = CloseAll.Plan(list, new Win { Handle = new IntPtr(9), Title = "Who knows" }, null);
            Ok(odd.Refused != null && odd.Windows.Count == 0, "close all: an unknown app - refused");
            var unsure = CloseAll.Plan(list, W(list, "Terminal"), w => { throw new InvalidOperationException(); });
            Ok(unsure.Refused != null && unsure.Windows.Count == 0, "close all: when the game check fails it counts as a game (refused)");
            Ok(CloseAll.Plan(list, W(list, "Inbox (3) - Mail"), c.IsGameWindow).Windows.Count == 1 && CloseAll.Question(CloseAll.Plan(list, W(list, "Inbox (3) - Mail"), null)).StartsWith("Close the only Mail window?"), "close all: an app with one window - \"the only Mail window\"");
        }

        // ---------------- close all in the popup: asks first, then a WM_CLOSE (recorded) per window - nothing else
        static void CloseAllPopup()
        {
            FakeWinApi api; RecordingActions acts; var c = Make(out api, out acts);
            api.Add("Hallow Hub", w => { w.App = "Hallow Hub"; w.Process = "hallowhub"; w.Pid = 400; });
            foreach (var w in api.Windows) acts.Alive.Add(w.H);
            var p = c.MakePopup(); var list = c.CurrentList(null); p.Fill(list, 1, "hotkey");
            var writers = list.Where(w => w.ProcessName == "writer").Select(w => w.Handle).ToList();
            p.Select(p.Shown.FindIndex(w => w.Title == "Trip plan - Writer"));
            Ok(p.AskCloseSelectedApp() == null && p.Confirming && acts.Closed.Count == 0 && p.ConfirmText.Contains("Close all 3 Writer windows"), "close all: Shift+Delete asks first - nothing closed yet");
            p.CancelConfirm();
            Ok(!p.Confirming && acts.Closed.Count == 0 && p.Shown.Count(w => w.ProcessName == "writer") == 3, "close all: Esc (Keep) closes nothing");
            p.AskCloseSelectedApp(); p.CloseSelected();   // Enter
            Ok(acts.Closed.Count == 3 && writers.All(h => acts.Closed.Contains(h)) && acts.Log.All(x => x == "close"), "close all: Enter - each Writer window gets one WM_CLOSE (recorded), and nothing but WM_CLOSE is sent");
            Ok(p.Shown.All(w => w.ProcessName != "writer") && p.SelectedWin != null && c.AppCloses == 1 && c.Closes == 3, "close all: they leave the list, the selection stays near, counted");
            acts.Log.Clear(); acts.Closed.Clear();
            p.Select(p.Shown.FindIndex(w => w.Title == "Aurora Drift"));
            var r = p.AskCloseSelectedApp();
            Ok(r != null && !p.Confirming && acts.Closed.Count == 0 && p.LastNote == r, "close all: a game - not offered (a note says why), nothing closed");
            p.Select(p.Shown.FindIndex(w => w.Title == "Hallow Hub"));
            r = p.AskCloseSelectedApp();
            Ok(r != null && r.Contains("Hallow") && !p.Confirming && acts.Closed.Count == 0, "close all: a Hallow app - not offered, nothing closed");
            var aurora = list.Where(w => w.Title == "Aurora Drift").ToList();
            Ok(c.CloseApp(aurora) == 0 && acts.Closed.Count == 0, "close all: the controller checks again - a game handed straight to it is still never closed");
            Ok(p.HintLine().Contains("Shift+Del close app") && p.HintLine().Contains("Ctrl+H hide app"), "close all: the hint line shows Shift+Del");
            p.Close();
        }

        // ---------------- displays: order, neighbours, carrying a window across
        static void MonitorOrder()
        {
            var right = new MonitorArea(1920, 0, 3840, 1080, 40); var left = new MonitorArea(-1920, 0, 0, 1080, 40); var prim = new MonitorArea(0, 0, 1920, 1080, 40);
            var o = MonitorMath.Order(new[] { right, left, prim });
            Ok(o[0] == prim && o[1] == left && o[2] == right, "displays: the primary first, then left to right (the order the groups use)");
            Ok(MonitorMath.IndexOf(R(1800, 100, 2600, 700), o) == 2 && MonitorMath.IndexOf(R(-100, 100, 300, 500), o) == 0, "displays: a window belongs to the display it's mostly on");
            Ok(MonitorMath.IndexOf(R(9000, 9000, 9100, 9100), o) == 2, "displays: a window off every display - the nearest one");
        }
        static void Neighbours()
        {
            var two = new List<MonitorArea> { new MonitorArea(0, 0, 1920, 1080, 40), new MonitorArea(1920, 0, 3840, 1080, 40) };
            Ok(MonitorMath.Neighbour(two, 0, KeyAction.Right) == 1 && MonitorMath.Neighbour(two, 0, KeyAction.Left) == 1 && MonitorMath.Neighbour(two, 1, KeyAction.Right) == 0, "neighbours: two displays - Shift+Left and Shift+Right both reach the other one");
            var three = MonitorMath.Order(new[] { new MonitorArea(0, 0, 2560, 1440, 48), new MonitorArea(-1920, 200, 0, 1280, 40), new MonitorArea(2560, 0, 4480, 1080, 40) });
            Ok(MonitorMath.Neighbour(three, 0, KeyAction.Left) == 1 && MonitorMath.Neighbour(three, 0, KeyAction.Right) == 2, "neighbours: three in a row - left and right of the primary");
            Ok(MonitorMath.Neighbour(three, 2, KeyAction.Right) == 1 && MonitorMath.Neighbour(three, 1, KeyAction.Left) == 2, "neighbours: past the last one wraps to the other end");
            var stack = MonitorMath.Order(new[] { new MonitorArea(0, 0, 1920, 1080, 40), new MonitorArea(0, -1080, 1920, 0, 0) });
            Ok(MonitorMath.Neighbour(stack, 0, KeyAction.Up) == 1 && MonitorMath.Neighbour(stack, 1, KeyAction.Down) == 0 && MonitorMath.Neighbour(stack, 0, KeyAction.Down) == 1, "neighbours: one above the other - Shift+Up / Down");
            Ok(MonitorMath.Neighbour(new List<MonitorArea> { two[0] }, 0, KeyAction.Right) == -1 && MonitorMath.Neighbour(two, 5, KeyAction.Right) == -1 && MonitorMath.Neighbour(two, 0, KeyAction.Commit) == -1, "neighbours: one display (or nonsense) - nowhere");
        }
        static void CarryMaths()
        {
            var from = R(0, 0, 1920, 1040); var to = R(1920, 0, 4480, 1400);   // 2560 x 1400
            var r = MonitorMath.Carry(R(192, 104, 1152, 728), from, to);         // 10% in, half as wide, 60% as tall
            Ok(Eq(r, R(1920 + 256, 140, 1920 + 256 + 1280, 140 + 840)), "carry: the same relative position and size in the new work area (" + S(r) + ")");
            var back = MonitorMath.Carry(r, to, from);
            Ok(Eq(back, R(192, 104, 1152, 728)), "carry: and back again lands where it was");
            var big = MonitorMath.Carry(R(-50, -20, 2100, 1200), from, R(1920, 0, 3200, 1024));
            Ok(big.Left == 1920 && big.Top == 0 && big.Width <= 1280 && big.Height <= 1024 && big.Right <= 3200, "carry: never bigger than the new work area, always inside it (" + S(big) + ")");
            var edge = MonitorMath.Carry(R(1700, 900, 2100, 1300), from, to);
            Ok(edge.Right <= to.Right && edge.Bottom <= to.Bottom && edge.Left >= to.Left, "carry: a window hanging off the edge is pulled inside");
        }
        static void Plans()
        {
            var two = new List<MonitorArea> { new MonitorArea(0, 0, 1920, 1080, 40), new MonitorArea(1920, 0, 3840, 1080, 40) };
            var p = MonitorMath.Plan(new WinPlace { Rect = R(100, 100, 900, 700) }, two, KeyAction.Right);
            Ok(p != null && p.From == 0 && p.To == 1 && Eq(p.Place.Rect, R(2020, 100, 2820, 700)) && !p.Place.Maximized, "plan: an ordinary window moves across, same place and size");
            var m = MonitorMath.Plan(new WinPlace { Rect = R(100, 100, 900, 700), Maximized = true, Monitor = 0 }, two, KeyAction.Left);
            Ok(m.To == 1 && m.Place.Maximized && m.Place.Rect.Left >= 1920, "plan: a maximized window is maximized again on the new display (its restore place moves too)");
            var mn = MonitorMath.Plan(new WinPlace { Rect = R(2000, 100, 2600, 500), Minimized = true }, two, KeyAction.Right);
            Ok(mn.From == 1 && mn.To == 0 && mn.Place.Minimized && mn.Place.Rect.Right <= 1920, "plan: a minimized window stays minimized and restores on the new display");
            var odd = MonitorMath.Plan(new WinPlace { Rect = R(100, 100, 900, 700), Maximized = true, Monitor = 1 }, two, KeyAction.Right);
            Ok(odd.From == 1 && odd.To == 0 && Eq(odd.Place.Rect, R(100, 100, 900, 700)), "plan: maximized on one display with its restore place on the other - judged by where it is now");
            Ok(MonitorMath.Plan(new WinPlace { Rect = R(0, 0, 10, 10) }, new List<MonitorArea> { two[0] }, KeyAction.Right) == null && MonitorMath.Plan(null, two, KeyAction.Right) == null, "plan: one display - nothing to do");
        }
        static void Workspace()
        {
            var prim = new MonitorArea { Bounds = R(0, 0, 1920, 1080), Work = R(60, 0, 1920, 1080) };   // the taskbar on the left
            var s = MonitorMath.WorkspaceToScreen(R(100, 100, 500, 400), prim);
            Ok(Eq(s, R(160, 100, 560, 400)) && Eq(MonitorMath.ScreenToWorkspace(s, prim), R(100, 100, 500, 400)), "placement: workspace coordinates (from the primary work area) to screen and back");
            Ok(MonitorMath.Primary(MonitorMath.Order(new[] { new MonitorArea(1920, 0, 3840, 1080, 0), prim })) == prim, "placement: the primary display is the one at 0,0");
        }

        // ---------------- the controller moves (recorded) - and never a game
        static void MoveController()
        {
            FakeWinApi api; RecordingActions acts; var c = Make(out api, out acts);
            var list = c.CurrentList(null);
            var w = W(list, "Quarterly report - Writer");
            var msg = c.MoveToDisplay(w, KeyAction.Right);
            Ok(msg == "Moved to Display 2" && acts.Moved.Count == 1 && acts.Moved[0].Key == w.Handle && acts.Moved[0].Value.Rect.Left >= 1920 && w.Monitor == 1 && c.DisplayMoves == 1, "move: Shift+Right moves it to the other display (recorded only) (" + msg + ")");
            var placed = acts.Moved[0].Value.Rect;
            Ok(Eq(placed, R(1920 + 192, 104, 1920 + 1152, 728)), "move: same relative place and size there (" + S(placed) + ")");
            var t = W(list, "Terminal"); acts.Places[t.Handle] = new WinPlace { Rect = R(2000, 50, 3000, 800), Maximized = true, Monitor = 1 };
            c.MoveToDisplay(t, KeyAction.Left);
            Ok(acts.Moved.Count == 2 && acts.Moved[1].Value.Maximized && acts.Moved[1].Value.Rect.Right <= 1920, "move: a maximized window is maximized again on the new display");
            acts.Log.Clear();
            var g = c.MoveToDisplay(W(list, "Aurora Drift"), KeyAction.Right);
            Ok(g.StartsWith("Games") && !acts.Log.Contains("move") && acts.Moved.Count == 2, "move: a game is never moved");
            var gone = W(list, "Calculator"); acts.Alive.Remove(gone.Handle);
            Ok(c.MoveToDisplay(gone, KeyAction.Right) == "That window has closed." && acts.Moved.Count == 2, "move: a closed window - nothing happens");
            acts.Mons = new List<MonitorArea> { new MonitorArea(0, 0, 1920, 1080, 40) };
            Ok(c.MoveToDisplay(w, KeyAction.Left) == "There's only one display." && acts.Moved.Count == 2, "move: one display - nothing happens");
        }
        static void MovePopup()
        {
            FakeWinApi api; RecordingActions acts; var c = Make(out api, out acts);
            var p = c.MakePopup(); p.Monitors = 2; p.GroupByMonitor = true; p.Fill(c.CurrentList(null), 1, "hotkey");
            var sel = p.SelectedWin;
            p.Select(p.Shown.FindIndex(w => w.Title == "Holiday photos - Files"));
            var files = p.SelectedWin;
            var msg = p.MoveSelected(KeyAction.Right);
            Ok(msg == "Moved to Display 2" && p.SelectedWin == files && files.Monitor == 1 && p.Shown.IndexOf(files) >= p.Shown.FindIndex(w => w.Monitor == 1), "move: from the switcher - it moves to Display 2's group and stays selected");
            Ok(acts.Log.All(x => x == "move") && acts.Closed.Count == 0, "move: nothing but the move is sent (no switch, no close)");
            p.Close();
        }

        // ---------------- Settings and status.json
        static void SettingsAndStatus()
        {
            DeleteSettings();
            Ok(new SwitchSettings().SameAppKey && SwitchSettings.Load().SameAppKey, "settings: same-app cycling is on by default");
            File.WriteAllText(SettingsPath, "{\"GroupByApp\":true,\"HiddenApps\":[],\"PinnedApps\":[\"mail.exe\"],\"Thumbnails\":true}");
            var s = SwitchSettings.Load();
            Ok(s.SameAppKey && s.GroupByApp && s.PinnedApps.SequenceEqual(new[] { "mail.exe" }), "settings: a 1.3 settings.json loads with same-app cycling on");
            FakeWinApi api; RecordingActions acts; var c = Make(out api, out acts);
            c.SetSameAppKey(false);
            Ok(!SwitchSettings.Load().SameAppKey, "settings: switching it off is saved");
            c.SetSameAppKey(true);
            var sw = new SettingsWindow(c);
            var texts = new List<string>(); Collect(sw.Content as System.Windows.DependencyObject, texts);
            var boxes = new List<CheckBox>(); Boxes(sw.Content as System.Windows.DependencyObject, boxes);
            Ok(boxes.Any(b => b.Content is TextBlock && ((TextBlock)b.Content).Text.Contains("shows only the windows of the app in front") && b.IsChecked == true), "settings window: the same-app switch (on)");
            Ok(texts.Any(t => t != null && t.Contains("Shift+Delete closes every window of the selected app") && t.Contains("never for a game")), "settings window: Shift+Delete and Shift+arrows are explained");
            sw.CloseForReal();
            c.ShowSameApp(1);
            var list = c.CurrentList(null); var p = c.MakePopup(); p.Fill(list, 0, "hotkey");
            p.Select(p.Shown.FindIndex(w => w.Title == "Trip plan - Writer")); p.AskCloseSelectedApp(); p.CloseSelected();
            c.MoveToDisplay(W(list, "Terminal"), KeyAction.Left);
            var st = c.StatusJson();
            Ok(st.Contains("\"sameAppOpens\":1") && st.Contains("\"appCloses\":1") && st.Contains("\"displayMoves\":1") && st.Contains("\"sameAppHotkey\""), "status: same-app opens, app closes and display moves as counts");
            var leaked = api.Windows.Select(w => w.Title).Where(t => !string.IsNullOrEmpty(t) && st.Contains(t)).ToList();
            Ok(leaked.Count == 0 && !st.Contains("writer"), "status: still no window title or app name");
            p.Close();
        }

        static void Collect(System.Windows.DependencyObject d, List<string> into)
        {
            if (d == null) return;
            var tb = d as TextBlock; if (tb != null) into.Add(tb.Text);
            foreach (var o in System.Windows.LogicalTreeHelper.GetChildren(d)) { var dd = o as System.Windows.DependencyObject; if (dd != null) Collect(dd, into); }
        }
        static void Boxes(System.Windows.DependencyObject d, List<CheckBox> into)
        {
            if (d == null) return;
            var b = d as CheckBox; if (b != null) into.Add(b);
            foreach (var o in System.Windows.LogicalTreeHelper.GetChildren(d)) { var dd = o as System.Windows.DependencyObject; if (dd != null) Boxes(dd, into); }
        }
    }
}
