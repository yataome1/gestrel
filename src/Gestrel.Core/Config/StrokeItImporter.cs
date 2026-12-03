using System.Text;
using System.Text.RegularExpressions;
using Gestrel.Core.Input;
using Gestrel.Core.Recognition;

namespace Gestrel.Core.Config;

public sealed record StrokeItSourceFile(string FileName, string Content);

public sealed record StrokeItIncomingBinding(
    string ScopeKey,
    string ScopeDisplayName,
    bool IsGlobal,
    AppMatch? AppMatch,
    bool InheritGlobal,
    string ActionName,
    string GestureName,
    List<ActionSpec> Actions);

public sealed record StrokeItConflict(
    string ScopeKey,
    string ScopeDisplayName,
    bool IsGlobal,
    string GestureName,
    List<ActionSpec> ExistingActions,
    List<ActionSpec> IncomingActions);

public sealed class StrokeItImportPlan
{
    public List<StrokeItIncomingBinding> Additions { get; } = new();

    public List<StrokeItConflict> Conflicts { get; } = new();

    public List<string> ExternalCommands { get; } = new();

    public List<string> UnmappedGestures { get; } = new();

    public List<string> UnsupportedPlugins { get; } = new();

    public int DisabledStepsSkipped { get; set; }

    public int TotalConverted => Additions.Count + Conflicts.Count;
}

/// <summary>
/// Parses StrokeIt (.cfg) files (Default.cfg global + per-application .cfg files) into a
/// reviewable merge plan with per-conflict resolution and external command audit (FR-33).
/// </summary>
public static class StrokeItImporter
{
    private static readonly Regex s_appHeader = new(@"^([^\[\{=]+?)\s*\[([^\]]+)\]\s*$", RegexOptions.Compiled);
    private static readonly Regex s_blockHeader = new(@"^([^{}=]+?)\s*\{\s*$", RegexOptions.Compiled);
    private static readonly Regex s_keyTag = new(@"\[([^\[\]]+)\]", RegexOptions.Compiled);

    private static readonly Dictionary<string, string> s_gestureAliases = new(StringComparer.OrdinalIgnoreCase)
    {
        ["LBUTTON_DOWN"] = BuiltInGestures.RockerLeftName,
        ["MBUTTON_DOWN"] = BuiltInGestures.RockerMiddleName,
        ["XBUTTON1_DOWN"] = BuiltInGestures.RockerX1Name,
        ["XBUTTON2_DOWN"] = BuiltInGestures.RockerX2Name,
        ["WHEEL_UP"] = BuiltInGestures.RockerWheelUpName,
        ["WHEEL_DOWN"] = BuiltInGestures.RockerWheelDownName,
        ["Up"] = "Up",
        ["Down"] = "Down",
        ["Left"] = "Left",
        ["Right"] = "Right",
        ["/ Up"] = "/ Up",
        ["/ Down"] = "/ Down",
        ["\\ Up"] = "\\ Up",
        ["\\ Down"] = "\\ Down",
        ["Up-Down"] = "Up-Down",
        ["Down-Up"] = "Down-Up",
        ["Left-Right"] = "Left-Right",
        ["Right-Left"] = "Right-Left",
        ["Up-Left"] = "Up-Left",
        ["Up-Right"] = "Up-Right",
        ["Down-Left"] = "Down-Left",
        ["Down-Right"] = "Down-Right",
        ["Left-Up"] = "Left-Up",
        ["Left-Down"] = "Left-Down",
        ["Right-Up"] = "Right-Up",
        ["Right-Down"] = "Right-Down",
        ["Circle CW"] = "Circle-CW",
        ["Circle-CW"] = "Circle-CW",
        ["Circle CCW"] = "Circle-CCW",
        ["Circle-CCW"] = "Circle-CCW",
    };

    public static StrokeItImportPlan Preview(GestrelConfig current, IEnumerable<StrokeItSourceFile> files)
    {
        var plan = new StrokeItImportPlan();
        var knownGestures = current.Gestures
            .Select(g => g.Name)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var seenScopeGesture = new Dictionary<string, StrokeItIncomingBinding>(StringComparer.OrdinalIgnoreCase);

        foreach (var file in files)
        {
            ParseFile(file, current, knownGestures, plan, seenScopeGesture);
        }

        // Split parsed entries into non-conflicting additions vs conflicts against current config.
        foreach (var incoming in seenScopeGesture.Values)
        {
            var existing = FindExistingBinding(current, incoming);
            if (existing is not null)
            {
                plan.Conflicts.Add(new StrokeItConflict(
                    incoming.ScopeKey,
                    incoming.ScopeDisplayName,
                    incoming.IsGlobal,
                    incoming.GestureName,
                    existing.Actions.Select(CloneAction).ToList(),
                    incoming.Actions.Select(CloneAction).ToList()));
            }
            else
            {
                plan.Additions.Add(incoming);
            }
        }

        return plan;
    }

    /// <summary>Applies a previewed plan onto a clone of <paramref name="current"/> without mutating the input.</summary>
    public static GestrelConfig Apply(
        GestrelConfig current,
        StrokeItImportPlan plan,
        Func<StrokeItConflict, bool> shouldOverwrite)
    {
        var clone = ConfigSerializer.Parse(ConfigSerializer.Serialize(current)).Config
                    ?? DefaultConfig.Create();
        DefaultConfig.EnsureBuiltInGestures(clone);

        foreach (var add in plan.Additions)
        {
            var list = GetOrCreateBindingList(clone, add.IsGlobal, add.ScopeDisplayName, add.AppMatch, add.InheritGlobal);
            list.Add(new GestureBinding
            {
                Gesture = add.GestureName,
                Description = string.IsNullOrWhiteSpace(add.ActionName) ? null : add.ActionName.Trim(),
                Actions = add.Actions.Select(CloneAction).ToList(),
            });
        }

        foreach (var conflict in plan.Conflicts)
        {
            if (!shouldOverwrite(conflict)) continue;
            var list = GetOrCreateBindingList(clone, conflict.IsGlobal, conflict.ScopeDisplayName, null, inheritGlobal: true);
            var idx = list.FindIndex(b => string.Equals(b.Gesture, conflict.GestureName, StringComparison.OrdinalIgnoreCase));
            var replacement = new GestureBinding
            {
                Gesture = conflict.GestureName,
                Actions = conflict.IncomingActions.Select(CloneAction).ToList(),
            };
            if (idx >= 0) list[idx] = replacement;
            else list.Add(replacement);
        }

        return clone;
    }

    private static void ParseFile(
        StrokeItSourceFile file,
        GestrelConfig current,
        HashSet<string> knownGestures,
        StrokeItImportPlan plan,
        Dictionary<string, StrokeItIncomingBinding> seenScopeGesture)
    {
        var baseName = Path.GetFileNameWithoutExtension(file.FileName);
        var isGlobal = string.Equals(baseName, "Default", StringComparison.OrdinalIgnoreCase);
        var scopeName = isGlobal ? "global" : baseName;
        var execProcesses = new List<string>();
        string? fileClass = null;
        string? fileTitle = null;
        AppMatch? appMatch = null;
        var inheritGlobal = true;

        var lines = file.Content.Replace("\r\n", "\n").Split('\n');
        var i = 0;
        while (i < lines.Length)
        {
            var line = lines[i].Trim();
            i++;
            if (line.Length == 0 || line.StartsWith('#') || line.StartsWith("//", StringComparison.Ordinal) || line.StartsWith(';'))
                continue;

            // File-level key=value directives (exclude=true, exec=EXCEL.EXE, class=XLMAIN, title=...)
            if (!line.EndsWith('{') && line.Contains('='))
            {
                var eq = line.IndexOf('=');
                var key = line[..eq].Trim();
                var val = line[(eq + 1)..].Trim();
                if (string.Equals(key, "exclude", StringComparison.OrdinalIgnoreCase))
                {
                    if (!isGlobal && string.Equals(val, "true", StringComparison.OrdinalIgnoreCase))
                        inheritGlobal = false;
                    continue;
                }

                if (string.Equals(key, "exec", StringComparison.OrdinalIgnoreCase) && val.Length > 0)
                {
                    isGlobal = false;
                    execProcesses.Add(val);
                    appMatch = BuildDirectiveMatch(execProcesses, fileClass, fileTitle);
                    continue;
                }

                if (string.Equals(key, "class", StringComparison.OrdinalIgnoreCase) && val.Length > 0)
                {
                    isGlobal = false;
                    fileClass = val;
                    appMatch = BuildDirectiveMatch(execProcesses, fileClass, fileTitle);
                    continue;
                }

                if (string.Equals(key, "title", StringComparison.OrdinalIgnoreCase) && val.Length > 0)
                {
                    isGlobal = false;
                    fileTitle = val;
                    appMatch = BuildDirectiveMatch(execProcesses, fileClass, fileTitle);
                    continue;
                }
            }

            // Optional StrokeIt app header: AppName [ chrome.exe | Chrome_WidgetWin_1 ]
            var appM = s_appHeader.Match(line);
            if (appM.Success)
            {
                var headerName = appM.Groups[1].Value.Trim();
                var conds = appM.Groups[2].Value
                    .Split('|', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
                isGlobal = false;
                scopeName = headerName.Length > 0 ? headerName : baseName;
                appMatch = BuildAppMatch(conds);
                continue;
            }

            // Action block: ActionName { ... }
            var blkM = s_blockHeader.Match(line);
            if (!blkM.Success) continue;

            var actionName = blkM.Groups[1].Value.Trim();
            var blockLines = new List<string>();
            while (i < lines.Length)
            {
                var inner = lines[i].Trim();
                i++;
                if (inner == "}") break;
                if (inner.Length > 0 && !inner.StartsWith('#') && !inner.StartsWith("//", StringComparison.Ordinal))
                    blockLines.Add(inner);
            }

            // If this app .cfg matches an existing AppRule (by name or process executable), adopt its display name.
            var resolvedScope = scopeName;
            if (!isGlobal)
            {
                var existingApp = FindMatchingApp(current, scopeName, appMatch);
                if (existingApp is not null)
                    resolvedScope = existingApp.Name;
            }

            ProcessActionBlock(
                isGlobal,
                resolvedScope,
                appMatch,
                inheritGlobal,
                actionName,
                blockLines,
                knownGestures,
                plan,
                seenScopeGesture);
        }
    }

    private static AppMatch BuildDirectiveMatch(List<string> execProcesses, string? windowClass, string? title) =>
        new()
        {
            Process = execProcesses.Count > 0 ? string.Join("|", execProcesses.Distinct(StringComparer.OrdinalIgnoreCase)) : null,
            WindowClass = windowClass,
            Title = title,
        };

    private static void ProcessActionBlock(
        bool isGlobal,
        string scopeName,
        AppMatch? appMatch,
        bool inheritGlobal,
        string actionName,
        List<string> blockLines,
        HashSet<string> knownGestures,
        StrokeItImportPlan plan,
        Dictionary<string, StrokeItIncomingBinding> seenScopeGesture)
    {
        var gestures = new List<string>();
        var actions = new List<ActionSpec>();

        foreach (var raw in blockLines)
        {
            var eq = raw.IndexOf('=');
            if (eq <= 0) continue;
            var lhs = raw[..eq].Trim();
            var rhs = raw[(eq + 1)..].Trim();

            if (string.Equals(lhs, "gesture", StringComparison.OrdinalIgnoreCase))
            {
                if (rhs.Length > 0) gestures.Add(rhs);
                continue;
            }

            // Leading '!' means the step is disabled in StrokeIt.
            if (rhs.StartsWith('!'))
            {
                plan.DisabledStepsSkipped++;
                continue;
            }

            var converted = ConvertCommand(rhs, scopeName, actionName, plan);
            if (converted.Count > 0)
                actions.AddRange(converted);
        }

        if (gestures.Count == 0 || actions.Count == 0)
            return;

        foreach (var rawGesture in gestures)
        {
            if (!TryMapGesture(rawGesture, knownGestures, out var mapped))
            {
                var label = $"{rawGesture} ({actionName})";
                if (!plan.UnmappedGestures.Contains(label, StringComparer.Ordinal))
                    plan.UnmappedGestures.Add(label);
                continue;
            }

            var effectiveMatch = !isGlobal
                ? (appMatch ?? new AppMatch { Process = scopeName + ".exe" })
                : null;
            var scopeKey = isGlobal ? "global" : "app:" + scopeName;
            var dedupKey = scopeKey + "::" + mapped;

            seenScopeGesture[dedupKey] = new StrokeItIncomingBinding(
                scopeKey,
                isGlobal ? "global" : scopeName,
                isGlobal,
                effectiveMatch,
                inheritGlobal,
                actionName,
                mapped,
                actions.Select(CloneAction).ToList());
        }
    }

    private static bool TryMapGesture(string raw, HashSet<string> knownGestures, out string mapped)
    {
        var trimmed = raw.Trim();
        if (s_gestureAliases.TryGetValue(trimmed, out var alias) && knownGestures.Contains(alias))
        {
            mapped = knownGestures.First(g => string.Equals(g, alias, StringComparison.OrdinalIgnoreCase));
            return true;
        }

        if (knownGestures.Contains(trimmed))
        {
            mapped = knownGestures.First(g => string.Equals(g, trimmed, StringComparison.OrdinalIgnoreCase));
            return true;
        }

        mapped = "";
        return false;
    }

    private static List<ActionSpec> ConvertCommand(string rhs, string scopeName, string actionName, StrokeItImportPlan plan)
    {
        var comma = rhs.IndexOf(',');
        if (comma <= 0) return [];

        var plugin = rhs[..comma].Trim().ToLowerInvariant();
        var rest = rhs[(comma + 1)..].Trim();
        var space = rest.IndexOf(' ');
        var verb = (space > 0 ? rest[..space] : rest).Trim().ToLowerInvariant();
        var argStr = space > 0 ? rest[(space + 1)..].Trim() : "";

        switch (plugin)
        {
            case "keys" when verb == "hotkey":
                return ParseHotkey(UnquoteSingle(argStr));

            case "keys" when verb == "keys":
                return ParseKeystream(UnquoteSingle(argStr));

            case "win":
                return verb switch
                {
                    "min" or "minimize" => [new WindowAction { Op = WindowOperation.Minimize }],
                    "max" or "maximize" => [new WindowAction { Op = WindowOperation.Maximize }],
                    "restore" => [new WindowAction { Op = WindowOperation.Restore }],
                    "close" => [new WindowAction { Op = WindowOperation.Close }],
                    "activate" => [new WindowAction { Op = WindowOperation.Activate }],
                    _ => RecordUnsupported($"{plugin}, {verb} ({actionName})", plan),
                };

            case "utilities" when verb is "aot" or "alwaysontop":
                return [new WindowAction { Op = WindowOperation.ToggleTopmost }];

            case "msg" when verb == "send":
                {
                    var tokens = SplitArgs(argStr);
                    if (tokens.Count > 0 && string.Equals(tokens[0], "WM_CLOSE", StringComparison.OrdinalIgnoreCase))
                        return [new WindowAction { Op = WindowOperation.Close }];
                    return RecordUnsupported($"{plugin}, {verb} {(tokens.Count > 0 ? tokens[0] : "")} ({actionName})", plan);
                }

            case "exec" when verb == "run":
                {
                    var tokens = SplitArgs(argStr);
                    if (tokens.Count == 0 || string.IsNullOrWhiteSpace(tokens[0]))
                        return [];
                    var target = tokens[0].Replace(@"\\", @"\");
                    var workDir = tokens.Count > 1 && !string.IsNullOrWhiteSpace(tokens[1]) ? tokens[1].Replace(@"\\", @"\") : null;
                    var args = tokens.Count > 2 && !string.IsNullOrWhiteSpace(tokens[2]) ? tokens[2].Replace(@"\\", @"\") : null;
                    plan.ExternalCommands.Add($"[{scopeName} / {actionName}] {target}" + (args is null ? "" : " " + args));
                    return [new RunAction { Target = target, WorkingDirectory = workDir, Arguments = args }];
                }

            default:
                return RecordUnsupported($"{plugin}, {verb} ({actionName})", plan);
        }
    }

    private static List<ActionSpec> RecordUnsupported(string label, StrokeItImportPlan plan)
    {
        if (!plan.UnsupportedPlugins.Contains(label, StringComparer.Ordinal))
            plan.UnsupportedPlugins.Add(label);
        return [];
    }

    /// <summary>
    /// Converts StrokeIt hotkey expressions like "[CTRL_DOWN][SHIFT_DOWN][TAB][SHIFT_UP][CTRL_UP]"
    /// or "[ALT_DOWN][SHIFT_DOWN]s[SHIFT_UP][ALT_UP]" (bare printable keys outside brackets) to KeysAction.
    /// </summary>
    internal static List<ActionSpec> ParseHotkey(string expr)
    {
        var chords = new List<string>();
        var heldMods = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        void EmitBareSpan(ReadOnlySpan<char> span)
        {
            foreach (var ch in span)
            {
                if (!TryMapBareChar(ch, out var mappedKey))
                    continue;
                var chord = BuildChordString(heldMods, mappedKey);
                if (KeySequence.TryParse(chord, out _, out _))
                    chords.Add(chord);
            }
        }

        var pos = 0;
        foreach (Match m in s_keyTag.Matches(expr))
        {
            if (m.Index > pos)
                EmitBareSpan(expr.AsSpan(pos, m.Index - pos));

            pos = m.Index + m.Length;
            var tag = m.Groups[1].Value.Trim().ToUpperInvariant();
            if (TryModifierDown(tag, out var modDown))
            {
                heldMods.Add(modDown);
                continue;
            }

            if (TryModifierUp(tag, out var modUp))
            {
                heldMods.Remove(modUp);
                continue;
            }

            if (tag.EndsWith("_UP", StringComparison.Ordinal))
                continue;

            var keyPart = tag.EndsWith("_DOWN", StringComparison.Ordinal) ? tag[..^5] : tag;
            if (!TryMapKeyName(keyPart, out var mappedKey))
                continue;

            var chord = BuildChordString(heldMods, mappedKey);
            if (KeySequence.TryParse(chord, out _, out _))
                chords.Add(chord);
        }

        if (pos < expr.Length)
            EmitBareSpan(expr.AsSpan(pos));

        if (chords.Count == 0) return [];
        return [new KeysAction { Keys = string.Join(" ", chords) }];
    }

    /// <summary>Splits mixed StrokeIt "keys, keys" strings into discrete TextAction and KeysAction steps.</summary>
    internal static List<ActionSpec> ParseKeystream(string expr)
    {
        var steps = new List<ActionSpec>();
        var heldMods = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var pendingText = new StringBuilder();

        void FlushText()
        {
            if (pendingText.Length == 0) return;
            steps.Add(new TextAction { Text = pendingText.ToString() });
            pendingText.Clear();
        }

        void HandleLiteralSpan(ReadOnlySpan<char> span)
        {
            if (heldMods.Count == 0)
            {
                pendingText.Append(span);
                return;
            }

            foreach (var ch in span)
            {
                if (TryMapBareChar(ch, out var mappedKey))
                {
                    var chord = BuildChordString(heldMods, mappedKey);
                    if (KeySequence.TryParse(chord, out _, out _))
                    {
                        FlushText();
                        steps.Add(new KeysAction { Keys = chord });
                    }
                }
            }
        }

        var pos = 0;
        foreach (Match m in s_keyTag.Matches(expr))
        {
            if (m.Index > pos)
                HandleLiteralSpan(expr.AsSpan(pos, m.Index - pos));

            pos = m.Index + m.Length;
            var tag = m.Groups[1].Value.Trim().ToUpperInvariant();
            if (TryModifierDown(tag, out var modDown))
            {
                heldMods.Add(modDown);
                continue;
            }

            if (TryModifierUp(tag, out var modUp))
            {
                heldMods.Remove(modUp);
                continue;
            }

            if (tag.EndsWith("_UP", StringComparison.Ordinal))
                continue;

            var keyPart = tag.EndsWith("_DOWN", StringComparison.Ordinal) ? tag[..^5] : tag;
            if (TryMapKeyName(keyPart, out var mappedKey))
            {
                var chord = BuildChordString(heldMods, mappedKey);
                if (KeySequence.TryParse(chord, out _, out _))
                {
                    FlushText();
                    steps.Add(new KeysAction { Keys = chord });
                }
            }
        }

        if (pos < expr.Length)
            HandleLiteralSpan(expr.AsSpan(pos));

        FlushText();
        return steps;
    }

    private static string BuildChordString(HashSet<string> heldMods, string key)
    {
        var parts = new List<string>(5);
        if (heldMods.Contains("Ctrl")) parts.Add("Ctrl");
        if (heldMods.Contains("Alt")) parts.Add("Alt");
        if (heldMods.Contains("Shift")) parts.Add("Shift");
        if (heldMods.Contains("Win")) parts.Add("Win");
        parts.Add(key);
        return string.Join("+", parts);
    }

    private static bool TryModifierDown(string tag, out string mod)
    {
        mod = tag switch
        {
            "CTRL_DOWN" or "CONTROL_DOWN" or "LCTRL_DOWN" or "RCTRL_DOWN" => "Ctrl",
            "ALT_DOWN" or "LALT_DOWN" or "RALT_DOWN" => "Alt",
            "SHIFT_DOWN" or "LSHIFT_DOWN" or "RSHIFT_DOWN" => "Shift",
            "WIN_DOWN" or "LWIN_DOWN" or "RWIN_DOWN" => "Win",
            _ => "",
        };
        return mod.Length > 0;
    }

    private static bool TryModifierUp(string tag, out string mod)
    {
        mod = tag switch
        {
            "CTRL_UP" or "CONTROL_UP" or "LCTRL_UP" or "RCTRL_UP" => "Ctrl",
            "ALT_UP" or "LALT_UP" or "RALT_UP" => "Alt",
            "SHIFT_UP" or "LSHIFT_UP" or "RSHIFT_UP" => "Shift",
            "WIN_UP" or "LWIN_UP" or "RWIN_UP" => "Win",
            _ => "",
        };
        return mod.Length > 0;
    }

    private static bool TryMapBareChar(char c, out string mapped)
    {
        mapped = c switch
        {
            ' ' => "Space",
            >= 'a' and <= 'z' => char.ToUpperInvariant(c).ToString(),
            >= 'A' and <= 'Z' or >= '0' and <= '9' => c.ToString(),
            ';' or '=' or ',' or '-' or '.' or '/' or '`' or '[' or '\\' or ']' or '\'' => c.ToString(),
            _ => "",
        };
        return mapped.Length > 0 && VirtualKeys.TryParse(mapped, out _);
    }

    private static bool TryMapKeyName(string raw, out string mapped)
    {
        mapped = raw switch
        {
            "ENTER" or "RETURN" => "Enter",
            "TAB" => "Tab",
            "ESC" or "ESCAPE" => "Esc",
            "SPACE" => "Space",
            "BACK" or "BACKSPACE" => "Backspace",
            "DEL" or "DELETE" => "Delete",
            "INS" or "INSERT" => "Insert",
            "HOME" => "Home",
            "END" => "End",
            "PGUP" or "PRIOR" or "PAGEUP" => "PageUp",
            "PGDN" or "NEXT" or "PAGEDOWN" => "PageDown",
            "UP" => "Up",
            "DOWN" => "Down",
            "LEFT" => "Left",
            "RIGHT" => "Right",
            _ => raw,
        };
        return VirtualKeys.TryParse(mapped, out _);
    }

    private static AppMatch BuildAppMatch(string[] conds)
    {
        var procs = conds.Where(c => c.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)).ToList();
        var classes = conds.Where(c => !c.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)).ToList();
        return new AppMatch
        {
            Process = procs.Count > 0 ? string.Join("|", procs) : null,
            WindowClass = classes.Count > 0 ? classes[0] : null,
        };
    }

    private static string UnquoteSingle(string s)
    {
        var t = s.Trim();
        return t.Length >= 2 && t[0] == '"' && t[^1] == '"' ? t[1..^1] : t;
    }

    private static List<string> SplitArgs(string argStr)
    {
        var list = new List<string>();
        var i = 0;
        while (i < argStr.Length)
        {
            while (i < argStr.Length && char.IsWhiteSpace(argStr[i])) i++;
            if (i >= argStr.Length) break;

            if (argStr[i] == '"')
            {
                i++;
                var sb = new StringBuilder();
                while (i < argStr.Length && argStr[i] != '"')
                {
                    if (argStr[i] == '\\' && i + 1 < argStr.Length && argStr[i + 1] == '"')
                    {
                        sb.Append('"');
                        i += 2;
                    }
                    else
                    {
                        sb.Append(argStr[i++]);
                    }
                }

                if (i < argStr.Length && argStr[i] == '"') i++;
                list.Add(sb.ToString());
            }
            else
            {
                var start = i;
                while (i < argStr.Length && !char.IsWhiteSpace(argStr[i])) i++;
                list.Add(argStr[start..i]);
            }
        }

        return list;
    }

    private static AppRule? FindMatchingApp(GestrelConfig config, string scopeName, AppMatch? match)
    {
        var byName = config.Apps.FirstOrDefault(a => string.Equals(a.Name, scopeName, StringComparison.OrdinalIgnoreCase));
        if (byName is not null) return byName;

        if (!string.IsNullOrWhiteSpace(match?.Process))
        {
            var incomingProcs = match.Process
                .Split('|', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .ToHashSet(StringComparer.OrdinalIgnoreCase);
            foreach (var app in config.Apps)
            {
                if (string.IsNullOrWhiteSpace(app.Match.Process)) continue;
                var existingProcs = app.Match.Process
                    .Split('|', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
                if (existingProcs.Any(p => incomingProcs.Contains(p)))
                    return app;
            }
        }

        return null;
    }

    private static GestureBinding? FindExistingBinding(GestrelConfig current, StrokeItIncomingBinding incoming)
    {
        var list = incoming.IsGlobal
            ? current.Global.Gestures
            : FindMatchingApp(current, incoming.ScopeDisplayName, incoming.AppMatch)?.Gestures;
        return list?.FirstOrDefault(b => string.Equals(b.Gesture, incoming.GestureName, StringComparison.OrdinalIgnoreCase));
    }

    private static List<GestureBinding> GetOrCreateBindingList(
        GestrelConfig config,
        bool isGlobal,
        string scopeName,
        AppMatch? match,
        bool inheritGlobal)
    {
        if (isGlobal) return config.Global.Gestures;
        var existing = FindMatchingApp(config, scopeName, match);
        if (existing is not null) return existing.Gestures;

        var created = new AppRule
        {
            Name = scopeName,
            Match = match ?? new AppMatch { Process = scopeName + ".exe" },
            InheritGlobal = inheritGlobal,
        };
        config.Apps.Add(created);
        return created.Gestures;
    }

    private static ActionSpec CloneAction(ActionSpec spec) => spec switch
    {
        KeysAction k => new KeysAction { Keys = k.Keys },
        WindowAction w => new WindowAction { Op = w.Op },
        MediaAction m => new MediaAction { Key = m.Key },
        ScrollAction s => new ScrollAction { Direction = s.Direction, Amount = s.Amount, Modifiers = s.Modifiers?.ToList() },
        ClickAction c => new ClickAction { Button = c.Button, At = c.At, Double = c.Double },
        RunAction r => new RunAction { Target = r.Target, Arguments = r.Arguments, WorkingDirectory = r.WorkingDirectory },
        TextAction t => new TextAction { Text = t.Text },
        DelayAction d => new DelayAction { Ms = d.Ms },
        CommandAction cmd => new CommandAction
        {
            Command = cmd.Command,
            Arguments = cmd.Arguments,
            WorkingDirectory = cmd.WorkingDirectory,
            TimeoutMs = cmd.TimeoutMs,
            Wait = cmd.Wait,
            Hidden = cmd.Hidden,
        },
        _ => spec,
    };
}
