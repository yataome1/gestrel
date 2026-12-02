using Gestrel.Core.Localization;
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
            Bind("Right+Left", Loc.T("DefDesc.ScrollTop"), new KeysAction { Keys = "Ctrl+Home" }),
            Bind("Up", Loc.T("DefDesc.PageUp"), new KeysAction { Keys = "PageUp" }),
            Bind("Down", Loc.T("DefDesc.PageDown"), new KeysAction { Keys = "PageDown" }),
            Bind("Left", Loc.T("DefDesc.Back"), new KeysAction { Keys = "Alt+Left" }),
            Bind("Right", Loc.T("DefDesc.Forward"), new KeysAction { Keys = "Alt+Right" }),
            Bind("/ Up", Loc.T("DefDesc.ToggleMaximize"), new WindowAction { Op = WindowOperation.ToggleMaximize }),
            Bind("/ Down", Loc.T("DefDesc.ScrollBottom"), new KeysAction { Keys = "Ctrl+End" }),
            Bind("Up-Down", Loc.T("DefDesc.Refresh"), new KeysAction { Keys = "F5" }),
            Bind("Down-Right", Loc.T("DefDesc.CloseWindow"), new WindowAction { Op = WindowOperation.Close }),
            Bind("Right-Down", Loc.T("DefDesc.Minimize"), new WindowAction { Op = WindowOperation.Minimize }),
            Bind("Right-Up", Loc.T("DefDesc.ToggleTopmost"), new WindowAction { Op = WindowOperation.ToggleTopmost }),
            Bind("Circle-CW", Loc.T("DefDesc.VolumeUp"), new MediaAction { Key = MediaKey.VolumeUp }, new MediaAction { Key = MediaKey.VolumeUp }),
            Bind("Circle-CCW", Loc.T("DefDesc.VolumeDown"), new MediaAction { Key = MediaKey.VolumeDown }, new MediaAction { Key = MediaKey.VolumeDown }),
        ]);

        c.Apps.Add(new AppRule
        {
            Name = "File Explorer",
            Match = new AppMatch { Process = "explorer.exe", WindowClass = "CabinetWClass" },
            InheritGlobal = true,
            Gestures =
            [
                Bind("Left-Up", Loc.T("DefDesc.UpFolder"), new KeysAction { Keys = "Alt+Up" }),
                Bind("Down-Right", Loc.T("DefDesc.CloseTab"), new KeysAction { Keys = "Ctrl+W" }),
            ],
        });
        c.Apps.Add(new AppRule
        {
            Name = "Microsoft Excel",
            Match = new AppMatch { Process = "EXCEL.EXE" },
            InheritGlobal = true,
            Gestures =
            [
                Bind("Right+WheelUp", Loc.T("DefDesc.ScrollLeft3"), new KeysAction { Keys = "WheelLeft*3" }),
                Bind("Right+WheelDown", Loc.T("DefDesc.ScrollRight3"), new KeysAction { Keys = "WheelRight*3" }),
            ],
        });
        c.Apps.Add(new AppRule
        {
            Name = "Browsers",
            Match = new AppMatch { Process = "chrome.exe|msedge.exe|firefox.exe|brave.exe|vivaldi.exe|opera.exe" },
            InheritGlobal = true,
            Gestures =
            [
                Bind("Down-Right", Loc.T("DefDesc.CloseTab"), new KeysAction { Keys = "Ctrl+W" }),
                Bind("Up-Right", Loc.T("DefDesc.NextTab"), new KeysAction { Keys = "Ctrl+Tab" }),
                Bind("Up-Left", Loc.T("DefDesc.PrevTab"), new KeysAction { Keys = "Ctrl+Shift+Tab" }),
                Bind("Right-Up", Loc.T("DefDesc.NewTab"), new KeysAction { Keys = "Ctrl+T" }),
                Bind("Left-Up", Loc.T("DefDesc.ReopenTab"), new KeysAction { Keys = "Ctrl+Shift+T" }),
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

    private static GestureBinding Bind(string gesture, string description, params ActionSpec[] actions) =>
        new() { Gesture = gesture, Description = description, Actions = actions.ToList() };
}
