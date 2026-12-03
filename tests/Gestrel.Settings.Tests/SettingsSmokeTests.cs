using System.IO;
using System.Windows;
using System.Windows.Controls;
using Gestrel.Core.Config;
using Gestrel.Core.Input;
using Gestrel.Core.Localization;
using Gestrel.Settings;

namespace Gestrel.Settings.Tests;

/// <summary>
/// Regression guard for "the tool crashes the moment I click something" (rc.8: AddBindingWindow ctor NRE).
/// Every window/control is constructed in add/edit/empty/rich scenarios and laid out; any exception fails the build.
/// </summary>
public sealed class SettingsSmokeTests
{
    private static readonly string[] Languages = ["en", "zh-CN"];

    private static GestrelConfig RichConfig()
    {
        var cfg = DefaultConfig.Create();
        DefaultConfig.EnsureBuiltInGestures(cfg);
        List<ActionSpec> all =
        [
            new KeysAction { Keys = "Ctrl+W" },
            new KeysAction { Keys = "Shift+WheelDown*3" },
            new WindowAction { Op = WindowOperation.Minimize },
            new RunAction { Target = "notepad.exe", Arguments = "a.txt" },
            new TextAction { Text = "hello" },
            new ScrollAction { Direction = ScrollDirection.Down, Amount = 3, Modifiers = [BypassModifier.Shift] },
            new ClickAction { Button = MouseButton.Left, Double = true },
            new MediaAction { Key = MediaKey.PlayPause },
            new DelayAction { Ms = 50 },
            new CommandAction { Command = "cmd.exe", Arguments = "/c echo hi" },
        ];
        var first = cfg.Gestures.Take(3).Select(g => g.Name).ToList();
        cfg.Global.Gestures.Clear();
        foreach (var n in first)
            cfg.Global.Gestures.Add(new GestureBinding { Gesture = n, Actions = all.Select(ActionRow.Clone).ToList() });
        cfg.Apps.Add(new AppRule
        {
            Name = "Excel",
            Match = new AppMatch { Process = "EXCEL.EXE", Title = "x" },
            InheritGlobal = false,
            Gestures = [new GestureBinding { Gesture = first[0], Actions = all.Select(ActionRow.Clone).ToList() }],
        });
        cfg.DisabledApps.Add(new DisabledAppRule { Target = MatchTarget.Process, Pattern = "game.exe" });
        return cfg;
    }

    private static string TempDir() =>
        Path.Combine(Path.GetTempPath(), "gestrel-smoke-" + Guid.NewGuid().ToString("N"));

    private static void Cycle(Action body)
    {
        foreach (var lang in Languages)
        {
            foreach (var theme in new[] { "light", "dark" })
            {
                WpfHost.Run(() =>
                {
                    Loc.SetLanguage(lang);
                    App.ApplyTheme(theme);
                    body();
                });
            }
        }
    }

    [Fact]
    public void MainWindow_opens_with_fresh_default_config_and_every_tab_lays_out()
    {
        Cycle(() =>
        {
            var dir = TempDir();
            var store = new ConfigStore(dir);
            var loaded = store.LoadOrCreate(); // exactly what a first run does
            var w = new MainWindow(store, loaded);
            WalkTabs(w);
            w.Close();
        });
    }

    [Fact]
    public void MainWindow_opens_with_rich_config()
    {
        Cycle(() =>
        {
            var store = new ConfigStore(TempDir());
            var w = new MainWindow(store, new ConfigLoadResult { Config = RichConfig() });
            WalkTabs(w);
            w.Close();
        });
    }

    private static void WalkTabs(Window w)
    {
        WpfHost.Layout(w);
        var tabs = (TabControl)w.FindName("Tabs");
        for (var i = 0; i < tabs.Items.Count; i++)
        {
            tabs.SelectedIndex = i;
            WpfHost.Layout(w);
        }

        // Exercise list selection handlers (rule list / filters) like a click would.
        if (w.FindName("RuleList") is ListBox rules)
        {
            for (var i = 0; i < rules.Items.Count; i++)
            {
                rules.SelectedIndex = i;
                WpfHost.Layout(w);
            }
        }

        if (w.FindName("GestureFilterBox") is ComboBox filter)
        {
            for (var i = 0; i < filter.Items.Count; i++)
            {
                filter.SelectedIndex = i;
                WpfHost.Layout(w);
            }
        }

        if (w.FindName("ThemeBox") is ComboBox theme)
        {
            for (var i = 0; i < theme.Items.Count; i++)
            {
                theme.SelectedIndex = i;
                WpfHost.Layout(w);
            }
        }
    }

    [Fact]
    public void AddBindingWindow_opens_in_add_and_edit_mode_and_filters_work()
    {
        Cycle(() =>
        {
            var cfg = RichConfig();
            var bound = cfg.Global.Gestures.Select(b => b.Gesture).ToHashSet(StringComparer.Ordinal);

            // "添加绑定…"
            Exercise(new AddBindingWindow(cfg.Gestures, bound));
            // "编辑"
            Exercise(new AddBindingWindow(cfg.Gestures, bound, cfg.Global.Gestures[0]));
            // Empty config (no gestures at all) must not crash either.
            Exercise(new AddBindingWindow(new List<GestureDefinition>(), new HashSet<string>()));
        });

        static void Exercise(AddBindingWindow dlg)
        {
            WpfHost.Layout(dlg, 900, 700);
            var category = (ComboBox)dlg.FindName("CategoryBox");
            for (var i = 0; i < category.Items.Count; i++)
            {
                category.SelectedIndex = i;
                WpfHost.Layout(dlg, 900, 700);
            }

            var search = (TextBox)dlg.FindName("SearchBox");
            search.Text = "zz-no-such-gesture";
            WpfHost.Layout(dlg, 900, 700);
            search.Text = "";
            var list = (ListBox)dlg.FindName("GesturePickerList");
            for (var i = 0; i < list.Items.Count; i++)
            {
                list.SelectedIndex = i;
                WpfHost.Layout(dlg, 900, 700);
            }

            dlg.Close();
        }
    }

    [Fact]
    public void ActionsEditor_loads_every_action_type_and_switches_types()
    {
        Cycle(() =>
        {
            var cfg = RichConfig();
            var editor = new ActionsEditor();
            var host = new Window { Content = editor, Width = 900, Height = 700 };
            editor.Load(cfg.Global.Gestures[0].Actions);
            WpfHost.Layout(host, 900, 700);

            editor.AddNewAction();
            var rowsField = typeof(ActionsEditor).GetField("_rows", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
            var rows = ((System.Collections.IEnumerable)rowsField.GetValue(editor)!).Cast<ActionRow>().ToList();
            foreach (var row in rows)
            {
                foreach (var type in ActionOptions.Instance.ActionTypes)
                {
                    row.Type = type.Value;
                    WpfHost.Layout(host, 900, 700);
                }
            }

            editor.Load(null);
            editor.Load(new List<ActionSpec>());
            WpfHost.Layout(host, 900, 700);
            host.Close();
        });
    }

    [Fact]
    public void KeyBuilderWindow_opens_for_assorted_initial_values()
    {
        Cycle(() =>
        {
            foreach (var keys in new[] { "", "Ctrl+W", "Ctrl+MouseLeft", "Shift+WheelDown*3", "Shift+WheelLeft", "Ctrl+Shift+T Enter", "!!bad!!" })
            {
                var dlg = new KeyBuilderWindow(keys);
                WpfHost.Layout(dlg, 800, 600);
                if (dlg.FindName("KeyChoiceBox") is ComboBox box)
                {
                    for (var i = 0; i < box.Items.Count; i++)
                    {
                        box.SelectedIndex = i;
                        WpfHost.Layout(dlg, 800, 600);
                    }
                }

                dlg.Close();
            }
        });
    }

    [Fact]
    public void Small_dialogs_open_in_add_and_edit_mode()
    {
        Cycle(() =>
        {
            var cfg = RichConfig();
            foreach (var rule in new AppRule?[] { null, cfg.Apps[0] })
            {
                var d = new AppMatchWindow(rule);
                WpfHost.Layout(d, 700, 600);
                d.Close();
            }

            var r = new RenameGestureWindow("My gesture", new HashSet<string> { "other" });
            WpfHost.Layout(r, 500, 300);
            r.Close();

            var exp = new ExportPatchWindow(cfg);
            WpfHost.Layout(exp, 560, 500);
            exp.Close();

            var patch = ConfigPatchTransfer.ExportPatch(cfg, [cfg.Apps[0].Name], includeGlobal: true);
            var plan = ConfigPatchTransfer.PreviewMerge(cfg, patch);
            var imp = new PatchImportWindow(plan);
            WpfHost.Layout(imp, 720, 560);
            imp.Close();
        });
    }

    [Fact]
    public void LearningWindow_opens_plain_and_with_initial_stroke()
    {
        Cycle(() =>
        {
            var cfg = RichConfig();
            var stroke = Enumerable.Range(0, 64).Select(i => (double)(i % 7) / 7).ToArray();
            foreach (var (s, target) in new (double[]?, string?)[] { (null, null), (stroke, null), (stroke, cfg.Gestures[0].Name) })
            {
                var d = new LearningWindow(cfg, false, _ => { }, s, target);
                WpfHost.Layout(d, 900, 700);
                d.Close();
            }
        });
    }

    [Fact]
    public void BindingList_orders_gestures_canonically_with_wheel_rockers_adjacent()
    {
        WpfHost.Run(() =>
        {
            Loc.SetLanguage("zh-CN");
            var cfg = DefaultConfig.Create();
            DefaultConfig.EnsureBuiltInGestures(cfg);
            cfg.Global.Gestures.Clear();
            cfg.Global.Gestures.AddRange(
            [
                new GestureBinding { Gesture = "Down", Actions = [new KeysAction { Keys = "Ctrl+W" }] },
                new GestureBinding { Gesture = "Right+WheelDown", Actions = [new KeysAction { Keys = "Shift+WheelDown*3" }] },
                new GestureBinding { Gesture = "Up", Actions = [new KeysAction { Keys = "F5" }] },
                new GestureBinding { Gesture = "Right+WheelUp", Actions = [new KeysAction { Keys = "Shift+WheelUp*3" }] },
            ]);

            var w = new MainWindow(new ConfigStore(TempDir()), new ConfigLoadResult { Config = cfg });
            WpfHost.Layout(w);
            var list = (ListBox)w.FindName("BindingList");
            var names = list.Items.Cast<BindingItem>().Select(i => i.GestureName).ToList();
            Assert.Equal(["Right+WheelUp", "Right+WheelDown", "Up", "Down"], names);
            w.Close();
        });
    }

    [Fact]
    public void TrailEnabled_and_independent_Autostart_Elevated_load_correctly()
    {
        WpfHost.Run(() =>
        {
            var cfg = DefaultConfig.Create();
            cfg.Settings.Trail.Enabled = false;
            cfg.Settings.StartWithWindows = false;
            cfg.Settings.StartElevated = true;

            var w = new MainWindow(new ConfigStore(TempDir()), new ConfigLoadResult { Config = cfg });
            WpfHost.Layout(w);

            var sub = (FrameworkElement)w.FindName("TrailSubRows");
            Assert.False(sub.IsEnabled);
            Assert.True(sub.Opacity < 0.6);

            var auto = (CheckBox)w.FindName("Autostart");
            var elev = (CheckBox)w.FindName("Elevated");
            Assert.False(auto.IsChecked == true);
            Assert.True(elev.IsChecked == true);
            w.Close();
        });
    }

    [Fact]
    public void ColorSchemes_switch_live_and_sync_icons()
    {
        WpfHost.Run(() =>
        {
            Loc.SetLanguage("zh-CN");
            var cfg = DefaultConfig.Create();
            var w = new MainWindow(new ConfigStore(TempDir()), new ConfigLoadResult { Config = cfg });
            WpfHost.Layout(w);

            foreach (var mode in new[] { "light", "dark" })
            {
                foreach (var scheme in new[] { "blue", "teal", "terra" })
                {
                    App.ApplyTheme(mode, scheme);
                    Assert.Equal(scheme, App.CurrentColorScheme);
                    Assert.NotNull(KestrelIcon.CreateVectorImage(scheme));
                    Assert.NotNull(KestrelIcon.CreateWindowIcon(scheme));
                    WpfHost.Layout(w);
                }
            }

            App.ApplyTheme("light", "blue");
            w.Close();
        });
    }

    [Fact]
    public void StrokeItImportWindow_opens_with_conflicts_and_switches_modes()
    {
        Cycle(() =>
        {
            const string cfgText = """
                Close Tab {
                   gesture = Down-Right
                   Ctrl+F4 = keys, hotkey "[CTRL_DOWN][F4][CTRL_UP]"
                }
                Run App {
                   gesture = M
                   Run App = exec, run "C:\\Windows\\notepad.exe" "" "" ""
                }
                """;
            var current = DefaultConfig.Create();
            var plan = StrokeItImporter.Preview(current, [new StrokeItSourceFile("Default.cfg", cfgText)]);
            var dlg = new StrokeItImportWindow(plan);
            WpfHost.Layout(dlg, 720, 560);

            ((RadioButton)dlg.FindName("ModeOverwriteAll")).IsChecked = true;
            WpfHost.Layout(dlg, 720, 560);
            ((RadioButton)dlg.FindName("ModeSkipAll")).IsChecked = true;
            WpfHost.Layout(dlg, 720, 560);
            ((RadioButton)dlg.FindName("ModeChooseEach")).IsChecked = true;
            WpfHost.Layout(dlg, 720, 560);
            dlg.Close();
        });
    }
}
