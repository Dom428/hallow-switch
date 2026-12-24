// Hallow Switch - a better Alt+Tab for Windows 11: open windows with live thumbnails, type to search, most recently used first,
// grouped by monitor if you like, on Alt+` (the key under Esc). Taking over Alt+Tab itself is opt-in (Settings explains why).
// Part of the Hallow family: single instance in the tray (or in Hallow Hub's one Hallow icon), the family pipe, status.json (counts
// only), theme.json light / dark + accent, crash reports on this PC, updates from GitHub that ask first. Runs as you - no admin.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using WF = System.Windows.Forms;

[assembly: AssemblyTitle("Hallow Switch")]
[assembly: AssemblyProduct("Hallow Switch")]
[assembly: AssemblyCompany("Hallow")]
[assembly: AssemblyDescription("A better Alt+Tab: live thumbnails, type to search, most recently used first")]
[assembly: AssemblyVersion("1.6.0.0")]
[assembly: AssemblyFileVersion("1.6.0.0")]

namespace HallowSwitch
{
    public static class Program
    {
        public const string Version = "1.6";
        [STAThread]
        public static int Main(string[] args)
        {
            int ci = Array.IndexOf(args, "--cmd");
            if (ci >= 0) return Family.RunCmd(ci + 1 < args.Length ? string.Join(" ", args.Skip(ci + 1)) : "");
            try { Native.SetProcessDpiAwarenessContext(new IntPtr(-4)); } catch { }   // per-monitor v2 (the manifest says so too)
            if (args.Contains("--count-windows")) return DevTools.CountWindows();
            AppDomain.CurrentDomain.UnhandledException += (s, e) => { Crash.Write(e.ExceptionObject as Exception, "app"); Environment.Exit(1); };
            System.Threading.Tasks.TaskScheduler.UnobservedTaskException += (s, e) => { Crash.Write(e.Exception, "background task"); e.SetObserved(); };
            int si = Array.IndexOf(args, "--snap");
            if (si >= 0 && si + 1 < args.Length)
            {
                Snap.On = true; SwitchSettings.Frozen = true;
                var sa = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
                Snaps.All(sa, args[si + 1]); return 0;
            }
            var startS = SwitchSettings.Load();
            Accent.Hex = Accent.Pick(startS.UseHallowAccent);
            Look.IsLight = Look.Resolve(startS.Look, Accent.FilePath);
            var leaf = Paths.TestMode ? ".Test" + (Paths.TestDir.ToLowerInvariant().GetHashCode() & 0x7FFFFFFF) : "";
            bool created;
            var mutex = new Mutex(true, @"Local\HallowSwitch" + leaf, out created);
            var showEvent = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\HallowSwitchShow" + leaf);
            if (!created) { showEvent.Set(); return 0; }   // already running: it opens its settings
            var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown }; LoadTheme(app);
            app.DispatcherUnhandledException += (s, e) => { Crash.Write(e.Exception, "window"); e.Handled = true; Environment.Exit(1); };
            var c = new Controller(false);
            c.Start(args.Contains("--tray") || Paths.TestMode);
            new Thread(() => { while (showEvent.WaitOne()) app.Dispatcher.BeginInvoke(new Action(() => c.OpenSettings())); }) { IsBackground = true }.Start();
            app.Run();
            GC.KeepAlive(mutex);
            return 0;
        }
        public static void LoadTheme(Application app)
        {
            string xaml; using (var s = Assembly.GetExecutingAssembly().GetManifestResourceStream("HallowSwitch.Theme.xaml")) using (var r = new StreamReader(s)) xaml = r.ReadToEnd();
            xaml = xaml.Replace(";assembly=HallowSwitch\"", ";assembly=" + Assembly.GetExecutingAssembly().GetName().Name + "\"");   // the tests' exe has its own name
            using (var m = new MemoryStream(Encoding.UTF8.GetBytes(Accent.Themed(xaml))))
            {
                var d = (ResourceDictionary)XamlReader.Load(m);
                app.Resources.MergedDictionaries.Clear(); app.Resources.MergedDictionaries.Add(d);
            }
        }
        static ImageSource icon;
        public static ImageSource AppIcon()
        {
            if (icon != null) return icon;
            using (var s = Assembly.GetExecutingAssembly().GetManifestResourceStream("HallowSwitch.hallow.ico"))
            {
                if (s == null) return null;
                var d = new IconBitmapDecoder(s, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
                icon = d.Frames.OrderByDescending(f => f.PixelWidth).First(); icon.Freeze(); return icon;
            }
        }
    }

    // ---- where the windows come from: the real desktop (read only) or a made-up one
    public interface IWindowSource
    {
        List<Win> Snapshot(FilterOptions o, Dictionary<string, int> reasons);
        int MonitorCount { get; }
        bool Fake { get; }
        bool Exists(IntPtr h);   // 1.2: still open? (recently closed windows)
    }
    public class RealWindowSource : IWindowSource
    {
        public Func<Win, bool> GameCheck;
        int monitors = 1;
        public bool Fake { get { return false; } }
        public int MonitorCount { get { return monitors; } }
        public bool Exists(IntPtr h) { return Native.IsWindow(h); }
        public List<Win> Snapshot(FilterOptions o, Dictionary<string, int> reasons)
        {
            var api = new RealWinApi();
            var list = WindowFilter.Build(api, o, reasons);
            monitors = Math.Max(1, api.MonitorCount);
            foreach (var w in list) { try { AppNames.Fill(w); if (GameCheck != null) w.IsGame = GameCheck(w); } catch { } }
            return list;
        }
    }
    public class FakeWindowSource : IWindowSource
    {
        public readonly FakeWinApi Api;
        public int Monitors = 2;
        public FakeWindowSource(FakeWinApi api) { Api = api; }
        public bool Fake { get { return true; } }
        public int MonitorCount { get { return Monitors; } }
        public bool Exists(IntPtr h) { return Api.Windows.Any(w => w.H == h); }
        public List<Win> Snapshot(FilterOptions o, Dictionary<string, int> reasons)
        {
            var list = WindowFilter.Build(Api, o, reasons);
            foreach (var w in list) Api.FillNames(w);
            return list;
        }
    }

    public class Controller
    {
        public readonly SwitchSettings S;
        public readonly bool SnapMode;
        readonly bool fake;
        public readonly IWindowSource Source;
        public readonly IWindowActions Actions;
        public readonly GameWatcher Games;
        public readonly Mru Mru = new Mru();
        public readonly WindowPins Pins = new WindowPins();     // 1.2 (memory only)
        public readonly ClosedLog Closed = new ClosedLog();     // 1.2 (memory only)
        public Func<DateTime> Now = () => DateTime.Now;
        // 1.2: starting an app again (Recently closed). Test mode and --snap only write it down here - nothing is started
        public readonly List<string> Launched = new List<string>();
        public Func<string, string> Launch;
        public HookHost Hook;
        HotkeyHost hotkeys; WF.NotifyIcon tray; WF.ContextMenuStrip trayMenu;
        readonly Notice notice = new Notice();
        public SwitchPopup Popup; SettingsWindow settings;
        bool exiting, hostedByHub, checkingHost, seeded; string lastStatus;
        readonly Dispatcher ui = Dispatcher.CurrentDispatcher;
        DispatcherTimer statusSoon;
        IntPtr fgHook; Native.WinEventProc fgProc;
        // counters for status.json (never which windows)
        public int WindowCount, Switches, Closes, HookSessions, HookGamePasses, HookFallbacks;
        volatile int notifyState; volatile bool gameRunning, antiCheat, hookGaveUp;
        readonly Dictionary<int, bool> gamePid = new Dictionary<int, bool>();
        readonly object gameLock = new object();

        public Controller(bool snap) : this(snap, null, null, null) { }
        // tests hand in their own window source / actions / processes; test mode and --snap use made-up ones
        public Controller(bool snap, IWindowSource source, IWindowActions actions, IProcessSource procs)
        {
            SnapMode = snap;
            S = snap ? new SwitchSettings() : SwitchSettings.Load(); S.Fix();
            fake = snap || Paths.TestMode;
            Games = new GameWatcher(procs ?? (fake ? (IProcessSource)new FakeProcesses() : new RealProcesses()));
            if (!fake) Games.FindRoots();
            Games.Extra = () => GameRules.Keys(S.AlwaysGames).ToList();   // 1.5: "always a game" also counts as a game running
            if (source != null) Source = source;
            else if (fake) Source = new FakeWindowSource(FakeWinApi.Sample());
            else Source = new RealWindowSource { GameCheck = IsGameWindow };
            Actions = actions ?? (fake ? (IWindowActions)new RecordingActions() : new RealActions());
            Launch = fake ? (Func<string, string>)(exe => { lock (Launched) Launched.Add(exe); return null; }) : RealLaunch;
        }
        static string RealLaunch(string exe)
        {
            try
            {
                if (string.IsNullOrEmpty(exe) || !File.Exists(exe)) return "That app can't be found any more.";
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(exe) { UseShellExecute = true, WorkingDirectory = Path.GetDirectoryName(exe) });
                return null;
            }
            catch (Exception e) { return Crash.Scrub(e.Message); }
        }

        // ================================================================ start
        public void Start(bool hidden)
        {
            if (Paths.TestMode) Notice.Log = msg => { try { File.AppendAllText(Path.Combine(Paths.Dir, "notice.log"), DateTime.Now.ToString("HH:mm:ss") + " " + msg + Environment.NewLine); } catch { } };
            if (!Paths.TestMode) { SetupTray(); WatchForeground(); WatchClosed(); }
            hotkeys = new HotkeyHost(); hotkeys.Pressed += () => ui.BeginInvoke(new Action(OnHotkey)); hotkeys.PressedSameApp += () => ui.BeginInvoke(new Action(OnSameAppHotkey)); ApplyHotkey();
            Family.Serve("Switch", Command);
            var games = new DispatcherTimer { Interval = TimeSpan.FromSeconds(5) }; games.Tick += (s, e) => CheckGames(); games.Start(); CheckGames();
            var look = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) }; look.Tick += (s, e) => ApplyLook(false); look.Start();
            var quns = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) }; quns.Tick += (s, e) => { if (Hook != null && Hook.Installed) notifyState = GameWatcher.State(); }; quns.Start();
            if (!Paths.TestMode) { var host = new DispatcherTimer { Interval = TimeSpan.FromSeconds(5) }; host.Tick += (s, e) => CheckTrayHost(); host.Start(); CheckTrayHost(); }
            ApplyHook();
            WriteStatus(true);
            DateTime lastCheck;
            if (!Paths.TestMode && (!DateTime.TryParse(S.LastUpdateCheck, out lastCheck) || (DateTime.Now - lastCheck).TotalHours > 20)) CheckForUpdate(false);
            if (ShowsWindows) ui.BeginInvoke(new Action(() => { if (Popup == null && !exiting) Popup = MakePopup(); }), DispatcherPriority.ApplicationIdle);
            if (!hidden) OpenSettings();
            else if (!Paths.TestMode && !S.TrayHintShown) { S.TrayHintShown = true; S.Save(); Balloon("Hallow Switch", "Running - press " + (string.IsNullOrEmpty(HotkeyActive) ? "the tray icon" : HotkeyActive) + " to switch windows. Alt+Tab stays Windows' own unless you turn on \"Replace Alt+Tab\" in Settings."); }
            ShowCrashNotice();
        }

        // the foreground window changes (EVENT_SYSTEM_FOREGROUND, out of context - read only): the recently-used order
        void WatchForeground()
        {
            fgProc = (hook, ev, h, idObj, idChild, thread, time) => { if (idObj == 0 && h != IntPtr.Zero) { var root = Native.GetAncestor(h, 2); Mru.Touch(root == IntPtr.Zero ? h : root); } };
            fgHook = Native.SetWinEventHook(3, 3, IntPtr.Zero, fgProc, 0, 0, 0x0000 | 0x0002);   // WINEVENT_OUTOFCONTEXT | WINEVENT_SKIPOWNPROCESS
        }

        // ================================================================ games and the hook
        public void CheckGames()
        {
            List<ProcInfo> procs; try { procs = Games.RunningGames(); } catch { procs = new List<ProcInfo>(); }
            Games.Poll();
            gameRunning = Games.Current != null;
            antiCheat = !fake && S.ReplaceAltTab && AntiCheatNow();
            lock (gameLock) { gamePid.Clear(); foreach (var p in procs) gamePid[p.Pid] = true; }
            ApplyHook();
        }
        // any anti-cheat process running? (names only)
        static bool AntiCheatNow()
        {
            var procs = new List<ProcInfo>();
            foreach (var p in System.Diagnostics.Process.GetProcesses()) { try { procs.Add(new ProcInfo { Pid = p.Id, Name = p.ProcessName }); } catch { } finally { p.Dispose(); } }
            return GameGuard.AntiCheatRunning(procs);
        }
        // a game process? (by the game library folders - cached per process)
        public bool IsGameWindow(Win w)
        {
            if (w == null) return false;
            var rule = RuleOf(w);   // 1.5: the user's exceptions first
            if (rule == GameRule.Always) return true;
            if (rule == GameRule.Never) return false;
            if (w.IsGame) return true;
            lock (gameLock) { bool g; if (gamePid.TryGetValue(w.Pid, out g)) return g; }
            bool game = Games.IsGame(new ProcInfo { Pid = w.Pid, Name = (w.ProcessName ?? "").ToLowerInvariant(), Path = w.ExePath }, new HashSet<string>());
            if (!game && !fake)
            {
                // borderless full screen over its whole monitor (not the desktop)
                Native.RECT r; if (Native.GetWindowRect(w.Handle, out r)) { var m = Native.MonitorRect(w.Handle, false); game = m.Width > 0 && r.Left <= m.Left && r.Top <= m.Top && r.Right >= m.Right && r.Bottom >= m.Bottom && w.ClassName != "Progman" && w.ClassName != "WorkerW" && GameWatcher.FullscreenOn; }
            }
            lock (gameLock) gamePid[w.Pid] = game;
            return game;
        }
        // what the hook asks on Alt+Tab: is a game in front? (fast: cached facts and two window calls)
        public bool GameInFront()
        {
            var fg = Native.GetForegroundWindow();
            if (fg == IntPtr.Zero) return false;
            int pid; Native.GetWindowThreadProcessId(fg, out pid);
            var f = new GameGuard.Front { NotificationState = notifyState, OwnWindow = pid == Native.GetCurrentProcessId() };
            if (pid != 0 && (S.NeverGames.Count > 0 || S.AlwaysGames.Count > 0)) { var exe = Native.ExePath(pid); f.Rule = exe == null ? GameRule.Auto : GameRules.Of(Path.GetFileName(exe), S.NeverGames, S.AlwaysGames); }   // 1.5
            lock (gameLock) { bool g; f.GameProcess = gamePid.TryGetValue(pid, out g) && g; }
            if (!f.GameProcess && pid != 0)
            {
                bool known; lock (gameLock) known = gamePid.ContainsKey(pid);
                if (!known)
                {
                    var path = Native.ExePath(pid);
                    var g = Games.IsGame(new ProcInfo { Pid = pid, Name = path == null ? "" : Path.GetFileNameWithoutExtension(path).ToLowerInvariant(), Path = path }, new HashSet<string>());
                    lock (gameLock) gamePid[pid] = g; f.GameProcess = g;
                }
            }
            var cls = Native.Class(fg); f.Shell = cls == "Progman" || cls == "WorkerW" || cls == "Shell_TrayWnd";
            Native.RECT r; if (Native.GetWindowRect(fg, out r)) { var m = Native.MonitorRect(fg, false); f.CoversMonitor = m.Width > 0 && r.Left <= m.Left && r.Top <= m.Top && r.Right >= m.Right && r.Bottom >= m.Bottom; }
            return GameGuard.GameInFront(f);
        }
        public void ApplyHook()
        {
            bool want = GameGuard.HookWanted(S.ReplaceAltTab, Paths.TestMode || SnapMode, hookGaveUp, gameRunning, antiCheat);
            if (want && Hook == null)
            {
                var h = new HookHost();
                h.Logic.GameInFront = GameInFront;
                h.Act = (a, id) => ui.BeginInvoke(new Action(() => OnHookAction(a, id)));
                h.GaveUp = () => ui.BeginInvoke(new Action(() => { hookGaveUp = true; Hook = null; Flash("triangle-exclamation", "The switcher didn't open three times in a row, so Alt+Tab is Windows' own again until Hallow Switch restarts.", 6); WriteStatus(false); }));
                if (h.Start()) Hook = h; else { h.Stop(); }
                WriteStatus(false);
            }
            else if (!want && Hook != null) { CountHook(); Hook.Stop(); Hook = null; WriteStatus(false); }
        }
        void CountHook() { if (Hook == null) return; HookSessions += Hook.Logic.Sessions; HookGamePasses += Hook.Logic.GamePasses; HookFallbacks += Hook.Logic.Fallbacks; Hook.Logic.Sessions = Hook.Logic.GamePasses = Hook.Logic.Fallbacks = 0; }
        public void SetReplaceAltTab(bool on) { S.ReplaceAltTab = on; if (on) hookGaveUp = false; S.Save(); ApplyHook(); WriteStatus(false); }
        // icon + words for Settings
        public string[] HookState()
        {
            if (!S.ReplaceAltTab) return new[] { "circle-info", "Off - Alt+Tab is Windows' own. Nothing is hooked." };
            if (hookGaveUp) return new[] { "triangle-exclamation", "Switched itself off after three failures - Alt+Tab is Windows' own until Hallow Switch restarts." };
            if (SnapMode) return new[] { "check", "On - Alt+Tab opens Hallow Switch, except when a game or anything full screen is in front." };
            if (Paths.TestMode) return new[] { "circle-info", "Test mode: the hook is never installed." };
            if (gameRunning && antiCheat) return new[] { "pause", "Paused: a game is running next to anti-cheat, so the hook is removed until it closes." };
            if (Hook != null && Hook.Installed) return new[] { "check", "On - Alt+Tab opens Hallow Switch, except when a game or anything full screen is in front." };
            return new[] { "triangle-exclamation", "Windows didn't accept the keyboard hook - Alt+Tab stays Windows' own." };
        }
        void OnHookAction(KeyAction a, int id)
        {
            if (exiting) return;
            switch (a)
            {
                case KeyAction.Open:
                case KeyAction.OpenBack:
                    if (Hook == null || !Hook.IsCurrent(id)) return;   // too late: Windows already took over
                    try { ShowSwitcher("alttab", a == KeyAction.OpenBack ? -1 : 1); if (Popup != null && Popup.Showing) Hook.Ack(id); else Hook.Fail(id); }
                    catch (Exception e) { Crash.Write(e, "Alt+Tab switcher"); Hook.Fail(id); }
                    return;
            }
            if (Popup == null || !Popup.Showing) { if (a == KeyAction.Next || a == KeyAction.Prev) ShowSwitcher("alttab", a == KeyAction.Prev ? -1 : 1); return; }
            switch (a)
            {
                case KeyAction.Next: Popup.Move(1); break;
                case KeyAction.Prev: Popup.Move(-1); break;
                // 1.4: the hook only says "an arrow" / "Delete"; Shift held (read, not hooked) makes it a move / close-all, like in the popup
                case KeyAction.Left: case KeyAction.Right: case KeyAction.Up: case KeyAction.Down:
                    if (Source.MonitorCount > 1 && Native.ShiftHeld()) Popup.MoveSelected(a); else Popup.MoveGrid(a); break;
                case KeyAction.Commit: if (Popup.Confirming) Popup.HideNow(); else Popup.Commit(); break;
                case KeyAction.Cancel: Popup.HideNow(); break;
                case KeyAction.Close: if (!Popup.Confirming && Native.ShiftHeld()) Popup.AskCloseSelectedApp(); else Popup.CloseSelected(); break;
            }
        }

        // ================================================================ the switcher
        public bool ShowsWindows { get { return !Paths.TestMode || Environment.GetEnvironmentVariable("HALLOW_SWITCH_TEST_SHOW") == "1"; } }
        public FilterOptions Options() { return new FilterOptions { ShowMinimized = S.ShowMinimized, AllDesktops = S.AllDesktops, OwnPid = SnapMode ? 0 : System.Diagnostics.Process.GetCurrentProcess().Id }; }
        // the list as it is now: filtered, named, most recently used first
        public List<Win> CurrentList(Dictionary<string, int> reasons)
        {
            var o = Options(); if (Source.Fake) o.OwnPid = 0;
            var list = Source.Snapshot(o, reasons);
            if (S.NeverGames.Count > 0 || S.AlwaysGames.Count > 0) foreach (var w in list) w.IsGame = GameRules.Apply(RuleOf(w), w.IsGame);   // 1.5
            var handles = list.Select(w => w.Handle).ToList();
            Mru.Seed(handles); seeded = true;
            Mru.Prune(new HashSet<IntPtr>(handles.Concat(new[] { IntPtr.Zero })));
            var sorted = Visible(Mru.Sort(list));   // 1.3: hidden apps are left out
            if (reasons != null && sorted.Count < list.Count) reasons["hidden app"] = list.Count - sorted.Count;
            WindowCount = sorted.Count;
            // 1.2: windows that closed since we last looked go on Recently closed; pinned windows go to the top
            NoteClosed(); Closed.Observe(sorted);
            Pins.Prune(new HashSet<IntPtr>(sorted.Select(w => w.Handle)));
            return Pins.Apply(sorted, S.PinnedApps);
        }
        // ---- 1.3: hidden apps and pinned apps (exe names only - never a window title)
        public bool IsHidden(Win w) { var a = AppIds.Of(w); return a != null && S.HiddenApps.Contains(a); }
        public List<Win> Visible(List<Win> list) { return S.HiddenApps.Count == 0 ? list : list.Where(w => !IsHidden(w)).ToList(); }
        static string AppLabel(Win w, string exe) { return w != null && !string.IsNullOrEmpty(w.AppName) ? w.AppName : exe; }
        // Ctrl+H: leave this window's app out of the list (saved as its exe name); a short message
        public string HideApp(Win w)
        {
            if (w == null) return null;
            var exe = AppIds.Of(w);
            if (exe == null) return "Hallow Switch doesn't know which app that is, so it can't hide it.";
            if (!S.HiddenApps.Contains(exe)) { if (S.HiddenApps.Count >= SwitchSettings.MaxApps) return "That's " + SwitchSettings.MaxApps + " hidden apps already - unhide one in Settings first."; S.HiddenApps.Add(exe); }
            S.PinnedApps.Remove(exe); Pins.Forget(w.Handle);
            S.Save(); WriteStatus(false);
            return "Hid " + AppLabel(w, exe) + " - Settings can show it again";
        }
        public void UnhideApp(string exe) { if (exe != null && S.HiddenApps.Remove(exe)) { S.Save(); WriteStatus(false); } }
        public void UnpinApp(string exe) { if (exe != null && S.PinnedApps.Remove(exe)) { S.Save(); WriteStatus(false); } }
        // ---- 1.2: recently closed windows and pins
        public int NoteClosed() { int n = Closed.Check(Source.Exists, Now()); if (n > 0) WriteStatus(false); return n; }
        // the real desktop: a light look every 3 s (IsWindow on the windows we know), and the open windows' titles every 15 s
        DispatcherTimer closedPoll; int closedTicks;
        void WatchClosed()
        {
            closedPoll = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
            closedPoll.Tick += (s, e) =>
            {
                if (exiting) return;
                try { NoteClosed(); if (closedTicks++ % 5 == 0) Closed.Observe(Source.Snapshot(Options(), null)); } catch { }
            };
            closedPoll.Start();
            try { Closed.Observe(Source.Snapshot(Options(), null)); } catch { }
        }
        public string TogglePin(Win w)
        {
            if (w == null) return null;
            // 1.3: a pin also remembers the app (exe name) so its windows come first after a restart; unpinning forgets both
            var exe = AppIds.Of(w);
            if (Pins.IsPinned(w.Handle) || (exe != null && S.PinnedApps.Contains(exe)))
            {
                Pins.Forget(w.Handle);
                if (exe != null && S.PinnedApps.Remove(exe)) S.Save();
                WriteStatus(false);
                return "Unpinned";
            }
            var on = Pins.Toggle(w.Handle);
            if (on == true && exe != null && !S.PinnedApps.Contains(exe) && S.PinnedApps.Count < WindowPins.Max) { S.PinnedApps.Add(exe); S.Save(); }
            WriteStatus(false);
            return on == null ? "You have " + WindowPins.Max + " pinned windows already - unpin one first." : on.Value ? "Pinned to the top" : "Unpinned";
        }
        // starts the app of a closed window again (never its contents); null = started
        public string Reopen(ClosedWin c)
        {
            if (c == null) return null;
            if (string.IsNullOrEmpty(c.ExePath)) return "Hallow Switch doesn't know which app that was.";
            var err = Launch(c.ExePath);
            if (err == null) { Closed.Remove(c); Reopens++; WriteStatus(false); }
            else Flash("triangle-exclamation", err, 3);
            return err;
        }
        public int Reopens;
        public void SetGroupByApp(bool on) { S.GroupByApp = on; S.Save(); if (Popup != null) Popup.GroupByApp = on; WriteStatus(false); }

        // ---- 1.5: the preview, several windows at once, reordering pins, game exceptions
        public int BatchCloses, Minimizes, PinMoves;   // counts for status.json
        public void SetPreview(bool on) { S.Preview = on; S.Save(); if (Popup != null) Popup.Preview = on; WriteStatus(false); }
        public GameRule RuleOf(Win w) { return w == null ? GameRule.Auto : GameRules.Of(AppIds.Of(w), S.NeverGames, S.AlwaysGames); }
        // "always a game" / "never a game" / back to automatic, by exe name; -> a short message
        public string SetGameRule(string exe, GameRule rule)
        {
            var e = GameRules.Set(S, exe, rule);
            if (e == null) return AppIds.Normalize(exe) == null ? "That isn't an app's exe name (like game.exe)." : "That list has " + SwitchSettings.MaxApps + " apps already - remove one first.";
            lock (gameLock) gamePid.Clear();   // asked again with the new lists
            S.Save(); CheckGames(); WriteStatus(false);
            return rule == GameRule.Always ? e + " is always treated as a game" : rule == GameRule.Never ? e + " is never treated as a game" : e + " is detected automatically again";
        }
        public string SetGameRule(Win w, GameRule rule)
        {
            var exe = AppIds.Of(w);
            if (exe == null) return "Hallow Switch doesn't know which app that is.";
            return SetGameRule(exe, rule);
        }
        // Ctrl+M: minimise the marked windows (games left alone); -> what happened
        public string MinimizeMany(List<Win> windows)
        {
            var plan = Batch.Plan(windows, IsGameWindow);
            int n = 0;
            foreach (var w in plan.Windows) { if (w.Minimized) { n++; continue; } if (Actions.Minimize(w.Handle)) { w.Minimized = true; n++; } }
            if (n > 0) Minimizes++;
            WriteStatus(false);
            return plan.Windows.Count == 0 ? (plan.Skipped.Count > 0 ? "Games are left alone - minimise one from the game itself." : "Nothing to minimise.") : Batch.Done("Minimised", n, plan);
        }
        // after the question: the same polite WM_CLOSE to each marked window - never a game, never a killed process
        public int CloseMany(List<Win> windows)
        {
            var plan = Batch.Plan(windows, IsGameWindow);
            int n = 0;
            foreach (var w in plan.Windows) { if (Front.Close(Actions, w.Handle)) { n++; Closes++; Mru.Forget(w.Handle); WinIcons.Forget(w.Handle); } }
            if (n > 0) BatchCloses++;
            WriteStatus(false);
            return n;
        }
        // drag / Ctrl+Shift+arrows: the pinned windows in their new order. Windows pinned only through their app become window pins
        // too (so the order sticks), and the saved pinned apps follow the same order (exe names only).
        public void ReorderPins(List<Win> pinnedInOrder)
        {
            if (pinnedInOrder == null) return;
            Pins.SetOrder(pinnedInOrder.Select(w => w.Handle));
            var apps = PinOrder.AppsFollow(pinnedInOrder, S.PinnedApps);
            if (!apps.SequenceEqual(S.PinnedApps)) { S.PinnedApps = apps; S.Save(); }
            PinMoves++; WriteStatus(false);
        }
        // Settings > Pinned apps: drag a row, or Up / Down
        public bool MovePinnedApp(int from, int to)
        {
            if (!PinOrder.Move(S.PinnedApps, from, to)) return false;
            S.Save(); PinMoves++; WriteStatus(false);
            return true;
        }
        public SwitchPopup MakePopup()
        {
            var p = new SwitchPopup
            {
                Switch = SwitchTo, CloseWindow = CloseWin, IsGame = IsGameWindow, OpenSettings = OpenSettings,
                IconOf = Source.Fake ? (Func<Win, ImageSource>)Synthetic.Icon : WinIcons.Of,
                FakeThumb = Source.Fake ? (Func<Win, ImageSource>)Synthetic.Thumb : null,
                GroupByMonitor = S.GroupByMonitor, Thumbnails = S.Thumbnails, ReleaseToSwitch = S.ReleaseToSwitch, AskForGames = S.AskBeforeClosingGames,
                // 1.2
                GroupByApp = S.GroupByApp, TogglePin = TogglePin, Reopen = Reopen, ClosedList = () => Closed, Now = () => Now(),
                Reorder = l => Pins.Apply(Visible(l.OrderBy(w => Mru.Rank(w.Handle)).ToList()), S.PinnedApps),
                HideApp = HideApp,   // 1.3
                CloseAppWindows = l => CloseApp(l), MoveToDisplay = MoveToDisplay,   // 1.4
                // 1.5
                Preview = S.Preview, FullList = () => CurrentList(null), MinimizeWindows = MinimizeMany, CloseMarkedWindows = l => CloseMany(l),
                PinsReordered = ReorderPins, SetGameRule = SetGameRule, GameRuleOf = RuleOf,
                MoveWindows = MoveMany,   // 1.6
            };
            p.PreviewChanged = on => { S.Preview = on; S.Save(); WriteStatus(false); };
            p.Note = msg => Flash("circle-info", msg, 3.5);
            p.GroupByAppChanged = on => { S.GroupByApp = on; S.Save(); WriteStatus(false); };
            p.Said = msg => Flash("check", msg, 2);
            p.MonitorName = i => Grouping.MonitorName(i, Source.MonitorCount);
            return p;
        }
        // mode: hotkey (the popup takes the focus) | alttab (it doesn't - the hook drives it); dir: 1 = the previous window first
        public void ShowSwitcher(string mode, int dir)
        {
            if (exiting) return;
            var front = SnapMode ? IntPtr.Zero : Native.GetForegroundWindow();
            var list = CurrentList(null);
            if (Popup == null) Popup = MakePopup();
            Popup.Monitors = Source.MonitorCount;
            Popup.CycleKey = hotkeys == null ? new Hotkey() : hotkeys.Key;
            Popup.SameAppKey = hotkeys == null ? new Hotkey() : hotkeys.SameAppKey;
            // like Alt+Tab: the window you're in is first, so the one before it starts selected (1.2: in recently-used order, so
            // pinned windows on top don't change which one that is)
            var mru = list.OrderBy(w => Mru.Rank(w.Handle)).ToList();
            int pick = mru.Count > 1 && (front == IntPtr.Zero || mru[0].Handle == front || Source.Fake) ? (dir < 0 ? mru.Count - 1 : 1) : 0;
            int select = mru.Count == 0 ? 0 : list.IndexOf(mru[pick]);
            Popup.Fill(list, select, mode);
            if (ShowsWindows) Popup.ShowOn(front, mode == "hotkey");
            WriteStatus(false);
        }
        // 1.4: Alt+Shift+` - only the windows of the app in front, most recently used first (its previous window starts selected).
        // No app known (the desktop is in front, say): the whole switcher. Returns false then.
        public bool ShowSameApp(int dir)
        {
            if (exiting) return false;
            var front = SnapMode || Source.Fake ? IntPtr.Zero : Native.GetForegroundWindow();
            var list = CurrentList(null);
            var plan = SameApp.Plan(list.OrderBy(w => Mru.Rank(w.Handle)).ToList(), front, dir);
            if (plan == null) { ShowSwitcher("hotkey", dir); return false; }
            if (Popup == null) Popup = MakePopup();
            Popup.Monitors = Source.MonitorCount;
            Popup.CycleKey = hotkeys == null ? new Hotkey() : hotkeys.Key;
            Popup.SameAppKey = hotkeys == null ? new Hotkey() : hotkeys.SameAppKey;
            Popup.FillSameApp(plan, "hotkey");
            if (ShowsWindows) Popup.ShowOn(front, true);
            SameAppOpens++; WriteStatus(false);
            return true;
        }
        public int SameAppOpens, AppCloses, DisplayMoves;   // 1.4: counts for status.json
        public void OnHotkey()
        {
            if (!ShowsWindows || exiting) return;
            bool shift = (Keyboard.Modifiers & ModifierKeys.Shift) != 0;
            bool showing = Popup != null && Popup.Showing;
            if (!showing && Popup != null && (DateTime.UtcNow - Popup.HiddenAt).TotalMilliseconds < 200) return;
            switch (SameApp.OnKey(showing, showing && Popup.SameAppName != null, false))
            {
                case SameApp.Press.Widen: Popup.Widen(CurrentList(null)); return;
                case SameApp.Press.Next: Popup.Cycle(shift ? -1 : 1); return;   // Shift arrives here only when the same-app key is off
                case SameApp.Press.Open: ShowSwitcher("hotkey", 1); return;
            }
        }
        // 1.4: the same-app key (Alt+Shift+`): opens one app's windows; again = the next of them; in the full list = back one, as before
        public void OnSameAppHotkey()
        {
            if (!ShowsWindows || exiting) return;
            bool showing = Popup != null && Popup.Showing;
            if (!showing && Popup != null && (DateTime.UtcNow - Popup.HiddenAt).TotalMilliseconds < 200) return;
            switch (SameApp.OnKey(showing, showing && Popup.SameAppName != null, true))
            {
                case SameApp.Press.OpenSameApp: ShowSameApp(1); return;
                case SameApp.Press.Next: Popup.Cycle(1); return;
                case SameApp.Press.Prev: Popup.Cycle(-1); return;
            }
        }
        public string LastSwitch;   // which step worked (tests / status); never which window
        public void SwitchTo(Win w)
        {
            if (w == null) return;
            var how = Front.Activate(Actions, w.Handle);
            LastSwitch = how;
            if (how == "gone") { Flash("circle-info", "That window has closed.", 2.5); return; }
            if (how == "failed") { Flash("triangle-exclamation", "Windows didn't let that window come to the front - click it in the taskbar.", 4); return; }
            Mru.Touch(w.Handle); Switches++; WriteStatus(false);
        }
        public void CloseWin(Win w)
        {
            if (w == null) return;
            if (Front.Close(Actions, w.Handle)) { Closes++; Mru.Forget(w.Handle); WinIcons.Forget(w.Handle); WriteStatus(false); }
        }
        // 1.4: Shift+Delete, after the question: the same polite WM_CLOSE to each window of the app - never a killed process. The plan is
        // made again here so a game or a Hallow app can never slip through, whatever the caller handed in.
        public int CloseApp(List<Win> windows)
        {
            if (windows == null || windows.Count == 0) return 0;
            var plan = CloseAll.Plan(windows, windows[0], IsGameWindow);
            if (plan.Refused != null) { Flash("circle-info", plan.Refused, 3.5); return 0; }
            int n = 0;
            foreach (var w in plan.Windows) { if (Front.Close(Actions, w.Handle)) { n++; Closes++; Mru.Forget(w.Handle); WinIcons.Forget(w.Handle); } }
            if (n > 0) AppCloses++;
            WriteStatus(false);
            return n;
        }
        // 1.4: Shift+arrows - the selected window to the display that way: the same relative place and size there, and a maximized
        // window is maximized again on the new display. Games are left alone. -> what happened (also shown as a notice)
        public string MoveToDisplay(Win w, KeyAction dir)
        {
            if (w == null) return null;
            string msg = MoveMessage(w, dir);
            Flash(msg.StartsWith("Moved") ? "check" : "circle-info", msg, 2.5);
            return msg;
        }
        string MoveMessage(Win w, KeyAction dir)
        {
            if (w.IsGame || IsGameWindow(w)) return "Games are left where they are - move it with the game's own display setting.";
            if (w.OtherDesktop) return "That window is on another virtual desktop - switch to it first.";
            List<MonitorArea> mons; try { mons = Actions.MonitorAreas(); } catch { mons = new List<MonitorArea>(); }
            if (mons.Count < 2) return "There's only one display.";
            var cur = Actions.GetPlace(w.Handle);
            if (cur == null) return "That window has closed.";
            var plan = MonitorMath.Plan(cur, mons, dir);
            if (plan == null) return "There's no display that way.";
            if (!Actions.SetPlace(w.Handle, plan.Place)) return "Windows didn't let Hallow Switch move that window (it may be running as administrator).";
            w.Monitor = plan.To; DisplayMoves++; WriteStatus(false);
            return "Moved to " + Grouping.MonitorName(plan.To, mons.Count);
        }
        // 1.6: Shift+arrows with several windows marked - each one display that way, by the same maths; what can't be moved is skipped
        public int BatchMoves;   // a count for status.json
        public string MoveMany(List<Win> windows, KeyAction dir)
        {
            var r = BatchMove.Run(Actions, windows, IsGameWindow, dir);
            if (r.Moved.Count > 0) { DisplayMoves += r.Moved.Count; BatchMoves++; WriteStatus(false); }
            var msg = r.Message();
            Flash(r.Moved.Count > 0 ? "check" : "circle-info", msg, r.Skipped.Count > 0 ? 3.5 : 2.5);
            return msg;
        }
        public string SameAppHotkeyActive { get { return hotkeys == null ? (Paths.TestMode || !S.SameAppKey ? "" : "Alt+Shift+`") : hotkeys.SameAppActive; } }
        public string SameAppHotkeyProblem { get { return hotkeys == null ? null : hotkeys.SameAppProblem; } }
        public void SetSameAppKey(bool on) { S.SameAppKey = on; S.Save(); ApplyHotkey(); }
        public int MonitorCount { get { return Source.MonitorCount; } }
        // settings that change how the popup looks: a fresh popup next time
        public void SettingChanged()
        {
            S.Save();
            if (Popup != null) { Popup.HideNow(); Popup.Close(); Popup = null; }
            CheckTrayHost();
            WriteStatus(false);
        }

        // ================================================================ hotkey
        public string HotkeyActive { get { return hotkeys == null ? (Paths.TestMode ? "" : Hotkeys.Default) : hotkeys.Active; } }
        public string HotkeyProblem { get { return hotkeys == null ? null : hotkeys.Problem; } }
        public bool HotkeyFallback { get { return hotkeys != null && hotkeys.UsedFallback; } }
        public void ApplyHotkey() { if (hotkeys == null) return; hotkeys.Apply(S.Hotkey); hotkeys.ApplySameApp(S.SameAppKey); WriteStatus(false); }
        public void SuspendHotkey() { if (hotkeys != null) hotkeys.Clear(); }
        public void SetHotkey(string key) { S.Hotkey = key; S.Save(); ApplyHotkey(); }

        // ================================================================ windows
        public void OpenSettings()
        {
            if (!ShowsWindows || exiting) return;
            if (settings == null) settings = new SettingsWindow(this);
            else settings.Build();
            settings.Show(); if (settings.WindowState == WindowState.Minimized) settings.WindowState = WindowState.Normal; settings.Activate();
        }
        public void OpenFolder(string path)
        {
            try { Directory.CreateDirectory(path); } catch { }
            if (fake) return;
            try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("explorer.exe", "\"" + path + "\"") { UseShellExecute = true }); } catch { }
        }
        void ShowCrashNotice()
        {
            if (Paths.TestMode) return;
            var f = Crash.Files().FirstOrDefault(); if (f == null || f.Name == S.LastCrashShown) return;
            S.LastCrashShown = f.Name; S.Save();
            if (f.LastWriteTime < DateTime.Now.AddDays(-30)) return;
            Balloon("Hallow Switch closed unexpectedly last time", "A crash report was saved on this PC (Settings > About > Crash reports). Nothing was sent anywhere.");
        }
        public void Flash(string icon, string msg, double seconds) { if (!SnapMode) notice.Flash(icon, msg, seconds); }

        string lookKey;
        public void ApplyLook(bool force)
        {
            try
            {
                var hex = Accent.Pick(S.UseHallowAccent); var light = Look.Resolve(S.Look, Accent.FilePath); var key = hex + light;
                if (!force && (key == lookKey || (lookKey == null && hex == Accent.Hex && light == Look.IsLight))) { lookKey = key; return; }
                lookKey = key; Accent.Hex = hex; Look.IsLight = light; Program.LoadTheme(Application.Current);
                Look.TitleBars();
                if (settings != null) settings.Rebuild();
                if (Popup != null) { Popup.HideNow(); Popup.Close(); Popup = null; }
                WriteStatus(false);
            }
            catch { }
        }

        // ================================================================ tray / Hallow Hub's one icon
        void SetupTray()
        {
            trayMenu = new WF.ContextMenuStrip();
            trayMenu.Opening += (s, e) => FillTrayMenu();
            tray = new WF.NotifyIcon { Text = "Hallow Switch", ContextMenuStrip = trayMenu, Visible = true };
            try { tray.Icon = System.Drawing.Icon.ExtractAssociatedIcon(Assembly.GetExecutingAssembly().Location); } catch { }
            tray.MouseClick += (s, e) => { if (e.Button == WF.MouseButtons.Left) ui.BeginInvoke(new Action(() => ShowSwitcher("hotkey", 0))); };
            FillTrayMenu();
        }
        void FillTrayMenu()
        {
            trayMenu.Items.Clear();
            Func<string, Action, WF.ToolStripMenuItem> add = (text, a) => { var it = new WF.ToolStripMenuItem(text); it.Click += (s, e) => ui.BeginInvoke(a, DispatcherPriority.Background); trayMenu.Items.Add(it); return it; };
            var open = add("Switch windows..." + (string.IsNullOrEmpty(HotkeyActive) ? "" : "\t" + HotkeyActive), () => ShowSwitcher("hotkey", 0)); open.Font = new System.Drawing.Font(open.Font, System.Drawing.FontStyle.Bold);
            trayMenu.Items.Add(new WF.ToolStripSeparator());
            add("Settings", OpenSettings);
            trayMenu.Items.Add(new WF.ToolStripSeparator());
            add("Quit", Quit);
        }
        void CheckTrayHost()
        {
            if (tray == null || checkingHost) return;
            if (!S.UseHallowIcon) { SetHosted(false); return; }
            checkingHost = true;
            new Thread(() =>
            {
                var r = Family.Send("Hub", "tray-host", 1500);
                bool on = r != null && r.StartsWith("ok ") && System.Text.RegularExpressions.Regex.IsMatch(r, "\"on\"\\s*:\\s*true");
                ui.BeginInvoke(new Action(() => { checkingHost = false; SetHosted(on && S.UseHallowIcon); }));
            }) { IsBackground = true }.Start();
        }
        void SetHosted(bool on) { var was = hostedByHub; hostedByHub = on; if (tray != null && !exiting) tray.Visible = !on; if (was != on) WriteStatus(false); }
        void Balloon(string title, string text)
        {
            if (Paths.TestMode) { if (Notice.Log != null) Notice.Log(title + " | " + text); return; }
            if (tray == null) return;
            if (!hostedByHub) { tray.ShowBalloonTip(5000, title, text, WF.ToolTipIcon.None); return; }
            new Thread(() =>
            {
                var r = Family.Send("Hub", "notify Switch\t" + title + "\t" + text, 3000);
                if (r == null || !(r == "ok" || r.StartsWith("ok "))) ui.BeginInvoke(new Action(() => { tray.Visible = true; tray.ShowBalloonTip(5000, title, text, WF.ToolTipIcon.None); }));
            }) { IsBackground = true }.Start();
        }

        // ================================================================ the family pipe
        bool OnUi(Action a) { var op = ui.BeginInvoke(a); return op.Wait(TimeSpan.FromSeconds(10)) == DispatcherOperationStatus.Completed; }
        static string Ok(Dictionary<string, object> d) { return "ok " + Family.Json(d); }
        public string Command(string line)
        {
            var parts = (line ?? "").Trim().Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length == 0) return "error no command";
            var cmd = parts[0].ToLowerInvariant(); var arg = parts.Length > 1 ? parts[1].ToLowerInvariant() : "";
            if (cmd == "ping") return Ok(new Dictionary<string, object> { { "app", "Switch" }, { "version", Program.Version }, { "look", Look.IsLight ? "light" : "dark" } });
            if (cmd == "status") { string json = null; return OnUi(() => json = StatusJson()) && json != null ? "ok " + json : "error busy"; }
            if (cmd == "open")
            {
                if (arg == "" || arg == "switcher") return OnUi(() => { if (Popup == null || !Popup.Showing) ShowSwitcher("hotkey", 0); }) ? "ok" : "error busy";
                if (arg == "settings") return OnUi(OpenSettings) ? "ok" : "error busy";
                return "error use open [settings]";
            }
            if (cmd == "list" || cmd == "windows" || cmd == "titles" || cmd == "switch" || cmd == "close")
                return "error not available over the pipe - window titles stay inside Hallow Switch";
            if (cmd == "menu") { List<object> items = null; return OnUi(() => items = MenuItems()) ? Ok(new Dictionary<string, object> { { "app", "Switch" }, { "items", items } }) : "error busy"; }
            if (cmd == "invoke") { string err = null; var id = parts.Length > 1 ? parts[1] : ""; if (!OnUi(() => err = Invoke(id))) return "error busy"; return err == null ? "ok" : "error " + err; }
            if (cmd == "quit") { new Timer(_ => ui.BeginInvoke(new Action(Quit)), null, 300, Timeout.Infinite); return "ok"; }
            return "error unknown command";
        }
        public List<object> MenuItems()
        {
            Func<string, string, Dictionary<string, object>> it = (id, label) => new Dictionary<string, object> { { "id", id }, { "label", label } };
            return new List<object> { it("switch", "Switch windows..."), new Dictionary<string, object> { { "id", "-" } }, it("settings", "Settings") };
        }
        // the pipe can open things - it can never turn the Alt+Tab hook on (that's only a click in Settings)
        public string Invoke(string id)
        {
            switch (id)
            {
                case "switch": ShowSwitcher("hotkey", 0); return null;
                case "settings": OpenSettings(); return null;
            }
            return "unknown item";
        }

        // ---- status.json: counts and states only - never a window title, app name or search text
        public string StatusJson()
        {
            int sessions = HookSessions + (Hook == null ? 0 : Hook.Logic.Sessions), passes = HookGamePasses + (Hook == null ? 0 : Hook.Logic.GamePasses), falls = HookFallbacks + (Hook == null ? 0 : Hook.Logic.Fallbacks);
            return Family.Json(new Dictionary<string, object> {
                { "app", "Switch" }, { "version", Program.Version }, { "updated", Family.Time(DateTime.Now) }, { "running", !exiting },
                { "windows", WindowCount }, { "monitors", Source.MonitorCount }, { "switches", Switches }, { "closes", Closes },
                { "hotkey", HotkeyActive }, { "hotkeyFallback", HotkeyFallback },
                { "replaceAltTab", S.ReplaceAltTab }, { "altTabHook", Hook != null && Hook.Installed }, { "altTabPausedForGame", S.ReplaceAltTab && gameRunning && antiCheat }, { "altTabGaveUp", hookGaveUp },
                { "altTabSessions", sessions }, { "altTabGamePasses", passes }, { "altTabFallbacks", falls },
                { "gameRunning", gameRunning }, { "groupByMonitor", S.GroupByMonitor }, { "thumbnails", S.Thumbnails },
                { "groupByApp", S.GroupByApp }, { "pinnedWindows", Pins.Count }, { "recentlyClosed", Closed.Count }, { "reopened", Reopens },   // 1.2: counts only
                { "hiddenApps", S.HiddenApps.Count }, { "pinnedApps", S.PinnedApps.Count },   // 1.3: counts only
                { "sameAppHotkey", SameAppHotkeyActive }, { "sameAppOpens", SameAppOpens }, { "appCloses", AppCloses }, { "displayMoves", DisplayMoves },   // 1.4: counts only
                { "preview", S.Preview }, { "neverGames", S.NeverGames.Count }, { "alwaysGames", S.AlwaysGames.Count }, { "batchCloses", BatchCloses }, { "minimizes", Minimizes }, { "pinMoves", PinMoves },   // 1.5: counts only
                { "batchMoves", BatchMoves },   // 1.6: a count only
                { "trayHosted", hostedByHub }, { "look", Look.IsLight ? "light" : "dark" }, { "lastCrash", Crash.Last().HasValue ? Family.Time(Crash.Last().Value) : null } });
        }
        public void WriteStatus(bool force)
        {
            if (SnapMode) return;
            var key = WindowCount + "|" + Source.MonitorCount + "|" + Switches + "|" + Closes + "|" + HotkeyActive + HotkeyFallback + S.ReplaceAltTab + (Hook != null && Hook.Installed) + gameRunning + antiCheat + hookGaveUp + S.GroupByMonitor + S.Thumbnails + hostedByHub + Look.IsLight + exiting + S.GroupByApp + "|" + Pins.Count + "|" + Closed.Count + "|" + Reopens + "|" + S.HiddenApps.Count + "|" + S.PinnedApps.Count + "|" + SameAppHotkeyActive + "|" + SameAppOpens + "|" + AppCloses + "|" + DisplayMoves + "|" + S.Preview + S.NeverGames.Count + "|" + S.AlwaysGames.Count + "|" + BatchCloses + "|" + Minimizes + "|" + PinMoves + "|" + BatchMoves;
            if (!force && key == lastStatus) return; lastStatus = key;
            if (statusSoon == null) { statusSoon = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(800) }; statusSoon.Tick += (s, e) => { statusSoon.Stop(); var json = StatusJson(); new Thread(() => Family.WriteStatus(json)) { IsBackground = true }.Start(); }; }
            statusSoon.Stop(); statusSoon.Start();
        }
        public void WriteStatusNow() { Family.WriteStatus(StatusJson()); }

        // ================================================================ updates
        GhRelease pending;
        public string UpdateText;
        public void CheckForUpdate(bool manual)
        {
            if (Paths.TestMode || SnapMode) return;
            if (manual) UpdateText = "Checking GitHub for a newer Hallow Switch...";
            new Thread(() =>
            {
                var r = Updater.Latest();
                ui.BeginInvoke(new Action(() =>
                {
                    S.LastUpdateCheck = DateTime.Now.ToString("s"); S.Save();
                    if (r == null) { if (manual) UpdateText = "Couldn't reach GitHub - try again later."; }
                    else if (!Updater.IsNewer(r)) { if (manual) UpdateText = "You have the newest version (v" + Program.Version + ")."; }
                    else { pending = r; UpdateText = "Hallow Switch v" + Updater.Pretty(r.Version) + " is available."; if (!manual) Balloon("Hallow Switch", UpdateText + " Open Settings to update."); }
                    if (settings != null && settings.IsVisible) settings.Build();
                }));
            }) { IsBackground = true }.Start();
        }
        public bool HasUpdate { get { return pending != null; } }
        public void InstallUpdate(Window owner)
        {
            if (pending == null) return;
            if (MessageBox.Show(owner, "Install Hallow Switch v" + Updater.Pretty(pending.Version) + " now?\n\nIt downloads from GitHub, checks the file, and reopens by itself. Your settings are kept.", "Update Hallow Switch", MessageBoxButton.YesNo) != MessageBoxResult.Yes) return;
            var r = pending; UpdateText = "Updating...";
            new Thread(() => { var err = Updater.Install(r); ui.BeginInvoke(new Action(() => { UpdateText = err ?? "Installing - Hallow Switch reopens by itself."; if (settings != null) settings.Build(); })); }) { IsBackground = true }.Start();
        }

        public void Quit()
        {
            if (exiting) return; exiting = true;
            if (Hook != null) { CountHook(); Hook.Stop(); Hook = null; }   // the keyboard hook goes first
            if (fgHook != IntPtr.Zero) { Native.UnhookWinEvent(fgHook); fgHook = IntPtr.Zero; }
            try { WriteStatusNow(); } catch { }
            Family.Stopping = true;
            if (hotkeys != null) hotkeys.Dispose();
            if (tray != null) { tray.Visible = false; tray.Dispose(); }
            if (settings != null) settings.CloseForReal();
            foreach (Window w in Application.Current.Windows.Cast<Window>().ToList()) try { w.Close(); } catch { }
            Application.Current.Shutdown();
        }
        // tests: stop the background bits without touching the WPF application
        public void StopForTests() { exiting = true; if (Hook != null) { Hook.Stop(); Hook = null; } Family.Stopping = true; if (hotkeys != null) hotkeys.Dispose(); }
        public bool Seeded { get { return seeded; } }
    }
}
