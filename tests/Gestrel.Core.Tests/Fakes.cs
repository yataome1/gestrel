using Gestrel.Core.Config;
using Gestrel.Core.Geometry;
using Gestrel.Core.Input;
using Gestrel.Core.Platform;
using Gestrel.Core.Rules;

namespace Gestrel.Core.Tests;

public sealed class FakeEnvironment : IInputEnvironment
{
    public TargetVerdict Verdict { get; set; } = TargetVerdict.Allowed;

    public double Scale { get; set; } = 1.0;

    public RuleSet? Rules { get; set; }

    public CompiledApp? ForegroundApp { get; set; }

    public bool Paused { get; set; }

    public TargetVerdict QueryTarget(int x, int y, out double dpiScale)
    {
        dpiScale = Scale;
        return Paused ? TargetVerdict.Paused : Verdict;
    }

    public bool TryResolveHotkey(KeyCombo combo, out int bindingId, out int generation)
    {
        bindingId = -1;
        generation = Rules?.Generation ?? 0;
        if (Paused || Rules is null) return false;
        return Rules.TryResolveHotkey(ForegroundApp, combo, out bindingId);
    }
}

public sealed class ListSink : IEngineSink
{
    public List<EngineEvent> Events { get; } = new();

    public bool Post(in EngineEvent e)
    {
        Events.Add(e);
        return true;
    }

    public IEnumerable<EngineEventKind> Kinds => Events.Select(e => e.Kind);
}

/// <summary>Builds event streams with a fake clock.</summary>
public sealed class Script
{
    public long Time { get; set; } = 1000;

    public List<RawInput> Events { get; } = new();

    public Script Down(MouseButton b, int x, int y, Modifiers m = Modifiers.None) { Events.Add(RawInput.Down(b, x, y, Time, m)); return this; }

    public Script Up(MouseButton b, int x, int y) { Events.Add(RawInput.Up(b, x, y, Time)); return this; }

    public Script Move(int x, int y) { Events.Add(RawInput.Move(x, y, Time)); return this; }

    public Script Wait(long ms) { Time += ms; return this; }

    public Script Key(bool down, int vk) { Events.Add(RawInput.Key(down, vk, Time)); return this; }

    public Script Tap(int vk) => Key(true, vk).Key(false, vk);

    /// <summary>Moves in small steps from (x0,y0) to (x1,y1), 8 ms apart.</summary>
    public Script Drag(int x0, int y0, int x1, int y1, int steps = 10)
    {
        for (var i = 1; i <= steps; i++)
        {
            Wait(8);
            Move(x0 + ((x1 - x0) * i / steps), y0 + ((y1 - y0) * i / steps));
        }

        return this;
    }
}

public sealed class FakeWindows : IWindowService
{
    public Dictionary<(int, int), WindowInfo> At { get; } = new();

    public WindowInfo? Default { get; set; } = Window(1, "notepad.exe");

    public WindowInfo? Foreground { get; set; }

    public List<(nint, WindowOperation)> Applied { get; } = new();

    public bool IsSelfElevated => false;

    public static WindowInfo Window(nint h, string process, string? cls = null, string? title = null) =>
        new(h, (int)h + 100, new AppIdentity(process, @"C:\x\" + process, cls, title), false);

    public WindowInfo? GetTopLevelWindowAt(int x, int y) => At.TryGetValue((x, y), out var w) ? w : Default;

    public WindowInfo? GetForegroundWindow() => Foreground ?? Default;

    public bool IsWindow(nint handle) => true;

    public bool Apply(nint handle, WindowOperation op)
    {
        Applied.Add((handle, op));
        return true;
    }

    public Point2 GetCursorPosition() => new(0, 0);
}

public sealed class FakeInjector : IInputInjector
{
    public List<string> Log { get; } = new();

    public void Click(MouseButton button, int count = 1) => Log.Add($"click {button} x{count}");

    public void ButtonDown(MouseButton button) => Log.Add($"down {button}");

    public void MoveTo(int x, int y) => Log.Add($"move {x},{y}");

    public void SendChords(IReadOnlyList<KeyCombo> chords) => Log.Add("keys " + string.Join(" ", chords));

    public void SendText(string text) => Log.Add("text " + text);

    public void KeyTap(int vk) => Log.Add($"tap {vk:X2}");

    public void Wheel(ScrollDirection direction, int notches) => Log.Add($"wheel {direction} {notches}");

    public void ReleaseWithMask(int vk) => Log.Add($"release {vk:X2}");
}

public sealed class FakeOverlay : IOverlay
{
    public List<string> Hints { get; } = new();

    public int Begins { get; private set; }

    public int Ends { get; private set; }

    public int Points { get; private set; }

    public void Begin(int x, int y) => Begins++;

    public void AddPoint(int x, int y) => Points++;

    public void ShowHint(string text, bool recognized, int x, int y) => Hints.Add(text);

    public void End() => Ends++;
}

public sealed class FakeNotifier : INotifier
{
    public List<IReadOnlyList<Point2>> Unrecognizeds { get; } = new();

    public List<string> Messages { get; } = new();

    public void Unrecognized(IReadOnlyList<Point2> stroke) => Unrecognizeds.Add(stroke);

    public void Info(string title, string message) => Messages.Add(title);

    public void Warning(string title, string message) => Messages.Add(title);
}

public sealed class FakeDispatcher : IActionDispatcher
{
    public List<(IReadOnlyList<ActionSpec> Actions, ActionContext Context)> Dispatched { get; } = new();

    public void Dispatch(IReadOnlyList<ActionSpec> actions, ActionContext context) => Dispatched.Add((actions, context));
}

public sealed class FakeKeys : IKeyState
{
    public HashSet<int> Down { get; } = new();

    public bool IsDown(int vk) => Down.Contains(vk);
}

public sealed class FakeClock : IClock
{
    public long NowMs { get; set; } = 10_000;
}
