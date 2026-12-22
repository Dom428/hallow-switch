// Hallow Switch 1.4 - the pure parts of three new things (no Windows calls here, so the tests can check them on made-up windows and
// made-up monitors):
//   - same-app cycling (Alt+Shift+`): which windows belong to the app in front, in recently-used order, and which one starts selected;
//   - close all of an app (Shift+Delete): which windows that is, and when it's refused - games (the app's own game detection) and
//     Hallow's own apps are never offered; closing is always a normal WM_CLOSE per window, never a killed process;
//   - move to a monitor (Shift+arrows): which display is "to the left / right / above / below", and where the window lands there
//     (the same relative position and size in the new work area; a maximized window is maximized again on the new display).
using System;
using System.Collections.Generic;
using System.Linq;

namespace HallowSwitch
{
    // ================================================================ same-app cycling
    public class SameAppPlan
    {
        public List<Win> Windows = new List<Win>();   // the app's windows, most recently used first
        public int Start;                             // which one starts selected
        public string App = "";                       // the app's name for the popup ("Writer")
        public Win Front;                             // the window the app was picked by
    }

    public static class SameApp
    {
        // one app = one exe (by file name, like hidden / pinned apps). A store app whose frame couldn't be matched to its app (the
        // frame host is the process) is told apart by its app name, so two different store apps don't count as one.
        public static string Key(Win w)
        {
            if (w == null) return null;
            var pn = (w.ProcessName ?? "").ToLowerInvariant();
            if (pn == "applicationframehost") return string.IsNullOrEmpty(w.AppName) ? null : "frame:" + w.AppName.ToLowerInvariant();
            return AppIds.Of(w);
        }
        public static bool Same(Win a, Win b) { var ka = Key(a); return ka != null && ka == Key(b); }
        public static string Label(Win w)
        {
            if (w == null) return "";
            if (!string.IsNullOrEmpty(w.AppName)) return w.AppName;
            return string.IsNullOrEmpty(w.ProcessName) ? (w.Title ?? "") : w.ProcessName;
        }

        // mruOrdered: the list, most recently used first. front: the window in front (else the most recently used one counts).
        // dir: 1 = forward (the app's previous window starts selected, like Alt+Tab), -1 = backward (its oldest). null = no app.
        public static SameAppPlan Plan(List<Win> mruOrdered, IntPtr front, int dir)
        {
            if (mruOrdered == null || mruOrdered.Count == 0) return null;
            var f = front == IntPtr.Zero ? null : mruOrdered.FirstOrDefault(w => w.Handle == front);
            if (f == null) f = mruOrdered[0];
            var key = Key(f);
            if (key == null) return null;
            var p = new SameAppPlan { Front = f, App = Label(f) };
            p.Windows = mruOrdered.Where(w => Key(w) == key).ToList();
            int at = p.Windows.IndexOf(f);
            if (p.Windows.Count <= 1) p.Start = 0;
            else if (at == 0) p.Start = dir < 0 ? p.Windows.Count - 1 : 1;
            else p.Start = 0;   // the app's window in front isn't the newest one: start on the newest
            return p;
        }

        // the windows a cycle visits from the start, `steps` presses of the key (for tests and the docs: it wraps, never leaves the app)
        public static List<Win> Visits(SameAppPlan p, int steps, int dir)
        {
            var r = new List<Win>();
            if (p == null || p.Windows.Count == 0) return r;
            int n = p.Windows.Count, i = p.Start;
            r.Add(p.Windows[i]);
            for (int s = 0; s < steps; s++) { i = ((i + dir) % n + n) % n; r.Add(p.Windows[i]); }
            return r;
        }

        // what a press of a hotkey does. sameAppKey = Alt+Shift+` (else Alt+`)
        public enum Press { Open, OpenSameApp, Next, Prev, Widen }
        public static Press OnKey(bool showing, bool showingSameApp, bool sameAppKey)
        {
            if (!showing) return sameAppKey ? Press.OpenSameApp : Press.Open;
            if (showingSameApp) return sameAppKey ? Press.Next : Press.Widen;   // Alt+` while one app is shown: all windows again
            return sameAppKey ? Press.Prev : Press.Next;                        // Shift+` in the full list still moves back
        }
    }

    // ================================================================ close all of an app
    public class CloseAllPlan
    {
        public List<Win> Windows = new List<Win>();
        public string App = "";
        public string Refused;   // why not (null = it may ask)
    }

    public static class CloseAll
    {
        // Hallow's own apps (Hub, Find, Mixer, ...): exe names starting with "hallow", or an app name "Hallow ..."
        public static bool IsHallow(Win w)
        {
            if (w == null) return false;
            var id = AppIds.Of(w) ?? "";
            if (id.StartsWith("hallow", StringComparison.Ordinal)) return true;
            var n = (w.AppName ?? "").Trim();
            return n.Equals("Hallow", StringComparison.OrdinalIgnoreCase) || n.StartsWith("Hallow ", StringComparison.OrdinalIgnoreCase);
        }

        // every window of target's app in the list (in the list's order); refused for games, Hallow apps and unknown apps
        public static CloseAllPlan Plan(IEnumerable<Win> list, Win target, Func<Win, bool> isGame)
        {
            var p = new CloseAllPlan();
            if (target == null) { p.Refused = "Pick a window first."; return p; }
            p.App = SameApp.Label(target);
            var key = SameApp.Key(target);
            if (key == null) { p.Refused = "Hallow Switch doesn't know which app that is, so it won't close its windows together."; return p; }
            p.Windows = (list ?? new List<Win>()).Where(w => SameApp.Key(w) == key).ToList();
            if (!p.Windows.Contains(target)) p.Windows.Insert(0, target);
            if (p.Windows.Any(IsHallow)) { p.Refused = "Hallow apps aren't closed from here - use their own Quit."; p.Windows.Clear(); return p; }
            Func<Win, bool> game = w => w.IsGame || (isGame != null && SafeGame(isGame, w));
            if (p.Windows.Any(game)) { p.Refused = p.App + " looks like a game, so its windows are never closed all at once. Delete closes one (and asks first)."; p.Windows.Clear(); return p; }
            return p;
        }
        static bool SafeGame(Func<Win, bool> isGame, Win w) { try { return isGame(w); } catch { return true; } }   // unsure = a game

        public static string Question(CloseAllPlan p)
        {
            if (p == null || p.Windows.Count == 0) return "";
            var app = Short(p.App);
            return (p.Windows.Count == 1 ? "Close the only " + app + " window?" : "Close all " + p.Windows.Count + " " + app + " windows?")
                + " Each gets a normal close, so " + app + " can still ask to save.";
        }
        static string Short(string s) { s = s ?? ""; return s.Length > 32 ? s.Substring(0, 31) + "…" : s; }
    }

    // ================================================================ move to another monitor
    public class MonitorArea
    {
        public Native.RECT Bounds, Work;
        public MonitorArea() { }
        public MonitorArea(int l, int t, int r, int b, int workBottomCut)
        {
            Bounds = new Native.RECT { Left = l, Top = t, Right = r, Bottom = b };
            Work = new Native.RECT { Left = l, Top = t, Right = r, Bottom = b - workBottomCut };
        }
    }
    // where a window is: its restored rectangle in screen pixels (for a maximized / minimized window, where it goes when restored)
    public class WinPlace
    {
        public Native.RECT Rect;
        public bool Maximized, Minimized;
        public int Monitor = -1;   // the display it's on now if known (a maximized window's restore rectangle can be elsewhere)
    }
    public class MovePlan { public int From, To; public WinPlace Place; }

    public static class MonitorMath
    {
        // the order the rest of Switch uses: the primary display (at 0,0) first, then left to right, top to bottom
        public static List<MonitorArea> Order(IEnumerable<MonitorArea> mons)
        {
            return (mons ?? new MonitorArea[0]).OrderBy(m => m.Bounds.Left == 0 && m.Bounds.Top == 0 ? 0 : 1).ThenBy(m => m.Bounds.Left).ThenBy(m => m.Bounds.Top).ToList();
        }
        static long Overlap(Native.RECT a, Native.RECT b)
        {
            long w = Math.Min(a.Right, b.Right) - Math.Max(a.Left, b.Left), h = Math.Min(a.Bottom, b.Bottom) - Math.Max(a.Top, b.Top);
            return w > 0 && h > 0 ? w * h : 0;
        }
        static double Cx(Native.RECT r) { return (r.Left + r.Right) / 2.0; }
        static double Cy(Native.RECT r) { return (r.Top + r.Bottom) / 2.0; }
        // the display a rectangle is mostly on (none at all: the nearest one)
        public static int IndexOf(Native.RECT r, List<MonitorArea> mons)
        {
            if (mons == null || mons.Count == 0) return -1;
            int best = -1; long most = 0;
            for (int i = 0; i < mons.Count; i++) { var o = Overlap(r, mons[i].Bounds); if (o > most) { most = o; best = i; } }
            if (best >= 0) return best;
            double bd = double.MaxValue;
            for (int i = 0; i < mons.Count; i++)
            {
                double dx = Cx(r) - Cx(mons[i].Bounds), dy = Cy(r) - Cy(mons[i].Bounds), d = dx * dx + dy * dy;
                if (d < bd) { bd = d; best = i; }
            }
            return best;
        }
        // the display in that direction (nearest by centre, the side-ways offset counting double); none that way: around the other
        // end (so with two displays both Shift+Left and Shift+Right go to the other one). -1 = only one display.
        public static int Neighbour(List<MonitorArea> mons, int from, KeyAction dir)
        {
            if (mons == null || mons.Count < 2 || from < 0 || from >= mons.Count) return -1;
            bool horiz = dir == KeyAction.Left || dir == KeyAction.Right;
            int sign = dir == KeyAction.Right || dir == KeyAction.Down ? 1 : -1;
            if (!horiz && dir != KeyAction.Up && dir != KeyAction.Down) return -1;
            var f = mons[from].Bounds;
            int best = -1; double bd = double.MaxValue;
            for (int i = 0; i < mons.Count; i++)
            {
                if (i == from) continue;
                var m = mons[i].Bounds;
                double along = horiz ? Cx(m) - Cx(f) : Cy(m) - Cy(f), side = horiz ? Cy(m) - Cy(f) : Cx(m) - Cx(f);
                if (along * sign <= 0) continue;
                double d = Math.Abs(along) + 2 * Math.Abs(side);
                if (d < bd) { bd = d; best = i; }
            }
            if (best >= 0) return best;
            // wrap: the farthest the other way (Right past the last display = the leftmost), nearest row / column first
            double far = double.MinValue, bs = double.MaxValue;
            for (int i = 0; i < mons.Count; i++)
            {
                if (i == from) continue;
                var m = mons[i].Bounds;
                double along = -(horiz ? Cx(m) - Cx(f) : Cy(m) - Cy(f)) * sign, side = Math.Abs(horiz ? Cy(m) - Cy(f) : Cx(m) - Cx(f));
                if (along > far + 0.5 || (Math.Abs(along - far) <= 0.5 && side < bs)) { far = along; bs = side; best = i; }
            }
            return best;
        }
        // the same relative position and size in the other work area (a window 10% from the left edge and half as wide as the work
        // area stays so), kept inside the new work area
        public static Native.RECT Carry(Native.RECT r, Native.RECT from, Native.RECT to)
        {
            double fw = Math.Max(1, from.Width), fh = Math.Max(1, from.Height);
            int w = (int)Math.Round(r.Width / fw * to.Width), h = (int)Math.Round(r.Height / fh * to.Height);
            w = Math.Max(1, Math.Min(w, to.Width)); h = Math.Max(1, Math.Min(h, to.Height));
            int left = to.Left + (int)Math.Round((r.Left - from.Left) / fw * to.Width), top = to.Top + (int)Math.Round((r.Top - from.Top) / fh * to.Height);
            left = Math.Max(to.Left, Math.Min(left, to.Right - w)); top = Math.Max(to.Top, Math.Min(top, to.Bottom - h));
            return new Native.RECT { Left = left, Top = top, Right = left + w, Bottom = top + h };
        }
        // the whole move: from the display it's on to the one in that direction; null = nowhere to go
        public static MovePlan Plan(WinPlace cur, List<MonitorArea> mons, KeyAction dir)
        {
            if (cur == null || mons == null || mons.Count < 2) return null;
            int from = cur.Monitor >= 0 && cur.Monitor < mons.Count ? cur.Monitor : IndexOf(cur.Rect, mons);
            int to = Neighbour(mons, from, dir);
            if (from < 0 || to < 0) return null;
            // a restore rectangle that isn't on the display the window is on (maximized elsewhere) is carried from where it is
            int rectOn = IndexOf(cur.Rect, mons);
            var src = rectOn >= 0 ? mons[rectOn].Work : mons[from].Work;
            return new MovePlan { From = from, To = to, Place = new WinPlace { Rect = Carry(cur.Rect, src, mons[to].Work), Maximized = cur.Maximized, Minimized = cur.Minimized, Monitor = to } };
        }
        // GetWindowPlacement's restore rectangle is in "workspace" coordinates (from the primary display's work area) - except for
        // tool windows. primary = the display at 0,0.
        public static Native.RECT WorkspaceToScreen(Native.RECT r, MonitorArea primary)
        {
            int dx = primary == null ? 0 : primary.Work.Left - primary.Bounds.Left, dy = primary == null ? 0 : primary.Work.Top - primary.Bounds.Top;
            return new Native.RECT { Left = r.Left + dx, Top = r.Top + dy, Right = r.Right + dx, Bottom = r.Bottom + dy };
        }
        public static Native.RECT ScreenToWorkspace(Native.RECT r, MonitorArea primary)
        {
            int dx = primary == null ? 0 : primary.Work.Left - primary.Bounds.Left, dy = primary == null ? 0 : primary.Work.Top - primary.Bounds.Top;
            return new Native.RECT { Left = r.Left - dx, Top = r.Top - dy, Right = r.Right - dx, Bottom = r.Bottom - dy };
        }
        public static MonitorArea Primary(List<MonitorArea> mons) { return mons == null ? null : mons.FirstOrDefault(m => m.Bounds.Left == 0 && m.Bounds.Top == 0) ?? mons.FirstOrDefault(); }
    }
}
