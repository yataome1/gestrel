# Gestrel user guide

[简体中文](README.zh-CN.md)

Gestrel is a mouse gesture tool for Windows: hold the right button, draw a stroke anywhere on screen, and when you release, Gestrel runs an action on the window under the cursor. This guide covers version 1.1.

- [Getting started](#getting-started)
- [Drawing gestures](#drawing-gestures)
- [Tray icon](#tray-icon)
- [Default gestures](#default-gestures)
- [Settings](#settings)
- [Learning mode](#learning-mode)
- [Administrator windows and full-screen programs](#administrator-windows-and-full-screen-programs)
- [Configuration, import and export, portable version](#configuration-import-and-export-portable-version)
- [Troubleshooting](#troubleshooting)

## Getting started

1. Run the installer `Gestrel-x.y.z-win-x64-setup.exe`, or unzip the portable version and run `Gestrel.exe`. An origami kestrel appears in the notification area.
2. Hold the **right button** over any window, draw down and then right (an "L"), and release: the window closes. In a browser the same gesture closes only the current tab.
3. A plain right click still opens the context menu as usual.

The Settings app needs the [.NET 10 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/10.0). Without it, gestures still work; only Settings won't open.

## Drawing gestures

| To | Do this |
|---|---|
| Draw a gesture | Hold the right button and drag. Drawing starts after a short distance (about 12 pixels, scaled with display scaling); release to run the action |
| Cancel a stroke | Press `Esc` or click the left button. Nothing runs and no context menu appears |
| Bypass Gestrel once | Hold `Ctrl` and press the right button; the program gets that right-click or right-drag unchanged. Switch the bypass key to `Alt` or `Shift` under General |
| Use a program's own right-drag | Hold the right button **still for about half a second**, then drag — for example to right-drag files in File Explorer |
| Button chords | Hold the right button and click the left, middle or a side button, or turn the wheel; the action runs immediately without drawing (see below) |

While you draw, a translucent trail follows the cursor and a hint shows the recognized gesture and the action it will run. If the hint says "(no action here)", nothing happens when you release.

### Button chords

Six chord gestures need no drawing. Hold the right button, then: left button, middle button, side button 1, side button 2, wheel up or wheel down.

- Gestrel intercepts a chord only when the window under the cursor has it bound; otherwise the button or wheel reaches the program as usual.
- Keep holding the right button to click or scroll repeatedly — handy for paging or horizontal scrolling.
- After a chord, releasing the right button does not open the context menu.

## Tray icon

- **Left click**: pause or resume. While paused the icon is gray and every mouse action passes straight through.
- **Right click**: Settings, Learning mode, Pause / Resume, Open configuration folder, Exit.
- **States**: full color means running, gray means paused, and a red no-entry badge means Gestrel is disabled in the current foreground program (full-screen programs and Disabled programs). Hover for a tooltip with the current state.
- The tray icon follows the color theme chosen in Settings.

## Default gestures

There are 49 built-in gestures: 43 single strokes (directions, bends, back-and-forth, circles, letters `A`–`Z` and more) and 6 button chords. Only the common ones have actions bound by default; bind the rest under Programs & actions.

**All programs:**

| Gesture | Action |
|---|---|
| Right + Left button | Scroll to top (`Ctrl+Home`) |
| ↑ / ↓ | Page up (`PageUp`) / Page down (`PageDown`) |
| ← / → | Back / forward (`Alt+←` / `Alt+→`) |
| ↗ (`/ Up`) / ↙ (`/ Down`) | Maximize or restore / Scroll to bottom (`Ctrl+End`) |
| ↑↓ | Refresh (`F5`) |
| ↓→ | Close window |
| →↓ / →↑ | Minimize window / Toggle always on top |
| Circle clockwise / counter-clockwise | Volume up / down |

**Preset program groups** (they also use the global gestures above; these override them):

| Program group | Gestures and actions |
|---|---|
| Browsers (Chrome, Edge, Firefox, Brave, Vivaldi, Opera) | ↓→ close tab; ←↑ reopen closed tab; →↑ new tab; ↑→ / ↑← next / previous tab |
| File Explorer | ←↑ up one folder (`Alt+↑`); ↓→ close tab (`Ctrl+W`) |
| Microsoft Excel | Right + wheel up / down: scroll 3 columns left / right |

Arrows follow the stroke order: "↓→" is down then right, "↑←" is up then left. The Gesture library shows every gesture with direction arrows.

## Settings

Right-click the tray icon and choose Settings. Every change is **saved and applied immediately**; there is no Save button. The status bar shows the last change, and deletions can be undone from there.

### Programs & actions

The left side lists three kinds of entries:

- **All programs (global)**: applies to every program without its own group.
- **Custom program groups**: apply only to matching programs. Drag them up or down to change the order; the first match wins. With "Also use global gestures" checked, gestures the group doesn't bind fall back to the global actions; unchecked, only the group's own gestures work in that program.
- **Disabled programs**: when a window matches any rule here, Gestrel lets the mouse through completely — no clicks are intercepted and no gestures are recognized.

**Add program**: click Add program and enter a group name and at least one condition: process name (separate several with `|`, such as `chrome.exe|msedge.exe`), executable path, window class or window title. If you don't know them, drag the **crosshair** in the dialog onto the target window and release; the fields fill themselves. With Fuzzy match on you can use wildcards: `*` for any run of characters, `?` for one character, `[abc]` for any one of the listed characters. Change an existing group's conditions with Match rules.

**Bindings**: the list on the right shows the selected group's bindings and can be searched by gesture or action. Double-click a row to edit it; select it and press `Delete` to remove it. Multi-step actions appear as a chain joined by "→"; hover to see every step.

**Add or edit a binding**:

1. On the left, choose the trigger gesture; filter by category or search. Gestures already bound are marked.
2. Optionally add a description, such as "close the current tab". It appears in the bindings list and is matched by search.
3. On the right, add one or more actions; they run in order:

| Action type | What it does |
|---|---|
| Send keys | Click the box and press the chord to record it (`Alt+F4`, `Delete` and so on work). Custom combines modifiers with keyboard keys, mouse buttons, wheel in four directions and repeat counts, or multi-chord sequences such as `Ctrl+K Ctrl+C`. Common lists categorized presets |
| Window | Minimize, maximize, restore, maximize / restore, close, move to the next monitor, toggle always-on-top, activate |
| Media & volume | Play / pause, previous, next, stop, volume up / down, mute |
| Mouse scroll | Scroll a number of notches in any direction, optionally with `Ctrl` / `Alt` / `Shift` (for example `Shift` + scroll down to scroll sideways) |
| Mouse click | Single or double click with the left, right, middle or a side button, at the cursor or at the gesture's start point |
| Open program / URL | A program, file or URL, with optional arguments |
| Type text | Types a fixed piece of text |
| Delay | Waits a number of milliseconds between steps |
| Run command | Runs a command line, optionally hidden and waited for. The command gets the gesture name, target window and more in `GESTREL_*` environment variables; see the [configuration reference](../config-reference.md) (in Chinese) |

Send keys and Type text first activate the window that was under the cursor when you started drawing, and window actions act on that window directly, so a gesture always affects the window you drew on, not necessarily the foreground window.

### Gesture library

Every gesture is shown as a card: custom gestures first, then button chords, directions, bends and symbols. Search, or filter by Custom / Button chords / System.

- Gestures with a lock are built-in System gestures. They can't be deleted or renamed, but you can reinforce them with your own strokes in Learning mode.
- "N used" on a card shows how many program groups bind it; hover for the list.
- The card's "⋯" menu (or right-click): Practice in Learning mode, Rename, Delete gesture (custom gestures only, with undo).
- The Learning mode button is where you create new gestures; see below.

### General

| Group | Settings |
|---|---|
| Trigger & behavior | Trigger mouse button (right, middle, side 1, side 2); temporary bypass key (`Ctrl` / `Alt` / `Shift`); auto-pause in full-screen apps |
| Trail & feedback | Show gesture trail, trail color, trail width; live action hint; notify on unrecognized gesture (off by default) |
| System & appearance | Language (follow system / Simplified Chinese / English); appearance (follow system / light / dark); theme (Blue Crystal / Teal Jade / Warm Terracotta, with a matching tray icon); start with Windows; run as administrator |
| Configuration backup | Export config, export rule pack, import config, open the config folder; also shows whether Gestrel runs in portable or standard mode |

Advanced values such as the movement threshold, the hold time for native drags and the recognition strictness aren't shown in Settings. Edit `config.json` if you need them; see the [configuration reference](../config-reference.md).

### About

Shows the version, with Copy version info (please include it in bug reports); links to the GitHub repository, the changelog and issue reporting; and the privacy promise and license.

## Learning mode

Use Learning mode to practice gestures, check recognition and create new gestures. Open it from Learning mode in the tray menu, the Learning mode button in the Gesture library, or Practice in Learning mode on a gesture card.

While Learning mode is on, you can hold the right button and draw **anywhere on screen**, including over Settings. Gestrel only shows what it recognized and **runs no actions**; the tray tooltip says "learning mode". Close the Learning mode window or click Exit learning mode to return to normal.

**Practice gestures**:

1. Search the list on the left, or filter by Dirs / Bends / Shapes / Custom.
2. Click the play button next to a gesture to watch it being drawn; a faint trail stays behind for you to trace.
3. Draw it yourself. The result says whether it matched the target, or which gesture it was recognized as, with the similarity.
4. With no target selected you're on the Free draw pad: draw anything to see the closest gestures and their similarity.

**New gesture**:

1. Switch to New gesture and draw the same shape **3 times** anywhere on screen (progress shows 1/3, 2/3, 3/3).
2. If it is very similar to an existing gesture, you're told which one and how similar. Similar gestures are easily confused, so prefer a more distinct shape.
3. Enter a name and click Create gesture. It works immediately; then bind an action to it under Programs & actions.

If Notify on unrecognized gesture is on under General, a notification appears when a stroke isn't recognized. Click it to practice or add that gesture in Learning mode.

## Administrator windows and full-screen programs

- **Administrator windows**: Windows doesn't let a normal program send input to an elevated window (Task Manager, an administrator terminal), so gestures don't work there and Gestrel tells you once. If you need them, turn on Run as administrator under General and accept the UAC prompt, then click Restart elevated to restart the background process with administrator rights. This is independent of Start with Windows: with autostart on, Gestrel starts elevated at sign-in; with it off, starting Gestrel manually also elevates.
- **Full-screen programs**: by default Gestrel pauses in full-screen games and videos, the right button goes straight to the program, and the tray icon shows the no-entry badge. It resumes when you leave full screen. Turn off Auto-pause in full-screen apps under General to change this.
- Games that read raw input aren't supported.

## Configuration, import and export, portable version

- All settings live in one `config.json`:
  - Installed version: `%AppData%\Gestrel\config.json`
  - Portable version: `config.json` in the program folder (the zip ships with a `portable.flag` marker), so you can copy the whole folder to another PC
- Edit it in any text editor; changes apply when you save. If the file has an error, Gestrel keeps using the last valid configuration and the notification says where the error is. See the [configuration reference](../config-reference.md) for the format.
- **Export config** saves the whole configuration to one JSON file for backup or migration.
- **Export rule pack (incremental sharing)**: click *Export rule pack* under *General → Configuration backup* to choose specific scopes, or right-click a program group in *Programs & actions* and pick *Export this program group*. Rule packs (`kind: "patch"`) exclude settings and disabled apps and automatically bundle any custom gestures referenced by the exported bindings.
- **Import config** accepts Gestrel `.json` (both full configs and incremental rule packs) and StrokeIt `.cfg` files.
  - Importing a full Gestrel configuration replaces the current one.
  - Importing an incremental rule pack enters **smart merge mode** (preserving your settings, disabled apps, and unrelated program groups), matching groups by rules or name with overwrite-all, skip-all, or per-conflict selection.
  - Importing from StrokeIt first lists the bindings that can be converted, the ones that conflict with existing bindings (overwrite all, skip all, or decide one by one), and the gestures and plug-in actions skipped because Gestrel has no equivalent.
  - Either way, if the configuration contains actions that start external programs or commands, they are listed one by one before anything is imported. Only continue if you trust the source.
- Logs are kept in `%LocalAppData%\Gestrel\logs\` (up to 7 files of 5 MB). They record gesture names, process names, errors and hook statistics, never stroke coordinates, window titles or typed text.

## Troubleshooting

**The context menu doesn't appear, or appears slowly, after a right click.**
Click the tray icon to pause Gestrel and try again. If it works while paused, copy the version info from About and open an issue naming the program. Meanwhile, add that program to Disabled programs.

**Gestures don't work in a program.**
Check the tray icon for the no-entry badge: the program may be in Disabled programs, in full screen, or running as administrator. If the hint says "(no action here)", the gesture was recognized but the program group binds no action for it and doesn't use the global gestures.

**A gesture is often recognized as another one, or not at all.**
Practice it in Learning mode to see what it's recognized as. Reinforce a system gesture with your own strokes; for a custom gesture, choose a shape that differs more from the others.

**I want a normal right-drag in a program.**
Hold `Ctrl` while right-dragging, or hold the right button still for about half a second before dragging.

**The mouse or keyboard seems stuck.**
Press `Ctrl`, `Alt`, `Shift` and `Win` once each. If that doesn't help, press `Ctrl+Shift+Esc` to open Task Manager, end `Gestrel.exe`, and please open an issue.

## Privacy

Gestrel works entirely offline: no network, no telemetry, no account. A stroke is written to the configuration only when you save it as a gesture sample, and only as a normalized shape without screen positions. See [PRIVACY.md](../../PRIVACY.md).
