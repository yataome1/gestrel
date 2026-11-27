using System.Text.Json;
using System.Text.Json.Nodes;
using Gestrel.Core.Config;
using Gestrel.Core.Diagnostics;
using Gestrel.Core.Input;
using Gestrel.Core.Recognition;

namespace Gestrel.Core.Tests;

public sealed class ConfigTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "gestrel-test-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_dir)) Directory.Delete(_dir, true);
    }

    [Fact]
    [Trait("Req", "FR-40")]
    [Trait("Req", "FR-15")]
    public void Default_config_round_trips_without_errors_or_warnings()
    {
        var json = ConfigSerializer.Serialize(DefaultConfig.Create());
        var r = ConfigSerializer.Parse(json);
        Assert.True(r.Success, string.Join("\n", r.Issues));
        Assert.Empty(r.Issues);
        Assert.Equal(ConfigSerializer.Serialize(r.Config!), json);
        Assert.Contains("\"version\": 2", json);
        Assert.Contains("\"type\": \"keys\"", json);
        Assert.Contains("\"bypassKey\": \"ctrl\"", json);
        Assert.All(r.Config!.Gestures, g => Assert.True(g.BuiltIn));
    }

    [Fact]
    [Trait("Req", "FR-40")]
    public void Syntax_error_reports_its_line()
    {
        var lines = ConfigSerializer.Serialize(DefaultConfig.Create()).Split('\n').ToList();
        lines.Insert(4, "    \"broken\": ,");
        var r = ConfigSerializer.Parse(string.Join('\n', lines));
        Assert.False(r.Success);
        Assert.Equal(5L, r.Errors.First().Line);
    }

    [Fact]
    [Trait("Req", "FR-40")]
    public void Type_error_reports_its_line()
    {
        var json = "{\n  \"version\": 2,\n  \"settings\": {\n    \"holdTimeoutMs\": \"soon\"\n  }\n}";
        var r = ConfigSerializer.Parse(json);
        Assert.False(r.Success);
        Assert.Equal(4L, r.Errors.First().Line);
    }

    [Fact]
    [Trait("Req", "FR-40")]
    public void Semantic_errors_are_reported_with_paths()
    {
        var c = DefaultConfig.Create();
        c.Settings.Trigger.Button = MouseButton.Left;
        c.Apps.Add(new AppRule { Name = "Bad", Match = new AppMatch { TitleRegex = "([" } });
        c.DisabledApps.Add(new DisabledAppRule { Target = MatchTarget.Process, Pattern = "  " });
        var r = ConfigSerializer.Parse(ConfigSerializer.Serialize(c));
        Assert.False(r.Success);
        Assert.Contains(r.Errors, e => e.Path == "settings.trigger.button");
        Assert.Contains(r.Errors, e => e.Path!.EndsWith("titleRegex", StringComparison.Ordinal));
        Assert.Contains(r.Errors, e => e.Path == "disabledApps[0].pattern");
    }

    [Fact]
    public void Unknown_action_type_is_an_error_not_a_crash()
    {
        var json = """{ "version": 2, "global": { "gestures": [ { "gesture": "Up", "actions": [ { "type": "teleport" } ] } ] } }""";
        Assert.False(ConfigSerializer.Parse(json).Success);
    }

    [Fact]
    public void Newer_version_is_refused()
    {
        Assert.False(ConfigSerializer.Parse("""{ "version": 99 }""").Success);
    }

    [Fact]
    [Trait("Req", "FR-40")]
    public void Development_format_v0_migrates_to_v2()
    {
        var v0 = """
        {
          "triggerButton": "Middle",
          "gestures": { "Zed": [[0,0,100,0,0,100,100,100], [0,0,90,0,0,90,90,90]] },
          "bindings": { "Zed": "Ctrl+Z" }
        }
        """;
        var r = ConfigSerializer.Parse(v0);
        Assert.True(r.Success, string.Join("\n", r.Issues));
        Assert.True(r.Migrated);
        Assert.Equal(0, r.SourceVersion);
        var c = r.Config!;
        Assert.Equal(2, c.Version);
        Assert.Equal(MouseButton.Middle, c.Settings.Trigger.Button);
        Assert.Equal(BypassModifier.Ctrl, c.Settings.BypassKey);
        Assert.Equal("Zed", c.Gestures.Single().Name);
        Assert.Equal(2, c.Gestures[0].Samples.Count);
        Assert.Equal("Ctrl+Z", Assert.IsType<KeysAction>(c.Global.Gestures.Single().Actions.Single()).Keys);
    }

    [Fact]
    [Trait("Req", "FR-40")]
    public void Version_1_config_migrates_to_v2_dropping_hotkeys_and_migrating_disabled_apps()
    {
        var v1 = """
        {
          "version": 1,
          "settings": {
            "trigger": { "button": "right", "modifiers": ["ctrl"] },
            "hotkeysEnabled": true,
            "pauseHotkey": "Ctrl+Alt+Shift+G",
            "recognition": { "minScore": 0.88, "rotationToleranceDegrees": 20 }
          },
          "gestures": [
            { "name": "Up", "samples": [[0, 100, 0, 0]] },
            { "name": "CustomStar", "samples": [[0, 0, 100, 100]] }
          ],
          "global": {
            "gestures": [{ "gesture": "Up", "actions": [{ "type": "keys", "keys": "F5" }] }],
            "hotkeys": [{ "keys": "Ctrl+Alt+T", "actions": [{ "type": "keys", "keys": "Ctrl+C" }] }]
          },
          "apps": [
            { "name": "BlockedGame", "match": { "process": "game.exe|launcher.exe" }, "disabled": true, "gestures": [], "hotkeys": [] },
            { "name": "Browser", "match": { "process": "msedge.exe" }, "gestures": [], "hotkeys": [] }
          ]
        }
        """;
        var r = ConfigSerializer.Parse(v1);
        Assert.True(r.Success, string.Join("\n", r.Issues));
        Assert.True(r.Migrated);
        Assert.Equal(1, r.SourceVersion);
        var c = r.Config!;
        Assert.Equal(2, c.Version);
        Assert.Equal(BypassModifier.Ctrl, c.Settings.BypassKey);
        Assert.Equal(10, c.Settings.Recognition.RotationToleranceDegrees);
        Assert.True(c.Gestures.Single(g => g.Name == "Up").BuiltIn);
        Assert.False(c.Gestures.Single(g => g.Name == "CustomStar").BuiltIn);
        Assert.Single(c.Apps);
        Assert.Equal("Browser", c.Apps[0].Name);
        Assert.Equal(2, c.DisabledApps.Count);
        Assert.Equal("game.exe", c.DisabledApps[0].Pattern);
        Assert.Equal("launcher.exe", c.DisabledApps[1].Pattern);
    }

    [Fact]
    [Trait("Req", "FR-15")]
    public void Store_always_ensures_all_system_gestures_exist()
    {
        var store = new ConfigStore(_dir);
        var minimal = new GestrelConfig
        {
            Gestures = [new GestureDefinition { Name = "MyCustom", Samples = [[0, 0, 100, 100]] }],
        };
        store.Save(minimal);

        var loaded = store.Load();
        Assert.True(loaded.Success);
        Assert.Equal(BuiltInGestures.Create().Count + BuiltInGestures.RockerNames.Count + 1, loaded.Config!.Gestures.Count);
        Assert.Contains(loaded.Config.Gestures, g => g.Name == "MyCustom" && !g.BuiltIn);
        Assert.Contains(loaded.Config.Gestures, g => g.Name == "/ Up" && g.BuiltIn);
        foreach (var rockerName in BuiltInGestures.RockerNames)
            Assert.Contains(loaded.Config.Gestures, g => g.Name == rockerName && g.BuiltIn && g.Kind == GestureKind.Rocker);
    }

    [Fact]
    [Trait("Req", "FR-15")]
    public void Canonical_display_order_places_custom_first_then_rockers_directions_turns_and_alphabetical_symbols()
    {
        var cfg = DefaultConfig.Create();
        cfg.Gestures.Add(new GestureDefinition { Name = "ZetaCustom", BuiltIn = false, Samples = [[0, 0, 100, 100]] });
        cfg.Gestures.Add(new GestureDefinition { Name = "AlphaCustom", BuiltIn = false, Samples = [[0, 100, 100, 0]] });

        var ordered = BuiltInGestures.OrderForDisplay(cfg.Gestures).Select(g => g.Name).ToList();
        Assert.Equal("AlphaCustom", ordered[0]);
        Assert.Equal("ZetaCustom", ordered[1]);
        Assert.Equal(BuiltInGestures.RockerNames, ordered.Skip(2).Take(6).ToList());
        Assert.Equal("Up", ordered[8]);
        Assert.True(ordered.IndexOf("Up") < ordered.IndexOf("Up-Down"));
        Assert.True(ordered.IndexOf("Up-Down") < ordered.IndexOf("Circle-CW"));
        Assert.True(ordered.IndexOf("Circle-CCW") < ordered.IndexOf("A"));
        Assert.True(ordered.IndexOf("A") < ordered.IndexOf("B"));
        Assert.True(ordered.IndexOf("Y") < ordered.IndexOf("Z"));
        Assert.Equal(["3", "?"], ordered.TakeLast(2).ToList());
    }

    [Fact]
    [Trait("Req", "FR-41")]
    public void Save_is_atomic_and_leaves_no_temp_file()
    {
        var store = new ConfigStore(_dir);
        var first = store.LoadOrCreate();
        Assert.True(first.Success);
        for (var i = 0; i < 5; i++)
        {
            var c = store.Load().Config!;
            c.Settings.HoldTimeoutMs = 500 + i;
            store.Save(c);
        }

        Assert.Equal(504, store.Load().Config!.Settings.HoldTimeoutMs);
        Assert.False(File.Exists(store.ConfigPath + ".tmp"));
    }

    [Fact]
    [Trait("Req", "FR-41")]
    public void Interrupted_write_leaves_the_previous_config_intact()
    {
        var store = new ConfigStore(_dir);
        store.LoadOrCreate();
        File.WriteAllText(store.ConfigPath + ".tmp", "{ half-written");
        Assert.True(store.Load().Success);
    }

    [Fact]
    [Trait("Req", "FR-41")]
    [Trait("Req", "FR-33")]
    public void Whole_config_import_lists_all_commands_and_runs_and_preserves_builtins()
    {
        var c = DefaultConfig.Create();
        c.Global.Gestures.Add(new GestureBinding { Gesture = "Z", Actions = [new RunAction { Target = "notepad.exe" }] });
        c.Apps.Add(new AppRule
        {
            Name = "Tools",
            Match = new AppMatch { Process = "tool.exe" },
            Gestures = [new GestureBinding { Gesture = "S", Actions = [new CommandAction { Command = "powershell.exe", Arguments = "-File evil.ps1" }] }],
        });
        var exported = ConfigTransfer.ExportAll(c);
        var target = DefaultConfig.Create();
        var preview = ConfigTransfer.PreviewImport(target, exported);

        Assert.Equal(2, preview.ExternalCommands.Count);
        Assert.Contains("[Tools / S] powershell.exe -File evil.ps1", preview.ExternalCommands);
        Assert.Contains("[global / Z] notepad.exe", preview.ExternalCommands);
        Assert.DoesNotContain(target.Apps, a => a.Name == "Tools"); // preview does not mutate
    }

    [Fact]
    [Trait("Req", "FR-40")]
    public void Schema_covers_the_model()
    {
        var schema = JsonNode.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "config.v2.schema.json")))!;
        var rootProps = schema["properties"]!.AsObject().Select(p => p.Key).ToHashSet();
        foreach (var p in new[] { "$schema", "version", "settings", "gestures", "global", "apps", "disabledApps" }) Assert.Contains(p, rootProps);

        var settingsProps = schema["$defs"]!["settings"]!["properties"]!.AsObject().Select(p => p.Key).ToHashSet();
        var model = JsonSerializer.SerializeToNode(new AppSettings(), ConfigSerializer.Info<AppSettings>())!.AsObject().Select(p => p.Key);
        foreach (var p in model) Assert.Contains(p, settingsProps);

        var schemaText = schema.ToJsonString();
        foreach (var type in new[] { "keys", "window", "run", "text", "scroll", "click", "media", "delay", "command" })
            Assert.Contains($"\"const\":\"{type}\"", schemaText);
    }

    [Fact]
    [Trait("Req", "NFR-08")]
    public void Diagnostics_redacts_sensitive_fields()
    {
        var c = DefaultConfig.Create();
        c.Apps.Add(new AppRule
        {
            Name = "Secret",
            Match = new AppMatch { Process = "app.exe", Title = "Top Secret Doc", TitleRegex = "secret.*" },
            Gestures =
            [
                new GestureBinding
                {
                    Gesture = "Up",
                    Actions =
                    [
                        new TextAction { Text = "hunter2" },
                        new CommandAction { Command = "cmd.exe", Arguments = "/c echo secret" },
                        new RunAction { Target = "app.exe", Arguments = "--token=abc" },
                    ],
                },
            ],
        });
        c.DisabledApps.Add(new DisabledAppRule { Target = MatchTarget.WindowTitle, Pattern = "Private Window" });
        c.DisabledApps.Add(new DisabledAppRule { Target = MatchTarget.Process, Pattern = "game.exe" });

        var s = DiagnosticsPackage.Sanitize(c);
        var secretApp = s.Apps.Single(a => a.Name == "Secret");
        Assert.All(s.Gestures.SelectMany(g => g.Samples), sample => Assert.All(sample, v => Assert.Equal(0, v)));
        Assert.Equal("<redacted>", secretApp.Match.Title);
        Assert.Equal("<redacted>", secretApp.Match.TitleRegex);
        Assert.Equal("<redacted>", ((TextAction)secretApp.Gestures[0].Actions[0]).Text);
        Assert.Equal("<redacted>", ((CommandAction)secretApp.Gestures[0].Actions[1]).Arguments);
        Assert.Equal("<redacted>", ((RunAction)secretApp.Gestures[0].Actions[2]).Arguments);
        Assert.Equal("<redacted>", s.DisabledApps[0].Pattern);
        Assert.Equal("game.exe", s.DisabledApps[1].Pattern);
    }

    [Fact]
    [Trait("Req", "FR-44")]
    public void Theme_defaults_to_system_and_validates_known_values()
    {
        var c = DefaultConfig.Create();
        Assert.Equal("system", c.Settings.Theme);

        foreach (var theme in new[] { "system", "light", "dark" })
        {
            c.Settings.Theme = theme;
            var json = ConfigSerializer.Serialize(c);
            var loaded = ConfigSerializer.Parse(json);
            Assert.True(loaded.Success, string.Join("; ", loaded.Errors));
            Assert.Equal(theme, loaded.Config!.Settings.Theme);
        }

        c.Settings.Theme = "midnight";
        var invalid = ConfigValidator.Validate(c);
        Assert.Contains(invalid, i => i.IsError && i.Path == "settings.theme");
    }

    [Fact]
    [Trait("Req", "FR-44")]
    public void ColorScheme_defaults_to_blue_and_validates_known_values()
    {
        var c = DefaultConfig.Create();
        Assert.Equal("blue", c.Settings.ColorScheme);

        foreach (var scheme in new[] { "blue", "teal", "terra" })
        {
            c.Settings.ColorScheme = scheme;
            var json = ConfigSerializer.Serialize(c);
            var loaded = ConfigSerializer.Parse(json);
            Assert.True(loaded.Success, string.Join("; ", loaded.Errors));
            Assert.Equal(scheme, loaded.Config!.Settings.ColorScheme);
        }

        c.Settings.ColorScheme = "purple";
        var invalid = ConfigValidator.Validate(c);
        Assert.Contains(invalid, i => i.IsError && i.Path == "settings.colorScheme");
    }

    [Fact]
    [Trait("Req", "FR-30")]
    public void Mouse_wheel_chords_and_scroll_modifiers_round_trip_and_describe_cleanly()
    {
        Assert.True(KeySequence.TryParse("Ctrl+MouseLeft Shift+WheelDown*5 MouseX1 WheelRight*3 WheelLeft WheelUp*1", out var chords, out var err), err);
        Assert.Equal(6, chords.Count);
        Assert.Equal("Ctrl+MouseLeft", chords[0].ToString());
        Assert.Equal("Shift+WheelDown*5", chords[1].ToString());
        Assert.Equal(5, chords[1].EffectiveRepeat);
        Assert.Equal("MouseX1", chords[2].ToString());
        Assert.Equal("WheelRight*3", chords[3].ToString());
        Assert.Equal(3, chords[3].EffectiveRepeat);
        Assert.Equal("WheelLeft", chords[4].ToString());
        Assert.Equal("WheelUp", chords[5].ToString());

        Assert.False(KeySequence.TryParse("Ctrl+W*3", out _, out _));
        Assert.False(KeySequence.TryParse("WheelDown*0", out _, out _));
        Assert.False(KeySequence.TryParse("WheelDown*101", out _, out _));

        var c = DefaultConfig.Create();
        c.Global.Gestures.Add(new GestureBinding
        {
            Gesture = "E",
            Actions =
            [
                new KeysAction { Keys = "Shift+WheelDown*5" },
                new ScrollAction { Direction = ScrollDirection.Down, Amount = 5, Modifiers = [BypassModifier.Shift] },
            ],
        });
        var json = ConfigSerializer.Serialize(c);
        var loaded = ConfigSerializer.Parse(json);
        Assert.True(loaded.Success, string.Join("; ", loaded.Errors));

        var binding = loaded.Config!.Global.Gestures.Single(b => b.Gesture == "E");
        var scroll = Assert.IsType<ScrollAction>(binding.Actions[1]);
        Assert.Equal([BypassModifier.Shift], scroll.Modifiers);

        var chain = Core.Localization.ActionDescriber.DescribeChain(binding.Actions);
        var tooltip = Core.Localization.ActionDescriber.DescribeStepsTooltip(binding.Actions);
        Assert.Contains("→", chain);
        Assert.Contains("Shift+WheelDown*5", chain);
        Assert.Contains("Shift", chain);
        Assert.Contains("1. ", tooltip);
        Assert.Contains("2. ", tooltip);
    }
}
