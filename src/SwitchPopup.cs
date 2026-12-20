// Hallow Switch - the switcher: a grid of open windows (most recently used first) with live thumbnails, app icon and title; type to
// search; optional headers per monitor. Keys: arrows / Tab move, Enter switches, Delete closes (asks first for a game), Ctrl+1..9
// switches to that one, Esc closes the switcher; a click switches, a middle-click closes. Hold Alt and tap the hotkey again to move,
// let go of Alt to switch (like Alt+Tab).
// The window is not layered (AllowsTransparency off) - DWM thumbnails are only drawn into ordinary windows.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;

namespace HallowSwitch
{
    public class SwitchPopup : Window
    {
        public const double TileW = 232, TileH = 178, RowH = 46, Gap = 10, Pad = 16;
        // set by the controller
        public Action<Win> Switch;                  // bring it to the front (the popup hides first)
        public Action<Win> CloseWindow;             // WM_CLOSE
        public Func<Win, bool> IsGame;              // Delete asks first
        public Func<Win, ImageSource> IconOf;
        public Func<Win, ImageSource> FakeThumb;    // --snap / test mode: a made-up picture instead of DWM
        public Action OpenSettings;
        public Func<int, string> MonitorName = i => "Display " + (i + 1);
        public bool GroupByMonitor, Thumbnails = true, ReleaseToSwitch = true, AskForGames = true;
        // 1.2: group by app (Ctrl+G), pin to the top (Ctrl+P / right-click), recently closed (Ctrl+Shift+T opens the newest's app again)
        public bool GroupByApp;
        public Action<bool> GroupByAppChanged;
        public Func<Win, string> TogglePin;          // -> a short message (null = nothing happened)
        public Func<List<Win>, List<Win>> Reorder;   // pinned first, then recently used
        public Func<ClosedLog> ClosedList;
        public Func<ClosedWin, string> Reopen;       // starts the app again -> error or null
        public Func<DateTime> Now = () => DateTime.Now;
        public Action<string> Said;
        public Func<Win, string> HideApp;            // 1.3: Ctrl+H - leave this window's app out (saved as its exe name) -> a short message
        public const int MaxClosedShown = 4;
        readonly StackPanel closedPanel = new StackPanel { Margin = new Thickness(Pad, 2, Pad, 0) };
        public List<ClosedWin> ClosedShown = new List<ClosedWin>();
        public Hotkey CycleKey;                     // Shift+<hotkey> inside the popup moves back

        readonly TextBox box = new TextBox();
        readonly TextBlock placeholder = new TextBlock { Text = "Type to search windows", IsHitTestVisible = false, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(36, 0, 0, 0), FontSize = 13 };
        readonly StackPanel groupsPanel = new StackPanel();
        readonly ScrollViewer scroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Focusable = false };
        readonly DockPanel statusBar = new DockPanel { LastChildFill = true, Margin = new Thickness(Pad, 8, Pad, 10) };
        readonly TextBlock countText = new TextBlock { FontSize = 11.5, VerticalAlignment = VerticalAlignment.Center };
        readonly TextBlock hintText = new TextBlock { FontSize = 11.5, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis, HorizontalAlignment = HorizontalAlignment.Right, TextAlignment = TextAlignment.Right };
        readonly Border confirmBar = new Border { Visibility = Visibility.Collapsed, CornerRadius = new CornerRadius(8), Padding = new Thickness(12, 8, 10, 8), Margin = new Thickness(Pad, 4, Pad, 10) };

        List<Win> all = new List<Win>();
        public List<Win> Shown = new List<Win>();     // display order (after search and grouping)
        readonly Dictionary<IntPtr, Tile> tiles = new Dictionary<IntPtr, Tile>();
        int sel = -1, initialSel = 0, cols = 3;
        bool cycled, hiding, confirming; Win confirmFor;
        public string Mode = "hotkey";                 // hotkey | alttab
        ThumbHost thumbs;
        public int Monitors = 1;
        public DateTime HiddenAt = DateTime.MinValue;
        public bool Showing { get { return IsVisible && !hiding; } }
        public int Selected { get { return sel; } }
        public Win SelectedWin { get { return sel >= 0 && sel < Shown.Count ? Shown[sel] : null; } }
        public bool Confirming { get { return confirming; } }
        public string Text { get { return box.Text; } set { box.Text = value ?? ""; box.CaretIndex = box.Text.Length; } }

        class Tile { public Border Root, Box, Badge; public TextBlock Title, Number; public FrameworkElement Placeholder; public Win W; }

        public SwitchPopup()
        {
            WindowStyle = WindowStyle.None; ResizeMode = ResizeMode.NoResize; AllowsTransparency = false; Topmost = true; ShowInTaskbar = false;
            Title = "Hallow Switch"; Width = 760; SizeToContent = SizeToContent.Manual;
            Ui.Prepare(this);
            BorderBrush = Ui.Res("Line"); BorderThickness = new Thickness(1);
            SourceInitialized += (s, e) =>
            {
                var h = new WindowInteropHelper(this).Handle;
                int round = 2; Native.DwmSetWindowAttribute(h, Native.DWMWA_WINDOW_CORNER_PREFERENCE, ref round, 4);
                Native.SetWindowLong(h, -20, Native.GetWindowLong(h, -20) | 0x80);   // WS_EX_TOOLWINDOW: never in its own list or the taskbar
                if (!Snap.On && Thumbnails && FakeThumb == null) thumbs = new ThumbHost(h);
            };

            // ---- the search line
            box.Style = Ui.St("Search"); box.FontSize = 13.5;
            box.TextChanged += (s, e) => { placeholder.Visibility = box.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed; if (!confirming) Apply(true); };
            placeholder.Foreground = Ui.Res("Muted");
            var glass = Icons.Make("magnifying-glass", 14, Ui.Res("Muted")); glass.HorizontalAlignment = HorizontalAlignment.Left; glass.Margin = new Thickness(12, 0, 0, 0); glass.IsHitTestVisible = false;
            var searchGrid = new Grid(); searchGrid.Children.Add(box); searchGrid.Children.Add(glass); searchGrid.Children.Add(placeholder);
            var gear = Ui.IconBtn("Settings", "Settings", () => { HideNow(); if (OpenSettings != null) OpenSettings(); }); gear.Margin = new Thickness(8, 0, 0, 0); gear.Focusable = false;
            var top = new DockPanel { Margin = new Thickness(Pad, Pad, Pad, 10) };
            DockPanel.SetDock(gear, Dock.Right); top.Children.Add(gear); top.Children.Add(searchGrid);

            scroll.Content = groupsPanel; groupsPanel.Margin = new Thickness(Pad - Gap / 2, 0, Pad - Gap / 2, 0);
            scroll.ScrollChanged += (s, e) => PlaceThumbsSoon();

            countText.Foreground = Ui.Res("Muted"); hintText.Foreground = Ui.Res("Muted");
            DockPanel.SetDock(countText, Dock.Left); statusBar.Children.Add(countText); statusBar.Children.Add(hintText);

            var root = new DockPanel();
            DockPanel.SetDock(top, Dock.Top); root.Children.Add(top);
            DockPanel.SetDock(statusBar, Dock.Bottom); root.Children.Add(statusBar);
            DockPanel.SetDock(confirmBar, Dock.Bottom); root.Children.Add(confirmBar);
            DockPanel.SetDock(closedPanel, Dock.Bottom); root.Children.Add(closedPanel);   // 1.2: recently closed
            root.Children.Add(scroll);
            Content = root;

            PreviewKeyDown += OnKey;
            PreviewKeyUp += OnKeyUp;
            Deactivated += (s, e) => { if (!Snap.On && Mode == "hotkey" && !confirming) HideNow(); };
            LayoutUpdated += (s, e) => PlaceThumbsSoon();
        }

        // ================================================================ filling
        // the list (MRU order), which one starts selected, how it was opened
        public void Fill(List<Win> list, int select, string mode)
        {
            all = list == null ? new List<Win>() : list.ToList(); Mode = mode; cycled = false; confirming = false; confirmFor = null; confirmBar.Visibility = Visibility.Collapsed; statusBar.Visibility = Visibility.Visible;
            tiles.Clear(); groupsPanel.Children.Clear();
            initialSel = all.Count == 0 ? -1 : Math.Max(0, Math.Min(select, all.Count - 1));
            placeholder.Text = mode == "alttab" ? "Let go of Alt to switch - the hotkey opens the searchable switcher" : "Type to search windows";
            box.Text = "";   // runs Apply
            Apply(false);
        }
        // sizes for a list of n windows on a work area of w x h (DIPs)
        public void SizeFor(double workW, double workH)
        {
            int n = Math.Max(1, all.Count);
            double tw = Thumbnails ? TileW : 560;
            int maxCols = Thumbnails ? Math.Max(1, (int)((workW * 0.9 - 2 * Pad) / (tw + Gap))) : 1;
            int rows = (int)Math.Ceiling(n / (double)maxCols);
            cols = Thumbnails ? Math.Max(Math.Min(3, maxCols), (int)Math.Ceiling(n / (double)rows)) : 1;
            Width = Math.Min(workW * 0.94, cols * (tw + Gap) + 2 * Pad - Gap + 2 + 2);
            double th = Thumbnails ? TileH : RowH;
            int groupRows = 0, groups = 1; bool headers = false;
            double appH = -1;
            if (GroupByApp)
            {
                // 1.2: app groups sit side by side - pack them into rows the way the WrapPanel will
                appH = 0; int used = 0, lines = 0, c2 = Math.Max(1, cols);
                foreach (var x in Grouping.ByApp(all))
                {
                    int units = Math.Min(x.Items.Count, c2), ln = (int)Math.Ceiling(x.Items.Count / (double)c2);
                    if (used > 0 && used + units > c2) { appH += lines * (th + Gap) + 26; used = 0; lines = 0; }
                    used += units; lines = Math.Max(lines, ln);
                }
                if (used > 0) appH += lines * (th + Gap) + 26;
            }
            else if (GroupByMonitor) { var g = all.GroupBy(x => x.Monitor).ToList(); groups = g.Count; groupRows = g.Sum(x => (int)Math.Ceiling(x.Count() / (double)cols)); headers = true; }
            else groupRows = (int)Math.Ceiling(n / (double)cols);
            double listH = appH >= 0 ? appH : groupRows * (th + Gap) + (headers ? groups * 28 : 0);
            double chrome = Pad + 34 + 10 + 40;
            scroll.MaxHeight = Math.Max(th + Gap, Math.Min(listH, workH * 0.86 - chrome));
            Height = double.NaN;
        }
        public int Columns { get { return cols; } }

        // search / regroup; keepSel = after typing (the best match is selected), otherwise the initial one
        void Apply(bool typed)
        {
            var q = box.Text ?? "";
            var filtered = Fuzzy.Filter(all, q);
            var groups = GroupByApp ? Grouping.ByApp(filtered) : Grouping.By(filtered, GroupByMonitor && Monitors > 1, MonitorName);   // 1.2: by app
            Shown = groups.SelectMany(g => g.Items).ToList();
            groupsPanel.Children.Clear();
            int number = 0;
            // 1.2: by app, the groups sit side by side (an app with one window doesn't take a whole row); otherwise one row each
            WrapPanel clusters = null;
            if (GroupByApp) { clusters = new WrapPanel { Orientation = Orientation.Horizontal }; groupsPanel.Children.Add(clusters); }
            foreach (var g in groups)
            {
                if (clusters != null)
                {
                    var cl = new StackPanel { Margin = new Thickness(0, 0, 0, 4) };
                    var hd = new DockPanel { Margin = new Thickness(Gap / 2, 4, Gap / 2, 2), MaxWidth = (Thumbnails ? TileW : 560) * Math.Min(g.Items.Count, Math.Max(1, cols)) + Gap * (Math.Min(g.Items.Count, Math.Max(1, cols)) - 1), HorizontalAlignment = HorizontalAlignment.Left };
                    FrameworkElement gi; var ai = g.App != null && IconOf != null ? IconOf(g.App) : null;
                    if (ai != null) gi = new Image { Source = ai, Width = 14, Height = 14 }; else gi = Icons.Make(g.Monitor == -2 ? "thumbtack" : "window-maximize", 12, Ui.Res("Muted"));
                    gi.Margin = new Thickness(0, 0, 7, 0); gi.VerticalAlignment = VerticalAlignment.Center; hd.Children.Add(gi);
                    hd.Children.Add(new TextBlock { Text = g.Name + (g.Items.Count > 1 ? "  ·  " + g.Items.Count : ""), FontSize = 11.5, FontWeight = FontWeights.SemiBold, Foreground = Ui.Res("Muted"), VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis });
                    cl.Children.Add(hd);
                    var inner = new WrapPanel { Orientation = Orientation.Horizontal, MaxWidth = ((Thumbnails ? TileW : 560) + Gap) * Math.Max(1, cols) };
                    foreach (var w in g.Items) inner.Children.Add(TileFor(w, number++).Root);
                    cl.Children.Add(inner);
                    clusters.Children.Add(cl);
                    continue;
                }
                if (g.Name != null)
                {
                    var head = new DockPanel { Margin = new Thickness(Gap / 2, 4, Gap / 2, 6) };
                    FrameworkElement ic;
                    var appIcon = g.App != null && IconOf != null ? IconOf(g.App) : null;
                    if (appIcon != null) ic = new Image { Source = appIcon, Width = 14, Height = 14 };
                    else ic = Icons.Make(g.Monitor == -2 ? "thumbtack" : g.Monitor == -1 ? "window-maximize" : "display", 12, Ui.Res("Muted"));
                    ic.Margin = new Thickness(0, 0, 7, 0); ic.VerticalAlignment = VerticalAlignment.Center;
                    head.Children.Add(ic);
                    head.Children.Add(new TextBlock { Text = g.Name + "  ·  " + g.Items.Count + (g.Items.Count == 1 ? " window" : " windows"), FontSize = 11.5, FontWeight = FontWeights.SemiBold, Foreground = Pal.B("#A98BE0"), VerticalAlignment = VerticalAlignment.Center });
                    groupsPanel.Children.Add(head);
                }
                var wrap = new WrapPanel { Orientation = Orientation.Horizontal };
                foreach (var w in g.Items) wrap.Children.Add(TileFor(w, number++).Root);
                groupsPanel.Children.Add(wrap);
            }
            if (Shown.Count == 0)
            {
                var none = new TextBlock { Text = all.Count == 0 ? "No other windows are open." : "No window matches “" + q.Trim() + "”.", Foreground = Ui.Res("Muted"), FontSize = 13, Margin = new Thickness(Gap / 2, 18, 0, 24), TextWrapping = TextWrapping.Wrap };
                groupsPanel.Children.Add(none);
            }
            sel = Shown.Count == 0 ? -1 : typed && q.Trim().Length > 0 ? 0 : Math.Min(initialSel < 0 ? 0 : (all.Count > initialSel ? Shown.IndexOf(all[initialSel]) : 0), Shown.Count - 1);
            if (sel < 0 && Shown.Count > 0) sel = 0;
            Highlight();
            countText.Text = CountLine(filtered.Count);
            hintText.Text = Mode == "alttab" ? "Tab / arrows move  ·  let go of Alt to switch  ·  Del closes  ·  Esc" : "Enter switch  ·  Del close  ·  Ctrl+P pin  ·  Ctrl+H hide app  ·  Ctrl+G group by app  ·  Esc";
            FillClosed(q);
            if (thumbs != null) thumbs.HideAllBut(new HashSet<IntPtr>(Shown.Select(w => w.Handle)));
            PlaceThumbsSoon();
        }
        // ---- 1.2: recently closed - the newest few (or the ones matching the search) under the list; a click starts the app again
        void FillClosed(string q)
        {
            closedPanel.Children.Clear();
            var log = ClosedList == null ? null : ClosedList();
            ClosedShown = log == null || Mode == "alttab" ? new List<ClosedWin>() : log.Find(q, MaxClosedShown);
            closedPanel.Visibility = ClosedShown.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
            if (ClosedShown.Count == 0) return;
            var head = new DockPanel { Margin = new Thickness(0, 8, 0, 4) };
            var more = log.Count > ClosedShown.Count ? "  ·  " + log.Count + " in Settings" : "";
            head.Children.Add(new TextBlock { Text = "RECENTLY CLOSED" + more, FontSize = 11, FontWeight = FontWeights.SemiBold, Foreground = Ui.Res("Muted") });
            closedPanel.Children.Add(head);
            var now = Now();
            foreach (var c in ClosedShown)
            {
                var item = c;
                var row = new Border { CornerRadius = new CornerRadius(8), Padding = new Thickness(8, 4, 4, 4), Background = Brushes.Transparent, Cursor = Cursors.Hand, ToolTip = "Start " + (c.AppName.Length > 0 ? c.AppName : "the app") + " again (Ctrl+Shift+T for the newest) - the window's contents can't come back" };
                var d = new DockPanel();
                var open = Ui.Ghost("Open app", null, () => DoReopen(item)); open.Focusable = false; open.Padding = new Thickness(10, 3, 10, 3);
                DockPanel.SetDock(open, Dock.Right); d.Children.Add(open);
                var ic = Icons.Make("clock-rotate-left", 12, Ui.Res("Muted")); ic.Margin = new Thickness(0, 0, 10, 0); ic.VerticalAlignment = VerticalAlignment.Center;
                DockPanel.SetDock(ic, Dock.Left); d.Children.Add(ic);
                var tx = new TextBlock { VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis, FontSize = 12 };
                tx.Inlines.Add(new System.Windows.Documents.Run(c.Title) { Foreground = Ui.Res("Text") });
                tx.Inlines.Add(new System.Windows.Documents.Run("   " + (c.AppName.Length > 0 && c.AppName != c.Title ? c.AppName + "  ·  " : "") + "closed " + ClosedLog.Ago(c.When, now)) { Foreground = Ui.Res("Muted"), FontSize = 11 });
                d.Children.Add(tx);
                row.Child = d;
                row.MouseEnter += (s, e) => row.Background = Ui.Res("PanelHi"); row.MouseLeave += (s, e) => row.Background = Brushes.Transparent;
                row.MouseLeftButtonUp += (s, e) => { if (e.OriginalSource is DependencyObject && InButton((DependencyObject)e.OriginalSource, row)) return; DoReopen(item); };
                closedPanel.Children.Add(row);
            }
        }
        static bool InButton(DependencyObject d, DependencyObject stop) { while (d != null && d != stop) { if (d is System.Windows.Controls.Primitives.ButtonBase) return true; d = d is Visual ? VisualTreeHelper.GetParent(d) : LogicalTreeHelper.GetParent(d); } return false; }
        public string DoReopen(ClosedWin c)
        {
            if (c == null || Reopen == null) return null;
            HideNow();
            return Reopen(c);
        }
        // Ctrl+P / right-click: pin or unpin, and the list re-orders (the same window stays selected)
        public string PinSelected() { return PinWin(SelectedWin); }
        public string PinWin(Win w)
        {
            if (w == null || TogglePin == null) return null;
            var msg = TogglePin(w);
            if (msg != null && Said != null) Said(msg);
            if (Reorder != null) all = Reorder(all);
            tiles.Remove(w.Handle);   // its tile shows the pin
            var keep = w; Apply(false);
            int i = Shown.IndexOf(keep); if (i >= 0) { sel = i; Highlight(); }
            return msg;
        }
        // 1.3: Ctrl+H / right-click: hide the selected window's app - its windows leave the list, the selection stays near where it was
        public string HideSelected() { return HideWin(SelectedWin); }
        public string HideWin(Win w)
        {
            if (w == null || HideApp == null) return null;
            int at = Math.Max(0, sel);
            var msg = HideApp(w);
            if (msg != null && Said != null) Said(msg);
            if (Reorder != null) all = Reorder(all);
            foreach (var h in tiles.Keys.ToList()) if (!all.Any(x => x.Handle == h)) tiles.Remove(h);
            initialSel = Math.Min(at, all.Count - 1);
            Apply(false);
            if (Shown.Count > 0) { sel = Math.Min(at, Shown.Count - 1); Highlight(); }
            return msg;
        }
        // Ctrl+G: group by app on / off (remembered)
        public void ToggleGroupByApp()
        {
            var keep = SelectedWin; GroupByApp = !GroupByApp;
            if (GroupByAppChanged != null) GroupByAppChanged(GroupByApp);
            Apply(false);
            int i = keep == null ? -1 : Shown.IndexOf(keep); if (i >= 0) { sel = i; Highlight(); }
        }
        string CountLine(int matching)
        {
            var s = all.Count == matching ? all.Count + (all.Count == 1 ? " window" : " windows") : matching + " of " + all.Count + " windows";
            if (Monitors > 1) s += "  ·  " + Monitors + " displays";
            int other = all.Count(w => w.OtherDesktop); if (other > 0) s += "  ·  " + other + " on other desktops";
            return s;
        }

        Tile TileFor(Win w, int index)
        {
            Tile t;
            if (!tiles.TryGetValue(w.Handle, out t))
            {
                t = new Tile { W = w };
                var icon = IconOf == null ? null : IconOf(w);
                FrameworkElement iconEl = icon != null ? (FrameworkElement)new Image { Source = icon, Width = 16, Height = 16 } : Icons.Make("window-maximize", 14, Ui.Res("Muted"));
                iconEl.VerticalAlignment = VerticalAlignment.Center; iconEl.Margin = new Thickness(0, 0, 8, 0);
                RenderOptions.SetBitmapScalingMode(iconEl, BitmapScalingMode.HighQuality);
                t.Title = new TextBlock { Text = w.Title, FontSize = 12, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center, Foreground = Ui.Res("Text"), ToolTip = w.Title + (string.IsNullOrEmpty(w.AppName) || w.AppName == w.Title ? "" : "\n" + w.AppName) };
                t.Number = new TextBlock { FontSize = 10.5, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center, Foreground = Ui.Res("Muted") };
                t.Badge = new Border { CornerRadius = new CornerRadius(4), Padding = new Thickness(5, 0, 5, 1), Margin = new Thickness(6, 0, 0, 0), Background = Ui.Res("PanelHi"), VerticalAlignment = VerticalAlignment.Center, Child = t.Number };   // v1.1: a soft chip, no outline
                var head = new DockPanel { Height = 22, LastChildFill = true };
                DockPanel.SetDock(iconEl, Dock.Left); head.Children.Add(iconEl);
                DockPanel.SetDock(t.Badge, Dock.Right); head.Children.Add(t.Badge);
                if (w.Pinned) { var pn = Icons.Make("thumbtack", 12, Accent.Brush); pn.Margin = new Thickness(6, 0, 0, 0); pn.VerticalAlignment = VerticalAlignment.Center; ((FrameworkElement)pn).ToolTip = "Pinned to the top (Ctrl+P unpins)"; DockPanel.SetDock(pn, Dock.Right); head.Children.Add(pn); }   // 1.2
                if (w.IsGame) { var gp = Icons.Make("gamepad", 13, Accent.Brush); gp.Margin = new Thickness(6, 0, 0, 0); gp.VerticalAlignment = VerticalAlignment.Center; ((FrameworkElement)gp).ToolTip = "A game - Delete asks before closing it"; DockPanel.SetDock(gp, Dock.Right); head.Children.Add(gp); }
                if (w.OtherDesktop) { var od = Icons.Make("layer-group", 12, Ui.Res("Muted")); od.Margin = new Thickness(6, 0, 0, 0); od.VerticalAlignment = VerticalAlignment.Center; ((FrameworkElement)od).ToolTip = "On another virtual desktop"; DockPanel.SetDock(od, Dock.Right); head.Children.Add(od); }
                head.Children.Add(t.Title);

                if (Thumbnails)
                {
                    // the thumbnail box: a placeholder (icon + why) under the live picture, or the made-up picture in --snap
                    var ph = new StackPanel { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
                    FrameworkElement big = icon != null ? (FrameworkElement)new Image { Source = icon, Width = 36, Height = 36 } : Icons.Make("window-maximize", 30, Ui.Res("Muted"));
                    big.HorizontalAlignment = HorizontalAlignment.Center; ph.Children.Add(big);
                    var why = w.Minimized ? "Minimized" : w.OtherDesktop ? "On another desktop" : "";
                    if (why.Length > 0) ph.Children.Add(new TextBlock { Text = why, FontSize = 11, Foreground = Ui.Res("Muted"), Margin = new Thickness(0, 6, 0, 0), HorizontalAlignment = HorizontalAlignment.Center });
                    t.Placeholder = ph;
                    var inner = new Grid(); inner.Children.Add(ph);
                    if (FakeThumb != null && !w.Minimized && !w.OtherDesktop)
                    {
                        var img = new Image { Source = FakeThumb(w), Stretch = Stretch.Uniform, StretchDirection = StretchDirection.DownOnly };
                        RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
                        inner.Children.Add(img); ph.Visibility = Visibility.Hidden;
                    }
                    t.Box = new Border { Background = Ui.Res("Bg"), CornerRadius = new CornerRadius(6), Margin = new Thickness(0, 6, 0, 0), ClipToBounds = true, Child = inner };
                    var dock = new DockPanel(); DockPanel.SetDock(head, Dock.Top); dock.Children.Add(head); dock.Children.Add(t.Box);
                    t.Root = new Border { Width = TileW, Height = TileH, Margin = new Thickness(Gap / 2), Padding = new Thickness(8, 7, 8, 8), CornerRadius = new CornerRadius(10), BorderThickness = new Thickness(2), Child = dock, Cursor = Cursors.Hand };
                }
                else
                {
                    // the compact list: icon, title, app name
                    var app = new TextBlock { Text = string.IsNullOrEmpty(w.AppName) || w.AppName == w.Title ? (w.Minimized ? "Minimized" : "") : w.AppName + (w.Minimized ? "  ·  minimized" : ""), FontSize = 11, Foreground = Ui.Res("Muted"), TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(24, 0, 0, 0) };
                    var stack = new StackPanel { VerticalAlignment = VerticalAlignment.Center }; stack.Children.Add(head); if (app.Text.Length > 0) stack.Children.Add(app);
                    head.Height = 20;
                    t.Root = new Border { Width = 560, Height = RowH, Margin = new Thickness(Gap / 2, 2, Gap / 2, 2), Padding = new Thickness(10, 3, 10, 3), CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(2), Child = stack, Cursor = Cursors.Hand };
                }
                var tt = t;
                t.Root.MouseLeftButtonUp += (s, e) => { e.Handled = true; Pick(tt.W); };
                t.Root.MouseDown += (s, e) => { if (e.ChangedButton == MouseButton.Middle) { e.Handled = true; AskClose(tt.W); } };
                // 1.2: right-click - pin / unpin, close
                t.Root.MouseRightButtonUp += (s, e) =>
                {
                    e.Handled = true; int at = Shown.IndexOf(tt.W); if (at >= 0) { sel = at; Highlight(); }
                    var m = new ContextMenu { PlacementTarget = tt.Root };
                    var pin = new MenuItem { Header = tt.W.Pinned ? "Unpin" : "Pin to the top", InputGestureText = "Ctrl+P" }; pin.Click += (o, a) => PinWin(tt.W); m.Items.Add(pin);
                    if (HideApp != null) { var hd = new MenuItem { Header = "Hide this app", InputGestureText = "Ctrl+H" }; hd.Click += (o, a) => HideWin(tt.W); m.Items.Add(hd); }   // 1.3
                    var cl = new MenuItem { Header = "Close", InputGestureText = "Del" }; cl.Click += (o, a) => AskClose(tt.W); m.Items.Add(cl);
                    m.IsOpen = true;
                };
                t.Root.MouseEnter += (s, e) => { if (tt.Root.BorderBrush != Accent.Brush) tt.Root.Background = Ui.Res("PanelHi"); };
                t.Root.MouseLeave += (s, e) => Highlight();
                tiles[w.Handle] = t;
            }
            t.Number.Text = index < 9 ? (index + 1).ToString(CultureInfo.InvariantCulture) : "";
            t.Badge.Visibility = index < 9 ? Visibility.Visible : Visibility.Collapsed;
            var parent = t.Root.Parent as Panel; if (parent != null) parent.Children.Remove(t.Root);
            return t;
        }

        void Highlight()
        {
            for (int i = 0; i < Shown.Count; i++)
            {
                Tile t; if (!tiles.TryGetValue(Shown[i].Handle, out t)) continue;
                bool on = i == sel;
                t.Root.BorderBrush = on ? Accent.Brush : Brushes.Transparent;
                t.Root.Background = on ? Ui.Res("PanelHi") : Ui.Res("Panel");
            }
            var s = SelectedWin; Tile st;
            if (s != null && tiles.TryGetValue(s.Handle, out st) && IsLoaded) { try { st.Root.BringIntoView(); } catch { } }
        }

        // ================================================================ moving
        public void Move(int delta)
        {
            if (Shown.Count == 0) return;
            sel = ((sel < 0 ? 0 : sel) + delta) % Shown.Count; if (sel < 0) sel += Shown.Count;
            Highlight();
        }
        public void MoveGrid(KeyAction a)
        {
            if (Shown.Count == 0) return;
            int c = Thumbnails ? Math.Max(1, cols) : 1;
            switch (a)
            {
                case KeyAction.Left: Move(-1); break;
                case KeyAction.Right: Move(1); break;
                case KeyAction.Up: sel = Math.Max(0, sel - c); Highlight(); break;
                case KeyAction.Down: sel = Math.Min(Shown.Count - 1, sel + c); Highlight(); break;
            }
        }
        // the hotkey again while open (Alt still held): next one, and letting go of Alt will switch
        public void Cycle(int delta) { cycled = true; Move(delta); }
        public void Select(int index) { if (index >= 0 && index < Shown.Count) { sel = index; Highlight(); } }

        public void Commit() { var w = SelectedWin; if (w == null) { HideNow(); return; } Pick(w); }
        void Pick(Win w) { if (confirming) return; HideNow(); if (Switch != null) Switch(w); }

        // Delete: a game asks first; anything else gets WM_CLOSE straight away (the app itself may still ask to save)
        public void AskClose(Win w)
        {
            if (w == null) return;
            bool game = AskForGames && IsGame != null && IsGame(w);
            if (!game) { DoClose(w); return; }
            confirming = true; confirmFor = w;
            var sp = new DockPanel();
            var ic = Icons.Make("triangle-exclamation", 15, Pal.B("#E0A030")); ic.Margin = new Thickness(0, 0, 10, 0); ic.VerticalAlignment = VerticalAlignment.Center;
            var yes = Ui.Btn("Close it", "Enter", () => { var x = confirmFor; EndConfirm(); DoClose(x); }); yes.Style = Ui.St("Accent"); yes.Margin = new Thickness(8, 0, 0, 0);
            var no = Ui.Btn("Keep", "Esc", EndConfirm); no.Margin = new Thickness(8, 0, 0, 0); yes.Focusable = false; no.Focusable = false;
            DockPanel.SetDock(ic, Dock.Left); sp.Children.Add(ic);
            DockPanel.SetDock(no, Dock.Right); sp.Children.Add(no); DockPanel.SetDock(yes, Dock.Right); sp.Children.Add(yes);
            sp.Children.Add(new TextBlock { Text = "Close " + Short(w.AppName.Length > 0 ? w.AppName : w.Title) + "? It looks like a game - unsaved progress could be lost.", TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center, Foreground = Ui.Res("Text"), FontSize = 12 });
            confirmBar.Child = sp; confirmBar.Background = Pal.Tint(40, "#E0A030"); confirmBar.BorderBrush = Pal.B("#E0A030"); confirmBar.BorderThickness = new Thickness(1);
            confirmBar.Visibility = Visibility.Visible; statusBar.Visibility = Visibility.Collapsed;
        }
        static string Short(string s) { s = s ?? ""; return s.Length > 40 ? s.Substring(0, 39) + "…" : s; }
        void EndConfirm() { confirming = false; confirmFor = null; confirmBar.Visibility = Visibility.Collapsed; statusBar.Visibility = Visibility.Visible; box.Focus(); }
        void DoClose(Win w)
        {
            if (CloseWindow != null) CloseWindow(w);
            if (thumbs != null) thumbs.Hide(w.Handle);
            int at = Shown.IndexOf(w);
            all.Remove(w); tiles.Remove(w.Handle);
            initialSel = Math.Min(Math.Max(0, at), Math.Max(0, all.Count - 1));
            Apply(false);
            if (at >= 0 && Shown.Count > 0) { sel = Math.Min(at, Shown.Count - 1); Highlight(); }
        }
        public void CloseSelected() { if (confirming) { var x = confirmFor; EndConfirm(); DoClose(x); return; } AskClose(SelectedWin); }

        // ================================================================ keys
        void OnKey(object sender, KeyEventArgs e)
        {
            var key = e.Key == Key.System ? e.SystemKey : e.Key;
            var mods = Keyboard.Modifiers; bool ctrl = (mods & ModifierKeys.Control) != 0, shift = (mods & ModifierKeys.Shift) != 0;
            if (confirming)
            {
                if (key == Key.Enter) { e.Handled = true; CloseSelected(); }
                else if (key == Key.Escape) { e.Handled = true; EndConfirm(); }
                else e.Handled = key != Key.LeftAlt && key != Key.RightAlt;
                return;
            }
            switch (key)
            {
                case Key.Escape: e.Handled = true; HideNow(); return;
                case Key.Enter: e.Handled = true; Commit(); return;
                case Key.Tab: e.Handled = true; Move(shift ? -1 : 1); return;
                case Key.Left: e.Handled = true; MoveGrid(KeyAction.Left); return;
                case Key.Right: e.Handled = true; MoveGrid(KeyAction.Right); return;
                case Key.Up: e.Handled = true; MoveGrid(KeyAction.Up); return;
                case Key.Down: e.Handled = true; MoveGrid(KeyAction.Down); return;
                case Key.Delete:
                    if (box.CaretIndex >= box.Text.Length) { e.Handled = true; AskClose(SelectedWin); }   // nothing to delete in the box: close the window
                    return;
                case Key.W: if (ctrl) { e.Handled = true; AskClose(SelectedWin); } return;
                // 1.2
                case Key.P: if (ctrl && !shift) { e.Handled = true; PinSelected(); } return;
                case Key.G: if (ctrl && !shift) { e.Handled = true; ToggleGroupByApp(); } return;
                case Key.H: if (ctrl && !shift) { e.Handled = true; HideSelected(); } return;   // 1.3
                case Key.T: if (ctrl && shift) { e.Handled = true; var log = ClosedList == null ? null : ClosedList(); var newest = log == null ? null : log.Items.FirstOrDefault(); if (newest != null) DoReopen(newest); } return;
            }
            if (ctrl && key >= Key.D1 && key <= Key.D9) { e.Handled = true; int i = key - Key.D1; if (i < Shown.Count) Pick(Shown[i]); return; }
            if (ctrl && key >= Key.NumPad1 && key <= Key.NumPad9) { e.Handled = true; int i = key - Key.NumPad1; if (i < Shown.Count) Pick(Shown[i]); return; }
            // Shift+<hotkey> while Alt is held: back one (the plain hotkey arrives as WM_HOTKEY)
            if (!CycleKey.IsNone && (uint)KeyInterop.VirtualKeyFromKey(key) == CycleKey.Vk && (mods & ModifierKeys.Alt) != 0) { e.Handled = true; Cycle(shift ? -1 : 1); }
        }
        void OnKeyUp(object sender, KeyEventArgs e)
        {
            var key = e.Key == Key.System ? e.SystemKey : e.Key;
            if ((key == Key.LeftAlt || key == Key.RightAlt) && Mode == "hotkey" && ReleaseToSwitch && cycled && box.Text.Length == 0 && !confirming) { e.Handled = true; Commit(); }
        }

        // ================================================================ showing
        [DllImport("shcore.dll")] static extern int GetDpiForMonitor(IntPtr mon, int type, out uint x, out uint y);
        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint flags);
        // centred on the monitor of the window in front (else the mouse's), sized for the list
        public void ShowOn(IntPtr frontWindow, bool activate)
        {
            hiding = false;
            var helper = new WindowInteropHelper(this); var h = helper.EnsureHandle();
            var mon = frontWindow != IntPtr.Zero ? Native.MonitorFromWindow(frontWindow, 2) : IntPtr.Zero;
            if (mon == IntPtr.Zero) { Native.POINT p; Native.GetCursorPos(out p); mon = Native.MonitorFromPoint(p, 2); }
            var mi = new Native.MONITORINFO { cbSize = Marshal.SizeOf(typeof(Native.MONITORINFO)) };
            Native.GetMonitorInfo(mon, ref mi); var wa = mi.rcWork;
            uint dx = 96, dy = 96; try { GetDpiForMonitor(mon, 0, out dx, out dy); } catch { }
            double k = Math.Max(96, dx) / 96.0;
            SizeFor(wa.Width / k, wa.Height / k);
            // move there first (WPF picks up that monitor's scale), then size and centre in real pixels
            SetWindowPos(h, new IntPtr(-1), wa.Left + 10, wa.Top + 10, 0, 0, 0x0001 | 0x0010);   // SWP_NOSIZE | SWP_NOACTIVATE
            int ex = Native.GetWindowLong(h, -20);
            ex = activate ? ex & ~0x08000000 : ex | 0x08000000;   // the Alt+Tab mode never takes the focus (WS_EX_NOACTIVATE)
            Native.SetWindowLong(h, -20, ex);
            ShowActivated = activate;
            SizeToContent = SizeToContent.Height;
            Show();
            UpdateLayout();
            int pw = (int)Math.Round(ActualWidth * k), ph = (int)Math.Round(ActualHeight * k);
            SetWindowPos(h, new IntPtr(-1), wa.Left + (wa.Width - pw) / 2, wa.Top + Math.Max(0, (wa.Height - ph) / 2 - (int)(wa.Height * 0.04)), 0, 0, 0x0001 | 0x0010);
            if (activate)
            {
                Activate();
                try { Native.SetForegroundWindow(h); } catch { }
                box.Focus(); Keyboard.Focus(box);
            }
            Highlight();
            PlaceThumbsSoon();
        }
        public void HideNow()
        {
            if (hiding || !IsVisible) return; hiding = true; HiddenAt = DateTime.UtcNow; confirming = false;
            if (thumbs != null) thumbs.Clear();
            Hide();
        }

        // ================================================================ live thumbnails
        bool placeQueued;
        void PlaceThumbsSoon()
        {
            if (thumbs == null || placeQueued || !IsVisible) return;
            placeQueued = true;
            Dispatcher.BeginInvoke(new Action(() => { placeQueued = false; PlaceThumbs(); }), DispatcherPriority.Render);
        }
        void PlaceThumbs()
        {
            if (thumbs == null || !IsVisible || hiding) return;
            var src = PresentationSource.FromVisual(this); if (src == null || src.CompositionTarget == null) return;
            var m = src.CompositionTarget.TransformToDevice;
            Rect viewport;
            try { viewport = scroll.TransformToAncestor(this).TransformBounds(new Rect(0, 0, scroll.ActualWidth, scroll.ActualHeight)); } catch { return; }
            viewport = Device(viewport, m);
            foreach (var w in Shown)
            {
                Tile t; if (!tiles.TryGetValue(w.Handle, out t) || t.Box == null) continue;
                if (w.Minimized || w.OtherDesktop) { thumbs.Hide(w.Handle); t.Placeholder.Visibility = Visibility.Visible; continue; }
                Rect box;
                try { box = t.Box.TransformToAncestor(this).TransformBounds(new Rect(2, 2, Math.Max(0, t.Box.ActualWidth - 4), Math.Max(0, t.Box.ActualHeight - 4))); } catch { continue; }
                bool shown = thumbs.Place(w.Handle, Device(box, m), viewport);
                t.Placeholder.Visibility = shown ? Visibility.Hidden : Visibility.Visible;
            }
        }
        static Rect Device(Rect r, Matrix m) { return new Rect(r.X * m.M11, r.Y * m.M22, r.Width * m.M11, r.Height * m.M22); }
        public int ThumbCount { get { return thumbs == null ? 0 : thumbs.Count; } }
        protected override void OnClosed(EventArgs e) { if (thumbs != null) thumbs.Dispose(); base.OnClosed(e); }
    }
}
