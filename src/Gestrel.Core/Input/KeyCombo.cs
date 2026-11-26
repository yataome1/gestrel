using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text;

namespace Gestrel.Core.Input;

/// <summary>
/// A keyboard or mouse chord such as "Ctrl+Alt+T" or "Shift+WheelDown*5":
/// modifiers plus one non-modifier key (with optional 1..100 step count on wheel keys).
/// </summary>
public readonly record struct KeyCombo(Modifiers Modifiers, int Key, int Repeat = 1)
{
    public int EffectiveRepeat => Repeat <= 1 ? 1 : Repeat;

    public static bool TryParse(string? text, [NotNullWhen(true)] out KeyCombo? combo, out string? error)
    {
        combo = null;
        error = null;
        if (string.IsNullOrWhiteSpace(text))
        {
            error = "empty";
            return false;
        }

        var mods = Modifiers.None;
        int? key = null;
        var repeat = 1;
        // Split on '+', but allow "+" itself as the key ("Ctrl++").
        var parts = new List<string>();
        var sb = new StringBuilder();
        for (var i = 0; i < text.Length; i++)
        {
            var ch = text[i];
            if (ch == '+' && sb.Length > 0)
            {
                parts.Add(sb.ToString());
                sb.Clear();
            }
            else
            {
                sb.Append(ch);
            }
        }

        if (sb.Length > 0) parts.Add(sb.ToString());
        foreach (var raw in parts)
        {
            var p = raw.Trim();
            switch (p.ToUpperInvariant())
            {
                case "CTRL" or "CONTROL": mods |= Modifiers.Ctrl; continue;
                case "ALT": mods |= Modifiers.Alt; continue;
                case "SHIFT": mods |= Modifiers.Shift; continue;
                case "WIN" or "WINDOWS" or "META": mods |= Modifiers.Win; continue;
            }

            if (key is not null)
            {
                error = $"more than one key: '{p}'";
                return false;
            }

            var hasStepSuffix = false;
            var star = p.IndexOf('*');
            if (star >= 0)
            {
                hasStepSuffix = true;
                var repeatPart = p[(star + 1)..].Trim();
                p = p[..star].Trim();
                if (!int.TryParse(repeatPart, NumberStyles.None, CultureInfo.InvariantCulture, out repeat) ||
                    repeat is < 1 or > 100)
                {
                    error = $"invalid scroll step count '{repeatPart}' (must be 1..100)";
                    return false;
                }
            }

            var name = p == "+" ? "=" : p;
            if (!VirtualKeys.TryParse(name, out var vk))
            {
                error = $"unknown key '{p}'";
                return false;
            }

            if (hasStepSuffix && !VirtualKeys.IsWheel(vk))
            {
                error = $"step count '*{repeat}' is only valid for wheel keys, not '{p}'";
                return false;
            }

            key = vk;
        }

        if (key is null)
        {
            error = "missing key";
            return false;
        }

        combo = new KeyCombo(mods, key.Value, repeat);
        return true;
    }

    public static KeyCombo Parse(string text) =>
        TryParse(text, out var c, out var e) ? c.Value : throw new FormatException($"Invalid key combination '{text}': {e}");

    public override string ToString()
    {
        var sb = new StringBuilder();
        if (Modifiers.HasFlag(Modifiers.Ctrl)) sb.Append("Ctrl+");
        if (Modifiers.HasFlag(Modifiers.Alt)) sb.Append("Alt+");
        if (Modifiers.HasFlag(Modifiers.Shift)) sb.Append("Shift+");
        if (Modifiers.HasFlag(Modifiers.Win)) sb.Append("Win+");
        sb.Append(VirtualKeys.NameOf(Key));
        if (Repeat > 1 && VirtualKeys.IsWheel(Key))
        {
            sb.Append('*');
            sb.Append(Repeat.ToString(CultureInfo.InvariantCulture));
        }

        return sb.ToString();
    }
}

/// <summary>
/// A sequence of key strokes for the "keys" action: chords separated by spaces or commas,
/// e.g. "Ctrl+K Ctrl+C". Modifier-only chords ("Win") are allowed here.
/// </summary>
public static class KeySequence
{
    public static bool TryParse(string? text, out List<KeyCombo> combos, out string? error)
    {
        combos = new List<KeyCombo>();
        error = null;
        if (string.IsNullOrWhiteSpace(text))
        {
            error = "empty";
            return false;
        }

        foreach (var chord in text.Split([' ', ','], StringSplitOptions.RemoveEmptyEntries))
        {
            if (KeyCombo.TryParse(chord, out var c, out var e))
            {
                combos.Add(c.Value);
                continue;
            }

            // Allow a bare modifier, e.g. "Win" to open Start.
            var upper = chord.Trim().ToUpperInvariant();
            var vk = upper switch
            {
                "WIN" => VirtualKeys.LWin,
                "ALT" => VirtualKeys.LMenu,
                "CTRL" => VirtualKeys.LControl,
                "SHIFT" => VirtualKeys.LShift,
                _ => 0,
            };
            if (vk == 0)
            {
                error = $"'{chord}': {e}";
                return false;
            }

            combos.Add(new KeyCombo(Modifiers.None, vk));
        }

        return true;
    }
}
