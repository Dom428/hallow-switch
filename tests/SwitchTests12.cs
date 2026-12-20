// Hallow Switch 1.2 tests: group by app, pinned windows on top, recently closed windows (and starting their app again - only
// recorded here, nothing is started), the settings, status (counts only - never a title) and the update text's version. Made-up
// desktops only (FakeWinApi); nothing real is switched, closed, launched or hooked.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows.Controls;

namespace HallowSwitch.Tests
{
    public static class Tests12
    {
        static Action<bool, string> Ok;
        public static void All(Action<bool, string> ok)
        {
            Ok = ok;
            GroupingByApp(); PinsOrder(); ClosedWindows(); PopupBits(); SettingsAndStatus(); UpdateText();
        }
        static Controller Make(out FakeWinApi api, out RecordingActions acts)
        {
            api = FakeWinApi.Sample(); var src = new FakeWindowSource(api);
            acts = new RecordingActions(); foreach (var w in api.Windows) acts.Alive.Add(w.H);
            var c = new Controller(false, src, acts, new FakeProcesses());
            c.S.PinnedApps.Clear(); c.S.HiddenApps.Clear();   // 1.3: pinned apps are saved - each 1.2 test starts without any
            return c;
        }
        static void AddWriter(FakeWinApi api, string title) { api.Add(title, w => { w.App = "Writer"; w.Process = "writer"; w.Kind = 1; w.Pid = 301; }); }

        // ---------------- group by app
        static void GroupingByApp()
        {
            FakeWinApi api; RecordingActions acts; var c = Make(out api, out acts);
            AddWriter(api, "Trip plan - Writer");
            var list = c.CurrentList(null);
            var g = Grouping.ByApp(list);
            var writer = g.First(x => x.Name == "Writer");
            Ok(writer.Items.Count == 2 && g.Count(x => x.Name == "Writer") == 1 && g.Sum(x => x.Items.Count) == list.Count, "group by app: one group per app, every window once (Writer has 2)");
            Ok(g[0].Items[0] == list[0] && writer.Items[0].Order < writer.Items[1].Order, "group by app: groups in the order their newest window was used; inside a group the recently-used order stays");
            Ok(g.All(x => x.App != null && x.Monitor == -1), "group by app: each group knows its app (for the icon)");
            list[3].Pinned = true; g = Grouping.ByApp(list);
            Ok(g[0].Name == "Pinned" && g[0].Items.Count == 1 && g.Skip(1).All(x => x.Items.All(w => !w.Pinned)), "group by app: pinned windows have their own group on top");
            Ok(Grouping.AppKey(new Win { ProcessName = "", AppName = "", Title = "X" }) == "X", "group by app: a window with no app name is its own group");
        }

        // ---------------- pins
        static void PinsOrder()
        {
            FakeWinApi api; RecordingActions acts; var c = Make(out api, out acts);
            var list = c.CurrentList(null);
            var term = list.First(w => w.Title == "Terminal"); var calc = list.First(w => w.Title == "Calculator");
            Ok(c.TogglePin(calc) == "Pinned to the top" && c.TogglePin(term) == "Pinned to the top", "pins: pinned");
            list = c.CurrentList(null);
            Ok(list[0].Title == "Calculator" && list[1].Title == "Terminal" && list[0].Pinned && list[1].Pinned && !list[2].Pinned, "pins: pinned windows on top, in the order they were pinned");
            Ok(list.Select((w, i) => w.Order == i).All(x => x), "pins: the order is renumbered");
            c.ShowSwitcher("hotkey", 1);
            Ok(c.Popup.SelectedWin != null && c.Popup.SelectedWin.Title == "Aurora Drift", "pins: the window selected first is still the previous one you used (not a pin) (" + (c.Popup.SelectedWin == null ? "none" : c.Popup.SelectedWin.Title) + ")");
            Ok(c.TogglePin(calc) == "Unpinned" && c.CurrentList(null)[0].Title == "Terminal", "pins: Ctrl+P again unpins");
            api.Windows.RemoveAll(w => w.Title == "Terminal");
            Ok(c.CurrentList(null).All(w => !w.Pinned) && c.Pins.Count == 0, "pins: a closed window's pin goes with it");
            var p2 = new WindowPins(); for (int i = 1; i <= WindowPins.Max; i++) p2.Toggle(new IntPtr(i * 16));
            Ok(p2.Toggle(new IntPtr(9999)) == null && p2.Count == WindowPins.Max, "pins: at most " + WindowPins.Max);
            Ok(!File.Exists(Path.Combine(Paths.Dir, "pins.json")) && !File.ReadAllText(SettingsFile()).Contains("Terminal"), "pins: never saved (memory only)");
        }
        static string SettingsFile() { c0.S.Save(); return Path.Combine(Paths.Dir, "settings.json"); }
        static readonly Controller c0 = new Controller(false, new FakeWindowSource(FakeWinApi.Sample()), new RecordingActions(), new FakeProcesses());

        // ---------------- recently closed
        static void ClosedWindows()
        {
            FakeWinApi api; RecordingActions acts; var c = Make(out api, out acts);
            var t = new DateTime(2026, 11, 28, 20, 0, 0); c.Now = () => t;
            c.CurrentList(null);
            Ok(c.Closed.Count == 0 && c.Closed.Known >= 9, "closed: nothing yet; the open windows are known");
            api.Windows.RemoveAll(w => w.Title == "Recipe ideas - Notes");
            t = t.AddMinutes(5);
            c.CurrentList(null);
            var items = c.Closed.Items;
            Ok(items.Count == 1 && items[0].Title == "Recipe ideas - Notes" && items[0].AppName == "Notes" && items[0].When == t, "closed: a window that closed while Switch ran is on the list (title, app, when)");
            api.Windows.RemoveAll(w => w.Title == "Calculator"); t = t.AddMinutes(1); c.NoteClosed();
            Ok(c.Closed.Items[0].Title == "Calculator", "closed: newest first (the light check between lists sees it too)");
            var w2 = api.Windows.First(w => w.Title == "Terminal"); w2.Title = "Terminal - build"; c.CurrentList(null);
            Ok(c.Closed.Count == 2, "closed: a window whose title changes isn't 'closed'");
            Ok(c.Closed.Find("calc", 5).Select(x => x.Title).SequenceEqual(new[] { "Calculator" }) && c.Closed.Find("", 1).Count == 1, "closed: searchable like the list (fuzzy title / app)");
            var calc = c.Closed.Items[0];
            Ok(c.Reopen(calc) == null && c.Launched.Count == 1 && c.Launched[0].EndsWith("calculator.exe") && c.Closed.Count == 1 && c.Reopens == 1, "closed: Open app starts the app again (recorded only in test mode) and it leaves the list");
            Ok(c.Reopen(new ClosedWin { Title = "x" }) != null && c.Launched.Count == 1, "closed: with no known app nothing is started");
            for (int i = 0; i < ClosedLog.Max + 5; i++) c.Closed.Add(new Win { Title = "w" + i, AppName = "A" }, t);
            Ok(c.Closed.Count == ClosedLog.Max && c.Closed.Items[0].Title == "w" + (ClosedLog.Max + 4), "closed: at most " + ClosedLog.Max);
            c.Closed.Clear(); Ok(c.Closed.Count == 0, "closed: Clear the list");
            Ok(ClosedLog.Ago(t.AddMinutes(-3), t) == "3 min ago" && ClosedLog.Ago(t, t) == "just now" && ClosedLog.Ago(t.AddHours(-2), t) == "2 h ago", "closed: 'closed 3 min ago'");
        }

        // ---------------- the popup: Ctrl+P, Ctrl+G, recently closed under the list, Ctrl+Shift+T
        static void PopupBits()
        {
            FakeWinApi api; RecordingActions acts; var c = Make(out api, out acts);
            AddWriter(api, "Trip plan - Writer"); c.S.GroupByApp = false;
            var list = c.CurrentList(null);
            var p = c.MakePopup(); p.Monitors = 2; p.Fill(list, 1, "hotkey");
            var sel = p.SelectedWin;
            var msg = p.PinSelected();
            Ok(msg == "Pinned to the top" && p.Shown[0] == sel && p.SelectedWin == sel && sel.Pinned, "popup: Ctrl+P pins the selected window - it moves to the top and stays selected");
            p.ToggleGroupByApp();
            Ok(p.GroupByApp && c.S.GroupByApp && p.SelectedWin == sel, "popup: Ctrl+G groups by app (remembered), the selection stays");
            var order = p.Shown.Select(w => w.Title).ToList();
            int a = order.IndexOf("Quarterly report - Writer"), b = order.IndexOf("Trip plan - Writer");
            Ok(Math.Abs(a - b) == 1 && p.Shown[0] == sel, "popup: by app, an app's windows sit together and the pin stays first");
            p.ToggleGroupByApp(); Ok(!p.GroupByApp && !c.S.GroupByApp, "popup: Ctrl+G again: one list");
            Ok(p.ClosedShown.Count == 0, "popup: nothing recently closed, no section");
            api.Windows.RemoveAll(w => w.Title == "Weekend playlist - Music");
            list = c.CurrentList(null); p.Fill(list, 1, "hotkey");
            Ok(p.ClosedShown.Count == 1 && p.ClosedShown[0].Title == "Weekend playlist - Music", "popup: recently closed under the list");
            p.Text = "playlist"; Ok(p.Shown.Count == 0 && p.ClosedShown.Count == 1, "popup: the search finds a closed window too");
            p.Text = "inbx"; Ok(p.ClosedShown.Count == 0, "popup: ... and leaves it out when it doesn't match");
            p.Fill(list, 1, "alttab"); Ok(p.ClosedShown.Count == 0, "popup: not in the Alt+Tab mode (no typing, no focus there)");
            p.Fill(list, 1, "hotkey");
            var err = p.DoReopen(p.ClosedShown[0]);
            Ok(err == null && c.Launched.Count == 1 && c.Launched[0].EndsWith("music.exe") && c.Closed.Count == 0, "popup: Open app starts it again (recorded) and it leaves the list");
            p.Close();
        }

        // ---------------- settings and status
        static void SettingsAndStatus()
        {
            var s = new SwitchSettings(); s.Fix();
            Ok(!s.GroupByApp, "settings: group by app is off by default");
            var json = "{\"Thumbnails\":false,\"GroupByMonitor\":true}";
            var ser = new System.Runtime.Serialization.Json.DataContractJsonSerializer(typeof(SwitchSettings));
            SwitchSettings old; using (var ms = new MemoryStream(System.Text.Encoding.UTF8.GetBytes(json))) old = (SwitchSettings)ser.ReadObject(ms); old.Fix();
            Ok(!old.Thumbnails && old.GroupByMonitor && !old.GroupByApp && old.ShowMinimized, "settings: a 1.1 settings.json loads (group by app off)");
            FakeWinApi api; RecordingActions acts; var c = Make(out api, out acts);
            var list = c.CurrentList(null); c.TogglePin(list[2]);
            api.Windows.RemoveAll(w => w.Title == "Recipe ideas - Notes"); c.CurrentList(null);
            var st = c.StatusJson();
            Ok(st.Contains("\"pinnedWindows\":1") && st.Contains("\"recentlyClosed\":1") && st.Contains("\"groupByApp\":false") && !st.Contains("Recipe") && !st.Contains("Notes") && !st.Contains(list[2].Title), "status: counts only - never a title or app");
            var sw = new SettingsWindow(c);
            var texts = new List<string>(); Collect(sw.Content as System.Windows.DependencyObject, texts);
            Ok(texts.Contains("RECENTLY CLOSED") && texts.Contains("Recipe ideas - Notes"), "settings window: the Recently closed list");
            sw.CloseForReal();
            Ok(!File.ReadAllText(SettingsFile()).Contains("Recipe"), "nothing about closed windows is saved");
        }
        static void Collect(System.Windows.DependencyObject d, List<string> into)
        {
            if (d == null) return;
            var tb = d as TextBlock; if (tb != null) into.Add(tb.Text);
            foreach (var o in System.Windows.LogicalTreeHelper.GetChildren(d)) { var dd = o as System.Windows.DependencyObject; if (dd != null) Collect(dd, into); }
        }
        static void UpdateText()
        {
            Ok(Updater.Pretty(new Version(1, 4)) == "1.4" && Updater.Pretty(new Version(1, 4, 1)) == "1.4.1" && Updater.Pretty(new Version(1, 4, 0)) == "1.4" && Updater.Pretty(new Version(1, 4, 0, 0)) == "1.4", "update text: v1.4, v1.4.1 for a patch release, v1.4 for 1.4.0");
        }
    }
}
