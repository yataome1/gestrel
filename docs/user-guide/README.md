# Gestrel user guide

## Getting started

1. Run `Gestrel.exe`. An orange origami-kestrel icon appears in the notification area.
2. Hold the **right button**, draw a stroke, release. Down-then-right (an "L") closes the window under the cursor.
3. A plain right click still opens the context menu. Hold still for half a second and then drag to get the application's own right-drag.

Twenty gestures work out of the box: Left/Right (back/forward), Up (maximize/restore), Down (minimize), Down-Right (close window; Ctrl+W in browsers), Up-Down (F5), Right-Down (move to next monitor), circles (volume), and more. Press Esc or the left button to abandon a stroke.

## Tray icon

Left click pauses or resumes (also Ctrl+Alt+Shift+G). Right click opens the menu: settings, configuration folder, diagnostics export, and exit. Full color means running, gray means paused, and a red no-entry badge means disabled in the current program.

## Settings

- **Gestures**: draw three samples to create a gesture. You're warned when it resembles an existing one. Use the test pad to check recognition.
- **Programs & actions**: bind gestures to one or more actions globally or per program, or disable Gestrel in a program.
- **Hotkeys**: key chords run the same actions. Click the keys box and press the chord.
- Click a "not recognized" notification to learn that stroke as a new gesture.

## Administrator windows

Windows blocks input from non-elevated programs into elevated windows. Enable "Start as administrator at logon" if you need gestures there.

## Configuration and privacy

Everything lives in `%AppData%\Gestrel\config.json`. Edits apply on save, see the [configuration reference](../config-reference.md). Gestrel never uses the network. Strokes are stored only when you save them as samples, and only as normalized shapes.
