# Changelog

All notable changes follow [Keep a Changelog](https://keepachangelog.com/en/1.1.0/) and [Semantic Versioning](https://semver.org/).

## [Unreleased]

## [1.1.1-rc.1] - 2026-12-09

### Fixed

- **Window minimize Z-order / topmost regression with trail overlay**: `LayeredSurface.Present()` and `LayeredSurface.Hide()` now use atomic `SetWindowPos` with `SWP_NOACTIVATE | SWP_NOZORDER` instead of `ShowWindow(SW_SHOWNA / SW_HIDE)`, preventing non-topmost windows minimized via gesture from becoming stuck always-on-top after restoring from the taskbar.

## [1.1.0] - 2026-12-03

### Added

- **Incremental rule pack export & smart merge import (FR-45, FR-46)**:
  - Export a single program group (or global rules) directly from the *Programs & actions* right-click context menu, or pick one or more scopes via *General → Configuration backup → Export rule pack* (`ExportPatchWindow`, unified checklist with all scopes unchecked by default and a pixel-aligned tri-state *Select all* header).
  - Exported `kind: "patch"` JSON files exclude `settings` and `disabledApps` and automatically bundle only the custom gestures referenced by the exported bindings.
  - Unified *Import config* auto-detects `kind: "patch"` files and opens the Fluent 2 merge preview dialog (`PatchImportWindow`) with equivalent-match / group-name merging, 3-way conflict resolution (*Overwrite all / Skip all / Choose per conflict*), custom gesture shape conflict handling, and mandatory FR-33 external command confirmation.

### Fixed

- **`Win + Key` direct shortcut recording (FR-47)**: pressing `Win+D`, `Win+E`, `Win+Tab`, `Win+Shift+S`, `Win+Arrow`, etc. inside the *Actions Editor* key recorder now records `Win+...` directly without triggering Windows shell hotkeys or opening the Start Menu, using a focus-scoped transient `WH_KEYBOARD_LL` strictly inside `Gestrel.Settings.exe` (immediately unhooked on focus loss/window close; `Gestrel.exe` daemon remains zero keyboard hooks).
- **Dynamic localization for default binding descriptions**: built-in default descriptions (`DefDesc.*`) now automatically follow the active UI language (EN ↔ ZH) regardless of which locale generated `config.json`, while preserving user-customized descriptions verbatim; first-run default configs also initialize the OS locale before creation.
- **No false "Input hook reinstalled" toast after lock screen**: `TrayHost` now tracks `WTS_SESSION_LOCK` and gives a 5-second grace period + baseline reset on unlock/resume, and watchdog self-healing runs silently in logs without intrusive toast notifications.
- **StrokeIt `.cfg` bare-character hotkey import**: `StrokeItImporter` now parses printable keys written outside brackets in `keys, hotkey` (e.g. `"[ALT_DOWN][SHIFT_DOWN]s[SHIFT_UP][ALT_UP]"`) and held-modifier `keys, keys` expressions.

### Changed

- **Unified `Windows` branding copy (FR-48)**: updated product positioning from "Windows 11" to "Windows" in the About page tagline (EN/ZH), `README.md`, `README.en.md`, `docs/user-guide/`, and `docs/design-system.md` while keeping minimum OS version requirements intact.
- **Design system & static guardrails**: documented multi-select list dialog rules in `docs/design-system.md` §8 and added `DesignSystemTests` coverage verifying every localization key referenced in `Gestrel.Settings` exists in `Strings.cs`.

## [1.0.0] - 2026-12-02

### Added

- **Curated v1.0.0 default configuration** with localized descriptions (`PageUp`/`PageDown` scrolling, `Right+Left` scroll-to-top, `/ Up` maximize/restore, `/ Down` scroll-to-bottom, `Down-Right` close window globally / close tab in Browsers & File Explorer, `Right-Down` minimize, `Right-Up` toggle always-on-top, and preset groups for `File Explorer`, `Microsoft Excel`, and `Browsers`).
- **Custom gesture descriptions** (`description` field on bindings) shown in *Programs & actions* alongside the always-visible step count badge (`x 步` / `x steps`), with StrokeIt import preserving original action names.
- **Zero-allocation idle daemon memory optimization** (`FullscreenDetector`, foreground window caching, one-shot 5-minute idle working-set trim, `System.GC.ConserveMemory=9`, and Learning Mode offline backoff) — resident idle memory settles around ~0.5–1 MB.
- **Fluent 2 restrained typography & design system** (`docs/design-system.md` + `DesignSystemTests`): 3 live themes (`blue`/`teal`/`terra`), zero-Emoji 15-icon vector library, Normal-weight CJK typography hierarchy, and slim config serialization omitting unmodified built-in gestures.
- **Multi-file StrokeIt `.cfg` importer** with conflict resolution (*Overwrite all / Skip all / Choose per conflict*) and hybrid portable mode (`portable.flag`).

- **49 curated built-in system gestures** inspired by StrokeIt (43 single-stroke gestures: cardinals, 45° diagonals, multi-segment bends, back-and-forth hairpins, circles, letters `A`–`Z`, `3`, and `?`, plus **6 built-in Right + mouse button / wheel chord gestures**: `Right+Left`, `Right+Middle`, `Right+X1`, `Right+X2`, `Right+WheelUp`, `Right+WheelDown`), marked as non-deletable/non-renameable system gestures (`config.json` v2 with automatic migration from v1) and displayed in a predictable grouped order with custom gestures pinned first.
- **Global Learning Mode**: floating topmost window (`LearningWindow`) connected to the daemon over a local-only named pipe so you can draw anywhere on screen without running actions, inspect Top-3 matched gestures with similarity scores, reinforce existing gestures, or teach new custom gestures.
- **Directional arrows & chord icons on every gesture graphic** (`GestureThumb`): start dot, filled end arrowhead, mid-path directional chevrons, visual separation for back-and-forth strokes, and distinct vector mouse-button / scroll-wheel icons for all 6 `Right+*` chord gestures.
- **Disable Gestrel in selected programs** (`Disabled programs` under Tab 1): match by process name, window class, or window title with optional fuzzy wildcard matching (`*`, `?`, `[abc]`, `[a-z]`, `[!abc]`) and a **drag-and-drop Finder Tool (crosshair)**.
- **Bypass key option** in General settings (`Hold key to temporarily disable gestures`: `Ctrl` default / `Alt` / `Shift`).
- **Theme setting (FR-44)**: choose *Follow system* (default), *Light*, or *Dark* under *General → System & interface* with live switching and theme-adaptive status bar, card borders, and semantic colors.
- **About tab** showing version, MIT license, local-only privacy summary, GitHub link, and diagnostics export.
- **Single-instance Settings window** (Mutex + local Named Pipe activation).

### Changed

- **Streamlined 4-tab Settings UI** with **real-time auto-save & status-bar Undo**:
  - *Programs & actions* (main/first tab): drag-and-drop reordering for custom program groups, dedicated *Match rules…* dialog (also used when adding a program), full-height searchable bindings list (multi-action bindings rendered as `→` chains with a step-count badge and full numbered hover tooltip), unified two-column Add/Edit binding dialog (custom gestures sorted first, category filter, pinned `+ Add action` button, and full hover tooltip on the footer summary), and single-step removal (row button or Delete key) with status-bar Undo.
  - *Gesture library*: gallery card layout in canonical grouped order (custom gestures first) with directional-arrow / chord thumbnails, system lock badge, `●N` binding-count pill with hover details, and per-card `⋯` / right-click menu (Reinforce in Learning mode, Restore default recognition, Rename, Delete with Undo); removed per-sample deletion and standalone Used-by list.
  - *General*: 4 clean groups (Trigger with bypass key, Trail & feedback with preset swatches, System & interface with Language + Theme + linked autostart/elevated checkboxes, and full-config Backup).
  - *About*: version, local-only privacy summary, MIT license, GitHub link, and diagnostics export.
- **Global keyboard focus visual & closed-ComboBox wheel guards**: suppressed WPF's focus-rectangle adorner (`FocusVisualStyle`) so holding `Alt` no longer displays random bold focus frames, and prevented closed `ComboBox` controls from changing values on mouse-wheel scroll while keeping normal page scrolling intact.
- **Option-driven Action Editor & Input Injection**:
  - Key combinations now record single keys including `Backspace` and `Delete`, add a **Custom…** builder dialog supporting `Ctrl`/`Alt`/`Shift`/`Win` + keyboard keys (`F1`–`F24`, `PrintScreen`, etc.) + **mouse buttons & vertical/horizontal scroll wheel** (`MouseLeft`/`Right`/`Middle`/`X1`/`X2`, `WheelUp`/`WheelDown`/`WheelLeft`/`WheelRight`) + **scroll step frequency** (`*N`, 1–100 notches) + multi-chord sequences, and automatically position at the gesture start point with stepped modifier settle timing for reliable Excel/browser compatibility.
  - Scroll actions support optional `Ctrl`/`Alt`/`Shift` modifiers (e.g. `Shift + Scroll Down ×5` for Excel horizontal scrolling), and Click actions now include `X1`/`X2` side buttons.
- Live hint overlay is now clamped inside the active monitor's bounds.
- New icon set (design 02, origami kestrel): application, configuration-file, and three tray states.
- Settings UI uses software rendering, compact workstation GC (`System.GC.ConserveMemory`), and frozen drawing resources to reduce memory footprint.
- CI skips CodeQL analysis on private repositories and updates GitHub Actions versions.
- Project documents follow the same layout as the maintainer's other projects: `README.md` is now Simplified Chinese with English in `README.en.md` (replacing `README.zh-CN.md`) and is written for users — highlights, a getting-started guide and an FAQ, with StrokeIt credited only as the inspiration; `CONTRIBUTING.md`, `SECURITY.md`, `CODE_OF_CONDUCT.md` and the PR template are in Simplified Chinese; contributions require a DCO `Signed-off-by`; new `AGENTS.md` (with `CLAUDE.md` pointing to it) collects the rules for human and AI contributors.
- The user guide (`docs/user-guide/`) and `PRIVACY.md` are rewritten for the current feature set: Learning mode practice, button chords, the four-tab Settings, portable mode and StrokeIt import; references to the removed hotkeys, diagnostics export and configuration backups are gone.

### Removed

- Removed the Hotkeys feature (`WH_KEYBOARD_LL` keyboard hook, Hotkeys tab, pause hotkey, `specs/007-hotkeys`) to keep Gestrel focused as a pure, lightweight mouse gesture tool.
- Removed cluttered General/Backup controls (`MoveThresholdDip`, `HoldTimeoutMs`, `MinScore`, `TriggerModifiers`, per-group export, and 10-file backup history UI; internal defaults remain editable in JSON if desired).

### Fixed

- Settings UI now switches language immediately (FR-43), instead of keeping the previous language until restart.
- Daemon configuration hot-reload reliably detects atomic `config.json` replacements and immediately updates tray language (FR-40, FR-43).

## [0.9.0] - 2026-11-22

### Added

- Mouse gestures with a configurable trigger button and modifiers, click replay, native drag passthrough, and cancel (FR-01..06).
- Shape recognizer with bounded rotation and direction features, 20 built-in gestures, learning with conflict detection, and a live hint (FR-10..16).
- Program groups, inheritance, per-program disable, pause, full-screen and elevated-window handling (FR-20..26).
- Built-in actions, sequences, and external commands with context and timeouts, plus import confirmation (FR-30..33).
- Versioned JSON config with schema, hot reload, migration, backups, and import/export, tray, autostart, single instance, and Chinese/English UI (FR-40..43).
- Hotkeys sharing the action library (FR-50..53).
- Settings app, replay/corpus/trace tooling, and synthetic corpus.
