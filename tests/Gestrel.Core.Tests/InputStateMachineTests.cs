using Gestrel.Core.Input;
using static Gestrel.Core.Input.EngineEventKind;
using static Gestrel.Core.Input.HookDecision;

namespace Gestrel.Core.Tests;

[Collection("Perf")]
public class InputStateMachineTests
{
    private readonly FakeEnvironment _env = new();
    private readonly ListSink _sink = new();

    private InputStateMachine Create(InputSettings? s = null) => new(_env, _sink, s);

    private static List<HookDecision> Run(InputStateMachine sm, Script s) => s.Events.Select(e => sm.Process(e)).ToList();

    [Fact]
    [Trait("Req", "FR-01")]
    public void Movement_beyond_threshold_starts_a_gesture_and_moves_pass_through()
    {
        var sm = Create();
        var s = new Script().Down(MouseButton.Right, 100, 100).Wait(10).Move(105, 105).Wait(10).Move(100, 150).Wait(10).Move(100, 200).Up(MouseButton.Right, 100, 200);
        var d = Run(sm, s);
        Assert.Equal([Swallow, Pass, Pass, Pass, Swallow], d);
        Assert.Equal([Pressed, GestureStarted, Point, Point, GestureEnded], _sink.Kinds.ToList());
        Assert.Equal(100, _sink.Events[1].X); // gesture starts at the press point
    }

    [Fact]
    [Trait("Req", "FR-01")]
    public void Threshold_is_12_dip_scaled_by_monitor_dpi()
    {
        _env.Scale = 2.0; // 200%: 12 DIP = 24 px
        var sm = Create();
        Run(sm, new Script().Down(MouseButton.Right, 0, 0).Wait(5).Move(20, 0));
        Assert.Equal(InputStateMachine.MouseState.Pressed, sm.State);
        Run(sm, new Script().Wait(10).Move(25, 0));
        Assert.Equal(InputStateMachine.MouseState.Drawing, sm.State);
    }

    [Theory]
    [Trait("Req", "FR-01")]
    [InlineData(MouseButton.Middle)]
    [InlineData(MouseButton.X1)]
    [InlineData(MouseButton.X2)]
    public void Trigger_button_is_configurable_and_takes_effect_immediately(MouseButton trigger)
    {
        var sm = Create();
        Assert.Equal(Pass, sm.Process(RawInput.Down(trigger, 0, 0, 1)));
        sm.Process(RawInput.Up(trigger, 0, 0, 2));
        sm.Settings = sm.Settings with { TriggerButton = trigger };
        Assert.Equal(Swallow, sm.Process(RawInput.Down(trigger, 0, 0, 3)));
    }

    [Theory]
    [Trait("Req", "FR-01")]
    [InlineData(Modifiers.Ctrl)]
    [InlineData(Modifiers.Alt)]
    [InlineData(Modifiers.Shift)]
    public void Holding_bypass_key_temporarily_disables_gestures(Modifiers bypass)
    {
        var sm = Create(InputSettings.Default with { BypassModifier = bypass });
        // Holding the bypass key passes everything straight through.
        Assert.Equal(Pass, sm.Process(RawInput.Down(MouseButton.Right, 0, 0, 1, bypass)));
        Assert.Equal(Pass, sm.Process(RawInput.Move(100, 100, 2)));
        Assert.Equal(Pass, sm.Process(RawInput.Up(MouseButton.Right, 100, 100, 3)));
        Assert.Empty(_sink.Events);

        // Without the bypass key (or with a different modifier), gestures work normally.
        Assert.Equal(Swallow, sm.Process(RawInput.Down(MouseButton.Right, 0, 0, 4, Modifiers.None)));
    }

    [Fact]
    [Trait("Req", "FR-02")]
    public void A_plain_click_is_swallowed_then_replayed_once()
    {
        var sm = Create();
        var d = Run(sm, new Script().Down(MouseButton.Right, 10, 10).Wait(80).Move(12, 11).Up(MouseButton.Right, 12, 11));
        Assert.Equal([Swallow, Pass, Swallow], d);
        Assert.Equal([Pressed, ReplayClick], _sink.Kinds.ToList());
        Assert.Equal(MouseButton.Right, _sink.Events[1].Button);
    }

    [Fact]
    [Trait("Req", "FR-02")]
    public void One_thousand_clicks_produce_exactly_one_thousand_replays()
    {
        var sm = Create();
        var s = new Script();
        for (var i = 0; i < 1000; i++) s.Down(MouseButton.Right, i, i).Wait(30).Up(MouseButton.Right, i, i).Wait(50);
        Run(sm, s);
        Assert.Equal(1000, _sink.Events.Count(e => e.Kind == ReplayClick));
        Assert.Equal(1000, _sink.Events.Count(e => e.Kind == Pressed));
        Assert.Equal(2000, _sink.Events.Count);
        Assert.Equal(InputStateMachine.MouseState.Idle, sm.State);
    }

    [Fact]
    [Trait("Req", "FR-02")]
    public void Injected_replay_events_are_not_reprocessed()
    {
        var sm = Create();
        Run(sm, new Script().Down(MouseButton.Right, 0, 0).Up(MouseButton.Right, 0, 0));
        // The replayed click comes back through the hook tagged as ours.
        Assert.Equal(Pass, sm.Process(RawInput.Down(MouseButton.Right, 0, 0, 2000, o: EventOrigin.InjectedBySelf)));
        Assert.Equal(Pass, sm.Process(RawInput.Up(MouseButton.Right, 0, 0, 2001, EventOrigin.InjectedBySelf)));
        Assert.Equal(2, _sink.Events.Count);
    }

    [Fact]
    [Trait("Req", "FR-03")]
    public void Hold_still_then_move_is_a_native_drag()
    {
        var sm = Create();
        var d = Run(sm, new Script().Down(MouseButton.Right, 0, 0).Wait(600).Move(40, 0).Wait(10).Move(80, 0).Up(MouseButton.Right, 80, 0));
        Assert.Equal([Swallow, Pass, Pass, Pass], d);
        Assert.Equal([Pressed, ReplayDown], _sink.Kinds.ToList());
        Assert.Equal(InputStateMachine.MouseState.Idle, sm.State);
    }

    [Fact]
    [Trait("Req", "FR-03")]
    public void Hold_timeout_is_configurable()
    {
        var sm = Create(InputSettings.Default with { HoldTimeoutMs = 1500 });
        Run(sm, new Script().Down(MouseButton.Right, 0, 0).Wait(600).Move(40, 0));
        Assert.Equal(InputStateMachine.MouseState.Drawing, sm.State);
    }

    [Fact]
    [Trait("Req", "FR-04")]
    [Trait("Req", "NFR-03")]
    public void Another_button_cancels_and_both_its_press_and_release_are_swallowed()
    {
        var sm = Create();
        var s = new Script().Down(MouseButton.Right, 0, 0).Drag(0, 0, 100, 0).Down(MouseButton.Left, 100, 0).Up(MouseButton.Left, 100, 0).Up(MouseButton.Right, 100, 0);
        var d = Run(sm, s);
        Assert.Equal([Swallow, Swallow, Swallow], d.TakeLast(3).ToList());
        Assert.Contains(GestureCancelled, _sink.Kinds);
        Assert.DoesNotContain(GestureEnded, _sink.Kinds);
        Assert.DoesNotContain(ReplayClick, _sink.Kinds);
        Assert.Equal(InputStateMachine.MouseState.Idle, sm.State);
        // Next left click is untouched.
        Assert.Equal(Pass, sm.Process(RawInput.Down(MouseButton.Left, 0, 0, 9999)));
        Assert.Equal(Pass, sm.Process(RawInput.Up(MouseButton.Left, 0, 0, 9999)));
    }

    [Fact]
    [Trait("Req", "FR-06")]
    public void Touch_pen_and_foreign_injected_events_never_trigger()
    {
        var sm = Create();
        foreach (var origin in new[] { EventOrigin.TouchOrPen, EventOrigin.InjectedByOther, EventOrigin.InjectedBySelf })
        {
            Assert.Equal(Pass, sm.Process(RawInput.Down(MouseButton.Right, 0, 0, 1, o: origin)));
            Assert.Equal(Pass, sm.Process(RawInput.Move(100, 100, 2, origin)));
            Assert.Equal(Pass, sm.Process(RawInput.Up(MouseButton.Right, 100, 100, 3, origin)));
        }

        Assert.Empty(_sink.Events);
    }

    [Theory]
    [Trait("Req", "FR-23")]
    [Trait("Req", "FR-24")]
    [Trait("Req", "FR-25")]
    [InlineData(TargetVerdict.Disabled)]
    [InlineData(TargetVerdict.Paused)]
    [InlineData(TargetVerdict.Fullscreen)]
    public void Disabled_paused_or_fullscreen_targets_behave_as_if_not_installed(TargetVerdict verdict)
    {
        _env.Verdict = verdict;
        var sm = Create();
        var d = Run(sm, new Script().Down(MouseButton.Right, 0, 0).Drag(0, 0, 0, 100).Up(MouseButton.Right, 0, 100));
        Assert.All(d, x => Assert.Equal(Pass, x));
        Assert.Empty(_sink.Events);
    }

    [Fact]
    [Trait("Req", "FR-26")]
    public void Elevated_target_passes_through_and_reports_it()
    {
        _env.Verdict = TargetVerdict.Elevated;
        var sm = Create();
        var d = Run(sm, new Script().Down(MouseButton.Right, 0, 0).Up(MouseButton.Right, 0, 0));
        Assert.All(d, x => Assert.Equal(Pass, x));
        Assert.Equal([TargetBlocked], _sink.Kinds.ToList());
    }

    [Fact]
    public void Chord_with_another_button_while_pressed_replays_both_in_order()
    {
        var sm = Create();
        var d = Run(sm, new Script().Down(MouseButton.Right, 0, 0).Down(MouseButton.Left, 0, 0).Up(MouseButton.Left, 0, 0).Up(MouseButton.Right, 0, 0));
        Assert.Equal([Swallow, Swallow, Pass, Pass], d);
        Assert.Equal([Pressed, ReplayDown, ReplayDown], _sink.Kinds.ToList());
        Assert.Equal(MouseButton.Right, _sink.Events[1].Button);
        Assert.Equal(MouseButton.Left, _sink.Events[2].Button);
    }

    [Theory]
    [Trait("Req", "FR-07")]
    [InlineData(MouseButton.Left, RockerMask.Left, RockerKind.Left)]
    [InlineData(MouseButton.Middle, RockerMask.Middle, RockerKind.Middle)]
    [InlineData(MouseButton.X1, RockerMask.X1, RockerKind.X1)]
    [InlineData(MouseButton.X2, RockerMask.X2, RockerKind.X2)]
    public void Right_hold_plus_any_secondary_button_triggers_matching_rocker(MouseButton secondary, RockerMask mask, RockerKind expectedKind)
    {
        var sm = Create(InputSettings.Default with { EnabledRockers = mask });
        var s = new Script()
            .Down(MouseButton.Right, 100, 100)
            .Down(secondary, 100, 100)
            .Up(secondary, 100, 100)
            .Down(secondary, 100, 100)
            .Up(secondary, 100, 100)
            .Up(MouseButton.Right, 100, 100);
        var d = Run(sm, s);

        Assert.All(d, x => Assert.Equal(Swallow, x));
        Assert.Equal([Pressed, RockerTriggered, RockerTriggered], _sink.Kinds.ToList());
        Assert.Equal((int)expectedKind, _sink.Events[1].Data);
        Assert.Equal((int)expectedKind, _sink.Events[2].Data);
        Assert.Equal(InputStateMachine.MouseState.Idle, sm.State);
    }

    [Fact]
    [Trait("Req", "FR-07")]
    public void Rocker_swallows_secondary_release_even_when_right_is_released_first()
    {
        var sm = Create(InputSettings.Default with { RockerLeftEnabled = true });
        var s = new Script()
            .Down(MouseButton.Right, 100, 100)
            .Down(MouseButton.Left, 100, 100)
            .Up(MouseButton.Right, 100, 100)
            .Up(MouseButton.Left, 100, 100);
        var d = Run(sm, s);

        Assert.All(d, x => Assert.Equal(Swallow, x));
        Assert.Equal([Pressed, RockerTriggered], _sink.Kinds.ToList());
        Assert.Equal(InputStateMachine.MouseState.Idle, sm.State);
    }

    [Fact]
    [Trait("Req", "FR-07")]
    public void Right_hold_plus_wheel_accumulates_smooth_scroll_and_passes_through_when_unbound_on_target_window()
    {
        var sm = Create(InputSettings.Default with { EnabledRockers = RockerMask.WheelUp | RockerMask.WheelDown });

        // High-res smooth wheel: 60 + 60 = 120 -> 1 WheelUp; reversal to -120 -> 1 WheelDown.
        var s = new Script()
            .Down(MouseButton.Right, 200, 200)
            .Wheel(60, 200, 200)
            .Wheel(60, 200, 200)
            .Wheel(40, 200, 200)
            .Wheel(-120, 200, 200)
            .Up(MouseButton.Right, 200, 200);
        var d = Run(sm, s);

        Assert.All(d, x => Assert.Equal(Swallow, x));
        Assert.Equal([Pressed, RockerTriggered, RockerTriggered], _sink.Kinds.ToList());
        Assert.Equal((int)RockerKind.WheelUp, _sink.Events[1].Data);
        Assert.Equal((int)RockerKind.WheelDown, _sink.Events[2].Data);
        Assert.Equal(InputStateMachine.MouseState.Idle, sm.State);

        // On a window where Right+WheelUp is NOT bound, wheel passes straight through without swallowing.
        _sink.Events.Clear();
        _env.TargetRockers = RockerMask.None;
        var d2 = Run(sm, new Script()
            .Down(MouseButton.Right, 200, 200)
            .Wheel(120, 200, 200)
            .Up(MouseButton.Right, 200, 200));

        Assert.Equal([Swallow, Pass, Swallow], d2);
        Assert.Equal([Pressed, ReplayClick], _sink.Kinds.ToList());
    }

    [Fact]
    [Trait("Req", "NFR-02")]
    public void Watchdog_reset_drops_a_stuck_gesture()
    {
        var sm = Create();
        Run(sm, new Script().Down(MouseButton.Right, 0, 0).Drag(0, 0, 0, 100));
        sm.RequestReset();
        sm.Process(RawInput.Move(0, 101, 5000));
        Assert.Equal(InputStateMachine.MouseState.Idle, sm.State);
        Assert.Equal(GestureCancelled, _sink.Events[^1].Kind);
    }

    [Fact]
    [Trait("Req", "NFR-01")]
    public void Processing_events_allocates_nothing()
    {
        var sink = new RingBufferSink(1 << 16);
        var sm = new InputStateMachine(_env, sink, InputSettings.Default with { EnabledRockers = RockerMask.Left | RockerMask.WheelUp });
        var s = new Script();
        for (var i = 0; i < 200; i++)
        {
            s.Down(MouseButton.Right, 0, 0).Drag(0, 0, 0, 100, 20).Up(MouseButton.Right, 0, 100);
            s.Down(MouseButton.Right, 0, 0).Up(MouseButton.Right, 0, 0);
            s.Down(MouseButton.Right, 0, 0).Wheel(120, 0, 0).Down(MouseButton.Left, 0, 0).Up(MouseButton.Left, 0, 0).Up(MouseButton.Right, 0, 0);
        }

        var events = s.Events.ToArray();
        // Warm up past Dynamic PGO / tiered-JIT promotion and let background Tier-1 re-JIT finish.
        for (var round = 0; round < 5; round++)
        {
            foreach (var e in events) sm.Process(e);
            while (sink.Queue.TryDequeue(out _)) { }
        }

        Thread.Sleep(50);
        for (var round = 0; round < 2; round++)
        {
            foreach (var e in events) sm.Process(e);
            while (sink.Queue.TryDequeue(out _)) { }
        }

        // Measure multiple full passes and take the minimum: any real allocation inside Process()
        // occurs on every pass, whereas a one-off runtime PGO buffer only affects a single pass.
        var best = long.MaxValue;
        for (var round = 0; round < 5; round++)
        {
            var before = GC.GetAllocatedBytesForCurrentThread();
            foreach (var e in events) sm.Process(e);
            var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
            while (sink.Queue.TryDequeue(out _)) { }
            best = Math.Min(best, allocated);
            if (best == 0) break;
        }

        Assert.Equal(0L, best);
    }
}
