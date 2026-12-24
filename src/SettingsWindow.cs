// Hallow Switch - Settings: the hotkey, "Replace Alt+Tab" (opt-in, with why it's off by default), the list, the look, about.
using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace HallowSwitch
{
    public class SettingsWindow : Window
    {
        readonly Controller c;
        readonly StackPanel page = new StackPanel { Margin = new Thickness(22, 18, 22, 18) };
        bool recording; TextBlock recordText;
        public bool ForReal = true;   // --snap closes it for good

        public SettingsWindow(Controller controller)
        {
            c = controller;
            Title = "Hallow Switch - Settings"; Width = 760; Height = 820; MinWidth = 560; MinHeight = 400;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            Ui.Prepare(this);
            Content = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = page };
            PreviewKeyDown += OnRecordKey;
            Closing += (s, e) => { if (recording) StopRecording(null); };
            Build();
        }
        public void Rebuild() { Ui.Prepare(this); Build(); }

        // 1.3: one pinned / hidden app - an icon, its exe name and a button
        FrameworkElement AppRow(string icon, string exe, string button, string tip, Action click)
        {
            var row = new DockPanel { Margin = new Thickness(0, 2, 0, 2) };
            var b = Ui.Ghost(button, tip, click); DockPanel.SetDock(b, Dock.Right); row.Children.Add(b);
            var ic = Icons.Make(icon, 12, Ui.Res("Muted")); ic.Margin = new Thickness(0, 0, 10, 0); ic.VerticalAlignment = VerticalAlignment.Center; DockPanel.SetDock(ic, Dock.Left); row.Children.Add(ic);
            row.Children.Add(new TextBlock { Text = exe, Foreground = Ui.Res("Text"), VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis });
            return row;
        }

        // ---- 1.5: pinned apps in their order - a drag handle and Up / Down on each row
        int dragRow = -1, dropRow = -1; StackPanel pinPanel;
        public int PinRowCount { get { return pinPanel == null ? 0 : pinPanel.Children.Count; } }
        FrameworkElement PinnedRows()
        {
            pinPanel = new StackPanel();
            var apps = c.S.PinnedApps.ToList();
            for (int i = 0; i < apps.Count; i++)
            {
                int at = i; var exe = apps[i];
                var row = new Border { CornerRadius = new CornerRadius(6), Padding = new Thickness(0, 0, 0, 0), Background = Brushes.Transparent };
                var d = new DockPanel { Margin = new Thickness(0, 1, 0, 1) };
                var un = Ui.Ghost("Unpin", "Its windows go back to the recently-used order", () => { c.UnpinApp(exe); Build(); }); DockPanel.SetDock(un, Dock.Right); d.Children.Add(un);
                var dn = Ui.Ghost("↓", "Later", () => { c.MovePinnedApp(at, at + 1); Build(); }); dn.IsEnabled = at < apps.Count - 1; dn.Padding = new Thickness(9, 6, 9, 6); DockPanel.SetDock(dn, Dock.Right); d.Children.Add(dn);
                var up = Ui.Ghost("↑", "Earlier", () => { c.MovePinnedApp(at, at - 1); Build(); }); up.IsEnabled = at > 0; up.Padding = new Thickness(9, 6, 9, 6); DockPanel.SetDock(up, Dock.Right); d.Children.Add(up);
                var grip = new TextBlock { Text = "≡", FontSize = 15, Foreground = Ui.Res("Muted"), Width = 20, Margin = new Thickness(0, 0, 4, 0), VerticalAlignment = VerticalAlignment.Center, Cursor = apps.Count > 1 ? Cursors.SizeNS : Cursors.Arrow, ToolTip = apps.Count > 1 ? "Drag to change the order" : null, Background = Brushes.Transparent };
                DockPanel.SetDock(grip, Dock.Left); d.Children.Add(grip);
                var ic = Icons.Make("thumbtack", 12, Ui.Res("Muted")); ic.Margin = new Thickness(0, 0, 10, 0); ic.VerticalAlignment = VerticalAlignment.Center; DockPanel.SetDock(ic, Dock.Left); d.Children.Add(ic);
                var num = new TextBlock { Text = (at + 1).ToString(), FontSize = 11, Foreground = Ui.Res("Muted"), Width = 16, VerticalAlignment = VerticalAlignment.Center }; DockPanel.SetDock(num, Dock.Left); d.Children.Add(num);
                d.Children.Add(new TextBlock { Text = exe, Foreground = Ui.Res("Text"), VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis });
                row.Child = d;
                if (apps.Count > 1)
                {
                    grip.MouseLeftButtonDown += (s, e) => { dragRow = at; dropRow = at; grip.CaptureMouse(); e.Handled = true; };
                    grip.MouseMove += (s, e) =>
                    {
                        if (dragRow < 0 || e.LeftButton != MouseButtonState.Pressed) return;
                        var y = e.GetPosition(pinPanel).Y; int to = dragRow; double top = 0;
                        for (int k = 0; k < pinPanel.Children.Count; k++) { var el = (FrameworkElement)pinPanel.Children[k]; if (y >= top) to = k; top += el.ActualHeight; }
                        if (to != dropRow) { dropRow = to; ShowDrop(); }
                    };
                    grip.MouseLeftButtonUp += (s, e) =>
                    {
                        if (dragRow < 0) return;
                        int from = dragRow, to = dropRow; dragRow = dropRow = -1; grip.ReleaseMouseCapture(); e.Handled = true;
                        if (to >= 0 && to != from) { c.MovePinnedApp(from, to); Build(); } else ShowDrop();
                    };
                }
                pinPanel.Children.Add(row);
            }
            return pinPanel;
        }
        void ShowDrop()
        {
            if (pinPanel == null) return;
            for (int k = 0; k < pinPanel.Children.Count; k++)
            {
                var b = (Border)pinPanel.Children[k];
                b.Background = dragRow >= 0 && k == dropRow ? Ui.Res("PanelHi") : Brushes.Transparent;
                b.Opacity = dragRow >= 0 && k == dragRow && dropRow != dragRow ? 0.55 : 1;
            }
        }
        // ---- 1.5: always / never a game
        TextBox gameField; TextBlock gameMsg;
        FrameworkElement GamesCard()
        {
            var s = c.S;
            var g = new StackPanel();
            g.Children.Add(Ui.Label("GAMES"));
            g.Children.Add(Ui.Small("Hallow Switch treats a window as a game when its app is in a game library (Steam, Xbox, Epic, Riot, EA, Ubisoft, a Games folder) or it fills its whole display. Then Replace Alt+Tab leaves Alt+Tab to Windows, Delete asks first, and it's never closed, minimised or moved with others. Correct it per app here - by exe name only."));
            var al = Ui.Label("ALWAYS A GAME"); al.Margin = new Thickness(0, 12, 0, 6); g.Children.Add(al);
            if (s.AlwaysGames.Count == 0) g.Children.Add(Ui.Small("None. For a game Hallow Switch misses (one outside a game library, say)."));
            foreach (var x in s.AlwaysGames.ToList()) { var exe = x; g.Children.Add(AppRow("gamepad", exe, "Remove", "Detect it automatically again", () => { c.SetGameRule(exe, GameRule.Auto); Build(); })); }
            var nl = Ui.Label("NEVER A GAME"); nl.Margin = new Thickness(0, 12, 0, 6); g.Children.Add(nl);
            if (s.NeverGames.Count == 0) g.Children.Add(Ui.Small("None. For an app in a game folder or full screen that isn't one (a video player, a launcher, a tool) - Hallow Switch's Alt+Tab then works over it."));
            foreach (var x in s.NeverGames.ToList()) { var exe = x; g.Children.Add(AppRow("ban", exe, "Remove", "Detect it automatically again", () => { c.SetGameRule(exe, GameRule.Auto); Build(); })); }
            var add = new DockPanel { Margin = new Thickness(0, 12, 0, 0) };
            var never = Ui.Ghost("Never a game", "Add it to the never list", () => AddGame(GameRule.Never)); never.Margin = new Thickness(6, 0, 0, 0);
            var always = Ui.Ghost("Always a game", "Add it to the always list", () => AddGame(GameRule.Always)); always.Margin = new Thickness(6, 0, 0, 0);
            DockPanel.SetDock(never, Dock.Right); add.Children.Add(never); DockPanel.SetDock(always, Dock.Right); add.Children.Add(always);
            gameField = new TextBox { Style = Ui.St("Field"), ToolTip = "An app's exe name, like game.exe" };
            var ph = new TextBlock { Text = "An exe name, like game.exe", Foreground = Ui.Res("Muted"), IsHitTestVisible = false, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 0, 0) };
            gameField.TextChanged += (o, e) => ph.Visibility = gameField.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
            gameField.KeyDown += (o, e) => { if (e.Key == Key.Enter) { e.Handled = true; AddGame(GameRule.Always); } };
            var fg = new Grid(); fg.Children.Add(gameField); fg.Children.Add(ph); add.Children.Add(fg);
            g.Children.Add(add);
            gameMsg = Ui.Small(""); gameMsg.Visibility = Visibility.Collapsed; g.Children.Add(gameMsg);
            var tip = Ui.Small("Quicker: right-click a window in the switcher - \"Always treat as a game\" / \"Never treat as a game\". Anti-cheat safety stays: while a game from a game library runs next to anti-cheat, the Alt+Tab hook is still removed completely, and a never-a-game app in exclusive full screen still gets Windows' own Alt+Tab.");
            tip.Margin = new Thickness(0, 10, 0, 0); g.Children.Add(tip);
            return g;
        }
        public string AddGame(string exe, GameRule rule) { if (gameField != null) gameField.Text = exe; return AddGame(rule); }
        string AddGame(GameRule rule)
        {
            var text = gameField == null ? "" : gameField.Text.Trim();
            if (text.Length == 0) { ShowGameMsg("Type an app's exe name first, like game.exe."); return null; }
            var msg = c.SetGameRule(text, rule);
            if (AppIds.Normalize(text) != null && GameRules.Of(text, c.S.NeverGames, c.S.AlwaysGames) == rule) { Build(); return msg; }
            ShowGameMsg(msg); return msg;
        }
        void ShowGameMsg(string m) { if (gameMsg == null) return; gameMsg.Text = m; gameMsg.Foreground = Pal.B("#FFB060"); gameMsg.Visibility = Visibility.Visible; }

        public void Build()
        {
            page.Children.Clear();
            var s = c.S;
            // ---- header
            var head = new DockPanel { Margin = new Thickness(0, 0, 0, 14) };
            var logo = Icons.Make("window-restore", 26, Accent.Brush); logo.Margin = new Thickness(0, 0, 12, 0); logo.VerticalAlignment = VerticalAlignment.Center;
            head.Children.Add(logo);
            var ht = new StackPanel();
            ht.Children.Add(new TextBlock { Text = "Hallow Switch", FontSize = 20, FontWeight = FontWeights.SemiBold, Foreground = Ui.Res("Text") });
            ht.Children.Add(Ui.Small("A better Alt+Tab: live thumbnails, type to search, most recently used first. " + c.WindowCount + " windows open now" + (c.MonitorCount > 1 ? " on " + c.MonitorCount + " displays." : ".")));
            head.Children.Add(ht);
            page.Children.Add(head);

            // ---- the hotkey
            var hk = new StackPanel();
            hk.Children.Add(Ui.Label("OPEN THE SWITCHER"));
            var keyLine = new DockPanel { Margin = new Thickness(0, 0, 0, 6) };
            var keyChip = new Border { Background = Ui.Res("PanelHi"), CornerRadius = new CornerRadius(8), Padding = new Thickness(12, 5, 12, 6), VerticalAlignment = VerticalAlignment.Center };
            recordText = new TextBlock { Text = string.IsNullOrEmpty(c.HotkeyActive) ? "No hotkey" : c.HotkeyActive, FontSize = 14, FontWeight = FontWeights.SemiBold, Foreground = Ui.Res("Text") };
            keyChip.Child = recordText;
            keyLine.Children.Add(keyChip);
            var btns = new WrapPanel { Margin = new Thickness(10, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            var pick = Ui.Ghost("Pick a key...", "Then press the keys you want", StartRecording); pick.Margin = new Thickness(0, 0, 6, 0);
            var def = Ui.Ghost("Use the default", "Alt+` (the key under Esc)", () => { c.SetHotkey(null); Build(); }); def.Margin = new Thickness(0, 0, 6, 0);
            var none = Ui.Ghost("No hotkey", "Only the tray icon / Alt+Tab (if replaced) open the switcher", () => { c.SetHotkey(""); Build(); });
            btns.Children.Add(pick); btns.Children.Add(def); btns.Children.Add(none);
            keyLine.Children.Add(btns);
            hk.Children.Add(keyLine);
            if (c.HotkeyProblem != null) hk.Children.Add(Warn(c.HotkeyProblem));
            hk.Children.Add(Ui.Small("The default is Alt+` - the key under Esc. Windows doesn't use it, and neither do the other Hallow apps (Find has Alt+Space, Capture Ctrl+PrtSc, Mixer Ctrl+Alt+PageUp / PageDown / M). Tap it to open the switcher and type to search; or hold Alt, tap ` to move along, and let go of Alt to switch."));
            hk.Children.Add(Ui.Switch("Let go of Alt to switch (after tapping the hotkey more than once)", s.ReleaseToSwitch, v => { s.ReleaseToSwitch = v; c.SettingChanged(); }));
            // 1.4: same-app cycling on Shift + the hotkey
            var same = string.IsNullOrEmpty(c.SameAppHotkeyActive) ? "Alt+Shift+`" : c.SameAppHotkeyActive;
            hk.Children.Add(Ui.Switch(same + " shows only the windows of the app in front (like macOS)", s.SameAppKey, v => { c.SetSameAppKey(v); Build(); }));
            if (s.SameAppKey && c.SameAppHotkeyProblem != null) hk.Children.Add(Warn(c.SameAppHotkeyProblem));
            if (s.SameAppKey) { var tip = Ui.Small("Let go of Alt and you are in the app's previous window; tap it again for its next one, or the hotkey on its own for every window."); tip.Margin = new Thickness(52, -2, 0, 4); hk.Children.Add(tip); }
            page.Children.Add(Ui.Card(hk));

            // ---- Replace Alt+Tab
            var at = new StackPanel();
            at.Children.Add(Ui.Label("REPLACE ALT+TAB"));
            at.Children.Add(Ui.Switch("Use Hallow Switch for Alt+Tab (when no game is in front)", s.ReplaceAltTab, v => { c.SetReplaceAltTab(v); Build(); }));
            var st = c.HookState();
            var stLine = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(52, 0, 0, 8) };
            var dot = Icons.Make(st[0], 12, st[0] == "check" ? Pal.B("#6ED28C") : st[0] == "pause" ? Pal.B("#E0A030") : Ui.Res("Muted")); dot.Margin = new Thickness(0, 0, 7, 0); dot.VerticalAlignment = VerticalAlignment.Center;
            stLine.Children.Add(dot); stLine.Children.Add(new TextBlock { Text = st[1], FontSize = 11.5, Foreground = Ui.Res("Muted"), TextWrapping = TextWrapping.Wrap, MaxWidth = 600 });
            at.Children.Add(stLine);
            var why = new Border { Background = Ui.Res("Bg"), CornerRadius = new CornerRadius(8), Padding = new Thickness(14, 10, 14, 12) };
            var wsp = new StackPanel();
            var wh = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 6) };
            var shield = Icons.Make("shield-halved", 13, Ui.Res("Muted")); shield.Margin = new Thickness(0, 0, 8, 0); shield.VerticalAlignment = VerticalAlignment.Center;
            wh.Children.Add(shield); wh.Children.Add(new TextBlock { Text = "Why this is off by default", FontWeight = FontWeights.SemiBold, Foreground = Ui.Res("Text"), FontSize = 12.5 });
            wsp.Children.Add(wh);
            foreach (var line in new[] {
                "Taking Alt+Tab needs a low-level keyboard hook: a small piece of code Windows runs for every key you press. Hallow Switch only looks at Alt, Tab and the keys you use while the switcher is open - it never records, saves or sends a key.",
                "Games: anti-cheat systems (Easy Anti-Cheat, BattlEye, Vanguard, FACEIT and others) watch for keyboard hooks, and a game in exclusive full screen can stutter or minimize when a window pops up over it. So Alt+Tab is left to Windows whenever a game or anything full screen is in front, and while a game runs next to an anti-cheat process the hook is removed completely.",
                "Safety: if the switcher doesn't appear within half a second, the key goes on to Windows and its own Alt+Tab opens. After three failures in a row the hook switches itself off until Hallow Switch restarts.",
                "Without this, Alt+Tab stays Windows' own and the hotkey above opens Hallow Switch - nothing is hooked at all." })
                wsp.Children.Add(new TextBlock { Text = "•  " + line, TextWrapping = TextWrapping.Wrap, FontSize = 11.5, Foreground = Ui.Res("Muted"), Margin = new Thickness(0, 2, 0, 3) });
            why.Child = wsp;
            at.Children.Add(why);
            page.Children.Add(Ui.Card(at));

            // ---- the list
            var li = new StackPanel();
            li.Children.Add(Ui.Label("THE LIST"));
            li.Children.Add(Ui.Switch("Live thumbnails (drawn by Windows' compositor - no screenshots)", s.Thumbnails, v => { s.Thumbnails = v; c.SettingChanged(); Build(); }));
            var pv = Ui.Switch("A larger live preview of the selected window, beside the grid (Ctrl+E in the switcher)", s.Preview, v => { s.Preview = v; c.SettingChanged(); });   // 1.5
            pv.IsEnabled = s.Thumbnails; if (!s.Thumbnails) pv.ToolTip = "Needs live thumbnails"; li.Children.Add(pv);
            li.Children.Add(Ui.Switch("Group by monitor", s.GroupByMonitor, v => { s.GroupByMonitor = v; c.SettingChanged(); }));
            li.Children.Add(Ui.Switch("Group windows by app (Ctrl+G in the switcher)", s.GroupByApp, v => { s.GroupByApp = v; c.SettingChanged(); }));   // 1.2
            li.Children.Add(Ui.Switch("Show minimized windows", s.ShowMinimized, v => { s.ShowMinimized = v; c.SettingChanged(); }));
            li.Children.Add(Ui.Switch("Show windows on other virtual desktops", s.AllDesktops, v => { s.AllDesktops = v; c.SettingChanged(); }));
            li.Children.Add(Ui.Switch("Ask before closing a game with Delete", s.AskBeforeClosingGames, v => { s.AskBeforeClosingGames = v; c.SettingChanged(); }));
            li.Children.Add(Ui.Small("Same rules as Windows' Alt+Tab: visible app windows, no tool windows or pop-up helpers, one entry per app window, and windows on other desktops left out unless you turn them on."));
            var moreKeys = Ui.Small("In the switcher, Shift+Delete closes every window of the selected app (it asks first - never for a game or a Hallow app, and each window just gets a normal close). " + (c.MonitorCount > 1 ? "Shift+arrows move the selected window to another display." : "With more than one display, Shift+arrows move the selected window to another one."));   // 1.4
            moreKeys.Margin = new Thickness(0, 8, 0, 0); li.Children.Add(moreKeys);
            var several = Ui.Small("Ctrl+click or Shift+click (or Ctrl+Space) selects several windows: Delete closes them after one question and Ctrl+M minimises them, and with more than one display Shift+arrows move them all - games are always left out. Ctrl+Shift+Space selects every window of the selected app. Alt+Q closes too, like Cmd+Q on a Mac. Typing searches titles and apps, the matching letters light up, and Esc clears the search before it closes the switcher.");   // 1.5
            several.Margin = new Thickness(0, 6, 0, 0); li.Children.Add(several);
            page.Children.Add(Ui.Card(li));

            // ---- 1.3: pinned and hidden apps - saved as exe names only (like notepad.exe), never a window title
            var ha = new StackPanel();
            ha.Children.Add(Ui.Label("PINNED APPS"));
            if (s.PinnedApps.Count == 0) ha.Children.Add(Ui.Small("Pin a window to the top with Ctrl+P (or right-click it) in the switcher. Its app is remembered too, so after a restart that app's windows come first again."));
            ha.Children.Add(PinnedRows());   // 1.5: drag the handle (or Up / Down) to change the order
            var hl = Ui.Label("HIDDEN APPS"); hl.Margin = new Thickness(hl.Margin.Left, 14, hl.Margin.Right, hl.Margin.Bottom); ha.Children.Add(hl);
            if (s.HiddenApps.Count == 0) ha.Children.Add(Ui.Small("Hide an app from the switcher with Ctrl+H (or right-click one of its windows). Its windows stay open - they just aren't in the list."));
            foreach (var x in s.HiddenApps.ToList()) { var exe = x; ha.Children.Add(AppRow("eye-slash", exe, "Unhide", "Show its windows in the switcher again", () => { c.UnhideApp(exe); Build(); })); }
            ha.Children.Add(Ui.Small("Saved by the app's exe name only (like notepad.exe) - never a window title." + (s.PinnedApps.Count > 1 ? " Drag the handle (or use the arrows) to change the order; in the switcher, drag a pinned window onto another or press Ctrl+Shift+arrows." : "") + (c.Pins.Count > 0 ? " " + c.Pins.Count + (c.Pins.Count == 1 ? " window" : " windows") + " pinned now." : "")));
            page.Children.Add(Ui.Card(ha));

            // ---- 1.5: per-game exceptions (exe names only) for the Alt+Tab guard and the "it looks like a game" questions
            page.Children.Add(Ui.Card(GamesCard()));

            // ---- 1.2: recently closed windows (memory only); Open app starts the app again - a window's contents can't come back
            var rc = new StackPanel();
            rc.Children.Add(Ui.Label("RECENTLY CLOSED"));
            var closed = c.Closed.Items;
            if (closed.Count == 0) rc.Children.Add(Ui.Small("Windows you close while Hallow Switch runs show up here (and under the switcher's list) so you can start their app again."));
            var now = c.Now();
            foreach (var x in closed)
            {
                var item = x;
                var crow = new DockPanel { Margin = new Thickness(0, 2, 0, 2) };
                var open = Ui.Ghost("Open app", "Start " + (x.AppName.Length > 0 ? x.AppName : "the app") + " again", () => { c.Reopen(item); Build(); });
                open.IsEnabled = !string.IsNullOrEmpty(x.ExePath); DockPanel.SetDock(open, Dock.Right); crow.Children.Add(open);
                var ic = Icons.Make("clock-rotate-left", 12, Ui.Res("Muted")); ic.Margin = new Thickness(0, 0, 10, 0); ic.VerticalAlignment = VerticalAlignment.Center; DockPanel.SetDock(ic, Dock.Left); crow.Children.Add(ic);
                var tx = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
                tx.Children.Add(new TextBlock { Text = x.Title, Foreground = Ui.Res("Text"), TextTrimming = TextTrimming.CharacterEllipsis });
                tx.Children.Add(new TextBlock { Text = (x.AppName.Length > 0 ? x.AppName + "  ·  " : "") + "closed " + ClosedLog.Ago(x.When, now), FontSize = 11, Foreground = Ui.Res("Muted"), TextTrimming = TextTrimming.CharacterEllipsis });
                crow.Children.Add(tx);
                rc.Children.Add(crow);
            }
            if (closed.Count > 0)
            {
                var clr = Ui.Ghost("Clear the list", "Forget these (nothing else changes - they're only in memory)", () => { c.Closed.Clear(); c.WriteStatus(false); Build(); });
                clr.HorizontalAlignment = HorizontalAlignment.Left; clr.Margin = new Thickness(-8, 6, 0, 0); rc.Children.Add(clr);
            }
            rc.Children.Add(Ui.Small("Only the title and app of windows that close while Hallow Switch runs, kept in memory (at most " + ClosedLog.Max + ") - never saved, never sent. Open app starts the app again; the window's contents can't come back. Ctrl+Shift+T in the switcher opens the newest."));
            page.Children.Add(Ui.Card(rc));

            // ---- look
            var lk = new StackPanel();
            lk.Children.Add(Ui.Label("LOOK"));
            var combo = new ComboBox { Style = Ui.St("Combo"), Width = 260, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 0, 0, 6) };
            foreach (var o in new[] { "Follow the Hallow family", "Light", "Dark" }) combo.Items.Add(o);
            combo.SelectedIndex = s.Look == Look.Light ? 1 : s.Look == Look.Dark ? 2 : 0;
            combo.SelectionChanged += (o, e) => { s.Look = combo.SelectedIndex == 1 ? Look.Light : combo.SelectedIndex == 2 ? Look.Dark : Look.Follow; s.Save(); c.ApplyLook(true); };
            lk.Children.Add(combo);
            lk.Children.Add(Ui.Switch("Use the Hallow accent colour (from Hallow Toolkit)", s.UseHallowAccent, v => { s.UseHallowAccent = v; s.Save(); c.ApplyLook(true); }));
            lk.Children.Add(Ui.Switch("Use Hallow Hub's one tray icon when Hub runs", s.UseHallowIcon, v => { s.UseHallowIcon = v; c.SettingChanged(); }));
            page.Children.Add(Ui.Card(lk));

            // ---- about
            var ab = new StackPanel();
            ab.Children.Add(Ui.Label("ABOUT"));
            ab.Children.Add(new TextBlock { Text = "Hallow Switch " + Program.Version, FontWeight = FontWeights.SemiBold, Foreground = Ui.Res("Text") });
            ab.Children.Add(Ui.Small("Window titles never leave Hallow Switch: they're not saved, not in status.json and not over the family pipe. Runs as you - no admin, no driver, no service."));
            if (!string.IsNullOrEmpty(c.UpdateText)) ab.Children.Add(Ui.Small(c.UpdateText));
            var row = new WrapPanel { Margin = new Thickness(0, 10, 0, 0) };
            var upd = c.HasUpdate ? Ui.Btn("Update now", null, () => c.InstallUpdate(this)) : Ui.Ghost("Check for updates", null, () => { c.CheckForUpdate(true); Build(); });
            if (c.HasUpdate) upd.Style = Ui.St("Accent");
            upd.Margin = new Thickness(0, 0, 8, 0); row.Children.Add(upd);
            var cr = Ui.Ghost("Crash reports", "Saved on this PC only - never sent", () => c.OpenFolder(Crash.Dir)); cr.Margin = new Thickness(0, 0, 8, 0); row.Children.Add(cr);
            row.Children.Add(Ui.Ghost("Quit", "Close Hallow Switch (and remove the Alt+Tab hook)", c.Quit));
            ab.Children.Add(row);
            page.Children.Add(Ui.Card(ab));
        }

        static FrameworkElement Warn(string text)
        {
            var sp = new DockPanel { Margin = new Thickness(0, 0, 0, 6) };
            var ic = Icons.Make("triangle-exclamation", 13, Pal.B("#E0A030")); ic.Margin = new Thickness(0, 1, 8, 0); ic.VerticalAlignment = VerticalAlignment.Top;
            sp.Children.Add(ic); sp.Children.Add(new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, FontSize = 11.5, Foreground = Pal.B("#FFB060") });
            return sp;
        }

        // ---- the key recorder (the current hotkey is let go while recording, so pressing it records instead of opening)
        void StartRecording()
        {
            recording = true; c.SuspendHotkey();
            recordText.Text = "Press the keys...";
        }
        void StopRecording(string key)
        {
            recording = false;
            if (key != null) c.SetHotkey(key); else c.ApplyHotkey();
            Build();
        }
        void OnRecordKey(object sender, KeyEventArgs e)
        {
            if (!recording) return;
            e.Handled = true;
            var key = e.Key == Key.System ? e.SystemKey : e.Key;
            if (key == Key.Escape && Keyboard.Modifiers == ModifierKeys.None) { StopRecording(null); return; }
            var hk = Hotkey.FromKey(key, Keyboard.Modifiers);
            if (hk.IsNone) return;   // a modifier on its own: wait for the key
            var why = Hotkeys.Refuse(hk);
            if (why != null) { recordText.Text = why; return; }
            StopRecording(hk.ToString());
            var clash = Hotkeys.FamilyClash(hk.ToString());
            if (clash != null) page.Children.Insert(1, Warn(clash + " - both apps will fight over it."));
        }
        protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
        {
            if (ForReal && !Snap.On) { e.Cancel = true; Hide(); }   // kept for the next open
            base.OnClosing(e);
        }
        public void CloseForReal() { ForReal = false; Close(); }
    }
}
