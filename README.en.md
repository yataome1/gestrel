<p align="center"><img src="assets/gestrel-256.png" width="96" alt="Gestrel"></p>

<h1 align="center">Gestrel</h1>

<p align="center">Lightweight, pure mouse gestures · Windows</p>

<p align="center">
  <a href="https://github.com/yataome1/gestrel/actions/workflows/ci.yml"><img src="https://github.com/yataome1/gestrel/actions/workflows/ci.yml/badge.svg" alt="CI"></a>
  <a href="LICENSE"><img src="https://img.shields.io/badge/license-MIT-blue.svg" alt="MIT"></a>
</p>

<p align="center"><a href="README.md">简体中文</a> | English</p>

Gestrel is a mouse gesture tool for Windows. Hold the right button and draw a quick stroke anywhere on screen to control windows, switch tabs, scroll, or adjust volume — ready out of the box with built-in gestures, and infinitely extensible with your own custom gestures, per-app rules, and multi-step actions.

> The app is available in English and Simplified Chinese. Contributor documents (CONTRIBUTING, AGENTS, SECURITY) are in Simplified Chinese.

## Highlights

- **Infinitely customizable**: ships with 49 ready-to-use gestures, plus full freedom to draw and create **custom gestures** in Learning mode, define **per-app rules** (the same stroke does the right thing in each app), and chain single or **multi-step actions** (shortcuts including direct `Win+Key` recording, window controls, scrolling, clicks, media keys, launching apps/scripts, typing text) — effectively unlimited combinations tailored to your workflow.
- **Stays out of your way**: plain right-clicks open context menus as usual; holding still for half a second before dragging preserves native right-drag; hold `Ctrl` to bypass temporarily; auto-pauses in full-screen games and videos; click the tray icon anytime to pause/resume or add apps to Disabled programs.
- **Button chords & Learning mode**: hold the right button and click the left/middle/side button or turn the wheel to trigger repeatedly without drawing (great for paging and horizontal spreadsheet scrolling); Learning mode provides animated demos, conflict warnings, and 3-stroke custom gesture creation.
- **Portable & shareable rule packs**: edits apply instantly with undo; besides full backups and StrokeIt `.cfg` import, export **incremental rule packs** by program group to share with others and smart-merge them without overwriting personal settings; the portable build carries its config in its own folder.
- **Light, quiet, 100% offline**: a few-MB footprint with minimal background memory and zero Settings memory once closed; **no internet, no telemetry, no accounts** — strokes are written locally only when you explicitly save a gesture.
- **Native Windows polish**: crisp trails across multi-monitor DPI setups; x64 and ARM64 builds; follows system light/dark mode with three color themes; English and Simplified Chinese UI.

## Getting started

### 1. Install

Download from [Releases](https://github.com/yataome1/gestrel/releases):

| File | Use |
|---|---|
| `Gestrel-x.y.z-win-x64-setup.exe` | Installer (no admin rights needed; optional start with Windows) |
| `Gestrel-x.y.z-win-x64-portable.zip` | Portable zip: unzip and run `Gestrel.exe`; config stays in the same folder |
| `Gestrel-x.y.z-win-arm64-setup.exe` / `-portable.zip` | For ARM64 PCs (e.g. Surface, Copilot+ PCs) |

Requirements: Windows 10 or later. The Settings window requires the [.NET 10 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/10.0) (the installer prompts to download it if missing; background gestures themselves do not need it).

> Installers are not code-signed yet. If SmartScreen appears on first run, click "More info → Run anyway". See [Verifying downloads](#verifying-downloads) to check integrity.

### 2. Default common gestures

Once running, an origami kestrel icon appears in the system tray. Hold the right button and draw (arrows follow stroke order):

| Gesture | All programs | Browsers / File Explorer |
|---|---|---|
| ← / → | Back / forward | Same |
| ↑ / ↓ | Page up / page down | Same |
| ↓→ | Close window | Close tab |
| ↗ (`/ Up`) / ↙ (`/ Down`) | Maximize or restore / scroll to bottom | Same |
| ↑↓ | Refresh | Same |
| →↓ / →↑ | Minimize / toggle always on top | In browsers, →↑ opens a new tab |
| ↑→ / ↑← / ←↑ | — | Browsers: switch/reopen tabs; Explorer: ←↑ up one folder |
| Circle CW / CCW | Volume up / down | Same |
| Right + Left / Wheel | Scroll to top (`Ctrl+Home`) | Excel: Right + wheel scrolls 3 columns horizontally |

### 3. Quick controls & customization

| Goal | Action |
|---|---|
| Cancel a stroke mid-draw | Press `Esc` or click the left button |
| Bypass once / native right-drag | Hold `Ctrl` + right-click, or hold right button still ~0.5 s before dragging |
| Pause / resume, open Settings | Left-click tray icon to pause/resume; right-click for Settings or Learning mode |
| Customize gestures, apps & actions | Settings → Programs & actions to edit actions, drag the crosshair to add/disable apps; use Learning mode to draw a new shape 3 times |

See the [user guide](docs/user-guide/README.md) for full details.

## Verifying downloads

Place `SHA256SUMS-win-<arch>.txt` in the same folder as the downloaded file and run in PowerShell:

```powershell
Select-String (Get-FileHash .\Gestrel-x.y.z-win-x64-setup.exe).Hash .\SHA256SUMS-win-x64.txt
```

A matching filename output confirms the file is intact; no output means it differs — download again.

## FAQ

- **Gestures don't work in Task Manager or elevated windows?** Windows blocks non-elevated input into admin windows. Enable "Run as administrator" under Settings → General if needed.
- **Will gestures interfere with games?** Full-screen apps auto-pause by default; drag the crosshair to add windowed games to Disabled programs.
- **How do I uninstall?** Uninstall via Windows Settings → Apps. The autostart entry is removed automatically while your config is preserved.

## Contributing

Feedback and bug reports are welcome in [Issues](https://github.com/yataome1/gestrel/issues). See [CONTRIBUTING.md](CONTRIBUTING.md) and [AGENTS.md](AGENTS.md) (in Chinese) for building from source and contribution rules.

## Acknowledgements

- [leoshone](https://github.com/leoshone) (my best colleague from the very beginning)
- Jinbao (my sun conure and Chief Morale Officer)
- Inspired by [StrokeIt](https://www.tcbmi.com/strokeit/) (Gestrel is an independently designed and built open-source project, not affiliated with StrokeIt or its author).
- Built with [.NET](https://dotnet.microsoft.com/); installer packaged with [Inno Setup](https://jrsoftware.org/isinfo.php).

See [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md) and [PRIVACY.md](PRIVACY.md).

## License

[MIT](LICENSE)
