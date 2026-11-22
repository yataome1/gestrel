using Gestrel.Core.Input;

namespace Gestrel.Core.Config;

public sealed record HotkeyConflict(string Path, string Keys, string Message);

/// <summary>FR-52: duplicate hotkeys within a scope and clashes with chords Windows reserves.</summary>
public static class HotkeyConflicts
{
    /// <summary>Chords Windows handles itself; binding them either fails or breaks a system feature.</summary>
    public static IReadOnlyDictionary<KeyCombo, string> SystemReserved { get; } = new Dictionary<KeyCombo, string>
    {
        [KeyCombo.Parse("Win+L")] = "Lock",
        [KeyCombo.Parse("Ctrl+Alt+Delete")] = "Secure attention sequence",
        [KeyCombo.Parse("Ctrl+Shift+Esc")] = "Task Manager",
        [KeyCombo.Parse("Alt+Tab")] = "Switch windows",
        [KeyCombo.Parse("Win+Tab")] = "Task view",
        [KeyCombo.Parse("Win+D")] = "Show desktop",
        [KeyCombo.Parse("Win+E")] = "File Explorer",
        [KeyCombo.Parse("Win+R")] = "Run",
        [KeyCombo.Parse("Win+I")] = "Settings",
        [KeyCombo.Parse("Win+S")] = "Search",
        [KeyCombo.Parse("Win+X")] = "Quick link menu",
        [KeyCombo.Parse("Win+V")] = "Clipboard history",
        [KeyCombo.Parse("Win+A")] = "Quick settings",
        [KeyCombo.Parse("Win+N")] = "Notification center",
        [KeyCombo.Parse("Win+Shift+S")] = "Snipping Tool",
        [KeyCombo.Parse("Win+.")] = "Emoji panel",
        [KeyCombo.Parse("Win+Space")] = "Switch input language",
        [KeyCombo.Parse("Alt+F4")] = "Close window",
        [KeyCombo.Parse("Ctrl+Alt+Tab")] = "Switch windows",
        [KeyCombo.Parse("Ctrl+Esc")] = "Start",
    };

    public static List<HotkeyConflict> Find(GestrelConfig c)
    {
        var result = new List<HotkeyConflict>();
        Check(c.Global.Hotkeys, "global", result);
        for (var i = 0; i < c.Apps.Count; i++) Check(c.Apps[i].Hotkeys, $"apps[{i}]", result);

        if (KeyCombo.TryParse(c.Settings.PauseHotkey, out var pause, out _))
        {
            for (var i = 0; i < c.Global.Hotkeys.Count; i++)
            {
                if (KeyCombo.TryParse(c.Global.Hotkeys[i].Keys, out var k, out _) && k == pause)
                    result.Add(new HotkeyConflict($"global.hotkeys[{i}]", pause.Value.ToString(), $"{pause} is already the pause hotkey."));
            }
        }

        return result;
    }

    /// <summary>Checks one candidate before it is saved (used by the settings UI).</summary>
    public static string? CheckCandidate(KeyCombo combo, IEnumerable<HotkeyBinding> sameScope, HotkeyBinding? self = null)
    {
        if (SystemReserved.TryGetValue(combo, out var what)) return $"{combo} is reserved by Windows ({what}).";
        foreach (var h in sameScope)
        {
            if (ReferenceEquals(h, self)) continue;
            if (KeyCombo.TryParse(h.Keys, out var k, out _) && k == combo) return $"{combo} is already bound in this group.";
        }

        return null;
    }

    private static void Check(List<HotkeyBinding> list, string path, List<HotkeyConflict> result)
    {
        var seen = new Dictionary<KeyCombo, int>();
        for (var i = 0; i < list.Count; i++)
        {
            if (!KeyCombo.TryParse(list[i].Keys, out var combo, out _)) continue;
            var k = combo.Value;
            var p = $"{path}.hotkeys[{i}]";
            if (SystemReserved.TryGetValue(k, out var what))
                result.Add(new HotkeyConflict(p, k.ToString(), $"{k} is reserved by Windows ({what})."));
            if (seen.TryGetValue(k, out var first))
                result.Add(new HotkeyConflict(p, k.ToString(), $"{k} duplicates {path}.hotkeys[{first}]; the first binding wins."));
            else
                seen[k] = i;
        }
    }
}
