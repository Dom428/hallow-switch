// Hallow Switch 1.5 - the pure parts of the new things (no Windows calls here, so the tests can check them on made-up windows):
//   - the larger live preview of the selected window: where it goes (beside the grid on a wide display, above it on a narrower one,
//     not at all on a very narrow one) and how big it is;
//   - marking several windows (Ctrl+click, Shift+click, Ctrl+Space, Ctrl+A) to close or minimise them at once - games are always
//     left out of a batch (close one on its own, it asks first);
//   - reordering pinned windows and pinned apps (drag, or Ctrl+Shift+arrows) - still exe names only, never a title;
//   - per-game exceptions for the Alt+Tab guard and the "is this a game?" questions: "never a game" / "always a game" by exe name.
using System;
using System.Collections.Generic;
using System.Linq;

namespace HallowSwitch
{
    // ================================================================ the preview
    public enum PreviewPlace { Off, Beside, Above }

    public static class PreviewMath
    {
        public const double MinBeside = 1000, MinAbove = 560, AboveHeight = 210;
        // work-area width in DIPs. The compact list (no thumbnails) never has one - it's meant to be small and DWM-free.
        public static PreviewPlace Place(bool wanted, bool thumbnails, double workW)
        {
            if (!wanted || !thumbnails) return PreviewPlace.Off;
            if (workW >= MinBeside) return PreviewPlace.Beside;
            return workW >= MinAbove ? PreviewPlace.Above : PreviewPlace.Off;
        }
        // the preview's width beside the grid: a quarter of the display, 340-500 DIPs
        public static double Width(double workW) { return Math.Round(Math.Max(340, Math.Min(500, workW * 0.25))); }
        // the picture's box inside it (16:10, the shape most windows are)
        public static double BoxHeight(double width) { return Math.Round(width / 1.6); }
    }

    // ================================================================ several windows at once
    public class Marks
    {
        readonly List<IntPtr> set = new List<IntPtr>();
        public IntPtr Anchor;   // where a Shift+click range starts
        public int Count { get { return set.Count; } }
        public bool Contains(IntPtr h) { return set.Contains(h); }
        public List<IntPtr> Handles { get { return set.ToList(); } }
        // true = marked now
        public bool Toggle(IntPtr h)
        {
            if (h == IntPtr.Zero) return false;
            Anchor = h;
            if (set.Remove(h)) return false;
            set.Add(h); return true;
        }
        public void Add(IntPtr h) { if (h != IntPtr.Zero && !set.Contains(h)) set.Add(h); }
        // Shift+click: everything from the anchor to h (in the order shown) is marked; no anchor = just h
        public int Range(List<Win> shown, IntPtr h)
        {
            if (shown == null) return 0;
            int b = shown.FindIndex(w => w.Handle == h); if (b < 0) return 0;
            int a = Anchor == IntPtr.Zero ? -1 : shown.FindIndex(w => w.Handle == Anchor);
            if (a < 0) a = b;
            int n = 0;
            for (int i = Math.Min(a, b); i <= Math.Max(a, b); i++) if (!set.Contains(shown[i].Handle)) { set.Add(shown[i].Handle); n++; }
            if (Anchor == IntPtr.Zero) Anchor = h;
            return n;
        }
        public void Clear() { set.Clear(); Anchor = IntPtr.Zero; }
        public void Prune(ICollection<IntPtr> alive) { set.RemoveAll(h => !alive.Contains(h)); if (Anchor != IntPtr.Zero && !alive.Contains(Anchor)) Anchor = IntPtr.Zero; }
        // the marked windows, in the order shown
        public List<Win> In(IEnumerable<Win> shown) { return (shown ?? new Win[0]).Where(w => set.Contains(w.Handle)).ToList(); }
    }

    public class BatchPlan
    {
        public List<Win> Windows = new List<Win>();   // what will be closed / minimised
        public List<Win> Skipped = new List<Win>();   // games (never in a batch)
    }

    public static class Batch
    {
        public static BatchPlan Plan(IEnumerable<Win> marked, Func<Win, bool> isGame)
        {
            var p = new BatchPlan();
            foreach (var w in marked ?? new Win[0])
            {
                if (w == null) continue;
                bool game = w.IsGame; if (!game && isGame != null) { try { game = isGame(w); } catch { game = true; } }   // unsure = a game
                (game ? p.Skipped : p.Windows).Add(w);
            }
            return p;
        }
        static string N(int n) { return n == 1 ? "1 window" : n + " windows"; }
        public static string CloseQuestion(BatchPlan p)
        {
            if (p == null || p.Windows.Count == 0) return "";
            return "Close " + N(p.Windows.Count) + "? Each gets a normal close, so the apps can still ask to save." + SkipNote(p);
        }
        public static string SkipNote(BatchPlan p)
        {
            if (p == null || p.Skipped.Count == 0) return "";
            var name = p.Skipped[0].AppName; if (string.IsNullOrEmpty(name)) name = "a game";
            return p.Skipped.Count == 1 ? " " + Short(name) + " looks like a game, so it's left alone." : " " + p.Skipped.Count + " games are left alone.";
        }
        public static string Done(string verb, int n, BatchPlan p) { return verb + " " + N(n) + SkipNote(p); }
        static string Short(string s) { s = s ?? ""; return s.Length > 32 ? s.Substring(0, 31) + "…" : s; }
    }

    // ================================================================ reordering
    public static class PinOrder
    {
        // moves list[from] to position to (clamped); false = nothing changed
        public static bool Move<T>(List<T> list, int from, int to)
        {
            if (list == null || from < 0 || from >= list.Count) return false;
            to = Math.Max(0, Math.Min(list.Count - 1, to));
            if (to == from) return false;
            var x = list[from]; list.RemoveAt(from); list.Insert(to, x);
            return true;
        }
        // the pinned apps' order that follows a new pinned-window order: apps in the order their windows now come, then the rest
        public static List<string> AppsFollow(IEnumerable<Win> pinnedInOrder, IList<string> apps)
        {
            var r = new List<string>();
            if (apps == null) return r;
            foreach (var w in pinnedInOrder ?? new Win[0]) { var a = AppIds.Of(w); if (a != null && apps.Contains(a) && !r.Contains(a)) r.Add(a); }
            foreach (var a in apps) if (!r.Contains(a)) r.Add(a);
            return r;
        }
    }

    // ================================================================ per-game exceptions
    public enum GameRule { Auto, Never, Always }

    public static class GameRules
    {
        public static GameRule Of(string exe, IList<string> never, IList<string> always)
        {
            var e = AppIds.Normalize(exe); if (e == null) return GameRule.Auto;
            if (always != null && always.Contains(e)) return GameRule.Always;
            if (never != null && never.Contains(e)) return GameRule.Never;
            return GameRule.Auto;
        }
        // puts exe on one list (and off the other); Auto takes it off both. -> the clean exe name, or null (not an exe name / full)
        public static string Set(SwitchSettings s, string exe, GameRule rule)
        {
            var e = AppIds.Normalize(exe); if (e == null || s == null) return null;
            if (s.NeverGames == null) s.NeverGames = new List<string>();
            if (s.AlwaysGames == null) s.AlwaysGames = new List<string>();
            var into = rule == GameRule.Never ? s.NeverGames : rule == GameRule.Always ? s.AlwaysGames : null;
            if (into != null && !into.Contains(e) && into.Count >= SwitchSettings.MaxApps) return null;
            s.NeverGames.Remove(e); s.AlwaysGames.Remove(e);
            if (into != null) into.Add(e);
            return e;
        }
        // what the lists say about a detected answer
        public static bool Apply(GameRule rule, bool detected) { return rule == GameRule.Always || (rule != GameRule.Never && detected); }
        // GameWatcher's keys are process names without ".exe"
        public static IEnumerable<string> Keys(IEnumerable<string> exes) { return (exes ?? new string[0]).Where(x => x != null).Select(x => x.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? x.Substring(0, x.Length - 4) : x); }
    }
}
