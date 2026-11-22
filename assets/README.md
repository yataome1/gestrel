# Assets

| File | Use |
| --- | --- |
| `gestrel.ico`, `gestrel-256.png` | Application and desktop icon (design 02, origami kestrel). Embedded in both executables and the installer. |
| `gestrel-config.ico` | Configuration-file icon, reserved for a future file association. Gestrel doesn't take over `.json`. |
| `tray-running.png`, `tray-paused.png`, `tray-disabled.png` | Previews of the tray icon states. The real tray icons are drawn at runtime at the system's small-icon size by `src/Gestrel.Platform.Windows/Tray/TrayIcons.cs`. |
| `icon-concepts/` | The ten candidate designs (SVG) and `index.html` for comparing them. |

Regenerate the icon files with `python3 tools/scripts/make_icon.py`. If you change the tray geometry, change it in both that script and `TrayIcons.cs`.
