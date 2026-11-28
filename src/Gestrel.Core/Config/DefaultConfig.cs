using Gestrel.Core.Recognition;

namespace Gestrel.Core.Config;

/// <summary>The configuration written on first start (FR-15).</summary>
public static class DefaultConfig
{
    public static GestrelConfig Create()
    {
        var c = new GestrelConfig();
        EnsureBuiltInGestures(c);

        c.Global.Gestures.AddRange(
        [
            Bind("Left", new KeysAction { Keys = "Alt+Left" }),
            Bind("Right", new KeysAction { Keys = "Alt+Right" }),
            Bind("Up", new WindowAction { Op = WindowOperation.ToggleMaximize }),
            Bind("Down", new WindowAction { Op = WindowOperation.Minimize }),
            Bind("Down-Right", new WindowAction { Op = WindowOperation.Close }),
            Bind("Up-Down", new KeysAction { Keys = "F5" }),
            Bind("Right-Down", new WindowAction { Op = WindowOperation.MoveToNextMonitor }),
            Bind("Circle-CW", new MediaAction { Key = MediaKey.VolumeUp }, new MediaAction { Key = MediaKey.VolumeUp }),
            Bind("Circle-CCW", new MediaAction { Key = MediaKey.VolumeDown }, new MediaAction { Key = MediaKey.VolumeDown }),
            Bind("Up-Left", new KeysAction { Keys = "Home" }),
            Bind("Down-Left", new KeysAction { Keys = "End" }),
        ]);

        c.Apps.Add(new AppRule
        {
            Name = "Browsers",
            Match = new AppMatch { Process = "chrome.exe|msedge.exe|firefox.exe|brave.exe|vivaldi.exe|opera.exe" },
            InheritGlobal = true,
            Gestures =
            [
                Bind("Down-Right", new KeysAction { Keys = "Ctrl+W" }),
                Bind("Left-Up", new KeysAction { Keys = "Ctrl+Shift+T" }),
                Bind("Right-Up", new KeysAction { Keys = "Ctrl+T" }),
                Bind("Up-Right", new KeysAction { Keys = "Ctrl+Tab" }),
                Bind("Up-Left", new KeysAction { Keys = "Ctrl+Shift+Tab" }),
            ],
        });
        c.Apps.Add(new AppRule
        {
            Name = "File Explorer",
            Match = new AppMatch { Process = "explorer.exe", WindowClass = "CabinetWClass" },
            InheritGlobal = true,
            Gestures =
            [
                Bind("Up-Right", new KeysAction { Keys = "Alt+Up" }),
                Bind("Down-Right", new KeysAction { Keys = "Ctrl+W" }),
            ],
        });
        c.Apps.Add(new AppRule
        {
            Name = "Microsoft Excel",
            Match = new AppMatch { Process = "EXCEL.EXE" },
            InheritGlobal = true,
            Gestures =
            [
                Bind("Right+WheelUp", new KeysAction { Keys = "Shift+WheelUp*5" }),
                Bind("Right+WheelDown", new KeysAction { Keys = "Shift+WheelDown*5" }),
                Bind("Right+Left", new KeysAction { Keys = "Ctrl+Home" }),
            ],
        });
        c.Apps.Add(new AppRule
        {
            Name = "VS Code",
            Match = new AppMatch { Process = "Code.exe" },
            InheritGlobal = true,
            Gestures =
            [
                Bind("Down-Right", new KeysAction { Keys = "Ctrl+W" }),
                Bind("Up-Right", new KeysAction { Keys = "Ctrl+PageDown" }),
                Bind("Up-Left", new KeysAction { Keys = "Ctrl+PageUp" }),
                Bind("Left", new KeysAction { Keys = "Alt+Left" }),
                Bind("Right", new KeysAction { Keys = "Alt+Right" }),
            ],
        });
        return c;
    }

    /// <summary>
    /// FR-15: guarantees every system gesture exists in <paramref name="c"/> and is marked
    /// <see cref="GestureDefinition.BuiltIn"/>, without removing user-trained samples or custom gestures.
    /// </summary>
    public static bool EnsureBuiltInGestures(GestrelConfig c)
    {
        var changed = false;
        var existing = c.Gestures.ToDictionary(g => g.Name, StringComparer.Ordinal);
        var builtIns = BuiltInGestures.Create();
        var insertAt = 0;

        foreach (var (name, samples) in builtIns)
        {
            if (existing.TryGetValue(name, out var def))
            {
                if (!def.BuiltIn)
                {
                    def.BuiltIn = true;
                    changed = true;
                }

                if (def.Samples.Count == 0)
                {
                    def.Samples = samples.Select(s => StrokeMath.ToFlat(StrokeMath.NormalizeForStorage(s))).ToList();
                    changed = true;
                }
            }
            else
            {
                c.Gestures.Insert(insertAt, new GestureDefinition
                {
                    Name = name,
                    BuiltIn = true,
                    Samples = samples.Select(s => StrokeMath.ToFlat(StrokeMath.NormalizeForStorage(s))).ToList(),
                });
                changed = true;
            }

            insertAt++;
        }

        // FR-07: ensure all 6 built-in Right+* chord gestures always exist.
        foreach (var rockerName in BuiltInGestures.RockerNames)
        {
            if (existing.TryGetValue(rockerName, out var rocker))
            {
                if (!rocker.BuiltIn || rocker.Kind != GestureKind.Rocker)
                {
                    rocker.BuiltIn = true;
                    rocker.Kind = GestureKind.Rocker;
                    changed = true;
                }
            }
            else
            {
                c.Gestures.Insert(insertAt, new GestureDefinition
                {
                    Name = rockerName,
                    BuiltIn = true,
                    Kind = GestureKind.Rocker,
                    Samples = new List<double[]>(),
                });
                changed = true;
            }

            insertAt++;
        }

        // Clear stale builtIn flag on any non-system custom gesture.
        foreach (var g in c.Gestures)
        {
            if (g.BuiltIn && !BuiltInGestures.IsBuiltIn(g.Name))
            {
                g.BuiltIn = false;
                changed = true;
            }
        }

        return changed;
    }

    private static GestureBinding Bind(string gesture, params ActionSpec[] actions) =>
        new() { Gesture = gesture, Actions = actions.ToList() };
}
