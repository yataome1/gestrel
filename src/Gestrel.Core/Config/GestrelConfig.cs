using System.Text.Json.Serialization;
using Gestrel.Core.Input;

namespace Gestrel.Core.Config;

/// <summary>Root of config.json (FR-40). Version 1 of the format; see schemas/config.v1.schema.json.</summary>
public sealed class GestrelConfig
{
    public const int CurrentVersion = 1;

    [JsonPropertyName("$schema")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Schema { get; set; } = "https://raw.githubusercontent.com/yataome1/gestrel/main/schemas/config.v1.schema.json";

    public int Version { get; set; } = CurrentVersion;

    public AppSettings Settings { get; set; } = new();

    /// <summary>The gesture library: shapes only. Bindings refer to gestures by name.</summary>
    public List<GestureDefinition> Gestures { get; set; } = new();

    /// <summary>Global group: applies to every program unless a program rule overrides it (FR-21).</summary>
    public BindingGroup Global { get; set; } = new();

    /// <summary>Program groups, evaluated in order; the first match wins.</summary>
    public List<AppRule> Apps { get; set; } = new();
}

public sealed class AppSettings
{
    public TriggerSettings Trigger { get; set; } = new();

    public double MoveThresholdDip { get; set; } = 12;

    public int HoldTimeoutMs { get; set; } = 500;

    public TrailSettings Trail { get; set; } = new();

    public HintSettings Hints { get; set; } = new();

    public RecognitionSettings Recognition { get; set; } = new();

    public bool DisableInFullscreen { get; set; } = true;

    public bool HotkeysEnabled { get; set; } = true;

    /// <summary>FR-24: global pause/resume chord, registered with RegisterHotKey (works without the keyboard hook).</summary>
    public string? PauseHotkey { get; set; } = "Ctrl+Alt+Shift+G";

    /// <summary>"auto", "zh-CN" or "en" (FR-43).</summary>
    public string Language { get; set; } = "auto";

    public bool StartWithWindows { get; set; } = true;

    /// <summary>FR-26: start elevated at logon through a scheduled task.</summary>
    public bool StartElevated { get; set; }

    /// <summary>Show a notification when a gesture is not recognized (FR-11/14).</summary>
    public bool NotifyUnrecognized { get; set; } = true;
}

public sealed class TriggerSettings
{
    public MouseButton Button { get; set; } = MouseButton.Right;

    public List<Modifiers> Modifiers { get; set; } = new();

    public Modifiers ModifierFlags() => Modifiers.Aggregate(Input.Modifiers.None, (a, m) => a | m);
}

public sealed class TrailSettings
{
    public bool Enabled { get; set; } = true;

    public string Color { get; set; } = "#2E9BD6";

    public double Width { get; set; } = 3;
}

public sealed class HintSettings
{
    public bool Enabled { get; set; } = true;
}

public sealed class RecognitionSettings
{
    public double MinScore { get; set; } = 0.88;

    public double RotationToleranceDegrees { get; set; } = 20;
}

public sealed class GestureDefinition
{
    public string Name { get; set; } = "";

    /// <summary>Each sample is a flat array [x0,y0,x1,y1,...] normalised into a 100×100 box.</summary>
    public List<double[]> Samples { get; set; } = new();
}

public sealed class BindingGroup
{
    public List<GestureBinding> Gestures { get; set; } = new();

    public List<HotkeyBinding> Hotkeys { get; set; } = new();
}

public sealed class GestureBinding
{
    public string Gesture { get; set; } = "";

    public List<ActionSpec> Actions { get; set; } = new();
}

public sealed class HotkeyBinding
{
    public string Keys { get; set; } = "";

    public List<ActionSpec> Actions { get; set; } = new();
}

public sealed class AppRule
{
    public string Name { get; set; } = "";

    public AppMatch Match { get; set; } = new();

    /// <summary>FR-22: when false only this group's bindings apply inside the program.</summary>
    public bool InheritGlobal { get; set; } = true;

    /// <summary>FR-23: when true Gestrel ignores the trigger and hotkeys inside the program.</summary>
    public bool Disabled { get; set; }

    public List<GestureBinding> Gestures { get; set; } = new();

    public List<HotkeyBinding> Hotkeys { get; set; } = new();
}

/// <summary>All specified conditions must match (AND). At least one is required.</summary>
public sealed class AppMatch
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Process { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Path { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? WindowClass { get; set; }

    /// <summary>.NET regular expression matched against the window title.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? TitleRegex { get; set; }

    [JsonIgnore]
    public bool IsEmpty => Process is null && Path is null && WindowClass is null && TitleRegex is null;
}
