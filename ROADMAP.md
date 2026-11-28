# Hallow Switch roadmap

## Done

| Version | What it added |
|---|---|
| **1.0** | Switcher on Alt+` (the key under Esc; Ctrl+Alt+` when taken; recorder refuses Windows' keys and warns about the siblings'). Alt+Tab's own window rules (visible, tool / no-activate / APPWINDOW, owner walk with last-active popups, DWMWA_CLOAKED + IVirtualDesktopManager, shell and own windows out), most-recently-used order (foreground event + Z-order seed), live DWM thumbnails cropped to the scroll view, app icons (WM_GETICON / class icon / exe), type to search (fuzzy, title + app name), group by monitor, compact list without thumbnails. Keys: arrows / Tab, Enter, Ctrl+1..9, Delete / middle-click close (asks for games), Esc; hold Alt + tap ` to cycle, let go to switch. Reliable bring-to-front (restore, AllowSetForegroundWindow, SetForegroundWindow, AttachThreadInput, Alt-held trick, SwitchToThisWindow). Opt-in Replace Alt+Tab: WH_KEYBOARD_LL on its own thread, never logs keys, passes through when a game / full screen is in front, removed while a game runs next to anti-cheat, 450 ms fallback to Windows' Alt+Tab, gives up after 3 failures. Family: pipe (no titles), status.json counts only, Hub's one icon, theme.json, crash reports (scrubbed), updater, `--snap`, `--count-windows`, per-monitor DPI manifest |
| **1.1** | A cleaner, calmer look matching Hallow Hub: borderless Settings cards, muted section labels, quiet ghost buttons, softer number chips in the switcher (just as fast) |

## Next

| Idea | Notes |
|---|---|
| First real run | Try the real popup with real thumbnails on 1-3 monitors with mixed scaling, switching to minimized / admin / store / other-desktop windows, and Replace Alt+Tab with a game (windowed, borderless, exclusive) - development only used made-up windows |
| Same-app cycling | Alt+Shift+` (or a setting) to cycle only the windows of the app in front, like macOS |
| Hide / pin / reorder | Pin favourite windows to the left, hide some apps from the list (by exe - stored as exe names, still no titles) |
| Remember MRU across restarts | Only as window handles + exe names for the session, never titles; or not at all - decide with privacy in mind |
| Preview on hover | A larger live thumbnail of the selected window (DWM, same as the tiles) |
| Move to monitor / desktop | Shift+arrows to move the selected window to another monitor; "move here" for other-desktop windows (IVirtualDesktopManager.MoveWindowToDesktop works only for our own process's windows, so this needs care) |
| Close all of an app | Shift+Delete closes every window of that app (asks first) |
| Per-game exceptions | "Never treat this as a game" / "always a game" lists for the Alt+Tab guard, shared with Mixer / Find game lists |
| Hub / Setup integration | See README "What Hub and Setup need to add later" |
