// Hallow Switch 1.5 tests: the larger preview, type-to-search highlighting and the Esc / Backspace keys, several windows at once
// (mark, close after one question, minimise - never a game), reordering pinned windows and pinned apps, and per-game exceptions.
// Made-up desktops only (FakeWinApi, RecordingActions): nothing real is switched, closed, minimised or hooked; keys are pressed through
// SwitchPopup.HandleKey (no real keyboard), and the only file touched is settings.json in the test folder (deleted again by name).
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows.Input;

namespace HallowSwitch.Tests
{
    public static class Tests15
    {
        static Action<bool, string> Ok;
        public static void All(Action<bool, string> ok)
        {
            Ok = ok;
            PreviewPlaces(); PreviewPopup(); PreviewSetting();
            MatchPositions(); MatchHighlight(); SearchKeys();
            MarkLogic(); MarkPopup(); BatchClose(); BatchMinimize(); MarkKeys();
            PinReorder(); PinAppsInSettings();
            GameRuleLogic(); GameRuleController(); GameRulePopup(); GameRuleSettings(); GuardRules(); HookQ();
            Status();
            DeleteSettings();
        }
        static string SettingsPath { get { return Path.Combine(Paths.Dir, "settings.json"); } }
        static void DeleteSettings() { try { if (File.Exists(SettingsPath)) File.Delete(SettingsPath); } catch { } }
        static Controller Make(out FakeWinApi api, out RecordingActions acts)
        {
            DeleteSettings();
            api = FakeWinApi.Sample();
            api.Add("Trip plan - Writer", w => { w.App = "Writer"; w.Process = "writer"; w.Kind = 1; w.Pid = 301; });
            acts = new RecordingActions(); foreach (var w in api.Windows) acts.Alive.Add(w.H);
            return new Controller(false, new FakeWindowSource(api), acts, new FakeProcesses());
        }
        static SwitchPopup Open(Controller c, int select)
        {
            var p = c.MakePopup(); p.Monitors = c.MonitorCount; p.Fill(c.CurrentList(null), select, "hotkey"); return p;
        }
        static Win W(SwitchPopup p, string title) { return p.Shown.FirstOrDefault(w => w.Title == title); }
        static int At(SwitchPopup p, string title) { return p.Shown.FindIndex(w => w.Title == title); }

        // ---------------- the preview
        static void PreviewPlaces()
        {
            Ok(PreviewMath.Place(true, true, 1920) == PreviewPlace.Beside && PreviewMath.Place(true, true, 900) == PreviewPlace.Above && PreviewMath.Place(true, true, 500) == PreviewPlace.Off, "preview: beside the grid on a wide display, above it on a narrower one, none on a very narrow one");
            Ok(PreviewMath.Place(false, true, 1920) == PreviewPlace.Off && PreviewMath.Place(true, false, 1920) == PreviewPlace.Off, "preview: off when switched off, and never in the compact list (no thumbnails)");
            Ok(PreviewMath.Width(1920) == 480 && PreviewMath.Width(1100) == 340 && PreviewMath.Width(3840) == 500 && PreviewMath.BoxHeight(480) == 300, "preview: a quarter of the display, 340-500 wide, a 16:10 picture");
        }
        static void PreviewPopup()
        {
            FakeWinApi api; RecordingActions acts; var c = Make(out api, out acts);
            var p = Open(c, 1);
            p.SizeFor(1920, 1040);
            Ok(p.PreviewAt == PreviewPlace.Beside && p.PreviewWidth == 480 && p.PreviewWin == p.SelectedWin && p.PreviewTitleText == p.SelectedWin.Title, "preview: shows the selected window (" + p.PreviewTitleText + ")");
            Ok(p.PreviewSubText.Contains("a game") && p.PreviewSubText.Contains("Display 2"), "preview: its line says which display and that it's a game (" + p.PreviewSubText + ")");
            double wide = p.Width;
            p.Select(At(p, "Weekend playlist - Music"));
            Ok(p.PreviewWin.Title == "Weekend playlist - Music" && p.PreviewSubText.Contains("minimized"), "preview: follows the selection (a minimized window says so - no live picture)");
            p.MoveGrid(KeyAction.Right);
            Ok(p.PreviewWin == p.SelectedWin, "preview: arrow keys move it along");
            Ok(p.Columns <= 4 && p.Width <= 1920 * 0.94, "preview: the grid makes room for it (" + p.Columns + " columns, " + Math.Round(p.Width) + " wide)");
            p.Preview = false; p.SizeFor(1920, 1040);
            Ok(p.PreviewAt == PreviewPlace.Off && p.PreviewWin == null && p.Width < wide, "preview: off - the popup is narrower again");
            p.Preview = true; p.SizeFor(900, 1040);
            Ok(p.PreviewAt == PreviewPlace.Above && p.PreviewWin == p.SelectedWin, "preview: on a 900-wide display it sits above the grid");
            p.Text = "zzzz";
            Ok(p.PreviewWin == null && p.PreviewTitleText == "No window selected", "preview: nothing matches - it says so");
            p.Close();
            var q = c.MakePopup(); q.Thumbnails = false; q.Fill(c.CurrentList(null), 1, "hotkey"); q.SizeFor(1920, 1040);
            Ok(q.PreviewAt == PreviewPlace.Off, "preview: never in the compact list");
            q.Close();
        }
        static void PreviewSetting()
        {
            DeleteSettings();
            Ok(new SwitchSettings().Preview && SwitchSettings.Load().Preview, "preview setting: on by default");
            File.WriteAllText(SettingsPath, "{\"GroupByApp\":true,\"PinnedApps\":[\"mail.exe\"],\"SameAppKey\":true}");
            var s = SwitchSettings.Load();
            Ok(s.Preview && s.NeverGames.Count == 0 && s.AlwaysGames.Count == 0 && s.PinnedApps.SequenceEqual(new[] { "mail.exe" }), "settings: a 1.4 settings.json loads (preview on, no game exceptions)");
            FakeWinApi api; RecordingActions acts; var c = Make(out api, out acts);
            var p = Open(c, 1); p.SizeFor(1920, 1040);
            Ok(p.HandleKey(Key.E, ModifierKeys.Control) && !p.Preview && p.PreviewAt == PreviewPlace.Off && !SwitchSettings.Load().Preview, "preview: Ctrl+E turns it off, and that's remembered");
            p.HandleKey(Key.E, ModifierKeys.Control);
            Ok(p.Preview && p.PreviewAt == PreviewPlace.Beside && SwitchSettings.Load().Preview, "preview: Ctrl+E again - back on");
            p.Close();
        }

        // ---------------- type to search: the highlight, Esc and Backspace
        static void MatchPositions()
        {
            Ok(Fuzzy.Positions("inbx", "Inbox (3) - Mail").SequenceEqual(new[] { 0, 1, 2, 4 }), "highlight: fuzzy letters in order (inbx in Inbox)");
            Ok(Fuzzy.Positions("es", "Recipe ideas - Notes").SequenceEqual(new[] { 18, 19 }), "highlight: a plain substring is highlighted where Score found it");
            Ok(Fuzzy.Positions("trip wri", "Trip plan - Writer").SequenceEqual(new[] { 0, 1, 2, 3, 12, 13, 14 }), "highlight: every word of the search");
            Ok(Fuzzy.Positions("mail", "Quarterly report - Writer").Count == 0 && Fuzzy.Positions("", "Anything").Count == 0 && Fuzzy.Positions("x", null).Count == 0, "highlight: a word that doesn't match the title (or no search) highlights nothing");
            Ok(Fuzzy.Positions("QUART", "Quarterly report").SequenceEqual(new[] { 0, 1, 2, 3, 4 }), "highlight: not case sensitive");
            var big = new List<Win>(); for (int i = 0; i < 2000; i++) big.Add(new Win { Handle = new IntPtr(1000 + i), Title = "Document number " + i + " - Writer", AppName = "Writer", Order = i });
            var t0 = DateTime.UtcNow; int n = 0; foreach (var w in Fuzzy.Filter(big, "doc 19")) { Fuzzy.Positions("doc 19", w.Title); n++; }
            var ms = (DateTime.UtcNow - t0).TotalMilliseconds;
            Ok(n > 0 && ms < 1500, "search: 2000 made-up windows filtered and highlighted quickly (" + n + " matches, " + Math.Round(ms) + " ms)");
        }
        static void MatchHighlight()
        {
            FakeWinApi api; RecordingActions acts; var c = Make(out api, out acts);
            api.Add("Untitled", w => { w.App = "Sketchpad"; w.Process = "sketchpad"; w.Kind = 1; w.Pid = 330; });
            var p = Open(c, 1);
            p.Text = "es";
            Ok(p.MatchedIn(W(p, "Recipe ideas - Notes")) == "es", "highlight: the tile shows the matched letters (es)");
            p.Text = "inbx";
            Ok(p.MatchedIn(W(p, "Inbox (3) - Mail")) == "Inbx", "highlight: fuzzy letters on the tile (Inbx)");
            p.Text = "sketch";
            Ok(p.Shown.Count == 1 && p.Shown[0].Title == "Untitled" && p.MatchedIn(p.Shown[0]) == "","highlight: matched by app name only - the title has nothing lit");
            p.Text = "";
            Ok(p.Shown.All(w => p.MatchedIn(w) == ""), "highlight: cleared with the search");
            p.Close();
        }
        static void SearchKeys()
        {
            FakeWinApi api; RecordingActions acts; var c = Make(out api, out acts);
            var p = Open(c, 1);
            p.Text = "mail";
            Ok(p.HandleKey(Key.Escape, ModifierKeys.None) && p.Text == "" && p.Shown.Count == c.WindowCount, "Esc: clears the search first (the switcher stays open)");
            Ok(!p.HandleKey(Key.Q, ModifierKeys.None) && acts.Closed.Count == 0, "Q on its own just types (closing is Alt+Q / Ctrl+Q)");
            Ok(!p.HandleKey(Key.Back, ModifierKeys.None), "Backspace in an empty search (all windows): nothing happens");
            p.Close();
            c.ShowSameApp(1); var s = c.Popup;
            Ok(s.SameAppName == "Writer", "Backspace: (one app shown)");
            s.Text = "trip";
            Ok(!s.HandleKey(Key.Back, ModifierKeys.None) || s.SameAppName != null, "Backspace with text: just deletes text, still one app");
            s.Text = "";
            Ok(s.HandleKey(Key.Back, ModifierKeys.None) && s.SameAppName == null && s.Shown.Count == c.WindowCount, "Backspace in an empty search while one app is shown: every window again");
            s.Close();
        }

        // ---------------- several windows at once
        static void MarkLogic()
        {
            var list = Enumerable.Range(1, 6).Select(i => new Win { Handle = new IntPtr(i * 16), Title = "W" + i }).ToList();
            var m = new Marks();
            Ok(m.Toggle(list[1].Handle) && m.Count == 1 && !m.Toggle(list[1].Handle) && m.Count == 0, "marks: toggle on and off");
            m.Toggle(list[1].Handle);
            Ok(m.Range(list, list[4].Handle) == 3 && m.In(list).Select(w => w.Title).SequenceEqual(new[] { "W2", "W3", "W4", "W5" }), "marks: Shift+click marks from the last one to this one, in the order shown");
            m.Prune(new HashSet<IntPtr>(list.Take(3).Select(w => w.Handle)));
            Ok(m.Count == 2, "marks: closed windows drop out");
            m.Clear(); Ok(m.Count == 0 && m.Anchor == IntPtr.Zero, "marks: clear");
            var game = new Win { Handle = new IntPtr(99), Title = "Game", AppName = "Aurora Drift", IsGame = true };
            var plan = Batch.Plan(new[] { list[0], game, list[2] }, null);
            Ok(plan.Windows.Count == 2 && plan.Skipped.Count == 1 && Batch.CloseQuestion(plan).StartsWith("Close 2 windows?") && Batch.CloseQuestion(plan).Contains("Aurora Drift looks like a game"), "batch: games are left out, and the question says so");
            var unsure = Batch.Plan(new[] { list[0] }, w => { throw new InvalidOperationException(); });
            Ok(unsure.Windows.Count == 0 && unsure.Skipped.Count == 1, "batch: when the game check fails it counts as a game (left out)");
        }
        static void MarkPopup()
        {
            FakeWinApi api; RecordingActions acts; var c = Make(out api, out acts);
            var p = Open(c, 1);
            Ok(!p.MarkBarShown, "marks: none - the usual status line");
            p.ToggleMark(W(p, "Inbox (3) - Mail")); p.ToggleMark(W(p, "Terminal"));
            Ok(p.Marked.Count == 2 && p.MarkBarShown && p.MarkBarText.StartsWith("2 windows selected") && p.SelectedWin.Title == "Terminal", "marks: Ctrl+click two - the bar says 2 selected, the last one clicked is selected");
            p.MarkRange(W(p, "Calculator"));
            Ok(p.Marked.Count > 2 && p.IsMarked(W(p, "Calculator")) && p.IsMarked(W(p, "Recipe ideas - Notes")) && !p.IsMarked(W(p, "Holiday photos - Files")), "marks: Shift+click marks the range up to it (" + p.Marked.Count + ")");
            p.ClearMarks(); p.ToggleMark(W(p, "Inbox (3) - Mail")); p.ToggleMark(W(p, "Terminal"));
            p.Text = "mail";
            Ok(p.Marked.Count == 1 && p.MarkBarText.Contains("1 more outside the search"), "marks: a search shows only what it matches - and says one more is marked outside it");
            p.Text = "";
            Ok(p.Marked.Count == 2, "marks: clearing the search brings them back");
            Ok(p.HandleKey(Key.Escape, ModifierKeys.None) && p.Marked.Count == 0 && !p.MarkBarShown, "Esc: unmarks first");
            p.Close();
        }
        static void BatchClose()
        {
            FakeWinApi api; RecordingActions acts; var c = Make(out api, out acts);
            var p = Open(c, 1);
            foreach (var t in new[] { "Inbox (3) - Mail", "Aurora Drift", "Terminal" }) p.ToggleMark(W(p, t));
            Ok(p.AskCloseMarked() == null && p.Confirming && acts.Closed.Count == 0 && p.ConfirmText.StartsWith("Close 2 windows?") && p.ConfirmText.Contains("game"), "batch close: one question first, the game left out (" + p.ConfirmText + ")");
            p.CancelConfirm();
            Ok(!p.Confirming && acts.Closed.Count == 0 && p.Marked.Count == 3 && p.MarkBarShown, "batch close: Keep closes nothing and the marks stay");
            p.HandleKey(Key.Delete, ModifierKeys.None);
            Ok(p.Confirming, "batch close: Delete with windows marked asks about all of them");
            p.HandleKey(Key.Enter, ModifierKeys.None);
            var mail = api.Windows.First(w => w.Title == "Inbox (3) - Mail").H; var term = api.Windows.First(w => w.Title == "Terminal").H; var game = api.Windows.First(w => w.Title == "Aurora Drift").H;
            Ok(acts.Closed.Count == 2 && acts.Closed.Contains(mail) && acts.Closed.Contains(term) && !acts.Closed.Contains(game) && acts.Log.All(x => x == "close"), "batch close: Enter - one WM_CLOSE each (recorded), never the game, nothing but closes");
            Ok(p.Marked.Count == 0 && W(p, "Terminal") == null && W(p, "Aurora Drift") != null && c.BatchCloses == 1 && c.Closes == 2 && p.SelectedWin != null, "batch close: they leave the list, marks cleared, counted");
            acts.Closed.Clear();
            p.ToggleMark(W(p, "Aurora Drift"));
            p.ToggleMark(W(p, "Quarterly report - Writer"));
            p.ToggleMark(W(p, "Quarterly report - Writer"));
            p.AskCloseMarked();
            Ok(p.Confirming && p.ConfirmText.Contains("looks like a game") && acts.Closed.Count == 0, "batch close: only one marked (a game) - the single-window question for games");
            p.CancelConfirm(); p.ClearMarks();
            api.Windows.First(w => w.Title == "Recipe ideas - Notes").Game = true;
            p.Fill(c.CurrentList(null), 0, "hotkey");
            p.ToggleMark(W(p, "Aurora Drift")); p.ToggleMark(W(p, "Recipe ideas - Notes"));
            var r = p.AskCloseMarked();
            Ok(r != null && !p.Confirming && acts.Closed.Count == 0, "batch close: only games marked - not offered, a note says why");
            p.Close();
        }
        static void BatchMinimize()
        {
            FakeWinApi api; RecordingActions acts; var c = Make(out api, out acts);
            var p = Open(c, 1);
            foreach (var t in new[] { "Inbox (3) - Mail", "Aurora Drift", "Holiday photos - Files" }) p.ToggleMark(W(p, t));
            var msg = p.MinimizeMarked();
            var mail = api.Windows.First(w => w.Title == "Inbox (3) - Mail").H; var files = api.Windows.First(w => w.Title == "Holiday photos - Files").H; var game = api.Windows.First(w => w.Title == "Aurora Drift").H;
            Ok(acts.MinimizedNow.Count == 2 && acts.MinimizedNow.Contains(mail) && acts.MinimizedNow.Contains(files) && !acts.MinimizedNow.Contains(game), "minimise: the marked windows (recorded), never the game");
            Ok(msg != null && msg.StartsWith("Minimised 2 windows") && msg.Contains("game"), "minimise: says what it did (" + msg + ")");
            Ok(W(p, "Inbox (3) - Mail").Minimized && p.Marked.Count == 0 && W(p, "Inbox (3) - Mail") != null && acts.Closed.Count == 0 && c.Minimizes == 1, "minimise: they stay in the list, shown as minimized; nothing closed; counted");
            acts.MinimizedNow.Clear(); p.Select(At(p, "Terminal"));
            Ok(p.HandleKey(Key.M, ModifierKeys.Control) && acts.MinimizedNow.Count == 1 && acts.MinimizedNow[0] == api.Windows.First(w => w.Title == "Terminal").H, "minimise: Ctrl+M with nothing marked - the selected window");
            acts.MinimizedNow.Clear(); p.Select(At(p, "Aurora Drift"));
            p.MinimizeMarked();
            Ok(acts.MinimizedNow.Count == 0, "minimise: a game on its own isn't minimised either");
            p.Close();
        }
        static void MarkKeys()
        {
            FakeWinApi api; RecordingActions acts; var c = Make(out api, out acts);
            var p = Open(c, 1);
            p.Select(At(p, "Terminal"));
            Ok(p.HandleKey(Key.Space, ModifierKeys.Control) && p.IsMarked(W(p, "Terminal")), "keys: Ctrl+Space marks the selected one");
            Ok(p.HandleKey(Key.Space, ModifierKeys.Control) && !p.IsMarked(W(p, "Terminal")), "keys: ... and again unmarks it");
            Ok(p.HandleKey(Key.A, ModifierKeys.Control) && p.Marked.Count == p.Shown.Count, "keys: Ctrl+A (empty search) marks every window shown");
            p.ClearMarks();
            p.Text = "writer";
            Ok(!p.HandleKey(Key.A, ModifierKeys.Control) && p.Marked.Count == 0, "keys: Ctrl+A with text selects the text, as usual");
            Ok(p.HandleKey(Key.A, ModifierKeys.Control | ModifierKeys.Shift) && p.Marked.Count == 2 && p.Marked.All(w => w.ProcessName == "writer"), "keys: Ctrl+Shift+A marks every match");
            p.ClearMarks(); p.Text = "";
            p.Select(At(p, "Calculator"));
            var calc = api.Windows.First(w => w.Title == "Calculator").H;
            Ok(p.HandleKey(Key.Q, ModifierKeys.Alt) && acts.Closed.Contains(calc), "keys: Alt+Q closes the selected window (like Cmd+Q)");
            p.Select(At(p, "Aurora Drift"));
            Ok(p.HandleKey(Key.Q, ModifierKeys.Control) && p.Confirming && !acts.Closed.Contains(api.Windows.First(w => w.Title == "Aurora Drift").H), "keys: Ctrl+Q on a game asks first");
            p.HandleKey(Key.Escape, ModifierKeys.None);
            Ok(!p.Confirming, "keys: Esc - keep it");
            p.Close();
        }

        // ---------------- reordering pins
        static void PinReorder()
        {
            Ok(Enumerable.Range(0, 1).All(_ => { var l = new List<int> { 1, 2, 3, 4 }; return PinOrder.Move(l, 0, 2) && l.SequenceEqual(new[] { 2, 3, 1, 4 }); }), "reorder: move an item along");
            Ok(Enumerable.Range(0, 1).All(_ => { var l = new List<int> { 1, 2 }; return !PinOrder.Move(l, 1, 1) && !PinOrder.Move(l, 5, 0) && PinOrder.Move(l, 1, -3) && l.SequenceEqual(new[] { 2, 1 }); }), "reorder: nothing to do / out of range / clamped");
            FakeWinApi api; RecordingActions acts; var c = Make(out api, out acts);
            var l0 = c.CurrentList(null);
            c.Pins.Toggle(l0.First(w => w.Title == "Terminal").Handle); c.Pins.Toggle(l0.First(w => w.Title.StartsWith("Inbox")).Handle);
            c.S.PinnedApps.Clear(); c.S.PinnedApps.AddRange(new[] { "terminal.exe", "mail.exe", "writer.exe" });
            var p = Open(c, 0);
            Ok(p.Shown.Take(4).Select(w => w.Title).SequenceEqual(new[] { "Terminal", "Inbox (3) - Mail", "Quarterly report - Writer", "Trip plan - Writer" }), "pins: Terminal, Mail, then Writer's two windows (a pinned app)");
            Ok(p.DropPinned(W(p, "Terminal"), W(p, "Quarterly report - Writer")), "pins: drop Terminal onto a Writer window");
            Ok(p.Shown.Take(4).Select(w => w.Title).SequenceEqual(new[] { "Inbox (3) - Mail", "Quarterly report - Writer", "Terminal", "Trip plan - Writer" }) && p.SelectedWin.Title == "Terminal", "pins: the new order, the dragged window still selected");
            Ok(c.S.PinnedApps.SequenceEqual(new[] { "mail.exe", "writer.exe", "terminal.exe" }) && SwitchSettings.Load().PinnedApps.SequenceEqual(new[] { "mail.exe", "writer.exe", "terminal.exe" }), "pins: the saved apps follow the same order (exe names only)");
            p.Select(At(p, "Inbox (3) - Mail"));
            Ok(p.HandleKey(Key.Right, ModifierKeys.Control | ModifierKeys.Shift) && p.Shown[1].Title == "Inbox (3) - Mail" && p.SelectedWin.Title == "Inbox (3) - Mail" && acts.Moved.Count == 0, "pins: Ctrl+Shift+Right moves the selected pin later (and never moves the window to a display)");
            Ok(p.HandleKey(Key.Left, ModifierKeys.Control | ModifierKeys.Shift) && p.Shown[0].Title == "Inbox (3) - Mail", "pins: Ctrl+Shift+Left earlier again");
            Ok(!p.MovePinned(W(p, "Inbox (3) - Mail"), -1), "pins: already first - nothing to do");
            Ok(!p.MovePinned(W(p, "Calculator"), 1) && p.LastNote != null && p.LastNote.Contains("Ctrl+P"), "pins: a window that isn't pinned can't be moved (a note says how to pin)");
            Ok(!p.DropPinned(W(p, "Terminal"), W(p, "Calculator")), "pins: dropping onto a window that isn't pinned does nothing");
            var restart = new WindowPins(); restart.SetOrder(new[] { new IntPtr(1), new IntPtr(1), IntPtr.Zero, new IntPtr(2) });
            Ok(restart.Order.SequenceEqual(new[] { new IntPtr(1), new IntPtr(2) }), "pins: a set order keeps each window once");
            Ok(c.PinMoves >= 3, "pins: moves counted");
            p.Close();
        }
        static void PinAppsInSettings()
        {
            FakeWinApi api; RecordingActions acts; var c = Make(out api, out acts);
            c.S.PinnedApps.AddRange(new[] { "a.exe", "b.exe", "c.exe" });
            Ok(c.MovePinnedApp(0, 2) && c.S.PinnedApps.SequenceEqual(new[] { "b.exe", "c.exe", "a.exe" }) && SwitchSettings.Load().PinnedApps.SequenceEqual(new[] { "b.exe", "c.exe", "a.exe" }), "settings: a pinned app moved (saved)");
            Ok(!c.MovePinnedApp(1, 1) && !c.MovePinnedApp(7, 0), "settings: no move - nothing saved");
            var sw = new SettingsWindow(c);
            Ok(sw.PinRowCount == 3, "settings window: one row per pinned app");
            sw.CloseForReal();
        }

        // ---------------- per-game exceptions
        static void GameRuleLogic()
        {
            var s = new SwitchSettings();
            Ok(GameRules.Set(s, "Video Player.EXE", GameRule.Never) == "video player.exe" && s.NeverGames.SequenceEqual(new[] { "video player.exe" }), "game rules: an exe name, lower case");
            Ok(GameRules.Set(s, "video player.exe", GameRule.Always) != null && s.AlwaysGames.Count == 1 && s.NeverGames.Count == 0, "game rules: on one list only (always takes it off never)");
            Ok(GameRules.Of("VIDEO PLAYER", s.NeverGames, s.AlwaysGames) == GameRule.Always && GameRules.Of("other.exe", s.NeverGames, s.AlwaysGames) == GameRule.Auto, "game rules: looked up by exe name");
            Ok(GameRules.Set(s, "video player.exe", GameRule.Auto) != null && s.AlwaysGames.Count == 0 && s.NeverGames.Count == 0, "game rules: back to automatic takes it off both");
            Ok(GameRules.Set(s, @"C:\Games\x.exe", GameRule.Never) == null && GameRules.Set(s, "", GameRule.Never) == null && s.NeverGames.Count == 0, "game rules: never a path or nothing");
            Ok(GameRules.Apply(GameRule.Never, true) == false && GameRules.Apply(GameRule.Always, false) && GameRules.Apply(GameRule.Auto, true) && !GameRules.Apply(GameRule.Auto, false), "game rules: never / always override what was detected");
            Ok(GameRules.Keys(new[] { "game.exe", "tool" }).SequenceEqual(new[] { "game", "tool" }), "game rules: the game watcher's keys (no .exe)");
            var f = new SwitchSettings { NeverGames = new List<string> { "A.exe", "a.exe", "b" }, AlwaysGames = new List<string> { "b.exe" } }; f.Fix();
            Ok(f.NeverGames.SequenceEqual(new[] { "a.exe" }) && f.AlwaysGames.SequenceEqual(new[] { "b.exe" }), "settings: game lists cleaned on load (each once, never on both)");
        }
        static void GameRuleController()
        {
            FakeWinApi api; RecordingActions acts; var c = Make(out api, out acts);
            var list = c.CurrentList(null);
            var aurora = list.First(w => w.Title == "Aurora Drift");
            Ok(c.IsGameWindow(aurora), "game rules: Aurora Drift is detected as a game");
            var msg = c.SetGameRule("auroradrift.exe", GameRule.Never);
            list = c.CurrentList(null); aurora = list.First(w => w.Title == "Aurora Drift");
            Ok(msg.Contains("never") && !c.IsGameWindow(aurora) && !aurora.IsGame && SwitchSettings.Load().NeverGames.Contains("auroradrift.exe"), "game rules: never a game - not a game any more (saved)");
            Ok(CloseAll.Plan(list, aurora, c.IsGameWindow).Refused == null, "game rules: ... so close all of it is offered now");
            c.SetGameRule("terminal.exe", GameRule.Always);
            list = c.CurrentList(null);
            Ok(list.First(w => w.Title == "Terminal").IsGame && c.IsGameWindow(list.First(w => w.Title == "Terminal")) && c.Games.Extra().Contains("terminal"), "game rules: always a game - Terminal counts as one (and as a game running)");
            Ok(c.MoveToDisplay(list.First(w => w.Title == "Terminal"), KeyAction.Right).StartsWith("Games") && acts.Moved.Count == 0, "game rules: an always-a-game app is never moved");
            Ok(c.SetGameRule("not a/path", GameRule.Never).Contains("exe name"), "game rules: a bad name is refused with a reason");
        }
        static void GameRulePopup()
        {
            FakeWinApi api; RecordingActions acts; var c = Make(out api, out acts);
            var p = Open(c, 1);
            var msg = p.ChangeGameRule(W(p, "Aurora Drift"), GameRule.Never);
            Ok(msg != null && !W(p, "Aurora Drift").IsGame && c.S.NeverGames.Contains("auroradrift.exe"), "right-click: never treat as a game - the gamepad mark goes");
            p.Select(At(p, "Aurora Drift")); p.HandleKey(Key.Delete, ModifierKeys.None);
            Ok(!p.Confirming && acts.Closed.Count == 1, "right-click: ... and Delete closes it without the game question");
            p.ChangeGameRule(W(p, "Terminal"), GameRule.Always);
            Ok(W(p, "Terminal").IsGame && c.S.AlwaysGames.Contains("terminal.exe"), "right-click: always treat as a game");
            p.ChangeGameRule(W(p, "Terminal"), GameRule.Auto);
            Ok(!W(p, "Terminal").IsGame && c.S.AlwaysGames.Count == 0, "right-click: clicking it again - automatic again");
            p.Close();
        }
        static void GameRuleSettings()
        {
            FakeWinApi api; RecordingActions acts; var c = Make(out api, out acts);
            var sw = new SettingsWindow(c);
            var texts = new List<string>(); Collect(sw.Content as System.Windows.DependencyObject, texts);
            Ok(texts.Any(t => t == "GAMES") && texts.Any(t => t == "ALWAYS A GAME") && texts.Any(t => t == "NEVER A GAME") && texts.Any(t => t != null && t.StartsWith("None.")), "settings window: the games card with both lists (empty states)");
            sw.AddGame("Player.exe", GameRule.Never);
            Ok(c.S.NeverGames.Contains("player.exe"), "settings window: typing an exe name adds it");
            texts.Clear(); Collect(sw.Content as System.Windows.DependencyObject, texts);
            Ok(texts.Contains("player.exe"), "settings window: ... and it's listed");
            var bad = sw.AddGame(@"C:\x\y.exe", GameRule.Always);
            Ok(bad != null && bad.Contains("exe name") && c.S.AlwaysGames.Count == 0, "settings window: a path is refused with a reason");
            texts.Clear(); Collect(sw.Content as System.Windows.DependencyObject, texts);
            Ok(texts.Any(t => t != null && t.Contains("Ctrl+click or Shift+click")) && texts.Any(t => t != null && t.Contains("larger live preview")), "settings window: the new keys and the preview switch are explained");
            sw.CloseForReal();
        }
        static void GuardRules()
        {
            var f = new GameGuard.Front { CoversMonitor = true, GameProcess = true };
            Ok(GameGuard.GameInFront(f), "guard: a game in front - Alt+Tab is Windows' (as before)");
            f.Rule = GameRule.Never;
            Ok(!GameGuard.GameInFront(f), "guard: never a game - Hallow Switch takes Alt+Tab even full screen");
            f.NotificationState = 3;
            Ok(GameGuard.GameInFront(f), "guard: never a game, but in D3D exclusive full screen - still Windows' Alt+Tab (it would minimize)");
            var a = new GameGuard.Front { Rule = GameRule.Always };
            Ok(GameGuard.GameInFront(a), "guard: always a game - Alt+Tab is Windows'");
            a.OwnWindow = true;
            Ok(!GameGuard.GameInFront(a), "guard: our own window is never a game");
            Ok(!GameGuard.HookWanted(true, false, false, true, true), "guard: anti-cheat with a game running still removes the hook (unchanged)");
        }
        static void HookQ()
        {
            var l = new HookLogic();
            l.Key(HookLogic.VK_MENU, true, false, false); l.Key(HookLogic.VK_TAB, true, false, false); l.Key(HookLogic.VK_TAB, false, false, false);
            var r = l.Key(HookLogic.VK_Q, true, false, false);
            Ok(r.Swallow && r.Action == KeyAction.Close, "hook: Alt+Tab then Q closes the selected window (like Cmd+Tab, Q)");
            Ok(l.Key(HookLogic.VK_Q, false, false, false).Swallow, "hook: ... and its key up is swallowed");
            l.Key(HookLogic.VK_MENU, false, false, false);
            Ok(!l.Key(HookLogic.VK_Q, true, false, false).Swallow, "hook: Q outside a session types as usual");
        }
        static void Status()
        {
            FakeWinApi api; RecordingActions acts; var c = Make(out api, out acts);
            c.SetGameRule("auroradrift.exe", GameRule.Never); c.SetGameRule("terminal.exe", GameRule.Always);
            var p = Open(c, 1);
            p.ToggleMark(W(p, "Inbox (3) - Mail")); p.ToggleMark(W(p, "Calculator")); p.MinimizeMarked();
            p.ToggleMark(W(p, "Inbox (3) - Mail")); p.ToggleMark(W(p, "Calculator")); p.AskCloseMarked(); p.CloseSelected();
            var st = c.StatusJson();
            Ok(st.Contains("\"preview\":true") && st.Contains("\"neverGames\":1") && st.Contains("\"alwaysGames\":1") && st.Contains("\"batchCloses\":1") && st.Contains("\"minimizes\":1") && st.Contains("\"pinMoves\":0"), "status: preview, game exceptions and batch counts");
            var leaked = api.Windows.Select(w => w.Title).Where(t => !string.IsNullOrEmpty(t) && st.Contains(t)).ToList();
            Ok(leaked.Count == 0 && !st.Contains("auroradrift") && !st.Contains("terminal.exe"), "status: still no window title, app or exe name");
            p.Close();
        }

        static void Collect(System.Windows.DependencyObject d, List<string> into)
        {
            if (d == null) return;
            var tb = d as System.Windows.Controls.TextBlock; if (tb != null) into.Add(tb.Text);
            foreach (var o in System.Windows.LogicalTreeHelper.GetChildren(d)) { var dd = o as System.Windows.DependencyObject; if (dd != null) Collect(dd, into); }
        }
    }
}
