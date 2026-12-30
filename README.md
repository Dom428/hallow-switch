# Hallow Switch

A better Alt+Tab for Windows 11: every open window with a **live thumbnail**, its app icon and title, **type to search**
(fuzzy), most recently used first, optionally **grouped by monitor**. Opens on **Alt+`** (the key under Esc). Taking over Alt+Tab
itself is possible but **opt-in** - see below for why. Part of the Hallow family; runs as you - no admin, no driver, no service.

## What's new in 1.7

- **A new look**: neutral black or clean white and rounder corners, in the switcher and in Settings. The accent colour marks only the
  selected window and the letters your search matched. Nothing else changed: the same keys, the same speed (no added effects).

## What's new in 1.6

- **Move several windows at once**: with windows marked (Ctrl+click, Shift+click, Ctrl+Space, Ctrl+A), **Shift+arrows** move **all
  of them**, each to the display that way from the one it's on - the same place maths as a single move (relative place and size,
  maximized stays maximized, always inside the work area). So with two displays, marked windows on different ones swap over. They
  stay marked, so you can move them on; Esc unmarks. With nothing marked, Shift+arrows move the selected window exactly as before.
- **What can't be moved is skipped, the rest still move**: a game (**never moved**; when unsure it counts as one), a window Windows
  won't let go of (running as administrator), a hidden or hung one, one on another virtual desktop, one that has closed. One line says
  so: "Moved 2 windows to Display 2, skipped 1: a game".
- **The bar for marked windows says what the keys do** (Del close, Ctrl+M minimise, Shift+arrows move, Esc unmark) and has a **Move
  all** button (to the next display). The right-click menu has Close / Minimise / Move for the marked ones too.
- **Mark all windows of an app**: **Ctrl+Shift+Space** marks every window of the selected window's app (again unmarks them), or
  right-click > "Select all 2 Writer windows". Only windows the search shows.
- Switches, tabs and option buttons work for screen readers and other accessibility tools.
- The Alt+Tab hook is unchanged. `status.json` gets one more count: `batchMoves` (`displayMoves` counts every window moved).

## What's new in 1.5

- **A larger live preview** of the selected window next to the grid (a quarter of the display, 340-500 px wide), or above it on
  a narrower display (none on a very narrow one). It's the same kind of DWM thumbnail as the tiles - drawn by Windows' compositor,
  no screenshot - with the title and a line saying the app, the display, minimized / pinned / a game. It follows the keyboard
  selection, and the window under the mouse while you point at one. **Ctrl+E** (or the button by the gear) turns it on / off;
  remembered, and in Settings > The list. Never in the compact list.
- **Type to search, polished**: the letters the search matched light up in the accent colour (fuzzy too - "inbx" lights I-n-b-x in
  Inbox). **Esc** now unmarks first, then clears the search, and only then closes the switcher; **Backspace** in an empty search
  while one app is shown (Alt+Shift+`) goes back to every window, like taking a filter off.
- **Several windows at once**: **Ctrl+click** marks one more, **Shift+click** marks a range, **Ctrl+Space** marks the selected one,
  **Ctrl+A** marks every window shown (with search text, Ctrl+A selects the text as usual; Ctrl+Shift+A marks every match). A
  bar says how many (and how many more are marked outside the search) with Minimise all / Close all / Clear. **Delete** (or
  **Alt+Q** / Ctrl+Q, like Cmd+Q on a Mac) closes them after **one question** ("Close 3 windows? ..."), each with a normal
  `WM_CLOSE`; **Ctrl+M** minimises them (without taking the focus, the switcher stays open). **Games are never in a batch** - the
  question and the note say which were left alone. Alt+Q / Delete with nothing marked closes the selected window, as before; plain
  Q just types. In Alt+Tab mode Q closes too (Alt+Tab, then Q).
- **Reorder pins**: drag a pinned window onto another pinned one, or **Ctrl+Shift+arrows** (right-click > Move pin earlier /
  later). The saved pinned apps follow the same order, so it holds after a restart. Settings > Pinned apps: drag the handle or use
  the arrows. Still exe names only.
- **Per-game exceptions**: Settings > Games has **Always a game** and **Never a game** lists (exe names only, typed in or from the
  switcher's right-click menu: "Always treat as a game" / "Never treat as a game"). They decide what Replace Alt+Tab steps aside
  for, which Delete asks about, and what close-all / move / batches leave alone. Safety stays: a never-a-game app in D3D exclusive
  full screen still gets Windows' own Alt+Tab, and while a game from a game library runs next to anti-cheat the hook is still
  removed completely. Always-a-game apps also count as "a game is running".
- Polish: the popup is a scroll bar wider when the list scrolls, so the columns never wrap to one.
- `status.json` gets counts only: `preview`, `neverGames`, `alwaysGames`, `batchCloses`, `minimizes`, `pinMoves`.

## What's new in 1.4

- **Same-app cycling**: **Alt+Shift+`** (Shift + whatever the switcher key is) opens the switcher with only the windows of the
  app in front, most recently used first, like Cmd+` on a Mac - its previous window is selected and **letting go of Alt switches
  to it** (one tap: your other Writer window). Each further tap is the app's next window (it wraps round and never leaves the
  app); **Alt+`** on its own (Alt still held) shows every window again, the same one still selected. With "Let go of Alt to
  switch" off it stays open and you can type to search the app's windows. On by default - Settings > "Alt+Shift+`
  shows only the windows of the app in front" turns it off (then Shift+` moves back, as before). If Alt+Shift+` is taken by
  another app, Settings says so and Alt+` keeps working. The desktop in front: the most recently used app.
- **Close all of an app**: **Shift+Delete** on the selected window (or right-click > Close all N ... windows) closes every window
  of that app in the list - **it always asks first** ("Close all 3 Writer windows? ..." - Enter closes, Esc keeps). Each window
  gets the same polite `WM_CLOSE` as Delete, so the app can still ask to save; no process is ever ended. **Never offered for
  games** (the same game detection as everywhere else; when unsure it counts as a game) **or Hallow's own apps** - a note says why.
  With text selected in the search box, Shift+Delete still cuts it.
- **Move to another display**: **Shift+arrows** move the selected window to the display that way (Shift+Left / Right, Up / Down;
  past the last one it wraps, so with two displays either way goes to the other). It keeps its place and size **relative to the
  work area** (10% in and half as wide stays 10% in and half as wide), stays inside the new work area, a **maximized window is
  maximized again** on the new display and a minimized one restores there. The switcher stays open, so you can move it again.
  Games and windows on other virtual desktops are left alone. Only with more than one display (otherwise Shift+arrows move along,
  as before); right-click > Move to the next display too.
- In Alt+Tab mode (Replace Alt+Tab on) the hook is unchanged: Delete / arrows arrive as before, and Shift being held (read with
  `GetAsyncKeyState`, not hooked) makes them close-all / move.
- `status.json` gets counts only: `sameAppHotkey`, `sameAppOpens`, `appCloses`, `displayMoves`.

## What's new in 1.3

- **Hide apps from the switcher**: **Ctrl+H** on the selected window (or right-click > Hide this app) leaves that app out of the
  list - all its windows, now and later. Its windows stay open; they just aren't in the switcher. Settings > Hidden apps lists them
  with an **Unhide** button each.
- **Pins that survive a restart**: Ctrl+P still pins the window, and now also remembers its app, so after Hallow Switch (or the
  PC) restarts that app's windows sort first again, in the order you pinned the apps. Pinning one window of an app brings its other
  windows up too. Ctrl+P on a pinned window unpins it and forgets the app; Settings > Pinned apps has an **Unpin** button each.
  Hiding a pinned app unpins it.
- Both are saved in `settings.json` as **exe names only** (like `notepad.exe`, lower case) - never a window title. `status.json`
  gets counts only (`hiddenApps`, `pinnedApps`).

## What's new in 1.2

- **Group by app**: **Ctrl+G** in the switcher (remembered; also Settings > "Group windows by app") puts each app's windows
  together under the app's icon and name - the app you used last first, the groups side by side so an app with one window
  doesn't take a whole row. Pinned windows keep their own group on top.
- **Pin favourite windows to the top**: **Ctrl+P** on the selected window (or right-click > Pin to the top) - pinned windows come
  first, in the order you pinned them, with a pin on their tile; Ctrl+P again unpins. The window selected when the switcher opens
  is still the previous one you used. Pins last while the window is open (up to 12) and, like the rest of the list, are never
  saved - no title is ever written down.
- **Recently closed**: windows that close while Hallow Switch runs are listed under the switcher's windows (the newest four, or
  the ones matching your search) and in Settings (up to 20) with their title, app and when. **Open app** (or **Ctrl+Shift+T** for
  the newest) starts the app again - only the app: a window's contents can't come back and nothing about them was kept. Titles
  are only in memory (a light `IsWindow` check every 3 s on the windows it has seen, titles refreshed every 15 s); "Clear the list"
  in Settings forgets them. `status.json` gets counts only (`pinnedWindows`, `recentlyClosed`, `reopened`, `groupByApp`).
- The update notice and install question show a patch release's full number (v1.2.1).

## What's new in 1.1

- A cleaner, calmer look matching Hallow Hub: borderless Settings cards, muted section labels, quiet ghost buttons and softer number
  chips in the switcher. The switcher is just as fast; same hotkeys, settings, pipe commands and status.json.

## Using it

- **Alt+`** anywhere (or a left-click on the tray icon) opens the switcher on the monitor of the window you're in. The window
  you're in is first and the one before it is selected, like Alt+Tab.
- **Type** to search titles and app names: every word must match, letters in order are enough (`inbx` finds "Inbox (3) - Mail",
  `vsc` finds Visual Studio Code); whole words and word starts rank higher, ties keep the most-recently-used order.
- **Keys**: arrows move (Up / Down by a row), Tab / Shift+Tab move, **Enter** switches, **Ctrl+1..9** switches to that number
  (the small badge on each tile), **Delete** closes the selected window (only when the caret is at the end of the search text;
  Ctrl+W always), **Esc** closes the switcher. **Click** switches, **middle-click** closes. 1.2: **Ctrl+P** pins / unpins,
  **Ctrl+G** groups by app, **Ctrl+Shift+T** starts the app of the newest recently closed window, **right-click** for Pin / Close.
  1.3: **Ctrl+H** hides the selected window's app (right-click > Hide this app; Unhide in Settings).
  1.4: **Alt+Shift+`** shows only the app in front's windows (again = its next one, Alt+` = all again), **Shift+Delete** closes all
  of the selected app's windows (asks first; never games or Hallow apps), **Shift+arrows** move the selected window to another display.
  1.5: **Ctrl+click / Shift+click / Ctrl+Space / Ctrl+A** mark several, **Delete / Alt+Q** close them (one question), **Ctrl+M**
  minimises them, **Ctrl+Shift+arrows** (or drag) reorder pins, **Ctrl+E** the preview, **Esc** unmarks, then clears the search,
  then closes; right-click > Always / Never treat as a game.
  1.6: **Shift+arrows** with windows marked move all of them, **Ctrl+Shift+Space** marks every window of the selected app.
- **Quick switching**: hold Alt, tap ` again to move along (Shift+` back), let go of Alt to switch. One tap and let go keeps it
  open so you can type.
- **Delete on a game** asks first ("It looks like a game - unsaved progress could be lost") - Enter closes it, Esc keeps it.
  Closing is always a polite `WM_CLOSE`: the app may still ask to save.
- **Settings** (tray menu, the gear in the switcher, or start `HallowSwitch.exe` again): hotkey recorder, Replace Alt+Tab,
  live thumbnails on / off (off = a compact list), group by monitor, show minimized windows, windows on other virtual desktops,
  ask before closing a game, let go of Alt to switch, look (follow the family / light / dark), Hallow accent, Hub's one icon,
  updates, crash reports.

### Why Alt+` (the default hotkey)

| Candidate | Why not / why |
|---|---|
| Alt+Space | Windows' window menu, and **Hallow Find**'s search key |
| Ctrl+Alt+Space | **Hallow Find**'s fallback when Alt+Space is taken |
| Ctrl+Alt+Tab | Windows' own "sticky" Alt+Tab |
| Win+Tab / Win+anything | Windows (Task View etc.) - refused |
| Ctrl+PrtSc, Ctrl+Shift+PrtSc, Ctrl+Alt+PrtSc, Ctrl+Alt+V | **Hallow Capture** |
| Ctrl+Alt+PageUp / PageDown / Up / Down / M / O / 0-9 | **Hallow Mixer** |
| Ctrl+Alt+P | **Hallow Clips** |
| **Alt+`** | Free in Windows 11 and in every Hallow app; next to Tab, so the hand is already there; the "other windows" key people know from macOS; never types a character (no Ctrl+Alt / AltGr) |

"`" always means **the key under Esc** (scan code 0x29), whatever the layout calls it (`` ` `` on US, `¬` on UK, `^` on German,
`²` on French). On a **Japanese** keyboard that key is Hankaku/Zenkaku and Alt+it switches the input method, so it is never taken
there. If Alt+` can't be used (taken by another app, or that keyboard), **Ctrl+Alt+`** is tried (refused if it types a character
on an AltGr layout) and Settings says which key works and why. Alt+Tab, Win+ keys, Alt+F4, Alt+Space, Ctrl/Alt+Esc and plain
letters are refused in the recorder; Hallow siblings' keys get a warning.

## Replace Alt+Tab (opt-in, off by default)

Settings > Replace Alt+Tab makes Alt+Tab open Hallow Switch. It needs a **low-level keyboard hook** (`WH_KEYBOARD_LL`), and that
is why it's off by default - Settings says so in plain words:

- **It never logs keys.** The hook keeps four booleans (Alt / Shift / Ctrl / Win held), a small set of keys it swallowed
  (cleared when Alt is let go) and counters. A test checks the class has no field that could hold text, and that `KeyHook.cs`
  writes nothing anywhere.
- **Games and anti-cheat.** Anti-cheat systems watch for keyboard hooks, and a game in exclusive full screen can stutter or
  minimize when a window pops up. So on every Alt+Tab it first asks "is a game in front?" - the foreground process is in a game
  library (Steam libraries, XboxGames, Epic, Riot, EA, Ubisoft, `<drive>:\Games`), or the window covers its whole monitor, or
  Windows reports full screen / D3D exclusive (`SHQueryUserNotificationState`). If so, **Alt+Tab goes to Windows untouched** for
  the whole Alt press. And while **a game runs next to an anti-cheat process** (Easy Anti-Cheat, EA anti-cheat, BattlEye,
  Vanguard, FACEIT, ESportal, XIGNCODE, nProtect, Ricochet and others) the hook is **removed completely**, and put back
  when the game closes.
- **Everything else passes through**: Tab without Alt, Alt+F4, Ctrl+Alt+Tab, Win+Tab, keys sent by software (injected), all
  modifiers (never swallowed, so nothing gets stuck). Only while the switcher is up does it keep keys from the app behind it, like
  Windows' own Alt+Tab. When Alt+Tab is taken, the unused key 0xE8 is sent so the app behind never sees a lone Alt (no menu bar).
- **Fallback**: if the switcher hasn't appeared 450 ms after Alt+Tab (the UI is stuck, or it threw), the Tab is sent on and
  **Windows' Alt+Tab opens instead**. After three failures in a row the hook removes itself until the next start (with a notice).
  The hook runs on a thread of its own with nothing but a message loop, so a busy window can never slow typing; Windows also
  skips any hook that takes too long.
- The pipe can **not** switch it on - only a click in Settings.

## How the list is made (the same rules as Alt+Tab)

`EnumWindows` (read only), then for each window: visible; not our own; not the shell (`Progman`, `WorkerW`, taskbars,
`Windows.UI.Core.CoreWindow` - the store app is listed through its `ApplicationFrameWindow`); not a tool window or a no-activate
window unless it has `WS_EX_APPWINDOW`; **the owner rule** - up to the root owner (`GetAncestor(GA_ROOTOWNER)`), then down the
`GetLastActivePopup` chain while the window there is hidden, and only that window gets the entry (so a dialog never gets a
second entry, and an app whose owner window is hidden still gets one); **not cloaked** (`DwmGetWindowAttribute(DWMWA_CLOAKED)`:
suspended store apps are cloaked by the app, windows on other virtual desktops by the shell - those are told apart with
Windows' documented `IVirtualDesktopManager.IsWindowOnCurrentVirtualDesktop` and can be shown with "other desktops" on, marked);
a title; and, if you turned it off, not minimized.

**Order**: most recently used. `SetWinEventHook(EVENT_SYSTEM_FOREGROUND)` (out of context, read only) stamps each window that
comes to the front; windows not seen yet keep Windows' Z-order, which is already most-recently-used. Kept in memory only.

**Thumbnails**: `DwmRegisterThumbnail` asks the compositor to draw each window's live picture into its tile - no screenshot is
taken and no pixels come into the app. The aspect ratio is kept, small windows aren't blown up, and the part of a tile scrolled
out of view is cropped (`rcSource`) so nothing is drawn outside the list. That's why the popup is an ordinary (not layered)
window with Windows 11 rounded corners. Minimized windows and windows on other desktops have no live picture - the app icon and
"Minimized" / "On another desktop" are shown instead.

**Switching** (reliably to the front): restore if minimized (`ShowWindowAsync(SW_RESTORE)`), `AllowSetForegroundWindow(ASFW_ANY)`,
`SetForegroundWindow` (works because the hotkey gives the switcher the focus); if Windows refuses: `AttachThreadInput` to the
foreground thread and the target's thread + `BringWindowToTop` + `SetForegroundWindow`, always detached again; then the
"Alt held" trick (Alt down, `SetForegroundWindow`, the unused 0xE8 key, Alt up); then `SwitchToThisWindow`. If even that fails
a notice says so. Each step is checked with `GetForegroundWindow`.

## Privacy

- Window titles and app names **never leave the app**: not saved (settings hold only options - and, since 1.3, the exe names of
  hidden and pinned apps - and since 1.5 the always / never-a-game lists - like `notepad.exe`, never a title), not in `status.json`, not over
  the family pipe (there is no list command - `list` / `windows` / `titles` / `switch` / `close` answer with an error), never in
  crash reports (the user folder and user name are scrubbed, quoted text is blanked).
- Nothing is sent anywhere; the only network use is the update check against GitHub (asks before installing).

## Hallow family

- Single instance (`Local\HallowSwitch` mutex); starting it again opens Settings. `--tray` starts hidden in the tray.
- **Family pipe** `HallowFamily.Switch.<user>` (only this Windows user, never the network) and `HallowSwitch.exe --cmd <line>`
  (prints the reply; exit 0 ok, 1 error, 2 not running):

| Line | Reply |
|---|---|
| `ping` | `ok {"app":"Switch","version":"1.0","look":"dark"}` |
| `status` | `ok <status.json>` |
| `open` / `open settings` | `ok` - the switcher / Settings |
| `menu` / `invoke <id>` | Hub's tray menu: `switch` ("Switch windows..."), `settings` |
| `list`, `windows`, `titles`, `switch ...`, `close ...` | `error not available over the pipe - window titles stay inside Hallow Switch` |
| `quit` | `ok`, then it removes the Alt+Tab hook (if on) and exits |

- **status.json** (`%APPDATA%\HallowSwitch`): `app`, `version`, `updated`, `running`, `windows` (count at the last open),
  `monitors`, `switches`, `closes`, `hotkey`, `hotkeyFallback`, `replaceAltTab`, `altTabHook` (installed now),
  `altTabPausedForGame`, `altTabGaveUp`, `altTabSessions`, `altTabGamePasses`, `altTabFallbacks`, `gameRunning`,
  `groupByMonitor`, `thumbnails`, `trayHosted`, `look`, `lastCrash` (1.2: `groupByApp`, `pinnedWindows`, `recentlyClosed`,
  `reopened`; 1.3: `hiddenApps`, `pinnedApps`; 1.4: `sameAppHotkey`, `sameAppOpens`, `appCloses`, `displayMoves`; 1.5: `preview`,
  `neverGames`, `alwaysGames`, `batchCloses`, `minimizes`, `pinMoves`) - counts and states only.
- Hub's one tray icon (`tray-host`, `notify Switch\t...`), `theme.json` mode + accent (own accent fuchsia `#E879F9`), crash
  reports in `%APPDATA%\HallowSwitch\crashes` (newest 20, never sent), updates from `Dom428/hallow-switch` releases (SHA-256
  checked, asks first), per-monitor DPI v2 (embedded `app.manifest` + `HallowSwitch.exe.config`), icons from Font Awesome via
  `tools\gen-icons.ps1` (copied from the sibling repos' `Icons.g.cs`, nothing downloaded), app icon from `tools\make-icon.ps1`.

### What Hub and Setup need to add later (not done here)

- **Hallow Hub**
  - `src\Family.cs` - add `"Switch"` to `FamilyTray.Newer` so it gets a submenu in a fixed place (the generic pipe discovery already
    works: Switch answers `menu` / `invoke`). `Family.DataDir("Switch")` is `%APPDATA%\HallowSwitch` (roaming, the default branch).
  - `src\FamilyPage.cs` - `FamilyBoard.Layout`: `"Switch"` in the everyday group (next to Find); `Icon`: `"window-restore"`;
    `Blurb`: "A better Alt+Tab: live thumbnails, type to search"; `WithSettings`: add `"Switch"` (`open settings` works);
    privacy filter `Allowed`: `{ "Switch", new[] { "running b", "windows n", "monitors n", "switches n", "hotkey s", "hotkeyFallback b", "replaceAltTab b", "altTabHook b", "altTabPausedForGame b", "altTabGaveUp b", "altTabFallbacks n", "gameRunning b" } }`.
  - Card: "Switch windows" (`open`), the hotkey, and a line for the Alt+Tab state ("Alt+Tab: Windows' own" / "Hallow Switch" /
    "paused - game with anti-cheat" / "switched itself off"). **Never offer to turn the hook on from Hub** - the pipe refuses it.
  - `Checkup.cs`: add `"Switch"` to `NoOwnStartup` (Setup writes its `--tray` start). `FamilyRestart` restarts it with `--tray`
    after updates (send `quit` first so the hook is removed cleanly).
- **Hallow Setup**
  - `src\Setup.cs` - `Apps`: `new HallowApp { Name = "Switch", Icon = "window-restore", Desc = "A better Alt+Tab: live thumbnails of every window, type to search, most recently used first - Alt+` (the key under Esc)" }`;
    repo `Dom428/hallow-switch`; exe `HallowSwitch.exe` **plus `HallowSwitch.exe.config`** (per-monitor DPI); install folder
    `%LOCALAPPDATA%\Programs\Hallow Switch`; process `HallowSwitch`; start with Windows = `"<exe>" --tray`.
  - `src\icons\switch.png` for the catalogue (from `src\hallow.ico`). `Uninstall.cs`: `%APPDATA%\HallowSwitch` (settings only - no
    cache elsewhere); call `HallowSwitch.exe --cmd quit` before stopping the process (the package's `Uninstall.ps1` does both).
  - Setup should say in one line that **Replace Alt+Tab is off by default** and lives in Switch's Settings - don't offer to turn it
    on during setup.
  - Hotkey note: if Setup installs Find too, the two don't clash (Find: Alt+Space / Ctrl+Alt+Space; Switch: Alt+` / Ctrl+Alt+`).

## Honest limits

- **Not tried on the live desktop during development.** By design the build was checked with tests on a made-up desktop, one
  read-only count of the real windows, an off-screen DWM thumbnail between two windows the test made itself, and a 25 ms hook
  smoke test that passes every key on. The real popup over real windows, real switching and the real Alt+Tab takeover still need
  a hands-on try (see ROADMAP "First real run").
- **Admin windows**: an app running as administrator is a higher integrity level. Hallow Switch can list it and usually bring it
  to the front, but Windows blocks `WM_CLOSE` to it (Delete does nothing) and a non-admin keyboard hook doesn't see keys while
  it has the focus - Alt+Tab then goes to Windows. 1.4: Shift+Delete (close all) and Shift+arrows (move to a display) do nothing
  to such a window either; the move says so.
- **The hotkey over a game**: Replace Alt+Tab steps aside for games, but Alt+` is an ordinary hotkey - pressing it in an
  exclusive full-screen game opens the switcher over it, which can minimize the game. That's your explicit key press, so it's
  allowed; Alt+Tab is the one that's guarded.
- Windows on another virtual desktop: no live picture (Windows cloaks them), and switching to one leaves it to Windows (it
  normally switches to that desktop). Off by default, like Windows' own Alt+Tab.
- The recently-used order starts from Windows' Z-order when Hallow Switch starts; it's exact from then on. It isn't saved.
- Windows can refuse to give up the foreground in rare cases (some full-screen apps, a busy foreground app); after four ways of
  asking, a notice says so.
- Win+Tab (Task View) and Ctrl+Alt+Tab stay Windows'. Same-app cycling (1.4) is on the hotkey only - in Alt+Tab mode Alt+Tab
  always shows every window.
- Move to a display (1.4): an app that is per-monitor DPI aware may resize itself when it lands on a display with a different
  scale (Windows tells it the new DPI), so its size there can differ from the "same relative size". Not tried on real displays
  during development (see ROADMAP "First real run").
- `Delete` in the search box deletes text while there's text after the caret; it closes the window when the caret is at the end
  (Ctrl+W always closes).
- The preview (1.5) and the batch close / minimise were only drawn and tested on the made-up desktop: the real DWM preview over
  real windows, minimising real windows without taking the focus, and dragging pins with a real mouse still need a hands-on try.
- Moving several windows (1.6) was only tried on made-up displays and recorded moves: real windows on displays with different scaling
  still need a hands-on try.
- Per-game exceptions (1.5) are Hallow Switch's own - Mixer's and Find's game lists aren't read (yet), and the anti-cheat guard
  ignores "never a game" on purpose.
- Game detection is the family's folder rules plus "covers its whole monitor"; a game installed somewhere unusual and running
  windowed isn't recognised (it's then just an ordinary window - Delete closes it without asking).

## Build and test

```powershell
.\build.ps1            # HallowSwitch.exe + HallowSwitch.exe.config (also copied into package\)
.\build.ps1 -Tests     # + tests\SwitchTests.exe
cd tests; .\SwitchTests.exe
.\HallowSwitch.exe --snap snaps     # every view, dark + light, from a made-up desktop -> snaps\*.png
.\HallowSwitch.exe --count-windows  # read-only: how many real windows are listed / left out and why - counts only
```

Uses the C# compiler that ships with Windows (.NET Framework 4.8) - nothing to install.

- **Test mode**: `HALLOW_SWITCH_TESTDIR=<folder>` - data in that folder, its own pipe (`...Switch.<user>.test<n>`) and mutex,
  **no hotkey, no keyboard hook, no foreground hook, no tray, no update check**, a made-up window list, and switching / closing
  only record what they would have done. `HALLOW_SWITCH_TEST_SHOW=1` also shows the windows.
- **tests\SwitchTests.exe** (495 checks; 1.6 in `SwitchTests16.cs` - several marked windows moved (recorded: the same places as single moves, what is skipped and why, never a game), marking an app's windows, the hint and the menu, the hook's decisions unchanged; 1.5 in `SwitchTests15.cs` - the preview's place, size and what it shows, the search highlight, Esc / Backspace / Alt+Q / Ctrl+Space / Ctrl+A / Ctrl+M / Ctrl+E through the popup's key handler (no real keyboard), marking and ranges, batch close asking first and minimise (recorded, never a game), reordering pins and pinned apps, game exceptions in the guard, the controller, the popup and Settings, the hook's Q; 1.2 in `SwitchTests12.cs`, 1.3 in `SwitchTests13.cs` - hiding, unhiding, pins after a
  "restart", old settings files, and settings.json holding no window title; 1.4 in `SwitchTests14.cs` - which windows a same-app
  cycle visits, the second hotkey (never registered), close all asking first and sending only `WM_CLOSE` (recorded), never for
  games or Hallow apps, display order / neighbours / carrying a window across / workspace coordinates, recorded moves, never a game): the Alt+Tab filter on made-up windows (tool, no-activate, owned / hidden owner /
  popup chains, cloaked by app / shell, other desktops, minimized, untitled, shell, own), MRU order, fuzzy search, grouping, the
  hook's decisions on injected fake key events (game in front -> pass through, Alt+Tab -> switcher, everything else passes,
  injected keys, modifiers never swallowed), the fallback and give-up, the anti-cheat guard, bringing to the front step by step
  and closing (recorded), thumbnail maths, hotkey rules and fallback (`RegisterHotKey` never called), crash scrubbing, the popup
  (filtering, moving, Enter, Delete on games / others), the controller, status.json and the pipe (no titles anywhere). Two small
  real checks: a DWM thumbnail between two off-screen windows the test makes itself, and the real hook for 25 ms passing every
  key on. Files the test makes are deleted by name.
- `--snap` writes `switcher-{default,search,fuzzy,grouped,compact,alttab,confirm,nomatch}` (1.2: `grouped-app`, `pinned`,
  `pinned-grouped`, `closed`, `closed-search`, `closed-compact`; 1.3: `hidden`; 1.4: `sameapp`, `sameapp-compact`, `closeall`; 1.5: `preview-off`,
  `preview-beside-narrow`, `preview-above`, `marked`, `marked-confirm`, `pinned-moved`, `compact-search`, and `settings-15` / `settings-15-narrow`;
  1.6: `marked-compact`, `marked-compact-search`, `marked-moved`, and `menu-marked`, `notice-moved`),
  `settings`, `settings-narrow`,
  `settings-alttab-on` and `notice`, each `-dark` / `-light`.
