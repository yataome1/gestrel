using System.Globalization;
using System.Text.Json;
using Gestrel.Core.Config;
using Gestrel.Core.Engine;
using Gestrel.Core.Geometry;
using Gestrel.Core.Input;
using Gestrel.Core.Platform;
using Gestrel.Core.Rules;

namespace Gestrel.Replay;

internal static class Commands
{
    public static int Validate(string[] args)
    {
        if (args.Length < 1) return Fail("validate <config.json>");
        var r = ConfigSerializer.Parse(File.ReadAllText(args[0]));
        foreach (var i in r.Issues) Console.WriteLine($"{(i.IsError ? "error" : "warning")}: {i}");
        if (r.Migrated) Console.WriteLine($"note: migrated from version {r.SourceVersion}");
        Console.WriteLine(r.Success ? "OK" : "INVALID");
        return r.Success ? 0 : 1;
    }

    public static int ExportBuiltIns(string[] args)
    {
        if (args.Length < 1) return Fail("export-builtins <file.json>");
        var c = DefaultConfig.Create();
        var lib = new GestrelConfig { Gestures = c.Gestures };
        File.WriteAllText(args[0], ConfigSerializer.Serialize(lib));
        Console.WriteLine($"{lib.Gestures.Count} gestures written to {args[0]}");
        return 0;
    }

    /// <summary>
    /// Event stream format (one JSON object per line, '#' lines ignored):
    /// {"t":1000,"k":"down","b":"right","x":10,"y":20,"m":["ctrl"],"o":"physical","expect":"swallow"}
    /// k: move|down|up|wheel|keydown|keyup; vk for keys; o: physical|self|other|touch.
    /// </summary>
    public static int Replay(string[] args)
    {
        if (args.Length < 1) return Fail("replay <events.jsonl> [--config <file>]");
        var config = Option(args, "--config") is { } cfgPath ? ConfigSerializer.Parse(File.ReadAllText(cfgPath)).Config! : DefaultConfig.Create();
        var ec = EngineConfig.From(config);
        var env = new ReplayEnvironment(ec.Rules);
        var sink = new ListSink();
        var sm = new InputStateMachine(env, sink, ec.Input);
        var log = new ReplayPlatform();
        var engine = new GestureEngine(ec, log, log, log, log, log, log, log);

        var failures = 0;
        var lineNo = 0;
        foreach (var raw in File.ReadLines(args[0]))
        {
            lineNo++;
            var line = raw.Trim();
            if (line.Length == 0 || line.StartsWith('#')) continue;
            using var doc = JsonDocument.Parse(line);
            var o = doc.RootElement;
            var e = Parse(o);
            log.Now = e.Time;
            var decision = sm.Process(e);
            var expect = o.TryGetProperty("expect", out var ex) ? ex.GetString() : null;
            var ok = expect is null || string.Equals(expect, decision.ToString(), StringComparison.OrdinalIgnoreCase);
            if (!ok) failures++;
            var posted = string.Join(", ", sink.Events.Select(x => x.Kind.ToString()));
            Console.WriteLine($"{lineNo,4}  {e.Kind,-9} {Describe(e),-22} → {decision,-7}{(posted.Length > 0 ? "  [" + posted + "]" : "")}{(ok ? "" : $"   ✗ expected {expect}")}");
            foreach (var pe in sink.Events) engine.Handle(pe);
            sink.Events.Clear();
            foreach (var l in log.Drain()) Console.WriteLine("            " + l);
        }

        Console.WriteLine(failures == 0 ? "replay OK" : $"replay FAILED: {failures} mismatching decision(s)");
        return failures == 0 ? 0 : 1;
    }

    private static RawInput Parse(JsonElement o)
    {
        var t = o.GetProperty("t").GetInt64();
        var kind = o.GetProperty("k").GetString() switch
        {
            "move" => RawKind.MouseMove,
            "down" => RawKind.MouseDown,
            "up" => RawKind.MouseUp,
            "wheel" => RawKind.Wheel,
            "keydown" => RawKind.KeyDown,
            "keyup" => RawKind.KeyUp,
            var k => throw new FormatException("unknown kind " + k),
        };
        var button = o.TryGetProperty("b", out var b) ? Enum.Parse<MouseButton>(b.GetString()!, true) : MouseButton.None;
        var x = o.TryGetProperty("x", out var xe) ? xe.GetInt32() : 0;
        var y = o.TryGetProperty("y", out var ye) ? ye.GetInt32() : 0;
        var vk = 0;
        if (o.TryGetProperty("vk", out var v)) vk = v.ValueKind == JsonValueKind.Number ? v.GetInt32() : VirtualKeys.TryParse(v.GetString()!, out var p) ? p : 0;
        var mods = Modifiers.None;
        if (o.TryGetProperty("m", out var m))
            foreach (var mm in m.EnumerateArray()) mods |= Enum.Parse<Modifiers>(mm.GetString()!, true);
        var origin = (o.TryGetProperty("o", out var oo) ? oo.GetString() : "physical") switch
        {
            "self" => EventOrigin.InjectedBySelf,
            "other" => EventOrigin.InjectedByOther,
            "touch" => EventOrigin.TouchOrPen,
            _ => EventOrigin.Physical,
        };
        return new RawInput(kind, button, x, y, vk, t, origin, mods);
    }

    private static string Describe(RawInput e) => e.Kind switch
    {
        RawKind.KeyDown or RawKind.KeyUp => VirtualKeys.NameOf(e.VirtualKey),
        RawKind.MouseMove => $"{e.X},{e.Y}",
        _ => $"{e.Button} {e.X},{e.Y}",
    };

    internal static string? Option(string[] args, string name)
    {
        var i = Array.IndexOf(args, name);
        return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
    }

    internal static double DoubleOption(string[] args, string name, double fallback) =>
        Option(args, name) is { } s ? double.Parse(s, CultureInfo.InvariantCulture) : fallback;

    internal static int Fail(string usage)
    {
        Console.Error.WriteLine("usage: gestrel-replay " + usage);
        return 2;
    }
}

internal sealed class ListSink : IEngineSink
{
    public List<EngineEvent> Events { get; } = new();

    public bool Post(in EngineEvent e)
    {
        Events.Add(e);
        return true;
    }
}

internal sealed class ReplayEnvironment(RuleSet rules) : IInputEnvironment
{
    public TargetVerdict QueryTarget(int x, int y, out double dpiScale)
    {
        dpiScale = 1;
        return TargetVerdict.Allowed;
    }

    public bool TryResolveHotkey(KeyCombo combo, out int bindingId, out int generation)
    {
        generation = rules.Generation;
        return rules.TryResolveHotkey(null, combo, out bindingId);
    }
}

/// <summary>Records what the engine would do instead of doing it.</summary>
internal sealed class ReplayPlatform : IWindowService, IInputInjector, IOverlay, INotifier, IActionDispatcher, IKeyState, IClock
{
    private readonly List<string> _log = new();

    public long Now { get; set; }

    public long NowMs => Now;

    public bool IsSelfElevated => false;

    public IEnumerable<string> Drain()
    {
        var copy = _log.ToList();
        _log.Clear();
        return copy;
    }

    public WindowInfo? GetTopLevelWindowAt(int x, int y) => new(1, 1, new AppIdentity("replay.exe", null, null, null), false);

    public WindowInfo? GetForegroundWindow() => GetTopLevelWindowAt(0, 0);

    public bool IsWindow(nint handle) => true;

    public bool Apply(nint handle, WindowOperation op) => true;

    public Point2 GetCursorPosition() => default;

    public void Click(MouseButton button, int count = 1) => _log.Add($"inject click {button}");

    public void ButtonDown(MouseButton button) => _log.Add($"inject down {button}");

    public void MoveTo(int x, int y) => _log.Add($"inject move {x},{y}");

    public void SendChords(IReadOnlyList<KeyCombo> chords) => _log.Add("inject keys");

    public void SendText(string text) => _log.Add("inject text");

    public void KeyTap(int vk) => _log.Add("inject tap");

    public void Wheel(ScrollDirection direction, int notches) => _log.Add("inject wheel");

    public void ReleaseWithMask(int vk) => _log.Add($"inject masked release {VirtualKeys.NameOf(vk)}");

    public void Begin(int x, int y)
    {
    }

    public void AddPoint(int x, int y)
    {
    }

    public void ShowHint(string text, bool recognized, int x, int y)
    {
    }

    public void End()
    {
    }

    public void Unrecognized(IReadOnlyList<Point2> stroke) => _log.Add("gesture not recognized");

    public void Info(string title, string message) => _log.Add("notice: " + title);

    public void Warning(string title, string message) => _log.Add("warning: " + title);

    public void Dispatch(IReadOnlyList<ActionSpec> actions, ActionContext context) =>
        _log.Add($"run '{context.TriggerName}': {string.Join(" ; ", actions.Select(a => a.TypeName))}");

    public bool IsDown(int vk) => false;
}
