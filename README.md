# Gestrel

[简体中文](README.zh-CN.md)

Lightweight, pure mouse gestures for Windows 11. Hold the right mouse button, draw a stroke anywhere on screen, and Gestrel runs an action on the window under the cursor.

Gestrel keeps what made StrokeIt great (a rich built-in gesture library, learn any shape anywhere on screen, per-program actions, drag-and-drop window finder, extensible actions) and rebuilds it for Windows 11: mixed-DPI multi-monitor, ARM64, readable JSON config, and an open specification with regression tests.

- **Small & pure**: the resident `Gestrel.exe` is a Native AOT single file of a few MB using only a mouse hook (no keyboard hook, no runtime required). The settings app uses the .NET 10 Desktop Runtime.
- **Safe input handling**: zero-allocation hook path, self-healing hooks, and hold-key bypass (`Ctrl` by default) to pass drags straight through.
- **Private**: no network access, no telemetry. Strokes are stored only as normalized samples you save.

## Install

- Download `Gestrel-<version>-<arch>-setup.exe` or the portable zip from [Releases](../../releases), then check its SHA-256 and build provenance (`gh attestation verify <file> --repo <owner>/gestrel`).
- After 1.0: `winget install Gestrel.Gestrel`, or `scoop install extras/gestrel`.

## Quick start

| Gesture | Action |
| --- | --- |
| ↓→ (`Down-Right`) | Close window (`Ctrl+W` in browsers) |
| ← / → (`Left` / `Right`) | Back / forward |
| ↑ / ↓ (`Up` / `Down`) | Maximize-restore / minimize |
| ↑↓ (`Up-Down`) | Refresh |
| ○ clockwise / counter-clockwise | Volume up / down |

Press `Esc` while drawing to cancel, hold `Ctrl` (configurable to `Alt`/`Shift`) to temporarily bypass gestures, or click the tray icon to pause. Open **Learning mode** from Settings or the tray menu to draw anywhere on screen and reinforce existing gestures or teach new ones.

See the [user guide](docs/user-guide/README.md) and the [configuration reference](docs/config-reference.md).

## Coming from StrokeIt

| StrokeIt | Gestrel |
| --- | --- |
| Built-in gesture library | 43 curated, conflict-free built-in system gestures with direction arrows |
| Learn any gesture | Global Learning Mode: draw anywhere on screen to reinforce or create gestures (with conflict warnings) |
| Per-application actions & disable | Program groups + Disabled programs list with drag-and-drop Finder Tool and wildcard fuzzy match (`*`, `?`, `[abc]`) |
| Action plug-ins | Option-driven built-in actions plus external commands with context in environment variables |
| Binary config | Versioned JSON (`v2`) with schema, real-time auto-save, and hot reload |
| StrokeIt config import | Not supported (the format isn't documented) |

## Known limitations

- Windows blocks input into administrator windows from non-elevated programs. Enable "Start as administrator" in Settings if you need gestures there.
- Games that read raw input aren't supported. Full-screen programs are excluded automatically.
- Wheel and rocker gestures are planned for 1.x.

## Build

```bash
dotnet build
dotnet test
dotnet run --project src/Gestrel.Daemon -- --dev
```

See [CONTRIBUTING.md](CONTRIBUTING.md). Requirements live in [specs/](specs), the architecture in [docs/architecture.md](docs/architecture.md).

## License

[MIT](LICENSE)
