namespace Gestrel.Core.Input;

public enum EngineEventKind : byte
{
    /// <summary>Trigger pressed (and swallowed) at X,Y. The engine captures the target window here (FR-20).</summary>
    Pressed,

    /// <summary>Movement crossed the threshold; X,Y is the original press point.</summary>
    GestureStarted,

    Point,

    /// <summary>Trigger released while drawing; run recognition.</summary>
    GestureEnded,

    /// <summary>FR-04: Esc or another button pressed while drawing.</summary>
    GestureCancelled,

    /// <summary>FR-02: plain click — inject the swallowed press and a release.</summary>
    ReplayClick,

    /// <summary>FR-03 / chorded buttons: inject a button press, the user will release it physically.</summary>
    ReplayDown,

    /// <summary>FR-50: hotkey matched. Data = binding id, Data2 = config generation.</summary>
    HotkeyFired,

    /// <summary>Release a Win/Alt key that we swallowed, preceded by a mask key. Data = vk.</summary>
    ReleaseWithMask,

    /// <summary>Trigger pressed over a window we must not touch. Data = (int)TargetVerdict.</summary>
    TargetBlocked,
}

/// <summary>Message from the hook thread to the engine thread. Plain struct, no allocation.</summary>
public readonly record struct EngineEvent(
    EngineEventKind Kind,
    MouseButton Button,
    int X,
    int Y,
    long Time,
    int Data = 0,
    int Data2 = 0);

public interface IEngineSink
{
    /// <summary>Must not block or allocate. Returns false if the event was dropped.</summary>
    bool Post(in EngineEvent e);
}
