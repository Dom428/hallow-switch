// Hallow Switch - bringing a window to the front, reliably, and closing one politely (WM_CLOSE - the app may ask to save).
// Windows only lets the foreground app hand the foreground on, so this tries, in order, until the window really is in front:
//   1. restore it if minimized, AllowSetForegroundWindow(any), SetForegroundWindow (works when the switcher has the focus - the
//      hotkey gives it the focus);
//   2. AttachThreadInput to the current foreground thread and the target's thread, BringWindowToTop + SetForegroundWindow, detach;
//   3. the "Alt held" dance: Alt down, SetForegroundWindow, the unused 0xE8 key (so no menu bar opens), Alt up;
//   4. SwitchToThisWindow.
// Tests use RecordingActions: nothing real is switched or closed.
using System;
using System.Collections.Generic;

namespace HallowSwitch
{
    public interface IWindowActions
    {
        bool Exists(IntPtr h);
        IntPtr Foreground();
        bool Iconic(IntPtr h);
        void Restore(IntPtr h);
        void AllowAny();
        bool SetForeground(IntPtr h);
        uint Thread(IntPtr h);
        uint OwnThread();
        bool Attach(uint from, uint to, bool on);
        void BringToTop(IntPtr h);
        void AltDance(Action inside);
        void SwitchTo(IntPtr h);
        bool PostClose(IntPtr h);
        bool Minimize(IntPtr h);              // 1.5: several at once (Ctrl+M) - SW_SHOWMINNOACTIVE, so the switcher keeps the focus
        // 1.4: move to another display (Shift+arrows)
        List<MonitorArea> MonitorAreas();     // MonitorMath.Order: the primary first, then left to right
        WinPlace GetPlace(IntPtr h);          // null = gone
        bool SetPlace(IntPtr h, WinPlace p);
        bool CanMove(IntPtr h);               // 1.6: several at once - false = hidden (moving could show it) or hung (it would hold up the rest)
    }

    public static class Front
    {
        // which step worked ("direct", "attached", "alt", "switchto"), or "gone" / "failed"
        public static string Activate(IWindowActions a, IntPtr h)
        {
            if (h == IntPtr.Zero || !a.Exists(h)) return "gone";
            if (a.Iconic(h)) a.Restore(h);
            a.AllowAny();
            if (a.SetForeground(h) && a.Foreground() == h) return "direct";

            var fg = a.Foreground();
            uint me = a.OwnThread(), fgT = fg == IntPtr.Zero ? 0 : a.Thread(fg), target = a.Thread(h);
            bool at1 = false, at2 = false;
            try
            {
                if (fgT != 0 && fgT != me) at1 = a.Attach(me, fgT, true);
                if (target != 0 && target != me && target != fgT) at2 = a.Attach(me, target, true);
                a.BringToTop(h); a.SetForeground(h);
            }
            finally
            {
                if (at1) a.Attach(me, fgT, false);
                if (at2) a.Attach(me, target, false);
            }
            if (a.Foreground() == h) return "attached";

            a.AltDance(() => a.SetForeground(h));
            if (a.Foreground() == h) return "alt";

            a.SwitchTo(h);
            return a.Foreground() == h ? "switchto" : "failed";
        }

        public static bool Close(IWindowActions a, IntPtr h) { return h != IntPtr.Zero && a.Exists(h) && a.PostClose(h); }
    }

    public class RealActions : IWindowActions
    {
        public bool Exists(IntPtr h) { return Native.IsWindow(h); }
        public IntPtr Foreground() { return Native.GetForegroundWindow(); }
        public bool Iconic(IntPtr h) { return Native.IsIconic(h); }
        public void Restore(IntPtr h) { Native.ShowWindowAsync(h, 9); }
        public void AllowAny() { try { Native.AllowSetForegroundWindow(-1); } catch { } }
        public bool SetForeground(IntPtr h) { return Native.SetForegroundWindow(h); }
        public uint Thread(IntPtr h) { int pid; return Native.GetWindowThreadProcessId(h, out pid); }
        public uint OwnThread() { return Native.GetCurrentThreadId(); }
        public bool Attach(uint from, uint to, bool on) { return Native.AttachThreadInput(from, to, on); }
        public void BringToTop(IntPtr h) { Native.BringWindowToTop(h); }
        public void AltDance(Action inside)
        {
            Native.SendKey(0x12, false);
            try { inside(); }
            finally { Native.SendKey(0xE8, false); Native.SendKey(0xE8, true); Native.SendKey(0x12, true); }
        }
        public void SwitchTo(IntPtr h) { Native.SwitchToThisWindow(h, true); }
        public bool PostClose(IntPtr h) { return Native.PostMessage(h, 0x0010, IntPtr.Zero, IntPtr.Zero); }   // WM_CLOSE
        public bool Minimize(IntPtr h) { return Native.IsWindow(h) && Native.ShowWindowAsync(h, 7); }         // SW_SHOWMINNOACTIVE

        // ---- 1.4: move to another display
        public List<MonitorArea> MonitorAreas()
        {
            var l = new List<MonitorArea>();
            Native.EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, (IntPtr m, IntPtr dc, ref Native.RECT r, IntPtr lp) =>
            {
                var mi = new Native.MONITORINFO { cbSize = System.Runtime.InteropServices.Marshal.SizeOf(typeof(Native.MONITORINFO)) };
                if (Native.GetMonitorInfo(m, ref mi)) l.Add(new MonitorArea { Bounds = mi.rcMonitor, Work = mi.rcWork });
                return true;
            }, IntPtr.Zero);
            return MonitorMath.Order(l);
        }
        public bool CanMove(IntPtr h) { return Native.IsWindowVisible(h) && !Native.IsHungAppWindow(h); }
        static bool ToolWindow(IntPtr h) { return (Native.GetWindowLong(h, -20) & 0x80) != 0; }   // its placement is in screen coordinates
        public WinPlace GetPlace(IntPtr h)
        {
            if (!Native.IsWindow(h)) return null;
            var wp = new Native.WINDOWPLACEMENT { length = System.Runtime.InteropServices.Marshal.SizeOf(typeof(Native.WINDOWPLACEMENT)) };
            if (!Native.GetWindowPlacement(h, ref wp)) return null;
            var mons = MonitorAreas();
            var p = new WinPlace { Maximized = Native.IsZoomed(h), Minimized = Native.IsIconic(h) };
            Native.RECT actual; bool hasActual = Native.GetWindowRect(h, out actual);
            if (!p.Maximized && !p.Minimized && hasActual) p.Rect = actual;   // as it is now (also a window snapped to half the screen)
            else p.Rect = ToolWindow(h) ? wp.rcNormalPosition : MonitorMath.WorkspaceToScreen(wp.rcNormalPosition, MonitorMath.Primary(mons));
            if (hasActual && !p.Minimized) p.Monitor = MonitorMath.IndexOf(actual, mons);
            return p;
        }
        public bool SetPlace(IntPtr h, WinPlace p)
        {
            if (p == null || !Native.IsWindow(h)) return false;
            if (!p.Maximized && !p.Minimized)
                return Native.SetWindowPos(h, IntPtr.Zero, p.Rect.Left, p.Rect.Top, p.Rect.Width, p.Rect.Height, 0x0004 | 0x0010 | 0x0200);   // SWP_NOZORDER | SWP_NOACTIVATE | SWP_NOOWNERZORDER
            // maximized / minimized: move where it restores to, and Windows maximizes it on that display again
            var wp = new Native.WINDOWPLACEMENT { length = System.Runtime.InteropServices.Marshal.SizeOf(typeof(Native.WINDOWPLACEMENT)) };
            if (!Native.GetWindowPlacement(h, ref wp)) return false;
            wp.rcNormalPosition = ToolWindow(h) ? p.Rect : MonitorMath.ScreenToWorkspace(p.Rect, MonitorMath.Primary(MonitorAreas()));
            wp.showCmd = p.Minimized ? 7 : 3;   // SW_SHOWMINNOACTIVE (stays minimized) | SW_SHOWMAXIMIZED
            wp.flags = wp.flags & 0x2;          // keep WPF_RESTORETOMAXIMIZED only
            return Native.SetWindowPlacement(h, ref wp);
        }
    }

    // tests and test mode: records what would have happened; RefuseUntil decides which step "works"
    public class RecordingActions : IWindowActions
    {
        public readonly List<string> Log = new List<string>();
        public readonly HashSet<IntPtr> Alive = new HashSet<IntPtr>(), Minimized = new HashSet<IntPtr>();
        public IntPtr Fg;
        public string WorksAt = "direct";   // direct | attached | alt | switchto | never
        string stage = "direct";
        public bool Exists(IntPtr h) { return Alive.Contains(h); }
        public IntPtr Foreground() { return Fg; }
        public bool Iconic(IntPtr h) { return Minimized.Contains(h); }
        public void Restore(IntPtr h) { Log.Add("restore"); Minimized.Remove(h); }
        public void AllowAny() { Log.Add("allow"); stage = "direct"; }
        public bool SetForeground(IntPtr h)
        {
            Log.Add("setfg@" + stage);
            if (WorksAt == stage) { Fg = h; return true; }
            return false;
        }
        public uint Thread(IntPtr h) { return h == IntPtr.Zero ? 0u : (uint)(h.ToInt64() & 0xFFFF) + 1; }
        public uint OwnThread() { return 1; }
        public bool Attach(uint from, uint to, bool on) { Log.Add(on ? "attach" : "detach"); if (on) stage = "attached"; return true; }
        public void BringToTop(IntPtr h) { Log.Add("top"); }
        public void AltDance(Action inside) { Log.Add("alt-down"); stage = "alt"; inside(); Log.Add("alt-up"); }
        public void SwitchTo(IntPtr h) { Log.Add("switchto"); if (WorksAt == "switchto") Fg = h; }
        public readonly List<IntPtr> Closed = new List<IntPtr>();
        public bool PostClose(IntPtr h) { Log.Add("close"); Closed.Add(h); return true; }
        public readonly List<IntPtr> MinimizedNow = new List<IntPtr>();   // 1.5
        public bool Minimize(IntPtr h) { Log.Add("minimize"); if (!Alive.Contains(h)) return false; MinimizedNow.Add(h); Minimized.Add(h); return true; }

        // 1.4: two made-up 1920x1080 displays side by side (a 40 px taskbar at the bottom); places are only written down here
        public List<MonitorArea> Mons = new List<MonitorArea> { new MonitorArea(0, 0, 1920, 1080, 40), new MonitorArea(1920, 0, 3840, 1080, 40) };
        public readonly Dictionary<IntPtr, WinPlace> Places = new Dictionary<IntPtr, WinPlace>();
        public readonly List<KeyValuePair<IntPtr, WinPlace>> Moved = new List<KeyValuePair<IntPtr, WinPlace>>();
        public List<MonitorArea> MonitorAreas() { return Mons; }
        public readonly HashSet<IntPtr> Hidden = new HashSet<IntPtr>(), Admin = new HashSet<IntPtr>();   // 1.6: made-up hidden windows, and ones Windows refuses to move
        public bool CanMove(IntPtr h) { return !Hidden.Contains(h); }
        public WinPlace GetPlace(IntPtr h)
        {
            if (!Alive.Contains(h)) return null;
            WinPlace p; if (Places.TryGetValue(h, out p)) return p;
            return new WinPlace { Rect = new Native.RECT { Left = 192, Top = 104, Right = 1152, Bottom = 728 }, Minimized = Minimized.Contains(h) };
        }
        public bool SetPlace(IntPtr h, WinPlace p)
        {
            Log.Add("move");
            if (!Alive.Contains(h) || Admin.Contains(h) || p == null) return false;
            Places[h] = p; Moved.Add(new KeyValuePair<IntPtr, WinPlace>(h, p)); return true;
        }
    }
}
