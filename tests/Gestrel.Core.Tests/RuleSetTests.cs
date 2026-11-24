using Gestrel.Core.Config;
using Gestrel.Core.Rules;

namespace Gestrel.Core.Tests;

public class RuleSetTests
{
    private static GestrelConfig Config()
    {
        var c = new GestrelConfig();
        c.Global.Gestures.Add(new GestureBinding { Gesture = "Down-Right", Actions = [new WindowAction { Op = WindowOperation.Close }] });
        c.Global.Gestures.Add(new GestureBinding { Gesture = "Left", Actions = [new KeysAction { Keys = "Alt+Left" }] });
        c.Apps.Add(new AppRule
        {
            Name = "Browsers",
            Match = new AppMatch { Process = "chrome.exe|msedge" },
            Gestures = [new GestureBinding { Gesture = "Down-Right", Actions = [new KeysAction { Keys = "Ctrl+W" }] }],
        });
        c.Apps.Add(new AppRule { Name = "ByClass", Match = new AppMatch { WindowClass = "CabinetWClass" }, Gestures = [new GestureBinding { Gesture = "Up", Actions = [new KeysAction { Keys = "Alt+Up" }] }] });
        c.Apps.Add(new AppRule { Name = "ByTitle", Match = new AppMatch { Title = "Report *", Fuzzy = true }, InheritGlobal = false, Gestures = [new GestureBinding { Gesture = "Up", Actions = [new KeysAction { Keys = "PageUp" }] }] });
        c.Apps.Add(new AppRule { Name = "ByPath", Match = new AppMatch { Path = @"C:\Tools\app.exe" } });
        c.DisabledApps.Add(new DisabledAppRule { Target = MatchTarget.Process, Pattern = "photoshop.exe", Fuzzy = false });
        c.DisabledApps.Add(new DisabledAppRule { Target = MatchTarget.WindowClass, Pattern = "UnrealWindow", Fuzzy = false });
        c.DisabledApps.Add(new DisabledAppRule { Target = MatchTarget.WindowTitle, Pattern = "not*p[ao]d", Fuzzy = true });
        return c;
    }

    [Theory]
    [Trait("Req", "FR-21")]
    [InlineData("chrome.exe", null, null, null, "Browsers")]
    [InlineData("MSEDGE.EXE", null, null, null, "Browsers")]
    [InlineData("explorer.exe", null, "CabinetWClass", null, "ByClass")]
    [InlineData("winword.exe", null, null, "Report 2026 - Word", "ByTitle")]
    [InlineData("app.exe", @"c:\tools\APP.exe", null, null, "ByPath")]
    [InlineData("notepad.exe", null, null, "Untitled", null)]
    public void Programs_match_by_process_path_class_or_title(string process, string? path, string? cls, string? title, string? expected)
    {
        var rules = RuleSet.Compile(Config());
        Assert.Equal(expected, rules.MatchApp(new AppIdentity(process, path, cls, title))?.Name);
    }

    [Fact]
    [Trait("Req", "FR-21")]
    public void Program_rule_wins_over_global_for_the_same_gesture()
    {
        var rules = RuleSet.Compile(Config());
        var chrome = rules.MatchApp(new AppIdentity("chrome.exe", null, null, null));
        var r = rules.ResolveGesture(chrome, "Down-Right")!;
        Assert.Equal("Browsers", r.Scope);
        Assert.IsType<KeysAction>(r.Actions[0]);
        Assert.Equal("global", rules.ResolveGesture(chrome, "Left")!.Scope);
        Assert.Equal("global", rules.ResolveGesture((CompiledApp?)null, "Down-Right")!.Scope);
    }

    [Fact]
    [Trait("Req", "FR-22")]
    public void Without_inheritance_only_program_gestures_apply()
    {
        var rules = RuleSet.Compile(Config());
        var app = rules.MatchApp(new AppIdentity("winword.exe", null, null, "Report 7"));
        Assert.NotNull(rules.ResolveGesture(app, "Up"));
        Assert.Null(rules.ResolveGesture(app, "Down-Right"));
    }

    [Theory]
    [Trait("Req", "FR-23")]
    [InlineData("photoshop.exe", null, null, true)]
    [InlineData("Photoshop", null, null, true)]
    [InlineData("myphotoshop.exe", null, null, false)]
    [InlineData("game.exe", "UnrealWindow", null, true)]
    [InlineData("editor.exe", null, "my notepad", true)]
    [InlineData("editor.exe", null, "the notXpod", true)]
    [InlineData("editor.exe", null, "notepad", true)]
    [InlineData("editor.exe", null, "noteped", false)]
    public void Disabled_programs_match_by_process_class_or_title_with_exact_and_fuzzy_wildcards(string process, string? cls, string? title, bool expectedDisabled)
    {
        var rules = RuleSet.Compile(Config());
        var id = new AppIdentity(process, null, cls, title);
        Assert.Equal(expectedDisabled, rules.IsDisabled(id));
        if (expectedDisabled) Assert.Null(rules.ResolveGesture(id, "Down-Right"));
    }

    [Fact]
    [Trait("Req", "FR-23")]
    public void Wildcard_matcher_handles_question_mark_ranges_and_negation()
    {
        Assert.True(WildcardMatcher.IsMatch("test1.txt", "test?.txt", fuzzy: true));
        Assert.False(WildcardMatcher.IsMatch("test12.txt", "test?.txt", fuzzy: true));
        Assert.True(WildcardMatcher.IsMatch("Item-B", "item-[a-c]", fuzzy: true));
        Assert.False(WildcardMatcher.IsMatch("Item-Z", "item-[a-c]", fuzzy: true));
        Assert.True(WildcardMatcher.IsMatch("notXpod", "not[!a]p[ao]d", fuzzy: true));
        Assert.False(WildcardMatcher.IsMatch("notapod", "not[!a]p[ao]d", fuzzy: true));
    }

    [Fact]
    public void First_matching_group_wins()
    {
        var c = Config();
        c.Apps.Insert(0, new AppRule { Name = "Catch-all chrome", Match = new AppMatch { Process = "chrome.exe" } });
        var rules = RuleSet.Compile(c);
        Assert.Equal("Catch-all chrome", rules.MatchApp(new AppIdentity("chrome.exe", null, null, null))!.Name);
    }
}
