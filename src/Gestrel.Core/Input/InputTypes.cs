namespace Gestrel.Core.Input;

[System.Text.Json.Serialization.JsonConverter(typeof(Config.CamelCaseEnumConverter<MouseButton>))]
public enum MouseButton : byte
{
    None = 0,
    Left = 1,
    Right = 2,
    Middle = 3,
    X1 = 4,
    X2 = 5,
}

[Flags]
[System.Text.Json.Serialization.JsonConverter(typeof(Config.CamelCaseEnumConverter<Modifiers>))]
public enum Modifiers : byte
{
    None = 0,
    Ctrl = 1,
    Alt = 2,
    Shift = 4,
    Win = 8,
}

/// <summary>FR-01: holding this keyboard modifier temporarily disables mouse gestures.</summary>
[System.Text.Json.Serialization.JsonConverter(typeof(Config.CamelCaseEnumConverter<BypassModifier>))]
public enum BypassModifier : byte
{
    Ctrl = 1,
    Alt = 2,
    Shift = 3,
}

public static class BypassModifierExtensions
{
    public static Modifiers ToModifiers(this BypassModifier bypass) => bypass switch
    {
        BypassModifier.Ctrl => Modifiers.Ctrl,
        BypassModifier.Alt => Modifiers.Alt,
        BypassModifier.Shift => Modifiers.Shift,
        _ => Modifiers.Ctrl,
    };
}

/// <summary>Where a hooked event came from (FR-06).</summary>
public enum EventOrigin : byte
{
    /// <summary>A real mouse.</summary>
    Physical = 0,

    /// <summary>Injected by Gestrel itself (tagged via dwExtraInfo).</summary>
    InjectedBySelf = 1,

    /// <summary>Injected by another program (remote tools, other gesture tools, AutoHotkey...).</summary>
    InjectedByOther = 2,

    /// <summary>Mouse messages synthesised from touch or pen input.</summary>
    TouchOrPen = 3,
}

public enum RawKind : byte
{
    MouseMove = 0,
    MouseDown = 1,
    MouseUp = 2,
    Wheel = 3,
}

/// <summary>
/// One low-level mouse hook event, already decoded. A plain struct so the hook path never allocates.
/// Coordinates are physical pixels in virtual-screen space. Time is milliseconds (monotonic).
/// </summary>
public readonly record struct RawInput(
    RawKind Kind,
    MouseButton Button,
    int X,
    int Y,
    long Time,
    EventOrigin Origin,
    Modifiers Modifiers)
{
    public static RawInput Move(int x, int y, long t, EventOrigin o = EventOrigin.Physical) =>
        new(RawKind.MouseMove, MouseButton.None, x, y, t, o, Modifiers.None);

    public static RawInput Down(MouseButton b, int x, int y, long t, Modifiers m = Modifiers.None, EventOrigin o = EventOrigin.Physical) =>
        new(RawKind.MouseDown, b, x, y, t, o, m);

    public static RawInput Up(MouseButton b, int x, int y, long t, EventOrigin o = EventOrigin.Physical) =>
        new(RawKind.MouseUp, b, x, y, t, o, Modifiers.None);
}

public enum HookDecision : byte
{
    Pass = 0,
    Swallow = 1,
}

/// <summary>Verdict of the environment for a trigger press at a screen point.</summary>
public enum TargetVerdict : byte
{
    Allowed = 0,
    Paused = 1,
    Disabled = 2,       // FR-23: program is on the disable list
    Fullscreen = 3,     // FR-25
    Elevated = 4,       // FR-26: UIPI would block our replayed click
}

/// <summary>Trigger configuration consumed by the hook-thread state machine. Immutable.</summary>
public sealed record InputSettings
{
    public MouseButton TriggerButton { get; init; } = MouseButton.Right;

    /// <summary>FR-01: holding this modifier key temporarily bypasses gestures.</summary>
    public Modifiers BypassModifier { get; init; } = Modifiers.Ctrl;

    /// <summary>FR-01: movement (device independent pixels) before a press becomes a gesture.</summary>
    public double MoveThresholdDip { get; init; } = 12;

    /// <summary>FR-03: a press held still this long and then moved is a native drag.</summary>
    public int HoldTimeoutMs { get; init; } = 500;

    public bool GesturesEnabled { get; init; } = true;

    /// <summary>FR-07: when true, holding Right and pressing Left triggers the built-in Right+Left rocker gesture.</summary>
    public bool RockerLeftEnabled { get; init; }

    public static InputSettings Default { get; } = new();
}
