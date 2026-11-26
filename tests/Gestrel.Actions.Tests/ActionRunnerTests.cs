using Gestrel.Core.Config;
using Gestrel.Core.Geometry;
using Gestrel.Core.Input;
using Gestrel.Core.Platform;
using Gestrel.Core.Tests;

namespace Gestrel.Actions.Tests;

public sealed class FakeShell : IShellLauncher
{
    public List<string> Opened { get; } = new();

    public void Open(string target, string? arguments, string? workingDirectory) => Opened.Add($"{target} {arguments}".Trim());
}

public sealed class ActionRunnerTests : IDisposable
{
    private readonly FakeWindows _windows = new();
    private readonly FakeInjector _input = new();
    private readonly FakeShell _shell = new();
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "gestrel-actions-" + Guid.NewGuid().ToString("N"));

    public ActionRunnerTests() => Directory.CreateDirectory(_dir);

    public void Dispose() => Directory.Delete(_dir, true);

    private ActionRunner Runner() => new(_windows, _input, _shell) { ActivationSettleMs = 0 };

    private ActionContext Ctx(WindowInfo? target = null) =>
        new(target ?? FakeWindows.Window(42, "target.exe", "Cls", "Title"), "Down-Right", new Point2(10, 20), new Point2(30, 40));

    [Fact]
    [Trait("Req", "FR-30")]
    public void Keys_action_activates_the_gesture_target_then_sends_chords()
    {
        _windows.Foreground = FakeWindows.Window(7, "other.exe");
        Runner().Run(new KeysAction { Keys = "Ctrl+K Ctrl+C" }, Ctx());
        Assert.Equal([((nint)42, WindowOperation.Activate)], _windows.Applied);
        Assert.Equal(["keys Ctrl+K Ctrl+C"], _input.Log);
    }

    [Theory]
    [Trait("Req", "FR-30")]
    [InlineData(WindowOperation.Minimize)]
    [InlineData(WindowOperation.Maximize)]
    [InlineData(WindowOperation.Close)]
    [InlineData(WindowOperation.MoveToNextMonitor)]
    public void Window_actions_act_on_the_target_window(WindowOperation op)
    {
        Runner().Run(new WindowAction { Op = op }, Ctx());
        Assert.Equal([((nint)42, op)], _windows.Applied);
    }

    [Fact]
    [Trait("Req", "FR-30")]
    public void Other_built_in_actions_reach_the_platform()
    {
        var r = Runner();
        var ctx = Ctx();
        _windows.Foreground = ctx.Target;
        r.Run(new TextAction { Text = "hi" }, ctx);
        r.Run(new ScrollAction { Direction = ScrollDirection.Up, Amount = 2 }, ctx);
        r.Run(new ClickAction { Button = MouseButton.Middle, At = ClickPosition.Start }, ctx);
        r.Run(new MediaAction { Key = MediaKey.VolumeUp }, ctx);
        r.Run(new RunAction { Target = "https://example.org" }, ctx);
        r.Run(new DelayAction { Ms = 1 }, ctx);
        Assert.Equal(["text hi", "wheel Up 2", "move 10,20", "click Middle x1", $"tap {VirtualKeys.VolumeUp:X2}"], _input.Log);
        Assert.Equal(["https://example.org"], _shell.Opened);
    }

    [Fact]
    [Trait("Req", "FR-30")]
    public void Mouse_and_wheel_key_chords_target_the_gesture_start_point()
    {
        var r = Runner();
        var ctx = Ctx();
        _windows.Foreground = FakeWindows.Window(99, "other.exe");

        r.Run(new KeysAction { Keys = "Ctrl+MouseLeft" }, ctx);
        r.Run(new KeysAction { Keys = "Shift+WheelDown*5" }, ctx);
        r.Run(new KeysAction { Keys = "WheelRight*3" }, ctx);

        Assert.Equal(
            [((nint)42, WindowOperation.Activate), ((nint)42, WindowOperation.Activate), ((nint)42, WindowOperation.Activate)],
            _windows.Applied);
        Assert.Equal(
            ["move 10,20", "keys Ctrl+MouseLeft", "move 10,20", "keys Shift+WheelDown*5", "move 10,20", "keys WheelRight*3"],
            _input.Log);
    }

    [Fact]
    [Trait("Req", "FR-30")]
    public void Scroll_action_with_modifiers_activates_moves_to_start_and_passes_modifiers()
    {
        var r = Runner();
        var ctx = Ctx();
        _windows.Foreground = FakeWindows.Window(99, "other.exe");

        r.Run(new ScrollAction { Direction = ScrollDirection.Down, Amount = 5, Modifiers = [BypassModifier.Shift] }, ctx);

        Assert.Equal([((nint)42, WindowOperation.Activate)], _windows.Applied);
        Assert.Equal(["move 10,20", "wheel Shift+Down 5"], _input.Log);
    }

    [Fact]
    [Trait("Req", "FR-31")]
    public void Sequence_runs_in_order_and_stops_at_the_first_failure()
    {
        var actions = new ActionSpec[]
        {
            new MediaAction { Key = MediaKey.Mute },
            new KeysAction { Keys = "Ctrl+Nope" },
            new MediaAction { Key = MediaKey.Next },
        };
        var failure = Runner().RunSequence(actions, Ctx());
        Assert.NotNull(failure);
        Assert.Equal([$"tap {VirtualKeys.VolumeMute:X2}"], _input.Log);
    }

    [Fact]
    [Trait("Req", "FR-31")]
    public void Window_action_without_target_fails_the_sequence()
    {
        var ctx = new ActionContext(null, "x", default, default);
        Assert.NotNull(Runner().RunSequence([new WindowAction { Op = WindowOperation.Close }], ctx));
    }

    [Fact]
    [Trait("Req", "FR-32")]
    public void External_command_receives_context_in_environment_variables()
    {
        var output = Path.Combine(_dir, "env.txt");
        var cmd = OperatingSystem.IsWindows()
            ? new CommandAction { Command = "cmd.exe", Arguments = $"/c set GESTREL_ > \"{output}\"", Wait = true, TimeoutMs = 10_000 }
            : new CommandAction { Command = "/bin/sh", Arguments = $"-c \"env | grep GESTREL_ > '{output}'\"", Wait = true, TimeoutMs = 10_000 };
        Runner().Run(cmd, Ctx());
        var text = File.ReadAllText(output);
        foreach (var expected in new[] { "GESTREL_HWND=42", "GESTREL_PID=142", "GESTREL_PROCESS=target.exe", "GESTREL_TITLE=Title",
                     "GESTREL_GESTURE=Down-Right", "GESTREL_START_X=10", "GESTREL_START_Y=20", "GESTREL_END_X=30", "GESTREL_END_Y=40", "GESTREL_SOURCE=gesture" })
            Assert.Contains(expected, text);
        Assert.Contains("GESTREL_EXE=", text);
    }

    [Fact]
    [Trait("Req", "FR-32")]
    public void External_command_is_killed_at_its_timeout()
    {
        var cmd = OperatingSystem.IsWindows()
            ? new CommandAction { Command = "powershell.exe", Arguments = "-NoProfile -Command Start-Sleep 30", Wait = true, TimeoutMs = 500 }
            : new CommandAction { Command = "/bin/sleep", Arguments = "30", Wait = true, TimeoutMs = 500 };
        var sw = System.Diagnostics.Stopwatch.StartNew();
        var ex = Assert.Throws<ActionFailedException>(() => Runner().Run(cmd, Ctx()));
        Assert.Contains("timed out", ex.Message);
        Assert.True(sw.ElapsedMilliseconds < 10_000);
    }

    [Fact]
    [Trait("Req", "FR-32")]
    public void Non_zero_exit_code_fails_a_waited_command()
    {
        var cmd = OperatingSystem.IsWindows()
            ? new CommandAction { Command = "cmd.exe", Arguments = "/c exit 3", Wait = true }
            : new CommandAction { Command = "/bin/sh", Arguments = "-c \"exit 3\"", Wait = true };
        Assert.Contains("code 3", Assert.Throws<ActionFailedException>(() => Runner().Run(cmd, Ctx())).Message);
    }

    [Fact]
    public void Dispatcher_runs_sequences_off_the_calling_thread()
    {
        var done = new ManualResetEventSlim();
        var failures = new List<string>();
        using var d = new ActionDispatcher(Runner(), (t, m) => { failures.Add(m); done.Set(); });
        d.Dispatch([new KeysAction { Keys = "Bad+Key" }], Ctx());
        Assert.True(done.Wait(5000));
        Assert.Single(failures);
    }
}
