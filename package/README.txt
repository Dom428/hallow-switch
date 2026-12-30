HALLOW SWITCH 1.7 - a better Alt+Tab for Windows 11

WHAT'S NEW IN 1.7
- A new look: neutral black or clean white and rounder corners, in the switcher and in Settings. Same keys, same speed.

WHAT'S NEW IN 1.6
- Move several windows at once: select them (Ctrl+click, Shift+click, Ctrl+Space), then Shift+arrows move all of them to the
  display that way. Games are never moved; a window that can't be moved is skipped and one line says how many.
- The bar for selected windows shows the keys (close, minimise, move) and has a Move all button; right-click has them too.
- Ctrl+Shift+Space selects every window of the selected app (again: unselects them).
- Switches, tabs and option buttons work for screen readers and other accessibility tools.

WHAT'S NEW IN 1.5
- A larger live preview of the selected window beside the grid (above it on a narrower screen). Ctrl+E turns it on / off.
- Search: the matching letters light up. Esc clears the search first, then closes the switcher.
- Several windows at once: Ctrl+click / Shift+click / Ctrl+Space selects them; Delete or Alt+Q closes them after one
  question, Ctrl+M minimises them. Games are always left out.
- Drag a pinned window onto another (or Ctrl+Shift+arrows) to change the pin order; Settings > Pinned apps too.
- Settings > Games: "Always a game" / "Never a game" lists (exe names) for the Alt+Tab game guard - or right-click a
  window in the switcher.

WHAT'S NEW IN 1.4
- Same-app cycling: Alt+Shift+` shows only the windows of the app in front (like macOS). Tap it again for the app's
  next window, let go of Alt to switch; Alt+` on its own shows every window again. On by default (Settings can turn it off).
- Close all of an app: Shift+Delete closes every window of the selected app - it asks first, and each window just gets
  a normal close (the app can still ask to save). Never offered for games or Hallow apps.
- Move to another display: Shift+arrows move the selected window to the display that way, keeping its place and size
  relative to the screen; a maximized window is maximized again there. Games are left alone.

WHAT'S NEW IN 1.3
- Hide apps from the switcher: Ctrl+H (or right-click a window > Hide this app). Settings > Hidden apps has an Unhide button.
- Pins survive a restart: a pin also remembers its app, so that app's windows come first again after a restart.
  Ctrl+P again (or Settings > Pinned apps > Unpin) forgets it.
- Both are saved as exe names only (like notepad.exe) - never a window title.

WHAT'S NEW IN 1.2
- Group windows by app: Ctrl+G in the switcher (or Settings) - each app's windows together, side by side.
- Pin favourite windows to the top: Ctrl+P (or right-click a window). Pins last while the window is open.
- Recently closed: windows you close while Hallow Switch runs are listed under the switcher (and in Settings) - "Open app"
  (or Ctrl+Shift+T) starts the app again. The window's contents can't come back; titles are only kept in memory.

WHAT'S NEW IN 1.1
- A cleaner, calmer look matching Hallow Hub: borderless cards, muted section labels, quiet buttons. The switcher stays as fast.

HOW TO INSTALL
1. Right-click the zip > Properties > tick "Unblock" > OK
2. Right-click the zip > Extract All
3. Double-click INSTALL.bat (no admin needed)

SWITCHING
- Press Alt+` (the key under Esc) anywhere, or click the tray icon. If another app already holds Alt+`, Ctrl+Alt+` is
  used instead and Settings says so. Pick your own key in Settings.
- Every open app window, most recently used first, with a live thumbnail (drawn by Windows - no screenshots), its icon
  and title. Type to search titles and app names (fuzzy: "inbx" finds Inbox).
- Arrows / Tab move, Enter switches, Ctrl+1..9 switches to that one, Delete closes the window (asks first for a game),
  Shift+Delete closes all of that app's windows (asks first), Shift+arrows move it to another display,
  Esc clears the search, then closes the switcher. Click to switch, middle-click to close, Ctrl+click to select several.
- Quick switching: hold Alt, tap ` to move along, let go of Alt to switch.
- Settings: group by monitor, show / hide minimized windows, windows on other virtual desktops, thumbnails on / off.

REPLACE ALT+TAB (off by default)
- Settings > Replace Alt+Tab makes Alt+Tab open Hallow Switch. It needs a low-level keyboard hook, which is why it's
  opt-in: it only looks at Alt, Tab and the keys you use while the switcher is open, never records a key, and leaves
  Alt+Tab to Windows whenever a game or anything full screen is in front. While a game runs next to anti-cheat
  (Easy Anti-Cheat, BattlEye, Vanguard, FACEIT...) the hook is removed completely. If the switcher ever fails to appear,
  Windows' own Alt+Tab opens instead; after three failures in a row it switches itself off until the next start.

PRIVACY
- Window titles never leave Hallow Switch: not saved, not in status.json, not over the Hallow family pipe. Hidden and
  pinned apps and the game exceptions are saved as exe names only.
- Crash reports stay on this PC (Settings > About > Crash reports) with your user folder scrubbed out.

UNINSTALL
- Windows Settings > Apps > Hallow Switch > Uninstall.
