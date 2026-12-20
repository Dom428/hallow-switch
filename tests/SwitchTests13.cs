// Hallow Switch 1.3 tests: hide apps from the switcher (Ctrl+H, Unhide in Settings) and pins that survive a restart - both saved as
// exe names only, never a window title. Made-up desktops only (FakeWinApi); nothing real is switched, closed, launched or hooked, and
// the only file touched is settings.json in the test folder (deleted again by name).
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows.Controls;

namespace HallowSwitch.Tests
{
    public static class Tests13
    {
        static Action<bool, string> Ok;
        public static void All(Action<bool, string> ok)
        {
            Ok = ok;
            Names(); HideFilters(); HideInPopup(); Unhide(); RoundTrip(); PinsSurviveRestart(); OldSettings(); NoTitlesSaved(); SettingsLists();
            DeleteSettings();
        }
        static string SettingsPath { get { return Path.Combine(Paths.Dir, "settings.json"); } }
        static void DeleteSettings() { try { if (File.Exists(SettingsPath)) File.Delete(SettingsPath); } catch { } }
        // a fresh start: no settings.json, then a controller on the made-up desktop
        static Controller Fresh(out FakeWinApi api) { DeleteSettings(); return Restart(out api); }
        // "restart": a new controller that loads whatever settings.json says (new, empty in-memory pins)
        static Controller Restart(out FakeWinApi api)
        {
            api = FakeWinApi.Sample(); var acts = new RecordingActions(); foreach (var w in api.Windows) acts.Alive.Add(w.H);
            return new Controller(false, new FakeWindowSource(api), acts, new FakeProcesses());
        }
        static Win W(List<Win> l, string title) { return l.FirstOrDefault(w => w.Title == title); }

        // ---------------- exe names
        static void Names()
        {
            Ok(AppIds.Normalize("Notepad") == "notepad.exe" && AppIds.Normalize(" NOTEPAD.EXE ") == "notepad.exe", "app ids: an exe name, lower case, ending in .exe");
            Ok(AppIds.Normalize(@"C:\Windows\notepad.exe") == null && AppIds.Normalize("") == null && AppIds.Normalize(null) == null && AppIds.Normalize(".exe") == null, "app ids: never a path or nothing");
            Ok(AppIds.Of(new Win { ProcessName = "writer", Title = "Trip plan - Writer" }) == "writer.exe" && AppIds.Of(new Win { ExePath = @"C:\Program Files\Sample\Writer.exe", ProcessName = "Writer" }) == "writer.exe", "app ids: from the exe path's file name or the process name - never the title");
            Ok(AppIds.Of(new Win { Title = "Untitled" }) == null, "app ids: a window with no known app has none");
        }

        // ---------------- hiding filters the list
        static void HideFilters()
        {
            FakeWinApi api; var c = Fresh(out api);
            var list = c.CurrentList(null); int before = list.Count;
            var files = W(list, "Holiday photos - Files");
            var msg = c.HideApp(files);
            var after = c.CurrentList(null);
            Ok(msg != null && msg.StartsWith("Hid Files") && c.S.HiddenApps.SequenceEqual(new[] { "files.exe" }), "hide: Ctrl+H hides the app by its exe name (" + msg + ")");
            Ok(after.Count == before - 1 && W(after, "Holiday photos - Files") == null && c.WindowCount == after.Count, "hide: its windows leave the list");
            api.Add("Trip photos - Files", w => { w.App = "Files"; w.Process = "files"; w.Kind = 5; w.Pid = 305; });
            Ok(W(c.CurrentList(null), "Trip photos - Files") == null, "hide: a new window of a hidden app stays out too");
            var reasons = new Dictionary<string, int>(); c.CurrentList(reasons);
            Ok(reasons.ContainsKey("hidden app") && reasons["hidden app"] == 2, "hide: --count-windows counts hidden windows");
            Ok(c.HideApp(new Win { Title = "No app" }) != null && c.S.HiddenApps.Count == 1, "hide: a window with no known app can't be hidden (it says so)");
            var term = W(after, "Terminal"); c.TogglePin(term);
            Ok(c.S.PinnedApps.Contains("terminal.exe"), "hide: (Terminal pinned)");
            c.HideApp(term);
            Ok(!c.S.PinnedApps.Contains("terminal.exe") && c.Pins.Count == 0 && W(c.CurrentList(null), "Terminal") == null, "hide: hiding a pinned app unpins it");
            var st = c.StatusJson();
            Ok(st.Contains("\"hiddenApps\":2") && st.Contains("\"pinnedApps\":0") && !st.Contains("files.exe") && !st.Contains("Holiday"), "status: hidden / pinned apps as counts only");
        }

        // ---------------- the popup: Ctrl+H on the selected window, the hint line
        static void HideInPopup()
        {
            FakeWinApi api; var c = Fresh(out api);
            var p = c.MakePopup(); p.Fill(c.CurrentList(null), 1, "hotkey");
            var texts = new List<string>(); Collect(p.Content as System.Windows.DependencyObject, texts);
            Ok(texts.Any(t => t != null && t.Contains("Ctrl+H hide app")), "popup: the hint line shows Ctrl+H hide app");
            var sel = p.SelectedWin; int n = p.Shown.Count; var app = AppIds.Of(sel);
            var msg = p.HideSelected();
            Ok(msg != null && !p.Shown.Contains(sel) && p.Shown.Count == n - 1 && p.Shown.All(w => AppIds.Of(w) != app) && c.S.HiddenApps.Contains(app), "popup: Ctrl+H hides the selected window's app (" + app + ")");
            Ok(p.SelectedWin != null && p.Selected == 1, "popup: the selection stays where it was");
            p.Close();
        }

        // ---------------- unhide brings it back
        static void Unhide()
        {
            FakeWinApi api; var c = Fresh(out api);
            c.HideApp(W(c.CurrentList(null), "Calculator"));
            Ok(W(c.CurrentList(null), "Calculator") == null, "unhide: (Calculator hidden)");
            c.UnhideApp("calculator.exe");
            Ok(c.S.HiddenApps.Count == 0 && W(c.CurrentList(null), "Calculator") != null, "unhide: Unhide brings it back");
            Ok(!File.ReadAllText(SettingsPath).Contains("calculator.exe"), "unhide: ... and it's gone from settings.json");
        }

        // ---------------- both survive a save / load
        static void RoundTrip()
        {
            FakeWinApi api; var c = Fresh(out api);
            var list = c.CurrentList(null);
            c.HideApp(W(list, "Weekend playlist - Music")); c.TogglePin(W(list, "Inbox (3) - Mail"));
            var loaded = SwitchSettings.Load();
            Ok(loaded.HiddenApps.SequenceEqual(new[] { "music.exe" }) && loaded.PinnedApps.SequenceEqual(new[] { "mail.exe" }), "settings: hidden and pinned apps survive a save / load");
            var c2 = Restart(out api); var l2 = c2.CurrentList(null);
            Ok(W(l2, "Weekend playlist - Music") == null && l2[0].Title == "Inbox (3) - Mail" && l2[0].Pinned && c2.Pins.Count == 0, "restart: the hidden app is still hidden and the pinned app's window is first (pinned)");
        }

        // ---------------- pins survive a restart; unpinning forgets the app
        static void PinsSurviveRestart()
        {
            FakeWinApi api; var c = Fresh(out api);
            var list = c.CurrentList(null);
            Ok(c.TogglePin(W(list, "Calculator")) == "Pinned to the top" && c.TogglePin(W(list, "Terminal")) == "Pinned to the top", "pins: pinned (Calculator, then Terminal)");
            Ok(c.S.PinnedApps.SequenceEqual(new[] { "calculator.exe", "terminal.exe" }), "pins: the apps are remembered by exe name, in pin order");
            var c2 = Restart(out api);
            api.Add("Trip plan - Writer", w => { w.App = "Writer"; w.Process = "writer"; w.Kind = 1; w.Pid = 301; });
            var l2 = c2.CurrentList(null);
            Ok(l2[0].Title == "Calculator" && l2[1].Title == "Terminal" && l2[0].Pinned && l2[1].Pinned && !l2[2].Pinned, "pins: after a restart the pinned apps' windows sort first again, in pin order");
            c2.TogglePin(W(l2, "Quarterly report - Writer"));
            l2 = c2.CurrentList(null);
            Ok(l2[0].Title == "Quarterly report - Writer" && l2.Count(w => w.Pinned) == 4 && W(l2, "Trip plan - Writer").Pinned, "pins: pinning one window of an app pins the app (its other windows come first too)");
            Ok(c2.TogglePin(W(l2, "Calculator")) == "Unpinned" && !c2.S.PinnedApps.Contains("calculator.exe") && !W(c2.CurrentList(null), "Calculator").Pinned, "pins: unpinning a remembered app forgets it");
            var c3 = Restart(out api); var l3 = c3.CurrentList(null);
            Ok(!W(l3, "Calculator").Pinned && W(l3, "Terminal").Pinned && c3.S.PinnedApps.SequenceEqual(new[] { "terminal.exe", "writer.exe" }), "pins: ... also after the next restart");
            c3.UnpinApp("terminal.exe"); c3.UnpinApp("writer.exe");
            Ok(SwitchSettings.Load().PinnedApps.Count == 0 && c3.CurrentList(null).All(w => !w.Pinned), "pins: Unpin in Settings forgets them");
        }

        // ---------------- an old 1.2 settings.json still loads
        static void OldSettings()
        {
            DeleteSettings();
            File.WriteAllText(SettingsPath, "{\"AllDesktops\":false,\"AskBeforeClosingGames\":true,\"GroupByApp\":true,\"GroupByMonitor\":false,\"Hotkey\":null,\"LastCrashShown\":null,\"LastUpdateCheck\":null,\"Look\":\"follow\",\"ReleaseToSwitch\":true,\"ReplaceAltTab\":false,\"ShowMinimized\":true,\"Thumbnails\":false,\"TrayHintShown\":true,\"UseHallowAccent\":true,\"UseHallowIcon\":true}");
            var s = SwitchSettings.Load();
            Ok(s.GroupByApp && !s.Thumbnails && s.TrayHintShown && s.HiddenApps != null && s.HiddenApps.Count == 0 && s.PinnedApps != null && s.PinnedApps.Count == 0, "settings: a 1.2 settings.json loads (no hidden or pinned apps)");
            FakeWinApi api; var c = Restart(out api);
            var l = c.CurrentList(null);
            Ok(l.Count >= 9 && l.All(w => !w.Pinned) && c.S.GroupByApp, "settings: ... and the list works with it (nothing hidden or pinned)");
            File.WriteAllText(SettingsPath, "{\"HiddenApps\":[\"Notepad\",\"C:\\\\Windows\\\\notepad.exe\",\"notepad.exe\",\"\"],\"PinnedApps\":null}");
            s = SwitchSettings.Load();
            Ok(s.HiddenApps.SequenceEqual(new[] { "notepad.exe" }) && s.PinnedApps != null && s.PinnedApps.Count == 0, "settings: odd entries are cleaned up on load (exe names only, each once)");
        }

        // ---------------- the saved file never has a window title in it
        static void NoTitlesSaved()
        {
            FakeWinApi api; var c = Fresh(out api);
            api.Add("Trip plan - Writer", w => { w.App = "Writer"; w.Process = "writer"; w.Kind = 1; w.Pid = 301; });
            var list = c.CurrentList(null);
            foreach (var t in new[] { "Holiday photos - Files", "Recipe ideas - Notes" }) c.HideApp(W(list, t));
            foreach (var t in new[] { "Trip plan - Writer", "Inbox (3) - Mail", "Terminal", "Calculator" }) c.TogglePin(W(list, t));
            c.S.Save();
            var json = File.ReadAllText(SettingsPath);
            var titles = api.Windows.Select(w => w.Title).Where(t => !string.IsNullOrEmpty(t)).ToList();
            var leaked = titles.Where(t => json.Contains(t)).ToList();
            Ok(json.Contains("files.exe") && json.Contains("writer.exe") && leaked.Count == 0, "privacy: settings.json has exe names only - no window title from the list" + (leaked.Count > 0 ? " (found: " + leaked.Count + ")" : ""));
            Ok(c.S.HiddenApps.Concat(c.S.PinnedApps).All(x => x.EndsWith(".exe") && x == x.ToLowerInvariant()), "privacy: every saved app is a lower-case exe name");
        }

        // ---------------- Settings: the Hidden apps list with Unhide
        static void SettingsLists()
        {
            FakeWinApi api; var c = Fresh(out api);
            var list = c.CurrentList(null);
            c.HideApp(W(list, "Holiday photos - Files")); c.HideApp(W(list, "Calculator")); c.TogglePin(W(list, "Terminal"));
            var sw = new SettingsWindow(c);
            var texts = new List<string>(); Collect(sw.Content as System.Windows.DependencyObject, texts);
            var buttons = new List<Button>(); Buttons(sw.Content as System.Windows.DependencyObject, buttons);
            Ok(texts.Contains("HIDDEN APPS") && texts.Contains("files.exe") && texts.Contains("calculator.exe") && buttons.Count(b => (b.Content as string) == "Unhide") == 2, "settings window: the Hidden apps list, an Unhide button each");
            Ok(texts.Contains("PINNED APPS") && texts.Contains("terminal.exe") && buttons.Count(b => (b.Content as string) == "Unpin") == 1, "settings window: the Pinned apps list, an Unpin button each");
            var unhide = buttons.First(b => (b.Content as string) == "Unhide");
            unhide.RaiseEvent(new System.Windows.RoutedEventArgs(Button.ClickEvent));
            Ok(c.S.HiddenApps.SequenceEqual(new[] { "calculator.exe" }) && W(c.CurrentList(null), "Holiday photos - Files") != null, "settings window: Unhide shows the app in the switcher again");
            texts.Clear(); Collect(sw.Content as System.Windows.DependencyObject, texts);
            Ok(!texts.Contains("files.exe") && texts.Contains("calculator.exe"), "settings window: ... and the list updates");
            sw.CloseForReal();
        }

        static void Collect(System.Windows.DependencyObject d, List<string> into)
        {
            if (d == null) return;
            var tb = d as TextBlock; if (tb != null) into.Add(tb.Text);
            foreach (var o in System.Windows.LogicalTreeHelper.GetChildren(d)) { var dd = o as System.Windows.DependencyObject; if (dd != null) Collect(dd, into); }
        }
        static void Buttons(System.Windows.DependencyObject d, List<Button> into)
        {
            if (d == null) return;
            var b = d as Button; if (b != null) into.Add(b);
            foreach (var o in System.Windows.LogicalTreeHelper.GetChildren(d)) { var dd = o as System.Windows.DependencyObject; if (dd != null) Buttons(dd, into); }
        }
    }
}
