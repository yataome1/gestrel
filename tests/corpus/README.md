# Gesture corpus

`gestrel-replay eval tests/corpus` scores the recognizer here (FR-11: correct acceptance ≥ 97 %, false triggers ≤ 1 %; FR-13: built-in gestures must not conflict). CI fails below these thresholds.

## Contents

| Folder | Source | Notes |
| --- | --- | --- |
| `synthetic/` | `gestrel-replay corpus generate` (seed 20261122) | **Synthetic.** Built-in templates with random size (60–600 px), aspect, rotation (±10°), uneven speed and low-frequency tremor, plus 400 non-gesture strokes (random walks, zigzags, scribbles, spirals). Good for regressions, not a substitute for real users. |
| `recorded/` | Real people and devices | **Still to be collected before 1.0.** The plan calls for multiple people and devices (mice, touchpads, pens, and high-rate mice). |
| `events/` | Hook event streams (`.jsonl`) | Replayed by CI with expected swallow/pass decisions per line. |

## File format

```json
{ "gesture": "Down-Right", "source": "recorded", "device": "Logitech MX Master 3, 1000 Hz", "samples": [[x0, y0, x1, y1, ...], ...] }
```

Use `"gesture": null` for strokes that must not trigger (ordinary drags, jitter).

## Contributing samples

Record strokes with the test pad in Settings, or add a recorder build of the daemon with `--no-swallow --verbose`, then export only coordinates. Never include window titles, user names, or anything that identifies a person.
