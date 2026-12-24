// Hallow Switch - "--snap <folder>": the switcher and Settings drawn to PNGs in dark and light, from a made-up desktop only
// (FakeWinApi.Sample: invented apps and titles, pictures drawn by Synthetic). Nothing is saved; no hotkey, hook, tray or pipe, and no
// real window is looked at.
using System;
using System.IO;
using System.Linq;
using System.Windows;

namespace HallowSwitch
{
    public static class Snaps
    {
        public static void All(Application app, string dir)
        {
            Directory.CreateDirectory(dir);
            foreach (var light in new[] { false, true })
            {
                Look.IsLight = light; Accent.Hex = Accent.Own; Program.LoadTheme(app);
                var look = light ? "light" : "dark";
                var c = new Controller(true);
                Action<string, Action<SwitchPopup>, string, string, int> shot = (name, setup, mode, text, select) =>
                {
                    var p = c.MakePopup(); if (setup != null) setup(p);
                    p.Monitors = c.MonitorCount;
                    p.Fill(c.CurrentList(null), select, mode);
                    p.SizeFor(1920, 1040);
                    if (text != null) p.Text = text;
                    if (name == "confirm") { p.Select(p.Shown.FindIndex(w => w.IsGame)); p.AskClose(p.SelectedWin); }
                    if (name == "closeall") { p.Select(p.Shown.FindIndex(w => w.ProcessName == "writer")); p.AskCloseSelectedApp(); }   // 1.4
                    if (name == "marked" || name == "marked-confirm") { foreach (var t in new[] { "Inbox (3) - Mail", "Aurora Drift", "Terminal" }) p.ToggleMark(p.Shown.First(w => w.Title == t)); }   // 1.5
                    if (name == "marked-confirm") p.AskCloseMarked();
                    if (name == "pinned-moved") p.MovePinnedSelected(1);
                    Snap.Save(p, Path.Combine(dir, "switcher-" + name + "-" + look + ".png"), p.Width, 0);
                    p.Close();
                };
                shot("default", null, "hotkey", null, 1);
                shot("search", null, "hotkey", "es", 1);
                shot("fuzzy", null, "hotkey", "inbx", 1);
                shot("grouped", p => p.GroupByMonitor = true, "hotkey", null, 1);
                shot("compact", p => p.Thumbnails = false, "hotkey", null, 1);
                shot("alttab", null, "alttab", null, 1);
                shot("confirm", null, "hotkey", null, 1);
                shot("nomatch", null, "hotkey", "spreadsheet", 1);
                // 1.5: the preview off / above the grid on a narrower display; several windows marked (and the question); compact search
                shot("preview-off", p => p.Preview = false, "hotkey", null, 1);
                foreach (var narrow in new[] { 1100.0, 900.0 })
                {
                    var p = c.MakePopup(); p.Monitors = c.MonitorCount; p.Fill(c.CurrentList(null), 1, "hotkey"); p.SizeFor(narrow, 1040);
                    Snap.Save(p, Path.Combine(dir, "switcher-preview-" + (narrow < 1000 ? "above" : "beside-narrow") + "-" + look + ".png"), p.Width, 0);
                    p.Close();
                }
                shot("marked", p => { }, "hotkey", null, 1);
                // 1.6: several marked in the compact list, and the right-click menu's part about them (drawn on its own - no menu is opened)
                {
                    var p = c.MakePopup(); p.Monitors = c.MonitorCount; p.Thumbnails = false; p.Fill(c.CurrentList(null), 1, "hotkey"); p.SizeFor(1920, 1040);
                    foreach (var t in new[] { "Inbox (3) - Mail", "Aurora Drift", "Terminal" }) p.ToggleMark(p.Shown.First(w => w.Title == t));
                    Snap.Save(p, Path.Combine(dir, "switcher-marked-compact-" + look + ".png"), p.Width, 0);
                    p.Text = "mail"; Snap.Save(p, Path.Combine(dir, "switcher-marked-compact-search-" + look + ".png"), p.Width, 0);
                    p.Close();
                }
                shot("compact-search", p => p.Thumbnails = false, "hotkey", "no", 1);

                // 1.2: a second made-up Writer window (so an app group has two), grouped by app, pinned windows on top, recently closed
                var api = ((FakeWindowSource)c.Source).Api;
                api.Windows.Insert(3, new FakeWin { H = new IntPtr(0x9010), Title = "Trip plan - Writer", App = "Writer", Process = "writer", Kind = 1, Color = "#3E6FD8", Pid = 214 });
                var t0 = new DateTime(2026, 11, 28, 21, 0, 0); c.Now = () => t0;
                shot("grouped-app", p => p.GroupByApp = true, "hotkey", null, 1);
                // 1.4: Alt+Shift+` - only Writer's two windows; Shift+Delete's question for them
                foreach (var compact in new[] { false, true })
                {
                    var p = c.MakePopup(); p.Monitors = c.MonitorCount; p.Thumbnails = !compact;
                    var plan = SameApp.Plan(c.CurrentList(null).OrderBy(w => c.Mru.Rank(w.Handle)).ToList(), IntPtr.Zero, 1);
                    p.FillSameApp(plan, "hotkey"); p.SizeFor(1920, 1040);
                    Snap.Save(p, Path.Combine(dir, "switcher-sameapp" + (compact ? "-compact-" : "-") + look + ".png"), p.Width, 0);
                    p.Close();
                }
                shot("closeall", null, "hotkey", null, 1);
                // 1.6: both Writer windows marked at once (Ctrl+Shift+Space), then moved with Shift+Right (only recorded)
                {
                    var p = c.MakePopup(); p.Monitors = c.MonitorCount; p.GroupByMonitor = true; p.Fill(c.CurrentList(null), 1, "hotkey"); p.SizeFor(1920, 1040);
                    var writer = p.Shown.First(w => w.ProcessName == "writer"); p.MarkApp(writer);
                    Snap.SaveMenu(p.MarkMenu(writer), Path.Combine(dir, "menu-marked-" + look + ".png"));
                    foreach (var w in p.Shown) ((RecordingActions)c.Actions).Alive.Add(w.Handle);
                    p.MoveSelected(KeyAction.Right);
                    Snap.Save(p, Path.Combine(dir, "switcher-marked-moved-" + look + ".png"), p.Width, 0);
                    p.Close();
                }
                var l0 = c.CurrentList(null);
                c.Pins.Toggle(l0.First(w => w.Title == "Terminal").Handle); c.Pins.Toggle(l0.First(w => w.Title.StartsWith("Inbox")).Handle);
                shot("pinned", null, "hotkey", null, 1);
                shot("marked-confirm", null, "hotkey", null, 1);   // 1.5 (with the second Writer window there)
                shot("pinned-moved", p => { }, "hotkey", null, 0);  // 1.5: Ctrl+Shift+Right on the first pin
                shot("pinned-grouped", p => p.GroupByApp = true, "hotkey", null, 1);
                api.Windows.RemoveAll(w => w.Title == "Weekend playlist - Music" || w.Title == "Recipe ideas - Notes" || w.Title == "Calculator");
                c.Now = () => t0.AddMinutes(12); c.CurrentList(null);
                c.Now = () => t0.AddMinutes(14);
                shot("closed", null, "hotkey", null, 1);
                shot("closed-search", null, "hotkey", "notes", 1);
                shot("closed-compact", p => p.Thumbnails = false, "hotkey", null, 1);
                // 1.3: an app pinned from an earlier run (exe name only) and a hidden app (also an exe name) - Files leaves the list
                c.S.PinnedApps.Add("terminal.exe"); c.S.HiddenApps.Add("files.exe");
                shot("hidden", null, "hotkey", null, 1);

                var sw = new SettingsWindow(c);
                Snap.Save(sw, Path.Combine(dir, "settings-" + look + ".png"), 760, 0);
                Snap.Save(sw, Path.Combine(dir, "settings-narrow-" + look + ".png"), 560, 0);   // v1.1: the window's minimum width
                c.S.ReplaceAltTab = true; sw.Build();
                Snap.Save(sw, Path.Combine(dir, "settings-alttab-on-" + look + ".png"), 760, 0);
                // 1.5: three pinned apps in an order, and per-game exceptions (made-up exe names)
                c.S.PinnedApps.Add("mail.exe"); c.S.PinnedApps.Add("writer.exe");
                c.S.AlwaysGames.Add("auroradrift.exe"); c.S.NeverGames.Add("videoplayer.exe"); c.S.NeverGames.Add("launcher.exe");
                sw.Build();
                Snap.Save(sw, Path.Combine(dir, "settings-15-" + look + ".png"), 760, 0);
                Snap.Save(sw, Path.Combine(dir, "settings-15-narrow-" + look + ".png"), 560, 0);
                sw.CloseForReal();

                var n = new Notice(); n.SetMessage("triangle-exclamation", "Windows didn't let that window come to the front - click it in the taskbar.");
                Snap.Save(n, Path.Combine(dir, "notice-" + look + ".png"), 420, 0);
                n.SetMessage("check", "Moved 2 windows to Display 2, skipped 3: a game, closed, not allowed by Windows");   // 1.6
                Snap.Save(n, Path.Combine(dir, "notice-moved-" + look + ".png"), 440, 0); n.Close();
            }
            Console.WriteLine("Snapshots in " + dir);
        }
    }
}
