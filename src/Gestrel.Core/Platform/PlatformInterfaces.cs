using Gestrel.Core.Config;
using Gestrel.Core.Geometry;
using Gestrel.Core.Input;
using Gestrel.Core.Rules;

namespace Gestrel.Core.Platform;

/// <summary>A top-level window and what rule matching knows about it.</summary>
public sealed record WindowInfo(nint Handle, int ProcessId, AppIdentity Identity, bool IsElevated);

/// <summary>Window and process queries/operations. Implemented with Win32 in Gestrel.Platform.Windows.</summary>
public interface IWindowService
{
    /// <summary>FR-20: the top-level window under a physical screen point.</summary>
    WindowInfo? GetTopLevelWindowAt(int x, int y);

    WindowInfo? GetForegroundWindow();

    bool IsWindow(nint handle);

    bool Apply(nint handle, WindowOperation op);

    Point2 GetCursorPosition();

    /// <summary>True when the current process runs elevated.</summary>
    bool IsSelfElevated { get; }
}

/// <summary>Synthetic input. Every event is tagged so our own hook ignores it (FR-06).</summary>
public interface IInputInjector
{
    void Click(MouseButton button, int count = 1);

    void ButtonDown(MouseButton button);

    void MoveTo(int x, int y);

    void SendChords(IReadOnlyList<KeyCombo> chords);

    void SendText(string text);

    void KeyTap(int vk);

    void Wheel(ScrollDirection direction, int notches);

    /// <summary>Injects mask key down/up, then releases <paramref name="vk"/>.</summary>
    void ReleaseWithMask(int vk);
}

/// <summary>Trail and live hint display (FR-05, FR-16).</summary>
public interface IOverlay
{
    void Begin(int x, int y);

    void AddPoint(int x, int y);

    void ShowHint(string text, bool recognized, int x, int y);

    void End();
}

public interface INotifier
{
    /// <summary>FR-11/FR-14: offer to learn the stroke. The stroke stays in memory only (NFR-06).</summary>
    void Unrecognized(IReadOnlyList<Point2> stroke);

    void Info(string title, string message);

    void Warning(string title, string message);
}

public interface IKeyState
{
    bool IsDown(int vk);
}

public interface IClock
{
    long NowMs { get; }
}

public sealed class SystemClock : IClock
{
    public static SystemClock Instance { get; } = new();

    public long NowMs => Environment.TickCount64;
}

/// <summary>Context passed to actions and exported to external commands (FR-32).</summary>
public sealed record ActionContext(
    WindowInfo? Target,
    string TriggerName,
    bool FromHotkey,
    Point2 Start,
    Point2 End);

public interface IActionDispatcher
{
    /// <summary>Queues an action sequence; returns immediately (actions never run on the engine thread).</summary>
    void Dispatch(IReadOnlyList<ActionSpec> actions, ActionContext context);
}
