using System.Text.Json.Serialization;
using Gestrel.Core.Input;

namespace Gestrel.Core.Config;

/// <summary>Root of config.json (FR-40). Version 2 of the format; see schemas/config.v2.schema.json.</summary>
public sealed class GestrelConfig
{
    public const int CurrentVersion = 2;

    [JsonPropertyName("$schema")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Schema { get; set; } = "https://raw.githubusercontent.com/yataome1/gestrel/main/schemas/config.v2.schema.json";

    public int Version { get; set; } = CurrentVersion;

    public AppSettings Settings { get; set; } = new();

    /// <summary>The gesture library: built-in system gestures (non-deletable) and user-learned gestures.</summary>
    public List<GestureDefinition> Gestures { get; set; } = new();

    /// <summary>Global group: applies to every program unless a program rule overrides it (FR-21).</summary>
    public BindingGroup Global { get; set; } = new();

    /// <summary>Program groups, evaluated in order; the first match wins.</summary>
    public List<AppRule> Apps { get; set; } = new();

    /// <summary>FR-23: programs where Gestrel is completely disabled.</summary>
    public List<DisabledAppRule> DisabledApps { get; set; } = new();
}

public sealed class AppSettings
{
    public TriggerSettings Trigger { get; set; } = new();

    /// <summary>FR-01: holding this modifier key temporarily disables gestures.</summary>
    public BypassModifier BypassKey { get; set; } = BypassModifier.Ctrl;

    public double MoveThresholdDip { get; set; } = 12;

    public int HoldTimeoutMs { get; set; } = 500;

    public TrailSettings Trail { get; set; } = new();

    public HintSettings Hints { get; set; } = new();

    public RecognitionSettings Recognition { get; set; } = new();

    public bool DisableInFullscreen { get; set; } = true;

    /// <summary>"auto", "zh-CN" or "en" (FR-43).</summary>
    public string Language { get; set; } = "auto";

    /// <summary>"system", "light" or "dark" (FR-44 appearance).</summary>
    public string Theme { get; set; } = "system";

    /// <summary>UI &amp; kestrel icon color palette: "blue" (default), "teal" or "terra".</summary>
    public string ColorScheme { get; set; } = "blue";

    public bool StartWithWindows { get; set; } = true;

    /// <summary>FR-26: start elevated at logon through a scheduled task.</summary>
    public bool StartElevated { get; set; }

    /// <summary>Show a notification when a gesture is not recognized (FR-11/14).</summary>
    public bool NotifyUnrecognized { get; set; }
}

public sealed class TriggerSettings
{
    public MouseButton Button { get; set; } = MouseButton.Right;
}

public sealed class TrailSettings
{
    public bool Enabled { get; set; } = true;

    public string Color { get; set; } = "#2E9BD6";

    public double Width { get; set; } = 3;
}

public sealed class HintSettings
{
    public bool Enabled { get; set; }
}

public sealed class RecognitionSettings
{
    public double MinScore { get; set; } = 0.88;

    public double RotationToleranceDegrees { get; set; } = 10;
}

/// <summary>Distinguishes drawn single-stroke gestures from button-chord rocker gestures (FR-07).</summary>
[JsonConverter(typeof(CamelCaseEnumConverter<GestureKind>))]
public enum GestureKind : byte
{
    Stroke = 0,
    Rocker = 1,
}

public sealed class GestureDefinition
{
    public string Name { get; set; } = "";

    /// <summary>FR-15: true for system gestures shipped with Gestrel; cannot be deleted or renamed.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool BuiltIn { get; set; }

    /// <summary>Stroke (default) or Rocker button chord (FR-07).</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public GestureKind Kind { get; set; } = GestureKind.Stroke;

    /// <summary>Each sample is a flat array [x0,y0,x1,y1,...] normalised into a 100×100 box. Empty for rocker gestures.</summary>
    public List<double[]> Samples { get; set; } = new();
}

public sealed class BindingGroup
{
    public List<GestureBinding> Gestures { get; set; } = new();
}

public sealed class GestureBinding
{
    public string Gesture { get; set; } = "";

    /// <summary>Optional user-defined description shown in the Program &amp; Actions binding list.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Description { get; set; }

    public List<ActionSpec> Actions { get; set; } = new();
}

public sealed class AppRule
{
    public string Name { get; set; } = "";

    public AppMatch Match { get; set; } = new();

    /// <summary>FR-22: when false only this group's bindings apply inside the program.</summary>
    public bool InheritGlobal { get; set; } = true;

    public List<GestureBinding> Gestures { get; set; } = new();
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

    /// <summary>Window title match (exact by default, or wildcard substring when <see cref="Fuzzy"/> is true).</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Title { get; set; }

    /// <summary>Optional .NET regular expression matched against the window title (advanced / migrated configs).</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? TitleRegex { get; set; }

    /// <summary>FR-21: enable wildcard substring matching (*, ?, [...]).</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool Fuzzy { get; set; }

    [JsonIgnore]
    public bool IsEmpty => Process is null && Path is null && WindowClass is null && Title is null && TitleRegex is null;
}

/// <summary>FR-23: which window property a disable rule inspects.</summary>
[JsonConverter(typeof(CamelCaseEnumConverter<MatchTarget>))]
public enum MatchTarget : byte
{
    Process = 0,
    WindowClass = 1,
    WindowTitle = 2,
}

/// <summary>FR-23: one entry in the "Disable Gestrel in selected programs" list.</summary>
public sealed class DisabledAppRule
{
    public MatchTarget Target { get; set; } = MatchTarget.Process;

    public string Pattern { get; set; } = "";

    /// <summary>When false (default): exact match. When true: wildcard substring match (*, ?, [...]).</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool Fuzzy { get; set; }
}
