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
    }
}
