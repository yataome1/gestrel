namespace Gestrel.Core.Input;

/// <summary>
/// The hook-thread decision maker: for every low-level mouse event decide synchronously whether
/// to swallow or pass it, and post work for the engine thread. Contains no Win32 calls, no I/O,
/// no locks and allocates nothing after construction (NFR-01), so it can be tested by replaying
/// recorded event streams with a fake clock (FR-01..04, FR-06).
/// Not thread-safe: <see cref="Process"/> must only be called from one thread.
/// </summary>
public sealed class InputStateMachine
{
    private readonly IInputEnvironment _env;
    private readonly IEngineSink _sink;
    private volatile InputSettings _settings;
    private volatile bool _resetRequested;

    private const int WheelDetent = 120;

    private MouseState _state;
    private MouseButton _active;
    private int _downX;
    private int _downY;
    private long _downTime;
    private double _thresholdSq;
    private int _suppressedButtons;
    private RockerMask _allowedRockers;
    private int _wheelAccum;

    public InputStateMachine(IInputEnvironment env, IEngineSink sink, InputSettings? settings = null)
    {
        _env = env;
        _sink = sink;
        _settings = settings ?? InputSettings.Default;
    }

    public enum MouseState : byte
    {
        Idle,
        Pressed,
        Drawing,
        Cancelled,
        PassThrough,
        Chorded,
    }

    public MouseState State => _state;

    /// <summary>Settings swap is atomic; an ongoing gesture keeps its trigger button.</summary>
    public InputSettings Settings
    {
        get => _settings;
        set => _settings = value ?? throw new ArgumentNullException(nameof(value));
    }

    /// <summary>Asks the hook thread to drop any in-flight gesture on its next event (watchdog, NFR-02).</summary>
    public void RequestReset() => _resetRequested = true;

    public HookDecision Process(in RawInput e)
    {
        if (_resetRequested)
        {
            _resetRequested = false;
            if (_state is MouseState.Pressed or MouseState.Drawing)
                _sink.Post(new EngineEvent(EngineEventKind.GestureCancelled, _active, e.X, e.Y, e.Time));
            _state = MouseState.Idle;
            _suppressedButtons = 0;
            _allowedRockers = RockerMask.None;
            _wheelAccum = 0;
        }

        // FR-06: only real mice drive gestures; everything else passes untouched.
        if (e.Origin != EventOrigin.Physical) return HookDecision.Pass;

        return e.Kind switch
        {
            RawKind.MouseMove => OnMove(e),
            RawKind.MouseDown => OnDown(e),
            RawKind.MouseUp => OnUp(e),
            RawKind.Wheel => OnWheel(e),
            _ => HookDecision.Pass,
        };
    }

    private HookDecision OnDown(in RawInput e)
    {
        switch (_state)
        {
            case MouseState.Idle:
                {
                    var s = _settings;
                    if (!s.GesturesEnabled || e.Button != s.TriggerButton)
                        return HookDecision.Pass;

                    // FR-01: holding the bypass modifier (Ctrl/Alt/Shift) temporarily disables gestures.
                    if (s.BypassModifier != Modifiers.None && (e.Modifiers & s.BypassModifier) != 0)
                        return HookDecision.Pass;

                    var verdict = _env.QueryTarget(e.X, e.Y, out var scale, out var targetRockers);
                    if (verdict != TargetVerdict.Allowed)
                    {
                        if (verdict == TargetVerdict.Elevated)
                            _sink.Post(new EngineEvent(EngineEventKind.TargetBlocked, e.Button, e.X, e.Y, e.Time, (int)verdict));
                        return HookDecision.Pass; // FR-23/25/26: behave exactly as if not installed
                    }

                    if (scale <= 0) scale = 1;
                    var threshold = s.MoveThresholdDip * scale;
                    _thresholdSq = threshold * threshold;
                    _active = e.Button;
                    _downX = e.X;
                    _downY = e.Y;
                    _downTime = e.Time;
                    _allowedRockers = s.EnabledRockers & targetRockers;
                    _wheelAccum = 0;
                    _state = MouseState.Pressed;
                    _sink.Post(new EngineEvent(EngineEventKind.Pressed, e.Button, e.X, e.Y, e.Time));
                    return HookDecision.Swallow;
                }

            case MouseState.Pressed:
                if (TryMapButtonRocker(_active, e.Button, out var rk, out var rm) && (_allowedRockers & rm) != 0)
                {
                    // FR-07: Right held + bound secondary button pressed → trigger rocker gesture.
                    Suppress(e.Button);
                    _state = MouseState.Chorded;
                    _sink.Post(new EngineEvent(EngineEventKind.RockerTriggered, e.Button, e.X, e.Y, e.Time, (int)rk));
                    return HookDecision.Swallow;
                }

                // Another button while the trigger is held: hand both to the application in order.
                _sink.Post(new EngineEvent(EngineEventKind.ReplayDown, _active, e.X, e.Y, e.Time));
                _sink.Post(new EngineEvent(EngineEventKind.ReplayDown, e.Button, e.X, e.Y, e.Time));
                _state = MouseState.PassThrough;
                return HookDecision.Swallow;

            case MouseState.Chorded:
                Suppress(e.Button);
                if (TryMapButtonRocker(_active, e.Button, out var repeatRk, out var repeatRm) && (_allowedRockers & repeatRm) != 0)
                    _sink.Post(new EngineEvent(EngineEventKind.RockerTriggered, e.Button, e.X, e.Y, e.Time, (int)repeatRk));
                return HookDecision.Swallow;

            case MouseState.Drawing:
                // FR-04: another button cancels; swallow it and its release, replay nothing.
                _sink.Post(new EngineEvent(EngineEventKind.GestureCancelled, e.Button, e.X, e.Y, e.Time));
                Suppress(e.Button);
                _state = MouseState.Cancelled;
                return HookDecision.Swallow;

            case MouseState.Cancelled:
                Suppress(e.Button);
                return HookDecision.Swallow;

            default:
                return HookDecision.Pass;
        }
    }

    private HookDecision OnWheel(in RawInput e)
    {
        if (_state is not (MouseState.Pressed or MouseState.Chorded) || _active != MouseButton.Right || e.WheelDelta == 0)
            return HookDecision.Pass;

        var up = e.WheelDelta > 0;
        var mask = up ? RockerMask.WheelUp : RockerMask.WheelDown;
        var kind = up ? RockerKind.WheelUp : RockerKind.WheelDown;
        if ((_allowedRockers & mask) == 0)
            return HookDecision.Pass;

        _state = MouseState.Chorded;
        if ((_wheelAccum > 0 && e.WheelDelta < 0) || (_wheelAccum < 0 && e.WheelDelta > 0))
            _wheelAccum = 0;

        _wheelAccum += e.WheelDelta;
        while (_wheelAccum >= WheelDetent)
        {
            _wheelAccum -= WheelDetent;
            _sink.Post(new EngineEvent(EngineEventKind.RockerTriggered, _active, e.X, e.Y, e.Time, (int)kind));
        }

        while (_wheelAccum <= -WheelDetent)
        {
            _wheelAccum += WheelDetent;
            _sink.Post(new EngineEvent(EngineEventKind.RockerTriggered, _active, e.X, e.Y, e.Time, (int)kind));
        }

        return HookDecision.Swallow;
    }

    private HookDecision OnUp(in RawInput e)
    {
        if (e.Button == _active)
        {
            _wheelAccum = 0;
            switch (_state)
            {
                case MouseState.Pressed:
                    // FR-02: it was a click. Give the application its click back.
                    _state = MouseState.Idle;
                    _sink.Post(new EngineEvent(EngineEventKind.ReplayClick, _active, e.X, e.Y, e.Time));
                    return HookDecision.Swallow;
                case MouseState.Drawing:
                    _state = MouseState.Idle;
                    _sink.Post(new EngineEvent(EngineEventKind.GestureEnded, _active, e.X, e.Y, e.Time));
                    return HookDecision.Swallow;
                case MouseState.Cancelled:
                case MouseState.Chorded:
                    _state = MouseState.Idle;
                    return HookDecision.Swallow;
                case MouseState.PassThrough:
                    _state = MouseState.Idle;
                    return HookDecision.Pass;
            }
        }

        if (IsSuppressed(e.Button))
        {
            Unsuppress(e.Button);
            return HookDecision.Swallow;
        }

        return HookDecision.Pass;
    }

    private HookDecision OnMove(in RawInput e)
    {
        // Moves always pass: the cursor must keep following the hand.
        if (_state == MouseState.Pressed)
        {
            double dx = e.X - _downX, dy = e.Y - _downY;
            if ((dx * dx) + (dy * dy) > _thresholdSq)
            {
                if (e.Time - _downTime >= _settings.HoldTimeoutMs)
                {
                    // FR-03: held still, then moved → native drag.
                    _sink.Post(new EngineEvent(EngineEventKind.ReplayDown, _active, e.X, e.Y, e.Time));
                    _state = MouseState.PassThrough;
                }
                else
                {
                    _state = MouseState.Drawing;
                    _sink.Post(new EngineEvent(EngineEventKind.GestureStarted, _active, _downX, _downY, _downTime));
                    _sink.Post(new EngineEvent(EngineEventKind.Point, _active, e.X, e.Y, e.Time));
                }
            }
        }
        else if (_state == MouseState.Drawing)
        {
            _sink.Post(new EngineEvent(EngineEventKind.Point, _active, e.X, e.Y, e.Time));
        }

        return HookDecision.Pass;
    }

    private static bool TryMapButtonRocker(MouseButton active, MouseButton secondary, out RockerKind kind, out RockerMask mask)
    {
        if (active == MouseButton.Right)
        {
            switch (secondary)
            {
                case MouseButton.Left: kind = RockerKind.Left; mask = RockerMask.Left; return true;
                case MouseButton.Middle: kind = RockerKind.Middle; mask = RockerMask.Middle; return true;
                case MouseButton.X1: kind = RockerKind.X1; mask = RockerMask.X1; return true;
                case MouseButton.X2: kind = RockerKind.X2; mask = RockerMask.X2; return true;
            }
        }

        kind = RockerKind.None;
        mask = RockerMask.None;
        return false;
    }

    private void Suppress(MouseButton b) => _suppressedButtons |= 1 << (int)b;

    private void Unsuppress(MouseButton b) => _suppressedButtons &= ~(1 << (int)b);

    private bool IsSuppressed(MouseButton b) => (_suppressedButtons & (1 << (int)b)) != 0;
}
