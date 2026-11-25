using Gestrel.Core.Config;

namespace Gestrel.Core.Localization;

/// <summary>Short human-readable labels for actions, used by the live hint (FR-16) and the settings UI.</summary>
public static class ActionDescriber
{
    public static string Describe(ActionSpec a) => a switch
    {
        KeysAction k => Loc.T("Action.keys", k.Keys),
        WindowAction w => Loc.T("Action.window." + w.Op),
        RunAction r => Loc.T("Action.run", Path.GetFileName(r.Target.TrimEnd('\\', '/')) is { Length: > 0 } f ? f : r.Target),
        TextAction => Loc.T("Action.text"),
        ScrollAction s => DescribeScroll(s),
        ClickAction c => Loc.T(c.Double ? "Action.doubleClick" : "Action.click", Loc.T("Button." + c.Button)),
        MediaAction m => Loc.T("Action.media", Loc.T("Action.media." + m.Key)),
        DelayAction d => Loc.T("Action.delay", d.Ms),
        CommandAction c => Loc.T("Action.command", Path.GetFileName(c.Command)),
        _ => a.TypeName,
    };

    /// <summary>Compact single-line summary used by the desktop live hint (FR-16).</summary>
    public static string Describe(IReadOnlyList<ActionSpec> actions)
    {
        if (actions.Count == 0) return "";
        var first = actions.Where(a => a is not DelayAction).DefaultIfEmpty(actions[0]).First()!;
        return actions.Count == 1 ? Describe(first) : Loc.T("Action.sequence", Describe(first), actions.Count - 1);
    }

    /// <summary>Chained multi-step preview for the Settings binding list (D5).</summary>
    public static string DescribeChain(IReadOnlyList<ActionSpec> actions) =>
        actions.Count switch
        {
            0 => "",
            1 => Describe(actions[0]),
            _ => string.Join("  →  ", actions.Select(Describe)),
        };

    /// <summary>Full numbered step breakdown shown on hover in the Settings binding list (D5).</summary>
    public static string DescribeStepsTooltip(IReadOnlyList<ActionSpec> actions) =>
        actions.Count switch
        {
            0 => "",
            1 => Describe(actions[0]),
            _ => string.Join("\n", actions.Select((a, i) => $"{i + 1}. {Describe(a)}")),
        };

    private static string DescribeScroll(ScrollAction s)
    {
        var baseText = Loc.T("Action.scroll", Loc.T("Action.scroll." + s.Direction), s.Amount);
        if (s.Modifiers is not { Count: > 0 }) return baseText;
        var prefix = string.Join("+", s.Modifiers.Distinct().Select(m => m.ToString()));
        return $"{prefix} + {baseText}";
    }
}
