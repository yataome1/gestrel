using System.Text.RegularExpressions;
using Gestrel.Core.Input;

namespace Gestrel.Core.Config;

/// <summary>Semantic validation. Errors make a config unusable; warnings are shown but tolerated.</summary>
public static class ConfigValidator
{
    public static List<ConfigIssue> Validate(GestrelConfig c)
    {
        var issues = new List<ConfigIssue>();
        void Err(string path, string msg) => issues.Add(new ConfigIssue(msg, true, Path: path));
        void Warn(string path, string msg) => issues.Add(new ConfigIssue(msg, false, Path: path));

        var s = c.Settings;
        if (s.Trigger.Button is MouseButton.Left or MouseButton.None)
            Err("settings.trigger.button", "Trigger must be right, middle, x1 or x2.");
        if (!Enum.IsDefined(s.BypassKey))
            Err("settings.bypassKey", "Bypass key must be ctrl, alt or shift.");
        if (s.MoveThresholdDip is < 2 or > 200) Err("settings.moveThresholdDip", "Must be between 2 and 200.");
        if (s.HoldTimeoutMs is < 100 or > 10_000) Err("settings.holdTimeoutMs", "Must be between 100 and 10000.");
        if (!ColorUtil.TryParse(s.Trail.Color, out _)) Err("settings.trail.color", $"Invalid color '{s.Trail.Color}', use #RRGGBB or #AARRGGBB.");
        if (s.Trail.Width is < 0.5 or > 40) Err("settings.trail.width", "Must be between 0.5 and 40.");
        if (s.Recognition.MinScore is < 0.5 or > 0.999) Err("settings.recognition.minScore", "Must be between 0.5 and 0.999.");
        if (s.Recognition.RotationToleranceDegrees is < 0 or > 45) Err("settings.recognition.rotationToleranceDegrees", "Must be between 0 and 45.");
        if (s.Language is not ("auto" or "zh-CN" or "en")) Err("settings.language", "Must be auto, zh-CN or en.");
        if (s.Theme is not ("system" or "light" or "dark")) Err("settings.theme", "Must be system, light or dark.");
        if (s.ColorScheme is not ("blue" or "teal" or "terra")) Err("settings.colorScheme", "Must be blue, teal or terra.");

        var names = new HashSet<string>(StringComparer.Ordinal);
        for (var i = 0; i < c.Gestures.Count; i++)
        {
            var g = c.Gestures[i];
            var p = $"gestures[{i}]";
            if (string.IsNullOrWhiteSpace(g.Name)) Err(p + ".name", "Gesture name is empty.");
            else if (!names.Add(g.Name)) Err(p + ".name", $"Duplicate gesture name '{g.Name}'.");
            if (g.Kind == GestureKind.Stroke && g.Samples.Count == 0)
                Err(p + ".samples", $"Gesture '{g.Name}' has no samples.");
            for (var j = 0; j < g.Samples.Count; j++)
            {
                var sm = g.Samples[j];
                if (sm.Length < 4 || sm.Length % 2 != 0)
                    Err($"{p}.samples[{j}]", "A sample needs at least two points as [x0,y0,x1,y1,...].");
            }
        }

        ValidateGroup(c.Global, "global", names, issues);
        var appNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for (var i = 0; i < c.Apps.Count; i++)
        {
            var a = c.Apps[i];
            var p = $"apps[{i}]";
            if (string.IsNullOrWhiteSpace(a.Name)) Err(p + ".name", "Program group name is empty.");
            else if (!appNames.Add(a.Name)) Warn(p + ".name", $"Duplicate program group name '{a.Name}'.");
            if (a.Match.IsEmpty) Err(p + ".match", "At least one of process, path, windowClass, title or titleRegex is required.");
            if (a.Match.TitleRegex is { } rx)
            {
                try
                {
                    _ = new Regex(rx, RegexOptions.None, TimeSpan.FromMilliseconds(50));
                }
                catch (ArgumentException ex)
                {
                    Err(p + ".match.titleRegex", "Invalid regular expression: " + ex.Message);
                }
            }

            ValidateGroup(new BindingGroup { Gestures = a.Gestures }, p, names, issues);
        }

        for (var i = 0; i < c.DisabledApps.Count; i++)
        {
            var d = c.DisabledApps[i];
            var p = $"disabledApps[{i}]";
            if (!Enum.IsDefined(d.Target)) Err(p + ".target", "Target must be process, windowClass or windowTitle.");
            if (string.IsNullOrWhiteSpace(d.Pattern)) Err(p + ".pattern", "Disabled program pattern is empty.");
        }

        return issues;
    }

    private static void ValidateGroup(BindingGroup g, string path, HashSet<string> gestureNames, List<ConfigIssue> issues)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        for (var i = 0; i < g.Gestures.Count; i++)
        {
            var b = g.Gestures[i];
            var p = $"{path}.gestures[{i}]";
            if (!gestureNames.Contains(b.Gesture) && !Recognition.BuiltInGestures.IsBuiltIn(b.Gesture))
                issues.Add(new ConfigIssue($"Unknown gesture '{b.Gesture}'.", false, Path: p));
            if (!seen.Add(b.Gesture))
                issues.Add(new ConfigIssue($"Gesture '{b.Gesture}' is bound twice in this group; the first binding wins.", false, Path: p));
            ValidateActions(b.Actions, p + ".actions", issues);
        }
    }

    private static void ValidateActions(List<ActionSpec> actions, string path, List<ConfigIssue> issues)
    {
        if (actions.Count == 0) issues.Add(new ConfigIssue("No actions.", false, Path: path));
        for (var i = 0; i < actions.Count; i++)
        {
            var p = $"{path}[{i}]";
            switch (actions[i])
            {
                case null:
                    issues.Add(new ConfigIssue("Action is null.", true, Path: p));
                    break;
                case KeysAction k when !KeySequence.TryParse(k.Keys, out _, out var e):
                    issues.Add(new ConfigIssue($"Invalid keys '{k.Keys}': {e}", true, Path: p + ".keys"));
                    break;
                case RunAction r when string.IsNullOrWhiteSpace(r.Target):
                    issues.Add(new ConfigIssue("Run target is empty.", true, Path: p + ".target"));
                    break;
                case CommandAction cmd when string.IsNullOrWhiteSpace(cmd.Command):
                    issues.Add(new ConfigIssue("Command is empty.", true, Path: p + ".command"));
                    break;
                case CommandAction cmd when cmd.TimeoutMs is < 100 or > 3_600_000:
                    issues.Add(new ConfigIssue("timeoutMs must be between 100 and 3600000.", true, Path: p + ".timeoutMs"));
                    break;
                case DelayAction d when d.Ms is < 0 or > 60_000:
                    issues.Add(new ConfigIssue("Delay must be between 0 and 60000 ms.", true, Path: p + ".ms"));
                    break;
                case ScrollAction sc when sc.Amount is < 1 or > 100:
                    issues.Add(new ConfigIssue("Scroll amount must be between 1 and 100.", true, Path: p + ".amount"));
                    break;
                case ScrollAction sc when sc.Modifiers is not null && sc.Modifiers.Any(m => !Enum.IsDefined(m)):
                    issues.Add(new ConfigIssue("Scroll modifiers must be ctrl, alt or shift.", true, Path: p + ".modifiers"));
                    break;
                case ClickAction ck when ck.Button == MouseButton.None:
                    issues.Add(new ConfigIssue("Click button is required.", true, Path: p + ".button"));
                    break;
            }
        }
    }
}

public static class ColorUtil
{
    /// <summary>Parses #RRGGBB or #AARRGGBB into ARGB.</summary>
    public static bool TryParse(string? text, out uint argb)
    {
        argb = 0;
        if (text is null || text.Length is not (7 or 9) || text[0] != '#') return false;
        if (!uint.TryParse(text.AsSpan(1), System.Globalization.NumberStyles.HexNumber, null, out var v)) return false;
        argb = text.Length == 7 ? 0xFF000000u | v : v;
        return true;
    }
}
