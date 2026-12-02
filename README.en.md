<p align="center"><img src="assets/gestrel-256.png" width="96" alt="Gestrel"></p>

<h1 align="center">Gestrel</h1>

<p align="center">Lightweight, pure mouse gestures · Windows 11 x64 / ARM64</p>

<p align="center">
  <a href="https://github.com/yataome1/gestrel/actions/workflows/ci.yml"><img src="https://github.com/yataome1/gestrel/actions/workflows/ci.yml/badge.svg" alt="CI"></a>
  <a href="LICENSE"><img src="https://img.shields.io/badge/license-MIT-blue.svg" alt="MIT"></a>
</p>

<p align="center"><a href="README.md">简体中文</a> | English</p>

> The user interface is available in English and Simplified Chinese. Project documents (CONTRIBUTING, AGENTS, SECURITY, specs) are in Simplified Chinese.

Hold the right mouse button, draw a stroke anywhere on screen, and Gestrel runs an action on the window under the cursor: close, minimize, go back, refresh, switch tabs, change the volume… A plain right click still opens the context menu as usual.

## Features

- **Ready to use**: 49 built-in gestures, no training needed — 43 single strokes (directions, bends, back-and-forth, circles, letters `A`–`Z` and more) and 6 right-button chords (right + left / middle / side button / wheel); browsers, File Explorer, Excel and VS Code come with preset program-specific actions
- **Learning mode**: watch how each gesture is drawn and trace it to practice; draw anywhere on screen to see the closest gestures with their similarity; draw a shape 3 times to create a new gesture, with a warning when it is too close to an existing one
- **Per-program setup**: program groups have their own bindings and can also use the global ones; the Disabled programs list matches by process, window class or title, with wildcards (`*`, `?`, `[abc]`) and a drag-and-drop crosshair finder
- **Rich actions**: key combinations (including mouse buttons, vertical and horizontal wheel, and repeat counts), window operations (maximize, minimize, close, move to the next monitor), media keys, action sequences, and external commands with context in environment variables
- **Small**: the resident `Gestrel.exe` is a Native AOT single file of a few MB that installs only a low-level mouse hook and needs no .NET runtime; the Settings app runs separately and uses no memory once closed
- **Robust**: the hook callback never allocates or blocks, and the hook reinstalls itself if Windows removes it; hold `Ctrl` (or `Alt` / `Shift`) to let a right-drag through; full-screen programs are excluded automatically; no failure can leave the mouse or keyboard stuck
- **Fully offline**: no network access, no telemetry, no account; a stroke is written to the config only when you save it as a sample, and only as a normalized shape
- **Made for Windows 11**: mixed-DPI multi-monitor setups, x64 and ARM64; light / dark / follow system, three color themes with a matching tray icon; English and Simplified Chinese
- **Readable config**: versioned JSON with a schema, saved and hot-reloaded as you change it, with undo; import StrokeIt `.cfg` files; the portable version keeps its config next to the program

## Installation

Download from [Releases](https://github.com/yataome1/gestrel/releases):

- `Gestrel-x.y.z-win-x64-setup.exe` — installer (per-user, no administrator rights needed, optional autostart)
- `Gestrel-x.y.z-win-x64-portable.zip` — portable; unzip and run, the config is stored in the program folder
- `Gestrel-x.y.z-win-arm64-setup.exe` / `Gestrel-x.y.z-win-arm64-portable.zip` — for ARM64 devices such as Copilot+ PCs

System requirements:

- Windows 11 22H2 or later, x64 or ARM64; Windows 10 and 32-bit systems are not supported
- Gestures need no runtime. The Settings app needs the [.NET 10 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/10.0) (about 55 MB, shared by all apps); the installer offers to download it if it is missing

> The installer is not code-signed. On first run Windows SmartScreen may say "Windows protected your PC"; click "More info", then "Run anyway".

### Verifying downloads

The installers are not code-signed. Before allowing one to run for the first time, you can verify the download:

- **Checksum**: each architecture has a `SHA256SUMS-win-<arch>.txt`. Download it into the same folder as the file, then run in PowerShell:

  ```powershell
  Select-String (Get-FileHash .\Gestrel-x.y.z-win-x64-setup.exe).Hash .\SHA256SUMS-win-x64.txt
  ```

  It prints the matching file name if the file is intact, and nothing if it is not.
- **Build provenance**: confirms the file was built by this repository's release workflow from a public commit. Available once the repository is public: with the [GitHub CLI](https://cli.github.com/) installed, run `gh attestation verify <file> --repo yataome1/gestrel`.

A checksum catches a corrupted or swapped download; build provenance confirms the file really came from this repository. Neither replaces code signing, so the first run still needs the steps above.

## Default gestures

Hold the right button, draw one of these shapes and release. Change, add or override them per program under Settings → Programs & actions.

| Gesture | Global action | In browsers |
|---|---|---|
| ← / → | Back / forward | Same |
| ↑ / ↓ | Maximize or restore / minimize | Same |
| ↓→ | Close window | Close tab |
| ↑↓ | Refresh (`F5`) | Same |
| →↓ | Move to the next monitor | Same |
| ↑← / ↓← | Go to start (`Home`) / end (`End`) | Previous tab / go to end |
| ↑→ | — | Next tab |
| ←↑ / →↑ | — | Reopen closed tab / new tab |
| Circle clockwise / counter-clockwise | Volume up / down | Same |

Everyday use:

| To | Do this |
|---|---|
| Cancel a stroke | `Esc`, or click the left button |
| Let one right-drag through | Hold `Ctrl` and press the right button; switch to `Alt` / `Shift` in Settings |
| Use a program's own right-drag | Hold the right button still for about half a second, then drag |
| Pause / resume | Click the tray icon |
| Learning mode, Settings, config folder | Right-click the tray icon |

See the [user guide](docs/user-guide/README.md) and the [configuration reference](docs/config-reference.md).

## Known limitations

- Windows blocks input into administrator windows (such as Task Manager) from programs that are not elevated. Turn on "Run as administrator" in Settings if you need gestures there.
- Games that read raw input are not supported; gestures are disabled in full-screen programs by default.
- StrokeIt import skips gestures and plug-in actions that have no Gestrel equivalent, and lists them, along with any external programs, before importing.

## Building from source

Requires Windows 11 and the .NET 10 SDK (pinned in `global.json`); publishing the Native AOT build also needs the Visual Studio 2022 Build Tools ("Desktop development with C++"). See [CONTRIBUTING.md](CONTRIBUTING.md) (in Chinese).

```powershell
dotnet build                                          # build (warnings are errors)
dotnet test                                           # unit tests; integration tests need GESTREL_INTEGRATION=1
dotnet run --project src/Gestrel.Daemon -- --dev      # run in development with a separate config folder
dotnet publish src/Gestrel.Daemon -c Release -r win-x64 -p:GestrelAot=true -o out/app   # Native AOT daemon
dotnet publish src/Gestrel.Settings -c Release -r win-x64 --self-contained false -o out/app  # Settings app
```

The installer is built from [packaging/installer/gestrel.iss](packaging/installer/gestrel.iss) (Inno Setup 6). Pushing a `vX.Y.Z` tag makes CI build the x64 and ARM64 installers, portable zips and checksums, and create a draft release.

## Project structure

```
├── .github/                    CI, release and CodeQL workflows, issue / PR templates
├── assets/                     app icon, config-file icon, tray icon previews, icon concepts
├── docs/                       architecture, config reference, design system, requirements matrix, ADRs, user guide, acceptance guides
├── packaging/                  Inno Setup script, winget and scoop manifests
├── schemas/                    JSON Schema for config.json
├── specs/                      SDD: constitution (000) and spec / plan / tasks for each feature
├── src/
│   ├── Gestrel.Core/           platform-independent core: input state machine, recognizer, rules, config, localization
│   ├── Gestrel.Platform.Windows/  Win32 layer: low-level hook, input injection, window operations, trail overlay, tray
│   ├── Gestrel.Actions/        action execution: keys, windows, media, external commands
│   ├── Gestrel.Daemon/         resident Gestrel.exe (Native AOT)
│   └── Gestrel.Settings/       Gestrel.Settings.exe (WPF)
├── tests/                      unit, integration and Settings tests, gesture corpus and event replays
├── tools/                      gestrel-replay (replay, corpus evaluation, traceability), offline xUnit shim, icon scripts
├── AGENTS.md                   development rules for everyone (humans and AI assistants)
└── CONTRIBUTING.md             contribution guide
```

## How it is developed

The project follows **Spec-Driven Development**: each feature starts with a spec ([example](specs/001-input-capture/spec.md)), followed by a technical plan and a task list, and is then implemented and verified against its acceptance scenarios. Every requirement has an automated test or a manual acceptance record, and CI checks the mapping with `gestrel-replay trace` ([requirements matrix](docs/requirements-matrix.md)). All rules are in the [project constitution](specs/000-constitution.md) and [AGENTS.md](AGENTS.md).

## Acknowledgements

- Inspired by [StrokeIt](https://www.tcbmi.com/strokeit/). Gestrel is an independent open-source project, is not affiliated with StrokeIt or its author, and contains none of its code.
- The recognizer follows the published $1 Unistroke Recognizer (Wobbrock, Wilson, Li, UIST 2007) and Protractor (Li, CHI 2010) approaches as an independent implementation.
- [.NET](https://dotnet.microsoft.com/) (MIT)
- [Inno Setup](https://jrsoftware.org/isinfo.php) (Inno Setup License); the Simplified Chinese setup translation is maintained by Zhenghan Yang

See [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md) for all third-party notices and [PRIVACY.md](PRIVACY.md) for privacy details.

## License

[MIT](LICENSE)
