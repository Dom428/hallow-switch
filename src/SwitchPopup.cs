// Hallow Switch - the switcher: a grid of open windows (most recently used first) with live thumbnails, app icon and title; type to
// search; optional headers per monitor. Keys: arrows / Tab move, Enter switches, Delete closes (asks first for a game), Ctrl+1..9
// switches to that one, Esc closes the switcher; a click switches, a middle-click closes. Hold Alt and tap the hotkey again to move,
// let go of Alt to switch (like Alt+Tab). 1.4: one app's windows only (Alt+Shift+`), Shift+Delete closes all of an app (asks first),
// Shift+arrows move the selected window to another display. 1.5: a larger live preview of the selected (or hovered) window beside
// or above the grid (Ctrl+E); the search's matching letters are highlighted, Esc clears the search before it closes; Ctrl+click /
// Shift+click / Ctrl+Space mark several windows to close (Del / Alt+Q, asks first) or minimise (Ctrl+M) at once - games are never in a
// batch; drag a pinned window onto another (or Ctrl+Shift+arrows) to reorder the pins; right-click: always / never treat as a game.
// 1.6: with windows marked, Shift+arrows move all of them; Ctrl+Shift+Space (or right-click) marks every window of the selected app.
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
        // 1.4: same-app cycling (the app's windows only), close all of an app (Shift+Delete, asks first), move to a display (Shift+arrows)
        public Hotkey SameAppKey;                    // Alt+Shift+` (for the hint line; the controller handles the key itself)
        public string SameAppName { get; private set; }   // null = all windows
        public Action<List<Win>> CloseAppWindows;    // after the question: a normal WM_CLOSE to each (never a killed process)
        public Func<Win, KeyAction, string> MoveToDisplay;   // -> what happened (the controller shows it)
        public Action<string> Note;                 // a refusal ("looks like a game") - shown by the controller
        public string LastNote;                     // tests
        readonly Border appChip = new Border { Visibility = Visibility.Collapsed, CornerRadius = new CornerRadius(12), Padding = new Thickness(10, 0, 12, 0), Margin = new Thickness(8, 0, 0, 0) };
        Action confirmYes; public string ConfirmText { get; private set; }
        DateTime holdUntil = DateTime.MinValue;     // a move to another display can take the focus for a moment - don't hide then
        IntPtr shownFront;
        // 1.5: the preview, several windows at once, reordering pins, per-game exceptions
        public bool Preview = true;
        public Action<bool> PreviewChanged;
        public Func<List<Win>> FullList;                  // Backspace in an empty search while one app is shown: every window again
        public Func<List<Win>, string> MinimizeWindows;   // -> what happened
        public Func<List<Win>, KeyAction, string> MoveWindows;   // 1.6: several to another display -> what happened
        public Action<List<Win>> CloseMarkedWindows;      // after the question: a normal WM_CLOSE to each
        public Action<List<Win>> PinsReordered;           // the pinned windows in their new order
        public Func<Win, GameRule, string> SetGameRule;   // -> a short message
        public Func<Win, GameRule> GameRuleOf;
        public readonly Marks Marks = new Marks();
        PreviewPlace previewAt = PreviewPlace.Off; double previewW, lastWorkW, lastWorkH;
        readonly Border previewPanel = new Border { Visibility = Visibility.Collapsed, CornerRadius = new CornerRadius(16), Padding = new Thickness(14, 12, 14, 14) };
        readonly DockPanel previewDock = new DockPanel();
        readonly StackPanel previewHead = new StackPanel();
        readonly TextBlock previewTitle = new TextBlock { FontSize = 14, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis };
        readonly TextBlock previewSub = new TextBlock { FontSize = 11.5, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 3, 0, 0) };
        readonly Border previewBox = new Border { CornerRadius = new CornerRadius(8), ClipToBounds = true };
        readonly Grid previewInner = new Grid();
        FrameworkElement previewPh;
        ThumbHost previewThumbs;
        Win previewOf, hoverWin;
        public Win PreviewWin { get { return previewOf; } }
        public PreviewPlace PreviewAt { get { return previewAt; } }
        public double PreviewWidth { get { return previewW; } }
        public string PreviewTitleText { get { return previewTitle.Text; } }
        public string PreviewSubText { get { return previewSub.Text; } }
        readonly Border markBar = new Border { Visibility = Visibility.Collapsed, CornerRadius = new CornerRadius(12), Padding = new Thickness(12, 3, 4, 3), Margin = new Thickness(Pad, 4, Pad, 10) };
        readonly TextBlock markText = new TextBlock { FontSize = 12, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center };
        readonly TextBlock markHint = new TextBlock { FontSize = 11.5, Margin = new Thickness(0, 1, 0, 0), TextTrimming = TextTrimming.CharacterEllipsis };   // 1.6
        Button mkMove;
        public string MarkHintText { get { return markHint.Text; } }
        public bool MoveAllShown { get { return mkMove.Visibility == Visibility.Visible; } }
        public bool MarkBarShown { get { return markBar.Visibility == Visibility.Visible; } }
        public string MarkBarText { get { return markText.Text; } }
        Button previewBtn;
        Win dragFrom, dragOver; Point dragStart; bool dragging;

        readonly TextBox box = new TextBox();
        readonly TextBlock placeholder = new TextBlock { Text = "Type to search windows", IsHitTestVisible = false, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(36, 0, 0, 0), FontSize = 13 };
        readonly StackPanel groupsPanel = new StackPanel();
        readonly ScrollViewer scroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Focusable = false };
        readonly DockPanel statusBar = new DockPanel { LastChildFill = true, Margin = new Thickness(Pad, 8, Pad, 10) };
        readonly TextBlock countText = new TextBlock { FontSize = 11.5, VerticalAlignment = VerticalAlignment.Center };
        readonly TextBlock hintText = new TextBlock { FontSize = 11.5, Margin = new Thickness(16, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis, HorizontalAlignment = HorizontalAlignment.Right, TextAlignment = TextAlignment.Right };
        readonly Border confirmBar = new Border { Visibility = Visibility.Collapsed, CornerRadius = new CornerRadius(12), Padding = new Thickness(12, 8, 10, 8), Margin = new Thickness(Pad, 4, Pad, 10) };

        List<Win> all = new List<Win>();
        public List<Win> Shown = new List<Win>();     // display order (after search and grouping)
        readonly Dictionary<IntPtr, Tile> tiles = new Dictionary<IntPtr, Tile>();
        int sel = -1, initialSel = 0, cols = 3;
        bool cycled, hiding, confirming;
        public string Mode = "hotkey";                 // hotkey | alttab
        ThumbHost thumbs;
        public int Monitors = 1;
        public DateTime HiddenAt = DateTime.MinValue;
        public bool Showing { get { return IsVisible && !hiding; } }
        public int Selected { get { return sel; } }
        public Win SelectedWin { get { return sel >= 0 && sel < Shown.Count ? Shown[sel] : null; } }
        public bool Confirming { get { return confirming; } }
        public bool SwitchesOnRelease { get { return cycled && ReleaseToSwitch && Mode == "hotkey"; } }   // letting go of Alt switches now
        public string Text { get { return box.Text; } set { box.Text = value ?? ""; box.CaretIndex = box.Text.Length; } }

        class Tile { public Border Root, Box, Badge, Mark; public TextBlock Title, Number, AppLine; public FrameworkElement Placeholder; public Win W; public string Matched = ""; }
        // 1.5: the letters of a window's title the search matched (tests; the tile shows them in the accent colour)
        public string MatchedIn(Win w) { Tile t; return w != null && tiles.TryGetValue(w.Handle, out t) ? t.Matched : null; }
        public bool IsMarked(Win w) { return w != null && Marks.Contains(w.Handle); }
        public List<Win> Marked { get { return Marks.In(Shown); } }   // only what the search shows is ever acted on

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
                if (!Snap.On && Thumbnails && FakeThumb == null) { thumbs = new ThumbHost(h); previewThumbs = new ThumbHost(h); }   // 1.5: the preview has its own
            };

            // ---- the search line
            box.Style = Ui.St("Search"); box.FontSize = 13.5;
            box.TextChanged += (s, e) => { placeholder.Visibility = box.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed; if (!confirming) Apply(true); };
            placeholder.Foreground = Ui.Res("Muted");
            var glass = Icons.Make("magnifying-glass", 14, Ui.Res("Muted")); glass.HorizontalAlignment = HorizontalAlignment.Left; glass.Margin = new Thickness(12, 0, 0, 0); glass.IsHitTestVisible = false;
            var searchGrid = new Grid(); searchGrid.Children.Add(box); searchGrid.Children.Add(glass); searchGrid.Children.Add(placeholder);
            var gear = Ui.IconBtn("Settings", "Settings", () => { HideNow(); if (OpenSettings != null) OpenSettings(); }); gear.Margin = new Thickness(8, 0, 0, 0); gear.Focusable = false;
            var top = new DockPanel { Margin = new Thickness(Pad, Pad, Pad, 10) };
            appChip.Background = Ui.Res("PanelHi"); appChip.ToolTip = "Only this app's windows - the switcher key on its own shows all of them";
            DockPanel.SetDock(gear, Dock.Right); top.Children.Add(gear);
            previewBtn = Ui.IconBtn("Preview", "Hide the larger preview (Ctrl+E)", TogglePreview); previewBtn.Margin = new Thickness(6, 0, 0, 0); previewBtn.Focusable = false;   // 1.5
            DockPanel.SetDock(previewBtn, Dock.Right); top.Children.Add(previewBtn);
            DockPanel.SetDock(appChip, Dock.Right); top.Children.Add(appChip);   // 1.4: "Writer only" in same-app mode
            top.Children.Add(searchGrid);

            scroll.Content = groupsPanel; groupsPanel.Margin = new Thickness(Pad - Gap / 2, 0, Pad - Gap / 2, 0);
            scroll.ScrollChanged += (s, e) => PlaceThumbsSoon();

            countText.Foreground = Ui.Res("Muted"); hintText.Foreground = Ui.Res("Muted");
            DockPanel.SetDock(countText, Dock.Left); statusBar.Children.Add(countText); statusBar.Children.Add(hintText);

            // ---- 1.5: the larger preview (beside the grid on a wide display, above it on a narrower one)
            previewPanel.Background = Ui.Res("Panel");
            previewTitle.Foreground = Ui.Res("Text"); previewSub.Foreground = Ui.Res("Muted");
            previewBox.Background = Ui.Res("Bg"); previewBox.Child = previewInner;
            previewHead.Children.Add(previewTitle); previewHead.Children.Add(previewSub);
            previewPanel.Child = previewDock;
            // ---- 1.5: the bar for several marked windows (instead of the status line while any are marked)
            markBar.Background = Ui.Res("PanelHi"); markText.Foreground = Ui.Res("Text");
            var mb = new DockPanel();
            var mkClear = Ui.Ghost("Clear", "Unmark them (Esc)", ClearMarks);
            var mkClose = Ui.Ghost("Close all", "Close the marked windows (Del or Alt+Q) - asks first, games are left alone", () => AskCloseMarked());
            var mkMin = Ui.Ghost("Minimise all", "Minimise the marked windows (Ctrl+M) - games are left alone", () => MinimizeMarked());
            mkMove = Ui.Ghost("Move all", "Move the marked windows to the next display (Shift+arrows pick which way) - games are left alone", () => MoveMarked(KeyAction.Right));   // 1.6
            foreach (var b in new[] { mkClear, mkClose, mkMove, mkMin }) { b.Focusable = false; b.Margin = new Thickness(4, 0, 0, 0); b.VerticalAlignment = VerticalAlignment.Center; DockPanel.SetDock(b, Dock.Right); mb.Children.Add(b); }
            markHint.Foreground = Ui.Res("Muted");
            var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center }; words.Children.Add(markText); words.Children.Add(markHint);
            mb.Children.Add(words);
            markBar.Child = mb;

            var root = new DockPanel();
            DockPanel.SetDock(top, Dock.Top); root.Children.Add(top);
            DockPanel.SetDock(statusBar, Dock.Bottom); root.Children.Add(statusBar);
            DockPanel.SetDock(markBar, Dock.Bottom); root.Children.Add(markBar);
            DockPanel.SetDock(confirmBar, Dock.Bottom); root.Children.Add(confirmBar);
            DockPanel.SetDock(closedPanel, Dock.Bottom); root.Children.Add(closedPanel);   // 1.2: recently closed
            root.Children.Add(previewPanel);
            root.Children.Add(scroll);
            Content = root;

            PreviewKeyDown += OnKey;
            PreviewKeyUp += OnKeyUp;
            Deactivated += (s, e) => { if (!Snap.On && Mode == "hotkey" && !confirming && DateTime.UtcNow > holdUntil) HideNow(); };
            LayoutUpdated += (s, e) => PlaceThumbsSoon();
        }

        // ================================================================ filling
        // the list (MRU order), which one starts selected, how it was opened
        public void Fill(List<Win> list, int select, string mode) { FillCore(list, select, mode, null); }
        // 1.4: only the windows of one app (Alt+Shift+`), most recently used first
        public void FillSameApp(SameAppPlan plan, string mode)
        {
            if (plan == null) { Fill(null, 0, mode); return; }
            FillCore(plan.Windows, plan.Start, mode, plan);
            cycled = ReleaseToSwitch && mode == "hotkey";   // like Cmd+` on a Mac: one tap, let go of Alt, and you are in the app's previous window
        }
        void FillCore(List<Win> list, int select, string mode, SameAppPlan same)
        {
            all = list == null ? new List<Win>() : list.ToList(); Mode = mode; cycled = false; confirming = false; confirmYes = null; ConfirmText = null; confirmBar.Visibility = Visibility.Collapsed; statusBar.Visibility = Visibility.Visible;
            Marks.Clear(); markBar.Visibility = Visibility.Collapsed; hoverWin = null; previewOf = null; EndDrag();   // 1.5
            tiles.Clear(); groupsPanel.Children.Clear();
            SetSameApp(same);
            initialSel = all.Count == 0 ? -1 : Math.Max(0, Math.Min(select, all.Count - 1));
            box.Text = "";   // runs Apply
            Apply(false);
        }
        void SetSameApp(SameAppPlan same)
        {
            SameAppName = same == null ? null : (string.IsNullOrEmpty(same.App) ? "This app" : same.App);
            if (same == null) { appChip.Visibility = Visibility.Collapsed; placeholder.Text = Mode == "alttab" ? "Let go of Alt to switch - the hotkey opens the searchable switcher" : "Type to search windows"; return; }
            var sp = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            var ai = same.Front != null && IconOf != null ? IconOf(same.Front) : null;
            FrameworkElement ic = ai != null ? (FrameworkElement)new Image { Source = ai, Width = 16, Height = 16 } : Icons.Make("window-restore", 13, Ui.Res("Muted"));
            ic.Margin = new Thickness(0, 0, 8, 0); ic.VerticalAlignment = VerticalAlignment.Center; RenderOptions.SetBitmapScalingMode(ic, BitmapScalingMode.HighQuality);
            sp.Children.Add(ic);
            sp.Children.Add(new TextBlock { Text = Short(SameAppName, 24), FontSize = 12.5, FontWeight = FontWeights.SemiBold, Foreground = Ui.Res("Text"), VerticalAlignment = VerticalAlignment.Center });
            sp.Children.Add(new TextBlock { Text = "  only", FontSize = 12, Foreground = Ui.Res("Muted"), VerticalAlignment = VerticalAlignment.Center });
            appChip.Child = sp; appChip.Visibility = Visibility.Visible;
            placeholder.Text = "Search " + Short(SameAppName, 24) + "'s windows";
        }
        // 1.4: the switcher key on its own while one app is shown: all windows again, the same window still selected
        public void Widen(List<Win> list)
        {
            if (SameAppName == null) return;
            var keep = SelectedWin; bool wasCycled = cycled;
            all = list == null ? new List<Win>() : list.ToList();
            SetSameApp(null);
            int at = keep == null ? -1 : all.FindIndex(w => w.Handle == keep.Handle);
            initialSel = at >= 0 ? at : (all.Count == 0 ? -1 : 0);
            if (box.Text.Length > 0) box.Text = ""; else Apply(false);   // clearing the text runs Apply
            if (at >= 0) { int i = Shown.FindIndex(w => w.Handle == keep.Handle); if (i >= 0) { sel = i; Highlight(); } }
            cycled = wasCycled;
            if (IsVisible && !hiding) ShowOn(shownFront, Mode == "hotkey");   // the list is bigger: size and centre again
        }
        // sizes for a list of n windows on a work area of w x h (DIPs)
        public void SizeFor(double workW, double workH)
        {
            lastWorkW = workW; lastWorkH = workH;
            int n = Math.Max(1, all.Count);
            double tw = Thumbnails ? TileW : 560;
            // 1.5: the preview beside the grid takes a quarter of a wide display; on a narrower one it sits above the grid
            previewAt = PreviewMath.Place(Preview, Thumbnails, workW);
            previewW = previewAt == PreviewPlace.Beside ? PreviewMath.Width(workW) : 0;
            double side = previewAt == PreviewPlace.Beside ? previewW + Pad : 0;
            int maxCols = Thumbnails ? Math.Max(1, (int)((workW * 0.9 - 2 * Pad - side) / (tw + Gap))) : 1;
            int rows = (int)Math.Ceiling(n / (double)maxCols);
            cols = Thumbnails ? Math.Max(Math.Min(3, maxCols), (int)Math.Ceiling(n / (double)rows)) : 1;
            Width = Math.Min(workW * 0.94, cols * (tw + Gap) + 2 * Pad - Gap + 2 + 2 + side);
            double th = Thumbnails ? TileH : RowH;
            int groupRows = 0, groups = 1; bool headers = false;
            double appH = -1;
            if (GroupByApp && SameAppName == null)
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
            else if (GroupByMonitor && SameAppName == null) { var g = all.GroupBy(x => x.Monitor).ToList(); groups = g.Count; groupRows = g.Sum(x => (int)Math.Ceiling(x.Count() / (double)cols)); headers = true; }
            else groupRows = (int)Math.Ceiling(n / (double)cols);
            double listH = appH >= 0 ? appH : groupRows * (th + Gap) + (headers ? groups * 28 : 0);
            double chrome = Pad + 34 + 10 + 40 + (previewAt == PreviewPlace.Above ? PreviewMath.AboveHeight + 8 : 0);
            scroll.MaxHeight = Math.Max(th + Gap, Math.Min(listH, workH * 0.86 - chrome));
            if (listH > scroll.MaxHeight + 0.5) Width = Math.Min(workW * 0.94, Width + 10);   // 1.5: room for the scroll bar, so the columns don't wrap
            // beside: the picture is never much taller than the grid next to it (one row of windows = a smaller preview)
            LayoutPreview(Math.Min(PreviewMath.BoxHeight(previewW), Math.Max(170, Math.Min(listH, scroll.MaxHeight) - 62)));
            UpdatePreview(true);
            Height = double.NaN;
        }
        // 1.5: where the preview goes and how big it is
        void LayoutPreview(double boxH)
        {
            previewDock.Children.Clear();
            previewThumbsHide();
            previewBtn.Visibility = Thumbnails ? Visibility.Visible : Visibility.Collapsed;
            previewBtn.ToolTip = Preview ? "Hide the larger preview (Ctrl+E)" : "Show a larger preview of the selected window (Ctrl+E)";
            previewBtn.Opacity = Preview ? 1 : 0.55;
            if (previewAt == PreviewPlace.Off) { previewPanel.Visibility = Visibility.Collapsed; return; }
            previewPanel.Visibility = Visibility.Visible;
            if (previewAt == PreviewPlace.Beside)
            {
                DockPanel.SetDock(previewPanel, Dock.Right);
                previewPanel.Width = previewW; previewPanel.Margin = new Thickness(0, Gap / 2, Pad, Gap / 2);
                previewHead.VerticalAlignment = VerticalAlignment.Top; previewHead.Margin = new Thickness(0);
                previewBox.Width = double.NaN; previewBox.Height = boxH; previewBox.Margin = new Thickness(0, 12, 0, 0); previewBox.VerticalAlignment = VerticalAlignment.Top;
                DockPanel.SetDock(previewHead, Dock.Top); previewDock.Children.Add(previewHead); previewDock.Children.Add(previewBox);
            }
            else
            {
                DockPanel.SetDock(previewPanel, Dock.Top);
                double h = PreviewMath.AboveHeight - 26;
                previewPanel.Width = double.NaN; previewPanel.Margin = new Thickness(Pad, 0, Pad, 8);
                previewBox.Height = h; previewBox.Width = Math.Round(h * 1.6); previewBox.Margin = new Thickness(0, 0, 16, 0); previewBox.VerticalAlignment = VerticalAlignment.Center;
                previewHead.VerticalAlignment = VerticalAlignment.Center;
                DockPanel.SetDock(previewBox, Dock.Left); previewDock.Children.Add(previewBox); previewDock.Children.Add(previewHead);
            }
        }
        void previewThumbsHide() { if (previewThumbs != null) previewThumbs.HideAllBut(new IntPtr[0]); }
        // the window the preview shows: the one under the mouse, else the selected one
        void UpdatePreview(bool force)
        {
            if (previewAt == PreviewPlace.Off) { previewOf = null; return; }
            var w = hoverWin != null && Shown.Contains(hoverWin) ? hoverWin : SelectedWin;
            if (!force && w == previewOf) { PlaceThumbsSoon(); return; }
            previewOf = w; previewInner.Children.Clear(); previewPh = null;
            if (w == null)
            {
                previewTitle.Text = all.Count == 0 ? "Nothing to preview" : "No window selected";
                previewSub.Text = all.Count == 0 ? "No other windows are open." : "Type less, or press Esc to clear the search.";
                previewThumbsHide(); return;
            }
            previewTitle.Text = w.Title; previewTitle.ToolTip = w.Title;
            previewSub.Text = PreviewLine(w);
            var ph = new StackPanel { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
            var icon = IconOf == null ? null : IconOf(w);
            FrameworkElement big = icon != null ? (FrameworkElement)new Image { Source = icon, Width = 48, Height = 48 } : Icons.Make("window-maximize", 40, Ui.Res("Muted"));
            big.HorizontalAlignment = HorizontalAlignment.Center; RenderOptions.SetBitmapScalingMode(big, BitmapScalingMode.HighQuality); ph.Children.Add(big);
            var why = w.Minimized ? "Minimized - no live picture" : w.OtherDesktop ? "On another desktop - no live picture" : "";
            if (why.Length > 0) ph.Children.Add(new TextBlock { Text = why, FontSize = 11.5, Foreground = Ui.Res("Muted"), Margin = new Thickness(0, 8, 0, 0), HorizontalAlignment = HorizontalAlignment.Center });
            previewInner.Children.Add(ph); previewPh = ph;
            if (FakeThumb != null && !w.Minimized && !w.OtherDesktop)
            {
                var img = new Image { Source = FakeThumb(w), Stretch = Stretch.Uniform, Margin = new Thickness(6) };
                RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
                previewInner.Children.Add(img); ph.Visibility = Visibility.Hidden;
            }
            if (previewThumbs != null) previewThumbs.HideAllBut(new[] { w.Handle });
            PlaceThumbsSoon();
        }
        string PreviewLine(Win w)
        {
            var parts = new List<string>();
            if (!string.IsNullOrEmpty(w.AppName) && w.AppName != w.Title) parts.Add(w.AppName);
            if (Monitors > 1) parts.Add(Grouping.MonitorName(w.Monitor, Monitors));
            if (w.Minimized) parts.Add("minimized");
            if (w.OtherDesktop) parts.Add("another desktop");
            if (w.Pinned) parts.Add("pinned");
            if (w.IsGame) parts.Add("a game");
            return string.Join("  ·  ", parts);
        }
        // Ctrl+E / the button: the preview on or off (remembered); the popup is sized again
        public void TogglePreview()
        {
            Preview = !Preview;
            if (PreviewChanged != null) PreviewChanged(Preview);
            if (IsVisible && !hiding) ShowOn(shownFront, Mode == "hotkey");
            else if (lastWorkW > 0) SizeFor(lastWorkW, lastWorkH);
        }
        public int Columns { get { return cols; } }

        // search / regroup; keepSel = after typing (the best match is selected), otherwise the initial one
        void Apply(bool typed)
        {
            var q = box.Text ?? "";
            var filtered = Fuzzy.Filter(all, q);
            bool byApp = GroupByApp && SameAppName == null;   // 1.4: one app on its own is never grouped
            var groups = byApp ? Grouping.ByApp(filtered) : Grouping.By(filtered, GroupByMonitor && Monitors > 1 && SameAppName == null, MonitorName);   // 1.2: by app
            Shown = groups.SelectMany(g => g.Items).ToList();
            Marks.Prune(new HashSet<IntPtr>(all.Select(w => w.Handle)));   // 1.5: marks outside the search stay (until the search is cleared)
            groupsPanel.Children.Clear();
            int number = 0;
            // 1.2: by app, the groups sit side by side (an app with one window doesn't take a whole row); otherwise one row each
            WrapPanel clusters = null;
            if (byApp) { clusters = new WrapPanel { Orientation = Orientation.Horizontal }; groupsPanel.Children.Add(clusters); }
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
                    head.Children.Add(new TextBlock { Text = g.Name + "  ·  " + g.Items.Count + (g.Items.Count == 1 ? " window" : " windows"), FontSize = 11.5, FontWeight = FontWeights.SemiBold, Foreground = Ui.Res("Muted"), VerticalAlignment = VerticalAlignment.Center });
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
            hintText.Text = HintLine();
            hintText.ToolTip = Mode == "alttab" ? null : "Enter switch  ·  Del or Alt+Q close  ·  Shift+Del close all of the app" + (Monitors > 1 ? "  ·  Shift+arrows move to another display" : "") + "\nCtrl+P pin  ·  Ctrl+Shift+arrows (or drag) reorder pins  ·  Ctrl+H hide app  ·  Ctrl+G group by app  ·  Ctrl+1..9 switch to that one"
                + "\nCtrl+click / Shift+click / Ctrl+Space select several, then Del / Ctrl+M" + (Monitors > 1 ? " / Shift+arrows" : "") + " act on all of them  ·  Ctrl+Shift+Space all of the app  ·  Ctrl+A all\nCtrl+M minimise  ·  Ctrl+E preview  ·  Esc clears the search, then closes";
            FillClosed(q);
            UpdateMarkBar();
            if (thumbs != null) thumbs.HideAllBut(new HashSet<IntPtr>(Shown.Select(w => w.Handle)));
            UpdatePreview(true);
            PlaceThumbsSoon();
        }
        // ---- 1.2: recently closed - the newest few (or the ones matching the search) under the list; a click starts the app again
        void FillClosed(string q)
        {
            closedPanel.Children.Clear();
            var log = ClosedList == null ? null : ClosedList();
            ClosedShown = log == null || Mode == "alttab" || SameAppName != null ? new List<ClosedWin>() : log.Find(q, MaxClosedShown);   // 1.4: not in same-app mode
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
                var row = new Border { CornerRadius = new CornerRadius(12), Padding = new Thickness(8, 4, 4, 4), Background = Brushes.Transparent, Cursor = Cursors.Hand, ToolTip = "Start " + (c.AppName.Length > 0 ? c.AppName : "the app") + " again (Ctrl+Shift+T for the newest) - the window's contents can't come back" };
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
        public string HintLine()
        {
            if (Mode == "alttab") return "Tab / arrows move  ·  let go of Alt to switch  ·  Del closes  ·  Esc";
            // the compact list is narrow: a shorter line (the full one is the tooltip)
            if (SameAppName != null)
                return KeyText(SameAppKey, "Alt+Shift+`") + " next  ·  " + KeyText(CycleKey, "Alt+`") + " all windows  ·  " + (Thumbnails ? "Enter switch  ·  " : "") + "Shift+Del close all  ·  Esc";
            if (!Thumbnails) return "Enter switch  ·  Del close  ·  Shift+Del close app  ·  Ctrl+H hide app  ·  Esc";
            return "Enter switch  ·  Del close  ·  Shift+Del close app  ·  Ctrl+P pin  ·  Ctrl+H hide app  ·  Ctrl+G group by app  ·  Esc";
        }
        static string KeyText(Hotkey k, string fallback) { var s = k.IsNone ? "" : k.ToString(); return s.Length > 0 ? s : fallback; }
        static string Short(string s, int max) { s = s ?? ""; return s.Length > max ? s.Substring(0, max - 1) + "…" : s; }
        string CountLine(int matching)
        {
            if (SameAppName != null)
            {
                var app = Short(SameAppName, 30);
                return all.Count == matching ? all.Count + " " + app + (all.Count == 1 ? " window" : " windows") : matching + " of " + all.Count + " " + app + " windows";
            }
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
                // 1.5: a check in the accent colour on a marked window
                t.Mark = new Border { Width = 16, Height = 16, CornerRadius = new CornerRadius(8), Background = Accent.FillBrush, Margin = new Thickness(0, 0, 7, 0), VerticalAlignment = VerticalAlignment.Center, Visibility = Visibility.Collapsed, Child = Icons.Make("check", 9, Accent.FillTextBrush), ToolTip = "Selected - Del closes, Ctrl+M minimises the selected windows" };
                DockPanel.SetDock(t.Mark, Dock.Left); head.Children.Add(t.Mark);
                DockPanel.SetDock(iconEl, Dock.Left); head.Children.Add(iconEl);
                DockPanel.SetDock(t.Badge, Dock.Right); head.Children.Add(t.Badge);
                if (w.Pinned) { var pn = Icons.Make("thumbtack", 12, Ui.Res("Muted")); pn.Margin = new Thickness(6, 0, 0, 0); pn.VerticalAlignment = VerticalAlignment.Center; ((FrameworkElement)pn).ToolTip = "Pinned to the top (Ctrl+P unpins)"; DockPanel.SetDock(pn, Dock.Right); head.Children.Add(pn); }   // 1.2
                if (w.IsGame) { var gp = Icons.Make("gamepad", 13, Ui.Res("Muted")); gp.Margin = new Thickness(6, 0, 0, 0); gp.VerticalAlignment = VerticalAlignment.Center; ((FrameworkElement)gp).ToolTip = "A game - Delete asks before closing it"; DockPanel.SetDock(gp, Dock.Right); head.Children.Add(gp); }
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
                    t.Root = new Border { Width = TileW, Height = TileH, Margin = new Thickness(Gap / 2), Padding = new Thickness(8, 7, 8, 8), CornerRadius = new CornerRadius(16), BorderThickness = new Thickness(2), Child = dock, Cursor = Cursors.Hand };
                }
                else
                {
                    // the compact list: icon, title, app name
                    var app = new TextBlock { Text = string.IsNullOrEmpty(w.AppName) || w.AppName == w.Title ? (w.Minimized ? "Minimized" : "") : w.AppName + (w.Minimized ? "  ·  minimized" : ""), FontSize = 11, Foreground = Ui.Res("Muted"), TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(24, 0, 0, 0) };
                    t.AppLine = app;
                    var stack = new StackPanel { VerticalAlignment = VerticalAlignment.Center }; stack.Children.Add(head); if (app.Text.Length > 0) stack.Children.Add(app);
                    head.Height = 20;
                    t.Root = new Border { Width = 560, Height = RowH, Margin = new Thickness(Gap / 2, 2, Gap / 2, 2), Padding = new Thickness(10, 3, 10, 3), CornerRadius = new CornerRadius(12), BorderThickness = new Thickness(2), Child = stack, Cursor = Cursors.Hand };
                }
                var tt = t;
                // 1.5: Ctrl+click marks one more, Shift+click a range; a pinned window can be dragged onto another pinned one
                t.Root.MouseLeftButtonDown += (s, e) =>
                {
                    if (!tt.W.Pinned || Keyboard.Modifiers != ModifierKeys.None || confirming || PinsReordered == null) return;
                    dragFrom = tt.W; dragStart = e.GetPosition(this); dragging = false; tt.Root.CaptureMouse();
                };
                t.Root.MouseMove += (s, e) =>
                {
                    if (dragFrom != tt.W || e.LeftButton != MouseButtonState.Pressed) return;
                    var pt = e.GetPosition(this);
                    if (!dragging && (Math.Abs(pt.X - dragStart.X) > 6 || Math.Abs(pt.Y - dragStart.Y) > 6)) dragging = true;
                    if (dragging) { var over = PinnedTileAt(pt); if (over != dragOver) { dragOver = over; Highlight(); } }
                };
                t.Root.LostMouseCapture += (s, e) => { if (dragFrom == tt.W && !dragging) dragFrom = null; };
                t.Root.MouseLeftButtonUp += (s, e) =>
                {
                    e.Handled = true;
                    if (dragFrom != null)
                    {
                        var from = dragFrom; var onto = dragOver; bool was = dragging;
                        EndDrag();
                        if (was) { if (onto != null && onto != from) DropPinned(from, onto); else Highlight(); return; }
                    }
                    var mods = Keyboard.Modifiers;
                    if ((mods & ModifierKeys.Control) != 0) { ToggleMark(tt.W); return; }
                    if ((mods & ModifierKeys.Shift) != 0) { MarkRange(tt.W); return; }
                    Pick(tt.W);
                };
                t.Root.MouseDown += (s, e) => { if (e.ChangedButton == MouseButton.Middle) { e.Handled = true; AskClose(tt.W); } };
                // 1.2: right-click - pin / unpin, close
                t.Root.MouseRightButtonUp += (s, e) =>
                {
                    e.Handled = true; int at = Shown.IndexOf(tt.W); if (at >= 0) { sel = at; Highlight(); }
                    var m = new ContextMenu { PlacementTarget = tt.Root };
                    var pin = new MenuItem { Header = tt.W.Pinned ? "Unpin" : "Pin to the top", InputGestureText = "Ctrl+P" }; pin.Click += (o, a) => PinWin(tt.W); m.Items.Add(pin);
                    if (HideApp != null) { var hd = new MenuItem { Header = "Hide this app", InputGestureText = "Ctrl+H" }; hd.Click += (o, a) => HideWin(tt.W); m.Items.Add(hd); }   // 1.3
                    var cl = new MenuItem { Header = "Close", InputGestureText = "Del" }; cl.Click += (o, a) => AskClose(tt.W); m.Items.Add(cl);
                    // 1.4: close all of the app (never offered for games or Hallow apps) and move to the next display
                    var plan = CloseAll.Plan(all, tt.W, IsGame);
                    if (plan.Refused == null) { var ca = new MenuItem { Header = plan.Windows.Count == 1 ? "Close all of " + Short(plan.App, 28) : "Close all " + plan.Windows.Count + " " + Short(plan.App, 28) + " windows", InputGestureText = "Shift+Del" }; ca.Click += (o, a) => AskCloseApp(tt.W); m.Items.Add(ca); }
                    if (Monitors > 1 && MoveToDisplay != null && !(tt.W.IsGame || (IsGame != null && IsGame(tt.W)))) { var mv = new MenuItem { Header = "Move to the next display", InputGestureText = "Shift+→" }; mv.Click += (o, a) => MoveWin(tt.W, KeyAction.Right); m.Items.Add(mv); }
                    // 1.5: select several; reorder a pin; always / never a game (by exe name)
                    m.Items.Add(new Separator());
                    foreach (var mi in MarkMenu(tt.W)) m.Items.Add(mi);   // 1.6: and what can be done with the marked ones
                    if (tt.W.Pinned && PinsReordered != null)
                    {
                        var up = new MenuItem { Header = "Move pin earlier", InputGestureText = "Ctrl+Shift+←" }; up.Click += (o, a) => MovePinned(tt.W, -1); m.Items.Add(up);
                        var dn = new MenuItem { Header = "Move pin later", InputGestureText = "Ctrl+Shift+→" }; dn.Click += (o, a) => MovePinned(tt.W, 1); m.Items.Add(dn);
                    }
                    if (SetGameRule != null && GameRuleOf != null && AppIds.Of(tt.W) != null)
                    {
                        var rule = GameRuleOf(tt.W);
                        m.Items.Add(new Separator());
                        var ag = new MenuItem { Header = "Always treat as a game", IsCheckable = true, IsChecked = rule == GameRule.Always, ToolTip = "Alt+Tab is left to Windows over it, and closing it asks first" };
                        ag.Click += (o, a) => ChangeGameRule(tt.W, rule == GameRule.Always ? GameRule.Auto : GameRule.Always); m.Items.Add(ag);
                        var ng = new MenuItem { Header = "Never treat as a game", IsCheckable = true, IsChecked = rule == GameRule.Never, ToolTip = "Hallow Switch's Alt+Tab works over it, even full screen" };
                        ng.Click += (o, a) => ChangeGameRule(tt.W, rule == GameRule.Never ? GameRule.Auto : GameRule.Never); m.Items.Add(ng);
                    }
                    m.IsOpen = true;
                };
                t.Root.MouseEnter += (s, e) => { if (tt.Root.BorderBrush != Accent.Brush && !IsMarked(tt.W)) tt.Root.Background = Ui.Res("PanelHi"); if (IsMouseOver && Mouse.LeftButton != MouseButtonState.Pressed) { hoverWin = tt.W; UpdatePreview(false); } };   // 1.5: the preview follows the mouse
                t.Root.MouseLeave += (s, e) => { if (hoverWin == tt.W) hoverWin = null; Highlight(); };
                tiles[w.Handle] = t;
            }
            t.Matched = ShowMatch(t.Title, w.Title, box.Text);   // 1.5: the letters the search matched, in the accent colour
            if (t.AppLine != null && t.AppLine.Text.Length > 0 && !string.IsNullOrEmpty(w.AppName) && t.AppLine.Text.StartsWith(w.AppName, StringComparison.Ordinal))
                ShowMatch(t.AppLine, t.AppLine.Text, Fuzzy.Positions(box.Text, w.Title).Count == 0 ? box.Text : "", w.AppName.Length);   // the compact list: the app name when the title didn't match
            t.Number.Text = index < 9 ? (index + 1).ToString(CultureInfo.InvariantCulture) : "";
            t.Badge.Visibility = index < 9 ? Visibility.Visible : Visibility.Collapsed;
            var parent = t.Root.Parent as Panel; if (parent != null) parent.Children.Remove(t.Root);
            return t;
        }

        void Highlight()
        {
            // 1.5: marked windows get a soft accent tint (and a check); the one being dragged over gets the accent outline
            var ac = Accent.Color;
            var markBg = new SolidColorBrush(Color.FromArgb((byte)(Look.IsLight ? 34 : 44), ac.R, ac.G, ac.B));
            var markLine = new SolidColorBrush(Color.FromArgb((byte)(Look.IsLight ? 110 : 120), ac.R, ac.G, ac.B));
            for (int i = 0; i < Shown.Count; i++)
            {
                Tile t; if (!tiles.TryGetValue(Shown[i].Handle, out t)) continue;
                bool on = i == sel, marked = Marks.Contains(Shown[i].Handle), over = dragging && Shown[i] == dragOver && dragOver != dragFrom;
                t.Root.BorderBrush = on || over ? Accent.Brush : marked ? markLine : Brushes.Transparent;
                t.Root.Background = marked ? markBg : on || over ? Ui.Res("PanelHi") : Ui.Res("Panel");
                t.Root.Opacity = dragging && Shown[i] == dragFrom ? 0.55 : 1;
                if (t.Mark != null) t.Mark.Visibility = marked ? Visibility.Visible : Visibility.Collapsed;
            }
            var s = SelectedWin; Tile st;
            if (s != null && tiles.TryGetValue(s.Handle, out st) && IsLoaded) { try { st.Root.BringIntoView(); } catch { } }
            UpdatePreview(false);
        }
        // 1.5: the matched letters in the accent colour (semibold); -> the matched letters (tests)
        static string ShowMatch(TextBlock tb, string text, string q) { return ShowMatch(tb, text, q, int.MaxValue); }
        static string ShowMatch(TextBlock tb, string text, string q, int limit)
        {
            text = text ?? "";
            var pos = new HashSet<int>(Fuzzy.Positions(q, text).Where(i => i < limit));
            tb.Inlines.Clear();
            if (pos.Count == 0) { tb.Text = text; return ""; }
            var matched = new System.Text.StringBuilder();
            int k = 0;
            while (k < text.Length)
            {
                bool on = pos.Contains(k); int j = k;
                while (j < text.Length && pos.Contains(j) == on) j++;
                var run = new System.Windows.Documents.Run(text.Substring(k, j - k));
                if (on) { run.FontWeight = FontWeights.SemiBold; run.Foreground = Accent.Brush; matched.Append(run.Text); }
                tb.Inlines.Add(run); k = j;
            }
            return matched.ToString();
        }

        // ================================================================ 1.5: several windows at once
        public bool ToggleMark(Win w)
        {
            if (w == null || confirming) return false;
            bool on = Marks.Toggle(w.Handle);
            int i = Shown.IndexOf(w); if (i >= 0) sel = i;
            Highlight(); UpdateMarkBar();
            return on;
        }
        // Shift+click: from the last one marked (else the selected one) to this one
        public int MarkRange(Win w)
        {
            if (w == null || confirming) return 0;
            if (Marks.Anchor == IntPtr.Zero && SelectedWin != null) Marks.Anchor = SelectedWin.Handle;
            int n = Marks.Range(Shown, w.Handle);
            int i = Shown.IndexOf(w); if (i >= 0) sel = i;
            Highlight(); UpdateMarkBar();
            return n;
        }
        public void MarkAll() { if (confirming) return; foreach (var w in Shown) Marks.Add(w.Handle); Highlight(); UpdateMarkBar(); }
        public void ClearMarks() { Marks.Clear(); Highlight(); UpdateMarkBar(); }
        void UpdateMarkBar()
        {
            int n = confirming ? 0 : Marked.Count;
            markBar.Visibility = n > 0 ? Visibility.Visible : Visibility.Collapsed;
            if (!confirming) statusBar.Visibility = n > 0 ? Visibility.Collapsed : Visibility.Visible;
            int hidden = Marks.Count - n;
            mkMove.Visibility = Monitors > 1 && MoveWindows != null ? Visibility.Visible : Visibility.Collapsed;
            markHint.Text = MarkHint();
            markText.Text = (n == 1 ? "1 window selected" : n + " windows selected") + (hidden > 0 ? "  ·  " + hidden + " more outside the search" : "");
        }
        // 1.6: what the keys do with the marked windows (the compact list is narrow: the buttons say the rest)
        public string MarkHint()
        {
            bool move = Monitors > 1 && MoveWindows != null;
            if (!Thumbnails && move) return "Shift+arrows pick the display";
            return "Del close  ·  Ctrl+M minimise" + (move ? "  ·  Shift+arrows move" : "") + (Thumbnails ? "  ·  Esc unmark" : "");
        }
        // 1.6: every shown window of w's app marked; all of them marked already = unmarked again. -> how many are marked now
        public int MarkApp(Win w)
        {
            if (w == null || confirming) return 0;
            var app = AppMarks.Of(Shown, w);
            bool off = app.All(x => Marks.Contains(x.Handle));
            foreach (var x in app) if (off) Marks.Toggle(x.Handle); else Marks.Add(x.Handle);
            Marks.Anchor = w.Handle;
            int i = Shown.IndexOf(w); if (i >= 0) sel = i;
            Highlight(); UpdateMarkBar();
            return off ? 0 : app.Count;
        }
        // 1.6: the right-click menu's part about marking, and what can be done with the marked windows
        public List<MenuItem> MarkMenu(Win w)
        {
            var r = new List<MenuItem>();
            Action<string, string, Action> add = (text, keys, act) => { var mi = new MenuItem { Header = text, InputGestureText = keys }; mi.Click += (o, a) => act(); r.Add(mi); };
            add(IsMarked(w) ? "Unselect" : "Select (to close, minimise" + (Monitors > 1 ? " or move" : "") + " several)", "Ctrl+click", () => ToggleMark(w));
            var app = AppMarks.Of(Shown, w);
            if (app.Count > 1) add((app.All(IsMarked) ? "Unselect" : "Select") + " all " + app.Count + " " + Short(SameApp.Label(w), 28) + " windows", "Ctrl+Shift+Space", () => MarkApp(w));
            var marked = Marked; if (marked.Count == 0) return r;
            var them = marked.Count == 1 ? "the selected window" : "the " + marked.Count + " selected";
            bool any = Batch.Plan(marked, IsGame).Windows.Count > 0;   // only games: just the one-window close, which asks
            if (any || marked.Count == 1) add("Close " + them, "Del", () => AskCloseMarked());
            if (any) add("Minimise " + them, "Ctrl+M", () => MinimizeMarked());
            if (any && Monitors > 1 && MoveWindows != null) add("Move " + them + " to the next display", "Shift+\u2192", () => MoveMarked(KeyAction.Right));
            return r;
        }
        // Del / Alt+Q with windows marked: one question for all of them (games are left out), then a normal WM_CLOSE to each
        public string AskCloseMarked()
        {
            var marked = Marked;
            if (confirming) return null;
            if (marked.Count == 0) { AskClose(SelectedWin); return null; }
            if (marked.Count == 1) { var only = marked[0]; Marks.Clear(); UpdateMarkBar(); AskClose(only); return null; }
            var plan = Batch.Plan(marked, IsGame);
            if (plan.Windows.Count == 0)
            {
                var m = "Games are never closed together - Delete closes one (and asks first).";
                LastNote = m; if (Note != null) Note(m); return m;
            }
            var targets = plan.Windows.ToList();
            ShowConfirm(Batch.CloseQuestion(plan), "Close " + targets.Count, () => DoCloseMarked(targets));
            return null;
        }
        void DoCloseMarked(List<Win> targets)
        {
            if (CloseMarkedWindows != null) CloseMarkedWindows(targets);
            else if (CloseWindow != null) foreach (var w in targets) CloseWindow(w);
            Marks.Clear();
            RemoveGone(targets);
        }
        // Ctrl+M: the marked windows (or the selected one) minimised - the switcher stays open, they show as minimized
        public string MinimizeMarked()
        {
            if (confirming) return null;
            var list = Marked;
            if (list.Count == 0 && SelectedWin != null) list = new List<Win> { SelectedWin };
            if (list.Count == 0 || MinimizeWindows == null) return null;
            holdUntil = DateTime.UtcNow.AddMilliseconds(700);   // minimising can hand the focus around for a moment
            var msg = MinimizeWindows(list);
            LastNote = msg; if (msg != null && Said != null) Said(msg);
            foreach (var w in list) { if (thumbs != null) thumbs.Hide(w.Handle); tiles.Remove(w.Handle); }   // their tiles say "Minimized" now
            var keep = SelectedWin; Marks.Clear();
            Apply(false);
            int i = keep == null ? -1 : Shown.IndexOf(keep); if (i >= 0) { sel = i; Highlight(); }
            return msg;
        }

        // ================================================================ 1.5: reordering pinned windows
        // the pinned windows in the order they're in now (pins are always first in the list)
        List<Win> PinnedNow() { return all.Where(w => w.Pinned).ToList(); }
        public bool DropPinned(Win from, Win onto)
        {
            if (from == null || onto == null || !from.Pinned || !onto.Pinned || PinsReordered == null) return false;
            var seq = PinnedNow();
            if (!PinOrder.Move(seq, seq.IndexOf(from), seq.IndexOf(onto))) return false;
            PinsReordered(seq); Resort(from);
            return true;
        }
        public bool MovePinned(Win w, int delta)
        {
            if (w == null || PinsReordered == null || confirming) return false;
            if (!w.Pinned) { var m = "Only pinned windows can be moved - Ctrl+P pins this one."; LastNote = m; if (Note != null) Note(m); return false; }
            var seq = PinnedNow(); int at = seq.IndexOf(w);
            if (!PinOrder.Move(seq, at, at + delta)) return false;
            PinsReordered(seq); Resort(w);
            return true;
        }
        public bool MovePinnedSelected(int delta) { return MovePinned(SelectedWin, delta); }
        void Resort(Win keep)
        {
            if (Reorder != null) all = Reorder(all);
            foreach (var w in all.Where(x => x.Pinned)) tiles.Remove(w.Handle);   // their number badges and pin marks are drawn again
            Apply(false);
            int i = Shown.IndexOf(keep); if (i >= 0) { sel = i; Highlight(); }
        }
        Win PinnedTileAt(Point p)
        {
            foreach (var kv in tiles)
            {
                var t = kv.Value; if (!t.W.Pinned || !Shown.Contains(t.W) || !t.Root.IsVisible) continue;
                try { var r = t.Root.TransformToAncestor(this).TransformBounds(new Rect(0, 0, t.Root.ActualWidth, t.Root.ActualHeight)); if (r.Contains(p)) return t.W; } catch { }
            }
            return null;
        }
        void EndDrag()
        {
            var f = dragFrom; dragFrom = null; dragOver = null; dragging = false;
            Tile t; if (f != null && tiles.TryGetValue(f.Handle, out t) && t.Root.IsMouseCaptured) t.Root.ReleaseMouseCapture();
        }

        // ================================================================ 1.5: per-game exceptions (right-click)
        public string ChangeGameRule(Win w, GameRule rule)
        {
            if (w == null || SetGameRule == null) return null;
            var msg = SetGameRule(w, rule);
            LastNote = msg; if (msg != null && Said != null) Said(msg);
            var key = AppIds.Of(w);
            foreach (var x in all) if (AppIds.Of(x) == key) { x.IsGame = false; x.IsGame = IsGame != null && IsGame(x); tiles.Remove(x.Handle); }   // the gamepad mark follows
            var keep = w; Apply(false);
            int i = Shown.IndexOf(keep); if (i >= 0) { sel = i; Highlight(); }
            return msg;
        }

        // ================================================================ moving
        public void Move(int delta)
        {
            if (Shown.Count == 0) return;
            hoverWin = null;   // 1.5: the keys take the preview back from the mouse
            sel = ((sel < 0 ? 0 : sel) + delta) % Shown.Count; if (sel < 0) sel += Shown.Count;
            Highlight();
        }
        public void MoveGrid(KeyAction a)
        {
            if (Shown.Count == 0) return;
            int c = Thumbnails ? Math.Max(1, cols) : 1; hoverWin = null;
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
        public void Select(int index) { if (index >= 0 && index < Shown.Count) { hoverWin = null; sel = index; Highlight(); } }

        public void Commit() { var w = SelectedWin; if (w == null) { HideNow(); return; } Pick(w); }
        void Pick(Win w) { if (confirming) return; HideNow(); if (Switch != null) Switch(w); }

        // Delete: a game asks first; anything else gets WM_CLOSE straight away (the app itself may still ask to save)
        public void AskClose(Win w)
        {
            if (w == null) return;
            bool game = AskForGames && IsGame != null && IsGame(w);
            if (!game) { DoClose(w); return; }
            var x = w;
            ShowConfirm("Close " + Short(w.AppName.Length > 0 ? w.AppName : w.Title) + "? It looks like a game - unsaved progress could be lost.", "Close it", () => DoClose(x));
        }
        // the question bar over the status line: Enter (or the button) = yes, Esc = keep
        void ShowConfirm(string text, string yesLabel, Action yesAction)
        {
            confirming = true; confirmYes = yesAction; ConfirmText = text;
            var sp = new DockPanel();
            var ic = Icons.Make("triangle-exclamation", 15, Pal.B("#E0A030")); ic.Margin = new Thickness(0, 0, 10, 0); ic.VerticalAlignment = VerticalAlignment.Center;
            var yes = Ui.Btn(yesLabel, "Enter", ConfirmYes); yes.Style = Ui.St("Accent"); yes.Margin = new Thickness(8, 0, 0, 0);
            var no = Ui.Btn("Keep", "Esc", EndConfirm); no.Margin = new Thickness(8, 0, 0, 0); yes.Focusable = false; no.Focusable = false;
            yes.VerticalAlignment = VerticalAlignment.Center; no.VerticalAlignment = VerticalAlignment.Center;
            DockPanel.SetDock(ic, Dock.Left); sp.Children.Add(ic);
            DockPanel.SetDock(no, Dock.Right); sp.Children.Add(no); DockPanel.SetDock(yes, Dock.Right); sp.Children.Add(yes);
            sp.Children.Add(new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center, Foreground = Ui.Res("Text"), FontSize = 12 });
            confirmBar.Child = sp; confirmBar.Background = Pal.Tint(40, "#E0A030"); confirmBar.BorderBrush = Pal.B("#E0A030"); confirmBar.BorderThickness = new Thickness(1);
            confirmBar.Visibility = Visibility.Visible; statusBar.Visibility = Visibility.Collapsed; markBar.Visibility = Visibility.Collapsed;
        }
        void ConfirmYes() { var y = confirmYes; EndConfirm(); if (y != null) y(); }
        static string Short(string s) { return Short(s, 40); }
        void EndConfirm() { confirming = false; confirmYes = null; ConfirmText = null; confirmBar.Visibility = Visibility.Collapsed; statusBar.Visibility = Visibility.Visible; UpdateMarkBar(); box.Focus(); }

        // 1.4: Shift+Delete - every window of the selected window's app, after a question. Never offered for games or Hallow's own
        // apps; each window gets the same polite WM_CLOSE as Delete (the app may still ask to save) - no process is ever ended.
        public string AskCloseSelectedApp() { return AskCloseApp(SelectedWin); }
        public string AskCloseApp(Win w)
        {
            if (w == null || confirming) return null;
            var plan = CloseAll.Plan(all, w, IsGame);
            if (plan.Refused != null) { LastNote = plan.Refused; if (Note != null) Note(plan.Refused); return plan.Refused; }
            var targets = plan.Windows.ToList();
            ShowConfirm(CloseAll.Question(plan), targets.Count == 1 ? "Close it" : "Close all " + targets.Count, () => DoCloseMany(targets));
            return null;
        }
        void DoCloseMany(List<Win> targets)
        {
            if (targets == null || targets.Count == 0) return;
            if (CloseAppWindows != null) CloseAppWindows(targets);
            else if (CloseWindow != null) foreach (var w in targets) CloseWindow(w);
            RemoveGone(targets);
        }
        // closed windows leave the list; the selection stays near the first of them
        void RemoveGone(List<Win> targets)
        {
            int at = Math.Max(0, targets.Select(w => Shown.IndexOf(w)).Where(i => i >= 0).DefaultIfEmpty(0).Min());
            foreach (var w in targets) { if (thumbs != null) thumbs.Hide(w.Handle); all.Remove(w); tiles.Remove(w.Handle); }
            initialSel = Math.Min(at, Math.Max(0, all.Count - 1));
            Apply(false);
            if (Shown.Count > 0) { sel = Math.Min(at, Shown.Count - 1); Highlight(); }
        }

        // 1.4: Shift+arrows - move the selected window to the display that way (same relative place and size; maximized stays so)
        // 1.6: with windows marked, all of them
        public string MoveSelected(KeyAction dir) { return Marked.Count > 0 && MoveWindows != null ? MoveMarked(dir) : MoveWin(SelectedWin, dir); }
        // 1.6: the marked windows, each one display that way. They stay marked, so the arrows can move them on; so does the selection.
        public string MoveMarked(KeyAction dir)
        {
            var list = Marked;
            if (list.Count == 0 || MoveWindows == null || confirming) return null;
            holdUntil = DateTime.UtcNow.AddMilliseconds(700);
            var keep = SelectedWin;
            var msg = MoveWindows(list, dir);
            holdUntil = DateTime.UtcNow.AddMilliseconds(700);   // several can take a moment
            AfterMove(msg, keep);
            return msg;
        }
        public string MoveWin(Win w, KeyAction dir)
        {
            if (w == null || MoveToDisplay == null || confirming) return null;
            holdUntil = DateTime.UtcNow.AddMilliseconds(700);   // a maximized window can take the focus for a moment
            var msg = MoveToDisplay(w, dir);
            AfterMove(msg, w);
            return msg;
        }
        // the list again (its displays changed), the same window selected, the keyboard back in the search box
        void AfterMove(string msg, Win keep)
        {
            LastNote = msg;
            Apply(false);
            int i = Shown.IndexOf(keep); if (i >= 0) { sel = i; Highlight(); }
            if (IsVisible && !hiding && Mode == "hotkey")
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    if (!IsVisible || hiding) return;
                    try { Activate(); Native.SetForegroundWindow(new WindowInteropHelper(this).Handle); } catch { }
                    box.Focus(); Keyboard.Focus(box);
                }), DispatcherPriority.Background);
        }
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
        // 1.5: with windows marked, Delete / Alt+Q / the hook's Delete close all of them (one question)
        public void CloseSelected() { if (confirming) { ConfirmYes(); return; } if (Marked.Count > 0) { AskCloseMarked(); return; } AskClose(SelectedWin); }
        public void CancelConfirm() { if (confirming) EndConfirm(); }

        // ================================================================ keys
        void OnKey(object sender, KeyEventArgs e)
        {
            var k = e.Key == Key.System ? e.SystemKey : e.Key;
            if (HandleKey(k, Keyboard.Modifiers)) e.Handled = true;
        }
        // 1.5: the keys on their own (the tests press them here; nothing real is switched or closed there)
        public bool HandleKey(Key key, ModifierKeys mods)
        {
            bool handled = false; bool ctrl = (mods & ModifierKeys.Control) != 0, shift = (mods & ModifierKeys.Shift) != 0;
            if (confirming)
            {
                if (key == Key.Enter) { handled = true; CloseSelected(); }
                else if (key == Key.Escape) { handled = true; EndConfirm(); }
                else handled = key != Key.LeftAlt && key != Key.RightAlt;
                return handled;
            }
            switch (key)
            {
                // 1.5: Esc unmarks first, then clears the search, then closes the switcher
                case Key.Escape:
                    handled = true;
                    if (dragging) { EndDrag(); Highlight(); return handled; }
                    if (Marks.Count > 0) { ClearMarks(); return handled; }
                    if (box.Text.Length > 0) { box.Text = ""; return handled; }
                    HideNow(); return handled;
                // 1.5: Backspace in an empty search while one app is shown: every window again (like taking off a filter)
                case Key.Back:
                    if (box.Text.Length == 0 && SameAppName != null && FullList != null) { handled = true; Widen(FullList()); }
                    return handled;
                case Key.Space: if (ctrl) { handled = true; if (shift) MarkApp(SelectedWin); else ToggleMark(SelectedWin); } return handled;   // 1.5: mark / unmark the selected one (1.6: + Shift: all of its app)
                case Key.A: if (ctrl && (shift || box.Text.Length == 0)) { handled = true; MarkAll(); } return handled;   // with text: Ctrl+A selects the text, as usual
                case Key.M: if (ctrl && !shift) { handled = true; MinimizeMarked(); } return handled;
                case Key.E: if (ctrl && !shift) { handled = true; TogglePreview(); } return handled;
                case Key.Q: if ((ctrl || (mods & ModifierKeys.Alt) != 0) && !shift) { handled = true; CloseSelected(); } return handled;   // Alt+Q / Ctrl+Q (plain Q types)
                case Key.Enter: handled = true; Commit(); return handled;
                case Key.Tab: handled = true; Move(shift ? -1 : 1); return handled;
                // 1.4: Shift+arrows move the selected window (1.6: or the marked ones) to another display (with one display they move along, as before)
                case Key.Left: handled = true; if (ctrl && shift) MovePinnedSelected(-1); else if (shift && !ctrl && Monitors > 1) MoveSelected(KeyAction.Left); else MoveGrid(KeyAction.Left); return handled;
                case Key.Right: handled = true; if (ctrl && shift) MovePinnedSelected(1); else if (shift && !ctrl && Monitors > 1) MoveSelected(KeyAction.Right); else MoveGrid(KeyAction.Right); return handled;
                case Key.Up: handled = true; if (ctrl && shift) MovePinnedSelected(-1); else if (shift && !ctrl && Monitors > 1) MoveSelected(KeyAction.Up); else MoveGrid(KeyAction.Up); return handled;
                case Key.Down: handled = true; if (ctrl && shift) MovePinnedSelected(1); else if (shift && !ctrl && Monitors > 1) MoveSelected(KeyAction.Down); else MoveGrid(KeyAction.Down); return handled;
                case Key.Delete:
                    if (shift && !ctrl) { if (box.SelectionLength == 0) { handled = true; AskCloseSelectedApp(); } return handled; }   // 1.4: Shift+Delete (a text selection: cut, as usual)
                    if (box.CaretIndex >= box.Text.Length) { handled = true; CloseSelected(); }   // nothing to delete in the box: close the window (1.5: or the marked ones)
                    return handled;
                case Key.W: if (ctrl) { handled = true; CloseSelected(); } return handled;
                // 1.2
                case Key.P: if (ctrl && !shift) { handled = true; PinSelected(); } return handled;
                case Key.G: if (ctrl && !shift) { handled = true; ToggleGroupByApp(); } return handled;
                case Key.H: if (ctrl && !shift) { handled = true; HideSelected(); } return handled;   // 1.3
                case Key.T: if (ctrl && shift) { handled = true; var log = ClosedList == null ? null : ClosedList(); var newest = log == null ? null : log.Items.FirstOrDefault(); if (newest != null) DoReopen(newest); } return handled;
            }
            if (ctrl && key >= Key.D1 && key <= Key.D9) { handled = true; int i = key - Key.D1; if (i < Shown.Count) Pick(Shown[i]); return handled; }
            if (ctrl && key >= Key.NumPad1 && key <= Key.NumPad9) { handled = true; int i = key - Key.NumPad1; if (i < Shown.Count) Pick(Shown[i]); return handled; }
            // Shift+<hotkey> while Alt is held: back one (the plain hotkey arrives as WM_HOTKEY)
            if (!CycleKey.IsNone && (uint)KeyInterop.VirtualKeyFromKey(key) == CycleKey.Vk && (mods & ModifierKeys.Alt) != 0) { handled = true; Cycle(shift ? -1 : 1); }
            return handled;
        }
        void OnKeyUp(object sender, KeyEventArgs e)
        {
            var key = e.Key == Key.System ? e.SystemKey : e.Key;
            if ((key == Key.LeftAlt || key == Key.RightAlt) && Mode == "hotkey" && ReleaseToSwitch && cycled && box.Text.Length == 0 && !confirming && Marks.Count == 0) { e.Handled = true; Commit(); }
        }

        // ================================================================ showing
        [DllImport("shcore.dll")] static extern int GetDpiForMonitor(IntPtr mon, int type, out uint x, out uint y);
        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint flags);
        // centred on the monitor of the window in front (else the mouse's), sized for the list
        public void ShowOn(IntPtr frontWindow, bool activate)
        {
            hiding = false; shownFront = frontWindow;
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
            if (previewThumbs != null) previewThumbs.Clear();   // 1.5
            EndDrag(); hoverWin = null;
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
            // 1.5: the preview - its own thumbnail of the same window, in the preview's box
            if (previewThumbs == null) return;
            var pw = previewOf;
            if (pw == null || previewAt == PreviewPlace.Off || pw.Minimized || pw.OtherDesktop || !previewBox.IsVisible) { previewThumbsHide(); if (previewPh != null) previewPh.Visibility = Visibility.Visible; return; }
            Rect pb;
            try { pb = Device(previewBox.TransformToAncestor(this).TransformBounds(new Rect(4, 4, Math.Max(0, previewBox.ActualWidth - 8), Math.Max(0, previewBox.ActualHeight - 8))), m); } catch { return; }
            bool pshown = previewThumbs.Place(pw.Handle, pb, pb);
            if (previewPh != null) previewPh.Visibility = pshown ? Visibility.Hidden : Visibility.Visible;
        }
        static Rect Device(Rect r, Matrix m) { return new Rect(r.X * m.M11, r.Y * m.M22, r.Width * m.M11, r.Height * m.M22); }
        public int ThumbCount { get { return thumbs == null ? 0 : thumbs.Count; } }
        protected override void OnClosed(EventArgs e) { if (thumbs != null) thumbs.Dispose(); if (previewThumbs != null) previewThumbs.Dispose(); base.OnClosed(e); }
    }
}
