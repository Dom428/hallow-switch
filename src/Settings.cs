// Hallow Switch settings: %APPDATA%\HallowSwitch\settings.json (also status.json and crashes\ there). No window title is ever
// saved - the recently-used order lives in memory only. 1.3: hidden and pinned apps are saved as exe names only (like "notepad.exe"); 1.5: so are the game exceptions.
// Developer tests: HALLOW_SWITCH_TESTDIR = the data folder; no hotkey, no keyboard hook, no foreground-window hook, no tray, no
// update check, a made-up window list, and switching / closing only records what it would have done.
using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;

namespace HallowSwitch
{
    public static class Paths
    {
        static string Env(string n) { var v = Environment.GetEnvironmentVariable(n); return string.IsNullOrWhiteSpace(v) ? null : v.Trim(); }
        public static string TestDir { get { var t = Env("HALLOW_SWITCH_TESTDIR"); return t == null ? null : Path.GetFullPath(t).TrimEnd('\\'); } }
        public static bool TestMode { get { return TestDir != null; } }
        public static string Dir { get { return TestDir ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "HallowSwitch"); } }
    }

    [DataContract]
    public class SwitchSettings
    {
        public static bool Frozen;   // --snap: never saved
        static string FilePath { get { return Path.Combine(Paths.Dir, "settings.json"); } }

        // ---- the switcher
        [DataMember] public string Hotkey;                      // null = the default (Alt+` - the key under Esc), "" = none
        [DataMember] public bool ReplaceAltTab;                 // opt-in: a low-level keyboard hook takes Alt+Tab (never over games)
        [DataMember] public bool GroupByMonitor;                // headers per monitor
        [DataMember] public bool ShowMinimized = true;          // Alt+Tab shows minimized windows too
        [DataMember] public bool AllDesktops;                   // windows on other virtual desktops (Windows' default: this desktop only)
        [DataMember] public bool ReleaseToSwitch = true;        // hold Alt, tap ` to move, let go of Alt = switch (like Alt+Tab)
        [DataMember] public bool Thumbnails = true;             // live DWM thumbnails (off = icons and titles only, a compact list)
        [DataMember] public bool AskBeforeClosingGames = true;  // Delete on a game asks first
        [DataMember] public bool GroupByApp;                    // 1.2: headers per app (Ctrl+G in the switcher); off by default
        // 1.3: exe names only (like "notepad.exe") - never a window title. Hidden apps are left out of the list (Ctrl+H); a pinned
        // app's windows sort first, also after a restart (Ctrl+P)
        [DataMember] public List<string> HiddenApps = new List<string>();
        [DataMember] public List<string> PinnedApps = new List<string>();
        public const int MaxApps = 50;
        [DataMember] public bool SameAppKey = true;             // 1.4: Shift + the hotkey (Alt+Shift+`) cycles only the windows of the app in front
        [DataMember] public bool Preview = true;                // 1.5: a larger live preview of the selected window beside / above the grid (Ctrl+E)
        // 1.5: per-game exceptions for the Alt+Tab guard and the "it looks like a game" questions - exe names only, like hidden apps
        [DataMember] public List<string> NeverGames = new List<string>();
        [DataMember] public List<string> AlwaysGames = new List<string>();
        // ---- family
        [DataMember] public bool UseHallowIcon = true;
        [DataMember] public bool UseHallowAccent = true;
        [DataMember] public string Look = HallowSwitch.Look.Follow;
        [DataMember] public string LastUpdateCheck;
        [DataMember] public string LastCrashShown;
        [DataMember] public bool TrayHintShown;

        [OnDeserializing] void Defaults(StreamingContext c) { SameAppKey = true; Preview = true; ShowMinimized = true; ReleaseToSwitch = true; Thumbnails = true; AskBeforeClosingGames = true; UseHallowIcon = true; UseHallowAccent = true; Look = HallowSwitch.Look.Follow; }

        public void Fix() { Look = HallowSwitch.Look.Normalize(Look); HiddenApps = ExeList(HiddenApps); PinnedApps = ExeList(PinnedApps); AlwaysGames = ExeList(AlwaysGames); NeverGames = ExeList(NeverGames); NeverGames.RemoveAll(x => AlwaysGames.Contains(x)); }
        // a clean list: exe names only, lower case, each once (anything that isn't a plain file name is dropped)
        static List<string> ExeList(List<string> l)
        {
            var r = new List<string>();
            if (l == null) return r;
            foreach (var x in l) { var e = AppIds.Normalize(x); if (e != null && !r.Contains(e) && r.Count < MaxApps) r.Add(e); }
            return r;
        }

        static DataContractJsonSerializer Ser() { return new DataContractJsonSerializer(typeof(SwitchSettings), new DataContractJsonSerializerSettings { UseSimpleDictionaryFormat = true }); }
        public static SwitchSettings Load()
        {
            try
            {
                if (File.Exists(FilePath))
                    using (var f = File.OpenRead(FilePath)) { var s = (SwitchSettings)Ser().ReadObject(f); if (s != null) { s.Fix(); return s; } }
            }
            catch { }
            var d = new SwitchSettings(); d.Fix(); return d;
        }
        static readonly object saveLock = new object();
        public void Save()
        {
            if (Frozen) return;
            lock (saveLock)
            {
                try
                {
                    Directory.CreateDirectory(Paths.Dir);
                    var tmp = FilePath + ".tmp";
                    using (var f = File.Create(tmp)) Ser().WriteObject(f, this);
                    if (File.Exists(FilePath)) File.Replace(tmp, FilePath, null); else File.Move(tmp, FilePath);
                }
                catch { }
            }
        }
    }
}
