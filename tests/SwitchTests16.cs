// Hallow Switch 1.6 tests: several marked windows moved to another display at once (the same place maths as a single move; games, admin,
// hidden, closed and other-desktop windows are skipped and counted), marking every window of an app, the hint line and the menu.
// Made-up desktops only (FakeWinApi, RecordingActions): no real window is moved, closed or focused; keys go through SwitchPopup.HandleKey.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows.Controls;
using System.Windows.Input;

namespace HallowSwitch.Tests
{
    public static class Tests16
    {
        static Action<bool, string> Ok;
        public static void All(Action<bool, string> ok)
        {
            Ok = ok;
            Maths(); Skips(); Wrong(); Messages();
            Keys(); NothingMarked(); OneMarked(); SearchAndQuestion();
            AppMarking(); Hints(); Menu(); HookUnchanged(); Status();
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
        static SwitchPopup Open(Controller c) { var p = c.MakePopup(); p.Monitors = 2; p.Fill(c.CurrentList(null), 1, "hotkey"); return p; }
        static Win W(SwitchPopup p, string title) { return p.Shown.First(w => w.Title == title); }
        static void Mark(SwitchPopup p, params string[] titles) { foreach (var t in titles) p.ToggleMark(W(p, t)); }
        static Native.RECT R(int l, int t, int r, int b) { return new Native.RECT { Left = l, Top = t, Right = r, Bottom = b }; }
        static string S(Native.RECT r) { return r.Left + "," + r.Top + "," + r.Right + "," + r.Bottom; }
        static Win New(int i) { return new Win { Handle = new IntPtr(i * 16), Title = "W" + i, AppName = "App " + i, ProcessName = "app" + i }; }

        // ---------------- each window's place is exactly the single move's
        static void Maths()
        {
            var a = new RecordingActions { Mons = MonitorMath.Order(new[] { new MonitorArea(0, 0, 1920, 1080, 40), new MonitorArea(1920, 0, 4480, 1440, 40), new MonitorArea(4480, 0, 5760, 1024, 0) }) };
            var ws = Enumerable.Range(1, 5).Select(New).ToList(); foreach (var w in ws) a.Alive.Add(w.Handle);
            var before = new List<WinPlace> {
                new WinPlace { Rect = R(192, 104, 1152, 728) }, new WinPlace { Rect = R(100, 100, 900, 700), Maximized = true, Monitor = 0 },
                new WinPlace { Rect = R(2000, 100, 2600, 500), Minimized = true }, new WinPlace { Rect = R(1700, 900, 2100, 1300) }, new WinPlace { Rect = R(4500, 10, 5000, 500) } };
            for (int i = 0; i < 5; i++) a.Places[ws[i].Handle] = before[i];
            var want = before.Select(b => MonitorMath.Plan(b, a.Mons, KeyAction.Right)).ToList();
            var r = BatchMove.Run(a, ws, null, KeyAction.Right);
            Ok(r.Moved.Count == 5 && r.Skipped.Count == 0 && a.Moved.Count == 5, "batch move: every window is moved (recorded)");
            Ok(Enumerable.Range(0, 5).All(i => a.Moved[i].Key == ws[i].Handle && S(a.Moved[i].Value.Rect) == S(want[i].Place.Rect) && ws[i].Monitor == want[i].To), "batch move: each lands exactly where a single move puts it");
            Ok(S(a.Moved[0].Value.Rect) == "2176,140,3456,980", "batch move: scaled to the bigger display (" + S(a.Moved[0].Value.Rect) + ")");
            Ok(a.Moved[1].Value.Maximized && a.Moved[1].Value.Rect.Left >= 1920 && a.Moved[2].Value.Minimized && ws[2].Monitor == 2, "batch move: maximized stays maximized, minimized stays minimized");
            Ok(a.Moved.All(m => { var wa = a.Mons[m.Value.Monitor].Work; var q = m.Value.Rect; return q.Left >= wa.Left && q.Top >= wa.Top && q.Right <= wa.Right && q.Bottom <= wa.Bottom; }), "batch move: every one stays on its screen");
            Ok(ws[4].Monitor == 0, "batch move: one on the last display wraps round, like a single move");
        }
        // ---------------- what can't be moved is skipped, the rest still move
        static void Skips()
        {
            var a = new RecordingActions(); var ws = Enumerable.Range(1, 7).Select(New).ToList(); foreach (var w in ws) a.Alive.Add(w.Handle);
            ws[0].IsGame = true; a.Admin.Add(ws[1].Handle); a.Hidden.Add(ws[2].Handle); a.Alive.Remove(ws[3].Handle); ws[4].OtherDesktop = true;
            var r = BatchMove.Run(a, ws, null, KeyAction.Right);
            Ok(r.Moved.SequenceEqual(new[] { ws[5], ws[6] }) && a.Moved.Select(m => m.Key).SequenceEqual(new[] { ws[5].Handle, ws[6].Handle }), "batch move: the ones after the trouble still move");
            Ok(r.Skipped.Select(k => k.Value).SequenceEqual(new[] { BatchMove.Game, BatchMove.Refused, BatchMove.Hidden, BatchMove.Closed, BatchMove.OtherDesktop }), "batch move: a game, an admin, a hidden, a closed and an other-desktop window are skipped, each with its reason");
            Ok(a.Log.Count(x => x == "move") == 3 && a.Log.All(x => x == "move"), "batch move: only the admin one was tried besides (never the game or the hidden one); nothing restored or focused");
            Ok(ws[1].Monitor == 0 && ws[0].Monitor == 0, "batch move: a skipped window keeps its display");
            a.Moved.Clear();
            r = BatchMove.Run(a, new[] { ws[5], ws[6] }, w => { if (w == ws[5]) throw new InvalidOperationException(); return false; }, KeyAction.Left);
            Ok(r.Moved.Count == 1 && r.Skipped.Count == 1 && r.Skipped[0].Value == BatchMove.Game, "batch move: when the game check fails it counts as a game");
        }
        static void Wrong()
        {
            var a = new RecordingActions(); var w1 = New(1); a.Alive.Add(w1.Handle);
            Ok(BatchMove.Run(a, null, null, KeyAction.Right).Message() == "Nothing to move." && a.Moved.Count == 0, "batch move: no list - nothing happens");
            var r = BatchMove.Run(a, new[] { null, w1, w1 }, null, KeyAction.Right);
            Ok(r.Moved.Count == 1 && a.Moved.Count == 1, "batch move: a window listed twice moves once");
            r = BatchMove.Run(a, new[] { w1 }, null, KeyAction.Commit);
            Ok(r.Moved.Count == 0 && r.Skipped.Count == 1 && r.Skipped[0].Value == BatchMove.NoWay && a.Moved.Count == 1, "batch move: a direction that isn't one - nothing moves");
            a.Mons = new List<MonitorArea> { a.Mons[0] };
            Ok(BatchMove.Run(a, new[] { w1 }, null, KeyAction.Right).Message() == "There's only one display." && a.Moved.Count == 1, "batch move: one display - nothing moves");
            a.Mons = null;
            Ok(BatchMove.Run(a, new[] { w1 }, null, KeyAction.Right).Problem != null, "batch move: the displays can't be read - nothing moves");
        }
        static void Messages()
        {
            var r = new BatchMoveResult { Displays = 2 };
            r.Moved.Add(new Win { Monitor = 1 }); r.Moved.Add(new Win { Monitor = 1 });
            Ok(r.Message() == "Moved 2 windows to Display 2", "message: how many and where (" + r.Message() + ")");
            r.Moved[0].Monitor = 0; r.Skipped.Add(new KeyValuePair<Win, string>(null, BatchMove.Game)); r.Skipped.Add(new KeyValuePair<Win, string>(null, BatchMove.Game)); r.Skipped.Add(new KeyValuePair<Win, string>(null, BatchMove.Closed));
            Ok(r.Message() == "Moved 2 windows, skipped 3: a game, closed", "message: to different displays, with what was skipped (" + r.Message() + ")");
            r.Moved.Clear();
            Ok(r.Message() == "Nothing moved, skipped 3: a game, closed", "message: none could be moved (" + r.Message() + ")");
        }

        // ---------------- in the switcher
        static void Keys()
        {
            FakeWinApi api; RecordingActions acts; var c = Make(out api, out acts); var p = Open(c);
            Mark(p, "Inbox (3) - Mail", "Aurora Drift", "Holiday photos - Files"); p.Select(p.Shown.FindIndex(w => w.Title == "Calculator"));
            var mail = W(p, "Inbox (3) - Mail"); var files = W(p, "Holiday photos - Files");
            Ok(p.HandleKey(Key.Right, ModifierKeys.Shift) && acts.Moved.Select(m => m.Key).OrderBy(h => h.ToInt64()).SequenceEqual(new[] { mail.Handle, files.Handle }.OrderBy(h => h.ToInt64())), "keys: Shift+Right moves the marked windows, not the selected one, never the game");
            Ok(p.LastNote == "Moved 2 windows to Display 2, skipped 1: a game", "keys: one line says so (" + p.LastNote + ")");
            Ok(p.Marked.Count == 3 && p.MarkBarShown && p.SelectedWin.Title == "Calculator" && mail.Monitor == 1, "keys: they stay marked and the selection stays");
            acts.Moved.Clear();
            foreach (var k in new[] { Key.Left, Key.Up, Key.Down }) p.HandleKey(k, ModifierKeys.Shift);
            Ok(acts.Moved.Count >= 2 && acts.Moved.Take(2).All(m => m.Value.Monitor == 0), "keys: Shift+Left moves them back");
            int n = acts.Moved.Count; var sel = p.SelectedWin;
            p.HandleKey(Key.Left, ModifierKeys.None);
            Ok(acts.Moved.Count == n && p.SelectedWin != sel && p.Marked.Count == 3, "keys: a plain arrow still only moves the selection");
            Ok(acts.Log.All(x => x == "move") && acts.Closed.Count == 0 && acts.MinimizedNow.Count == 0, "keys: nothing but moves was sent");
            p.Monitors = 1; p.HandleKey(Key.Right, ModifierKeys.Shift);
            Ok(acts.Moved.Count == n, "keys: with one display Shift+arrows move along, as before");
            p.Close();
        }
        static void NothingMarked()
        {
            FakeWinApi api; RecordingActions acts; var c = Make(out api, out acts); var p = Open(c);
            p.Select(p.Shown.FindIndex(w => w.Title == "Terminal")); var t = p.SelectedWin; acts.Hidden.Add(t.Handle);
            p.HandleKey(Key.Left, ModifierKeys.Shift);
            Ok(acts.Moved.Count == 1 && acts.Moved[0].Key == t.Handle && p.LastNote == "Moved to Display 2" && p.SelectedWin == t && c.BatchMoves == 0 && c.DisplayMoves == 1, "nothing marked: the selected window moves, exactly as in 1.5 (" + p.LastNote + ")");
            p.Close();
        }
        static void OneMarked()
        {
            FakeWinApi api; RecordingActions acts; var c = Make(out api, out acts); var p = Open(c);
            Mark(p, "Aurora Drift"); p.Select(p.Shown.FindIndex(w => w.Title == "Terminal"));
            p.HandleKey(Key.Right, ModifierKeys.Shift);
            Ok(acts.Moved.Count == 0 && !acts.Log.Contains("move") && p.LastNote == "Nothing moved, skipped 1: a game", "one marked, a game: nothing moves - not the selected window either (" + p.LastNote + ")");
            c.SetGameRule("terminal.exe", GameRule.Always); p.ClearMarks(); Mark(p, "Terminal", "Calculator");
            p.HandleKey(Key.Right, ModifierKeys.Shift);
            Ok(acts.Moved.Count == 1 && acts.Moved[0].Key == W(p, "Calculator").Handle, "an always-a-game app is left out of the batch too");
            p.Close();
        }
        static void SearchAndQuestion()
        {
            FakeWinApi api; RecordingActions acts; var c = Make(out api, out acts); var p = Open(c);
            Mark(p, "Inbox (3) - Mail", "Terminal"); p.Text = "mail";
            p.HandleKey(Key.Right, ModifierKeys.Shift);
            Ok(acts.Moved.Count == 1 && acts.Moved[0].Key == W(p, "Inbox (3) - Mail").Handle && p.Text == "mail", "search: only the marked windows it shows are moved");
            p.Text = ""; p.AskCloseMarked();
            Ok(p.Confirming && p.MoveMarked(KeyAction.Right) == null && p.MarkApp(W(p, "Terminal")) == 0 && acts.Moved.Count == 1, "while a question is open nothing is moved or marked");
            p.Close();
        }
        static void AppMarking()
        {
            FakeWinApi api; RecordingActions acts; var c = Make(out api, out acts); var p = Open(c);
            p.Select(p.Shown.FindIndex(w => w.Title == "Trip plan - Writer")); Mark(p, "Terminal"); p.Select(p.Shown.FindIndex(w => w.Title == "Trip plan - Writer"));
            var all = ModifierKeys.Control | ModifierKeys.Shift;
            Ok(p.HandleKey(Key.Space, all) && p.Marked.Count == 3 && p.Marked.Count(w => w.ProcessName == "writer") == 2 && p.SelectedWin.Title == "Trip plan - Writer", "mark app: Ctrl+Shift+Space marks both Writer windows, other marks stay");
            Ok(p.HandleKey(Key.Space, all) && p.Marked.Count == 1 && p.Marked[0].Title == "Terminal", "mark app: again unmarks them");
            Mark(p, "Trip plan - Writer"); p.MarkApp(W(p, "Trip plan - Writer"));
            Ok(p.Marked.Count == 3, "mark app: one of two marked - the other is added");
            p.ClearMarks(); p.Text = "trip"; p.MarkApp(W(p, "Trip plan - Writer")); p.Text = "";
            Ok(p.Marked.Count == 1, "mark app: only windows the search shows");
            Ok(p.MarkApp(null) == 0 && AppMarks.Of(null, New(1)).Count == 0, "mark app: no window - nothing");
            var x = new Win { Handle = new IntPtr(5) }; var y = new Win { Handle = new IntPtr(6) };
            Ok(AppMarks.Of(new[] { x, y }, x).SequenceEqual(new[] { x }), "mark app: two windows of unknown apps don't count as one app");
            p.Close();
        }
        static void Hints()
        {
            FakeWinApi api; RecordingActions acts; var c = Make(out api, out acts); var p = Open(c);
            var usual = p.HintLine();
            Mark(p, "Terminal");
            Ok(p.MarkHintText.Contains("Del close") && p.MarkHintText.Contains("Ctrl+M minimise") && p.MarkHintText.Contains("Shift+arrows move") && p.MoveAllShown, "hint: with windows marked - close, minimise and move (" + p.MarkHintText + ")");
            Ok(p.HintLine() == usual, "hint: the usual line is unchanged");
            p.ClearMarks(); p.Monitors = 1; Mark(p, "Terminal");
            Ok(!p.MarkHintText.Contains("move") && !p.MoveAllShown, "hint: one display - no move offered");
            p.Close();
        }
        static void Menu()
        {
            FakeWinApi api; RecordingActions acts; var c = Make(out api, out acts); var p = Open(c);
            Func<Win, List<string>> heads = w => p.MarkMenu(w).Select(i => (string)i.Header).ToList();
            var h = heads(W(p, "Trip plan - Writer"));
            Ok(h.Count == 2 && h[0].StartsWith("Select (") && h[1] == "Select all 2 Writer windows", "menu: nothing marked - select it, or all of its app (" + string.Join(" | ", h) + ")");
            Ok(heads(W(p, "Terminal")).Count == 1, "menu: an app with one window has no \"all\"");
            Mark(p, "Inbox (3) - Mail", "Aurora Drift", "Holiday photos - Files");
            h = heads(W(p, "Terminal"));
            Ok(h.Contains("Close the 3 selected") && h.Contains("Minimise the 3 selected") && h.Contains("Move the 3 selected to the next display"), "menu: close, minimise and move the marked ones");
            p.MarkMenu(W(p, "Terminal")).First(i => ((string)i.Header).StartsWith("Move")).RaiseEvent(new System.Windows.RoutedEventArgs(MenuItem.ClickEvent));
            Ok(acts.Moved.Count == 2 && c.BatchMoves == 1, "menu: Move moves them");
            p.ClearMarks(); Mark(p, "Aurora Drift");
            Ok(heads(W(p, "Terminal")).SequenceEqual(new[] { "Select (to close, minimise or move several)", "Close the selected window" }), "menu: only a game marked - no move or minimise offered");
            p.ClearMarks(); p.Monitors = 1; Mark(p, "Terminal", "Calculator");
            Ok(!heads(W(p, "Terminal")).Any(x => x.Contains("ove ")), "menu: one display - no move");
            p.Close();
        }
        // the hook says the same as before for every key of a session, Shift held or not (Switch reads Shift itself, after the hook)
        static void HookUnchanged()
        {
            var l = new HookLogic(); var got = new List<string>();
            Action<int, bool> key = (vk, down) => got.Add(l.Key(vk, down, false, false).ToString());
            key(HookLogic.VK_LSHIFT, true); key(HookLogic.VK_LEFT, true); key(HookLogic.VK_LSHIFT, false);
            key(HookLogic.VK_MENU, true); key(HookLogic.VK_TAB, true); key(HookLogic.VK_TAB, false);
            key(HookLogic.VK_LSHIFT, true); key(HookLogic.VK_RIGHT, true); key(HookLogic.VK_RIGHT, false); key(HookLogic.VK_LSHIFT, false); key(0x20, true); key(HookLogic.VK_MENU, false);
            Ok(string.Join(";", got) == "pass;pass;pass;pass;swallow Open mask;swallow;pass;swallow Right;swallow;pass;swallow;pass Commit", "hook: its decisions are the same as in 1.5 (" + string.Join(";", got) + ")");
        }
        static void Status()
        {
            FakeWinApi api; RecordingActions acts; var c = Make(out api, out acts); var p = Open(c);
            Mark(p, "Inbox (3) - Mail", "Calculator"); p.MoveMarked(KeyAction.Right);
            var st = c.StatusJson();
            Ok(st.Contains("\"batchMoves\":1") && st.Contains("\"displayMoves\":2"), "status: the move counts");
            Ok(!api.Windows.Any(w => w.Title.Length > 0 && st.Contains(w.Title)) && !api.Windows.Any(w => w.Title.Length > 0 && p.LastNote.Contains(w.Title)), "status and the notice: no window title");
            p.Close();
        }
    }
}
