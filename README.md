# Gestrel

[简体中文](README.zh-CN.md)

Mouse gestures for Windows 11. Hold the right button, draw a stroke, and Gestrel runs an action on the window under the cursor. Hotkeys can trigger the same actions.

Gestrel keeps what made StrokeIt great (learn any shape, per-program actions, extensible actions) and rebuilds it for Windows 11: mixed-DPI multi-monitor, ARM64, readable JSON config, and an open specification with regression tests.

- **Small**: the resident `Gestrel.exe` is a Native AOT single file of a few MB that needs no runtime (the settings app uses the .NET 10 Desktop Runtime).
- **Safe input handling**: zero-allocation hook path, self-healing hooks, and fail-safe release of every swallowed key.
- **Private**: no network access, no telemetry. Strokes are stored only as normalized samples you save.

## Install

- Download `Gestrel-<version>-<arch>-setup.exe` or the portable zip from [Releases](../../releases), then check its SHA-256 and build provenance (`gh attestation verify <file> --repo <owner>/gestrel`).
- After 1.0: `winget install Gestrel.Gestrel`, or `scoop install extras/gestrel`.

## Quick start

| Gesture | Action |
| --- | --- |
| ↓→ | Close window (Ctrl+W in browsers) |
| ← / → | Back / forward |
| ↑ / ↓ | Maximize-restore / minimize |
| ↑↓ | Refresh |
| ○ clockwise / counter-clockwise | Volume up / down |

Press Esc while drawing to cancel. Click the tray icon to pause. See the [user guide](docs/user-guide/README.md) and the [configuration reference](docs/config-reference.md).

## Coming from StrokeIt

| StrokeIt | Gestrel |
| --- | --- |
| Learn any gesture | Yes, three samples, with conflict warnings |
| Per-application actions | Program groups that match process, path, window class, or title regex |
| Action plug-ins | Built-in actions plus external commands with context in environment variables |
| Binary config | Versioned JSON with a schema, hot reload, and automatic backups |
| StrokeIt config import | Not supported (the format isn't documented) |

## Known limitations

- Windows blocks input into administrator windows from non-elevated programs. Enable "Start as administrator at logon" if you need gestures there.
- Games that read raw input aren't supported. Full-screen programs are excluded automatically.
- Wheel and rocker gestures and key remapping are planned for 1.x.

## Build

```bash
dotnet build
dotnet test
dotnet run --project src/Gestrel.Daemon -- --dev
```

See [CONTRIBUTING.md](CONTRIBUTING.md). Requirements live in [specs/](specs), the architecture in [docs/architecture.md](docs/architecture.md).

## License

[MIT](LICENSE)
