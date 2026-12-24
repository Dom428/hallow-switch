// Hallow Switch 1.6 - several marked windows moved to another display at once (Shift+arrows), and "all windows of this app" for marking.
// The place each window gets is worked out by the same MonitorMath.Plan as a single move. A window that can't be moved is left out and
// counted, the rest still move - and a game is never moved (when unsure, it counts as a game). Everything goes through IWindowActions,
// so the tests only write down what would have happened.
using System;
using System.Collections.Generic;
using System.Linq;

namespace HallowSwitch
{
    public class BatchMoveResult
    {
        public readonly List<Win> Moved = new List<Win>();
        public readonly List<KeyValuePair<Win, string>> Skipped = new List<KeyValuePair<Win, string>>();   // the window and why, in a word or two
        public string Problem;         // nothing was tried (only one display)
        public int Displays;
        // one short line: how many moved (and where, when it's one display) and how many were skipped - never a window title
        public string Message()
        {
            if (Problem != null) return Problem;
            if (Moved.Count == 0 && Skipped.Count == 0) return "Nothing to move.";
            var s = "Nothing moved";
            if (Moved.Count > 0)
            {
                s = "Moved " + (Moved.Count == 1 ? "1 window" : Moved.Count + " windows");
                var to = Moved.Select(w => w.Monitor).Distinct().ToList();
                if (to.Count == 1) s += " to " + Grouping.MonitorName(to[0], Displays);
            }
            if (Skipped.Count > 0) s += ", skipped " + Skipped.Count + ": " + string.Join(", ", Skipped.Select(k => k.Value).Distinct());
            return s;
        }
    }

    public static class BatchMove
    {
        public const string Game = "a game", Closed = "closed", Hidden = "hidden or not responding", OtherDesktop = "on another desktop", NoWay = "no display that way", Refused = "not allowed by Windows";

        // each window goes one display in that direction from the display it is on
        public static BatchMoveResult Run(IWindowActions a, IEnumerable<Win> windows, Func<Win, bool> isGame, KeyAction dir)
        {
            var r = new BatchMoveResult();
            List<MonitorArea> mons; try { mons = a.MonitorAreas(); } catch { mons = null; }
            r.Displays = mons == null ? 0 : mons.Count;
            if (r.Displays < 2) { r.Problem = "There's only one display."; return r; }
            var seen = new HashSet<IntPtr>();
            foreach (var w in windows ?? new Win[0])
            {
                if (w == null || !seen.Add(w.Handle)) continue;
                string why; try { why = One(a, w, isGame, mons, dir); } catch { why = Refused; }   // one window's trouble never stops the rest
                if (why == null) r.Moved.Add(w); else r.Skipped.Add(new KeyValuePair<Win, string>(w, why));
            }
            return r;
        }
        // null = moved, else why not
        static string One(IWindowActions a, Win w, Func<Win, bool> isGame, List<MonitorArea> mons, KeyAction dir)
        {
            bool game = w.IsGame; if (!game && isGame != null) { try { game = isGame(w); } catch { game = true; } }   // unsure = a game
            if (game) return Game;
            if (w.OtherDesktop) return OtherDesktop;
            if (!a.Exists(w.Handle)) return Closed;
            if (!a.CanMove(w.Handle)) return Hidden;
            var cur = a.GetPlace(w.Handle); if (cur == null) return Closed;
            var plan = MonitorMath.Plan(cur, mons, dir); if (plan == null) return NoWay;
            if (!a.SetPlace(w.Handle, plan.Place)) return Refused;
            w.Monitor = plan.To;
            return null;
        }
    }

    public static class AppMarks
    {
        // the shown windows of w's app (the app told apart like in same-app cycling); an app Hallow Switch can't name: just w
        public static List<Win> Of(IEnumerable<Win> shown, Win w)
        {
            if (w == null) return new List<Win>();
            return (shown ?? new Win[0]).Where(x => x == w || SameApp.Same(x, w)).ToList();
        }
    }
}
