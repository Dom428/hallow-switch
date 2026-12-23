// Hallow Switch 1.2 - things remembered while Switch runs, in memory only (like the recently-used order, they're never saved, never in
// status.json and never over the family pipe - window titles stay inside Hallow Switch):
//   - pinned windows: your favourite windows go to the top of the list, in the order you pinned them, until they close;
//   - recently closed windows: the title and app of windows that closed while Switch ran (newest first, at most 20), so you can
//     start the app again. Only the app is started - a window's contents can't come back, and nothing about it was kept.
// 1.3: a pin also remembers the window's app by its exe name (settings.json - the exe name only), so that app's windows sort first
// again after a restart; hidden apps are exe names too.
using System;
using System.Collections.Generic;
using System.Linq;

namespace HallowSwitch
{
    public class WindowPins
    {
        readonly List<IntPtr> order = new List<IntPtr>();
        public const int Max = 12;
        public int Count { get { return order.Count; } }
        public bool IsPinned(IntPtr h) { return order.Contains(h); }
        // true = pinned now, false = unpinned, null = there are Max already
        public bool? Toggle(IntPtr h)
        {
            if (h == IntPtr.Zero) return null;
            if (order.Remove(h)) return false;
            if (order.Count >= Max) return null;
            order.Add(h); return true;
        }
        public void Forget(IntPtr h) { order.Remove(h); }
        // 1.5: a new order (drag / Ctrl+Shift+arrows) - each window once, at most Max
        public void SetOrder(IEnumerable<IntPtr> handles)
        {
            var r = new List<IntPtr>();
            foreach (var h in handles ?? new IntPtr[0]) if (h != IntPtr.Zero && !r.Contains(h) && r.Count < Max) r.Add(h);
            order.Clear(); order.AddRange(r);
        }
        public List<IntPtr> Order { get { return order.ToList(); } }
        public void Prune(ICollection<IntPtr> alive) { order.RemoveAll(h => !alive.Contains(h)); }
        // pinned windows first (in the order they were pinned), then the rest as they were; Order is renumbered
        public List<Win> Apply(List<Win> list) { return Apply(list, null); }
        // 1.3: then the windows of pinned apps (exe names, saved - in the order the apps were pinned, recently used inside each)
        public List<Win> Apply(List<Win> list, IList<string> apps)
        {
            var pinned = order.Select(h => list.FirstOrDefault(w => w.Handle == h)).Where(w => w != null).ToList();
            if (apps != null)
                foreach (var a in apps.ToList())
                    foreach (var w in list) if (!pinned.Contains(w) && AppIds.Of(w) == a) pinned.Add(w);
            var r = pinned.Concat(list.Where(w => !pinned.Contains(w))).ToList();
            for (int i = 0; i < r.Count; i++) { r[i].Order = i; r[i].Pinned = i < pinned.Count; }
            return r;
        }
    }

    // 1.3: an app is known by its exe name only ("notepad.exe", lower case) - that's all that is ever saved about it
    public static class AppIds
    {
        public static string Of(Win w)
        {
            if (w == null) return null;
            if (!string.IsNullOrEmpty(w.ExePath)) { try { return Normalize(System.IO.Path.GetFileName(w.ExePath)); } catch { } }
            return Normalize(w.ProcessName);
        }
        // a plain file name, lower case, ending in .exe; null for anything else (a path, a title-like text, nothing)
        public static string Normalize(string name)
        {
            if (string.IsNullOrWhiteSpace(name)) return null;
            var n = name.Trim().ToLowerInvariant();
            if (n.IndexOfAny(new[] { '\\', '/', ':', '"', '<', '>', '|', '?', '*' }) >= 0 || n.Length > 120) return null;
            if (!n.EndsWith(".exe", StringComparison.Ordinal)) n += ".exe";
            return n.Length > 4 ? n : null;
        }
    }

    public class ClosedWin
    {
        public string Title = "", AppName = "", ProcessName = "", ExePath;
        public DateTime When;
        public string FakeColor;   // --snap: the made-up app's colour for its icon
        public override string ToString() { return "closed window"; }   // never the title
    }

    public class ClosedLog
    {
        public const int Max = 20;
        readonly Dictionary<IntPtr, Win> known = new Dictionary<IntPtr, Win>();
        readonly List<ClosedWin> items = new List<ClosedWin>();
        public int Count { get { lock (items) return items.Count; } }
        public int Known { get { return known.Count; } }
        public List<ClosedWin> Items { get { lock (items) return items.ToList(); } }

        // the windows open now (their titles and apps, kept so that if one closes we know what it was)
        public void Observe(IEnumerable<Win> open)
        {
            foreach (var w in open) if (w != null && w.Handle != IntPtr.Zero && !string.IsNullOrWhiteSpace(w.Title)) known[w.Handle] = w;
        }
        // which known windows are gone (exists = false) - those go on the list; returns how many
        public int Check(Func<IntPtr, bool> exists, DateTime now)
        {
            int n = 0;
            foreach (var kv in known.ToList())
            {
                bool alive; try { alive = exists(kv.Key); } catch { alive = true; }
                if (alive) continue;
                known.Remove(kv.Key); Add(kv.Value, now); n++;
            }
            return n;
        }
        public void Add(Win w, DateTime now)
        {
            if (w == null) return;
            var c = new ClosedWin { Title = w.Title ?? "", AppName = string.IsNullOrEmpty(w.AppName) ? w.ProcessName ?? "" : w.AppName, ProcessName = w.ProcessName ?? "", ExePath = w.ExePath ?? (w.FakeColor != null && !string.IsNullOrEmpty(w.ProcessName) ? @"C:\Program Files\Sample\" + w.ProcessName + ".exe" : null), When = now, FakeColor = w.FakeColor };   // a made-up window: a made-up exe (only ever recorded)
            lock (items)
            {
                items.Insert(0, c);
                if (items.Count > Max) items.RemoveRange(Max, items.Count - Max);
            }
        }
        public void Remove(ClosedWin c) { lock (items) items.Remove(c); }
        public void Clear() { lock (items) items.Clear(); }
        // the ones that match a search (title or app, fuzzy like the window list); all of them for an empty search
        public List<ClosedWin> Find(string query, int max)
        {
            var l = Items;
            if (!string.IsNullOrWhiteSpace(query))
                l = l.Select(c => new { c, s = Fuzzy.Match(query, new Win { Title = c.Title, AppName = c.AppName, ProcessName = c.ProcessName }) }).Where(x => x.s >= 0).OrderByDescending(x => x.s).Select(x => x.c).ToList();
            return l.Take(max).ToList();
        }
        public static string Ago(DateTime when, DateTime now)
        {
            var m = (int)Math.Max(0, (now - when).TotalMinutes);
            return m < 1 ? "just now" : m < 60 ? m + " min ago" : m < 1440 ? (m / 60) + " h ago" : when.ToString("d MMM HH:mm", System.Globalization.CultureInfo.InvariantCulture);
        }
    }
}
