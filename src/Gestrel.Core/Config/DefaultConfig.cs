using Gestrel.Core.Recognition;

namespace Gestrel.Core.Config;

/// <summary>The configuration written on first start (FR-15).</summary>
public static class DefaultConfig
{
    public static GestrelConfig Create()
    {
        var c = new GestrelConfig();
        foreach (var (name, samples) in BuiltInGestures.Create())
        {
            c.Gestures.Add(new GestureDefinition
            {
                Name = name,
                Samples = samples.Select(s => StrokeMath.ToFlat(StrokeMath.NormalizeForStorage(s))).ToList(),
            });
        }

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
        return c;
    }

    private static GestureBinding Bind(string gesture, params ActionSpec[] actions) =>
        new() { Gesture = gesture, Actions = actions.ToList() };
}
