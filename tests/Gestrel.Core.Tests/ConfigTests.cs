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

    [Fact]
    public void Default_config_includes_preset_common_app_groups()
    {
        var c = DefaultConfig.Create();
        Assert.Equal(3, c.Apps.Count);
        Assert.Contains(c.Apps, a => a.Name == "File Explorer");
        var excel = c.Apps.Single(a => a.Name == "Microsoft Excel");
        Assert.Contains(excel.Gestures, b => b.Gesture == "Right+WheelUp");
        Assert.Contains(excel.Gestures, b => b.Gesture == "Right+WheelDown");
        Assert.Contains(c.Apps, a => a.Name == "Browsers");
    }

    [Fact]
    public void Hybrid_portable_directory_resolves_program_folder_when_marked()
    {
        var root = Path.Combine(Path.GetTempPath(), "gestrel-portable-test-" + Guid.NewGuid().ToString("N"));
        var baseDir = Path.Combine(root, "app");
        var appData = Path.Combine(root, "appdata");
        Directory.CreateDirectory(baseDir);
        Directory.CreateDirectory(appData);
        try
        {
            // No marker -> AppData
            Assert.Equal(Path.Combine(appData, "Gestrel"), ConfigStore.ResolveDefaultDirectory(baseDir, appData));
            // --dev always uses AppData\Gestrel-dev
            File.WriteAllText(Path.Combine(baseDir, ConfigStore.PortableFlagName), "");
            Assert.Equal(Path.Combine(appData, "Gestrel-dev"), ConfigStore.ResolveDefaultDirectory(baseDir, appData, dev: true));
            // portable.flag present -> program folder
            Assert.Equal(baseDir, ConfigStore.ResolveDefaultDirectory(baseDir, appData));
            Assert.True(ConfigStore.IsPortableMode(baseDir, baseDir));

            // config.json alone also triggers portable mode
            File.Delete(Path.Combine(baseDir, ConfigStore.PortableFlagName));
            File.WriteAllText(Path.Combine(baseDir, ConfigStore.FileName), "{}");
            Assert.Equal(baseDir, ConfigStore.ResolveDefaultDirectory(baseDir, appData));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void StrokeIt_importer_parses_Default_cfg_and_resolves_conflicts()
    {
        const string sample = """
            exclude=true
            A1 {
               gesture = LBUTTON_DOWN
               A1 = keys, hotkey "[CTRL_DOWN][HOME][CTRL_UP]"
            }
            Always On Top {
               gesture = Right-Up
               Always On Top = utilities, AOT
            }
            Close Tab {
               gesture = Down-Right
               Ctrl+F4 = keys, hotkey "[CTRL_DOWN][F4][CTRL_UP]"
            }
            Close Window {
               gesture = Right-Left-Right
               Alt+F4 = msg, send "WM_CLOSE" "" "" "" "" ""
            }
            Down To The Window {
               gesture = / Down
               CTRL+END = keys, hotkey "[CTRL_DOWN][END][CTRL_UP]"
            }
            Enter IP {
               gesture = P
               Enter IP(STQFQ) = !keys, keys "172.22.0.64[TAB_DOWN][TAB_UP]255.255.255.0"
               Enter IP(ZHGJ) = keys, keys "172.22.10.33[TAB_DOWN][TAB_UP]255.255.255.0[ENTER_DOWN][ENTER_UP]"
            }
            Open Download Folder {
               gesture = / Up
               Open Download Folder = !exec, run "C:\\WINDOWS\\explorer.exe" "" "E:\\Downloads" "max"
            }
            Run Maxthon2 {
               gesture = M
               Run Maxthon2 = exec, run "D:\\Program Files\\Maxthon2\\Maxthon.exe" "" "" ""
            }
            Window Minimize {
               gesture = Right-Down
               Window Minimize = win, min
            }
            """;

        var current = DefaultConfig.Create();
        var plan = StrokeItImporter.Preview(current, [new StrokeItSourceFile("Default.cfg", sample)]);

        Assert.Equal(2, plan.DisabledStepsSkipped);
        Assert.Contains(plan.UnmappedGestures, u => u.Contains("Right-Left-Right"));
        Assert.Single(plan.ExternalCommands);
        Assert.Contains("Maxthon.exe", plan.ExternalCommands[0]);

        // Down-Right, Right-Down, Right+Left and Right-Up already exist in DefaultConfig.Global -> reported as conflicts
        Assert.Contains(plan.Conflicts, c => c.GestureName == "Down-Right");
        Assert.Contains(plan.Conflicts, c => c.GestureName == "Right-Down");

        var c1 = plan.Conflicts.Single(c => c.GestureName == "Right+Left");
        Assert.Equal("Ctrl+Home", Assert.IsType<KeysAction>(Assert.Single(c1.IncomingActions)).Keys);

        var aot = plan.Conflicts.Single(c => c.GestureName == "Right-Up");
        Assert.Equal(WindowOperation.ToggleTopmost, Assert.IsType<WindowAction>(Assert.Single(aot.IncomingActions)).Op);

        var ip = plan.Additions.Single(a => a.GestureName == "P");
        Assert.Equal(4, ip.Actions.Count);
        Assert.Equal("172.22.10.33", Assert.IsType<TextAction>(ip.Actions[0]).Text);
        Assert.Equal("Tab", Assert.IsType<KeysAction>(ip.Actions[1]).Keys);
        Assert.Equal("255.255.255.0", Assert.IsType<TextAction>(ip.Actions[2]).Text);
        Assert.Equal("Enter", Assert.IsType<KeysAction>(ip.Actions[3]).Keys);

        // Apply selectively: overwrite Down-Right only, skip Right-Down
        var merged = StrokeItImporter.Apply(current, plan, c => c.GestureName == "Down-Right");
        var dr = merged.Global.Gestures.Single(b => b.Gesture == "Down-Right");
        Assert.Equal("Ctrl+F4", Assert.IsType<KeysAction>(Assert.Single(dr.Actions)).Keys);
        var rd = merged.Global.Gestures.Single(b => b.Gesture == "Right-Down");
        Assert.Equal(WindowOperation.Minimize, Assert.IsType<WindowAction>(Assert.Single(rd.Actions)).Op);
    }

    [Fact]
    public void StrokeIt_importer_handles_exec_directive_and_splits_keystream_into_discrete_steps()
    {
        const string excelCfg = """
            exec=EXCEL.EXE
            新建动作 {
               gesture = Right
               新建命令 = keys, keys "[F2_down][f2_up][Enter_down][enter_up]"
            }
            """;

        var current = DefaultConfig.Create();
        var plan = StrokeItImporter.Preview(current, [new StrokeItSourceFile("excel.cfg", excelCfg)]);

        var added = Assert.Single(plan.Additions);
        Assert.False(added.IsGlobal);
        Assert.Equal("Microsoft Excel", added.ScopeDisplayName);
        Assert.Equal("Right", added.GestureName);
        Assert.Equal(2, added.Actions.Count);
        Assert.Equal("F2", Assert.IsType<KeysAction>(added.Actions[0]).Keys);
        Assert.Equal("Enter", Assert.IsType<KeysAction>(added.Actions[1]).Keys);

        var merged = StrokeItImporter.Apply(current, plan, _ => true);
        var excelApp = merged.Apps.Single(a => a.Name == "Microsoft Excel");
        var rightBinding = excelApp.Gestures.Single(b => b.Gesture == "Right");
        Assert.Equal(2, rightBinding.Actions.Count);
        Assert.Equal("F2", Assert.IsType<KeysAction>(rightBinding.Actions[0]).Keys);
        Assert.Equal("Enter", Assert.IsType<KeysAction>(rightBinding.Actions[1]).Keys);
    }

    [Fact]
    public void Long_action_sequences_cap_chain_and_tooltip_cleanly()
    {
        var many = Enumerable.Range(0, 75)
            .Select(i => (ActionSpec)new KeysAction { Keys = i % 2 == 0 ? "F2" : "Enter" })
            .ToList();

        var chain = Core.Localization.ActionDescriber.DescribeChain(many);
        Assert.Equal('…', chain[^1]);
        Assert.True(chain.Length < 120, $"Chain preview too long ({chain.Length} chars): {chain}");

        var tooltipLines = Core.Localization.ActionDescriber.DescribeStepsTooltip(many).Split('\n');
        Assert.Equal(9, tooltipLines.Length); // 8 numbered steps + 1 remaining footer line
        Assert.Contains("1. ", tooltipLines[0]);
        Assert.Contains("8. ", tooltipLines[7]);
        Assert.Contains("67", tooltipLines[8]);
    }

    [Fact]
    public void Slim_serialization_omits_built_in_gestures_and_preserves_custom_gestures()
    {
        var c = DefaultConfig.Create();
        Assert.True(c.Gestures.Count >= 40);

        // Default config serializes with zero built-in gesture coordinates.
        var defaultJson = ConfigSerializer.Serialize(c);
        Assert.Contains("\"gestures\": []", defaultJson);
        Assert.DoesNotContain("\"builtIn\": true", defaultJson);

        // Adding a custom gesture writes ONLY that custom gesture to disk & export.
        c.Gestures.Add(new GestureDefinition
        {
            Name = "My-Custom",
            BuiltIn = false,
            Samples = [[0, 0, 50, 100, 100, 0]],
        });

        var store = new ConfigStore(_dir);
        store.Save(c);
        var onDisk = File.ReadAllText(store.ConfigPath);
        Assert.Contains("My-Custom", onDisk);
        Assert.DoesNotContain("\"builtIn\": true", onDisk);

        // Reloading from disk re-hydrates all built-in gestures while keeping custom ones.
        var loaded = store.Load();
        Assert.True(loaded.Success, string.Join("; ", loaded.Issues));
        Assert.Empty(loaded.Issues);
        Assert.Contains(loaded.Config!.Gestures, g => g.Name == "My-Custom" && !g.BuiltIn);
        Assert.Contains(loaded.Config.Gestures, g => g.Name == "Circle-CW" && g.BuiltIn);
        Assert.Contains(loaded.Config.Gestures, g => g.Name == "Right+WheelUp" && g.BuiltIn);

        // Export + Import round-trip preserves custom gestures and re-hydrates built-ins.
        var exported = ConfigTransfer.ExportAll(loaded.Config);
        Assert.DoesNotContain("\"builtIn\": true", exported);
        var preview = ConfigTransfer.PreviewImport(DefaultConfig.Create(), exported);
        Assert.Contains(preview.Result.Gestures, g => g.Name == "My-Custom" && !g.BuiltIn);
        Assert.Contains(preview.Result.Gestures, g => g.Name == "Down-Right" && g.BuiltIn);

        // Clone preserves in-memory built-in gestures.
        var cloned = ConfigSerializer.Clone(loaded.Config);
        Assert.Contains(cloned.Gestures, g => g.Name == "Circle-CW" && g.BuiltIn);
        Assert.Contains(cloned.Gestures, g => g.Name == "My-Custom" && !g.BuiltIn);
    }

    [Fact]
    public void Binding_description_and_hints_default_off_work_cleanly()
    {
        var c = DefaultConfig.Create();
        Assert.False(c.Settings.Hints.Enabled);
        Assert.All(c.Global.Gestures, b => Assert.False(string.IsNullOrWhiteSpace(b.Description)));

        c.Global.Gestures[0].Description = "Go back in browser";
        c.Global.Gestures[1].Description = null;
        var json = ConfigSerializer.Serialize(c);
        Assert.Contains("\"description\": \"Go back in browser\"", json);
        Assert.DoesNotContain("\"typeName\"", json);

        var parsed = ConfigSerializer.Parse(json);
        Assert.True(parsed.Success, string.Join("; ", parsed.Issues));
        Assert.Equal("Go back in browser", parsed.Config!.Global.Gestures[0].Description);
        Assert.Null(parsed.Config.Global.Gestures[1].Description);
    }

    [Fact]
    [Trait("Req", "FR-45")]
    public void Patch_export_includes_only_selected_groups_and_referenced_custom_gestures()
    {
        var src = DefaultConfig.Create();
        src.Settings.Theme = "dark";
        src.DisabledApps.Add(new DisabledAppRule { Target = MatchTarget.Process, Pattern = "game.exe" });
        src.Gestures.Add(new GestureDefinition { Name = "Custom-Used", BuiltIn = false, Samples = [[0, 0, 50, 100, 100, 0]] });
        src.Gestures.Add(new GestureDefinition { Name = "Custom-Unused", BuiltIn = false, Samples = [[0, 100, 100, 0]] });
        src.Apps.Add(new AppRule
        {
            Name = "Photoshop",
            Match = new AppMatch { Process = "Photoshop.exe" },
            Gestures =
            [
                new GestureBinding { Gesture = "Custom-Used", Description = "Export layer", Actions = [new KeysAction { Keys = "Ctrl+Shift+E" }] },
                new GestureBinding { Gesture = "Up", Description = "Zoom in", Actions = [new KeysAction { Keys = "Ctrl+Plus" }] },
            ],
        });

        var patch = ConfigPatchTransfer.ExportPatch(src, ["Photoshop"], includeGlobal: false);
        var json = ConfigPatchTransfer.SerializePatch(patch);

        Assert.True(ConfigPatchTransfer.IsPatchJson(json));
        Assert.Contains("\"kind\": \"patch\"", json);
        Assert.DoesNotContain("\"settings\"", json);
        Assert.DoesNotContain("\"disabledApps\"", json);
        Assert.DoesNotContain("\"global\"", json);
        Assert.DoesNotContain("\"typeName\"", json);
        Assert.DoesNotContain("\"builtIn\": true", json);
        Assert.Single(patch.Apps);
        Assert.Equal("Photoshop", patch.Apps[0].Name);
        Assert.Single(patch.Gestures);
        Assert.Equal("Custom-Used", patch.Gestures[0].Name);

        // Full config JSON is NOT detected as a patch.
        Assert.False(ConfigPatchTransfer.IsPatchJson(ConfigTransfer.ExportAll(src)));
    }

    [Fact]
    [Trait("Req", "FR-46")]
    [Trait("Req", "FR-33")]
    public void Patch_merge_preserves_settings_merges_groups_resolves_conflicts_and_audits_commands()
    {
        var current = DefaultConfig.Create();
        current.Settings.Theme = "dark";
        current.Settings.HoldTimeoutMs = 750;
        current.DisabledApps.Add(new DisabledAppRule { Target = MatchTarget.Process, Pattern = "game.exe" });
        current.Gestures.Add(new GestureDefinition { Name = "Shared-Custom", BuiltIn = false, Samples = [[0, 0, 100, 0]] });

        // Build an incoming patch targeting an existing group (by equivalent process match) and a brand new group.
        var patch = new ConfigPatch
        {
            Gestures =
            [
                new GestureDefinition { Name = "Brand-New-Gesture", BuiltIn = false, Samples = [[0, 100, 50, 0, 100, 100]] },
                new GestureDefinition { Name = "Shared-Custom", BuiltIn = false, Samples = [[0, 0, 0, 100, 100, 100]] },
            ],
            Apps =
            [
                new AppRule
                {
                    Name = "Excel Share Pack",
                    Match = new AppMatch { Process = "excel.exe" }, // matches existing "Microsoft Excel" (EXCEL.EXE)
                    Gestures =
                    [
                        // Conflicts with existing Right+WheelUp in Microsoft Excel
                        new GestureBinding { Gesture = "Right+WheelUp", Description = "Scroll left 5", Actions = [new KeysAction { Keys = "WheelLeft*5" }] },
                        // New binding in existing group
                        new GestureBinding { Gesture = "Brand-New-Gesture", Description = "Pivot", Actions = [new KeysAction { Keys = "Alt+N" }] },
                    ],
                },
                new AppRule
                {
                    Name = "Obsidian",
                    Match = new AppMatch { Process = "Obsidian.exe" },
                    Gestures =
                    [
                        new GestureBinding { Gesture = "Down-Right", Description = "Open script", Actions = [new CommandAction { Command = "pwsh.exe", Arguments = "-File sync.ps1" }] },
                    ],
                },
            ],
        };

        var json = ConfigPatchTransfer.SerializePatch(patch);
        var parsedPatch = ConfigPatchTransfer.ParsePatch(json);
        var plan = ConfigPatchTransfer.PreviewMerge(current, parsedPatch);

        Assert.Equal(1, plan.NewGroupCount);
        Assert.Equal(1, plan.MergedGroupCount);
        Assert.Single(plan.Conflicts);
        Assert.Equal("Microsoft Excel", plan.Conflicts[0].TargetGroupName);
        Assert.Equal("Right+WheelUp", plan.Conflicts[0].GestureName);
        Assert.Equal(2, plan.Additions.Count); // Brand-New-Gesture in Excel + Down-Right in Obsidian
        Assert.Single(plan.NewGestures);
        Assert.Single(plan.GestureConflicts);
        Assert.Single(plan.ExternalCommands);
        Assert.Contains("pwsh.exe -File sync.ps1", plan.ExternalCommands[0]);

        // Apply with Skip All conflicts
        var skipped = ConfigPatchTransfer.ApplyMerge(current, plan, _ => false, _ => false);
        Assert.Equal("dark", skipped.Settings.Theme);
        Assert.Equal(750, skipped.Settings.HoldTimeoutMs);
        Assert.Single(skipped.DisabledApps);
        var excelSkipped = skipped.Apps.Single(a => a.Name == "Microsoft Excel");
        Assert.Equal("WheelLeft*3", ((KeysAction)excelSkipped.Gestures.Single(g => g.Gesture == "Right+WheelUp").Actions[0]).Keys);
        Assert.Contains(excelSkipped.Gestures, g => g.Gesture == "Brand-New-Gesture");
        Assert.Contains(skipped.Apps, a => a.Name == "Obsidian");
        Assert.Contains(skipped.Gestures, g => g.Name == "Brand-New-Gesture");
        Assert.Equal([0, 0, 100, 0], skipped.Gestures.Single(g => g.Name == "Shared-Custom").Samples[0]);

        // Apply with Overwrite All conflicts
        var overwritten = ConfigPatchTransfer.ApplyMerge(current, plan, _ => true, _ => true);
        var excelOver = overwritten.Apps.Single(a => a.Name == "Microsoft Excel");
        Assert.Equal("WheelLeft*5", ((KeysAction)excelOver.Gestures.Single(g => g.Gesture == "Right+WheelUp").Actions[0]).Keys);
        Assert.Equal([0, 0, 0, 100, 100, 100], overwritten.Gestures.Single(g => g.Name == "Shared-Custom").Samples[0]);
    }

    [Fact]
    [Trait("Req", "FR-48")]
    public void About_tagline_uses_Windows_instead_of_Windows_11_in_both_languages()
    {
        foreach (var lang in new[] { "en", "zh-CN" })
        {
            Gestrel.Core.Localization.Loc.SetLanguage(lang);
            var tagline = Gestrel.Core.Localization.Loc.T("S.About.Tagline");
            Assert.Contains("Windows", tagline);
            Assert.DoesNotContain("Windows 11", tagline);
        }
    }

    [Fact]
    [Trait("Req", "FR-43")]
    public void Default_binding_descriptions_follow_active_language_while_custom_text_is_preserved()
    {
        Gestrel.Core.Localization.Loc.SetLanguage("zh-CN");
        Assert.Equal("向上翻页", Gestrel.Core.Localization.Loc.LocalizeDescription("Page up"));
        Assert.Equal("向上翻页", Gestrel.Core.Localization.Loc.LocalizeDescription("向上翻页"));
        Assert.Equal("我的自定义说明", Gestrel.Core.Localization.Loc.LocalizeDescription("我的自定义说明"));
        Assert.Equal("My custom note", Gestrel.Core.Localization.Loc.LocalizeDescription("My custom note"));
        Assert.Equal("", Gestrel.Core.Localization.Loc.LocalizeDescription(null));

        Gestrel.Core.Localization.Loc.SetLanguage("en");
        Assert.Equal("Page up", Gestrel.Core.Localization.Loc.LocalizeDescription("向上翻页"));
        Assert.Equal("Page up", Gestrel.Core.Localization.Loc.LocalizeDescription("Page up"));
        Assert.Equal("我的自定义说明", Gestrel.Core.Localization.Loc.LocalizeDescription("我的自定义说明"));
    }

    [Fact]
    public void StrokeIt_importer_parses_bare_character_hotkeys_and_modifier_keystreams()
    {
        const string dingTalkCfg = """
            exec=DingTalk.exe
            Later {
               gesture = \ Up
               ALT + SHIFT + S = keys, hotkey  "[ALT_DOWN][SHIFT_DOWN]s[SHIFT_UP][ALT_UP]"
            }
            CopyAll {
               gesture = Down
               CtrlC = keys, keys "[CTRL_DOWN]a[CTRL_UP][CTRL_DOWN]c[CTRL_UP]"
            }
            """;

        var current = DefaultConfig.Create();
        var plan = StrokeItImporter.Preview(current, [new StrokeItSourceFile("Dingtalk.cfg", dingTalkCfg)]);

        Assert.Equal(2, plan.TotalConverted);
        var later = plan.Additions.Single(a => a.GestureName == "\\ Up");
        Assert.Equal("Dingtalk", later.ScopeDisplayName);
        Assert.Equal("DingTalk.exe", later.AppMatch?.Process);
        Assert.Equal("Later", later.ActionName);
        var laterKeys = Assert.IsType<KeysAction>(Assert.Single(later.Actions));
        Assert.Equal("Alt+Shift+S", laterKeys.Keys);

        var copyAll = plan.Additions.Single(a => a.GestureName == "Down");
        Assert.Equal(2, copyAll.Actions.Count);
        Assert.Equal("Ctrl+A", Assert.IsType<KeysAction>(copyAll.Actions[0]).Keys);
        Assert.Equal("Ctrl+C", Assert.IsType<KeysAction>(copyAll.Actions[1]).Keys);
    }
}
