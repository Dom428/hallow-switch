// Hallow Switch - "Replace Alt+Tab" (opt-in, off by default). A low-level keyboard hook (WH_KEYBOARD_LL) that takes Alt+Tab only
// when no game is in front, and passes every other key straight on. Rules:
//   - Keys are never logged, stored or sent anywhere. The hook keeps four booleans (Alt / Shift / Ctrl / Win held) and counters.
//   - A game in front (its exe is in a game library, it covers its whole monitor, or Windows reports full screen / D3D exclusive):
//     Alt+Tab goes to Windows untouched, for as long as Alt stays down.
//   - A game running next to an anti-cheat process: the hook is removed completely (GameGuard.HookWanted), and put back later.
//   - Safety: if the switcher hasn't shown within 450 ms of Alt+Tab (the UI is stuck, or it failed), the Tab is sent again and
//     Windows' own Alt+Tab opens. After 3 failures in a row the hook removes itself until Hallow Switch restarts.
//   - The hook runs on a thread of its own with nothing but a message loop, so a busy window can never slow typing down; Windows
//     also skips a hook that takes too long (LowLevelHooksTimeout).
// HookLogic is the whole decision, with no Windows calls - the tests drive it with made-up key events.
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading;

namespace HallowSwitch
{
    public enum KeyAction { None, Open, OpenBack, Next, Prev, Left, Right, Up, Down, Commit, Cancel, Close }
    public struct HookResult
    {
        public bool Swallow; public KeyAction Action; public bool SendMask;
        public override string ToString() { return (Swallow ? "swallow" : "pass") + (Action != KeyAction.None ? " " + Action : "") + (SendMask ? " mask" : ""); }
    }

    public class HookLogic
    {
        public const int VK_TAB = 0x09, VK_RETURN = 0x0D, VK_SHIFT = 0x10, VK_CONTROL = 0x11, VK_MENU = 0x12, VK_ESCAPE = 0x1B, VK_LEFT = 0x25, VK_UP = 0x26, VK_RIGHT = 0x27, VK_DOWN = 0x28,
            VK_DELETE = 0x2E, VK_Q = 0x51, VK_LWIN = 0x5B, VK_RWIN = 0x5C, VK_LSHIFT = 0xA0, VK_RSHIFT = 0xA1, VK_LCONTROL = 0xA2, VK_RCONTROL = 0xA3, VK_LMENU = 0xA4, VK_RMENU = 0xA5;
        public enum State { Idle, Session, Bypass }
        public State Now = State.Idle;
        bool alt, shift, ctrl, win;
        readonly HashSet<int> swallowedDown = new HashSet<int>();   // a swallowed key's "up" is swallowed too
        public Func<bool> GameInFront = () => false;
        public volatile bool Enabled = true;
        public int Failures, Sessions, GamePasses, Fallbacks;
        public bool GaveUp { get { return Failures >= 3; } }

        static bool IsAlt(int vk) { return vk == VK_MENU || vk == VK_LMENU || vk == VK_RMENU; }
        static bool IsShift(int vk) { return vk == VK_SHIFT || vk == VK_LSHIFT || vk == VK_RSHIFT; }
        static bool IsCtrl(int vk) { return vk == VK_CONTROL || vk == VK_LCONTROL || vk == VK_RCONTROL; }
        static bool IsWin(int vk) { return vk == VK_LWIN || vk == VK_RWIN; }
        static readonly HookResult Pass = new HookResult();
        static HookResult Eat(KeyAction a) { return new HookResult { Swallow = true, Action = a }; }

        // one key event. injected = sent by software (ours or anyone's) - always passed on untouched.
        public HookResult Key(int vk, bool down, bool injected, bool altFlag)
        {
            if (injected) return Pass;
            // modifiers: tracked, always passed on (a swallowed modifier could get stuck)
            if (IsAlt(vk))
            {
                alt = down;
                if (!down)
                {
                    var was = Now; Now = State.Idle; swallowedDown.Clear();
                    if (was == State.Session) return new HookResult { Action = KeyAction.Commit };
                }
                return Pass;
            }
            if (IsShift(vk)) { shift = down; return Pass; }
            if (IsCtrl(vk)) { ctrl = down; return Pass; }
            if (IsWin(vk)) { win = down; return Pass; }

            if (!down) return swallowedDown.Remove(vk) ? Eat(KeyAction.None) : Pass;

            if (Now == State.Session)
            {
                // while the switcher is up, the keys are its own (like Windows' Alt+Tab) - nothing reaches the app behind it
                KeyAction a;
                switch (vk)
                {
                    case VK_TAB: a = shift ? KeyAction.Prev : KeyAction.Next; break;
                    case VK_LEFT: a = KeyAction.Left; break;
                    case VK_RIGHT: a = KeyAction.Right; break;
                    case VK_UP: a = KeyAction.Up; break;
                    case VK_DOWN: a = KeyAction.Down; break;
                    case VK_RETURN: a = KeyAction.Commit; Now = State.Idle; break;
                    case VK_ESCAPE: a = KeyAction.Cancel; Now = State.Idle; break;
                    case VK_DELETE: case VK_Q: a = KeyAction.Close; break;   // 1.5: Q too (Alt held, like Cmd+Tab then Q on a Mac)
                    default: a = KeyAction.None; break;
                }
                swallowedDown.Add(vk);
                return Eat(a);
            }
            if (vk != VK_TAB) return Pass;
            bool altHeld = alt || altFlag;
            if (!altHeld || ctrl || win) return Pass;                    // Tab, Ctrl+Alt+Tab, Win+Tab: Windows'
            if (Now == State.Bypass) return Pass;
            if (!Enabled || GaveUp) return Pass;
            bool game; try { game = GameInFront(); } catch { game = true; }   // when unsure, Windows decides
            if (game) { Now = State.Bypass; GamePasses++; return Pass; }
            Now = State.Session; Sessions++; swallowedDown.Add(vk);
            return new HookResult { Swallow = true, Action = shift ? KeyAction.OpenBack : KeyAction.Open, SendMask = true };
        }
        // the switcher didn't show in time: Windows takes over for the rest of this Alt press. true = re-send the Tab.
        public bool Fallback()
        {
            if (Now != State.Session) return false;
            Now = State.Bypass; Failures++; Fallbacks++; swallowedDown.Clear();
            return alt;
        }
        public void Ack() { Failures = 0; }
    }

    // the real hook: a thread with a message loop, the watchdog, the "menu mask" key
    public class HookHost : IDisposable
    {
        public readonly HookLogic Logic = new HookLogic();
        public Action<KeyAction, int> Act;      // on the hook thread: hand it to the UI (never block here)
        public Action GaveUp;                   // 3 failures: the hook removed itself
        Thread thread; uint threadId; IntPtr hook; Native.LowLevelKeyboardProc proc;
        int session; volatile int acked;
        Timer watchdog;
        public volatile bool Installed;
        public int WatchdogMs = 450;
        const uint WM_QUIT = 0x12, WM_APP_FALLBACK = 0x8001;

        public bool Start()
        {
            if (Paths.TestMode && Environment.GetEnvironmentVariable("HALLOW_SWITCH_HOOK_SMOKE") != "1") return false;   // never in test mode (except the few-ms smoke test)
            if (thread != null) return Installed;
            var ready = new ManualResetEvent(false);
            thread = new Thread(() =>
            {
                threadId = Native.GetCurrentThreadId();
                Native.MSG m; Native.PeekMessage(out m, IntPtr.Zero, 0, 0, 0);   // make the queue
                proc = Callback;
                hook = Native.SetWindowsHookEx(13, proc, Native.GetModuleHandle(null), 0);   // WH_KEYBOARD_LL
                Installed = hook != IntPtr.Zero;
                ready.Set();
                if (!Installed) return;
                while (Native.GetMessage(out m, IntPtr.Zero, 0, 0) > 0)
                {
                    if (m.message == WM_APP_FALLBACK && m.wParam.ToInt32() == Volatile.Read(ref session)) DoFallback();
                }
                Native.UnhookWindowsHookEx(hook); hook = IntPtr.Zero; Installed = false;
            }) { IsBackground = true, Name = "Alt+Tab hook", Priority = ThreadPriority.AboveNormal };
            thread.Start();
            ready.WaitOne(3000);
            return Installed;
        }
        public void Stop()
        {
            var t = thread; if (t == null) return;
            if (watchdog != null) { watchdog.Dispose(); watchdog = null; }
            if (threadId != 0) Native.PostThreadMessage(threadId, WM_QUIT, IntPtr.Zero, IntPtr.Zero);
            t.Join(1500); thread = null; threadId = 0;
        }
        public void Dispose() { Stop(); }

        IntPtr Callback(int code, IntPtr wp, IntPtr lp)
        {
            if (code < 0) return Native.CallNextHookEx(hook, code, wp, lp);
            HookResult r;
            try
            {
                var k = (Native.KBDLLHOOKSTRUCT)Marshal.PtrToStructure(lp, typeof(Native.KBDLLHOOKSTRUCT));
                int msg = wp.ToInt32(); bool down = msg == 0x100 || msg == 0x104;
                bool injected = (k.flags & 0x10) != 0 || k.dwExtraInfo == Native.OurTag;
                r = Logic.Key((int)k.vkCode, down, injected, (k.flags & 0x20) != 0);
            }
            catch { r = new HookResult(); }   // never let a bug eat a key
            if (r.Action != KeyAction.None)
            {
                int id = Volatile.Read(ref session);
                if (r.Action == KeyAction.Open || r.Action == KeyAction.OpenBack) { id = Interlocked.Increment(ref session); StartWatchdog(id); }
                try { var a = Act; if (a != null) a(r.Action, id); } catch { }
            }
            if (r.SendMask) { try { Native.SendKey(0xE8, false); Native.SendKey(0xE8, true); } catch { } }   // the app behind never sees a lone Alt (no menu bar)
            return r.Swallow ? new IntPtr(1) : Native.CallNextHookEx(hook, code, wp, lp);
        }
        void StartWatchdog(int id)
        {
            if (watchdog != null) watchdog.Dispose();
            watchdog = new Timer(_ => { if (acked != id && threadId != 0) Native.PostThreadMessage(threadId, WM_APP_FALLBACK, new IntPtr(id), IntPtr.Zero); }, null, WatchdogMs, Timeout.Infinite);
        }
        // the UI showed the switcher for this session
        public void Ack(int id) { acked = id; Logic.Ack(); }
        // the UI couldn't show it: Windows' Alt+Tab now
        public void Fail(int id) { if (threadId != 0) Native.PostThreadMessage(threadId, WM_APP_FALLBACK, new IntPtr(id), IntPtr.Zero); }
        public bool IsCurrent(int id) { return id == Volatile.Read(ref session) && Logic.Now == HookLogic.State.Session; }
        void DoFallback()
        {
            if (Logic.Fallback()) { try { Native.SendKey(0x09, false); Native.SendKey(0x09, true); } catch { } }
            try { var a = Act; if (a != null) a(KeyAction.Cancel, session); } catch { }
            if (Logic.GaveUp) { var g = GaveUp; if (g != null) try { g(); } catch { } Native.PostThreadMessage(threadId, WM_QUIT, IntPtr.Zero, IntPtr.Zero); }
        }

        // developer smoke test: the hook in, everything passed on, out again after `ms` (no key is looked at beyond the pass-through)
        public static bool SmokeTest(int ms, out bool removed)
        {
            var h = new HookHost(); h.Logic.Enabled = false; removed = false;
            bool ok = h.Start();
            Thread.Sleep(ms);
            h.Stop(); removed = !h.Installed && h.thread == null;
            return ok;
        }
    }
}
