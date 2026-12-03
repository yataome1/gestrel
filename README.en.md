<p align="center"><img src="assets/gestrel-256.png" width="96" alt="Gestrel"></p>

<h1 align="center">Gestrel</h1>

<p align="center">Lightweight, pure mouse gestures · Windows</p>

<p align="center">
  <a href="https://github.com/yataome1/gestrel/actions/workflows/ci.yml"><img src="https://github.com/yataome1/gestrel/actions/workflows/ci.yml/badge.svg" alt="CI"></a>
  <a href="LICENSE"><img src="https://img.shields.io/badge/license-MIT-blue.svg" alt="MIT"></a>
</p>

<p align="center"><a href="README.md">简体中文</a> | English</p>

Gestrel is a mouse gesture tool designed from the ground up for Windows. Hold the right button and draw a quick stroke anywhere on screen to close a window, switch tabs, go back or forward, change the volume… no hunting for buttons, no shortcuts to remember.

> The app is available in English and Simplified Chinese. Contributor documents (CONTRIBUTING, AGENTS, SECURITY) are in Simplified Chinese.

## Highlights

- **Works out of the box**: 49 built-in gestures, with the everyday actions already set up. No training or setup needed.
- **Stays out of your way**: a plain right click still opens the context menu; hold the right button still for half a second and you get the program's own right-drag; hold `Ctrl` to skip gestures for a moment; gestures pause automatically in full-screen games and videos.
- **One gesture, the right action in every program**: the same "↓→" closes a tab in browsers and File Explorer, and closes a window elsewhere. Browsers, File Explorer and Excel come with presets, and you can tailor any other program to your habits.
- **Several steps in one stroke**: a gesture can run a sequence of actions — key combinations (including direct `Win+Key` recording), window commands, volume, scrolling, clicks, opening a program or website, typing text.
- **Button chords for repeated actions**: hold the right button and click the left, middle or a side button, or turn the wheel, to act instantly without drawing. Keep holding to repeat — great for paging or scrolling a spreadsheet sideways.
- **Learning mode**: an animation shows how each gesture is drawn so you can practice it; draw a shape three times to create your own gesture, and you'll be warned if it's too close to an existing one.
- **Pause whenever you like**: click the tray icon to pause or resume; add programs where you never want gestures to the Disabled list by dragging a crosshair onto their window.
- **Light and quiet**: a download of just a few MB that uses very little while running in the background; the Settings window uses no memory once closed.
- **Fully offline**: no network, no telemetry, no account. Your strokes are written to your PC only when you save one as a gesture.
- **Made for Windows**: the trail stays right under the cursor across multiple monitors with different scaling; runs on x64 and ARM64 PCs; follows light / dark mode with three color themes; English and Simplified Chinese.
- **Instant save & shareable rule packs**: settings save themselves and can be undone; besides full backups and StrokeIt import, you can export **incremental rule packs** by program group to share with others and smart-merge them without overwriting personal settings; the portable version carries its configuration in its own folder.

## Getting started

### 1. Install

Download the file for your PC from [Releases](https://github.com/yataome1/gestrel/releases):

| File | Use |
|---|---|
| `Gestrel-x.y.z-win-x64-setup.exe` | Installer for most PCs. No administrator rights needed; optional start with Windows |
| `Gestrel-x.y.z-win-x64-portable.zip` | Portable: unzip and run `Gestrel.exe`; settings are kept in the same folder |
| `Gestrel-x.y.z-win-arm64-setup.exe` / `-portable.zip` | For PCs with ARM processors, such as some Surface devices and Copilot+ PCs |

Requirements: Windows 11 22H2 or later. The Settings window needs the [.NET 10 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/10.0) (about 55 MB, shared by all apps); the installer offers to download it if it's missing. Gestures themselves don't need it.

> The installer isn't code-signed yet, so on first run Windows may say "Windows protected your PC". Click "More info", then "Run anyway". To make sure the download is intact, see [Verifying downloads](#verifying-downloads) below.

### 2. Draw your first gesture

1. Once Gestrel is running, an origami kestrel appears in the notification area at the bottom right of the taskbar.
2. Over any window, **hold the right button**, draw down and then right (an "L"), and release.
3. The window closes. Try it in your browser: the same gesture closes just the current tab.

While you draw, a trail follows the cursor and a small hint shows which gesture was recognized and what will happen when you release.

### 3. Common gestures

| Gesture | All programs | In browsers |
|---|---|---|
| ← / → | Back / forward | Same |
| ↑ / ↓ | Maximize or restore / minimize | Same |
| ↓→ | Close window | Close tab |
| ↑↓ | Refresh | Same |
| →↓ | Move to the next monitor | Same |
| ↑← / ↓← | Go to start / go to end | Previous tab / go to end |
| ↑→ | — | Next tab |
| ←↑ / →↑ | — | Reopen closed tab / new tab |
| Circle clockwise / counter-clockwise | Volume up / down | Same |

Arrows follow the drawing order: "↓→" means down first, then right.

### 4. Handy tips

| To | Do this |
|---|---|
| Abandon a stroke | Press `Esc`, or click the left button |
| Right-drag normally just this once | Hold `Ctrl` and press the right button (or `Alt` / `Shift`, set in Settings) |
| Use a program's own right-drag | Hold the right button still for about half a second, then drag |
| Pause / resume gestures | Click the tray icon |
| Open Settings or Learning mode | Right-click the tray icon |

### 5. Make it yours

- **Change an action**: Settings → Programs & actions, double-click a gesture and pick the action you want; record any shortcut or chain several steps.
- **Set up a program separately**: under Programs & actions click Add program, drag the crosshair onto that program's window, then add gestures just for it.
- **No gestures in a program**: add it to Disabled programs.
- **Create your own gesture**: right-click the tray icon, open Learning mode, draw the new shape three times and name it, then give it an action under Programs & actions.
- **Practice a gesture**: in Learning mode, click the play button next to a gesture, watch the demo and trace it — you'll see right away whether you got it.

Every change applies immediately; there's nothing to save or restart. See the [user guide](docs/user-guide/README.md) for everything else.

## Verifying downloads

The installers aren't code-signed. Before allowing one to run for the first time, you can check that the download isn't damaged or swapped: each architecture comes with a `SHA256SUMS-win-<arch>.txt`. Download it into the same folder as the file and run in PowerShell:

```powershell
Select-String (Get-FileHash .\Gestrel-x.y.z-win-x64-setup.exe).Hash .\SHA256SUMS-win-x64.txt
```

If it prints the file name, the file is intact; if it prints nothing, the file differs from the release, so download it again.

## FAQ

**Gestures don't work in Task Manager and similar windows.**
Those windows run as administrator, and Windows doesn't let normal programs control them. If you need gestures there, turn on "Run as administrator" under Settings → General.

**Will gestures get in the way of games?**
Gestrel pauses automatically in full-screen programs, so the right button goes straight to the game. Add windowed games to Disabled programs.

**A gesture is often misrecognized.**
Check what it's recognized as in Learning mode and practice with the demo, or switch to a shape that feels more natural to you.

**How do I uninstall?**
Uninstall it from Windows Settings → Apps; the start-with-Windows entry is removed too. Your configuration is kept, so it's still there if you reinstall.

## Contributing

Bug reports and suggestions are welcome in [Issues](https://github.com/yataome1/gestrel/issues). For building from source, the project layout and development rules, see [CONTRIBUTING.md](CONTRIBUTING.md) and [AGENTS.md](AGENTS.md) (in Chinese).

## Acknowledgements

- [leoshone](https://github.com/leoshone) (my best colleague from the very beginning)
- Jinbao (my sun conure and Chief Morale Officer)
- Inspired by [StrokeIt](https://www.tcbmi.com/strokeit/). Gestrel is an independently designed and built open-source project, not affiliated with StrokeIt or its author.
- Built with [.NET](https://dotnet.microsoft.com/); the installer is made with [Inno Setup](https://jrsoftware.org/isinfo.php).

See [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md) for third-party notices and [PRIVACY.md](PRIVACY.md) for privacy details.

## License

[MIT](LICENSE)
