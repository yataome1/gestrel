using System.Text.RegularExpressions;
using Gestrel.Core.Config;
using Gestrel.Core.Input;
using Gestrel.Core.Recognition;

namespace Gestrel.Core.Rules;

/// <summary>Identity of a top-level window and its process, as seen by rule matching.</summary>
public sealed record AppIdentity(string ProcessName, string? ExePath, string? WindowClass, string? Title)
{
    public static AppIdentity Unknown { get; } = new("", null, null, null);
}

/// <summary>A compiled disabled-program rule (FR-23).</summary>
public sealed class CompiledDisabledRule
{
    private readonly Func<string?, bool> _matcher;

    internal CompiledDisabledRule(DisabledAppRule rule)
    {
        Rule = rule;
        _matcher = WildcardMatcher.Compile(rule.Pattern, rule.Fuzzy, stripExe: rule.Target == MatchTarget.Process);
    }

    public DisabledAppRule Rule { get; }

    public bool Matches(AppIdentity id) => Rule.Target switch
    {
        MatchTarget.Process => _matcher(id.ProcessName),
        MatchTarget.WindowClass => _matcher(id.WindowClass),
        MatchTarget.WindowTitle => _matcher(id.Title),
        _ => false,
    };
}

/// <summary>A compiled program group.</summary>
public sealed class CompiledApp
{
    private readonly Func<string?, bool>[] _processes;
    private readonly Func<string?, bool>? _path;
    private readonly Func<string?, bool>? _windowClass;
    private readonly Func<string?, bool>? _title;
    private readonly Regex? _titleRegex;

    internal CompiledApp(AppRule rule, int index, RockerMask globalRockers)
    {
        Rule = rule;
        Index = index;
        var m = rule.Match;
        _processes = m.Process is { } p
            ? p.Split('|', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Select(token => WildcardMatcher.Compile(token, m.Fuzzy, stripExe: true))
                .ToArray()
            : [];
        _path = m.Path is { } path ? WildcardMatcher.Compile(path, m.Fuzzy) : null;
        _windowClass = m.WindowClass is { } cls ? WildcardMatcher.Compile(cls, m.Fuzzy) : null;
        _title = m.Title is { } title ? WildcardMatcher.Compile(title, m.Fuzzy) : null;
        _titleRegex = m.TitleRegex is { } rx
            ? new Regex(rx, RegexOptions.CultureInvariant | RegexOptions.IgnoreCase, TimeSpan.FromMilliseconds(20))
            : null;
        var ownRockers = RockerMask.None;
        foreach (var g in rule.Gestures)
        {
            Gestures.TryAdd(g.Gesture, g.Actions);
            ownRockers |= BuiltInGestures.RockerMaskOf(g.Gesture);
        }

        EffectiveRockers = rule.InheritGlobal ? (ownRockers | globalRockers) : ownRockers;
    }

    public AppRule Rule { get; }

    public int Index { get; }

    public string Name => Rule.Name;

    public bool InheritGlobal => Rule.InheritGlobal;

    public RockerMask EffectiveRockers { get; }

    internal Dictionary<string, List<ActionSpec>> Gestures { get; } = new(StringComparer.Ordinal);

    public bool Matches(AppIdentity id)
    {
        if (Rule.Match.IsEmpty) return false;
        if (_processes.Length > 0 && !_processes.Any(fn => fn(id.ProcessName))) return false;
        if (_path is not null && !_path(id.ExePath)) return false;
        if (_windowClass is not null && !_windowClass(id.WindowClass)) return false;
        if (_title is not null && !_title(id.Title)) return false;
        if (_titleRegex is not null)
        {
            try
            {
                if (id.Title is null || !_titleRegex.IsMatch(id.Title)) return false;
            }
            catch (RegexMatchTimeoutException)
            {
                return false;
            }
        }

        return true;
    }
}

/// <summary>Result of resolving a gesture for a program.</summary>
public sealed record GestureResolution(IReadOnlyList<ActionSpec> Actions, string Scope);

/// <summary>
/// Immutable, compiled form of the scoping and disable rules (FR-21..23). Disabled rules take
/// priority; program groups are tried in order and the first match wins; inside a program, its
/// own bindings beat the global ones, and global ones apply only when the group inherits them.
/// </summary>
public sealed class RuleSet
{
    private static int s_generation;
    private readonly Dictionary<string, List<ActionSpec>> _globalGestures = new(StringComparer.Ordinal);
    private readonly CompiledApp[] _apps;
    private readonly CompiledDisabledRule[] _disabledApps;

    private RuleSet(GestrelConfig c)
    {
        Generation = Interlocked.Increment(ref s_generation);
        var globalRockers = RockerMask.None;
        foreach (var g in c.Global.Gestures)
        {
            _globalGestures.TryAdd(g.Gesture, g.Actions);
            globalRockers |= BuiltInGestures.RockerMaskOf(g.Gesture);
        }

        GlobalRockers = globalRockers;
        _apps = c.Apps.Select((a, i) => new CompiledApp(a, i, globalRockers)).ToArray();
        var anyRockers = globalRockers;
        foreach (var a in _apps) anyRockers |= a.EffectiveRockers;
        AnyRockers = anyRockers;

        _disabledApps = c.DisabledApps
            .Where(d => !string.IsNullOrWhiteSpace(d.Pattern))
            .Select(d => new CompiledDisabledRule(d))
            .ToArray();
        HasTitleDisableRules = _disabledApps.Any(d => d.Rule.Target == MatchTarget.WindowTitle);
    }

    public int Generation { get; }

    public RockerMask GlobalRockers { get; }

    public RockerMask AnyRockers { get; }

    public bool HasTitleDisableRules { get; }

    public IReadOnlyList<CompiledApp> Apps => _apps;

    public IReadOnlyList<CompiledDisabledRule> DisabledApps => _disabledApps;

    public static RuleSet Compile(GestrelConfig c) => new(c);

    public RockerMask ActiveRockers(AppIdentity? id)
    {
        if (id is null) return GlobalRockers;
        if (IsDisabled(id)) return RockerMask.None;
        return MatchApp(id)?.EffectiveRockers ?? GlobalRockers;
    }

    public CompiledDisabledRule? MatchDisabled(AppIdentity id)
    {
        foreach (var d in _disabledApps)
        {
            if (d.Matches(id)) return d;
        }

        return null;
    }

    public bool IsDisabled(AppIdentity id) => MatchDisabled(id) is not null;

    public CompiledApp? MatchApp(AppIdentity id)
    {
        foreach (var a in _apps)
        {
            if (a.Matches(id)) return a;
        }

        return null;
    }

    public GestureResolution? ResolveGesture(AppIdentity id, string gesture)
    {
        if (IsDisabled(id)) return null;
        return ResolveGesture(MatchApp(id), gesture);
    }

    public GestureResolution? ResolveGesture(CompiledApp? app, string gesture)
    {
        if (app is not null)
        {
            if (app.Gestures.TryGetValue(gesture, out var own)) return new GestureResolution(own, app.Name);
            if (!app.InheritGlobal) return null;
        }

        return _globalGestures.TryGetValue(gesture, out var global) ? new GestureResolution(global, "global") : null;
    }
}
