# Privacy

Gestrel works entirely offline.

- **No network.** Gestrel makes no network connections: no telemetry, no update checks, no accounts.
- **Keyboard hook.** It's installed only when hotkeys are enabled and at least one is configured. Each key press is compared with your configured chords in memory and then forgotten. Key contents are never stored, logged, or transmitted.
- **Mouse strokes.** They're kept in memory while you draw. A stroke is written to disk only when you save it as a gesture sample, and then only as a normalized shape (32 points in a 100×100 box, with no screen position). The last unrecognized stroke stays in memory, so you can learn it from the notification.
- **Window information.** Process names and window classes are used to match your program rules. Window titles are read only for `titleRegex` rules and never written to logs.

## Files Gestrel writes

| Path | Content |
| --- | --- |
| `%AppData%\Gestrel\config.json` | Your configuration |
| `%AppData%\Gestrel\backups\config-*.json` | The last 10 configurations |
| `%LocalAppData%\Gestrel\logs\gestrel-*.log` | Rolling log (7 files, 5 MB each): gesture names, process names, errors, and hook statistics |
| `HKCU\Software\Microsoft\Windows\CurrentVersion\Run\Gestrel` | Autostart entry (if enabled) |
| Task Scheduler `Gestrel (elevated)` | Only if you enable "Start as administrator at logon" |
| `Desktop\gestrel-diagnostics-*.zip` | Only when you export diagnostics: logs, a config with gesture shapes and typed text removed, and system info |

`--dev` mode uses `Gestrel-dev` folders instead.
