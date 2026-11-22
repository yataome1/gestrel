using Gestrel.Core.Config;
using Gestrel.Core.Input;
using Gestrel.Core.Rules;
using static Gestrel.Core.Input.HookDecision;

namespace Gestrel.Core.Tests;

public class HotkeyTests
{
    private readonly FakeEnvironment _env = new();
    private readonly ListSink _sink = new();

    private static GestrelConfig Config()
    {
        var c = new GestrelConfig();
        c.Global.Hotkeys.Add(new HotkeyBinding { Keys = "Ctrl+Alt+T", Actions = [new RunAction { Target = "wt.exe" }] });
        c.Global.Hotkeys.Add(new HotkeyBinding { Keys = "Win+Y", Actions = [new KeysAction { Keys = "Ctrl+C" }] });
        c.Apps.Add(new AppRule
        {
            Name = "Code",
            Match = new AppMatch { Process = "Code.exe" },
            Hotkeys = [new HotkeyBinding { Keys = "Ctrl+Alt+T", Actions = [new KeysAction { Keys = "Ctrl+`" }] }],
        });
        c.Apps.Add(new AppRule { Name = "Off", Match = new AppMatch { Process = "game.exe" }, Disabled = true });
        c.Apps.Add(new AppRule { Name = "Solo", Match = new AppMatch { Process = "solo.exe" }, InheritGlobal = false });
        return c;
    }

    private InputStateMachine Create(GestrelConfig? c = null)
    {
        _env.Rules = RuleSet.Compile(c ?? Config());
        return new InputStateMachine(_env, _sink);
    }

    private static List<HookDecision> Run(InputStateMachine sm, Script s) => s.Events.Select(e => sm.Process(e)).ToList();

    [Fact]
    [Trait("Req", "FR-50")]
    public void Configured_chord_fires_and_is_swallowed_but_modifiers_pass()
    {
        var sm = Create();
        var s = new Script().Key(true, VirtualKeys.LControl).Key(true, VirtualKeys.LMenu).Key(true, 'T').Key(false, 'T').Key(false, VirtualKeys.LMenu).Key(false, VirtualKeys.LControl);
        var d = Run(sm, s);
        Assert.Equal([Pass, Pass, Swallow, Swallow, Swallow, Pass], d); // Alt release is masked (menu bar)
        Assert.Contains(_sink.Events, e => e.Kind == EngineEventKind.HotkeyFired);
        Assert.Contains(_sink.Events, e => e.Kind == EngineEventKind.ReleaseWithMask && e.Data == VirtualKeys.LMenu);
    }

    [Fact]
    [Trait("Req", "FR-50")]
    public void Program_hotkey_beats_global_and_global_applies_elsewhere()
    {
        var sm = Create();
        var rules = _env.Rules!;
        _env.ForegroundApp = rules.MatchApp(new AppIdentity("Code.exe", null, null, null));
        Run(sm, new Script().Key(true, VirtualKeys.LControl).Key(true, VirtualKeys.LMenu).Tap('T'));
        var codeId = _sink.Events.Single(e => e.Kind == EngineEventKind.HotkeyFired).Data;
        Assert.IsType<KeysAction>(rules.HotkeyActions(codeId)![0]);

        _env.ForegroundApp = null;
        Assert.True(rules.TryResolveHotkey(null, KeyCombo.Parse("Ctrl+Alt+T"), out var globalId));
        Assert.IsType<RunAction>(rules.HotkeyActions(globalId)![0]);
    }

    [Fact]
    [Trait("Req", "FR-51")]
    public void Unmatched_keys_pass_untouched()
    {
        var sm = Create();
        var s = new Script().Tap('A').Key(true, VirtualKeys.LControl).Tap('C').Key(false, VirtualKeys.LControl).Tap(VirtualKeys.Escape);
        Assert.All(Run(sm, s), d => Assert.Equal(Pass, d));
        Assert.Empty(_sink.Events);
    }

    [Fact]
    [Trait("Req", "FR-51")]
    [Trait("Req", "NFR-03")]
    public void Thousand_triggers_leave_no_modifier_held()
    {
        var sm = Create();
        var s = new Script();
        for (var i = 0; i < 1000; i++)
        {
            s.Key(true, VirtualKeys.LWin).Key(true, 'Y').Key(true, 'Y') /* auto-repeat */.Key(false, 'Y').Key(false, VirtualKeys.LWin);
            s.Key(true, VirtualKeys.LControl).Key(true, VirtualKeys.RMenu).Tap('T').Key(false, VirtualKeys.RMenu).Key(false, VirtualKeys.LControl);
        }

        // Model the OS: a modifier is "down" if its press passed and neither its release passed nor was re-injected.
        var held = new HashSet<int>();
        var decisions = Run(sm, s);
        for (var i = 0; i < s.Events.Count; i++)
        {
            var e = s.Events[i];
            if (!VirtualKeys.IsModifier(e.VirtualKey)) continue;
            if (e.Kind == RawKind.KeyDown && decisions[i] == Pass) held.Add(e.VirtualKey);
            if (e.Kind == RawKind.KeyUp && decisions[i] == Pass) held.Remove(e.VirtualKey);
        }

        foreach (var r in _sink.Events.Where(e => e.Kind == EngineEventKind.ReleaseWithMask))
        {
            held.Remove(r.Data);
            sm.AcknowledgeRelease(r.Data);
        }

        Assert.Empty(held);
        Assert.Equal(2000, _sink.Events.Count(e => e.Kind == EngineEventKind.HotkeyFired)); // auto-repeat does not re-fire
        Assert.Equal(0, sm.OutstandingReleases);
        Assert.Equal(Modifiers.None, sm.CurrentModifiers);
    }

    [Fact]
    [Trait("Req", "FR-53")]
    [Trait("Req", "FR-23")]
    public void Hotkeys_obey_disable_list_pause_and_master_switch()
    {
        var c = Config();
        var rules = RuleSet.Compile(c);
        var game = rules.MatchApp(new AppIdentity("game.exe", null, null, null));
        Assert.False(rules.TryResolveHotkey(game, KeyCombo.Parse("Ctrl+Alt+T"), out _));

        var solo = rules.MatchApp(new AppIdentity("solo.exe", null, null, null));
        Assert.False(rules.TryResolveHotkey(solo, KeyCombo.Parse("Ctrl+Alt+T"), out _)); // FR-22 inheritance off

        var sm = Create(c);
        _env.Paused = true;
        Assert.All(Run(sm, new Script().Key(true, VirtualKeys.LControl).Key(true, VirtualKeys.LMenu).Tap('T')), d => Assert.Equal(Pass, d));

        c.Settings.HotkeysEnabled = false;
        var off = RuleSet.Compile(c);
        Assert.False(off.HasAnyHotkeys); // the daemon then does not install the keyboard hook
        Assert.False(off.TryResolveHotkey(null, KeyCombo.Parse("Ctrl+Alt+T"), out _));
    }

    [Fact]
    [Trait("Req", "FR-52")]
    public void Conflicts_with_system_chords_and_duplicates_are_reported()
    {
        var c = new GestrelConfig();
        c.Global.Hotkeys.Add(new HotkeyBinding { Keys = "Win+L", Actions = [new KeysAction { Keys = "A" }] });
        c.Global.Hotkeys.Add(new HotkeyBinding { Keys = "Ctrl+Alt+K", Actions = [new KeysAction { Keys = "A" }] });
        c.Global.Hotkeys.Add(new HotkeyBinding { Keys = "Alt+Ctrl+K", Actions = [new KeysAction { Keys = "B" }] });
        var found = HotkeyConflicts.Find(c);
        Assert.Contains(found, f => f.Keys == "Win+L" && f.Message.Contains("reserved", StringComparison.Ordinal));
        Assert.Contains(found, f => f.Keys == "Ctrl+Alt+K" && f.Message.Contains("duplicates", StringComparison.Ordinal));
        Assert.NotNull(HotkeyConflicts.CheckCandidate(KeyCombo.Parse("Ctrl+Alt+K"), c.Global.Hotkeys));
        Assert.Null(HotkeyConflicts.CheckCandidate(KeyCombo.Parse("Ctrl+Alt+J"), c.Global.Hotkeys));
    }

    [Theory]
    [InlineData("Ctrl+Alt+T", "Ctrl+Alt+T")]
    [InlineData("alt+ctrl+t", "Ctrl+Alt+T")]
    [InlineData("Win+Shift+F12", "Shift+Win+F12")]
    [InlineData("Ctrl++", "Ctrl+Plus")]
    public void Key_combos_parse_and_normalize(string text, string expected)
    {
        Assert.Equal(expected, KeyCombo.Parse(text).ToString());
    }

    [Theory]
    [InlineData("")]
    [InlineData("Ctrl+Alt")]
    [InlineData("Ctrl+Foo")]
    [InlineData("A+B")]
    public void Invalid_combos_are_rejected(string text)
    {
        Assert.False(KeyCombo.TryParse(text, out _, out _));
    }
}
