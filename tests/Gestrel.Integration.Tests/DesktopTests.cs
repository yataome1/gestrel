using System.Runtime.InteropServices;
using Gestrel.Core.Config;
using Gestrel.Core.Input;
using Gestrel.Platform.Windows;
using Gestrel.Platform.Windows.Hooks;
using Gestrel.Platform.Windows.Native;
using Gestrel.Platform.Windows.Overlay;
using Gestrel.Platform.Windows.Tray;

namespace Gestrel.Integration.Tests;

/// <summary>Skips unless running on Windows with GESTREL_INTEGRATION=1 (needs a real desktop).</summary>
public sealed class DesktopFactAttribute : FactAttribute
{
    public DesktopFactAttribute()
    {
        if (!OperatingSystem.IsWindows() || Environment.GetEnvironmentVariable("GESTREL_INTEGRATION") != "1")
            Skip = "Requires an interactive Windows desktop (set GESTREL_INTEGRATION=1).";
    }
}

internal sealed class TestWindow() : NativeWindow("GestrelTestWindow", 0, 0x10CF0000 /* WS_OVERLAPPEDWINDOW|WS_VISIBLE */, 200, 200, 640, 480);

internal sealed class AllowAll : IInputEnvironment
{
    public TargetVerdict QueryTarget(int x, int y, out double dpiScale)
    {
        dpiScale = 1;
        return TargetVerdict.Allowed;
    }

    public bool TryResolveHotkey(KeyCombo combo, out int bindingId, out int generation)
    {
        bindingId = -1;
        generation = 0;
        return false;
    }
}

internal sealed class CollectingSink : IEngineSink
{
    public List<EngineEvent> Events { get; } = new();

    public bool Post(in EngineEvent e)
    {
        lock (Events) Events.Add(e);
        return true;
    }
}

public sealed unsafe class DesktopTests
{
    private static void Pump(int ms)
    {
        var end = Environment.TickCount64 + ms;
        while (Environment.TickCount64 < end)
        {
            SystemInput.PumpPending();
            Thread.Sleep(5);
        }
    }

    [DesktopFact]
    [Trait("Req", "FR-30")]
    public void Window_operations_act_on_a_real_window()
    {
        using var w = new TestWindow();
        var svc = new WindowService();
        Pump(100);
        Assert.True(svc.Apply(w.Handle, WindowOperation.Minimize));
        Pump(300);
        Assert.True(User32.IsIconic(w.Handle));
        Assert.True(svc.Apply(w.Handle, WindowOperation.Restore));
        Pump(300);
        Assert.False(User32.IsIconic(w.Handle));
        var info = WindowService.Describe(w.Handle)!;
        Assert.Equal("GestrelTestWindow", info.Identity.WindowClass);
        Assert.Equal(Environment.ProcessId, info.ProcessId);
    }

    [DesktopFact]
    [Trait("Req", "FR-06")]
    [Trait("Req", "FR-02")]
    [Trait("Req", "NFR-01")]
    public void Hook_ignores_our_own_injection_and_swallows_and_replays_foreign_test_clicks()
    {
        using var w = new TestWindow();
        var sink = new CollectingSink();
        var sm = new InputStateMachine(new AllowAll(), sink);
        using var hooks = new LowLevelHooks(sm);
        hooks.Start(keyboard: false);
        Pump(100);

        // Our own tagged click: must not start anything.
        User32.SetCursorPos(400, 400);
        new SendInputInjector().Click(MouseButton.Right);
        Pump(200);
        lock (sink.Events) Assert.Empty(sink.Events);

        // Untagged injected input counts as physical in test mode.
        hooks.AcceptForeignInjected = true;
        var inputs = stackalloc INPUT[2];
        inputs[0] = new INPUT { type = Win32.INPUT_MOUSE, u = new INPUTUNION { mi = new MOUSEINPUT { dwFlags = Win32.MOUSEEVENTF_RIGHTDOWN } } };
        inputs[1] = new INPUT { type = Win32.INPUT_MOUSE, u = new INPUTUNION { mi = new MOUSEINPUT { dwFlags = Win32.MOUSEEVENTF_RIGHTUP } } };
        User32.SendInput(2, inputs, sizeof(INPUT));
        Pump(200);
        lock (sink.Events)
        {
            Assert.Contains(sink.Events, e => e.Kind == EngineEventKind.Pressed);
            Assert.Contains(sink.Events, e => e.Kind == EngineEventKind.ReplayClick);
        }

        Assert.True(hooks.Latency.PercentileUpperBoundUs(0.99) <= 1000, hooks.Latency.Describe());
    }

    [DesktopFact]
    [Trait("Req", "FR-05")]
    public void Overlay_draws_across_all_monitors_and_releases_buffers()
    {
        var overlay = new OverlayRenderer();
        var monitors = Monitors.All();
        var first = monitors[0].Bounds;
        overlay.Begin(first.Left + 50, first.Top + 50);
        foreach (var m in monitors)
        {
            overlay.AddPoint(m.Bounds.Left + 60, m.Bounds.Top + 60);
            overlay.AddPoint(m.Bounds.Left + 300, m.Bounds.Top + 200);
        }

        overlay.ShowHint("Down-Right → Close window", true, first.Left + 300, first.Top + 200);
        overlay.Flush(force: true);
        Pump(100);
        overlay.End();
        overlay.Dispose();
    }

    [DesktopFact]
    [Trait("Req", "FR-42")]
    [Trait("Req", "FR-24")]
    public void Tray_icon_shows_all_three_states()
    {
        using var tray = new TrayHost();
        tray.Show(TrayState.Running, "Gestrel test");
        Pump(100);
        tray.SetState(TrayState.Paused, "paused");
        tray.SetState(TrayState.DisabledHere, "disabled");
        Pump(100);
    }
}
