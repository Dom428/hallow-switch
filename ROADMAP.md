# Hallow Switch roadmap

## Done

| Version | What it added |
|---|---|
| **1.0** | Switcher on Alt+` (the key under Esc; Ctrl+Alt+` when taken; recorder refuses Windows' keys and warns about the siblings'). Alt+Tab's own window rules (visible, tool / no-activate / APPWINDOW, owner walk with last-active popups, DWMWA_CLOAKED + IVirtualDesktopManager, shell and own windows out), most-recently-used order (foreground event + Z-order seed), live DWM thumbnails cropped to the scroll view, app icons (WM_GETICON / class icon / exe), type to search (fuzzy, title + app name), group by monitor, compact list without thumbnails. Keys: arrows / Tab, Enter, Ctrl+1..9, Delete / middle-click close (asks for games), Esc; hold Alt + tap ` to cycle, let go to switch. Reliable bring-to-front (restore, AllowSetForegroundWindow, SetForegroundWindow, AttachThreadInput, Alt-held trick, SwitchToThisWindow). Opt-in Replace Alt+Tab: WH_KEYBOARD_LL on its own thread, never logs keys, passes through when a game / full screen is in front, removed while a game runs next to anti-cheat, 450 ms fallback to Windows' Alt+Tab, gives up after 3 failures. Family: pipe (no titles), status.json counts only, Hub's one icon, theme.json, crash reports (scrubbed), updater, `--snap`, `--count-windows`, per-monitor DPI manifest |
| **1.1** | A cleaner, calmer look matching Hallow Hub: borderless Settings cards, muted section labels, quiet ghost buttons, softer number chips in the switcher (just as fast) |
| **1.2** | Group by app (Ctrl+G / setting; app groups side by side, pins on top). Pin windows to the top (Ctrl+P / right-click; pin order; memory only, up to 12). Recently closed windows (title + app of windows closed while Switch runs, memory only, up to 20; under the switcher and in Settings; Open app / Ctrl+Shift+T starts the app again, never the contents). status.json counts. Update texts show a patch version |
| **1.3** | Hide apps from the switcher (Ctrl+H / right-click; Settings > Hidden apps with Unhide). Pins that survive a restart: a pin also remembers its app, whose windows sort first after a restart (Settings > Pinned apps with Unpin). Both saved as exe names only (`notepad.exe`), never a window title; status.json counts (`hiddenApps`, `pinnedApps`) |
| **1.4** | Same-app cycling: Alt+Shift+` (Shift + the switcher key; a setting, on by default) shows only the windows of the app in front, most recently used first; again = its next window, Alt+` = every window again. Close all of an app: Shift+Delete (or right-click) asks first, then a normal WM_CLOSE to each of its windows - never a killed process, never offered for games or Hallow apps. Move to another display: Shift+arrows (or right-click) keep the window's place and size relative to the work area, maximized windows maximized again there; games left alone. status.json counts (`sameAppHotkey`, `sameAppOpens`, `appCloses`, `displayMoves`) |

## Next

| Idea | Notes |
|---|---|
| First real run | Try the real popup with real thumbnails on 1-3 monitors with mixed scaling (1.4: Shift+arrows moves between them, maximized and per-monitor-DPI apps; Alt+Shift+` and Shift+Delete on real apps), switching to minimized / admin / store / other-desktop windows, and Replace Alt+Tab with a game (windowed, borderless, exclusive) - development only used made-up windows |
| Reorder | (1.3 did hide and pins that survive a restart.) Drag to reorder pinned apps / windows - still exe names only, no titles |
| Remember MRU across restarts | Only as window handles + exe names for the session, never titles; or not at all - decide with privacy in mind |
| Preview on hover | A larger live thumbnail of the selected window (DWM, same as the tiles) |
| Move to desktop | (1.4 did Shift+arrows to another monitor.) "Move here" for other-desktop windows (IVirtualDesktopManager.MoveWindowToDesktop works only for our own process's windows, so this needs care) |
| Per-game exceptions | "Never treat this as a game" / "always a game" lists for the Alt+Tab guard, shared with Mixer / Find game lists |
| Hub / Setup integration | See README "What Hub and Setup need to add later" |
