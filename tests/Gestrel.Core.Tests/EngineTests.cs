using Gestrel.Core.Config;
using Gestrel.Core.Engine;
using Gestrel.Core.Input;
using Gestrel.Core.Localization;
using Gestrel.Core.Recognition;

namespace Gestrel.Core.Tests;

public class EngineTests
{
    private readonly FakeWindows _windows = new();
    private readonly FakeInjector _injector = new();
    private readonly FakeOverlay _overlay = new();
    private readonly FakeNotifier _notifier = new();
    private readonly FakeDispatcher _dispatcher = new();
    private readonly FakeKeys _keys = new();
    private readonly FakeClock _clock = new();

    private (GestureEngine Engine, InputStateMachine Sm, ListSink Sink) Create(GestrelConfig? c = null)
    {
        Loc.SetLanguage("en");
        var cfg = EngineConfig.From(c ?? DefaultConfig.Create());
        var engine = new GestureEngine(cfg, _windows, _injector, _overlay, _notifier, _dispatcher, _keys, _clock);
        var sink = new ListSink();
        var sm = new InputStateMachine(new FakeEnvironment(), sink, cfg.Input);
        return (engine, sm, sink);
    }

    private void Play(GestureEngine engine, InputStateMachine sm, ListSink sink, Script s)
    {
        foreach (var e in s.Events)
        {
            sm.Process(e);
            foreach (var ev in sink.Events) engine.Handle(ev);
            sink.Events.Clear();
            _clock.NowMs += 8;
        }
    }

    private static Script DownRight(int x, int y) =>
        new Script().Down(MouseButton.Right, x, y).Drag(x, y, x, y + 150, 15).Drag(x, y + 150, x + 150, y + 150, 15).Up(MouseButton.Right, x + 150, y + 150);

    [Fact]
    [Trait("Req", "FR-20")]
    public void Target_is_the_window_under_the_start_point_not_the_foreground()
    {
        var (engine, sm, sink) = Create();
        _windows.Foreground = FakeWindows.Window(9, "foreground.exe");
        _windows.At[(500, 300)] = FakeWindows.Window(42, "behind.exe");
        Play(engine, sm, sink, DownRight(500, 300));
        var (actions, ctx) = Assert.Single(_dispatcher.Dispatched);
        Assert.Equal((nint)42, ctx.Target!.Handle);
        Assert.Equal(WindowOperation.Close, Assert.IsType<WindowAction>(actions[0]).Op);
    }

    [Fact]
    [Trait("Req", "FR-21")]
    [Trait("Req", "FR-30")]
    public void Program_binding_is_used_inside_that_program()
    {
        var (engine, sm, sink) = Create();
        _windows.At[(500, 300)] = FakeWindows.Window(42, "chrome.exe");
        Play(engine, sm, sink, DownRight(500, 300));
        Assert.Equal("Ctrl+W", Assert.IsType<KeysAction>(Assert.Single(_dispatcher.Dispatched).Actions[0]).Keys);
    }

    [Fact]
    [Trait("Req", "FR-16")]
    public void Live_hint_matches_the_action_executed_on_release()
    {
        var c = DefaultConfig.Create();
        c.Settings.Hints.Enabled = true;
        var (engine, sm, sink) = Create(c);
        Play(engine, sm, sink, DownRight(500, 300));
        Assert.NotEmpty(_overlay.Hints);
        Assert.Equal(engine.LastEvaluation!.HintText, _overlay.Hints[^1]);
        Assert.Contains("Down-Right", _overlay.Hints[^1]);
        Assert.Contains("Close window", _overlay.Hints[^1]);
        Assert.Equal(1, _overlay.Begins);
        Assert.Equal(1, _overlay.Ends);
    }

    [Fact]
    [Trait("Req", "FR-16")]
    public void Hints_can_be_turned_off()
    {
        var c = DefaultConfig.Create();
        c.Settings.Hints.Enabled = false;
        var (engine, sm, sink) = Create(c);
        Play(engine, sm, sink, DownRight(500, 300));
        Assert.Empty(_overlay.Hints);
        Assert.Single(_dispatcher.Dispatched);
    }

    [Fact]
    [Trait("Req", "FR-05")]
    public void Trail_can_be_turned_off()
    {
        var c = DefaultConfig.Create();
        c.Settings.Trail.Enabled = false;
        var (engine, sm, sink) = Create(c);
        Play(engine, sm, sink, DownRight(500, 300));
        Assert.Equal(0, _overlay.Begins);
        Assert.Equal(0, _overlay.Points);
    }

    [Fact]
    [Trait("Req", "FR-11")]
    public void Unrecognized_stroke_runs_nothing_and_notifies_when_enabled()
    {
        var c = DefaultConfig.Create();
        c.Settings.Hints.Enabled = true;
        c.Settings.NotifyUnrecognized = true;
        var (engine, sm, sink) = Create(c);
        var s = new Script().Down(MouseButton.Right, 100, 100)
            .Drag(100, 100, 160, 180, 6).Drag(160, 180, 220, 90, 6).Drag(220, 90, 260, 200, 6).Drag(260, 200, 330, 110, 6).Drag(330, 110, 360, 190, 6)
            .Up(MouseButton.Right, 360, 190);
        Play(engine, sm, sink, s);
        Assert.Empty(_dispatcher.Dispatched);
        Assert.Single(_notifier.Unrecognizeds);
        Assert.Equal(Loc.T("Hint.Unrecognized"), _overlay.Hints[^1]);
    }

    [Fact]
    [Trait("Req", "FR-14")]
    public void Learning_mode_captures_normalized_stroke_and_candidates_without_running_actions()
    {
        var (engine, sm, sink) = Create();
        LearnStrokeMessage? captured = null;
        engine.LearningHandler = msg => captured = msg;

        Play(engine, sm, sink, DownRight(500, 300));

        Assert.Empty(_dispatcher.Dispatched);
        Assert.Empty(_notifier.Unrecognizeds);
        Assert.NotNull(captured);
        Assert.True(captured!.Accepted);
        Assert.Equal("Down-Right", captured.RecognizedName);
        Assert.Equal(3, captured.Candidates.Count);
        Assert.Equal("Down-Right", captured.Candidates[0].Name);
        Assert.All(captured.Stroke, v => Assert.InRange(v, 0.0, 100.0));
        // Round-trip over the AOT JSON serializer used on the named pipe
        var json = ConfigSerializer.SerializeLearnMessage(captured);
        var roundTrip = ConfigSerializer.DeserializeLearnMessage(json);
        Assert.NotNull(roundTrip);
        Assert.Equal("Down-Right", roundTrip!.RecognizedName);
        Assert.Equal(3, roundTrip.Candidates.Count);
    }

    [Fact]
    [Trait("Req", "FR-04")]
    public void Escape_is_polled_when_no_keyboard_hook_is_installed()
    {
        var (engine, sm, sink) = Create();
        var s = new Script().Down(MouseButton.Right, 500, 300).Drag(500, 300, 500, 450, 15);
        Play(engine, sm, sink, s);
        _keys.Down.Add(VirtualKeys.Escape);
        Play(engine, sm, sink, new Script { Time = 5000 }.Drag(500, 450, 650, 450, 15).Up(MouseButton.Right, 650, 450));
        Assert.Empty(_dispatcher.Dispatched);
        Assert.Empty(_injector.Log);
        Assert.Empty(_notifier.Unrecognizeds);
    }

    [Fact]
    [Trait("Req", "FR-02")]
    public void Click_is_replayed_through_the_injector()
    {
        var (engine, sm, sink) = Create();
        Play(engine, sm, sink, new Script().Down(MouseButton.Right, 10, 10).Up(MouseButton.Right, 10, 10));
        Assert.Equal(["click Right x1"], _injector.Log);
    }

    [Fact]
    public void Observe_only_mode_injects_and_executes_nothing()
    {
        var (engine, sm, sink) = Create();
        engine.ObserveOnly = true;
        Play(engine, sm, sink, new Script().Down(MouseButton.Right, 10, 10).Up(MouseButton.Right, 10, 10));
        Play(engine, sm, sink, DownRight(500, 300));
        Assert.Empty(_injector.Log);
        Assert.Empty(_dispatcher.Dispatched);
        Assert.Equal("Down-Right", engine.LastEvaluation!.Recognition.Name);
    }

    [Fact]
    [Trait("Req", "FR-26")]
    public void Elevated_window_notice_is_shown_once_per_program_not_per_click()
    {
        var (engine, _, _) = Create();
        for (var i = 0; i < 5; i++)
            engine.Handle(new EngineEvent(EngineEventKind.TargetBlocked, MouseButton.Right, 1, 1, 0, (int)TargetVerdict.Elevated));
        Assert.Single(_notifier.Messages);
    }

    [Fact]
    [Trait("Req", "FR-07")]
    public void Right_plus_left_rocker_dispatches_bound_action_without_drawing()
    {
        var cfg = DefaultConfig.Create();
        cfg.Global.Gestures.Clear();
        cfg.Global.Gestures.Add(new GestureBinding
        {
            Gesture = BuiltInGestures.RockerLeftName,
            Actions = [new KeysAction { Keys = "Alt+Left" }],
        });
        var (engine, sm, sink) = Create(cfg);
        Assert.True(sm.Settings.RockerLeftEnabled);

        Play(engine, sm, sink, new Script()
            .Down(MouseButton.Right, 500, 300)
            .Down(MouseButton.Left, 500, 300)
            .Up(MouseButton.Left, 500, 300)
            .Up(MouseButton.Right, 500, 300));

        var (actions, ctx) = Assert.Single(_dispatcher.Dispatched);
        Assert.Equal(BuiltInGestures.RockerLeftName, ctx.TriggerName);
        Assert.Equal("Alt+Left", Assert.IsType<KeysAction>(actions[0]).Keys);
        Assert.Empty(_injector.Log);
    }

    [Fact]
    [Trait("Req", "FR-07")]
    [Trait("Req", "FR-21")]
    public void Per_app_wheel_and_button_rockers_compute_scoped_masks_and_dispatch()
    {
        var cfg = DefaultConfig.Create();
        cfg.Global.Gestures.Clear();
        cfg.Apps.Clear();
        cfg.Apps.Add(new AppRule
        {
            Name = "Excel",
            Match = new AppMatch { Process = "EXCEL.EXE" },
            Gestures =
            [
                new GestureBinding
                {
                    Gesture = BuiltInGestures.RockerWheelUpName,
                    Actions = [new KeysAction { Keys = "Shift+WheelUp*5" }],
                },
                new GestureBinding
                {
                    Gesture = BuiltInGestures.RockerMiddleName,
                    Actions = [new KeysAction { Keys = "Ctrl+Home" }],
                },
            ],
        });

        var engineCfg = EngineConfig.From(cfg);
        Assert.Equal(RockerMask.WheelUp | RockerMask.Middle, engineCfg.Input.EnabledRockers);
        Assert.Equal(RockerMask.None, engineCfg.Rules.ActiveRockers(new Core.Rules.AppIdentity("chrome.exe", null, null, null)));
        Assert.Equal(RockerMask.WheelUp | RockerMask.Middle, engineCfg.Rules.ActiveRockers(new Core.Rules.AppIdentity("EXCEL.EXE", null, null, null)));

        _windows.At[(400, 250)] = FakeWindows.Window(77, "EXCEL.EXE");
        var (engine, sm, sink) = Create(cfg);
        Play(engine, sm, sink, new Script()
            .Down(MouseButton.Right, 400, 250)
            .Wheel(120, 400, 250)
            .Down(MouseButton.Middle, 400, 250)
            .Up(MouseButton.Middle, 400, 250)
            .Up(MouseButton.Right, 400, 250));

        Assert.Equal(2, _dispatcher.Dispatched.Count);
        Assert.Equal(BuiltInGestures.RockerWheelUpName, _dispatcher.Dispatched[0].Context.TriggerName);
        Assert.Equal("Shift+WheelUp*5", Assert.IsType<KeysAction>(_dispatcher.Dispatched[0].Actions[0]).Keys);
        Assert.Equal(BuiltInGestures.RockerMiddleName, _dispatcher.Dispatched[1].Context.TriggerName);
        Assert.Equal("Ctrl+Home", Assert.IsType<KeysAction>(_dispatcher.Dispatched[1].Actions[0]).Keys);
    }

    [Fact]
    [Trait("Req", "FR-43")]
    public void Every_string_exists_in_both_languages()
    {
        var missing = Strings.En.Keys.Except(Strings.ZhCn.Keys).Concat(Strings.ZhCn.Keys.Except(Strings.En.Keys)).ToList();
        Assert.Empty(missing);
        Loc.SetLanguage("zh-CN");

        Assert.Equal("未识别", Loc.T("Hint.Unrecognized"));
        Loc.SetLanguage("en");
        Assert.Equal("Not recognized", Loc.T("Hint.Unrecognized"));
    }

    [Fact]
    [Trait("Req", "FR-43")]
    public void SetLanguage_notifies_listeners_and_switches_strings()
    {
        Loc.SetLanguage("en");
        var notifications = 0;
        void OnChanged() => notifications++;
        Loc.Changed += OnChanged;
        try
        {
            Loc.SetLanguage("zh-CN");
            Assert.Equal("zh-CN", Loc.Language);
            Assert.Equal("Gestrel 设置", Loc.T("S.Title"));

            Loc.SetLanguage("en");
            Assert.Equal("en", Loc.Language);
            Assert.Equal("Gestrel Settings", Loc.T("S.Title"));
            Assert.Equal(2, notifications);
        }
        finally
        {
            Loc.Changed -= OnChanged;
        }
    }
}
