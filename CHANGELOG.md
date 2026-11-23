# Changelog

All notable changes follow [Keep a Changelog](https://keepachangelog.com/en/1.1.0/) and [Semantic Versioning](https://semver.org/).

## [Unreleased]

### Changed

- New icon set (design 02, origami kestrel): application, configuration-file, and three tray states.
- Settings UI now uses software rendering, compact workstation GC (`System.GC.ConserveMemory`), and frozen drawing resources to reduce memory footprint.
- CI skips CodeQL analysis on private repositories and updates GitHub Actions versions.

### Fixed

- Settings UI now switches language immediately upon saving (FR-43), instead of keeping the previous language until restart.
- Daemon configuration hot-reload now reliably detects atomic `config.json` replacements, immediately updates the tray tooltip language, and shows the reloaded notification (FR-40, FR-43).

## [0.9.0] - 2026-11-22

### Added

- Mouse gestures with a configurable trigger button and modifiers, click replay, native drag passthrough, and cancel (FR-01..06).
- Shape recognizer with bounded rotation and direction features, 20 built-in gestures, learning with conflict detection, and a live hint (FR-10..16).
- Program groups, inheritance, per-program disable, pause, full-screen and elevated-window handling (FR-20..26).
- Built-in actions, sequences, and external commands with context and timeouts, plus import confirmation (FR-30..33).
- Versioned JSON config with schema, hot reload, migration, backups, and import/export, tray, autostart, single instance, and Chinese/English UI (FR-40..43).
- Hotkeys sharing the action library (FR-50..53).
- Settings app, replay/corpus/trace tooling, and synthetic corpus.
