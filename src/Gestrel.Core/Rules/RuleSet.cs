using System.Text.RegularExpressions;
using Gestrel.Core.Config;
using Gestrel.Core.Input;

namespace Gestrel.Core.Rules;

/// <summary>Identity of a top-level window and its process, as seen by rule matching.</summary>
public sealed record AppIdentity(string ProcessName, string? ExePath, string? WindowClass, string? Title)
{
    public static AppIdentity Unknown { get; } = new("", null, null, null);
}

/// <summary>A compiled program group.</summary>
public sealed class CompiledApp
{
    private readonly string[] _processes;
    private readonly Regex? _title;

    internal CompiledApp(AppRule rule, int index)
    {
        Rule = rule;
        Index = index;
        _processes = rule.Match.Process is { } p
            ? p.Split('|', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(NormalizeProcess).ToArray()
            : [];
        _title = rule.Match.TitleRegex is { } t
            ? new Regex(t, RegexOptions.CultureInvariant | RegexOptions.IgnoreCase, TimeSpan.FromMilliseconds(20))
            : null;
        foreach (var g in rule.Gestures) Gestures.TryAdd(g.Gesture, g.Actions);
    }

    public AppRule Rule { get; }

    public int Index { get; }

    public string Name => Rule.Name;

    public bool Disabled => Rule.Disabled;

    public bool InheritGlobal => Rule.InheritGlobal;

    internal Dictionary<string, List<ActionSpec>> Gestures { get; } = new(StringComparer.Ordinal);

    internal Dictionary<KeyCombo, int> Hotkeys { get; } = new();

    public bool Matches(AppIdentity id)
    {
        var m = Rule.Match;
        if (m.IsEmpty) return false;
        if (_processes.Length > 0 && !_processes.Contains(NormalizeProcess(id.ProcessName), StringComparer.OrdinalIgnoreCase)) return false;
        if (m.Path is not null && !string.Equals(m.Path, id.ExePath, StringComparison.OrdinalIgnoreCase)) return false;
        if (m.WindowClass is not null && !string.Equals(m.WindowClass, id.WindowClass, StringComparison.Ordinal)) return false;
        if (_title is not null)
        {
            try
            {
                if (id.Title is null || !_title.IsMatch(id.Title)) return false;
            }
            catch (RegexMatchTimeoutException)
            {
                return false;
            }
        }

        return true;
    }

    private static string NormalizeProcess(string name)
    {
        var n = name.Trim();
        return n.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? n[..^4] : n;
    }
}

/// <summary>Result of resolving a gesture for a program.</summary>
public sealed record GestureResolution(IReadOnlyList<ActionSpec> Actions, string Scope);

/// <summary>
/// Immutable, compiled form of the scoping rules (FR-21..23, FR-50, FR-53). Program groups are
/// tried in order and the first match wins; inside a program, its own bindings beat the global
/// ones, and global ones apply only when the group inherits them.
/// </summary>
public sealed class RuleSet
{
    private static int s_generation;
    private readonly Dictionary<string, List<ActionSpec>> _globalGestures = new(StringComparer.Ordinal);
    private readonly Dictionary<KeyCombo, int> _globalHotkeys = new();
    private readonly List<IReadOnlyList<ActionSpec>> _hotkeyActions = new();
    private readonly CompiledApp[] _apps;

    private RuleSet(GestrelConfig c)
    {
        Generation = Interlocked.Increment(ref s_generation);
        HotkeysEnabled = c.Settings.HotkeysEnabled;
        foreach (var g in c.Global.Gestures) _globalGestures.TryAdd(g.Gesture, g.Actions);
        foreach (var h in c.Global.Hotkeys) AddHotkey(_globalHotkeys, h);
        _apps = c.Apps.Select((a, i) => new CompiledApp(a, i)).ToArray();
        foreach (var app in _apps)
        {
            foreach (var h in app.Rule.Hotkeys) AddHotkey(app.Hotkeys, h);
        }
    }

    public int Generation { get; }

    public bool HotkeysEnabled { get; }

    /// <summary>True when the keyboard hook is needed at all (FR-53).</summary>
    public bool HasAnyHotkeys => HotkeysEnabled && _hotkeyActions.Count > 0;

    public IReadOnlyList<CompiledApp> Apps => _apps;

    public static RuleSet Compile(GestrelConfig c) => new(c);

    public CompiledApp? MatchApp(AppIdentity id)
    {
        foreach (var a in _apps)
        {
            if (a.Matches(id)) return a;
        }

        return null;
    }

    public bool IsDisabled(CompiledApp? app) => app?.Disabled == true;

    public GestureResolution? ResolveGesture(CompiledApp? app, string gesture)
    {
        if (app is not null)
        {
            if (app.Disabled) return null;
            if (app.Gestures.TryGetValue(gesture, out var own)) return new GestureResolution(own, app.Name);
            if (!app.InheritGlobal) return null;
        }

        return _globalGestures.TryGetValue(gesture, out var global) ? new GestureResolution(global, "global") : null;
    }

    /// <summary>Allocation-free; safe to call on the hook thread.</summary>
    public bool TryResolveHotkey(CompiledApp? app, KeyCombo combo, out int bindingId)
    {
        bindingId = -1;
        if (!HotkeysEnabled) return false;
        if (app is not null)
        {
            if (app.Disabled) return false;
            if (app.Hotkeys.TryGetValue(combo, out bindingId)) return true;
            if (!app.InheritGlobal) return false;
        }

        return _globalHotkeys.TryGetValue(combo, out bindingId);
    }

    public IReadOnlyList<ActionSpec>? HotkeyActions(int bindingId) =>
        bindingId >= 0 && bindingId < _hotkeyActions.Count ? _hotkeyActions[bindingId] : null;

    private void AddHotkey(Dictionary<KeyCombo, int> map, HotkeyBinding h)
    {
        if (!KeyCombo.TryParse(h.Keys, out var combo, out _)) return;
        if (map.ContainsKey(combo.Value)) return; // first wins
        map[combo.Value] = _hotkeyActions.Count;
        _hotkeyActions.Add(h.Actions);
    }
}
