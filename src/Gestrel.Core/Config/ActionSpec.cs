using System.Text.Json.Serialization;

namespace Gestrel.Core.Config;

/// <summary>A configured action (FR-30..32). Discriminated by "type" in JSON.</summary>
[JsonPolymorphic(TypeDiscriminatorPropertyName = "type", UnknownDerivedTypeHandling = JsonUnknownDerivedTypeHandling.FailSerialization)]
[JsonDerivedType(typeof(KeysAction), "keys")]
[JsonDerivedType(typeof(WindowAction), "window")]
[JsonDerivedType(typeof(RunAction), "run")]
[JsonDerivedType(typeof(TextAction), "text")]
[JsonDerivedType(typeof(ScrollAction), "scroll")]
[JsonDerivedType(typeof(ClickAction), "click")]
[JsonDerivedType(typeof(MediaAction), "media")]
[JsonDerivedType(typeof(DelayAction), "delay")]
[JsonDerivedType(typeof(CommandAction), "command")]
public abstract class ActionSpec
{
    [JsonIgnore]
    public abstract string TypeName { get; }
}

/// <summary>Send key chords, e.g. "Ctrl+W" or "Ctrl+K Ctrl+C".</summary>
public sealed class KeysAction : ActionSpec
{
    public string Keys { get; set; } = "";

    [JsonIgnore]
    public override string TypeName => "keys";
}

[JsonConverter(typeof(CamelCaseEnumConverter<WindowOperation>))]
public enum WindowOperation
{
    Minimize,
    Maximize,
    Restore,
    ToggleMaximize,
    Close,
    MoveToNextMonitor,
    ToggleTopmost,
    Activate,
}

public sealed class WindowAction : ActionSpec
{
    public WindowOperation Op { get; set; }

    [JsonIgnore]
    public override string TypeName => "window";
}

/// <summary>Start a program, open a file or URL through the shell.</summary>
public sealed class RunAction : ActionSpec
{
    public string Target { get; set; } = "";

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Arguments { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? WorkingDirectory { get; set; }

    [JsonIgnore]
    public override string TypeName => "run";
}

public sealed class TextAction : ActionSpec
{
    public string Text { get; set; } = "";

    [JsonIgnore]
    public override string TypeName => "text";
}

[JsonConverter(typeof(CamelCaseEnumConverter<ScrollDirection>))]
public enum ScrollDirection
{
    Up,
    Down,
    Left,
    Right,
}

public sealed class ScrollAction : ActionSpec
{
    public ScrollDirection Direction { get; set; } = ScrollDirection.Down;

    /// <summary>Wheel notches (120 units each).</summary>
    public int Amount { get; set; } = 3;

    /// <summary>Optional modifiers held during scrolling (e.g. Shift for Excel horizontal scroll).</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public List<Input.BypassModifier>? Modifiers { get; set; }

    [JsonIgnore]
    public override string TypeName => "scroll";
}

[JsonConverter(typeof(CamelCaseEnumConverter<ClickPosition>))]
public enum ClickPosition
{
    /// <summary>Where the gesture started (FR-20 target point).</summary>
    Start,

    /// <summary>Where the cursor is now.</summary>
    Current,
}

public sealed class ClickAction : ActionSpec
{
    public Input.MouseButton Button { get; set; } = Input.MouseButton.Left;

    public ClickPosition At { get; set; } = ClickPosition.Current;

    public bool Double { get; set; }

    [JsonIgnore]
    public override string TypeName => "click";
}

[JsonConverter(typeof(CamelCaseEnumConverter<MediaKey>))]
public enum MediaKey
{
    PlayPause,
    Next,
    Previous,
    Stop,
    VolumeUp,
    VolumeDown,
    Mute,
}

public sealed class MediaAction : ActionSpec
{
    public MediaKey Key { get; set; }

    [JsonIgnore]
    public override string TypeName => "media";
}

public sealed class DelayAction : ActionSpec
{
    public int Ms { get; set; } = 100;

    [JsonIgnore]
    public override string TypeName => "delay";
}

/// <summary>
/// FR-32: run an external program with gesture context in environment variables.
/// FR-33: listed for confirmation whenever a configuration containing it is imported.
/// </summary>
public sealed class CommandAction : ActionSpec
{
    public string Command { get; set; } = "";

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Arguments { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? WorkingDirectory { get; set; }

    /// <summary>Hard upper bound; the process tree is killed when exceeded.</summary>
    public int TimeoutMs { get; set; } = 10_000;

    /// <summary>Wait for exit before running the next action; a non-zero exit code aborts the sequence.</summary>
    public bool Wait { get; set; }

    public bool Hidden { get; set; } = true;

    [JsonIgnore]
    public override string TypeName => "command";
}
