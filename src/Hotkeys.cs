// Hallow Switch - the switcher's hotkey (RegisterHotKey). Default Alt+` - the key under Esc, the "other windows" key macOS made
// familiar. Windows 11 doesn't use it, and neither do the Hallow apps (Find: Alt+Space / Ctrl+Alt+Space; Capture: Ctrl+PrtSc,
// Ctrl+Shift+PrtSc, Ctrl+Alt+PrtSc, Ctrl+Alt+V; Mixer: Ctrl+Alt+PageUp / PageDown / Up / Down / M / O / 0-9; Clips: Ctrl+Alt+P).
// "`" always means the key under Esc, whatever the keyboard layout calls it (scan code 0x29); on a Japanese keyboard that key is
// Hankaku/Zenkaku (Alt+it switches the input method), so it's never taken there and the fallback is used instead.
// When another app already holds Alt+`, Ctrl+Alt+` is tried, and Settings says so. In test mode no hotkey is ever registered.
// Alt+Tab itself is never a hotkey - "Replace Alt+Tab" in Settings is the (opt-in) way to take it.
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Input;
using System.Windows.Interop;

namespace HallowSwitch
{
    public struct Hotkey
    {
        public const uint Alt = 1, Ctrl = 2, Shift = 4, Win = 8, NoRepeat = 0x4000;
        public uint Mods, Vk;
        public bool IsNone { get { return Vk == 0; } }
        public Hotkey(uint mods, uint vk) { Mods = mods; Vk = vk; }

        // the key under Esc on this keyboard (tests replace it)
        public static Func<uint> UnderEsc = () => { try { var v = Native.MapVirtualKey(0x29, 1); return v == 0 ? 0xC0u : v; } catch { return 0xC0; } };
        // input-method keys (Japanese / Korean): never a hotkey
        public static bool ImeKey(uint vk) { return vk == 0x15 || vk == 0x19 || (vk >= 0xF0 && vk <= 0xF6) || vk == 0xE5; }

        static readonly Dictionary<string, uint> Named = new Dictionary<string, uint>(StringComparer.OrdinalIgnoreCase) {
            { "PrtSc", 0x2C }, { "PrintScreen", 0x2C }, { "Pause", 0x13 }, { "Space", 0x20 }, { "PageUp", 0x21 }, { "PageDown", 0x22 }, { "End", 0x23 }, { "Home", 0x24 },
            { "Left", 0x25 }, { "Up", 0x26 }, { "Right", 0x27 }, { "Down", 0x28 }, { "Insert", 0x2D }, { "Delete", 0x2E }, { "ScrollLock", 0x91 }, { "Enter", 0x0D }, { "Tab", 0x09 },
            { "Esc", 0x1B }, { "Num0", 0x60 }, { "Num1", 0x61 }, { "Num2", 0x62 }, { "Num3", 0x63 }, { "Num4", 0x64 }, { "Num5", 0x65 }, { "Num6", 0x66 }, { "Num7", 0x67 }, { "Num8", 0x68 }, { "Num9", 0x69 },
        };
        // "Alt+`" -> hotkey; "" or unknown -> none
        public static Hotkey Parse(string text)
        {
            var h = new Hotkey();
            if (string.IsNullOrWhiteSpace(text)) return h;
            uint mods = 0; string key = null;
            foreach (var raw in text.Split('+'))
            {
                var p = raw.Trim(); if (p.Length == 0) continue;
                if (p.Equals("Ctrl", StringComparison.OrdinalIgnoreCase) || p.Equals("Control", StringComparison.OrdinalIgnoreCase)) mods |= Ctrl;
                else if (p.Equals("Alt", StringComparison.OrdinalIgnoreCase)) mods |= Alt;
                else if (p.Equals("Shift", StringComparison.OrdinalIgnoreCase)) mods |= Shift;
                else if (p.Equals("Win", StringComparison.OrdinalIgnoreCase)) mods |= Win;
                else if (key == null) key = p; else return new Hotkey();
            }
            var vk = VkOf(key); if (vk == 0) return new Hotkey();
            return new Hotkey(mods, vk);
        }
        public static uint VkOf(string key)
        {
            if (string.IsNullOrEmpty(key)) return 0;
            if (key == "`") { var u = UnderEsc(); return ImeKey(u) ? 0 : u; }
            uint v; if (Named.TryGetValue(key, out v)) return v;
            if (key.Length == 1) { var c = char.ToUpperInvariant(key[0]); if ((c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9')) return c; return 0; }
            int f; if ((key[0] == 'F' || key[0] == 'f') && int.TryParse(key.Substring(1), out f) && f >= 1 && f <= 24) return (uint)(0x6F + f);
            return 0;
        }
        public static string KeyName(uint vk)
        {
            if (vk != 0 && vk == UnderEsc() && !ImeKey(vk)) return "`";
            foreach (var kv in Named) if (kv.Value == vk && kv.Key != "PrintScreen") return kv.Key;
            if ((vk >= 'A' && vk <= 'Z') || (vk >= '0' && vk <= '9')) return ((char)vk).ToString();
            if (vk >= 0x70 && vk <= 0x87) return "F" + (vk - 0x6F);
            return null;
        }
        public override string ToString()
        {
            if (IsNone) return "";
            var k = KeyName(Vk); if (k == null) return "";
            var sb = new StringBuilder();
            if ((Mods & Ctrl) != 0) sb.Append("Ctrl+"); if ((Mods & Alt) != 0) sb.Append("Alt+"); if ((Mods & Shift) != 0) sb.Append("Shift+"); if ((Mods & Win) != 0) sb.Append("Win+");
            return sb.Append(k).ToString();
        }
        // from a WPF key press (the settings recorder); none for a lone modifier
        public static Hotkey FromKey(Key key, ModifierKeys mods)
        {
            if (key == Key.LeftCtrl || key == Key.RightCtrl || key == Key.LeftAlt || key == Key.RightAlt || key == Key.LeftShift || key == Key.RightShift || key == Key.LWin || key == Key.RWin || key == Key.None) return new Hotkey();
            uint vk = (uint)KeyInterop.VirtualKeyFromKey(key);
            if (KeyName(vk) == null) return new Hotkey();
            uint m = 0;
            if ((mods & ModifierKeys.Control) != 0) m |= Ctrl; if ((mods & ModifierKeys.Alt) != 0) m |= Alt; if ((mods & ModifierKeys.Shift) != 0) m |= Shift; if ((mods & ModifierKeys.Windows) != 0) m |= Win;
            return new Hotkey(m, vk);
        }
        // keys Windows (or a sibling's defining key) keeps
        public static string ReservedReason(Hotkey h)
        {
            if (h.IsNone) return null;
            if (h.Vk == 0x09 && (h.Mods & Alt) != 0) return "Alt+Tab is Windows' own switcher - turn on \"Replace Alt+Tab\" instead";
            if (h.Vk == 0x09 && (h.Mods & Win) != 0) return "Win+Tab is Windows' Task View";
            if (h.Vk == 0x1B && (h.Mods & (Alt | Ctrl)) != 0) return h + " is Windows'";
            if (h.Vk == 0x20 && h.Mods == Alt) return "Alt+Space is Hallow Find's search key (and Windows' window menu)";
            if ((h.Mods & Win) != 0) return "Windows keeps Win+ combinations for itself";
            if (h.Mods == Alt && h.Vk == 0x2C) return "Alt+PrtSc is Windows' copy of the active window";
            if (h.Mods == Alt && h.Vk == 0x73) return "Alt+F4 closes windows";
            if (h.Mods == 0 && h.Vk != 0x2C && (h.Vk < 0x70 || h.Vk > 0x87) && h.Vk != 0x13 && h.Vk != 0x91) return "a key on its own would stop typing it - add Ctrl, Alt or Shift";
            return null;
        }
    }

    public static class Hotkeys
    {
        public const string Default = "Alt+`", Fallback = "Ctrl+Alt+`";
        // keys the sibling apps use by default - warned about in the recorder
        public static readonly Dictionary<string, string> Family = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) {
            { "Alt+Space", "Hallow Find" }, { "Ctrl+Alt+Space", "Hallow Find" },
            { "Ctrl+Alt+PageUp", "Hallow Mixer" }, { "Ctrl+Alt+PageDown", "Hallow Mixer" }, { "Ctrl+Alt+Up", "Hallow Mixer" }, { "Ctrl+Alt+Down", "Hallow Mixer" },
            { "Ctrl+Alt+M", "Hallow Mixer" }, { "Ctrl+Alt+O", "Hallow Mixer" }, { "Ctrl+Alt+V", "Hallow Capture" }, { "Ctrl+PrtSc", "Hallow Capture" },
            { "Ctrl+Shift+PrtSc", "Hallow Capture" }, { "Ctrl+Alt+PrtSc", "Hallow Capture" }, { "Ctrl+Alt+P", "Hallow Clips" } };
        // 1.4: the same-app key for a switcher key: the same key with Shift added (none if it has Shift already)
        public static Hotkey SameAppFor(Hotkey k)
        {
            if (k.IsNone || (k.Mods & Hotkey.Shift) != 0) return new Hotkey();
            return new Hotkey(k.Mods | Hotkey.Shift, k.Vk);
        }
        public static string FamilyClash(string key)
        {
            string app; if (Family.TryGetValue(key ?? "", out app)) return key + " is " + app + "'s";
            var h = Hotkey.Parse(key); if (h.Mods == (Hotkey.Ctrl | Hotkey.Alt) && h.Vk >= '0' && h.Vk <= '9') return key + " is Hallow Mixer's (presets)";
            return null;
        }
        // why a key can't be the switcher key (null = fine)
        public static string Refuse(Hotkey h)
        {
            if (h.IsNone) return null;
            return Hotkey.ReservedReason(h) ?? (TypesSomething(h) ? h + " types a character on your keyboard" : null);
        }

        [DllImport("user32.dll")] static extern int ToUnicodeEx(uint vk, uint scan, byte[] state, StringBuilder buf, int size, uint flags, IntPtr layout);
        [DllImport("user32.dll")] static extern IntPtr GetKeyboardLayout(uint thread);
        public static Func<Hotkey, bool> TypesForTests;
        // Ctrl+Alt+<key> types a character on some keyboards (AltGr): never take it then
        public static bool TypesSomething(Hotkey h)
        {
            if (TypesForTests != null) return TypesForTests(h);
            if ((h.Mods & (Hotkey.Ctrl | Hotkey.Alt)) != (Hotkey.Ctrl | Hotkey.Alt) || (h.Mods & Hotkey.Win) != 0 || h.Vk == 0x20) return false;
            try
            {
                var st = new byte[256]; st[0x11] = 0x80; st[0x12] = 0x80; if ((h.Mods & Hotkey.Shift) != 0) st[0x10] = 0x80;
                var sb = new StringBuilder(8);
                return ToUnicodeEx(h.Vk, 0, st, sb, sb.Capacity, 4, GetKeyboardLayout(0)) != 0;
            }
            catch { return false; }
        }
    }

    // registers the switcher key on a message window; nothing at all in test mode
    public class HotkeyHost : IDisposable
    {
        [DllImport("user32.dll", SetLastError = true)] static extern bool RegisterHotKey(IntPtr h, int id, uint mods, uint vk);
        [DllImport("user32.dll")] static extern bool UnregisterHotKey(IntPtr h, int id);
        readonly HwndSource src; bool registered, registered2;
        public string Active;        // the key that works now ("" = none)
        public bool UsedFallback;    // Alt+` was taken (or can't be used on this keyboard), Ctrl+Alt+` is used
        public string Problem;       // what to say in Settings (null = all good)
        public Hotkey Key;           // the registered one
        public event Action Pressed;
        // 1.4: same-app cycling - Shift + the switcher key (Alt+Shift+` by default) on a second id
        public string SameAppActive = "";   // "" = none
        public string SameAppProblem;       // null = fine (or switched off)
        public Hotkey SameAppKey;
        public event Action PressedSameApp;
        // tests: pretend these keys are held by another app (so the fallback can be tested without registering anything)
        public static Func<Hotkey, bool> TryRegisterForTests;
        public HotkeyHost()
        {
            if (Paths.TestMode) return;
            src = new HwndSource(new HwndSourceParameters("HallowSwitchHotkeys") { Width = 0, Height = 0, WindowStyle = 0, ParentWindow = new IntPtr(-3) });
            src.AddHook(Hook);
        }
        IntPtr Hook(IntPtr h, int msg, IntPtr wp, IntPtr lp, ref bool handled)
        {
            if (msg == 0x0312 && wp.ToInt32() == 1) { handled = true; var p = Pressed; if (p != null) p(); }
            if (msg == 0x0312 && wp.ToInt32() == 2) { handled = true; var p2 = PressedSameApp; if (p2 != null) p2(); }
            return IntPtr.Zero;
        }
        bool Try(Hotkey hk) { return Try(hk, 1); }
        bool Try(Hotkey hk, int id)
        {
            if (hk.IsNone || Hotkeys.Refuse(hk) != null) return false;
            if (TryRegisterForTests != null) return TryRegisterForTests(hk);
            if (src == null) return false;
            bool ok = RegisterHotKey(src.Handle, id, hk.Mods | Hotkey.NoRepeat, hk.Vk);
            if (id == 1) registered = ok; else registered2 = ok;
            return ok;
        }
        // 1.4: Shift + the key in use now (after Apply). Nothing when off, when there's no key, or when the key already has Shift.
        public void ApplySameApp(bool on)
        {
            ClearSameApp(); SameAppActive = ""; SameAppProblem = null; SameAppKey = new Hotkey();
            if (!on || Key.IsNone) return;
            if (src == null && TryRegisterForTests == null) return;
            var s = Hotkeys.SameAppFor(Key);
            if (s.IsNone) { SameAppProblem = Key + " already uses Shift, so there's no same-app key - pick a key without Shift for that."; return; }
            if (Try(s, 2)) { SameAppActive = s.ToString(); SameAppKey = s; return; }
            SameAppProblem = s + " is taken by another app (or can't be used on this keyboard), so same-app cycling has no key.";
        }
        public void ClearSameApp() { if (src != null && registered2) UnregisterHotKey(src.Handle, 2); registered2 = false; }
        // wanted: null = the default (Alt+`, else Ctrl+Alt+`), "" = no hotkey, else that key
        public void Apply(string wanted)
        {
            Clear(); Active = ""; UsedFallback = false; Problem = null; Key = new Hotkey();
            if (src == null && TryRegisterForTests == null) return;
            if (wanted == null)
            {
                var def = Hotkey.Parse(Hotkeys.Default);
                if (Try(def)) { Active = def.ToString(); Key = def; return; }
                var fb = Hotkey.Parse(Hotkeys.Fallback);
                var why = def.IsNone ? "The key under Esc switches the input method on this keyboard" : "Alt+` is taken by another app";
                if (Try(fb)) { Active = fb.ToString(); Key = fb; UsedFallback = true; Problem = why + ", so the switcher opens with " + Active + "."; return; }
                Problem = why + " and Ctrl+Alt+` can't be used either - pick another key."; return;
            }
            if (wanted.Length == 0) return;
            var hk = Hotkey.Parse(wanted);
            if (hk.IsNone) { Problem = "\"" + wanted + "\" isn't a key Hallow Switch understands."; return; }
            var r = Hotkeys.Refuse(hk);
            if (r != null) { Problem = r + "."; return; }
            if (Try(hk)) { Active = hk.ToString(); Key = hk; return; }
            Problem = hk + " is taken by another app - pick another key.";
        }
        public void Clear() { if (src != null && registered) UnregisterHotKey(src.Handle, 1); registered = false; ClearSameApp(); }
        public void Dispose() { Clear(); if (src != null) src.Dispose(); }
    }
}
